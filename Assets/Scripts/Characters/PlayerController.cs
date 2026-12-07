using UnityEngine;
using UnityEngine.InputSystem;

namespace Ghastly
{
    /// <summary>
    /// Reads input and drives the mover/attacker. WASD/arrows move, J melee combo, left click blow a kiss (ranged),
    /// right click bubble gum (pops for area damage), Space/K dash.
    /// Gamepad: left stick, West melee, North kiss, East bubble gum, South dash.
    /// Aim: Felipe faces the mouse cursor (or the gamepad's right stick), and every attack goes that way, so he can
    /// strafe: move one way while attacking another. On a gamepad with the right stick at rest he faces where he moves.
    /// </summary>
    [RequireComponent(typeof(TopDownMover), typeof(MeleeAttacker), typeof(Health))]
    public class PlayerController : MonoBehaviour
    {
        [Header("Dash")]
        [SerializeField] float dashSpeed = 16f;
        [SerializeField] float dashDuration = 0.14f;
        [SerializeField] float dashCooldown = 0.5f;
        [SerializeField] float dashInvulnerability = 0.2f;

        TopDownMover mover;
        MeleeAttacker attacker;
        Health health;
        InputAction move, attack, kiss, bubble, dash, stickAim;
        bool usingGamepad;   // last input came from a gamepad (aim with its right stick, not the mouse)
        Camera cam;

        const int KissSpecial = 0, BubbleSpecial = 1;   // MeleeAttacker specials on the Player prefab
        float nextDashTime;

        void Awake()
        {
            mover = GetComponent<TopDownMover>();
            attacker = GetComponent<MeleeAttacker>();
            health = GetComponent<Health>();
            health.Died += OnDied;
            if (GetComponent<HeelySparks>() == null) gameObject.AddComponent<HeelySparks>();   // sparks off the wheels when dashing
            if (GetComponent<Resurrection>() == null) gameObject.AddComponent<Resurrection>();   // two extra lives: holy light raises him

            move = new InputAction("Move", InputActionType.Value);
            move.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s")
                .With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");
            move.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/upArrow").With("Down", "<Keyboard>/downArrow")
                .With("Left", "<Keyboard>/leftArrow").With("Right", "<Keyboard>/rightArrow");
            move.AddBinding("<Gamepad>/leftStick");

            attack = new InputAction("Attack", InputActionType.Button);
            attack.AddBinding("<Keyboard>/j");
            attack.AddBinding("<Gamepad>/buttonWest");

            kiss = new InputAction("Kiss", InputActionType.Button);
            kiss.AddBinding("<Mouse>/leftButton");
            kiss.AddBinding("<Gamepad>/buttonNorth");

            bubble = new InputAction("Bubble", InputActionType.Button);
            bubble.AddBinding("<Mouse>/rightButton");
            bubble.AddBinding("<Gamepad>/buttonEast");

            dash = new InputAction("Dash", InputActionType.Button);
            dash.AddBinding("<Keyboard>/space");
            dash.AddBinding("<Keyboard>/k");
            dash.AddBinding("<Gamepad>/buttonSouth");

            stickAim = new InputAction("Aim", InputActionType.Value);
            stickAim.AddBinding("<Gamepad>/rightStick");
        }

        void OnEnable() { move.Enable(); attack.Enable(); kiss.Enable(); bubble.Enable(); dash.Enable(); stickAim.Enable(); }
        void OnDisable()
        {
            move.Disable(); attack.Disable(); kiss.Disable(); bubble.Disable(); dash.Disable(); stickAim.Disable();
            if (mover) mover.ClearAim();   // cutscenes steer his facing themselves
        }
        void OnDestroy() { move.Dispose(); attack.Dispose(); kiss.Dispose(); bubble.Dispose(); dash.Dispose(); stickAim.Dispose(); }

        void Update()
        {
            if (PauseMenu.Blocking) return;   // the menu has the buttons (and the click that closed it isn't a kiss)
            Vector2 input = move.ReadValue<Vector2>();
            Aim();
            mover.Move(input);

            if (attack.WasPressedThisFrame()) attacker.TryAttack();
            else if (kiss.WasPressedThisFrame()) attacker.TrySpecial(KissSpecial);
            else if (bubble.WasPressedThisFrame()) attacker.TrySpecial(BubbleSpecial);

            if (dash.WasPressedThisFrame() && Time.time >= nextDashTime && !mover.IsStunned)
            {
                attacker.Cancel();   // dash-cancel out of attacks
                mover.Dash(input, dashSpeed, dashDuration);
                Sfx.Play("dash", 0.7f);
                health.SetInvulnerable(dashInvulnerability);
                nextDashTime = Time.time + dashCooldown;
            }
        }

        void Aim()
        {
            // Follow whichever device was touched last.
            var pad = Gamepad.current;
            var mouse = Mouse.current;
            var keys = Keyboard.current;
            if (pad != null && (pad.leftStick.ReadValue().sqrMagnitude > 0.04f || pad.rightStick.ReadValue().sqrMagnitude > 0.04f
                || AnyPadButton(pad)))
                usingGamepad = true;
            if ((mouse != null && (mouse.delta.ReadValue().sqrMagnitude > 1f || mouse.leftButton.isPressed || mouse.rightButton.isPressed))
                || (keys != null && keys.anyKey.isPressed))
                usingGamepad = false;

            if (usingGamepad)
            {
                Vector2 stick = stickAim.ReadValue<Vector2>();
                if (stick.sqrMagnitude > 0.2f) mover.SetAim(stick);
                else mover.ClearAim();
                return;
            }
            if (mouse == null) { mover.ClearAim(); return; }
            if (!cam) cam = Camera.main;
            if (!cam) return;
            Vector3 screen = mouse.position.ReadValue();
            screen.z = -cam.transform.position.z;
            Vector2 toMouse = (Vector2)cam.ScreenToWorldPoint(screen) - (Vector2)transform.position;
            if (toMouse.sqrMagnitude > 0.04f) mover.SetAim(toMouse);   // keep the last aim when the cursor is right on him
        }

        static bool AnyPadButton(Gamepad pad) =>
            pad.buttonSouth.isPressed || pad.buttonWest.isPressed || pad.buttonNorth.isPressed || pad.buttonEast.isPressed;

        void OnDied()
        {
            mover.Stop();
            attacker.Cancel();
            enabled = false;
        }
    }
}

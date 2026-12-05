using UnityEngine;
using UnityEngine.InputSystem;

namespace Ghastly
{
    /// <summary>
    /// Reads input and drives the mover/attacker. WASD/arrows move, J melee combo, left click blow a kiss (ranged),
    /// right click bubble gum (pops for area damage), Space/K dash.
    /// Gamepad: left stick, West melee, North kiss, East bubble gum, South dash.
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
        InputAction move, attack, kiss, bubble, dash;

        const int KissSpecial = 0, BubbleSpecial = 1;   // MeleeAttacker specials on the Player prefab
        float nextDashTime;

        void Awake()
        {
            mover = GetComponent<TopDownMover>();
            attacker = GetComponent<MeleeAttacker>();
            health = GetComponent<Health>();
            health.Died += OnDied;
            if (GetComponent<HeelySparks>() == null) gameObject.AddComponent<HeelySparks>();   // sparks off the wheels when dashing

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
        }

        void OnEnable() { move.Enable(); attack.Enable(); kiss.Enable(); bubble.Enable(); dash.Enable(); }
        void OnDisable() { move.Disable(); attack.Disable(); kiss.Disable(); bubble.Disable(); dash.Disable(); }
        void OnDestroy() { move.Dispose(); attack.Dispose(); kiss.Dispose(); bubble.Dispose(); dash.Dispose(); }

        void Update()
        {
            Vector2 input = move.ReadValue<Vector2>();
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

        void OnDied()
        {
            mover.Stop();
            attacker.Cancel();
            enabled = false;
        }
    }
}

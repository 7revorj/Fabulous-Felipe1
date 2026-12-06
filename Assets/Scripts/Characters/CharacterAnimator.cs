using UnityEngine;

namespace Ghastly
{
    /// <summary>
    /// Feeds gameplay state into an Animator using the Felipe controller's parameters:
    /// Speed (float), AttackSpeed (float), Attack/Hurt/Celebrate/Victory (triggers), Dead (bool).
    /// Also flips the sprite to face left/right (side-view art is drawn facing right).
    /// Felipe also has a "Victory" pose for the K.O. screen and a "Rise" state that Resurrection scrubs through
    /// (<see cref="PoseRise"/>, <see cref="FinishRise"/>); both are built by AgentScripts/HookFelipe.cs.
    /// </summary>
    public class CharacterAnimator : MonoBehaviour
    {
        [SerializeField] Animator animator;
        [SerializeField] SpriteRenderer sprite;
        [Tooltip("True if the art is drawn facing right.")]
        [SerializeField] bool artFacesRight = true;
        [Tooltip("Optional: flip this transform (scale.x = -1) instead of SpriteRenderer.flipX, so clips that move or lean "
               + "the sprite are mirrored too. Should be a parent of the animated sprite.")]
        [SerializeField] Transform flipRoot;
        [SerializeField] bool celebrateOnWaveClear = true;
        [Tooltip("For enemies: celebrate when the player goes down.")]
        [SerializeField] bool celebrateOnPlayerDeath;
        [Tooltip("Seconds to smooth the Speed fed to the animator, so idle/walk/run don't flicker as speed wobbles. 0 = raw.")]
        [SerializeField] float speedSmoothing;

        static readonly int SpeedId = Animator.StringToHash("Speed");
        static readonly int AttackSpeedId = Animator.StringToHash("AttackSpeed");
        static readonly int AttackId = Animator.StringToHash("Attack");
        static readonly int HurtId = Animator.StringToHash("Hurt");
        static readonly int DeadId = Animator.StringToHash("Dead");
        static readonly int CelebrateId = Animator.StringToHash("Celebrate");
        static readonly int LeapId = Animator.StringToHash("Leap");
        static readonly int VictoryId = Animator.StringToHash("Victory");
        static readonly int RiseState = Animator.StringToHash("Rise");
        static readonly int DieState = Animator.StringToHash("Die");
        static readonly int StandState = Animator.StringToHash("Stand");
        static readonly int IdleState = Animator.StringToHash("Idle");

        /// <summary>Where the Rise clip peaks (on his feet, arms up in the light): 0..RisePeak is getting up,
        /// RisePeak..1 the light fading off him. Matches HookFelipe.RiseClip (Rise_05 at 0.75 s of 1.5 s).</summary>
        public const float RisePeak = 0.5f;

        TopDownMover mover;
        MeleeAttacker attacker;
        Health health;
        WaveManager waves;
        Health playerHealth;
        float attackClipLength = 0.8f;
        float shownSpeed, shownSpeedVel;

        void Awake()
        {
            mover = GetComponent<TopDownMover>();
            attacker = GetComponent<MeleeAttacker>();
            health = GetComponent<Health>();
            if (animator == null) animator = GetComponentInChildren<Animator>();
            if (sprite == null) sprite = animator.GetComponent<SpriteRenderer>();

            foreach (var clip in animator.runtimeAnimatorController.animationClips)
                if (clip.name.Contains("Attack")) { attackClipLength = clip.length; break; }

            if (attacker) attacker.AttackStarted += OnAttack;
            if (TryGetComponent(out LeapAttack leap))   // controller needs a "Leap" trigger
                leap.LeapStarted += () => { animator.ResetTrigger(HurtId); animator.SetTrigger(LeapId); };
            if (health)
            {
                health.Damaged += _ => { if (!health.IsDead && !health.HasSuperArmor) animator.SetTrigger(HurtId); };
                health.Died += () => animator.SetBool(DeadId, true);
            }
        }

        void Start()
        {
            if (celebrateOnWaveClear)
            {
                waves = FindAnyObjectByType<WaveManager>();
                if (waves) waves.WaveCleared += Celebrate;
            }
            if (celebrateOnPlayerDeath)
            {
                var player = GameObject.FindWithTag("Player");
                if (player && player != gameObject && player.TryGetComponent(out playerHealth))
                    playerHealth.Died += Celebrate;
            }
        }

        void OnDestroy()
        {
            if (waves) waves.WaveCleared -= Celebrate;
            if (playerHealth) playerHealth.Died -= Celebrate;
        }

        public void Celebrate()
        {
            if (health == null || !health.IsDead) animator.SetTrigger(CelebrateId);
        }

        /// <summary>The K.O.-screen pose: arms up, laughing, held until he moves. Falls back to Celebrate on
        /// controllers without a Victory trigger.</summary>
        public void Victory()
        {
            if (health != null && health.IsDead) return;
            animator.ResetTrigger(HurtId);
            animator.ResetTrigger(CelebrateId);   // a wave-clear cheer can fire on the same frame; the pose wins
            animator.SetTrigger(HasParam(VictoryId) ? VictoryId : CelebrateId);
        }

        bool HasParam(int id)
        {
            foreach (var p in animator.parameters) if (p.nameHash == id) return true;
            return false;
        }

        /// <summary>Holds the getting-up pose at <paramref name="u"/> (0 = lying where he fell, 1 = on his feet, arms up
        /// in the light). Call with 0 first. Without a Rise state the fall plays backwards instead.</summary>
        public void PoseRise(float u)
        {
            u = Mathf.Clamp01(u);
            if (u <= 0f)
                foreach (var p in animator.parameters)
                    if (p.type == AnimatorControllerParameterType.Trigger) animator.ResetTrigger(p.nameHash);
            animator.SetBool(DeadId, false);
            animator.speed = 0f;
            if (animator.HasState(0, RiseState)) animator.Play(RiseState, 0, u * RisePeak);
            else animator.Play(DieState, 0, 1f - u);
        }

        /// <summary>He's back: the rest of the Rise clip plays (the light fading off him), then he stands ready.</summary>
        public void FinishRise()
        {
            animator.speed = 1f;
            if (animator.HasState(0, RiseState)) animator.Play(RiseState, 0, RisePeak);
            else animator.Play(animator.HasState(0, StandState) ? StandState : IdleState, 0, 0f);
        }

        readonly System.Collections.Generic.Dictionary<string, float> clipLengths = new();

        // Length of the clip a trigger plays, found by name (e.g. "Kiss" -> Felipe_Kiss). Falls back to the attack clip.
        float ClipLength(string trigger)
        {
            if (clipLengths.TryGetValue(trigger, out float len)) return len;
            len = attackClipLength;
            foreach (var clip in animator.runtimeAnimatorController.animationClips)
                if (clip.name.EndsWith("_" + trigger)) { len = clip.length; break; }
            return clipLengths[trigger] = len;
        }

        void OnAttack(AttackData atk)
        {
            // Stretch/squash the attack's clip to fit this attack's total duration.
            string trigger = string.IsNullOrEmpty(atk.animTrigger) ? "Attack" : atk.animTrigger;
            float duration = Mathf.Max(0.05f, atk.startup + atk.active + atk.recovery);
            animator.SetFloat(AttackSpeedId, (trigger == "Attack" ? attackClipLength : ClipLength(trigger)) / duration);
            animator.ResetTrigger(HurtId);
            animator.SetTrigger(trigger == "Attack" ? AttackId : Animator.StringToHash(trigger));
        }

        void LateUpdate()
        {
            if (mover == null) return;
            float speed = mover.IsStunned ? 0f : mover.Velocity.magnitude;
            if (speedSmoothing > 0f) speed = shownSpeed = Mathf.SmoothDamp(shownSpeed, speed, ref shownSpeedVel, speedSmoothing);
            animator.SetFloat(SpeedId, speed);

            // Keep the last horizontal facing when moving straight up/down.
            float fx = mover.Facing.x;
            if (Mathf.Abs(fx) <= 0.1f) return;
            bool flip = artFacesRight ? fx < 0f : fx > 0f;
            if (flipRoot)
            {
                var sc = flipRoot.localScale;
                sc.x = Mathf.Abs(sc.x) * (flip ? -1f : 1f);
                flipRoot.localScale = sc;
            }
            else sprite.flipX = flip;
        }
    }
}

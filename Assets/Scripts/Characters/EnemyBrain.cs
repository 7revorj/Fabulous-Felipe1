using UnityEngine;

namespace Ghastly
{
    /// <summary>
    /// Enemy AI: chase, line up, attack, cool down. Hitstun pauses it.
    /// Melee enemies (horizontalAttacks) step into a lane level with the player and swing sideways, beat-'em-up style,
    /// so the hit area matches the side-on art. The attack's own startup is the wind-up; the body is tinted for its duration.
    /// </summary>
    [RequireComponent(typeof(TopDownMover), typeof(MeleeAttacker), typeof(Health))]
    public class EnemyBrain : MonoBehaviour
    {
        enum State { Idle, Chase, Windup, Attacking, Leaping, Breathing, Cooldown }

        [SerializeField] float aggroRange = 12f;
        [Tooltip("Start the attack when the target is this close (horizontally, for lane attackers).")]
        [SerializeField] float attackRange = 1.3f;
        [Tooltip("Extra pause before the attack starts. The attack's own startup is the main wind-up; 0 is fine.")]
        [SerializeField] float windup = 0.35f;
        [SerializeField] float cooldown = 0.9f;
        [SerializeField] float corpseTime = 0.6f;
        [Tooltip("Ranged enemies: back away between attacks when the target is closer than this. 0 = off.")]
        [SerializeField] float retreatRange;

        [Header("Lane attacks (melee)")]
        [Tooltip("Line up level with the target and attack left/right only.")]
        [SerializeField] bool horizontalAttacks;
        [Tooltip("How level (vertical distance) the enemy must be with the target to start the attack.")]
        [SerializeField] float laneTolerance = 0.2f;
        [Tooltip("Never start a swing closer than this (horizontally); back up a little instead.")]
        [SerializeField] float minAttackDistance = 0.55f;

        [Tooltip("With a LeapAttack: when the leap is this close to ready, back off to leaping distance instead of closing in.")]
        [SerializeField] float leapStalkTime = 1.2f;

        [Header("Telegraph")]
        [Tooltip("Tinted while winding up so players can read the attack.")]
        [SerializeField] SpriteRenderer telegraph;
        [SerializeField] Color telegraphColor = new(1f, 0.85f, 0.2f);

        public static int Alive { get; private set; }

        /// <summary>Hold still and do nothing (e.g. during a boss phase change). Resumes from a short cooldown.</summary>
        public bool Paused
        {
            get => paused;
            set { if (paused && !value) EnterState(State.Cooldown, cooldown * 0.5f); paused = value; }
        }
        bool paused;

        TopDownMover mover;
        MeleeAttacker attacker;
        LeapAttack leap;   // optional jump attack, used from mid range
        FireBreath breath; // optional fire breath (the enraged gargoyle), used down the lane
        Health health;
        Health target;
        State state;
        float stateTimer;
        Color baseColor;

        void Awake()
        {
            mover = GetComponent<TopDownMover>();
            attacker = GetComponent<MeleeAttacker>();
            health = GetComponent<Health>();
            health.Died += OnDied;
            leap = GetComponent<LeapAttack>();
            breath = GetComponent<FireBreath>();
            health.Damaged += _ =>
            {
                if (health.HasSuperArmor) return;
                // A leap can only be interrupted during its crouch; once airborne/landing it carries on.
                if (state == State.Leaping && !leap.Interrupt()) return;
                EnterState(State.Cooldown, cooldown * 0.5f);
            };
            if (leap)
            {
                leap.LeapStarted += () => SetTelegraph(true);
                leap.TookOff += () => SetTelegraph(false);
                leap.LeapEnded += () => SetTelegraph(false);
            }
            if (breath)
            {
                breath.Started += () => SetTelegraph(true);
                breath.Fired += () => SetTelegraph(false);
                breath.Ended += () => SetTelegraph(false);
            }
            if (telegraph) baseColor = telegraph.color;

            attacker.AttackStarted += _ => SetTelegraph(true);
            attacker.AttackActive += _ => SetTelegraph(false);
            attacker.AttackEnded += () => SetTelegraph(false);
        }

        void OnEnable() => Alive++;
        void OnDisable() => Alive--;

        void Start()
        {
            var player = GameObject.FindWithTag("Player");
            if (player) target = player.GetComponent<Health>();
        }

        void SetTelegraph(bool on)
        {
            if (telegraph) telegraph.color = on ? telegraphColor : baseColor;
        }

        void EnterState(State s, float time = 0f)
        {
            if (state == State.Windup && s != State.Attacking) SetTelegraph(false);
            state = s;
            stateTimer = time;
        }

        void Update()
        {
            if (health.IsDead) return;
            if (target == null || target.IsDead) { mover.Stop(); return; }
            if (paused) { mover.Stop(); return; }

            Vector2 toTarget = target.transform.position - transform.position;
            float dist = toTarget.magnitude;
            stateTimer -= Time.deltaTime;

            if (state == State.Leaping)
            {
                if (!leap.IsBusy) EnterState(State.Cooldown, cooldown * 0.5f);
                return;
            }
            if (state == State.Breathing)
            {
                if (!breath.IsBusy) EnterState(State.Cooldown, cooldown * 0.5f);
                return;
            }
            if (mover.IsStunned) { mover.Stop(); return; }

            switch (state)
            {
                case State.Idle:
                    mover.Stop();
                    if (dist < aggroRange) EnterState(State.Chase);
                    break;

                case State.Chase:
                    if (breath && breath.CanBreathe(toTarget))
                    {
                        breath.Begin(target.transform);
                        EnterState(State.Breathing);
                        break;
                    }
                    if (leap && leap.CanLeap(dist))
                    {
                        leap.Begin(target.transform);
                        EnterState(State.Leaping);
                        break;
                    }
                    // Leap almost ready: stalk at leaping distance instead of closing to claw range.
                    if (leap && !leap.IsBusy && leap.ReadyIn > 0f && leap.ReadyIn < leapStalkTime && dist < leap.MinRange + 0.5f)
                    {
                        mover.Move(-toTarget.normalized * 0.6f);
                        mover.FaceTowards(new Vector2(Mathf.Sign(toTarget.x), 0f));
                        break;
                    }
                    if (horizontalAttacks ? ChaseLane(toTarget) : ChaseDirect(toTarget, dist))
                    {
                        mover.Stop();
                        mover.FaceTowards(AttackDirection(toTarget));
                        if (windup > 0f) { EnterState(State.Windup, windup); SetTelegraph(true); }
                        else StartAttack();
                    }
                    break;

                case State.Windup:
                    mover.Stop();
                    mover.FaceTowards(AttackDirection(toTarget));
                    if (stateTimer <= 0f) StartAttack();
                    break;

                case State.Attacking:
                    if (!attacker.IsAttacking) EnterState(State.Cooldown, cooldown);
                    break;

                case State.Cooldown:
                    if (attacker.IsAttacking) break;
                    if (retreatRange > 0f && dist < retreatRange) mover.Move(-toTarget.normalized);
                    else mover.Stop();
                    if (stateTimer <= 0f) EnterState(State.Chase);
                    break;
            }
        }

        void StartAttack()
        {
            if (attacker.TryAttack()) EnterState(State.Attacking);
            else EnterState(State.Cooldown, cooldown * 0.5f);
        }

        Vector2 AttackDirection(Vector2 toTarget) =>
            horizontalAttacks ? new Vector2(toTarget.x >= 0f ? 1f : -1f, 0f) : toTarget;

        bool ChaseDirect(Vector2 toTarget, float dist)
        {
            mover.Move(toTarget.normalized);
            return dist <= attackRange;
        }

        // Move to a spot level with the target, at striking distance on whichever side we're already on.
        bool ChaseLane(Vector2 toTarget)
        {
            float dx = -toTarget.x, dy = -toTarget.y;          // our offset from the target
            float side = dx >= 0f ? 1f : -1f;
            float standOff = Mathf.Max(minAttackDistance, attackRange * 0.8f);
            Vector2 targetPos = target.transform.position;
            if (SlotBlocked(targetPos + new Vector2(side * standOff, 0f))) side = -side;   // wall/crate there: use the other side
            Vector2 slot = new(side * standOff, 0f);
            Vector2 toSlot = slot - new Vector2(dx, dy);

            bool level = Mathf.Abs(dy) <= laneTolerance;
            bool inReach = Mathf.Abs(dx) <= attackRange && Mathf.Abs(dx) >= minAttackDistance;
            if (level && inReach) return true;

            // Ease in as we arrive so we don't jitter around the slot.
            mover.Move(Vector2.ClampMagnitude(toSlot / 0.6f, 1f));
            return false;
        }

        static readonly System.Collections.Generic.List<Collider2D> probe = new();

        // True if level geometry (anything without a Rigidbody2D) occupies the spot.
        static bool SlotBlocked(Vector2 pos)
        {
            var filter = ContactFilter2D.noFilter;
            filter.useTriggers = false;
            int n = Physics2D.OverlapCircle(pos, 0.35f, filter, probe);
            for (int i = 0; i < n; i++) if (probe[i].attachedRigidbody == null) return true;
            return false;
        }

        void OnDied()
        {
            mover.Stop();
            attacker.Cancel();
            if (breath) breath.Cancel();
            foreach (var c in GetComponentsInChildren<Collider2D>()) c.enabled = false;
            Destroy(gameObject, corpseTime);
            enabled = false;
        }
    }
}

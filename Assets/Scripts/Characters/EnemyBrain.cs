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
        [Tooltip("Drops a lipstick or disco ball on death (HealthPickup's odds; bosses always drop). Off for the gargoyle.")]
        [SerializeField] bool dropsLoot = true;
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

        [Header("Movement feel (0/off = the original snappy behaviour)")]
        [Tooltip("Seconds to ease the move direction toward where the AI wants to go, so it curves instead of snapping.")]
        [SerializeField] float steerSmoothing;
        [Tooltip("While chasing, keep facing the target instead of turning to face every step. Turns only when the target is clearly on the other side.")]
        [SerializeField] bool faceTarget;
        [Tooltip("How far (horizontally) the target must be on the other side before turning around.")]
        [SerializeField] float turnDeadzone = 0.5f;
        [Tooltip("Minimum seconds between turning around.")]
        [SerializeField] float turnDelay = 0.4f;
        [Tooltip("Lane attackers: stick with the chosen side of the target for at least this long before switching.")]
        [SerializeField] float sideCommit;

        [Header("Telegraph")]
        [Tooltip("Tinted while winding up so players can read the attack.")]
        [SerializeField] SpriteRenderer telegraph;
        [SerializeField] Color telegraphColor = new(1f, 0.85f, 0.2f);

        public static int Alive { get; private set; }
        /// <summary>Scales the rest between attacks (a boss phase can make him attack more often).</summary>
        public float CooldownScale { get; set; } = 1f;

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
        Vector2 steer, steerVel;    // smoothed move direction
        float faceSign = 1f, lastTurn = -99f;
        float laneSide, laneSideSince;
        bool stalking;
        Color baseColor;

        void Awake()
        {
            mover = GetComponent<TopDownMover>();
            attacker = GetComponent<MeleeAttacker>();
            health = GetComponent<Health>();
            health.Died += OnDied;
            BodyHurtbox.Ensure(gameObject);   // kisses hit what looks like him, legs included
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
            faceSign = mover.Facing.x < 0f ? -1f : 1f;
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
                    // Leap almost ready: stalk at leaping distance instead of closing to claw range. Once stalking, hold a
                    // distance band until the leap is ready, rather than flip-flopping between backing off and closing in.
                    bool wantStalk = leap && !leap.IsBusy && leap.ReadyIn > 0f && leap.ReadyIn < leapStalkTime;
                    if (wantStalk && (stalking || dist < leap.MinRange + 0.5f))
                    {
                        stalking = true;
                        float near = leap.MinRange + 0.3f, far = leap.MinRange + 1.3f;
                        Vector2 dir = dist < near ? -toTarget.normalized * 0.6f : dist > far ? toTarget.normalized * 0.5f : Vector2.zero;
                        Steer(dir);
                        FaceHorizontally(toTarget, immediate: !faceTarget);
                        break;
                    }
                    stalking = false;
                    if (horizontalAttacks ? ChaseLane(toTarget) : ChaseDirect(toTarget, dist))
                    {
                        Halt();
                        FaceAttack(toTarget);
                        if (windup > 0f) { EnterState(State.Windup, windup); SetTelegraph(true); }
                        else StartAttack();
                    }
                    break;

                case State.Windup:
                    Halt();
                    FaceAttack(toTarget);
                    if (stateTimer <= 0f) StartAttack();
                    break;

                case State.Attacking:
                    if (!attacker.IsAttacking) EnterState(State.Cooldown, cooldown * CooldownScale);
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

        // Move with optional easing. With faceTarget on, facing is then set toward the target (with hysteresis).
        void Steer(Vector2 dir)
        {
            if (steerSmoothing > 0f)
            {
                steer = Vector2.SmoothDamp(steer, dir, ref steerVel, steerSmoothing);
                if (dir == Vector2.zero && steer.sqrMagnitude < 0.0004f) steer = Vector2.zero;
            }
            else steer = dir;
            mover.Move(steer);
        }

        void Halt()
        {
            steer = steerVel = Vector2.zero;
            mover.Stop();
        }

        // Turn to face the target horizontally: only once it's clearly on the other side, and not too often.
        void FaceHorizontally(Vector2 toTarget, bool immediate)
        {
            float want = toTarget.x >= 0f ? 1f : -1f;
            if (want != faceSign && (immediate || (Mathf.Abs(toTarget.x) > turnDeadzone && Time.time - lastTurn >= turnDelay)))
            {
                faceSign = want;
                lastTurn = Time.time;
            }
            mover.FaceTowards(new Vector2(faceSign, 0f));
        }

        void FaceAttack(Vector2 toTarget)
        {
            Vector2 d = AttackDirection(toTarget);
            mover.FaceTowards(d);
            if (Mathf.Abs(d.x) > 0.1f && Mathf.Sign(d.x) != faceSign) { faceSign = Mathf.Sign(d.x); lastTurn = Time.time; }
        }

        Vector2 AttackDirection(Vector2 toTarget) =>
            horizontalAttacks ? new Vector2(toTarget.x >= 0f ? 1f : -1f, 0f) : toTarget;

        bool ChaseDirect(Vector2 toTarget, float dist)
        {
            Steer(toTarget.normalized);
            if (faceTarget) FaceHorizontally(toTarget, false);
            return dist <= attackRange;
        }

        // Move to a spot level with the target, at striking distance on whichever side we're already on.
        bool ChaseLane(Vector2 toTarget)
        {
            float dx = -toTarget.x, dy = -toTarget.y;          // our offset from the target
            float standOff = Mathf.Max(minAttackDistance, attackRange * 0.8f);
            Vector2 targetPos = target.transform.position;
            float nearSide = dx >= 0f ? 1f : -1f;
            bool canSwitch = sideCommit <= 0f || Time.time - laneSideSince >= sideCommit;
            // Keep the chosen side until the target has clearly moved past us (or the commitment has run out).
            if (laneSide == 0f || (nearSide != laneSide && canSwitch && (sideCommit <= 0f || Mathf.Abs(dx) > 1f)))
            {
                laneSide = nearSide;
                laneSideSince = Time.time;
            }
            float side = laneSide;
            if (SlotBlocked(targetPos + new Vector2(side * standOff, 0f)))   // wall/crate there: use the other side
            {
                side = -side;
                if (canSwitch) { laneSide = side; laneSideSince = Time.time; }
            }
            Vector2 slot = new(side * standOff, 0f);
            Vector2 toSlot = slot - new Vector2(dx, dy);

            bool level = Mathf.Abs(dy) <= laneTolerance;
            bool inReach = Mathf.Abs(dx) <= attackRange && Mathf.Abs(dx) >= minAttackDistance;
            if (level && inReach) return true;

            // Ease in as we arrive so we don't jitter around the slot.
            Steer(Vector2.ClampMagnitude(toSlot / 0.6f, 1f));
            if (faceTarget) FaceHorizontally(toTarget, false);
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
            if (dropsLoot) HealthPickup.TryDrop(transform.position, health.HasSuperArmor);   // maybe a lipstick; bosses drop a disco ball
            Destroy(gameObject, corpseTime);
            enabled = false;
        }
    }
}

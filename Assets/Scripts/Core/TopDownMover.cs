using UnityEngine;

namespace Ghastly
{
    /// <summary>
    /// Rigidbody2D-based top-down movement. Owners call Move() each frame with a desired direction;
    /// knockback and dashes temporarily override that.
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D))]
    public class TopDownMover : MonoBehaviour
    {
        [SerializeField] float moveSpeed = 5f;
        [SerializeField] float acceleration = 60f;
        [Tooltip("How fast knockback velocity bleeds off (units/s²).")]
        [SerializeField] float knockbackDrag = 30f;

        public Vector2 Facing { get; private set; } = Vector2.down;
        public bool IsStunned => Time.time < stunnedUntil;
        public bool IsDashing => Time.time < dashUntil;
        public Vector2 Velocity => body.linearVelocity;

        /// <summary>Scales normal movement (e.g. slowed while attacking).</summary>
        public float SpeedMultiplier { get; set; } = 1f;
        public bool FacingLocked { get; set; }

        Rigidbody2D body;
        Health health;
        Vector2 desired;
        Vector2 knockback;
        Vector2 dashVelocity;
        float stunnedUntil, dashUntil;

        void Awake()
        {
            body = GetComponent<Rigidbody2D>();
            body.gravityScale = 0f;
            body.freezeRotation = true;
            body.interpolation = RigidbodyInterpolation2D.Interpolate;

            health = GetComponent<Health>();
            if (health != null) health.Damaged += OnDamaged;
        }

        void OnDestroy()
        {
            if (health != null) health.Damaged -= OnDamaged;
        }

        /// <summary>True while something (the mouse, a right stick) is aiming: facing follows the aim, not movement, so the
        /// owner can strafe.</summary>
        public bool Aiming { get; private set; }
        Vector2 aim = Vector2.right;

        public void Move(Vector2 direction)
        {
            desired = Vector2.ClampMagnitude(direction, 1f);
            if (!FacingLocked && !Aiming && desired.sqrMagnitude > 0.01f) Facing = desired.normalized;
        }

        /// <summary>Face this way regardless of movement (until ClearAim). Ignored while an attack has facing locked.</summary>
        public void SetAim(Vector2 direction)
        {
            if (direction.sqrMagnitude < 0.0001f) return;
            aim = direction.normalized;
            Aiming = true;
            if (!FacingLocked) Facing = aim;
        }

        /// <summary>Stop aiming: facing follows movement again.</summary>
        public void ClearAim() => Aiming = false;

        /// <summary>Turn to the current aim now, even mid-combo (each new attack re-aims before it locks facing).</summary>
        public void FaceAim()
        {
            if (Aiming) Facing = aim;
        }

        public void FaceTowards(Vector2 direction)
        {
            if (direction.sqrMagnitude > 0.0001f) Facing = direction.normalized;
        }

        public void Stop() => desired = Vector2.zero;

        public void ApplyKnockback(Vector2 velocity, float stun)
        {
            knockback = velocity;
            dashUntil = 0f;
            stunnedUntil = Mathf.Max(stunnedUntil, Time.time + stun);
        }

        public void Dash(Vector2 direction, float speed, float duration)
        {
            if (direction.sqrMagnitude < 0.01f) direction = Facing;
            dashVelocity = direction.normalized * speed;
            Facing = direction.normalized;
            dashUntil = Time.time + duration;
        }

        /// <summary>A short forward push, used by attacks to step into the swing.</summary>
        public void Lunge(float speed) => knockback = Facing * speed;

        void OnDamaged(DamageInfo info)
        {
            if (health.HasSuperArmor) knockback = info.Knockback * 0.15f;   // a nudge, no stun
            else ApplyKnockback(info.Knockback, info.HitStun);
        }

        void FixedUpdate()
        {
            if (IsDashing)
            {
                body.linearVelocity = dashVelocity;
                return;
            }

            Vector2 target = IsStunned ? Vector2.zero : desired * (moveSpeed * SpeedMultiplier);
            Vector2 walk = Vector2.MoveTowards(body.linearVelocity - knockback, target, acceleration * Time.fixedDeltaTime);
            knockback = Vector2.MoveTowards(knockback, Vector2.zero, knockbackDrag * Time.fixedDeltaTime);
            body.linearVelocity = walk + knockback;
        }
    }
}

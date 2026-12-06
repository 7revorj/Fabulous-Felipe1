using UnityEngine;

namespace Ghastly
{
    /// <summary>
    /// The club bouncer's move: when his (light) attack connects, he grabs the target instead of just hitting it,
    /// holds them in front of him, then hurls them across the floor for a big hit.
    /// The held target is kept stunned (so it can't attack or dash) and pinned at his hands. The brain is paused while
    /// he holds; it resumes from a short cooldown after the throw. Hitting him (or him dying) drops the target.
    /// Needs a MeleeAttacker; the animator gets a "Hold" trigger on the grab and "Throw" as the throw comes out.
    /// </summary>
    [RequireComponent(typeof(MeleeAttacker), typeof(TopDownMover))]
    public class GrabThrow : MonoBehaviour
    {
        [SerializeField] float holdTime = 0.85f;
        [Tooltip("Where the held target sits, along facing.")]
        [SerializeField] float holdDistance = 0.6f;
        [Header("Throw")]
        [SerializeField] int throwDamage = 14;
        [SerializeField] float throwSpeed = 15f;
        [SerializeField] float throwStun = 0.65f;
        [SerializeField] float throwHitStop = 0.08f;
        [Tooltip("Animator on the sprite; gets the Hold and Throw triggers.")]
        [SerializeField] Animator animator;

        public bool IsHolding => held != null;

        static readonly int HoldId = Animator.StringToHash("Hold");
        static readonly int ThrowId = Animator.StringToHash("Throw");

        MeleeAttacker attacker;
        TopDownMover mover;
        EnemyBrain brain;
        Health health;
        Health held;
        TopDownMover heldMover;
        Rigidbody2D heldBody;
        float releaseAt;
        float side = 1f;

        void Awake()
        {
            attacker = GetComponent<MeleeAttacker>();
            mover = GetComponent<TopDownMover>();
            brain = GetComponent<EnemyBrain>();
            health = GetComponent<Health>();
            if (!animator) animator = GetComponentInChildren<Animator>();
            attacker.Hit += OnHit;
            if (health)
            {
                health.Damaged += _ => Drop();
                health.Died += Drop;
            }
        }

        void OnHit(Health target)
        {
            if (held || target.IsDead || !target.TryGetComponent(out heldMover)) return;
            held = target;
            heldBody = target.GetComponent<Rigidbody2D>();
            side = mover.Facing.x < 0f ? -1f : 1f;
            releaseAt = Time.time + holdTime;
            attacker.Cancel();          // the grab replaces the rest of the swing
            if (brain) brain.Paused = true;
            mover.Stop();
            mover.FacingLocked = true;
            held.Died += Drop;
            if (animator) animator.SetTrigger(HoldId);
            Sfx.Play("slam", 0.5f, 1.3f);
        }

        void FixedUpdate()
        {
            if (!held) return;
            if (held.IsDead) { Drop(); return; }
            mover.Stop();
            heldMover.ApplyKnockback(Vector2.zero, 0.15f);   // keeps them stunned: no moving, attacking or dashing
            Vector2 hands = (Vector2)transform.position + new Vector2(side * holdDistance, 0f);
            if (heldBody) heldBody.MovePosition(Vector2.Lerp(heldBody.position, hands, 0.5f));
            if (Time.time >= releaseAt) Throw();
        }

        void Throw()
        {
            var target = held;
            Release();
            if (animator) animator.SetTrigger(ThrowId);
            Sfx.Play("enemy_swing", 0.8f, 0.8f);
            Vector2 dir = new(side, 0f);
            var info = new DamageInfo { Amount = throwDamage, Knockback = dir * throwSpeed, HitStun = throwStun, Source = gameObject };
            // If something still has them untouchable, they get thrown anyway, just unhurt.
            if (!target.TakeDamage(info)) heldMover.ApplyKnockback(info.Knockback, throwStun);
            else Sfx.Play("ko_hit", 0.8f);
            HitStop.Freeze(throwHitStop);
            heldMover = null; heldBody = null;
        }

        void Drop()
        {
            if (!held) return;
            Release();
            if (animator) animator.ResetTrigger(HoldId);
            heldMover = null; heldBody = null;
        }

        void Release()
        {
            if (held) held.Died -= Drop;
            held = null;
            mover.FacingLocked = false;
            if (brain && !health.IsDead) brain.Paused = false;
        }
    }
}

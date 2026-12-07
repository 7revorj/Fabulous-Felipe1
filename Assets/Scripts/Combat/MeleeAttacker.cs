using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Ghastly
{
    [Serializable]
    public class AttackData
    {
        public string name = "Jab";
        public int damage = 10;
        public float knockback = 6f;
        public float hitStun = 0.25f;
        [Header("Timing (seconds)")]
        public float startup = 0.08f;
        public float active = 0.08f;
        public float recovery = 0.18f;
        [Header("Hit area")]
        public float range = 0.8f;     // distance of the hit area's centre from the attacker, along facing
        public float radius = 0.6f;
        [Tooltip("If non-zero, hit with a box instead of the circle: x = reach along facing, y = depth.")]
        public Vector2 boxSize;
        [Header("Feel")]
        public float lunge = 3f;       // forward step as the strike comes out
        [Tooltip("Lunge the moment the attack starts (before startup) instead of when the strike comes out.")]
        public bool lungeAtStart;
        public float hitStop = 0.05f;  // freeze-frame on hit
        [Header("Projectile (optional: replaces the hit area)")]
        public Projectile projectile;
        public float projectileSpeed = 10f;
        public float projectileRange = 9f;
        [Tooltip("Spawn point relative to the attacker, along facing (x) and up (y).")]
        public Vector2 muzzleOffset = new(0.5f, 0f);
        [Tooltip("Animator trigger this attack plays. Empty = \"Attack\".")]
        public string animTrigger;
        [Header("Effects (optional)")]
        [Tooltip("Held by the attacker through the startup (e.g. a bubble being blown); removed when the strike comes out or the attack is interrupted.")]
        public GameObject windupEffect;
        [Tooltip("Where the windup effect sits: x along the facing side, y up.")]
        public Vector2 effectOffset;
        [Tooltip("Spawned in the world when the strike comes out, where the windup effect was (e.g. the bubble's pop).")]
        public GameObject activeEffect;
        [Tooltip("Don't show the attacker's slash visual for this attack (it has its own effect).")]
        public bool hideSlash;
    }

    /// <summary>
    /// Runs an attack combo: startup → active (overlap checks, or fire a projectile) → recovery,
    /// with input buffering so a press during an attack chains into the next one.
    /// </summary>
    public class MeleeAttacker : MonoBehaviour
    {
        [SerializeField] AttackData[] combo = { new AttackData() };
        [Tooltip("Standalone moves on their own buttons (e.g. a ranged attack), started with TrySpecial(index). They don't chain.")]
        [SerializeField] AttackData[] specials = { };
        [Tooltip("Movement speed multiplier while attacking.")]
        [SerializeField] float moveMultiplierWhileAttacking = 0.2f;
        [Tooltip("Optional visual shown on the hit area while the attack is active.")]
        [SerializeField] SpriteRenderer slashVisual;
        [Tooltip("Grow and fade the slash visual over the strike. Off = steady at full size.")]
        [SerializeField] bool animateSlash = true;

        public bool IsAttacking => routine != null;
        public int ComboIndex { get; private set; }
        public event Action<AttackData> AttackStarted;   // wind-up begins
        public event Action<AttackData> AttackActive;    // strike comes out
        public event Action AttackEnded;                 // finished or interrupted
        public event Action<Health> Hit;

        TopDownMover mover;
        Health health;
        Coroutine routine;
        bool buffered;
        bool runningSpecial;
        GameObject windup;
        float side = 1f;   // last horizontal facing, for placing effects on the side the art faces
        readonly List<Collider2D> overlaps = new();
        readonly HashSet<Health> alreadyHit = new();
        ContactFilter2D filter;

        void Awake()
        {
            mover = GetComponent<TopDownMover>();
            health = GetComponent<Health>();
            if (health != null) health.Damaged += _ => { if (!health.HasSuperArmor) Cancel(); };   // getting hit interrupts
            filter = ContactFilter2D.noFilter;
            filter.useTriggers = false;
            if (slashVisual) slashVisual.enabled = false;
        }

        /// <summary>Request an attack. Returns true if it started or was buffered.</summary>
        public bool TryAttack()
        {
            if (combo.Length == 0 || (health != null && health.IsDead)) return false;
            if (mover != null && (mover.IsStunned || mover.IsDashing)) return false;

            if (IsAttacking)
            {
                if (runningSpecial) return false;
                buffered = ComboIndex < combo.Length - 1;
                return buffered;
            }
            routine = StartCoroutine(Run(0, combo[0]));
            return true;
        }

        public int SpecialCount => specials != null ? specials.Length : 0;

        /// <summary>Start special move <paramref name="index"/> if idle. Returns true if it started.</summary>
        public bool TrySpecial(int index)
        {
            if (index < 0 || index >= SpecialCount || specials[index] == null) return false;
            if (IsAttacking || (health != null && health.IsDead)) return false;
            if (mover != null && (mover.IsStunned || mover.IsDashing)) return false;
            routine = StartCoroutine(Run(-1, specials[index]));
            return true;
        }

        void Update()
        {
            if (mover && Mathf.Abs(mover.Facing.x) > 0.1f) side = Mathf.Sign(mover.Facing.x);
        }

        void ClearWindup()
        {
            if (windup) Destroy(windup);
            windup = null;
        }

        void PlayActiveSound(AttackData atk)
        {
            bool player = health && health.Team == Team.Player;
            if (atk.animTrigger == "Kiss") Sfx.PlayNext("kiss", 0.8f, 1f, 0.06f);   // a different take each time
            else if (atk.animTrigger == "Bubble") Sfx.Play("bubble_pop");
            else if (atk.projectile) Sfx.Play("shoot", 0.55f, 1f, 0.08f);
            else Sfx.Play(player ? "swing" : "enemy_swing", player ? 0.7f : 0.5f, 1f, 0.1f);
        }

        public void Cancel()
        {
            bool wasAttacking = routine != null;
            if (routine != null) StopCoroutine(routine);
            routine = null;
            buffered = false;
            runningSpecial = false;
            ClearWindup();
            if (slashVisual) slashVisual.enabled = false;
            if (mover) { mover.SpeedMultiplier = 1f; mover.FacingLocked = false; }
            if (wasAttacking) AttackEnded?.Invoke();
        }

        // index: position in the combo, or -1 for the special (which never chains).
        IEnumerator Run(int index, AttackData atk)
        {
            ComboIndex = Mathf.Max(0, index);
            runningSpecial = index < 0;
            buffered = false;
            if (mover) mover.FaceAim();   // each hit of a combo goes where the player is aiming now
            if (mover && Mathf.Abs(mover.Facing.x) > 0.1f) side = Mathf.Sign(mover.Facing.x);
            ClearWindup();
            if (atk.windupEffect)
            {
                windup = Instantiate(atk.windupEffect, transform);
                windup.transform.localPosition = new Vector3(atk.effectOffset.x * side, atk.effectOffset.y, 0f);
            }
            AttackStarted?.Invoke(atk);
            if (atk.animTrigger == "Bubble") Sfx.Play("bubble_blow", 0.8f);

            if (mover) { mover.SpeedMultiplier = moveMultiplierWhileAttacking; mover.FacingLocked = true; }
            if (mover && atk.lungeAtStart && atk.lunge > 0f) mover.Lunge(atk.lunge);

            yield return new WaitForSeconds(atk.startup);

            AttackActive?.Invoke(atk);
            PlayActiveSound(atk);
            if (atk.activeEffect || windup)
            {
                Vector3 at = windup ? windup.transform.position : (Vector3)HitCenter(atk) + Vector3.up * atk.effectOffset.y;
                ClearWindup();
                if (atk.activeEffect) Instantiate(atk.activeEffect, at, Quaternion.identity);
            }
            if (mover && !atk.lungeAtStart && atk.lunge > 0f) mover.Lunge(atk.lunge);
            float start = Time.time, end = start + atk.active;
            if (atk.projectile != null)
            {
                Fire(atk);
                yield return new WaitForSeconds(atk.active);
            }
            else
            {
                alreadyHit.Clear();
                if (slashVisual) slashVisual.enabled = !atk.hideSlash;
                do
                {
                    PlaceSlash(atk, Mathf.InverseLerp(start, end, Time.time));
                    Sweep(atk);
                    yield return new WaitForFixedUpdate();
                } while (Time.time < end);
                if (slashVisual) slashVisual.enabled = false;
            }

            // Recovery: a buffered press chains into the next attack once recovery has begun.
            end = Time.time + atk.recovery;
            while (Time.time < end)
            {
                if (buffered && index >= 0 && index < combo.Length - 1)
                {
                    routine = StartCoroutine(Run(index + 1, combo[index + 1]));
                    yield break;
                }
                yield return null;
            }

            routine = null;
            ComboIndex = 0;
            runningSpecial = false;
            if (mover) { mover.SpeedMultiplier = 1f; mover.FacingLocked = false; }
            AttackEnded?.Invoke();
        }

        void Fire(AttackData atk)
        {
            Vector2 facing = mover ? mover.Facing : Vector2.right;
            Vector2 origin = (Vector2)transform.position + facing * atk.muzzleOffset.x + Vector2.up * atk.muzzleOffset.y;
            var shot = Instantiate(atk.projectile, origin, Quaternion.identity);
            shot.Launch(facing * atk.projectileSpeed, atk.projectileRange, new DamageInfo
            {
                Amount = atk.damage,
                Knockback = facing * atk.knockback,
                HitStun = atk.hitStun,
                Source = gameObject,
            }, health ? health.Team : Team.Neutral);
        }

        Vector2 HitCenter(AttackData atk)
        {
            Vector2 facing = mover ? mover.Facing : Vector2.right;
            return (Vector2)transform.position + facing * atk.range;
        }

        // Places the slash over the hit area, turned to face the swing, fading out as the strike ends.
        void PlaceSlash(AttackData atk, float t)
        {
            if (!slashVisual) return;
            Vector2 facing = mover ? mover.Facing : Vector2.right;
            var tr = slashVisual.transform;
            tr.position = HitCenter(atk);
            tr.rotation = Quaternion.Euler(0, 0, Mathf.Atan2(facing.y, facing.x) * Mathf.Rad2Deg);
            Vector2 size = atk.boxSize != Vector2.zero ? atk.boxSize : Vector2.one * atk.radius * 2f;
            if (!animateSlash) t = 0f;
            float grow = animateSlash ? Mathf.Lerp(0.8f, 1.05f, t) : 1f;
            tr.localScale = new Vector3(size.x * grow, size.y * grow, 1f);
            if (slashBaseAlpha < 0f) slashBaseAlpha = slashVisual.color.a;
            var c = slashVisual.color;
            c.a = slashBaseAlpha * Mathf.Lerp(1f, 0.25f, t);
            slashVisual.color = c;
        }

        float slashBaseAlpha = -1f;

        void Sweep(AttackData atk)
        {
            Team myTeam = health ? health.Team : Team.Neutral;
            Vector2 center = HitCenter(atk);
            int count;
            if (atk.boxSize != Vector2.zero)
            {
                Vector2 facing = mover ? mover.Facing : Vector2.right;
                count = Physics2D.OverlapBox(center, atk.boxSize, Mathf.Atan2(facing.y, facing.x) * Mathf.Rad2Deg, filter, overlaps);
            }
            else count = Physics2D.OverlapCircle(center, atk.radius, filter, overlaps);
            bool landed = false;

            for (int i = 0; i < count; i++)
            {
                Health target = overlaps[i].GetComponentInParent<Health>();
                if (target == null || target == health || alreadyHit.Contains(target)) continue;
                if (!target.CanBeHitBy(myTeam)) continue;

                alreadyHit.Add(target);
                Vector2 dir = ((Vector2)target.transform.position - (Vector2)transform.position).normalized;
                if (dir == Vector2.zero) dir = mover ? mover.Facing : Vector2.right;

                target.TakeDamage(new DamageInfo
                {
                    Amount = atk.damage,
                    Knockback = dir * atk.knockback,
                    HitStun = atk.hitStun,
                    Source = gameObject,
                });
                Hit?.Invoke(target);
                landed = true;
            }

            if (landed) HitStop.Freeze(atk.hitStop);
        }

        void OnDrawGizmosSelected()
        {
            if (combo == null || combo.Length == 0) return;
            Gizmos.color = new Color(1f, 0.3f, 0.2f, 0.6f);
            Vector2 facing = Application.isPlaying && mover ? mover.Facing : Vector2.right;
            foreach (var atk in combo)
            {
                Vector2 c = (Vector2)transform.position + facing * atk.range;
                if (atk.boxSize == Vector2.zero) { Gizmos.DrawWireSphere(c, atk.radius); continue; }
                Gizmos.matrix = Matrix4x4.TRS(c, Quaternion.Euler(0, 0, Mathf.Atan2(facing.y, facing.x) * Mathf.Rad2Deg), Vector3.one);
                Gizmos.DrawWireCube(Vector3.zero, atk.boxSize);
                Gizmos.matrix = Matrix4x4.identity;
            }
        }
    }
}

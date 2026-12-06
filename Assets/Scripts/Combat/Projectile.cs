using System.Collections.Generic;
using UnityEngine;

namespace Ghastly
{
    /// <summary>
    /// A bullet travelling along the ground plane. Sweeps a circle each physics step (no tunnelling),
    /// damages the first opposing Health it touches, and stops on walls/obstacles.
    /// Ignores its shooter's team, so enemies can't shoot each other.
    /// </summary>
    public class Projectile : MonoBehaviour
    {
        [SerializeField] float radius = 0.12f;
        [Tooltip("Rotated to face the travel direction (e.g. the bullet sprite).")]
        [SerializeField] Transform visual;
        [SerializeField] float hitStop = 0.04f;
        [Tooltip("Optional effect spawned where it ends (hit, wall or out of range), at the visual's height.")]
        [SerializeField] GameObject endEffect;
        [SerializeField] string endSound;
        [Tooltip("Optional: the visual whose position the end effect uses (e.g. a raised sprite).")]
        [SerializeField] Transform effectAnchor;

        Vector2 velocity;
        float distanceLeft;
        DamageInfo damage;
        Team team;
        GameObject owner;
        ContactFilter2D filter;
        readonly List<RaycastHit2D> hits = new();

        public void Launch(Vector2 velocity, float range, DamageInfo damage, Team team)
        {
            this.velocity = velocity;
            distanceLeft = range;
            this.damage = damage;
            this.team = team;
            owner = damage.Source;
            if (visual)
                visual.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(velocity.y, velocity.x) * Mathf.Rad2Deg);
        }

        void Awake()
        {
            filter = ContactFilter2D.noFilter;
            filter.useTriggers = false;
        }

        void FixedUpdate()
        {
            float step = velocity.magnitude * Time.fixedDeltaTime;
            if (step <= 0f) return;
            Vector2 pos = transform.position;
            Vector2 dir = velocity / velocity.magnitude;

            int count = Physics2D.CircleCast(pos, radius, dir, filter, hits, step);
            hits.Sort((a, b) => a.distance.CompareTo(b.distance));
            for (int i = 0; i < count; i++)
            {
                var col = hits[i].collider;
                if (owner && col.transform.IsChildOf(owner.transform)) continue;

                var target = col.GetComponentInParent<Health>();
                if (target != null)
                {
                    if ((target.Immune || target.Shielded) && target.Team != team)
                    {   // e.g. a boss mid phase-change, or Felipe under the disco ball: the shot splashes off harmlessly
                        transform.position = hits[i].centroid;
                        End();
                        return;
                    }
                    if (!target.CanBeHitBy(team)) continue;   // allies and invulnerable (dashing) targets: fly through
                    damage.Knockback = dir * damage.Knockback.magnitude;
                    target.TakeDamage(damage);
                    HitStop.Freeze(hitStop);
                }
                transform.position = hits[i].centroid;
                End();   // hit a character or a wall/obstacle
                return;
            }

            transform.position = pos + dir * step;
            distanceLeft -= step;
            if (distanceLeft <= 0f) End();
        }

        void End()
        {
            Sfx.Play(endSound, 0.6f, 1f, 0.1f);
            if (endEffect) Instantiate(endEffect, effectAnchor ? effectAnchor.position : transform.position, Quaternion.identity);
            Destroy(gameObject);
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(transform.position, radius);
        }
    }
}

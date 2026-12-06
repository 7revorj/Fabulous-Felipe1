using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Ghastly
{
    /// <summary>
    /// Jump attack: crouch (landing spot tracks the target and is marked on the ground), take off (spot locks),
    /// fly in an arc to it, slam (area damage), then recover. Can be interrupted only during the crouch.
    /// The body can't be hit while airborne. Driven by EnemyBrain.
    /// </summary>
    [RequireComponent(typeof(TopDownMover), typeof(Rigidbody2D))]
    public class LeapAttack : MonoBehaviour
    {
        [Header("Range")]
        [SerializeField] float minRange = 2.5f;
        [SerializeField] float maxRange = 6.5f;
        [SerializeField] float cooldown = 4f;
        [Tooltip("Delay after spawning before the first leap.")]
        [SerializeField] float firstLeapDelay = 0.6f;
        [Header("Timing (seconds)")]
        [SerializeField] float windup = 0.55f;
        [SerializeField] float airTime = 0.5f;
        [SerializeField] float recovery = 0.6f;
        [Header("Arc")]
        [SerializeField] float height = 1.6f;
        [Tooltip("Hurtboxes (child colliders) stay hittable while he's lower than this off the ground; only the top of the arc dodges.")]
        [SerializeField] float hittableBelow = 0.8f;
        [Tooltip("Lifted during the jump (the visual root, not the body).")]
        [SerializeField] Transform visual;
        [SerializeField] Transform shadow;
        [Header("Slam")]
        [SerializeField] float slamRadius = 1.1f;
        [SerializeField] int damage = 16;
        [SerializeField] float knockback = 11f;
        [SerializeField] float hitStun = 0.45f;
        [SerializeField] float hitStop = 0.08f;
        [Header("Telegraph")]
        [Tooltip("Ground marker shown at the landing spot (world-space; positioned by this script).")]
        [SerializeField] SpriteRenderer marker;

        public float Windup => windup;
        public float AirTime => airTime;
        public float Recovery => recovery;
        public bool IsBusy => routine != null;
        /// <summary>Scales the time between leaps (a boss phase can make him leap more often).</summary>
        public float CooldownScale { get; set; } = 1f;
        public bool IsAirborne { get; private set; }
        public bool InWindup { get; private set; }

        public event Action LeapStarted;    // crouch begins
        public event Action TookOff;
        public event Action Landed;
        public event Action LeapEnded;      // finished or cancelled

        TopDownMover mover;
        Rigidbody2D body;
        Health health;
        Collider2D[] colliders;   // everything: off while airborne
        Collider2D[] hurtboxes;   // child colliders (no physical contact): back on near the ground
        Coroutine routine;
        float readyAt;
        Vector3 visualBase, shadowBase;
        Color markerColor;
        ContactFilter2D filter;
        readonly List<Collider2D> hits = new();

        void Awake()
        {
            mover = GetComponent<TopDownMover>();
            body = GetComponent<Rigidbody2D>();
            health = GetComponent<Health>();
            colliders = GetComponentsInChildren<Collider2D>();
            hurtboxes = System.Array.FindAll(colliders, c => c.gameObject != gameObject);
            if (visual) visualBase = visual.localPosition;
            if (shadow) shadowBase = shadow.localScale;
            if (marker)
            {
                // Lives in the world, drawn on the floor beneath every character (not inside our sorting group).
                marker.transform.SetParent(null, true);
                marker.sortingOrder = -950;
                markerColor = marker.color;
                marker.enabled = false;
            }
            filter = ContactFilter2D.noFilter;
            filter.useTriggers = false;
            readyAt = Time.time + firstLeapDelay;
        }

        public float MinRange => minRange;
        /// <summary>Seconds until the leap is off cooldown (0 if ready or busy).</summary>
        public float ReadyIn => routine != null ? 0f : Mathf.Max(0f, readyAt - Time.time);

        public bool CanLeap(float distance) =>
            routine == null && Time.time >= readyAt && distance >= minRange && distance <= maxRange;

        public void Begin(Transform target)
        {
            if (routine == null) routine = StartCoroutine(Run(target));
        }

        /// <summary>Interrupt. Only works during the crouch; returns true if the leap was cancelled.</summary>
        public bool Interrupt()
        {
            if (routine == null || !InWindup) return false;
            StopCoroutine(routine);
            Finish(cancelled: true);
            return true;
        }

        IEnumerator Run(Transform target)
        {
            InWindup = true;
            mover.Stop();
            mover.SpeedMultiplier = 0f;
            mover.FacingLocked = true;
            LeapStarted?.Invoke();

            // Crouch: the landing spot follows the target so the marker reads, then locks at takeoff.
            Vector2 landing = transform.position;
            float t = 0f;
            if (marker) marker.enabled = true;
            while (t < windup)
            {
                if (target) landing = ClampLanding(transform.position, target.position);
                FaceHorizontally(landing);
                PlaceMarker(landing, Mathf.Lerp(0.6f, 1f, t / windup), 0.25f + 0.25f * Mathf.PingPong(t * 6f, 1f));
                t += Time.deltaTime;
                yield return null;
            }

            // Take off.
            InWindup = false;
            IsAirborne = true;
            TookOff?.Invoke();
            if (health && health.HasSuperArmor) Sfx.Play("boss_leap", 1f, 1f, 0.06f); else Sfx.Play("leap", 0.8f);
            foreach (var c in colliders) c.enabled = false;     // can't be hit or blocked mid-air
            mover.enabled = false;
            body.linearVelocity = Vector2.zero;
            body.bodyType = RigidbodyType2D.Kinematic;

            Vector2 start = transform.position;
            t = 0f;
            while (t < airTime)
            {
                t += Time.fixedDeltaTime;
                float u = Mathf.Clamp01(t / airTime);
                body.MovePosition(Vector2.Lerp(start, landing, u));
                float lift = 4f * u * (1f - u) * height;
                foreach (var c in hurtboxes) c.enabled = lift < hittableBelow;
                if (visual) visual.localPosition = visualBase + Vector3.up * lift;
                if (shadow) shadow.localScale = shadowBase * Mathf.Lerp(1f, 0.6f, lift / Mathf.Max(0.01f, height));
                PlaceMarker(landing, 1f, 0.5f);
                yield return new WaitForFixedUpdate();
            }

            // Land.
            body.bodyType = RigidbodyType2D.Dynamic;
            body.position = landing;
            body.linearVelocity = Vector2.zero;
            mover.enabled = true;
            foreach (var c in colliders) c.enabled = true;
            if (visual) visual.localPosition = visualBase;
            if (shadow) shadow.localScale = shadowBase;
            IsAirborne = false;
            Slam(landing);
            Landed?.Invoke();
            if (health && health.HasSuperArmor) Sfx.Play("boss_slam", 1f, 1f, 0.06f); else Sfx.Play("slam", 0.9f);

            // Impact ring, then the recovery window.
            float r = 0f;
            while (r < recovery)
            {
                float k = Mathf.Clamp01(r / 0.25f);
                if (marker) PlaceMarker(landing, Mathf.Lerp(1f, 1.4f, k), Mathf.Lerp(0.8f, 0f, k));
                r += Time.deltaTime;
                yield return null;
            }
            Finish(cancelled: false);
        }

        void Finish(bool cancelled)
        {
            routine = null;
            InWindup = false;
            IsAirborne = false;
            if (body.bodyType != RigidbodyType2D.Dynamic) body.bodyType = RigidbodyType2D.Dynamic;
            mover.enabled = true;
            mover.SpeedMultiplier = 1f;
            mover.FacingLocked = false;
            foreach (var c in colliders) c.enabled = health == null || !health.IsDead;
            if (visual) visual.localPosition = visualBase;
            if (shadow) shadow.localScale = shadowBase;
            if (marker) marker.enabled = false;
            readyAt = Time.time + (cancelled ? cooldown * 0.5f : cooldown) * CooldownScale;
            LeapEnded?.Invoke();
        }

        void Slam(Vector2 at)
        {
            Team team = health ? health.Team : Team.Enemy;
            int n = Physics2D.OverlapCircle(at, slamRadius, filter, hits);
            bool landed = false;
            var done = new HashSet<Health>();
            for (int i = 0; i < n; i++)
            {
                var h = hits[i].GetComponentInParent<Health>();
                if (h == null || h == health || done.Contains(h) || !h.CanBeHitBy(team)) continue;
                done.Add(h);
                Vector2 dir = (Vector2)h.transform.position - at;
                if (dir.sqrMagnitude < 0.0001f) dir = mover.Facing;
                h.TakeDamage(new DamageInfo { Amount = damage, Knockback = dir.normalized * knockback, HitStun = hitStun, Source = gameObject });
                landed = true;
            }
            if (landed) HitStop.Freeze(hitStop);
        }

        // Aim at the target, within range, and never into walls/obstacles (step back along the path if blocked).
        Vector2 ClampLanding(Vector2 from, Vector2 to)
        {
            Vector2 d = to - from;
            if (d.magnitude > maxRange) to = from + d.normalized * maxRange;
            for (int i = 0; i < 12 && Blocked(to); i++) to = Vector2.MoveTowards(to, from, 0.3f);
            return to;
        }

        bool Blocked(Vector2 p)
        {
            int n = Physics2D.OverlapCircle(p, 0.45f, filter, hits);
            for (int i = 0; i < n; i++) if (hits[i].attachedRigidbody == null) return true;   // level geometry
            return false;
        }

        void FaceHorizontally(Vector2 toward)
        {
            float dx = toward.x - transform.position.x;
            if (Mathf.Abs(dx) > 0.05f) mover.FaceTowards(new Vector2(Mathf.Sign(dx), 0f));
        }

        void PlaceMarker(Vector2 at, float scale, float alpha)
        {
            if (!marker) return;
            marker.transform.position = at;
            marker.transform.localScale = new Vector3(slamRadius * 2f * scale, slamRadius * 1.2f * scale, 1f);   // flattened: lies on the ground
            var c = markerColor; c.a = alpha;
            marker.color = c;
        }

        void OnDisable()
        {
            if (routine != null) { StopCoroutine(routine); Finish(cancelled: true); }
        }

        void OnDestroy()
        {
            if (marker) Destroy(marker.gameObject);
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.2f, 0.2f, 0.5f);
            Gizmos.DrawWireSphere(transform.position, minRange);
            Gizmos.DrawWireSphere(transform.position, maxRange);
        }
    }
}

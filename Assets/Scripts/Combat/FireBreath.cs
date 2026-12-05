using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Ghastly
{
    /// <summary>
    /// The enraged gargoyle's fire breath. Rears back and inhales (embers rush into his jaws, the mouth glows), then
    /// pours a roaring cone of fire along his lane, slowly tracking the target up or down, and burns whatever stands in
    /// it with quick damage ticks. Locked until <see cref="Unlocked"/> is set (the enrage does that). Driven by EnemyBrain.
    /// </summary>
    [RequireComponent(typeof(TopDownMover))]
    public class FireBreath : MonoBehaviour
    {
        [Header("Use")]
        [SerializeField] bool unlocked;
        [SerializeField] float minRange = 1.4f;
        [SerializeField] float maxRange = 5f;
        [Tooltip("How far off his lane (vertically) the target may be and still be worth breathing at.")]
        [SerializeField] float laneTolerance = 1.2f;
        [SerializeField] float cooldown = 5.5f;
        [Tooltip("Delay after unlocking before the first breath.")]
        [SerializeField] float firstDelay = 1.2f;

        [Header("Timing (seconds)")]
        [SerializeField] float windup = 0.75f;
        [SerializeField] float duration = 1.6f;
        [SerializeField] float recovery = 0.75f;

        [Header("Cone")]
        [Tooltip("Mouth position relative to the body, for the art facing right.")]
        [SerializeField] Vector2 mouthOffset = new(1.22f, 0.92f);
        [SerializeField] float length = 4.4f;
        [Tooltip("Half-width of the cone at its far end.")]
        [SerializeField] float spread = 0.95f;
        [Tooltip("Max aim up/down (degrees) and how fast the aim follows the target.")]
        [SerializeField] float maxAim = 22f;
        [SerializeField] float aimSpeed = 30f;

        [Header("Damage")]
        [SerializeField] int tickDamage = 4;
        [SerializeField] float tickInterval = 0.22f;
        [SerializeField] float knockback = 3.5f;
        [SerializeField] float hitStun = 0.12f;

        [Header("Look")]
        [SerializeField] Material unlit;
        [Tooltip("Tilted back during the inhale, thrust forward while breathing.")]
        [SerializeField] Transform visual;

        public bool Unlocked
        {
            get => unlocked;
            set { if (value && !unlocked) readyAt = Time.time + firstDelay; unlocked = value; }
        }
        public bool IsBusy => routine != null;
        public bool InWindup { get; private set; }
        public bool Breathing { get; private set; }
        public Vector2 MouthOffset => mouthOffset;

        public event Action Started;     // inhale begins
        public event Action Fired;       // fire comes out
        public event Action Ended;

        TopDownMover mover;
        Health health;
        Coroutine routine;
        float readyAt;
        Light2D mouthLight, coneLight;
        CameraFollow cam;
        ContactFilter2D filter;
        readonly List<Collider2D> hits = new();

        void Awake()
        {
            mover = GetComponent<TopDownMover>();
            health = GetComponent<Health>();
            filter = ContactFilter2D.noFilter;
            filter.useTriggers = false;
            FireFx.UseMaterial(unlit);
            mouthLight = MakeLight("MouthLight", 2.2f);
            coneLight = MakeLight("BreathLight", 5.5f);
        }

        void Start() => cam = FindAnyObjectByType<CameraFollow>();

        Light2D MakeLight(string name, float radius)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var l = go.AddComponent<Light2D>();
            l.lightType = Light2D.LightType.Point;
            l.color = new Color(1f, 0.5f, 0.15f);
            l.pointLightOuterRadius = radius;
            l.pointLightInnerRadius = radius * 0.15f;
            l.intensity = 0f;
            l.enabled = false;
            return l;
        }

        float Facing => mover.Facing.x >= 0f ? 1f : -1f;
        Vector2 Mouth => (Vector2)transform.position + new Vector2(mouthOffset.x * Facing, mouthOffset.y);

        /// <summary>True when the breath is ready and the target sits in front of him at a good distance, near his lane.</summary>
        public bool CanBreathe(Vector2 toTarget) =>
            unlocked && routine == null && Time.time >= readyAt
            && Mathf.Abs(toTarget.x) >= minRange && Mathf.Abs(toTarget.x) <= maxRange && Mathf.Abs(toTarget.y) <= laneTolerance;

        public void Begin(Transform target)
        {
            if (routine == null) routine = StartCoroutine(Run(target));
        }

        public void Cancel()
        {
            if (routine == null) return;
            StopCoroutine(routine);
            Finish();
        }

        IEnumerator Run(Transform target)
        {
            InWindup = true;
            mover.Stop();
            mover.SpeedMultiplier = 0f;
            if (target) mover.FaceTowards(new Vector2(Mathf.Sign(target.position.x - transform.position.x), 0f));
            mover.FacingLocked = true;
            Started?.Invoke();
            Sfx.Play("fire_inhale", 1f, 1f, 0.04f);

            // Inhale: rear back, embers rush into the jaws, the mouth glows brighter and brighter.
            mouthLight.enabled = true;
            for (float t = 0f; t < windup; t += Time.deltaTime)
            {
                float u = t / windup;
                Tilt(Mathf.SmoothStep(0f, 9f, u));
                mouthLight.transform.position = Mouth;
                mouthLight.intensity = Mathf.Lerp(0.2f, 2.2f, u) * (0.85f + 0.15f * Mathf.Sin(t * 50f));
                if (UnityEngine.Random.value < Time.deltaTime * 40f)
                {
                    Vector2 from = Mouth + UnityEngine.Random.insideUnitCircle.normalized * UnityEngine.Random.Range(1f, 1.8f);
                    FireFx.Ember(from, (Mouth - from) * 2.4f, 0.4f);
                }
                if (u > 0.55f && UnityEngine.Random.value < Time.deltaTime * 25f)
                    FireFx.Flame(Mouth, new Vector2(Facing * 0.6f, 0.8f), 0.25f, 0.12f, 0.25f);
                yield return null;
            }

            // Breathe.
            InWindup = false;
            Breathing = true;
            Fired?.Invoke();
            Sfx.Play("fire_breath", 1f, 1f, 0.04f);
            if (cam) cam.Shake(0.12f, duration);
            coneLight.enabled = true;
            float aim = 0f;   // degrees above (+) or below (-) the horizontal
            float nextTick = 0f, emit = 0f;
            for (float t = 0f; t < duration; t += Time.deltaTime)
            {
                float u = t / duration;
                Tilt(Mathf.Lerp(9f, -6f, Mathf.Clamp01(t / 0.12f)) + Mathf.Sin(t * 30f) * 0.8f);

                if (target)
                {
                    Vector2 to = (Vector2)target.position - (Vector2)transform.position;
                    float want = Mathf.Clamp(Mathf.Atan2(to.y, Mathf.Abs(to.x)) * Mathf.Rad2Deg, -maxAim, maxAim);
                    aim = Mathf.MoveTowards(aim, want, aimSpeed * Time.deltaTime);
                }
                Vector2 dir = new Vector2(Facing * Mathf.Cos(aim * Mathf.Deg2Rad), Mathf.Sin(aim * Mathf.Deg2Rad));
                Vector2 side = new(-dir.y, dir.x);

                // Flames: a dense stream from the jaws that widens and billows as it travels.
                float ramp = Mathf.Clamp01(t / 0.15f) * Mathf.Clamp01((duration - t) / 0.2f);
                emit += Time.deltaTime * 110f * Mathf.Max(0.2f, ramp);
                while (emit >= 1f)
                {
                    emit -= 1f;
                    float speed = UnityEngine.Random.Range(8.5f, 11f);
                    Vector2 v = dir * speed + side * UnityEngine.Random.Range(-1f, 1f) * spread * 1.6f;
                    float reach = length / speed * Mathf.Lerp(0.55f, 1.1f, ramp);
                    // spread this frame's puffs along their path, so the stream stays continuous at low frame rates
                    Vector2 at = Mouth + side * UnityEngine.Random.Range(-0.05f, 0.05f) + v * UnityEngine.Random.Range(0f, Time.deltaTime);
                    FireFx.Flame(at, v, reach * 1.5f, 0.16f, UnityEngine.Random.Range(0.55f, 0.85f), 1000, 0.6f);
                    if (UnityEngine.Random.value < 0.25f) FireFx.Ember(Mouth, v * 0.9f + UnityEngine.Random.insideUnitCircle * 2f, UnityEngine.Random.Range(0.5f, 0.9f));
                    if (UnityEngine.Random.value < 0.06f) FireFx.Smoke(Mouth + dir * length * 0.8f, dir * 1.2f + Vector2.up * 0.8f, 1.2f, 0.4f, 1.1f);
                }

                mouthLight.transform.position = Mouth;
                mouthLight.intensity = 2.4f + 0.6f * Mathf.PerlinNoise(t * 12f, 0f);
                coneLight.transform.position = Mouth + dir * length * 0.55f;
                coneLight.intensity = (1.6f + 0.8f * Mathf.PerlinNoise(0f, t * 10f)) * ramp;

                if (t >= nextTick && ramp > 0.5f)
                {
                    nextTick = t + tickInterval;
                    Burn(dir);
                }
                yield return null;
            }

            // Recovery: smoke curls from his jaws.
            Breathing = false;
            coneLight.enabled = false;
            for (float t = 0f; t < recovery; t += Time.deltaTime)
            {
                float u = t / recovery;
                Tilt(Mathf.Lerp(-6f, 0f, u));
                mouthLight.intensity = Mathf.Lerp(1.5f, 0f, u);
                if (UnityEngine.Random.value < Time.deltaTime * 14f)
                    FireFx.Smoke(Mouth, new Vector2(Facing * 0.4f, 0.9f), 1.1f, 0.15f, 0.55f);
                yield return null;
            }
            Finish();
        }

        // Damage everything in the cone. The cone lies on the ground plane: it starts under the jaws and runs along the aim.
        void Burn(Vector2 dir)
        {
            Team team = health ? health.Team : Team.Enemy;
            Vector2 origin = (Vector2)transform.position + new Vector2(mouthOffset.x * Facing * 0.6f, 0f);
            Vector2 centre = origin + dir * length * 0.5f;
            int n = Physics2D.OverlapBox(centre, new Vector2(length + 1f, spread * 2f + 1f), Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg, filter, hits);
            var done = new HashSet<Health>();
            for (int i = 0; i < n; i++)
            {
                var h = hits[i].GetComponentInParent<Health>();
                if (h == null || h == health || done.Contains(h) || !h.CanBeHitBy(team)) continue;
                done.Add(h);
                Vector2 rel = (Vector2)h.transform.position - origin;
                float along = Vector2.Dot(rel, dir), across = Mathf.Abs(rel.x * -dir.y + rel.y * dir.x);
                if (along < -0.3f || along > length) continue;
                float halfWidth = Mathf.Lerp(0.35f, spread, Mathf.Clamp01(along / length)) + 0.25f;
                if (across > halfWidth) continue;
                h.TakeDamage(new DamageInfo { Amount = tickDamage, Knockback = dir * knockback, HitStun = hitStun, Source = gameObject });
                FireFx.Flame(h.transform.position + Vector3.up * 0.5f, Vector2.up * 1.5f, 0.5f, 0.2f, 0.5f);
            }
        }

        void Tilt(float degrees)
        {
            if (visual) visual.localRotation = Quaternion.Euler(0f, 0f, degrees * Facing);
        }

        void Finish()
        {
            routine = null;
            InWindup = false;
            Breathing = false;
            mover.SpeedMultiplier = 1f;
            mover.FacingLocked = false;
            Tilt(0f);
            if (mouthLight) mouthLight.enabled = false;
            if (coneLight) coneLight.enabled = false;
            readyAt = Time.time + cooldown;
            Ended?.Invoke();
        }

        void OnDisable() { if (routine != null) { StopCoroutine(routine); Finish(); } }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.5f, 0.1f, 0.6f);
            Vector2 m = (Vector2)transform.position + mouthOffset;
            Gizmos.DrawWireSphere(m, 0.1f);
            Gizmos.DrawLine(m, m + new Vector2(length, spread));
            Gizmos.DrawLine(m, m + new Vector2(length, -spread));
        }
    }
}

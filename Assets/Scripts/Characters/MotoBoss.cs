using System;
using System.Collections;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Ghastly
{
    /// <summary>
    /// "Two Guys on Moto", the fake final boss: two helmeted guys on one little street bike. They park, rev, line up
    /// with Felipe's lane (the headlight and an engine roar give it away) and tear past him along the road while the
    /// one on the back reaches out to grab. Felipe can sidestep the lane or dash through the grab, and beat on them
    /// while they idle. The first grab that lands takes his phone: <see cref="Snatched"/> fires and MotoAmbush runs
    /// the getaway. They can't be beaten (they stop taking damage at a third of their health): it's a gag, and the
    /// real final boss is still up on the roof. No Animator: the frames are flipped here.
    /// Built by AgentScripts/MotoBossSetup.cs.
    /// </summary>
    [RequireComponent(typeof(Health))]
    public class MotoBoss : MonoBehaviour
    {
        public const string Title = "TWO GUYS ON MOTO";

        [SerializeField] SpriteRenderer body;
        [SerializeField] Sprite[] idle, ride, snatch, getaway;
        [SerializeField] float idleFps = 10f, rideFps = 14f;

        [Header("Drive-bys")]
        [Tooltip("Top speed of a pass, units per second.")]
        [SerializeField] float passSpeed = 15f;
        [SerializeField] float accel = 26f;
        [Tooltip("How long they sit and rev between passes (random in this range).")]
        [SerializeField] Vector2 idleTime = new(1.1f, 1.9f);
        [Tooltip("Lining up with Felipe's lane before a pass: the tell.")]
        [SerializeField] float windUp = 0.75f;
        [Tooltip("Where a pass starts and ends: this far either side of the arena centre.")]
        [SerializeField] float laneEnd = 8.2f;
        [SerializeField] Vector2 laneY = new(-4.6f, 0.4f);
        [Tooltip("Road slope (the street art is drawn tilted): y drops this much per unit of x.")]
        [SerializeField] float roadTilt = 0.04f;

        [Header("The grab")]
        [Tooltip("The passenger's reach, measured along the direction of travel from the bike's centre (he reaches back).")]
        [SerializeField] Vector2 reach = new(-1.45f, 0.35f);
        [Tooltip("How far off Felipe's lane the grab still lands.")]
        [SerializeField] float reachDepth = 0.55f;
        [SerializeField] int damage = 8;
        [SerializeField] float knockback = 7f;
        [Tooltip("They stop taking damage below this share of their health.")]
        [SerializeField, Range(0f, 1f)] float floor = 0.35f;

        /// <summary>Fired once, when the first grab lands: the phone is gone.</summary>
        public event Action Snatched;
        /// <summary>Set by MotoAmbush: drive-bys only run while this is true.</summary>
        public bool Active { get; set; }
        public bool HasPhone { get; private set; }
        /// <summary>+1 = facing/heading right, -1 = left.</summary>
        public float Dir { get; private set; } = -1f;

        Health health;
        Health target;
        Sprite[] frames;
        float frameT, fps, speed;
        int passes;
        CameraFollow cam;

        void Awake()
        {
            health = GetComponent<Health>();
            health.Changed += (cur, max) => { if (cur <= max * floor) health.Immune = true; };
            SetFrames(idle, idleFps);
        }

        void Start()
        {
            cam = FindAnyObjectByType<CameraFollow>();
            var p = GameObject.FindWithTag("Player");
            if (p) target = p.GetComponent<Health>();
        }

        public void Face(float dir)
        {
            Dir = dir >= 0f ? 1f : -1f;
            if (body) body.flipX = Dir < 0f;
        }

        public void ShowIdle() => SetFrames(idle, idleFps);
        public void ShowRide() => SetFrames(ride, rideFps);
        public void ShowGetaway() => SetFrames(getaway, 1f);

        void SetFrames(Sprite[] f, float rate)
        {
            if (f == null || f.Length == 0 || frames == f) return;
            frames = f; fps = rate; frameT = 0f;
            if (body) body.sprite = f[0];
        }

        void Update()
        {
            if (frames == null || frames.Length == 0 || !body) return;
            frameT += Time.deltaTime * fps;
            body.sprite = frames[(int)frameT % frames.Length];
        }

        /// <summary>The road line through a point: lanes follow the street's tilt.</summary>
        public float LaneY(float y0, float x0, float x) => y0 - roadTilt * (x - x0);

        /// <summary>Drives to a point along the road and stops (used for the entrance and the getaway).</summary>
        public IEnumerator DriveTo(Vector2 to, float topSpeed, bool brake = true, bool ride = true)
        {
            if (ride) ShowRide();
            Face(to.x - transform.position.x);
            speed = Mathf.Max(speed, 2f);
            while (true)
            {
                Vector2 p = transform.position;
                float left = (to.x - p.x) * Dir;
                if (left <= 0.02f) break;
                float want = brake ? Mathf.Min(topSpeed, Mathf.Sqrt(2f * accel * left) + 0.5f) : topSpeed;
                speed = Mathf.MoveTowards(speed, want, accel * Time.deltaTime);
                float x = p.x + Dir * Mathf.Min(speed * Time.deltaTime, left);
                transform.position = new Vector3(x, Mathf.Lerp(p.y, LaneY(to.y, to.x, x), 0.25f), 0f);
                yield return null;
            }
            transform.position = to;
            if (brake) { speed = 0f; ShowIdle(); }
        }

        /// <summary>The fight: idle and rev, line up, pass, until the phone is taken (or they're switched off).</summary>
        public IEnumerator Fight()
        {
            while (!HasPhone)
            {
                // Sit and rev, facing Felipe (this is when he can hit them).
                ShowIdle();
                speed = 0f;
                if (target) Face(target.transform.position.x - transform.position.x);
                float wait = Random.Range(idleTime.x, idleTime.y) * (passes == 0 ? 1.3f : 1f);
                for (float t = 0f; t < wait; t += Time.deltaTime)
                {
                    if (!Active) { yield return null; t -= Time.deltaTime; continue; }
                    yield return null;
                }
                if (!target || target.IsDead) { yield return null; continue; }

                // Line up: ease across to Felipe's lane on this side of the arena and roar the engine.
                float side = transform.position.x >= 0f ? 1f : -1f;
                Vector2 from = transform.position;
                Vector2 start = new(side * laneEnd, Mathf.Clamp(target.transform.position.y, laneY.x, laneY.y));
                Face(-side);
                Sfx.Play("moto_rev", 0.9f, 1f, 0.06f);
                for (float t = 0f; t < windUp; t += Time.deltaTime)
                {
                    float u = t / windUp, e = u * u * (3f - 2f * u);
                    // keep tracking his lane until the last moment of the tell
                    if (u < 0.7f) start.y = Mathf.Lerp(start.y, Mathf.Clamp(target.transform.position.y, laneY.x, laneY.y), 0.2f);
                    transform.position = Vector2.Lerp(from, start, e) + Vector2.up * (Mathf.Sin(t * 60f) * 0.015f);   // engine shudder
                    yield return null;
                }
                transform.position = start;

                // The pass: flat out along the road to the far side, grabbing as they go by.
                passes++;
                ShowRide();
                Sfx.Play("moto_pass", 1f, Random.Range(0.95f, 1.05f), 0f);
                Vector2 end = new(-side * laneEnd, LaneY(start.y, start.x, -side * laneEnd));
                bool grabbed = false;
                float top = passSpeed * (1f + Mathf.Min(passes, 5) * 0.04f);
                speed = 3f;
                while ((end.x - transform.position.x) * Dir > 0.02f)
                {
                    Vector2 p = transform.position;
                    float left = (end.x - p.x) * Dir;
                    float want = Mathf.Min(top, Mathf.Sqrt(2f * accel * 1.6f * left) + 1f);
                    speed = Mathf.MoveTowards(speed, want, accel * 1.6f * Time.deltaTime);
                    float x = p.x + Dir * Mathf.Min(speed * Time.deltaTime, left);
                    transform.position = new Vector3(x, LaneY(start.y, start.x, x), 0f);
                    if (!grabbed && TryGrab()) { grabbed = true; if (HasPhone) yield break; }
                    yield return null;
                }
                transform.position = end;
                if (cam) cam.Shake(0.04f, 0.15f);
            }
        }

        /// <summary>The passenger grabs at Felipe as they go by. Returns true once a grab has been tried.</summary>
        bool TryGrab()
        {
            if (!target || target.IsDead) return false;
            Vector2 d = target.transform.position - transform.position;
            float along = d.x * Dir;
            if (along < reach.x || along > reach.y || Mathf.Abs(d.y) > reachDepth) return false;
            StartCoroutine(SnatchPose());
            Sfx.Play("snatch", 0.9f);
            bool hit = target.TakeDamage(new DamageInfo
            {
                Amount = damage,
                Knockback = new Vector2(Dir, Mathf.Sign(d.y == 0f ? -1f : d.y) * 0.3f).normalized * knockback,
                HitStun = 0.45f,
                Source = gameObject,
            });
            if (!hit) return true;   // dashed through it: they missed
            HasPhone = true;
            HitStop.Freeze(0.08f);
            if (cam) cam.Shake(0.12f, 0.25f);
            Snatched?.Invoke();
            return true;
        }

        IEnumerator SnatchPose()
        {
            SetFrames(snatch, 1f);
            yield return new WaitForSeconds(0.3f);
            if (HasPhone) ShowGetaway(); else ShowRide();
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.yellow;
            Vector3 c = transform.position + new Vector3((reach.x + reach.y) * 0.5f * Dir, 0f, 0f);
            Gizmos.DrawWireCube(c, new Vector3(reach.y - reach.x, reachDepth * 2f, 0f));
        }
    }
}

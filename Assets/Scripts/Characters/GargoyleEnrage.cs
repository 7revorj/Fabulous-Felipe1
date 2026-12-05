using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Ghastly
{
    /// <summary>
    /// Boss phase change. When his health drops to the threshold the gargoyle finishes what he's doing, then rears up
    /// and roars a column of fire into the sky (shock wave shoves the player back), and comes down enraged: his hide
    /// smoulders red-hot with a molten glow, embers stream off him, smoke leaks from his jaws, and he can now use his
    /// <see cref="FireBreath"/>. His other attacks are untouched.
    /// </summary>
    [RequireComponent(typeof(Health), typeof(EnemyBrain))]
    public class GargoyleEnrage : MonoBehaviour
    {
        [SerializeField, Range(0f, 1f)] float threshold = 0.5f;
        [Tooltip("The body sprite (animated). A glowing copy is layered over it once enraged.")]
        [SerializeField] SpriteRenderer body;
        [Tooltip("Rears back while roaring.")]
        [SerializeField] Transform visual;
        [SerializeField] Material unlit;
        [SerializeField] Color enragedTint = new(1f, 0.74f, 0.62f);
        [SerializeField] Color glowColor = new(1f, 0.32f, 0.06f);
        [SerializeField] float roarTime = 2.6f;
        [Tooltip("The roar's shock wave pushes the player back if they're this close.")]
        [SerializeField] float shoveRadius = 4f;
        [SerializeField] float shoveSpeed = 12f;

        public bool Enraged { get; private set; }
        public bool Transforming { get; private set; }
        public event Action BecameEnraged;

        Health health;
        EnemyBrain brain;
        TopDownMover mover;
        MeleeAttacker attacker;
        LeapAttack leap;
        FireBreath breath;
        HitFlash flash;
        CameraFollow cam;
        SpriteRenderer glow;
        Light2D aura;
        float glowAmount;

        void Awake()
        {
            health = GetComponent<Health>();
            brain = GetComponent<EnemyBrain>();
            mover = GetComponent<TopDownMover>();
            attacker = GetComponent<MeleeAttacker>();
            leap = GetComponent<LeapAttack>();
            breath = GetComponent<FireBreath>();
            flash = GetComponent<HitFlash>();
            FireFx.UseMaterial(unlit);
            health.Changed += (cur, max) =>
            {
                if (!Enraged && !Transforming && cur > 0 && cur <= max * threshold) StartCoroutine(Enrage());
            };
            health.Died += () => { if (glow) glow.enabled = false; if (aura) aura.enabled = false; };
        }

        void Start() => cam = FindAnyObjectByType<CameraFollow>();

        Vector2 Mouth
        {
            get
            {
                Vector2 off = breath ? breath.MouthOffset : new Vector2(1.22f, 0.92f);
                return (Vector2)transform.position + new Vector2(off.x * (mover.Facing.x >= 0f ? 1f : -1f), off.y);
            }
        }

        IEnumerator Enrage()
        {
            Transforming = true;
            // Let a leap land first; claws are cut short.
            while (leap && leap.IsBusy) yield return null;
            if (health.IsDead) yield break;
            health.Immune = true;
            brain.Paused = true;
            attacker.Cancel();
            mover.Stop();
            mover.SpeedMultiplier = 0f;

            // Rear up and draw breath.
            Sfx.Play("fire_inhale", 1f, 0.8f, 0f);
            for (float t = 0f; t < 0.6f; t += Time.deltaTime)
            {
                Tilt(Mathf.SmoothStep(0f, 14f, t / 0.6f));
                if (UnityEngine.Random.value < Time.deltaTime * 50f)
                {
                    Vector2 from = Mouth + UnityEngine.Random.insideUnitCircle.normalized * UnityEngine.Random.Range(1.2f, 2.4f);
                    FireFx.Ember(from, (Mouth - from) * 2.2f, 0.45f);
                }
                yield return null;
            }

            // ROAR: fire into the sky, shock wave, the screen shakes.
            Sfx.Play("big_roar", 1f, 0.85f, 0f);
            Sfx.Play("fire_breath", 1f, 0.85f, 0f);
            Sfx.Play("boss_slam", 0.7f, 0.7f, 0f);
            HitStop.Freeze(0.08f);
            if (cam) cam.Shake(0.4f, roarTime * 0.8f);
            Shove();
            if (flash) flash.BaseColor = Color.white;
            var light = MakeAura(6f);
            light.enabled = true;
            float emit = 0f;
            for (float t = 0f; t < roarTime; t += Time.deltaTime)
            {
                float u = t / roarTime;
                float f = mover.Facing.x >= 0f ? 1f : -1f;
                Tilt(14f + Mathf.Sin(t * 40f) * 1.2f);
                // A pillar of fire, angled up and forward, that sways as he thrashes his head.
                float ang = (68f + 10f * Mathf.Sin(t * 3.4f)) * Mathf.Deg2Rad;
                Vector2 dir = new(Mathf.Cos(ang) * f, Mathf.Sin(ang));
                float ramp = Mathf.Clamp01(t / 0.15f) * Mathf.Clamp01((roarTime - 0.3f - t) / 0.3f);
                emit += Time.deltaTime * 120f * ramp;
                while (emit >= 1f)
                {
                    emit -= 1f;
                    Vector2 v = dir * UnityEngine.Random.Range(9f, 12f) + new Vector2(-dir.y, dir.x) * UnityEngine.Random.Range(-1.6f, 1.6f);
                    FireFx.Flame(Mouth, v, UnityEngine.Random.Range(0.6f, 0.85f), 0.18f, UnityEngine.Random.Range(0.6f, 0.95f), 1000, 0.4f);
                    if (UnityEngine.Random.value < 0.3f) FireFx.Ember(Mouth, v * 0.8f + UnityEngine.Random.insideUnitCircle * 3f, UnityEngine.Random.Range(0.6f, 1.1f));
                }
                // embers burst off his body as the fire takes him
                if (UnityEngine.Random.value < Time.deltaTime * 30f) BodyEmber();
                light.transform.position = Mouth + dir * 1.5f;
                light.intensity = (2.2f + 0.8f * Mathf.PerlinNoise(t * 9f, 0f)) * Mathf.Max(0.3f, ramp);
                // The hide heats up as he roars.
                SetHeat(Mathf.SmoothStep(0f, 1f, u * 1.4f));
                yield return null;
            }

            // Come down, smouldering.
            for (float t = 0f; t < 0.35f; t += Time.deltaTime) { Tilt(Mathf.Lerp(14f, 0f, t / 0.35f)); yield return null; }
            Tilt(0f);
            Destroy(light.gameObject);
            SetHeat(1f);
            aura = MakeAura(2.6f);
            aura.enabled = true;

            Enraged = true;
            Transforming = false;
            if (breath) breath.Unlocked = true;
            mover.SpeedMultiplier = 1f;
            health.Immune = false;
            brain.Paused = false;
            BecameEnraged?.Invoke();
        }

        void Shove()
        {
            var player = GameObject.FindWithTag("Player");
            if (!player) return;
            Vector2 d = player.transform.position - transform.position;
            if (d.magnitude > shoveRadius) return;
            if (d.sqrMagnitude < 0.01f) d = Vector2.right;
            if (player.TryGetComponent(out TopDownMover m)) m.ApplyKnockback(d.normalized * shoveSpeed, 0.45f);
        }

        Light2D MakeAura(float radius)
        {
            var go = new GameObject("EnrageLight");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 0.8f, 0f);
            var l = go.AddComponent<Light2D>();
            l.lightType = Light2D.LightType.Point;
            l.color = new Color(1f, 0.42f, 0.12f);
            l.pointLightOuterRadius = radius;
            l.pointLightInnerRadius = radius * 0.2f;
            l.intensity = 0f;
            return l;
        }

        // 0 = normal, 1 = fully enraged: the hide tints toward ember red and a molten glow is layered over it.
        void SetHeat(float k)
        {
            glowAmount = k;
            if (flash) flash.BaseColor = Color.Lerp(Color.white, enragedTint, k);
            else if (body) body.color = Color.Lerp(Color.white, enragedTint, k);
            if (k > 0f && glow == null && body)
            {
                glow = new GameObject("EnrageGlow").AddComponent<SpriteRenderer>();
                glow.transform.SetParent(body.transform, false);
                glow.sortingLayerID = body.sortingLayerID;
                glow.sortingOrder = body.sortingOrder + 1;
                if (unlit) glow.sharedMaterial = unlit;
            }
        }

        void BodyEmber()
        {
            Vector2 p = (Vector2)transform.position + new Vector2(UnityEngine.Random.Range(-0.9f, 0.9f), UnityEngine.Random.Range(0.1f, 1.9f));
            FireFx.Ember(p, new Vector2(UnityEngine.Random.Range(-0.5f, 0.5f), UnityEngine.Random.Range(0.6f, 1.6f)), UnityEngine.Random.Range(0.6f, 1.2f));
        }

        void Tilt(float degrees)
        {
            if (visual) visual.localRotation = Quaternion.Euler(0f, 0f, degrees * (mover.Facing.x >= 0f ? 1f : -1f));
        }

        void LateUpdate()
        {
            if (glow && body)
            {
                glow.sprite = body.sprite;
                glow.flipX = body.flipX;
                float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 4.5f);
                var c = glowColor;
                c.a = glowAmount * (0.22f + 0.16f * pulse) * body.color.a;
                glow.color = c;
            }
            if (!Enraged || health.IsDead) return;
            // Smouldering: embers drift off him, smoke leaks from his jaws, the glow around him flickers.
            if (UnityEngine.Random.value < Time.deltaTime * 9f) BodyEmber();
            if ((breath == null || !breath.IsBusy) && UnityEngine.Random.value < Time.deltaTime * 3f)
                FireFx.Smoke(Mouth, new Vector2((mover.Facing.x >= 0f ? 1f : -1f) * 0.3f, 0.7f), 1.2f, 0.12f, 0.45f);
            if (aura) aura.intensity = 1.1f + 0.35f * Mathf.PerlinNoise(Time.time * 6f, 3f);
        }
    }
}

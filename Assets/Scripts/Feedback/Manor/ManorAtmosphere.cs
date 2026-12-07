using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Random = UnityEngine.Random;

namespace Ghastly
{
    /// <summary>
    /// The Dark Manor's atmosphere, all generated at runtime with no art dependencies: a thunderstorm outside
    /// (window flares, slanted window-shaped light shafts across the floor, a global light spike and re-flickers,
    /// hard-limited to 3 flashes a second, with a delayed <see cref="Thunder"/> event for the audio), candle-lit
    /// chandeliers that sway on their chains over warm flickering pools, a slow red/violet ambient that breathes,
    /// dust motes that show in the shafts and candlelight, a thin creeping ground mist, cobwebs that stir in the
    /// draft, bursts of bats, and smoky mirrors that never reflect anyone. One per scene.
    /// <para>The level builder hangs the chandelier and mirror art and hands them over with <see cref="Register"/>
    /// and <see cref="RegisterMirror"/>; positions for windows, chandeliers, roosts, cobwebs and mist come from
    /// the serialized lists.</para>
    /// </summary>
    [DisallowMultipleComponent]
    public partial class ManorAtmosphere : MonoBehaviour
    {
        /// <summary>Lightning strength for the settings menu: 0 = off (no flashes at all), 1 = full.</summary>
        public static float LightningIntensity = 0.8f;
        /// <summary>The atmosphere in the current scene, if any.</summary>
        public static ManorAtmosphere Instance { get; private set; }
        /// <summary>Hard safety limit (WCAG 2.3.1): never more than this many flashes in any one second.</summary>
        public const int MaxFlashesPerSecond = 3;

        [Serializable]
        public struct Window
        {
            [Tooltip("World centre of the glass.")] public Vector2 center;
            [Tooltip("World size of the glass.")] public Vector2 size;
            [Tooltip("A round rose window instead of a pointed lancet.")] public bool rose;
            public Window(Vector2 center, Vector2 size, bool rose) { this.center = center; this.size = size; this.rose = rose; }
        }

        [Serializable]
        public struct Cobweb
        {
            [Tooltip("The corner the web is spun in.")] public Vector2 corner;
            [Tooltip("Reach of the web from the corner.")] public float size;
            [Tooltip("Spreads toward +x (a left-hand corner) or -x (a right-hand corner).")] public bool spreadRight;
            public Cobweb(Vector2 corner, float size, bool spreadRight) { this.corner = corner; this.size = size; this.spreadRight = spreadRight; }
        }

        [Header("Level")]
        [SerializeField] Rect level = new(0f, -6f, 72f, 12f);
        [Tooltip("World y of the line where the back wall meets the floor.")]
        [SerializeField] float wallY = 1.4f;

        [Header("Storm")]
        [SerializeField] List<Window> windows = new()
        {
            new(new(17f, 4f), new(2.2f, 3.2f), false),
            new(new(25f, 4f), new(2.2f, 3.2f), false),
            new(new(33f, 4f), new(2.2f, 3.2f), false),
            new(new(64f, 4f), new(2.8f, 2.8f), true),
        };
        [Tooltip("Seconds between strikes (random in this range).")]
        [SerializeField] Vector2 strikeInterval = new(6f, 14f);
        [Tooltip("How far off each strike is, as a sound delay (random in this range): shorter is nearer, a brighter flash and louder thunder. Passed with the Thunder event.")]
        [SerializeField] Vector2 thunderDelay = new(0.3f, 1.5f);
        [Tooltip("Seconds from the flash to the Thunder event, every strike.")]
        [SerializeField] float thunderAfter = 0.5f;
        [SerializeField] Color lightningColor = new(0.86f, 0.84f, 1f);
        [Tooltip("Faint stormlight through the glass between strikes (0 = black windows).")]
        [SerializeField, Range(0f, 1f)] float moonlight = 0.14f;
        [SerializeField] Color moonColor = new(0.42f, 0.4f, 0.85f);
        [Tooltip("How far the shafts reach across the floor from the wall.")]
        [SerializeField] float shaftLength = 6.4f;
        [Tooltip("Sideways lean of the shafts per unit they travel (the storm is off to one side).")]
        [SerializeField] float shaftSlant = 0.55f;

        [Header("Candlelight")]
        [Tooltip("Where each chandelier hangs (its chain point). Register(...) the chandelier art to sway it.")]
        [SerializeField] List<Vector2> chandeliers = new() { new(8f, 6f), new(21f, 6f), new(29f, 6f), new(45f, 6f), new(60f, 6f) };
        [Tooltip("Distance below the chain point to the candle ring (used when no art is registered).")]
        [SerializeField] float candleDrop = 1.3f;
        [Tooltip("Distance below the chain point to the centre of the pool of light on the floor.")]
        [SerializeField] float poolDrop = 6.8f;
        [SerializeField] Color candleColor = new(1f, 0.58f, 0.26f);
        [SerializeField] float candleIntensity = 1.5f;
        [SerializeField] float candleRadius = 4.6f;
        [SerializeField] float poolIntensity = 1.1f;
        [SerializeField] float poolRadius = 4f;
        [Tooltip("A red or violet pool of light on the brick behind each chandelier (alternating), like uplights on a wall.")]
        [SerializeField] bool wallWash = true;
        [SerializeField] float wallWashIntensity = 1.1f;
        [Tooltip("Height of the wall wash above the wall line.")]
        [SerializeField] float wallWashHeight = 2f;
        [Tooltip("Gentle sway of registered chandeliers on their chains, in degrees.")]
        [SerializeField] float swayDegrees = 1.6f;

        [Header("Ambient")]
        [SerializeField] bool driveGlobalLight = true;
        [SerializeField] Color ambientRed = new(0.86f, 0.16f, 0.24f);
        [SerializeField] Color ambientViolet = new(0.5f, 0.2f, 0.85f);
        [SerializeField] float ambientIntensity = 0.55f;
        [Tooltip("Seconds for one slow breath of the ambient from red to violet and back.")]
        [SerializeField] float breathePeriod = 11f;

        [Header("Dust, mist and draft")]
        [SerializeField, Range(0, 400)] int moteCount = 150;
        [Tooltip("x ranges along the floor where the ground mist lies.")]
        [SerializeField] List<Vector2> mistZones = new() { new(2f, 14f), new(20f, 38f), new(50f, 70f) };
        [SerializeField] Color mistColor = new(0.3f, 0.14f, 0.28f);
        [SerializeField, Range(0f, 2f)] float mistDensity = 1f;
        [SerializeField] List<Cobweb> cobwebs = new()
        {
            new(new(0.1f, 5.6f), 1.5f, true), new(new(15.6f, 5.6f), 1.1f, false), new(new(34.4f, 5.6f), 1.2f, true),
            new(new(40f, 5.6f), 0.9f, false), new(new(52.5f, 5.6f), 1.1f, true), new(new(71.9f, 5.6f), 1.5f, false),
        };

        [Header("Bats")]
        [Tooltip("Dark corners high on the wall that flocks burst from.")]
        [SerializeField] List<Vector2> batRoosts = new() { new(1f, 5.6f), new(12.5f, 5.8f), new(39f, 5.8f), new(53f, 5.7f), new(71f, 5.6f) };
        [Tooltip("Seconds between random flocks (random in this range).")]
        [SerializeField] Vector2 batInterval = new(18f, 40f);
        [SerializeField, Range(0f, 1f)] float batChanceOnThunder = 0.6f;

        [Header("Sorting orders")]
        [SerializeField] int windowOrder = -985;
        [SerializeField] int cobwebOrder = -980;
        [SerializeField] int beamOrder = -905;
        [SerializeField] int shaftOrder = -895;
        [SerializeField] int mistBackOrder = -870;
        [SerializeField] int batOrder = 2300;
        [SerializeField] int moteOrder = 2350;
        [SerializeField] int mistFrontOrder = 2400;
        [SerializeField] int veilOrder = 2950;

        [Header("Assets (assigned by default; runtime fallbacks use Shader.Find)")]
        [SerializeField] Shader glowShader;
        [SerializeField] Shader mistShader;
        [SerializeField] Shader mirrorShader;

        /// <summary>Dims and quietens everything (candles, storm, dust, bats, draft), e.g. for cutscenes.</summary>
        public bool Calm;

        /// <summary>Fires after each lightning flash with its delay in seconds (0.3–1.5): the audio plays the thunder on
        /// it, and the delay is the strike's distance (short = close and loud).</summary>
        public event Action<float> Thunder;

        /// <summary>The lightning showing right now (0..1, after LightningIntensity and Calm).</summary>
        public float LightningLevel { get; private set; }
        public Rect Level { get => level; set => level = value; }
        public float WallY { get => wallY; set => wallY = value; }
        public List<Window> Windows => windows;
        public List<Vector2> Chandeliers => chandeliers;
        public List<Vector2> MistZones => mistZones;
        public List<Cobweb> Cobwebs => cobwebs;
        public List<Vector2> BatRoosts => batRoosts;

        Light2D globalLight; bool ownGlobal; Color globalColor0; float globalIntensity0;
        Camera cam;
        Transform player; float nextPlayerSearch;
        float calm01, now, dt;
        bool built;
        Bounds worldBounds;

        static readonly int TimeId = Shader.PropertyToID("_ManorTime"), FlashId = Shader.PropertyToID("_ManorFlash"),
            FlashColId = Shader.PropertyToID("_ManorFlashCol"), FlickerId = Shader.PropertyToID("_ManorFlicker"),
            LiveId = Shader.PropertyToID("_ManorLive"), CandleColId = Shader.PropertyToID("_ManorCandleCol"),
            PoolsId = Shader.PropertyToID("_ManorPools"), PoolCountId = Shader.PropertyToID("_ManorPoolCount"),
            NoiseId = Shader.PropertyToID("_ManorNoise");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { Instance = null; }

        // ---------------------------------------------------------------- public API

        /// <summary>Hand over a chandelier's art: it sways gently on its chain (about the top of its sprite) and its
        /// candlelight follows it. Matched to the nearest unclaimed entry in the chandelier list, or added.</summary>
        public void Register(Transform chandelier)
        {
            if (!chandelier) return;
            EnsureBuilt();
            Vector2 hang = chandelier.position;
            Vector2 ring = hang + Vector2.down * candleDrop;
            var r = chandelier.GetComponentInChildren<Renderer>();
            if (r)
            {
                var b = r.bounds;
                hang = new Vector2(b.center.x, b.max.y);
                ring = new Vector2(b.center.x, b.min.y + b.size.y * 0.35f);
            }
            Candle best = null; float bestD = 2.5f;
            foreach (var c in candles)
            {
                if (c.art) continue;
                float d = Mathf.Abs(c.hang.x - hang.x);
                if (d < bestD) { bestD = d; best = c; }
            }
            best ??= AddCandle(hang);
            best.hang = hang;
            best.ring = ring;
            best.art = chandelier;
            best.artPos0 = chandelier.position;
            best.artRot0 = chandelier.rotation;
        }

        /// <summary>Stop swaying a chandelier and leave it where it hung.</summary>
        public void Unregister(Transform chandelier)
        {
            foreach (var c in candles)
                if (c.art == chandelier)
                {
                    c.art.SetPositionAndRotation(c.artPos0, c.artRot0);
                    c.art = null;
                }
        }

        /// <summary>Turn a mirror's glass into a vampire's mirror: a faint drifting smoky shimmer that never shows a
        /// reflection, stuttering bright when lightning strikes. Drawn just in front of the glass sprite.</summary>
        public void RegisterMirror(SpriteRenderer glass) { EnsureBuilt(); AddMirror(glass); }

        /// <summary>A flock of <paramref name="count"/> bats bursts from a point and flutters across the top of the
        /// screen (for cutscenes; also used by the random flocks).</summary>
        public void BatBurst(Vector2 from, int count) { EnsureBuilt(); SpawnBats(from, count); }

        /// <summary>Strike lightning now (or as soon as the flash limiter allows), with its thunder to follow.</summary>
        public void Strike() { strikeQueued = true; }

        // ---------------------------------------------------------------- lifecycle

        void OnEnable()
        {
            if (Instance && Instance != this) { Debug.LogWarning("Only one ManorAtmosphere per scene; disabling this one.", this); enabled = false; return; }
            Instance = this;
        }

        void OnDisable()
        {
            if (Instance != this) return;
            Instance = null;
            Shader.SetGlobalFloat(FlashId, 0f);
            Shader.SetGlobalFloat(PoolCountId, 0f);
            if (globalLight && !ownGlobal) { globalLight.color = globalColor0; globalLight.intensity = globalIntensity0; }
            foreach (var c in candles) if (c.art) c.art.SetPositionAndRotation(c.artPos0, c.artRot0);
        }

        void Start() => EnsureBuilt();

        void EnsureBuilt()
        {
            if (built) return;
            built = true;
            if (!glowShader) glowShader = Shader.Find("Ghastly/ManorGlow");
            if (!mistShader) mistShader = Shader.Find("Ghastly/ManorMist");
            if (!mirrorShader) mirrorShader = Shader.Find("Ghastly/ManorMirror");
            worldBounds = new Bounds(level.center, new Vector3(level.width + 40f, level.height + 40f, 10f));
            Shader.SetGlobalTexture(NoiseId, ManorFxKit.Noise());

            FindGlobalLight();
            BuildCandles();
            BuildStorm();
            BuildAir();
            BuildBats();
            nextStrike = Time.realtimeSinceStartup + Random.Range(2.5f, 5f);   // the first one comes soon
            nextBats = Time.realtimeSinceStartup + Random.Range(batInterval.x * 0.4f, batInterval.y * 0.6f);
        }

        void LateUpdate()
        {
            if (!built) return;
            float t = Time.realtimeSinceStartup;
            dt = Mathf.Min(t - now, 0.1f);
            now = t;
            if (!cam) cam = Camera.main;
            calm01 = Mathf.MoveTowards(calm01, Calm ? 1f : 0f, Time.unscaledDeltaTime * 1.2f);
            FindPlayer();

            UpdateStorm();
            UpdateCandles();
            UpdateAmbient();
            UpdateAir();
            UpdateBats();
            UpdateMirrors();

            Shader.SetGlobalFloat(TimeId, now);
            Shader.SetGlobalFloat(FlashId, 0f);   // the mist and the mirrors don't flash: only the windows do
            Shader.SetGlobalColor(FlashColId, lightningColor);
            Shader.SetGlobalFloat(LiveId, Mathf.Lerp(1f, 0.55f, calm01));
            Shader.SetGlobalColor(CandleColId, candleColor);
        }

        void OnDestroy()
        {
            foreach (var m in ownedMaterials) if (m) Destroy(m);
            foreach (var b in batches) b.Destroy();
            if (unitQuad) Destroy(unitQuad);
        }

        readonly List<Material> ownedMaterials = new();
        readonly List<ManorBatch> batches = new();

        Material Own(Material m) { ownedMaterials.Add(m); return m; }
        ManorBatch Batch(string name, Material m, int order) { var b = new ManorBatch(name, transform, m, order, worldBounds); batches.Add(b); return b; }

        /// <summary>The camera's view in world space, with a margin.</summary>
        Rect View(float margin)
        {
            if (!cam) return new Rect(level.xMin - margin, level.yMin - margin, level.width + margin * 2, level.height + margin * 2);
            float h = cam.orthographicSize, w = h * cam.aspect;
            Vector2 c = cam.transform.position;
            return new Rect(c.x - w - margin, c.y - h - margin, (w + margin) * 2f, (h + margin) * 2f);
        }

        void FindPlayer()
        {
            if (player || now < nextPlayerSearch) return;
            nextPlayerSearch = now + 1f;
            var pc = FindAnyObjectByType<PlayerController>();
            if (pc) player = pc.transform;
        }

        static int[] AllSortingLayers()
        {
            var ids = new int[SortingLayer.layers.Length];
            for (int i = 0; i < ids.Length; i++) ids[i] = SortingLayer.layers[i].id;
            return ids;
        }

        Light2D NewLight(string name, Light2D.LightType type, Color color)
        {
            var l = new GameObject(name).AddComponent<Light2D>();
            l.transform.SetParent(transform, false);
            l.lightType = type;
            l.color = color;
            l.targetSortingLayers = AllSortingLayers();
            return l;
        }

        // ---------------------------------------------------------------- ambient

        void FindGlobalLight()
        {
            foreach (var l in FindObjectsByType<Light2D>(FindObjectsInactive.Exclude))
                if (l.lightType == Light2D.LightType.Global) { globalLight = l; break; }
            if (!globalLight)
            {
                globalLight = NewLight("Manor Global Light", Light2D.LightType.Global, ambientRed);
                globalLight.intensity = ambientIntensity;
                ownGlobal = true;
            }
            globalColor0 = globalLight.color;
            globalIntensity0 = globalLight.intensity;
        }

        void UpdateAmbient()
        {
            if (!globalLight || !driveGlobalLight) return;
            float ph = now * Mathf.PI * 2f / Mathf.Max(1f, breathePeriod);
            float mix = 0.5f + 0.5f * Mathf.Sin(ph);
            Color amb = Color.Lerp(ambientRed, ambientViolet, mix * mix * (3f - 2f * mix));
            float breath = 1f + 0.1f * Mathf.Sin(ph * 1.37f + 1.1f);
            // Lightning doesn't touch the room's light: it only comes in through the windows (their glow, shafts and lights).
            globalLight.color = amb;
            globalLight.intensity = ambientIntensity * breath * Mathf.Lerp(1f, 0.78f, calm01);
        }

        // ---------------------------------------------------------------- candles

        sealed class Candle
        {
            public Vector2 hang, ring;
            public Transform art; public Vector3 artPos0; public Quaternion artRot0;
            public Light2D glow, pool, wash;
            public Color washColor;
            public float seed, angle, vel, k = 1f;
            public Vector2 ringNow, poolNow;
        }
        readonly List<Candle> candles = new();
        readonly Vector4[] poolData = new Vector4[8];

        void BuildCandles()
        {
            foreach (var h in chandeliers) AddCandle(h);
        }

        Candle AddCandle(Vector2 hang)
        {
            var c = new Candle { hang = hang, ring = hang + Vector2.down * candleDrop, seed = Random.value * 100f };
            c.glow = NewLight("Candle Glow", Light2D.LightType.Point, candleColor);
            c.glow.pointLightInnerRadius = candleRadius * 0.08f;
            c.glow.pointLightOuterRadius = candleRadius;
            c.glow.falloffIntensity = 0.55f;
            c.pool = NewLight("Candle Pool", Light2D.LightType.Point, Color.Lerp(candleColor, ambientRed, 0.25f));
            c.pool.pointLightInnerRadius = poolRadius * 0.15f;
            c.pool.pointLightOuterRadius = poolRadius;
            c.pool.falloffIntensity = 0.7f;
            if (wallWash)
            {
                c.washColor = (candles.Count & 1) == 0 ? ambientRed : ambientViolet;
                c.wash = NewLight("Wall Wash", Light2D.LightType.Point, c.washColor);
                c.wash.transform.position = new Vector3(hang.x, wallY + wallWashHeight);
                c.wash.pointLightInnerRadius = 0.4f;
                c.wash.pointLightOuterRadius = 3.4f;
                c.wash.falloffIntensity = 0.55f;
            }
            candles.Add(c);
            return c;
        }

        void UpdateCandles()
        {
            float live = Mathf.Lerp(1f, 0.6f, calm01);
            int pools = 0;
            Rect view = View(6f);
            foreach (var c in candles)
            {
                // Flicker: layered noise, so no two chandeliers pulse in step (as Flicker does for torches).
                float t = now * 6.5f + c.seed;
                float n = Mathf.PerlinNoise(t, c.seed) * 0.7f + Mathf.PerlinNoise(t * 2.6f, c.seed + 7f) * 0.3f;
                c.k = (1f + (n - 0.5f) * 0.42f) * live;

                // Sway on the chain: a slow pendulum plus a damped kick from the storm's gusts.
                float a = Mathf.Sin(now * 1.35f + c.seed) * 0.6f + Mathf.Sin(now * 0.53f + c.seed * 2f) * 0.4f;
                c.vel += (-c.angle * 9f - c.vel * 1.4f) * dt;
                c.angle += c.vel * dt;
                float deg = swayDegrees * Mathf.Lerp(1f, 0.35f, calm01) * a + c.angle;
                var rot = Quaternion.Euler(0f, 0f, deg);
                if (c.art)
                {
                    Vector3 pivot = c.hang;
                    c.art.SetPositionAndRotation(pivot + rot * (c.artPos0 - pivot), rot * c.artRot0);
                }
                c.ringNow = c.hang + (Vector2)(rot * (c.ring - c.hang));
                c.poolNow = new Vector2(c.ringNow.x + (c.ringNow.x - c.hang.x) * 0.6f, c.hang.y - poolDrop);

                bool vis = view.Contains(c.ringNow) || view.Contains(c.poolNow);
                c.glow.enabled = c.pool.enabled = vis;
                c.glow.transform.position = c.ringNow;
                c.glow.intensity = candleIntensity * c.k;
                c.pool.transform.position = c.poolNow;
                c.pool.intensity = poolIntensity * (0.85f + 0.15f * c.k) * live;
                if (c.wash)
                {
                    c.wash.enabled = vis;
                    c.wash.intensity = wallWashIntensity * live * (0.85f + 0.15f * Mathf.Sin(now * 0.5f + c.seed));
                }
                if (vis && pools < poolData.Length) poolData[pools++] = new Vector4(c.poolNow.x, c.poolNow.y, poolRadius * 1.1f, c.k);
            }
            Shader.SetGlobalVectorArray(PoolsId, poolData);
            Shader.SetGlobalFloat(PoolCountId, pools);
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.8f, 0.2f, 0.35f, 0.8f);
            Gizmos.DrawWireCube(level.center, level.size);
            Gizmos.DrawLine(new Vector3(level.xMin, wallY), new Vector3(level.xMax, wallY));
            Gizmos.color = new Color(0.75f, 0.7f, 1f, 0.9f);
            foreach (var w in windows) Gizmos.DrawWireCube(w.center, w.size);
            Gizmos.color = new Color(1f, 0.6f, 0.25f, 0.9f);
            foreach (var c in chandeliers) { Gizmos.DrawWireSphere(c, 0.25f); Gizmos.DrawLine(c, c + Vector2.down * candleDrop); }
            Gizmos.color = new Color(0.5f, 0.3f, 0.6f, 0.9f);
            foreach (var r in batRoosts) Gizmos.DrawWireCube(r, new Vector3(0.5f, 0.3f));
            foreach (var w in cobwebs) Gizmos.DrawLine(w.corner, w.corner + new Vector2(w.spreadRight ? w.size : -w.size, -w.size));
            Gizmos.color = new Color(0.6f, 0.5f, 0.7f, 0.5f);
            foreach (var z in mistZones) Gizmos.DrawLine(new Vector3(z.x, level.yMin + 0.3f), new Vector3(z.y, level.yMin + 0.3f));
        }
    }
}

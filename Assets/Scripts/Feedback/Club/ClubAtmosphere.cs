using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Ghastly
{
    /// <summary>
    /// The Basement's atmosphere, all generated at runtime: parallax fog layers (a few large camera-following quads
    /// running Ghastly/ClubFog), cyan moving-head beams that swing and re-aim on bar boundaries (drawn as
    /// volumetric cones inside the fog, with a Light2D pool and glossy glints where each meets the floor), a
    /// beat-locked strobe, an occasional laser fan and mirror-ball sparkles. No pink or purple light anywhere.
    /// Enemies are turned into silhouettes (ClubSilhouette) as they appear, and the characters' ground shadows are
    /// hidden: in the club's dark and strobe they only got in the way. One per scene (the Basement).
    ///
    /// The strobe lights the room like a light, by each thing's own colours, and the same for everyone and everything:
    /// the subjects (Felipe, enemies, the DJ, the crowd) and every other sprite in the room (the bar, stools,
    /// speakers, booth, columns, crates, door, signs, the back wall). Silhouettes show their colours through the
    /// black (Ghastly/SilhouetteSprite's _Reveal); everyone else gets a ClubStrobeSubject overlay. The floor,
    /// the fog, the global light and the screen as a whole never flash. Photosensitivity: about one flash a second on
    /// beats 1 and 3, eased in and out over ~0.3 s rather than popped, and hard-limited to 2 in any second (well under WCAG 2.3.1's 3).
    /// </summary>
    [DisallowMultipleComponent]
    public class ClubAtmosphere : MonoBehaviour
    {
        /// <summary>Strobe strength for the settings menu: 0 = off, 1 = full.</summary>
        public static float StrobeIntensity = 0.75f;
        /// <summary>The atmosphere in the current scene, if any.</summary>
        public static ClubAtmosphere Instance { get; private set; }
        /// <summary>Hard safety limit (WCAG 2.3.1): never more than this many flashes in any one second.</summary>
        public const int MaxFlashesPerSecond = 2;

        [Header("Level")]
        [SerializeField] Rect level = new(0f, -6f, 64f, 12f);
        [Tooltip("World y of the line where the back wall meets the floor.")]
        [SerializeField] float wallY = 1.4f;

        [Header("Beams")]
        [SerializeField] List<Vector2> fixtures = new()
        {
            new(18, 5.4f), new(26, 5.4f), new(34, 5.4f), new(42, 5.4f),
        };
        [SerializeField] Color cyan = new(0.12f, 0.82f, 1f);
        [SerializeField, Range(0f, 2f)] float beamIntensity = 1f;
        [Tooltip("Cone radius where it meets the floor, as a fraction of the beam's length.")]
        [SerializeField, Range(0.03f, 0.3f)] float beamSpread = 0.15f;
        [SerializeField] bool floorLights = true;
        [SerializeField] float floorLightIntensity = 1.6f;
        [SerializeField] float floorLightRadius = 2.6f;

        [Header("Fog")]
        [SerializeField] Color hazeBlue = new(0.14f, 0.26f, 0.6f);
        [SerializeField] Color hazeTeal = new(0.1f, 0.5f, 0.62f);
        [SerializeField, Range(0f, 2f)] float fogDensity = 1f;
        [Tooltip("How much the haze in front of characters thins out around the player.")]
        [SerializeField, Range(0f, 1f)] float playerClearing = 0.85f;

        [Header("Extras")]
        [SerializeField] bool laserFan = true;
        [SerializeField] Vector2 laserOrigin = new(30f, 5.7f);
        [SerializeField] bool mirrorBall = true;
        [SerializeField] bool silhouetteEnemies = true;
        [Tooltip("Hide the ground shadow (the child sprite named Shadow) under Felipe, the enemies and the DJ.")]
        [SerializeField] bool hideCharacterShadows = true;
        [Tooltip("Let the strobe catch Felipe, the DJ and the crowd too (enemies catch it on their silhouette rim).")]
        [SerializeField] bool strobeSubjects = true;
        [Tooltip("Let the strobe catch every other sprite in the room as well (never the floor).")]
        [SerializeField] bool strobeProps = true;
        [Tooltip("How strongly the strobe lights people, props and the back wall, by their own colours. Keep the silhouette material's _Reveal the same.")]
        [SerializeField, Range(0f, 2f)] float propFlash = 0.8f;

        [Header("Assets (assigned by default; runtime fallbacks use Shader.Find)")]
        [SerializeField] Shader fogShader;
        [SerializeField] Shader flashShader;
        [SerializeField] Material silhouetteMaterial;

        /// <summary>Dims everything (beams, lasers, sparkles) and stops the strobe, e.g. for cutscenes.</summary>
        public bool Calm;

        /// <summary>The strobe pulse showing right now (0..1, after StrobeIntensity and Calm).</summary>
        public float StrobeLevel { get; private set; }
        public Rect Level { get => level; set => level = value; }
        public float WallY { get => wallY; set => wallY = value; }
        public IReadOnlyList<Vector2> Fixtures => fixtures;

        const int MaxBeams = 12;
        /// <summary>Sorting order of the beam cones: YSort gives -100 * root y, so this is in front of the speakers (-168),
        /// the DJ booth (-163) and the DJ, and behind the bar and columns (-158), the crowd and anyone on the floor.</summary>
        const int ConeOrder = -160;
        const float FlashRise = 0.06f, FlashFall = 0.26f;   // eased in and out: a pulse, not a pop
        const float FlashPeak = 0.8f;
        const float MinFlashGap = 0.45f;                    // just under a beat at 124 BPM (0.484 s)

        struct Layer { public MeshRenderer r; public Material m; public float yMin, yMax; }
        readonly List<Layer> layers = new();
        Material flashMat, propFlashMat, floorFlashMat;
        readonly HashSet<SpriteRenderer> strobeSeen = new();
        readonly List<SpriteRenderer> shadows = new();
        Mesh quad;
        Camera cam;

        Vector2[] aimFrom, aimTo, hit;
        Light2D[] pools;
        readonly Vector4[] segs = new Vector4[MaxBeams], cols = new Vector4[MaxBeams];
        int bar = int.MinValue;
        float barStart;

        Light2D globalLight; float globalBase; bool ownGlobal;
        readonly Queue<float> flashTimes = new();
        float lastFlash = -10f, flashAt = -10f;
        float calm01, nextScan;
        Transform player; float nextPlayerSearch;

        static Texture2D noise;

        static readonly int SegId = Shader.PropertyToID("_ClubBeamSeg"), ColId = Shader.PropertyToID("_ClubBeamCol"),
            CountId = Shader.PropertyToID("_ClubBeamCount"), SpreadId = Shader.PropertyToID("_ClubBeamSpread"),
            WashAId = Shader.PropertyToID("_ClubWashA"), WashBId = Shader.PropertyToID("_ClubWashB"),
            StrobeId = Shader.PropertyToID("_ClubStrobe"), StrobeColId = Shader.PropertyToID("_ClubStrobeCol"),
            LiveId = Shader.PropertyToID("_ClubLive"), TimeId = Shader.PropertyToID("_ClubTime"),
            BarPhaseId = Shader.PropertyToID("_ClubBarPhase"), LaserId = Shader.PropertyToID("_ClubLaser"),
            LaserColId = Shader.PropertyToID("_ClubLaserCol"), ClearId = Shader.PropertyToID("_Clear"),
            DarkId = Shader.PropertyToID("_ClubDark");

        static readonly Color StrobeColor = new(0.95f, 0.97f, 1f);   // plain cool white, never red

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { Instance = null; noise = null; }

        void OnEnable()
        {
            if (Instance && Instance != this) { Debug.LogWarning("Only one ClubAtmosphere per scene; disabling this one.", this); enabled = false; return; }
            Instance = this;
            ClubBeat.OnBeat += OnBeat;
        }

        void OnDisable()
        {
            ClubBeat.OnBeat -= OnBeat;
            if (Instance != this) return;
            Instance = null;
            Shader.SetGlobalFloat(CountId, 0f);
            Shader.SetGlobalFloat(StrobeId, 0f);
            if (globalLight && !ownGlobal) globalLight.intensity = globalBase;
        }

        void Start()
        {
            if (!fogShader) fogShader = Shader.Find("Ghastly/ClubFog");
            if (!flashShader) flashShader = Shader.Find("Ghastly/ClubFlash");
            if (silhouetteMaterial) ClubSilhouette.Material = silhouetteMaterial;
            if (flashShader)
            {
                // People and props alike: lit by their own colours only, no outline or flat lift. The floor sprite:
                // the same, above the wall line only.
                ClubStrobeSubject.Material = flashMat = new Material(flashShader) { name = "ClubFlash (runtime)" };
                flashMat.SetFloat("_Body", propFlash);
                flashMat.SetFloat("_Lift", 0f);
                flashMat.SetFloat("_Rim", 0f);
                propFlashMat = new Material(flashMat) { name = "ClubFlash Prop (runtime)" };
                floorFlashMat = new Material(flashMat) { name = "ClubFlash Wall (runtime)" };
                floorFlashMat.SetFloat("_MinY", wallY);
                ClubStrobeSubject.PropMaterial = propFlashMat;
                ClubStrobeSubject.FloorMaterial = floorFlashMat;
            }

            quad = new Mesh { name = "ClubQuad" };
            quad.SetVertices(new[] { new Vector3(0, 0), new Vector3(1, 0), new Vector3(0, 1), new Vector3(1, 1) });
            quad.SetTriangles(new[] { 0, 2, 1, 2, 3, 1 }, 0);
            quad.bounds = new Bounds(new Vector3(0.5f, 0.5f), new Vector3(1, 1, 1));

            BuildFog();
            BuildBeams();
            FindGlobalLight();
        }

        // ---------------------------------------------------------------- fog

        void BuildFog()
        {
            float b = level.yMin, t = level.yMax, w = wallY;
            // order, band (yMin, yMax, softBottom, softTop), low, alpha, scale+drift, parallax, wisp, gains, laser, clear
            //  - The far haze: the coloured air everything stands in; carries the cones, fixture glows, lasers, sparkles.
            //    (Its cones are drawn by "Beam Cones Back" below, in front of the back-wall rig.)
            AddLayer("Haze Back", -900, new(b - 3, t + 3, 0, 0), 0f, 0.58f, new(0.045f, 0.07f, 0.012f, 0.004f), 0.1f,
                new(0.0f, 0.95f), new(0f, 1f, 0f, mirrorBall ? 0.8f : 0f), laserFan ? 1f : 0f, 0f);
            //  - The thick bank between the back wall and the mid ground.
            AddLayer("Fog Wall", -890, new(w - 2.2f, w + 3.4f, 1.6f, 2.4f), 0f, 0.8f, new(0.07f, 0.12f, 0.02f, 0.006f), 0.2f,
                new(0.15f, 0.85f), new(0f, 0f, 0f, 0f), 0f, 0f);
            //  - The two layers' beam cones, light only (no haze), drawn at ConeOrder: in front of the speakers, DJ booth and
            //    DJ against the back wall, so a beam that lands on the floor in front of them doesn't vanish behind them
            //    and come back out of their middle (Fog Mid draws the lower cone in front of everything). Same band, noise
            //    and gains as before, so the cones look as they did.
            AddLayer("Beam Cones Back", ConeOrder, new(b - 3, t + 3, 0, 0), 0f, 0f, new(0.045f, 0.07f, 0.012f, 0.004f), 0.1f,
                new(0.0f, 0.95f), new(1.1f, 0f, 0f, 0f), 0f, 0f);
            AddLayer("Beam Cones Wall", ConeOrder, new(w - 2.2f, w + 3.4f, 1.6f, 2.4f), 0f, 0f, new(0.07f, 0.12f, 0.02f, 0.006f), 0.2f,
                new(0.15f, 0.85f), new(0.7f, 0f, 0f, 0f), 0f, 0f);
            //  - Low fog lying over the floor (thickest toward the front), with the beam pools and glints on the floor.
            AddLayer("Fog Floor", -880, new(b - 2, w + 0.6f, 0.5f, 1.4f), 0.55f, 0.42f, new(0.09f, 0.16f, -0.025f, 0.004f), 0.35f,
                new(0.25f, 0.9f), new(0.45f, 0f, 1f, mirrorBall ? 0.45f : 0f), 0f, 0f);
            //  - Depth fog at sorting order 0: in front of anyone standing further back than y = 0, behind anyone nearer.
            AddLayer("Fog Mid", 0, new(w - 3.2f, w + 1.6f, 2.2f, 1.2f), 0f, 0.42f, new(0.08f, 0.14f, 0.03f, -0.005f), 0.5f,
                new(0.3f, 0.9f), new(0.5f, 0f, 0f, 0f), 0f, playerClearing);
            //  - A light foreground veil along the bottom of the screen; always thinned around the player.
            AddLayer("Haze Front", 2400, new(b - 3, b + 3.6f, 0f, 2.6f), 0f, 0.2f, new(0.05f, 0.08f, 0.05f, 0.01f), -0.3f,
                new(0.35f, 0.95f), new(0.25f, 0f, 0f, 0f), 0f, 1f);

        }

        void AddLayer(string name, int order, Vector4 band, float low, float alpha, Vector4 scale, float parallax,
            Vector2 wisp, Vector4 gains, float laser, float clear)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = quad;
            var r = go.AddComponent<MeshRenderer>();
            var m = new Material(fogShader) { name = name + " (runtime)" };
            m.SetTexture("_NoiseTex", Noise());
            m.SetVector("_Band", band);
            m.SetFloat("_Low", low);
            m.SetFloat("_Alpha", Mathf.Clamp01(alpha * fogDensity));
            m.SetVector("_Scale", scale);
            m.SetFloat("_Parallax", parallax);
            m.SetVector("_Wisp", wisp);
            m.SetVector("_Gains", gains);
            m.SetFloat("_Laser", laser);
            m.SetVector(ClearId, new Vector4(0, 0, 0, clear));
            Setup(r, m, order);
            layers.Add(new Layer { r = r, m = m, yMin = band.x, yMax = band.y });
        }

        static void Setup(MeshRenderer r, Material m, int order)
        {
            r.sharedMaterial = m;
            r.sortingOrder = order;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        /// <summary>A tileable fractal value-noise texture (256², single channel), built once.</summary>
        static Texture2D Noise()
        {
            if (noise) return noise;
            const int N = 256;
            noise = new Texture2D(N, N, TextureFormat.R8, true, true) { name = "ClubFogNoise", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
            var px = new byte[N * N];
            var rng = new System.Random(1243);
            int[] periods = { 4, 8, 16, 32 };
            float[] amps = { 0.5f, 0.28f, 0.15f, 0.07f };
            var lattices = new float[periods.Length][];
            for (int o = 0; o < periods.Length; o++)
            {
                lattices[o] = new float[periods[o] * periods[o]];
                for (int i = 0; i < lattices[o].Length; i++) lattices[o][i] = (float)rng.NextDouble();
            }
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float v = 0f;
                    for (int o = 0; o < periods.Length; o++)
                    {
                        int p = periods[o];
                        float fx = x * p / (float)N, fy = y * p / (float)N;
                        int x0 = (int)fx, y0 = (int)fy, x1 = (x0 + 1) % p, y1 = (y0 + 1) % p;
                        float tx = fx - x0, ty = fy - y0;
                        tx = tx * tx * (3 - 2 * tx); ty = ty * ty * (3 - 2 * ty);
                        var l = lattices[o];
                        float a = Mathf.Lerp(l[y0 * p + x0], l[y0 * p + x1], tx);
                        float c = Mathf.Lerp(l[y1 * p + x0], l[y1 * p + x1], tx);
                        v += Mathf.Lerp(a, c, ty) * amps[o];
                    }
                    px[y * N + x] = (byte)Mathf.Clamp(Mathf.RoundToInt((v - 0.1f) / 0.8f * 255f), 0, 255);
                }
            noise.SetPixelData(px, 0);
            noise.Apply(true, true);
            return noise;
        }

        // ---------------------------------------------------------------- beams

        void BuildBeams()
        {
            int n = Mathf.Min(fixtures.Count, MaxBeams);
            if (fixtures.Count > MaxBeams) Debug.LogWarning($"ClubAtmosphere draws at most {MaxBeams} beams.", this);
            aimFrom = new Vector2[n]; aimTo = new Vector2[n]; hit = new Vector2[n]; pools = new Light2D[n];
            for (int i = 0; i < n; i++) aimFrom[i] = aimTo[i] = hit[i] = new Vector2(fixtures[i].x, FloorMid);
            if (!floorLights) return;
            var layersIds = new int[SortingLayer.layers.Length];
            for (int i = 0; i < layersIds.Length; i++) layersIds[i] = SortingLayer.layers[i].id;
            for (int i = 0; i < n; i++)
            {
                var l = new GameObject("Beam Pool " + i).AddComponent<Light2D>();
                l.transform.SetParent(transform, false);
                l.lightType = Light2D.LightType.Point;
                l.pointLightInnerRadius = floorLightRadius * 0.1f;
                l.pointLightOuterRadius = floorLightRadius;
                l.falloffIntensity = 0.6f;
                l.targetSortingLayers = layersIds;
                pools[i] = l;
            }
        }

        float FloorMin => level.yMin + 1.2f;
        float FloorMax => wallY - 0.4f;
        float FloorMid => (FloorMin + FloorMax) * 0.5f;

        /// <summary>Re-aim every beam for a new bar: one of several looks, cycling.</summary>
        void ChooseAims(int barNo)
        {
            int n = aimTo.Length;
            if (n == 0) return;
            float mid = (n - 1) * 0.5f;
            float cx = 0f; foreach (var f in fixtures) cx += f.x; cx /= fixtures.Count;
            var rng = new System.Random(barNo * 7919 + 17);
            int look = ((barNo % 6) + 6) % 6;
            for (int i = 0; i < n; i++)
            {
                Vector2 f = fixtures[i], a;
                float k = i - mid;
                switch (look)
                {
                    case 0: a = new(f.x + k * 0.5f, FloorMid); break;                                   // near-straight down
                    case 1: a = new(Mathf.Lerp(f.x, cx, 0.8f), Mathf.Lerp(FloorMin, FloorMax, 0.55f)); break; // converge centre
                    case 2: a = new(f.x + ((i & 1) == 0 ? 4.5f : -4.5f), Mathf.Lerp(FloorMin, FloorMax, 0.4f)); break; // criss-cross
                    case 3: a = new(f.x + k * 2.2f, FloorMin + 0.6f); break;                            // wide fan to the front
                    case 4: a = new(f.x + (float)(rng.NextDouble() * 10 - 5), Mathf.Lerp(FloorMin, FloorMax, (float)rng.NextDouble())); break;
                    default: a = new(f.x + ((barNo & 2) == 0 ? 3.5f : -3.5f), Mathf.Lerp(FloorMin, FloorMax, 0.65f)); break; // all lean together
                }
                a.x = Mathf.Clamp(a.x, level.xMin + 0.5f, level.xMax - 0.5f);
                a.y = Mathf.Clamp(a.y, FloorMin, FloorMax);
                aimFrom[i] = hit[i];
                aimTo[i] = a;
            }
        }

        void UpdateBeams(float now)
        {
            int n = aimTo.Length;
            int b = ClubBeat.Bar;
            if (b != bar) { bar = b; barStart = now; ChooseAims(b); }
            float move = Mathf.Clamp01((now - barStart) / (ClubBeat.SecondsPerBeat * 1.5f));
            move = move * move * (3f - 2f * move);
            float pulse = 1f + 0.18f * Mathf.Pow(1f - ClubBeat.Phase, 3f);   // a little kick on every beat
            float live = Mathf.Lerp(1f, 0.25f, calm01);
            for (int i = 0; i < n; i++)
            {
                Vector2 sway = new(Mathf.Sin(now * 0.9f + i * 1.7f) * 0.6f, Mathf.Sin(now * 0.63f + i * 2.3f) * 0.3f);
                hit[i] = Vector2.Lerp(aimFrom[i], aimTo[i], move);
                Vector2 h = hit[i] + sway;
                Color c = cyan;
                float inten = beamIntensity * pulse * live;
                segs[i] = new Vector4(fixtures[i].x, fixtures[i].y, h.x, h.y);
                cols[i] = new Vector4(c.r, c.g, c.b, inten);
                if (pools[i])
                {
                    pools[i].transform.position = new Vector3(h.x, h.y, 0f);
                    pools[i].color = c;
                    pools[i].intensity = floorLightIntensity * inten;
                }
            }
            Shader.SetGlobalVectorArray(SegId, segs);
            Shader.SetGlobalVectorArray(ColId, cols);
            Shader.SetGlobalFloat(CountId, n);
            Shader.SetGlobalFloat(SpreadId, beamSpread);
        }

        /// <summary>The beam colour lighting a world point (weighted toward the nearest/brightest beam).</summary>
        public Color BeamColorAt(Vector2 p)
        {
            Color sum = Color.black; float w = 0f;
            if (hit == null) return Color.Lerp(hazeBlue, hazeTeal, 0.5f);
            for (int i = 0; i < hit.Length; i++)
            {
                Vector2 a = fixtures[i], ab = hit[i] - a;
                float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-4f));
                float d2 = (a + ab * t - p).sqrMagnitude;
                float k = cols[i].w / (1f + d2);
                sum += new Color(cols[i].x, cols[i].y, cols[i].z) * k; w += k;
            }
            return w > 0f ? sum / w : Color.Lerp(hazeBlue, hazeTeal, 0.5f);
        }

        // ---------------------------------------------------------------- strobe

        void FindGlobalLight()
        {
            foreach (var l in FindObjectsByType<Light2D>(FindObjectsInactive.Exclude))
                if (l.lightType == Light2D.LightType.Global) { globalLight = l; break; }
            if (!globalLight)
            {
                globalLight = new GameObject("Club Global Light").AddComponent<Light2D>();
                globalLight.transform.SetParent(transform, false);
                globalLight.lightType = Light2D.LightType.Global;
                globalLight.color = new Color(0.58f, 0.66f, 0.86f);
                globalLight.intensity = 0.4f;
                ownGlobal = true;
            }
            globalBase = globalLight.intensity;
        }

        void OnBeat(int beat)
        {
            if (!enabled || Calm || StrobeIntensity <= 0f) return;
            int inBar = ((beat % 4) + 4) % 4;
            // Beats 1 and 3 only: about one flash a second at 124 BPM.
            if (inBar == 0 || inBar == 2) TryFlash();
        }

        /// <summary>Fire a strobe flash now, unless the safety limiter forbids it. Returns whether it flashed.</summary>
        public bool TryFlash()
        {
            float now = Time.realtimeSinceStartup;
            while (flashTimes.Count > 0 && now - flashTimes.Peek() >= 1f) flashTimes.Dequeue();
            if (now - lastFlash < MinFlashGap || flashTimes.Count >= MaxFlashesPerSecond) return false;
            flashTimes.Enqueue(now);
            lastFlash = flashAt = now;
            return true;
        }

        void UpdateStrobe()
        {
            // Only the overlays and silhouettes take this (their shaders read _ClubStrobe); the global light just follows Calm.
            float t = Time.realtimeSinceStartup - flashAt;
            float k = t < FlashRise ? Mathf.SmoothStep(0f, 1f, t / FlashRise)
                    : t < FlashRise + FlashFall ? Mathf.SmoothStep(1f, 0f, (t - FlashRise) / FlashFall) : 0f;
            StrobeLevel = k * FlashPeak * Mathf.Clamp01(StrobeIntensity) * (1f - calm01);
            if (globalLight) globalLight.intensity = globalBase * Mathf.Lerp(1f, 0.7f, calm01);
            Shader.SetGlobalFloat(StrobeId, StrobeLevel);
            Shader.SetGlobalColor(StrobeColId, StrobeColor);
        }

        // ---------------------------------------------------------------- frame

        void LateUpdate()
        {
            float now = Time.realtimeSinceStartup;
            calm01 = Mathf.MoveTowards(calm01, Calm ? 1f : 0f, Time.unscaledDeltaTime * 1.5f);

            Shader.SetGlobalFloat(TimeId, now);
            Shader.SetGlobalFloat(BarPhaseId, ClubBeat.BarPhase);
            Shader.SetGlobalFloat(LiveId, Mathf.Lerp(1f, 0.3f, calm01));
            Shader.SetGlobalColor(WashAId, hazeBlue);
            Shader.SetGlobalColor(WashBId, hazeTeal);
            Shader.SetGlobalVector(DarkId, new Vector4(wallY + 1.2f, level.yMax + 1f, 0f, 0f));

            HideShadows();
            UpdateBeams(now);
            UpdateStrobe();
            UpdateLaser();
            PlaceLayers();

            if (now >= nextScan)
            {
                nextScan = now + 0.25f;
                if (hideCharacterShadows) FindShadows();
                if (silhouetteEnemies) SilhouetteEnemies();
                if (strobeSubjects) StrobeSubjects();
                if (strobeProps) StrobeProps();
            }
        }

        void UpdateLaser()
        {
            if (!laserFan) { Shader.SetGlobalVector(LaserColId, Vector4.zero); return; }
            // Every 4 bars the fan sweeps for 2 of them, fading in and out.
            float bars = ClubBeat.Bar + ClubBeat.BarPhase;
            float cyc = Mathf.Repeat(bars, 4f);
            float on = cyc < 2f ? Mathf.Sin(cyc / 2f * Mathf.PI) : 0f;
            on = Mathf.Clamp01(on * 2.2f) * Mathf.Lerp(1f, 0f, calm01);
            float angle = Mathf.Sin(cyc / 2f * Mathf.PI * 2f) * 0.55f;
            Color c = cyan;
            Shader.SetGlobalVector(LaserId, new Vector4(laserOrigin.x, laserOrigin.y, angle, 0.085f));
            Shader.SetGlobalVector(LaserColId, new Vector4(c.r, c.g, c.b, on * 0.6f));
        }

        void PlaceLayers()
        {
            if (!cam) cam = Camera.main;
            if (!cam) return;
            float halfH = cam.orthographicSize, halfW = halfH * cam.aspect;
            Vector2 c = cam.transform.position;
            // A margin covers shake and a frame of camera lag.
            float x0 = c.x - halfW - 1f, x1 = c.x + halfW + 1f, vy0 = c.y - halfH - 1f, vy1 = c.y + halfH + 1f;

            Vector4 clear = Vector4.zero;
            if (Time.realtimeSinceStartup >= nextPlayerSearch && !player)
            {
                nextPlayerSearch = Time.realtimeSinceStartup + 1f;
                var pc = FindAnyObjectByType<PlayerController>();
                if (pc) player = pc.transform;
            }
            if (player)
            {
                Vector2 pc = player.position; float r = 1.5f;
                var sr = player.GetComponentInChildren<SpriteRenderer>();
                if (sr) { var bb = sr.bounds; pc = bb.center; r = Mathf.Max(1.3f, bb.extents.y * 1.5f); }
                clear = new Vector4(pc.x, pc.y, r, 0f);
            }

            foreach (var l in layers)
            {
                float y0 = Mathf.Max(vy0, l.yMin), y1 = Mathf.Min(vy1, l.yMax);
                bool visible = y1 > y0;
                l.r.enabled = visible;
                if (!visible) continue;
                l.r.transform.position = new Vector3(x0, y0, 0f);
                l.r.transform.localScale = new Vector3(x1 - x0, y1 - y0, 1f);
                var cl = l.m.GetVector(ClearId);
                l.m.SetVector(ClearId, new Vector4(clear.x, clear.y, player ? clear.z : 0f, cl.w));
            }
        }

        void FindShadows()
        {
            shadows.RemoveAll(r => !r);
            foreach (var h in FindObjectsByType<Health>(FindObjectsInactive.Exclude))
                foreach (var r in h.GetComponentsInChildren<SpriteRenderer>(true))
                    if (r.name == "Shadow" && !shadows.Contains(r)) { r.enabled = false; shadows.Add(r); }
        }

        // Every frame, in case something (a cutscene, a respawn) switches one back on.
        void HideShadows()
        {
            for (int i = 0; i < shadows.Count; i++) if (shadows[i]) shadows[i].enabled = false;
        }

        void SilhouetteEnemies()
        {
            foreach (var h in FindObjectsByType<Health>(FindObjectsInactive.Exclude))
                // Every enemy, the DJ included.
                if (h.Team == Team.Enemy && !h.GetComponent<ClubSilhouette>()) ClubSilhouette.Apply(h.gameObject);
        }

        void StrobeSubjects()
        {
            // Everyone with health (Felipe, enemies, the DJ) and the crowd. Silhouetted sprites are skipped by the
            // overlay itself, since their own shader already takes the strobe.
            foreach (var h in FindObjectsByType<Health>(FindObjectsInactive.Exclude))
                if (!h.GetComponent<ClubStrobeSubject>()) ClubStrobeSubject.Apply(h.gameObject);
            foreach (var d in FindObjectsByType<Dancer>(FindObjectsInactive.Exclude))
                if (!d.GetComponent<ClubStrobeSubject>()) ClubStrobeSubject.Apply(d.gameObject);
        }

        void StrobeProps()
        {
            // Every other sprite in the room, each on its own. Characters are left to StrobeSubjects (run first), the
            // copies, silhouettes and health bars are skipped, and the floor sprite only lights above the wall line.
            var silhouette = ClubSilhouette.Material;
            strobeSeen.RemoveWhere(r => !r);   // shots, sparks and pickups come and go
            foreach (var r in FindObjectsByType<SpriteRenderer>(FindObjectsInactive.Exclude))
            {
                if (!strobeSeen.Add(r)) continue;
                var m = r.sharedMaterial;
                if (ClubStrobeSubject.IsFlash(m) || (silhouette && m == silhouette)) continue;
                var owner = r.GetComponentInParent<ClubStrobeSubject>();
                if ((owner && owner.KindOf == ClubStrobeSubject.Kind.Subject) || r.GetComponentInParent<Health>() || r.GetComponentInParent<Dancer>()
                    || r.GetComponentInParent<WorldHealthBar>() || r.GetComponentInParent<BasementFallbackFx>()) continue;
                bool floor = r.name == "Floor" || (r.sprite && r.sprite.name.StartsWith("BasementFloor"));
                ClubStrobeSubject.Apply(r.gameObject, floor ? ClubStrobeSubject.Kind.Floor : ClubStrobeSubject.Kind.Prop);
            }
        }

        void OnDestroy()
        {
            foreach (var l in layers) if (l.m) Destroy(l.m);
            if (flashMat) Destroy(flashMat);
            if (propFlashMat) Destroy(propFlashMat);
            if (floorFlashMat) Destroy(floorFlashMat);
            if (quad) Destroy(quad);
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.3f, 0.85f, 1f, 0.8f);
            Gizmos.DrawWireCube(level.center, level.size);
            Gizmos.DrawLine(new Vector3(level.xMin, wallY), new Vector3(level.xMax, wallY));
            foreach (var f in fixtures) Gizmos.DrawWireSphere(f, 0.2f);
            Gizmos.DrawWireSphere(laserOrigin, 0.15f);
        }
    }
}

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Ghastly
{
    /// <summary>
    /// Procedural textures for The Dark Manor (built once, no art files): fog noise, a soft dot, the window atlas
    /// (a gothic lancet and a rose window, used both for the panes' flare and the shafts they throw) and the
    /// two-frame bat. Shared by every ManorAtmosphere.
    /// </summary>
    static class ManorFxKit
    {
        static Texture2D noise, dot, windows;
        static Sprite[] bat;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { noise = dot = windows = null; bat = null; }

        /// <summary>A tileable fractal value-noise texture (256², single channel).</summary>
        public static Texture2D Noise()
        {
            if (noise) return noise;
            const int N = 256;
            noise = new Texture2D(N, N, TextureFormat.R8, true, true) { name = "ManorNoise", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
            var px = new byte[N * N];
            var rng = new System.Random(6661);
            int[] periods = { 4, 8, 16, 32 };
            float[] amps = { 0.5f, 0.28f, 0.15f, 0.07f };
            var lat = new float[periods.Length][];
            for (int o = 0; o < periods.Length; o++)
            {
                lat[o] = new float[periods[o] * periods[o]];
                for (int i = 0; i < lat[o].Length; i++) lat[o][i] = (float)rng.NextDouble();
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
                        var l = lat[o];
                        v += Mathf.Lerp(Mathf.Lerp(l[y0 * p + x0], l[y0 * p + x1], tx), Mathf.Lerp(l[y1 * p + x0], l[y1 * p + x1], tx), ty) * amps[o];
                    }
                    px[y * N + x] = (byte)Mathf.Clamp(Mathf.RoundToInt((v - 0.1f) / 0.8f * 255f), 0, 255);
                }
            noise.SetPixelData(px, 0);
            noise.Apply(true, true);
            return noise;
        }

        /// <summary>A soft round dot: white, alpha falling off smoothly to the edge.</summary>
        public static Texture2D Dot()
        {
            if (dot) return dot;
            const int N = 32;
            dot = new Texture2D(N, N, TextureFormat.RGBA32, false) { name = "ManorDot", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float d = new Vector2((x + 0.5f) / N * 2 - 1, (y + 0.5f) / N * 2 - 1).magnitude;
                    float a = Mathf.Clamp01(1f - d);
                    a = a * a * (3 - 2 * a);
                    px[y * N + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
            dot.SetPixels32(px);
            dot.Apply(false, true);
            return dot;
        }

        /// <summary>UV rects in the window atlas.</summary>
        public static readonly Rect LancetUV = new(0f, 0f, 0.5f, 1f), RoseUV = new(0.5f, 0f, 0.5f, 1f);

        /// <summary>128x64: left half a pointed gothic lancet with a mullion and two transoms, right half a rose window
        /// with eight spokes. Alpha = glass (lets light through), softened so the shafts' edges are not hard.</summary>
        public static Texture2D Windows()
        {
            if (windows) return windows;
            const int W = 128, H = 64;
            var a = new float[W * H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < 64; x++)
                {
                    // Lancet: straight jambs up to the spring line, then a pointed arch drawn as the overlap of two
                    // circles of radius R whose centres sit just past the middle on the opposite sides.
                    const float cx = 31.5f, hw = 22f, spring = 30f, R = hw * 1.2f, off = R - hw;
                    float dx = Mathf.Abs(x - cx);
                    bool inside = y >= 2 && dx <= hw;
                    if (inside && y > spring)
                        inside = new Vector2(x - (cx + off), y - spring).magnitude <= R && new Vector2(x - (cx - off), y - spring).magnitude <= R;
                    bool bar = dx < 1.6f || Mathf.Abs(y - 11f) < 1.1f || Mathf.Abs(y - 21f) < 1.1f || Mathf.Abs(y - 39f) < 0.9f;
                    a[y * W + x] = inside && !bar ? 1f : 0f;
                }
            for (int y = 0; y < H; y++)
                for (int x = 64; x < W; x++)
                {
                    Vector2 d = new(x - 95.5f, y - 31.5f);
                    float r = d.magnitude, ang = Mathf.Atan2(d.y, d.x);
                    bool inside = r <= 29.5f;
                    bool petal = r > 10.5f && Mathf.Abs(Mathf.Repeat(ang + Mathf.PI / 8f, Mathf.PI / 4f) - Mathf.PI / 8f) * r < 1.4f;
                    bool ring = Mathf.Abs(r - 9.5f) < 1.2f || Mathf.Abs(r - 21f) < 0.9f;
                    a[y * W + x] = inside && !petal && !ring ? 1f : 0f;
                }
            // Two box-blur passes soften the leading.
            var b = new float[W * H];
            for (int pass = 0; pass < 2; pass++)
            {
                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                    {
                        int half = x < 64 ? 0 : 64;
                        float s = 0f; int n = 0;
                        for (int oy = -1; oy <= 1; oy++)
                            for (int ox = -1; ox <= 1; ox++)
                            {
                                int xx = x + ox, yy = y + oy;
                                if (xx < half || xx >= half + 64 || yy < 0 || yy >= H) { n++; continue; }
                                s += a[yy * W + xx]; n++;
                            }
                        b[y * W + x] = s / n;
                    }
                (a, b) = (b, a);
            }
            windows = new Texture2D(W, H, TextureFormat.RGBA32, false) { name = "ManorWindows", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[W * H];
            for (int i = 0; i < px.Length; i++) px[i] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(a[i]) * 255));
            windows.SetPixels32(px);
            windows.Apply(false, true);
            return windows;
        }

        /// <summary>The bat: two 18x10 pixel frames (wings up, wings down), near-black violet with ember eyes.</summary>
        public static Sprite[] Bat()
        {
            if (bat != null && bat[0]) return bat;
            const int FW = 18, FH = 10;
            var tex = new Texture2D(FW * 2, FH, TextureFormat.RGBA32, false) { name = "ManorBat", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Point };
            var px = new Color32[FW * 2 * FH];
            var body = new Color32(26, 12, 32, 255);
            var wing = new Color32(40, 20, 48, 255);
            var eye = new Color32(255, 70, 60, 255);
            void Set(int f, int x, int y, Color32 c) { if (x >= 0 && x < FW && y >= 0 && y < FH) px[y * FW * 2 + f * FW + x] = c; }
            for (int f = 0; f < 2; f++)
            {
                // Body and head (centre column 8..9), ears.
                for (int y = 3; y <= 6; y++) for (int x = 7; x <= 10; x++) Set(f, x, y, body);
                Set(f, 8, 7, body); Set(f, 9, 7, body); Set(f, 7, 8, body); Set(f, 10, 8, body);
                Set(f, 8, 5, eye); Set(f, 9, 5, eye);
                for (int s = 0; s < 2; s++)
                {
                    int dir = s == 0 ? -1 : 1, root = s == 0 ? 7 : 10;
                    for (int i = 1; i <= 7; i++)
                    {
                        int x = root + dir * i;
                        // Frame 0: wings raised in a V. Frame 1: wings swept down.
                        int yTop = f == 0 ? 5 + i / 2 : 6 - i / 2;
                        int thick = i < 3 ? 3 : i < 6 ? 2 : 1;
                        for (int k = 0; k < thick; k++) Set(f, x, yTop - k, wing);
                        // Scalloped trailing edge.
                        if (i % 2 == 0 && thick > 1) Set(f, x, yTop - thick, new Color32(0, 0, 0, 0));
                    }
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            const float ppu = 24f;
            bat = new[]
            {
                Sprite.Create(tex, new Rect(0, 0, FW, FH), new Vector2(0.5f, 0.5f), ppu, 0, SpriteMeshType.FullRect),
                Sprite.Create(tex, new Rect(FW, 0, FW, FH), new Vector2(0.5f, 0.5f), ppu, 0, SpriteMeshType.FullRect),
            };
            return bat;
        }

        public static void Setup(Renderer r, Material m, int order)
        {
            r.sharedMaterial = m;
            r.sortingOrder = order;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        public static Material Mat(Shader s, string name, Texture tex, bool additive)
        {
            var m = new Material(s) { name = name + " (runtime)" };
            m.SetTexture("_MainTex", tex);
            m.SetFloat("_Additive", additive ? 1f : 0f);
            return m;
        }
    }

    /// <summary>One dynamic mesh of many quads (rebuilt each frame it changes), drawn by one MeshRenderer.</summary>
    sealed class ManorBatch
    {
        public readonly MeshRenderer Renderer;
        readonly Mesh mesh;
        readonly List<Vector3> v = new(256);
        readonly List<Color> c = new(256);
        readonly List<Vector2> uv = new(256);
        readonly List<int> t = new(384);
        Bounds bounds;

        public ManorBatch(string name, Transform parent, Material m, int order, Bounds bounds)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            mesh = new Mesh { name = name };
            mesh.MarkDynamic();
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            Renderer = go.AddComponent<MeshRenderer>();
            ManorFxKit.Setup(Renderer, m, order);
            this.bounds = bounds;
        }

        public int Count => v.Count / 4;
        public void Clear() { v.Clear(); c.Clear(); uv.Clear(); t.Clear(); }

        /// <summary>A quad from four corners: bl, br, tl, tr, with per-corner uv and colour.</summary>
        public void Quad(Vector2 bl, Vector2 br, Vector2 tl, Vector2 tr, Vector2 ubl, Vector2 ubr, Vector2 utl, Vector2 utr,
            Color cbl, Color cbr, Color ctl, Color ctr)
        {
            int i = v.Count;
            v.Add(bl); v.Add(br); v.Add(tl); v.Add(tr);
            uv.Add(ubl); uv.Add(ubr); uv.Add(utl); uv.Add(utr);
            c.Add(cbl); c.Add(cbr); c.Add(ctl); c.Add(ctr);
            t.Add(i); t.Add(i + 2); t.Add(i + 1); t.Add(i + 2); t.Add(i + 3); t.Add(i + 1);
        }

        /// <summary>An axis-aligned sprite-like quad, centre and size, full uv.</summary>
        public void Sprite(Vector2 centre, float size, Color col)
        {
            float h = size * 0.5f;
            Quad(centre + new Vector2(-h, -h), centre + new Vector2(h, -h), centre + new Vector2(-h, h), centre + new Vector2(h, h),
                new(0, 0), new(1, 0), new(0, 1), new(1, 1), col, col, col, col);
        }

        /// <summary>A thin strand segment.</summary>
        public void Line(Vector2 a, Vector2 b, float width, Color col)
        {
            Vector2 d = b - a;
            float len = d.magnitude;
            if (len < 1e-5f) return;
            Vector2 n = new Vector2(-d.y, d.x) / len * (width * 0.5f);
            Quad(a - n, b - n, a + n, b + n, new(0.5f, 0.5f), new(0.5f, 0.5f), new(0.5f, 0.5f), new(0.5f, 0.5f), col, col, col, col);
        }

        public void Apply()
        {
            mesh.Clear();
            Renderer.enabled = v.Count > 0;
            if (v.Count == 0) return;
            mesh.SetVertices(v);
            mesh.SetColors(c);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(t, 0, false);
            mesh.bounds = bounds;
        }

        public void Destroy() { if (mesh) Object.Destroy(mesh); }
    }
}

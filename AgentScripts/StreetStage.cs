using System.Collections.Generic;
using System.IO;
using System.Linq;
using Ghastly;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

// Street-side stage for Brawler.unity:
//  - cuts the corner building (and its utility pole / bollards as separate props) out of its black background,
//  - paints a pixel-art street floor (sidewalks, curbs, asphalt, markings, crosswalk, manhole, drains, puddles),
//  - places the building in the upper right with a footprint collider, y-sorting and Light2D glows.
// Re-runnable. Edits the open Brawler scene but does not save it.
public static class StreetStage
{
    const string BuildingSrc = "Assets/Sprites/35df21e9-84d8-4e80-a956-5a650a82139d.png";
    const string StageDir = "Assets/Sprites/Stage";
    const string Scratch = "/private/tmp/claude-501/s/909650978578/";

    // ---- Layout (world units). Arena interior is x -10..10, y -6..6 and the camera stays inside it. ----
    // Big enough to loom over the fighters. Its back meets the top of the stage and its far (east) end runs out of
    // frame to the right, so it reads as a larger building on the corner of the cross-street.
    const float PPU = 140f;
    static readonly Vector2 ArtOrigin = new(1.0f, -0.5f);   // world position of the cut-out's bottom-left
    const float FeetToRoot = 0.38f;         // characters' root sits this far above their feet
    const float CharRadius = 0.4f;

    // The building art draws its kerb in perspective: the bottom of its curb face runs along
    // row = CurbRow0 + Tilt * column of Building.png. The street is laid out in a frame rotated by that angle,
    // so the main road's north kerb continues the art's kerb across the whole stage.
    const float Tilt = 0.04f, CurbRow0 = 855f; const int ArtRows = 910;
    static readonly float TiltCos = Mathf.Cos(Mathf.Atan(Tilt)), TiltSin = Mathf.Sin(Mathf.Atan(Tilt));
    static Vector2 ToStreet(float x, float y) => new(x * TiltCos - y * TiltSin, x * TiltSin + y * TiltCos);
    static Vector2 FromStreet(float xr, float yr) => new(xr * TiltCos + yr * TiltSin, -xr * TiltSin + yr * TiltCos);

    // Street bands, in the street frame (y across the road). Main road: north kerb on the art's kerb line.
    static readonly float CurbFaceBottom = (ArtOrigin.y + (ArtRows - CurbRow0) / PPU + Tilt * ArtOrigin.x) * TiltCos;
    static readonly float CurbTop = CurbFaceBottom + 0.15f, RoadTop = CurbFaceBottom - 0.13f;
    static readonly float RoadBottom = RoadTop - 3.67f, SouthCurbBottom = RoadBottom - 0.17f;
    // Stage edges, tilted with the street: the far side (base of the buildings across the top) and the near edge.
    // Sidewalk beyond these lines is drawn as a dark edge band, and the boundary walls follow the same lines.
    static float TopLine(float x) => 5.35f - Tilt * x;
    static float BottomLine(float x) => -5.35f - Tilt * x;
    // Cross-street (north-south) on the building's west side.
    const float CrossLeft = -3.2f, CrossRight = 0.95f;
    const int FloorPPU = 32;

    // ---------------- Building cut-out ----------------
    static Color32[] LoadTopDown(string path, out int w, out int h)
    {
        var t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        t.LoadImage(File.ReadAllBytes(path));
        w = t.width; h = t.height;
        var px = t.GetPixels32(); var o = new Color32[px.Length];
        for (int y = 0; y < h; y++) System.Array.Copy(px, (h - 1 - y) * w, o, y * w, w);
        Object.DestroyImmediate(t);
        return o;
    }

    static int Max(Color32 c) => Mathf.Max(c.r, Mathf.Max(c.g, c.b));

    /// <summary>Top-down RGBA (trimmed) with the black background transparent; the art's dark outline is kept.</summary>
    public static Color32[] CutBuilding(out int w, out int h)
    {
        var px = LoadTopDown(BuildingSrc, out int W, out int H);
        var black = px.Select(c => Max(c) <= 8).ToArray();
        var bg = new bool[px.Length]; var seen = new bool[px.Length];
        var st = new Stack<int>();
        for (int s = 0; s < px.Length; s++)
        {
            if (!black[s] || seen[s]) continue;
            var members = new List<int>(); bool border = false;
            seen[s] = true; st.Push(s);
            while (st.Count > 0)
            {
                int i = st.Pop(); members.Add(i);
                int x = i % W, y = i / W;
                if (x == 0 || y == 0 || x == W - 1 || y == H - 1) border = true;
                if (x > 0 && black[i - 1] && !seen[i - 1]) { seen[i - 1] = true; st.Push(i - 1); }
                if (x < W - 1 && black[i + 1] && !seen[i + 1]) { seen[i + 1] = true; st.Push(i + 1); }
                if (y > 0 && black[i - W] && !seen[i - W]) { seen[i - W] = true; st.Push(i - W); }
                if (y < H - 1 && black[i + W] && !seen[i + W]) { seen[i + W] = true; st.Push(i + W); }
            }
            if (border || members.Count > 150) foreach (var i in members) bg[i] = true;
        }
        // Keep a 3px dark outline around the art (the source's own outline pixels).
        var keep = (bool[])bg.Clone();
        for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
        {
            int i = y * W + x; if (!bg[i]) continue;
            bool near = false;
            for (int dy = -3; dy <= 3 && !near; dy++) for (int dx = -3; dx <= 3 && !near; dx++)
            {
                int xx = x + dx, yy = y + dy;
                if (xx >= 0 && yy >= 0 && xx < W && yy < H && !bg[yy * W + xx]) near = true;
            }
            if (near) keep[i] = false;
        }
        bg = keep;
        // Trim.
        int x0 = W, y0 = H, x1 = -1, y1 = -1;
        for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
            if (!bg[y * W + x]) { x0 = Mathf.Min(x0, x); x1 = Mathf.Max(x1, x); y0 = Mathf.Min(y0, y); y1 = Mathf.Max(y1, y); }
        w = x1 - x0 + 1; h = y1 - y0 + 1;
        var o = new Color32[w * h];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
        {
            int i = (y + y0) * W + x + x0; var c = px[i];
            o[y * w + x] = bg[i] ? new Color32(0, 0, 0, 0) : new Color32(c.r, c.g, c.b, 255);
        }
        // The facade is solid: fill dark mortar the flood fill leaked into, from below the roof down to the sidewalk.
        for (int x = 272 + D; x <= 1335 + D && x < w; x++)
        {
            int last = -1;
            for (int y = h - 1; y >= 0; y--) if (o[y * w + x].a > 0) { last = y; break; }
            for (int y = 330 + D; y <= last; y++)
                if (o[y * w + x].a == 0) { var c = px[(y + y0) * W + x + x0]; o[y * w + x] = new Color32(c.r, c.g, c.b, 255); }
        }
        return o;
    }

    // Props split off the building so characters can pass in front of / behind them (trimmed, top-down coords).
    struct Prop { public string name; public System.Func<int, int, bool> inside; public int baseX, baseY; public float radius; }
    static readonly Prop[] Props =
    {
        new Prop { name = "UtilityPole", baseX = 131, baseY = 805, radius = 0.12f,
            inside = (x, y) => (x >= 78 && x <= 198 && y >= 100 && y < 300) || (x >= 78 && x <= 174 && y >= 300 && y < 700) || (x >= 78 && x <= 158 && y >= 700 && y <= 808) },
        new Prop { name = "Bollard_A", baseX = 237, baseY = 822, radius = 0.09f, inside = (x, y) => x >= 223 && x <= 252 && y >= 714 && y <= 812 },
        new Prop { name = "Bollard_B", baseX = 1161, baseY = 877, radius = 0.09f, inside = (x, y) => x >= 1144 && x <= 1179 && y >= 770 && y <= 879 },
    };

    // Measurements above were taken on the cut before its 3px outline was kept; D shifts them to the final trim.
    const int D = 3;
    static Vector2 ArtToWorld(float x, float yTopDown, int h) => ArtOrigin + new Vector2((x + D) / PPU, (h - yTopDown - D) / PPU);

    // ---------------- Street floor ----------------
    static uint Hash(int x, int y, int s = 0) { unchecked { uint h = (uint)(x * 374761393 + y * 668265263 + s * 2147483647); h = (h ^ (h >> 13)) * 1274126177; return h ^ (h >> 16); } }
    static float Rand(int x, int y, int s = 0) => (Hash(x, y, s) & 0xFFFF) / 65535f;
    static Color32 C(int r, int g, int b) => new((byte)Mathf.Clamp(r, 0, 255), (byte)Mathf.Clamp(g, 0, 255), (byte)Mathf.Clamp(b, 0, 255), 255);
    static Color32 Add(Color32 c, int d) => C(c.r + d, c.g + d, c.b + d);
    static Color32 Mix(Color32 a, Color32 b, float t) => Color32.Lerp(a, b, t);

    // Bottom-up pixels, 20x12 units at 32 px/unit. A main road running east-west, and a cross-street running north
    // from it up the building's west side (the pole on the building's sidewalk marks the corner).
    public static Color32[] PaintStreet(out int W, out int H)
    {
        W = 20 * FloorPPU; H = 12 * FloorPPU;
        int TW = W, TH = H;
        var o = new Color32[W * H];
        var rng = new System.Random(1033);
        var slab = C(66, 49, 53); var grout = C(36, 25, 31); var asphalt = C(37, 32, 41);
        var curbTop = C(122, 96, 90); var curbFace = C(66, 49, 54); var gutter = C(22, 17, 23);
        var yellow = C(168, 128, 66); var white = C(150, 140, 136);
        float px = 1f / FloorPPU;
        const float CurbW = 0.12f, R = 0.6f;

        // The building's flat roof runs back behind its parapet to the top of the frame.
        float roofLeft = ArtToWorld(272, 0, 0).x, roofBottom = 1.0f;

        // Surface at a world point: 0 road, 1 sidewalk, 2 curb top, 3 curb face, 4 gutter, 5 far-side building base, 6 south curb, 7 roof
        int SurfaceCore(float wx, float wy)
        {
            if (wx >= roofLeft && wy >= roofBottom) return 7;
            var sp = ToStreet(wx, wy); float x = sp.x, y = sp.y;
            if (y < RoadTop)
            {
                if (y >= RoadBottom) return 0;
                if (x > CrossLeft - R && x < CrossRight + R)
                {   // the cross-street's south leg, running out of frame
                    if (x >= CrossLeft && x <= CrossRight) return 0;
                    float scx = x < CrossLeft ? CrossLeft - R : CrossRight + R, scy = RoadBottom - R;
                    if (y > scy)
                    {
                        float d = Vector2.Distance(new Vector2(x, y), new Vector2(scx, scy));
                        if (d > R) return 0;
                        if (d > R - (RoadBottom - SouthCurbBottom)) return 6;
                    }
                    else if (x > CrossLeft - CurbW && x < CrossLeft || x > CrossRight && x < CrossRight + CurbW) return 2;
                    return 1;
                }
                if (y >= SouthCurbBottom) return 6;
                return 1;
            }
            bool inMouth = x > CrossLeft - R && x < CrossRight + R;
            if (!inMouth)
            {
                if (y < CurbFaceBottom) return 4;
                if (y < CurbTop - 2 * px) return 3;
                if (y < CurbTop) return 2;
                return 1;
            }
            if (x >= CrossLeft && x <= CrossRight) return 0;
            float cx = x < CrossLeft ? CrossLeft - R : CrossRight + R, cy = CurbTop + R;
            if (y < cy)
            {   // rounded kerb at the corner
                float d = Vector2.Distance(new Vector2(x, y), new Vector2(cx, cy));
                if (d > R) return 0;
                if (d > R - CurbW) return 2;
            }
            else if (x > CrossLeft - CurbW && x < CrossLeft || x > CrossRight && x < CrossRight + CurbW) return 2;
            return 1;
        }
        int Surface(float wx, float wy)
        {
            int k = SurfaceCore(wx, wy);
            return k == 1 && (wy >= TopLine(wx) || wy <= BottomLine(wx)) ? 5 : k;   // the roads run on out of frame
        }
        bool IsRoad(float x, float y) => Surface(x, y) == 0;

        for (int v = 0; v < H; v++) for (int u = 0; u < W; u++)
        {
            float x = -10f + (u + 0.5f) / FloorPPU, y = -6f + (v + 0.5f) / FloorPPU;
            var sr = ToStreet(x, y);
            Color32 c;
            switch (Surface(x, y))
            {
                case 0:
                    c = Add(asphalt, (int)(Rand(u, v, 4) * 8) - 4);
                    float s = Rand(u, v, 5);
                    if (s < 0.025f) c = Add(c, 10); else if (s > 0.975f) c = Add(c, -8);
                    if (!IsRoad(x, y + 0.12f) && Surface(x, y + 0.12f) != 6) c = Add(c, -6);           // shade under the north kerbs
                    if (!IsRoad(x - px, y) || !IsRoad(x + px, y)) c = Add(c, -10);                    // kerb edge along the cross-street
                    break;
                case 1:
                {   // running-bond slabs, 1 x 0.5 units, like the paving in the building art
                    const int SH = FloorPPU / 2;
                    float fx = (sr.x + 12f) * FloorPPU, fy = (sr.y + 8f) * FloorPPU;   // slabs follow the street's angle
                    int row = Mathf.FloorToInt(fy / SH);
                    int uu = Mathf.FloorToInt(fx) + (row % 2 == 0 ? 0 : FloorPPU / 2);
                    int su = uu / FloorPPU, lu = uu % FloorPPU, lv = Mathf.FloorToInt(fy) % SH;
                    c = Add(slab, (int)(Rand(su, row, 7) * 16) - 8 + (int)(Rand(u, v, 1) * 6) - 3);
                    float grime = Rand(u >> 3, v >> 3, 15) * 0.6f + Rand(u >> 2, v >> 2, 16) * 0.4f;
                    if (grime > 0.7f) c = Add(c, -6);
                    if (Rand(u >> 1, v >> 1, 2) < 0.04f) c = Add(c, -8);
                    if (lu == 0 || lv == 0) c = grout;
                    else if (lv == SH - 1) c = Add(c, 14);
                    else if (lv == 1) c = Add(c, -8);
                    if (y > TopLine(x) - 0.6f) c = Mix(c, C(28, 20, 26), (y - (TopLine(x) - 0.6f)) / 0.6f * 0.5f);   // far-side shade
                    break;
                }
                case 2: c = Add(curbTop, (int)(Rand(u, v, 6) * 6) - 3); break;
                case 3: c = Add(curbFace, (int)(Rand(u, v, 3) * 6) - (u % 64 == 0 ? 12 : 0)); break;
                case 4: c = gutter; break;
                case 7:
                    c = Add(C(34, 29, 37), (int)(Rand(u, v, 30) * 6) - 3);
                    if (Rand(u, v, 31) < 0.08f) c = Add(c, 14);                                     // gravel
                    if (Mathf.Repeat(y, 1.3f) < px || Mathf.Repeat(x - roofLeft, 2.1f) < px) c = Add(c, -9);   // membrane seams
                    if (x < roofLeft + 0.14f) c = x < roofLeft + 2 * px ? C(104, 82, 82) : C(72, 56, 60);   // parapet along the cross-street
                    break;
                case 5:
                    bool lip = y > 0 ? y < TopLine(x) + 2f / FloorPPU : y > BottomLine(x) - 2f / FloorPPU;
                    c = lip ? C(70, 52, 56) : Add(C(28, 20, 26), (int)(Rand(u, v) * 4));
                    break;
                default: c = sr.y >= RoadBottom - 2f / FloorPPU ? C(30, 22, 28) : Add(curbTop, (int)(Rand(u, v, 6) * 6) - (u % 64 == 0 ? 20 : 0)); break;
            }
            o[v * W + u] = c;
        }

        void Set(float x, float y, Color32 c) { int u = Mathf.FloorToInt((x + 10f) * FloorPPU), v = Mathf.FloorToInt((y + 6f) * FloorPPU); if (u >= 0 && v >= 0 && u < TW && v < TH) o[v * TW + u] = c; }
        Color32 Get(float x, float y) { int u = Mathf.FloorToInt((x + 10f) * FloorPPU), v = Mathf.FloorToInt((y + 6f) * FloorPPU); return o[Mathf.Clamp(v, 0, TH - 1) * TW + Mathf.Clamp(u, 0, TW - 1)]; }
        // Road paint, positioned in the street frame (stepped at half a pixel; each texel painted once).
        float hp = px * 0.5f;
        var painted = new bool[TW * TH];
        void Paint(float xr, float yr, Color32 col, int seed)
        {
            var wp = FromStreet(xr, yr);
            int pu = Mathf.FloorToInt((wp.x + 10f) * FloorPPU), pv = Mathf.FloorToInt((wp.y + 6f) * FloorPPU);
            if (pu < 0 || pv < 0 || pu >= TW || pv >= TH || painted[pv * TW + pu]) return;
            painted[pv * TW + pu] = true;
            int bu = Mathf.FloorToInt(xr * 32), bv = Mathf.FloorToInt(yr * 32);
            float wear = Rand(bu >> 3, bv >> 2, seed) * 0.65f + Rand(bu >> 1, bv >> 1, seed + 7) * 0.35f;
            if (wear < 0.2f) return;
            o[pv * TW + pu] = Mix(o[pv * TW + pu], col, wear < 0.32f ? 0.35f : 0.75f);
        }

        // Main road: dashed centre line, broken at the intersection and its crosswalk.
        float mid = (RoadTop + RoadBottom) * 0.5f, xm = (CrossLeft + CrossRight) * 0.5f;
        float cwL = CrossLeft - R - 2.2f, cwR = CrossLeft - R - 0.3f;              // west crosswalk
        float ceL = CrossRight + R + 0.3f, ceR = CrossRight + R + 2.2f;            // east crosswalk
        for (float x = -10f; x < 10f; x += hp)
        {
            if (x > cwL - 0.6f && x < ceR + 0.6f) continue;
            if (Mathf.Repeat(x + 10f, 2.5f) > 1.5f) continue;
            for (int k = -2; k <= 1; k++) Paint(x, mid + k * px, yellow, 9);
        }
        // Crosswalks over the main road on both sides of the junction, with stop lines for each direction
        // (traffic keeps right: eastbound in the south lane, westbound in the north lane).
        for (float y = RoadBottom + 0.12f; y < RoadTop - 0.1f; y += hp)
            if (Mathf.Repeat(y - RoadBottom - 0.12f, 0.5f) < 0.3f)
            {
                for (float x = cwL; x < cwR; x += hp) Paint(x, y, white, 10);
                for (float x = ceL; x < ceR; x += hp) Paint(x, y, white, 14);
            }
        for (float y = RoadBottom + 0.1f; y < mid - 0.08f; y += hp) for (float x = cwL - 0.4f; x < cwL - 0.28f; x += hp) Paint(x, y, white, 15);
        for (float y = mid + 0.08f; y < RoadTop - 0.1f; y += hp) for (float x = ceR + 0.28f; x < ceR + 0.4f; x += hp) Paint(x, y, white, 16);
        // South leg of the cross-street: crosswalk and the northbound stop line.
        for (float x = CrossLeft + 0.15f; x < CrossRight - 0.15f; x += hp)
            if (Mathf.Repeat(x - CrossLeft - 0.15f, 0.5f) < 0.3f)
                for (float y = RoadBottom - 1.3f; y < RoadBottom - 0.25f; y += hp) Paint(x, y, white, 17);
        for (float x = xm + 0.08f; x < CrossRight - 0.12f; x += hp)
            for (float y = RoadBottom - 1.55f; y < RoadBottom - 1.43f; y += hp) Paint(x, y, white, 18);
        // Cross-street: crosswalk at its mouth, stop line, dashed centre line running north out of frame.
        for (float x = CrossLeft + 0.15f; x < CrossRight - 0.15f; x += hp)
            if (Mathf.Repeat(x - CrossLeft - 0.15f, 0.5f) < 0.3f)
                for (float y = CurbTop + 0.25f; y < CurbTop + 1.35f; y += hp) Paint(x, y, white, 11);
        for (float x = CrossLeft + 0.12f; x < xm - 0.08f; x += hp)
            for (float y = CurbTop + 1.5f; y < CurbTop + 1.62f; y += hp) Paint(x, y, white, 12);
        for (float y = CurbTop + 1.9f; y < 6f; y += hp)
        {
            if (Mathf.Repeat(y - CurbTop - 1.9f, 2.5f) > 1.5f) continue;
            for (int k = -2; k <= 1; k++) Paint(xm + k * px, y, yellow, 13);
        }

        // Cracks (random walks) on the asphalt, a few on the sidewalks.
        for (int n = 0; n < 22; n++)
        {
            float x, y; int tries = 0;
            do { x = (float)(rng.NextDouble() * 19 - 9.5); y = (float)(rng.NextDouble() * 11 - 5.5); tries++; }
            while (tries < 50 && (n < 17) != IsRoad(x, y));
            float a = (float)(rng.NextDouble() * Mathf.PI * 2);
            int len = rng.Next(20, 60);
            for (int i = 0; i < len; i++)
            {
                a += (float)(rng.NextDouble() - 0.5) * 0.9f;
                x += Mathf.Cos(a) * px; y += Mathf.Sin(a) * px;
                Set(x, y, Add(Get(x, y), -16));
                if (rng.NextDouble() < 0.05)
                {
                    float b = a + 1.2f;
                    for (int j = 0; j < 6; j++) { float bx = x + Mathf.Cos(b) * px * j, by = y + Mathf.Sin(b) * px * j; Set(bx, by, Add(Get(bx, by), -12)); }
                }
            }
        }

        // Oil stains.
        foreach (var (sx, sy, r) in new[] { (-6.5f, -1.6f, 0.45f), (4.2f, -3.3f, 0.35f), (-1.6f, 3.2f, 0.3f), (-0.6f, -1.3f, 0.35f) })
            for (float y = sy - r; y < sy + r; y += px) for (float x = sx - r * 1.6f; x < sx + r * 1.6f; x += px)
            {
                float d = Mathf.Pow((x - sx) / (r * 1.6f), 2) + Mathf.Pow((y - sy) / r, 2);
                if (d < 1f && IsRoad(x, y) && Rand(Mathf.FloorToInt(x * 32), Mathf.FloorToInt(y * 32), 11) < 1.1f - d) Set(x, y, Add(Get(x, y), -6));
            }

        // Puddles: irregular dark water with a few smeared reflections of the red neon.
        foreach (var (sx, sy, rx, ry, seed) in new[] { (7.0f, -1.5f, 1.0f, 0.32f, 1), (-7.6f, -3.0f, 0.55f, 0.18f, 2), (-2.2f, 4.2f, 0.45f, 0.16f, 3) })
        {
            bool In(float x, float y)
            {
                float best = 9f;
                for (int k = 0; k < 3; k++)
                {
                    float ox = (Rand(seed, k, 20) - 0.5f) * rx, oy = (Rand(seed, k, 21) - 0.5f) * ry * 0.8f;
                    float sc = 0.6f + Rand(seed, k, 22) * 0.4f;
                    best = Mathf.Min(best, Mathf.Pow((x - sx - ox) / (rx * sc), 2) + Mathf.Pow((y - sy - oy) / (ry * sc), 2));
                }
                return best < 1f;
            }
            for (float y = sy - ry * 1.5f; y < sy + ry * 1.5f; y += px) for (float x = sx - rx * 1.6f; x < sx + rx * 1.6f; x += px)
            {
                if (!In(x, y)) continue;
                bool rim = !In(x + px, y) || !In(x - px, y) || !In(x, y + px) || !In(x, y - px);
                Set(x, y, rim ? C(54, 48, 62) : Add(C(26, 24, 36), (int)((y - sy) / ry * -4)));
            }
            for (int k = 0; k < 5; k++)
            {
                float yy = sy + (Rand(seed, k, 23) - 0.5f) * ry * 0.9f, xx = sx + (Rand(seed, k, 24) - 0.5f) * rx * 1.2f;
                int len = 4 + (int)(Rand(seed, k, 25) * 10);
                for (int i = 0; i < len; i++)
                {
                    float x = xx + i * px;
                    if (!In(x, yy) || !In(x, yy + px)) continue;
                    Set(x, yy, i == 0 || i == len - 1 ? C(90, 30, 36) : C(140, 36, 38));
                }
            }
        }

        // Manhole cover in the junction.
        {
            float cx = -1.0f, cy = -3.35f, r = 0.42f;
            for (float y = cy - r; y <= cy + r; y += px) for (float x = cx - r; x <= cx + r; x += px)
            {
                float d = Mathf.Sqrt(Mathf.Pow(x - cx, 2) + Mathf.Pow((y - cy) / 0.8f, 2));
                if (d > r) continue;
                Color32 c = d > r - 1.5f * px ? C(20, 16, 22) : d > r - 3f * px ? C(70, 62, 70) : C(48, 42, 50);
                if (d < r - 4f * px && (Mathf.Repeat((x - cx) * 32, 5) < 1 || Mathf.Repeat((y - cy) * 32, 4) < 1)) c = C(36, 31, 38);
                if (d < r - 4f * px && Rand(Mathf.FloorToInt(x * 32), Mathf.FloorToInt(y * 32), 14) < 0.06f) c = C(80, 56, 46);
                Set(x, y, c);
            }
        }

        // Storm drains (street frame): along the main road's kerbs, and one on the cross-street.
        void Drain(float dx, float dy, float w, float h, bool vertical)
        {
            for (float y = dy; y < dy + h; y += hp) for (float x = dx; x < dx + w; x += hp)
            {
                bool frame = y < dy + 2 * px || y > dy + h - 2 * px || x < dx + 2 * px || x > dx + w - 2 * px;
                float along = vertical ? (y - dy) : (x - dx);
                var wp = FromStreet(x, y);
                Set(wp.x, wp.y, frame ? C(64, 58, 66) : Mathf.Repeat(along * 32, 4) < 2 ? C(14, 11, 16) : C(44, 40, 48));
            }
        }
        Drain(-7.8f, RoadTop - 0.26f, 0.85f, 0.24f, false);
        Drain(5.0f, RoadTop - 0.26f, 0.85f, 0.24f, false);
        Drain(4.6f, RoadBottom + 0.02f, 0.85f, 0.24f, false);
        Drain(CrossRight - 0.28f, 3.4f, 0.24f, 0.85f, true);

        // Roof furniture: a vent stack and an access hatch.
        for (float y = 5.25f; y < 5.75f; y += px) for (float x = 4.75f; x < 5.25f; x += px)
        {
            float d = Mathf.Pow((x - 5f) / 0.25f, 2) + Mathf.Pow((y - 5.5f) / 0.25f, 2);
            if (d <= 1f) Set(x, y, d > 0.7f ? C(84, 80, 90) : d > 0.4f ? C(56, 52, 60) : C(14, 11, 16));
        }
        for (float y = 5.05f; y < 5.7f; y += px) for (float x = 6.1f; x < 6.9f; x += px)
        {
            bool rim = y < 5.05f + 2 * px || y > 5.7f - 2 * px || x < 6.1f + 2 * px || x > 6.9f - 2 * px;
            Set(x, y, rim ? C(90, 82, 88) : Mathf.Repeat((y - 5.05f) * 32, 5) < 1 ? C(40, 36, 44) : C(58, 54, 62));
        }

        // Sidewalk grime.
        for (int n = 0; n < 70; n++)
        {
            float x = (float)(rng.NextDouble() * 20 - 10), y = (float)(rng.NextDouble() * 12 - 6);
            if (Surface(x, y) != 1) continue;
            Set(x, y, Add(Get(x, y), -14)); Set(x + px, y, Add(Get(x + px, y), -10));
        }
        return o;
    }

    // ---------------- Assets ----------------
    static Sprite WriteSprite(string path, Color32[] topDown, int w, int h, float ppu, Vector2 pivot)
    {
        var bottomUp = new Color32[w * h];
        for (int y = 0; y < h; y++) System.Array.Copy(topDown, y * w, bottomUp, (h - 1 - y) * w, w);
        var t = new Texture2D(w, h, TextureFormat.RGBA32, false); t.SetPixels32(bottomUp);
        File.WriteAllBytes(path, t.EncodeToPNG()); Object.DestroyImmediate(t);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        imp.textureType = TextureImporterType.Sprite;
        imp.spriteImportMode = SpriteImportMode.Single;
        imp.spritePixelsPerUnit = ppu;
        var s = new TextureImporterSettings(); imp.ReadTextureSettings(s);
        s.spriteAlignment = (int)SpriteAlignment.Custom; s.spritePivot = pivot; s.spriteMeshType = SpriteMeshType.FullRect;
        imp.SetTextureSettings(s);
        imp.filterMode = FilterMode.Point; imp.mipmapEnabled = false;
        imp.textureCompression = TextureImporterCompression.Uncompressed;
        imp.maxTextureSize = 2048; imp.alphaIsTransparency = true;
        imp.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    public static string BuildAssets()
    {
        Directory.CreateDirectory(StageDir);
        var art = CutBuilding(out int w, out int h);
        // Drop the strip of road painted under the art's kerb; the street texture's road runs beneath instead.
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            if (y > CurbRow0 + Tilt * x) art[y * w + x] = new Color32(0, 0, 0, 0);
        var log = new System.Text.StringBuilder($"building {w}x{h} = {w / PPU:0.00}x{h / PPU:0.00}u\n");
        foreach (var p in Props)
        {
            int x0 = w, y0 = h, x1 = -1, y1 = -1;
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
                if (art[y * w + x].a > 0 && p.inside(x - D, y - D)) { x0 = Mathf.Min(x0, x); x1 = Mathf.Max(x1, x); y0 = Mathf.Min(y0, y); y1 = Mathf.Max(y1, y); }
            int pw = x1 - x0 + 1, ph = y1 - y0 + 1;
            var o = new Color32[pw * ph];
            for (int y = 0; y < ph; y++) for (int x = 0; x < pw; x++)
            {
                int i = (y + y0) * w + x + x0;
                if (art[i].a > 0 && p.inside(x + x0 - D, y + y0 - D)) { o[y * pw + x] = art[i]; art[i] = new Color32(0, 0, 0, 0); }
            }
            var pivot = new Vector2((p.baseX + D - x0 + 0.5f) / pw, (y1 + 1 - p.baseY - D) / (float)ph);   // the prop's ground point
            WriteSprite($"{StageDir}/{p.name}.png", o, pw, ph, PPU, pivot);
            log.Append($"{p.name} {pw}x{ph}\n");
        }
        WriteSprite($"{StageDir}/Building.png", art, w, h, PPU, Vector2.zero);
        var street = PaintStreet(out int sw, out int sh);
        var td = new Color32[sw * sh];
        for (int y = 0; y < sh; y++) System.Array.Copy(street, y * sw, td, (sh - 1 - y) * sw, sw);
        WriteSprite($"{StageDir}/Street.png", td, sw, sh, FloorPPU, new Vector2(0.5f, 0.5f));
        AssetDatabase.SaveAssets();
        return log.ToString();
    }

    // ---------------- Scene ----------------
    public static string BuildScene()
    {
        var scene = SceneManager.GetActiveScene();
        if (!scene.path.EndsWith("Brawler.unity")) return "open Brawler.unity first";
        var roots = scene.GetRootGameObjects();
        var arena = roots.First(g => g.name == "Arena").transform;
        var log = new System.Text.StringBuilder();

        foreach (var n in new[] { "Floor", "FloorTiles", "Street", "Building", "UtilityPole", "Bollard_A", "Bollard_B", "StreetLights" })
            for (Transform t; (t = arena.Find(n)) != null;) Undo.DestroyObjectImmediate(t.gameObject);

        var street = new GameObject("Street").AddComponent<SpriteRenderer>();
        street.transform.SetParent(arena, false);
        street.sprite = AssetDatabase.LoadAssetAtPath<Sprite>($"{StageDir}/Street.png");
        street.sortingOrder = -1000;

        // Building: sorts at the front of its footprint, so anyone standing on the sidewalk draws in front.
        var bSprite = AssetDatabase.LoadAssetAtPath<Sprite>($"{StageDir}/Building.png");
        int artH = (int)bSprite.rect.height;
        float wallBase = ArtToWorld(0, 830, artH).y;                         // where the facade meets the sidewalk
        float footprintBottom = wallBase - 0.08f + FeetToRoot + CharRadius;  // feet stop just short of the wall
        float wallLeft = ArtToWorld(272, 0, 0).x;
        var building = new GameObject("Building");
        building.transform.SetParent(arena, false);
        building.transform.position = new Vector3(ArtOrigin.x, footprintBottom, 0);
        building.AddComponent<SortingGroup>();
        building.AddComponent<YSort>();
        var art = new GameObject("Art").AddComponent<SpriteRenderer>();
        art.transform.SetParent(building.transform, false);
        art.transform.position = ArtOrigin;
        art.sprite = bSprite;
        var box = building.AddComponent<BoxCollider2D>();
        const float right = 10f, top = 6f;
        box.size = new Vector2(right - wallLeft, top - footprintBottom);
        box.offset = new Vector2((wallLeft + right) * 0.5f - ArtOrigin.x, box.size.y * 0.5f);
        log.Append($"building footprint x {wallLeft:0.00}..{right} y {footprintBottom:0.00}..{top}; wall base y {wallBase:0.00}\n");

        // Props: own depth sorting and small footprint colliders.
        foreach (var p in Props)
        {
            var ground = ArtToWorld(p.baseX + 0.5f, p.baseY + 1, artH);
            var go = new GameObject(p.name);
            go.transform.SetParent(arena, false);
            go.transform.position = ground + Vector2.up * FeetToRoot;       // sorts like a character standing there
            go.AddComponent<SortingGroup>(); go.AddComponent<YSort>();
            var sr = new GameObject("Art").AddComponent<SpriteRenderer>();
            sr.transform.SetParent(go.transform, false);
            sr.transform.position = ground;
            sr.sprite = AssetDatabase.LoadAssetAtPath<Sprite>($"{StageDir}/{p.name}.png");
            go.AddComponent<CircleCollider2D>().radius = p.radius;
            log.Append($"{p.name} ground {ground}\n");
        }

        // Lights: warm lamp globes, red window/neon spill onto the pavement.
        var lights = new GameObject("StreetLights").transform;
        lights.SetParent(arena, false);
        var layers = SortingLayer.layers.Select(l => l.id).ToArray();
        void Light(string name, Vector2 pos, Color color, float intensity, float radius)
        {
            var l = new GameObject(name).AddComponent<Light2D>();
            l.transform.SetParent(lights, false);
            l.transform.position = pos;
            l.lightType = Light2D.LightType.Point;
            l.color = color; l.intensity = intensity;
            radius *= 190f / PPU;   // radii were tuned for the smaller building
            l.pointLightInnerRadius = radius * 0.15f; l.pointLightOuterRadius = radius;
            l.falloffIntensity = 0.6f;
            l.targetSortingLayers = layers;
        }
        var warm = new Color(1f, 0.72f, 0.42f); var red = new Color(1f, 0.16f, 0.12f);
        Light("Lamp_Left", ArtToWorld(337, 165, artH), warm, 0.8f, 1.6f);
        Light("Lamp_Back", ArtToWorld(290, 300, artH), warm, 0.5f, 1.1f);
        Light("Lamp_Centre", ArtToWorld(862, 128, artH), warm, 0.8f, 1.6f);
        Light("Lamp_Right", ArtToWorld(1300, 268, artH), warm, 0.7f, 1.4f);
        Light("Window_Left", new Vector2(ArtToWorld(585, 0, 0).x, wallBase - 0.2f), red, 0.9f, 2.4f);
        Light("Window_Right", new Vector2(ArtToWorld(1112, 0, 0).x, wallBase - 0.2f), red, 0.9f, 2.4f);
        Light("Neon_Roof", new Vector2(ArtToWorld(850, 0, 0).x, ArtToWorld(0, 300, artH).y), red, 0.35f, 4.5f);

        // Spawn points: enemies arrive from all four legs of the intersection.
        var gm = roots.First(g => g.GetComponent<WaveManager>()).transform;
        var spots = new Dictionary<string, Vector3>
        {
            ["Spawn_0"] = new(-1.1f, 5.2f, 0), ["Spawn_1"] = new(9.2f, -1.6f, 0),
            ["Spawn_2"] = new(-9.0f, -2.0f, 0), ["Spawn_3"] = new(-1.1f, -4.7f, 0),
        };
        foreach (Transform sp in gm)
            if (spots.TryGetValue(sp.name, out var to) && sp.position != to) { log.Append($"moved {sp.name} {sp.position} -> {to}\n"); sp.position = to; }

        // Boundary walls tilted with the street. Their sprites are hidden: the floor texture draws the edges.
        float ang = -Mathf.Atan(Tilt) * Mathf.Rad2Deg;
        var rot = Quaternion.Euler(0, 0, ang);
        Vector3 up = rot * Vector3.up;
        void Wall(string name, Vector3 pos)
        {
            var t = arena.Find(name); if (!t) return;
            Undo.RecordObject(t, "Tilt wall");
            t.SetPositionAndRotation(pos, rot);
            if (t.TryGetComponent(out SpriteRenderer r)) { Undo.RecordObject(r, "Hide wall"); r.enabled = false; }
        }
        // North wall: feet stop just short of the far-side band. South wall: feet stop on the near band's edge.
        Wall("Wall_N", new Vector3(0, TopLine(0) + 0.7f, 0) + up * 0.5f);
        Wall("Wall_S", new Vector3(0, BottomLine(0) + 0.03f, 0) - up * 0.5f);
        Wall("Wall_E", new Vector3(10.5f, 0, 0));
        Wall("Wall_W", new Vector3(-10.5f, 0, 0));
        log.Append($"walls tilted {ang:0.00} deg\n");

        EditorSceneManager.MarkSceneDirty(scene);
        return log.ToString();
    }

    public static string All() => BuildAssets() + BuildScene();
}

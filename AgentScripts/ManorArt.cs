using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

// Pixel-art sprites for "The Dark Manor" (level 4): a vampire's mansion by way of a goth club (32 px/unit, Point filtered).
//  - ManorFloor: the 72x12u level art, pivot bottom-left so it spans world (0,-6)..(72,6):
//      x 0-14  the bedchamber (crimson damask over panelling, portraits, dressing table + mirror, hearth slab),
//      x 14-36 the grand hall (old brick, three pointed stained-glass windows left dark, a curtained gothic tracery booth,
//              the gargoyle's cast shadow, black-and-red checker marble on the floor),
//      x 36-54 the gallery (violet damask over panelling, ancestral portraits, tracery panels behind the CRT shelf),
//      x 54-72 the chapel (ashlar, rose window opening, votive candle rack, banners, a skull-and-wings boss over the secret way).
//    Floor: dark polished basket-weave parquet reflecting the wall, a long worn red runner rug, stone thresholds at the room gates.
//  - props (pivot bottom-centre unless noted): CanopyBed, Fireplace, Armchair, BistroTable, BarTable, SuitOfArmour, Candelabra,
//    TVShelf, PipeOrgan, Bookcase, SecretBookcase_Closed/Open, ManorDoor_Closed/Open; Chandelier (pivot top-centre);
//    Gargoyle (pivot centre).
//  - unlit glow sprites: WindowGlass, RoseWindow (centre), NeonSign_Manor (centre), ChandelierFlame_0..2, CandelabraFlame_0..2,
//    FireplaceFire_0..2, TVStatic_0..2 (bottom-centre).
// Albedo is kept mid-dark; Light2D does the lighting at runtime.
// Run:   unity command script run --file AgentScripts/ManorArt.cs --entry ManorArt.BuildAssets
// Check: unity command script run --file AgentScripts/ManorArt.cs --entry ManorArt.Preview --args '["<out dir>"]'
// Writes only Assets/Sprites/Manor/ (Preview writes only to the given directory). Re-runnable.
public static class ManorArt
{
    const string Dir = "Assets/Sprites/Manor";
    const int PPU = 32;
    const float Px = 1f / PPU;

    // ---- Layout (world units) ----
    const float Len = 72f, Y0 = -6f, Top = 6f;
    const float WallBase = 1.40625f;   // first wall texel row (texel boundary nearest 1.4)
    const float FloorFront = -5.5f;
    const float HallL = 14f, GalL = 36f, ChapL = 54f;
    static readonly float[] Gates = { 14f, 36f, 54f };
    static readonly float[] Windows = { 17f, 25f, 33f };
    const float WinCY = 4f;                         // window glass centre (opening y 2.406 .. 5.594)
    const float RoseX = 64f, RoseY = 4.125f;
    const float GargX = 29.5f, GargY = 3.8125f;
    const float BedX = 5f, BedY = 0.90625f;
    const float FireX = 11f;
    const float MirrorX = 8.3f;
    const float BoothL = 18.7f, BoothR = 23.3f;
    const float TVX = 44f, TVY = 1.25f;
    const float OrganX = 58f, OrganY = 1.1875f;
    const float SecretX = 69f;
    const float MarbleL = 16f, MarbleR = 34f, MarbleB = -5.2f, MarbleT = 1.1f;
    const float RugL = 0.6f, RugR = 71.4f, RugB = -2.6f, RugT = -1.25f;
    static readonly float[] ChandelierXs = { 8.4f, 21f, 33f, 48.5f, 61f };

    // ---- Palette ----
    static readonly Color32 Clear = new(0, 0, 0, 0), Outline = C(14, 9, 14);
    static readonly Color32 Wood = C(58, 36, 32), WoodLt = C(86, 56, 44), WoodDk = C(32, 19, 19);
    static readonly Color32 Brick = C(94, 48, 46), BrickMortar = C(46, 33, 38);
    static readonly Color32 Stone = C(72, 60, 68), Mortar = C(34, 26, 32);
    static readonly Color32 IronDk = C(26, 23, 30), Iron = C(52, 48, 58), IronLt = C(92, 86, 98);
    static readonly Color32 Web = C(150, 144, 156), Wax = C(170, 156, 130), WaxSh = C(124, 108, 92);
    static readonly Color32[] StoneRamp = { C(36, 30, 38), C(52, 44, 53), C(70, 61, 69), C(90, 81, 88), C(112, 103, 108) };
    static readonly Color32[] VelvetRamp = { C(44, 8, 18), C(70, 14, 26), C(98, 22, 34), C(124, 34, 44), C(150, 52, 58) };
    static readonly Color32[] WoodRamp = { C(28, 16, 17), C(42, 26, 25), C(60, 38, 33), C(82, 54, 43), C(104, 72, 55) };
    static readonly Color32[] GoldRamp = { C(66, 44, 24), C(98, 70, 36), C(134, 102, 52), C(172, 140, 76), C(206, 178, 110) };
    static readonly Color32[] SteelRamp = { C(40, 40, 52), C(64, 66, 80), C(90, 92, 106), C(122, 124, 138), C(162, 164, 176) };
    static readonly Color32[] IvoryRamp = { C(84, 74, 70), C(112, 102, 94), C(138, 128, 116), C(160, 150, 136), C(180, 172, 156) };

    // ---------------- Helpers (same hash as the other level builders) ----------------
    static uint Hash(int x, int y, int s = 0) { unchecked { uint h = (uint)(x * 374761393 + y * 668265263 + s * 2147483647); h = (h ^ (h >> 13)) * 1274126177; return h ^ (h >> 16); } }
    static float Rand(int x, int y, int s = 0) => (Hash(x, y, s) & 0xFFFF) / 65535f;
    static Color32 C(int r, int g, int b, int a = 255) => new((byte)Mathf.Clamp(r, 0, 255), (byte)Mathf.Clamp(g, 0, 255), (byte)Mathf.Clamp(b, 0, 255), (byte)Mathf.Clamp(a, 0, 255));
    static Color32 Add(Color32 c, int d) => C(c.r + d, c.g + d, c.b + d, c.a);
    static Color32 Mix(Color32 a, Color32 b, float t) => Color32.Lerp(a, b, Mathf.Clamp01(t));
    static Color32 Scale(Color32 c, float f) => C(Mathf.RoundToInt(c.r * f), Mathf.RoundToInt(c.g * f), Mathf.RoundToInt(c.b * f), c.a);
    static float Smooth(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3f - 2f * t); }
    static int Noise(int u, int v, int s, int amp) => (int)(Rand(u, v, s) * (2 * amp + 1)) - amp;
    static readonly int[] Bayer = { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };
    static float Dith(int x, int y) => (Bayer[(y & 3) * 4 + (x & 3)] + 0.5f) / 16f;
    static Color32 Tone(Color32[] ramp, float b) => ramp[Mathf.Clamp(Mathf.FloorToInt(b * ramp.Length), 0, ramp.Length - 1)];
    static float Snap(float v) => Mathf.Round(v * PPU) / PPU;

    // Bottom-up pixel canvas.
    class Canvas
    {
        public readonly int W, H; public readonly Color32[] Px;
        public Canvas(int w, int h) { W = w; H = h; Px = new Color32[w * h]; }
        public bool In(int x, int y) => x >= 0 && y >= 0 && x < W && y < H;
        public void Set(int x, int y, Color32 c) { if (In(x, y)) Px[y * W + x] = c; }
        public Color32 Get(int x, int y) => In(x, y) ? Px[y * W + x] : Clear;
        public bool Has(int x, int y) => Get(x, y).a > 0;
        public void Shade(int x, int y, int d) { if (In(x, y) && Px[y * W + x].a > 0) Px[y * W + x] = Add(Px[y * W + x], d); }
        public void Blend(int x, int y, Color32 c, float t) { if (In(x, y) && Px[y * W + x].a > 0) Px[y * W + x] = Mix(Px[y * W + x], c, t); }
        public void Rect(int x0, int y0, int x1, int y1, Color32 c) { for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++) Set(x, y, c); }
        public void OutlineEdges()
        {
            var edge = new bool[Px.Length];
            for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
                if (Has(x, y) && (!Has(x - 1, y) || !Has(x + 1, y) || !Has(x, y - 1) || !Has(x, y + 1))) edge[y * W + x] = true;
            for (int i = 0; i < Px.Length; i++) if (edge[i]) Px[i] = Outline;
        }
    }

    // ---- Shape primitives in canvas pixel coordinates (pixel centres at +0.5) ----
    static float SegDist(float px, float py, float ax, float ay, float bx, float by, out float side, Vector2 n)
    {
        float dx = bx - ax, dy = by - ay, l2 = dx * dx + dy * dy;
        float t = l2 < 1e-6f ? 0f : Mathf.Clamp01(((px - ax) * dx + (py - ay) * dy) / l2);
        float ex = px - (ax + t * dx), ey = py - (ay + t * dy);
        side = ex * n.x + ey * n.y;
        return Mathf.Sqrt(ex * ex + ey * ey);
    }
    static Vector2 UpNormal(float dx, float dy)
    {
        if (dx * dx + dy * dy < 1e-6f) return Vector2.up;
        var n = new Vector2(-dy, dx).normalized;
        if (n.y < -1e-4f || (Mathf.Abs(n.y) <= 1e-4f && n.x > 0)) n = -n;
        return n;
    }
    static void Tube(Canvas cv, float ax, float ay, float bx, float by, float r, Color32 lt, Color32 mid, Color32 dk)
    {
        var n = UpNormal(bx - ax, by - ay);
        int x0 = Mathf.FloorToInt(Mathf.Min(ax, bx) - r - 1), x1 = Mathf.CeilToInt(Mathf.Max(ax, bx) + r + 1);
        int y0 = Mathf.FloorToInt(Mathf.Min(ay, by) - r - 1), y1 = Mathf.CeilToInt(Mathf.Max(ay, by) + r + 1);
        for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++)
        {
            float d = SegDist(x + 0.5f, y + 0.5f, ax, ay, bx, by, out float s, n);
            if (d > r) continue;
            float k = r < 1.01f ? 0f : s / r;
            cv.Set(x, y, k > 0.35f ? lt : k < -0.35f ? dk : mid);
        }
    }
    static void Stroke(Canvas cv, float ax, float ay, float bx, float by, float r, Color32 c) => Tube(cv, ax, ay, bx, by, r, c, c, c);
    static void Ell(Canvas cv, float cx, float cy, float rx, float ry, Color32 c)
    {
        for (int y = Mathf.FloorToInt(cy - ry - 1); y <= Mathf.CeilToInt(cy + ry + 1); y++)
            for (int x = Mathf.FloorToInt(cx - rx - 1); x <= Mathf.CeilToInt(cx + rx + 1); x++)
            {
                float dx = (x + 0.5f - cx) / rx, dy = (y + 0.5f - cy) / ry;
                if (dx * dx + dy * dy <= 1f) cv.Set(x, y, c);
            }
    }
    // A shaded ellipsoid: light from the upper left and the front, quantised onto a ramp, dark rim.
    static void Blob(Canvas cv, float cx, float cy, float rx, float ry, Color32[] ramp, int seed = 0, float bias = 0f)
    {
        for (int y = Mathf.FloorToInt(cy - ry - 1); y <= Mathf.CeilToInt(cy + ry + 1); y++)
            for (int x = Mathf.FloorToInt(cx - rx - 1); x <= Mathf.CeilToInt(cx + rx + 1); x++)
            {
                float dx = (x + 0.5f - cx) / rx, dy = (y + 0.5f - cy) / ry, d2 = dx * dx + dy * dy;
                if (d2 > 1f) continue;
                float nz = Mathf.Sqrt(1f - d2);
                float b = 0.5f + 0.5f * (-0.5f * dx + 0.55f * dy + 0.62f * nz) - 0.12f + bias + (Dith(x, y) - 0.5f) * 0.14f;
                var c = d2 > 0.8f && (dx > 0.2f || dy < -0.2f) ? ramp[0] : Tone(ramp, b);
                cv.Set(x, y, Add(c, Noise(x, y, seed, 2)));
            }
    }
    static bool InPoly(float px, float py, Vector2[] p)
    {
        bool inside = false;
        for (int i = 0, j = p.Length - 1; i < p.Length; j = i++)
            if ((p[i].y > py) != (p[j].y > py) && px < (p[j].x - p[i].x) * (py - p[i].y) / (p[j].y - p[i].y) + p[i].x) inside = !inside;
        return inside;
    }
    static void Poly(Canvas cv, Color32 c, params Vector2[] p)
    {
        float x0 = float.MaxValue, x1 = float.MinValue, y0 = float.MaxValue, y1 = float.MinValue;
        foreach (var q in p) { x0 = Mathf.Min(x0, q.x); x1 = Mathf.Max(x1, q.x); y0 = Mathf.Min(y0, q.y); y1 = Mathf.Max(y1, q.y); }
        for (int y = Mathf.FloorToInt(y0); y <= Mathf.CeilToInt(y1); y++)
            for (int x = Mathf.FloorToInt(x0); x <= Mathf.CeilToInt(x1); x++)
                if (InPoly(x + 0.5f, y + 0.5f, p)) cv.Set(x, y, c);
    }
    static Vector2 V2(float x, float y) => new(x, y);
    // Pointed (two-centred) arch: half width a, radius R, straight jambs up to `spring` above its sill.
    static bool InPointed(float dx, float dy, float a, float R, float spring)
    {
        if (dy < 0f) return false;
        if (dy <= spring) return Mathf.Abs(dx) <= a;
        float c1 = dx - (-a + R), c2 = dx - (a - R), e = dy - spring;
        return c1 * c1 + e * e <= R * R && c2 * c2 + e * e <= R * R;
    }
    // Paints a solid shape with lit top/left edges and dark bottom/right edges.
    static void Fill(Canvas cv, int x0, int y0, int x1, int y1, System.Func<int, int, bool> m, System.Func<int, int, Color32> col, int lit = 12, int dark = -12)
    {
        for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++)
        {
            if (!m(x, y)) continue;
            var c = col(x, y);
            if (!m(x, y + 1) || !m(x - 1, y)) c = Add(c, lit); else if (!m(x, y - 1) || !m(x + 1, y)) c = Add(c, dark);
            cv.Set(x, y, c);
        }
    }
    // Running-bond blocks (as DungeonArt).
    static void Bond(int u, int course, int baseW, int jit, int seed, out int k, out int lu, out int w)
    {
        int off = (course * 23) % baseW;
        int a = u + baseW * 8 - off;
        int J(int kk) => (int)(Rand(kk, course, seed) * jit);
        k = a / baseW;
        if (a - k * baseW < J(k)) k--;
        int start = k * baseW + J(k);
        lu = a - start; w = (k + 1) * baseW + J(k + 1) - start;
    }
    static readonly string[] SkullRows = { "..XXXX..", ".XXXXXX.", "XXXXXXXX", "XooXXooX", "XooXXooX", ".XXnnXX.", "..tttt.." };
    static void Skull(Canvas cv, int x, int y, float dim)
    {
        for (int r = 0; r < 7; r++) for (int i = 0; i < 8; i++)
        {
            char ch = SkullRows[r][i];
            if (ch == '.') continue;
            Color32 c = ch switch
            {
                'o' => C(14, 10, 14),
                'n' => C(30, 22, 26),
                't' => i % 2 == 0 ? C(150, 138, 116) : C(60, 50, 50),
                _ => r < 2 ? C(178, 166, 142) : i > 5 ? C(118, 106, 92) : C(156, 144, 122),
            };
            cv.Set(x + i, y + 6 - r, Scale(c, dim));
        }
    }
    // A carved bat, 13x6 px, bottom-left at (x, y): wings spread.
    static readonly string[] BatRows = { "X....X.X....X", "XX..XXXXX..XX", "XXXXXXXXXXXXX", ".XXXXXXXXXXX.", "..XX.XXX.XX..", ".....X.X....." };
    static void Bat(Canvas cv, int x, int y, Color32 c, Color32 lit)
    {
        for (int r = 0; r < 6; r++) for (int i = 0; i < 13; i++)
            if (BatRows[r][i] == 'X') cv.Set(x + i, y + 5 - r, r == 1 || (r == 2 && (i < 3 || i > 9)) ? lit : c);
    }
    static List<Vector2> CatmullRom(Vector2[] p, int sub)
    {
        var o = new List<Vector2>();
        for (int i = 0; i < p.Length - 1; i++)
        {
            Vector2 p0 = p[Mathf.Max(0, i - 1)], p1 = p[i], p2 = p[i + 1], p3 = p[Mathf.Min(p.Length - 1, i + 2)];
            for (int s = 0; s < sub; s++)
            {
                float t = s / (float)sub, t2 = t * t, t3 = t2 * t;
                o.Add(0.5f * ((2f * p1) + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3));
            }
        }
        o.Add(p[p.Length - 1]);
        return o;
    }

    // ---------------- Floor canvas, world <-> texel ----------------
    static Canvas F;
    static float X(int u) => (u + 0.5f) / PPU;
    static float Y(int v) => Y0 + (v + 0.5f) / PPU;
    static int U(float x) => Mathf.FloorToInt(x * PPU);
    static int V(float y) => Mathf.FloorToInt((y - Y0) * PPU);
    static int UFirst(float x) => Mathf.CeilToInt(x * PPU - 0.5f);
    static int VFirst(float y) => Mathf.CeilToInt((y - Y0) * PPU - 0.5f);
    static readonly int VWall = VFirst(WallBase), VFront = VFirst(FloorFront);
    const int FH = 384;
    static float PX(float x) => x * PPU;
    static float PY(float y) => (y - Y0) * PPU;

    static void Each(float x0, float y0, float x1, float y1, System.Action<int, int, float, float> f)
    {
        for (int v = Mathf.Max(0, VFirst(y0)); v < F.H && Y(v) < y1; v++)
            for (int u = Mathf.Max(0, UFirst(x0)); u < F.W && X(u) < x1; u++) f(u, v, X(u), Y(v));
    }
    static void TubeW(float x0, float y0, float x1, float y1, float rPx, Color32 lt, Color32 mid, Color32 dk) =>
        Tube(F, PX(x0), PY(y0), PX(x1), PY(y1), rPx, lt, mid, dk);
    static void ShadeW(float x0, float y0, float x1, float y1, int d) => Each(x0, y0, x1, y1, (u, v, x, y) => F.Shade(u, v, d));
    // Carved relief on the wall: lit top/left edges, dark bottom/right edges, and a cast shadow down-right.
    static void Carve(float x0, float y0, float x1, float y1, System.Func<float, float, bool> solid, System.Func<int, int, float, float, Color32> col, int lit = 14, int dark = -14, int shadow = -16)
    {
        Each(x0 - 0.1f, y0 - 0.15f, x1 + 0.15f, y1 + 0.1f, (u, v, x, y) =>
        {
            if (!solid(x, y))
            {
                if (shadow != 0 && (solid(x - 2 * Px, y + 3 * Px) || solid(x - Px, y + 2 * Px))) F.Shade(u, v, shadow);
                return;
            }
            var c = col(u, v, x, y);
            if (!solid(x, y + Px) || !solid(x - Px, y)) c = Add(c, lit); else if (!solid(x, y - Px) || !solid(x + Px, y)) c = Add(c, dark);
            F.Set(u, v, Scale(c, Fade(y)));
        });
    }

    static float Fade(float y) => y < 3.6f ? 1f : Mathf.Lerp(1f, 0.62f, Smooth(3.6f, 6f, y));   // ceiling shadow

    // ---------------- Wall base texels ----------------
    static Color32 Damask(int u, int v, Color32 bg, Color32 fg, int seed)
    {
        int rel = v - VWall, row = rel / 40, lv = rel % 40;
        int lu = (u + (row % 2) * 16) % 32;
        float dx = Mathf.Abs(lu - 15.5f) / 16f, dy = (lv - 19.5f) / 20f;
        bool m = false;
        float dia = dx + Mathf.Abs(dy);
        if (dia > 0.66f && dia < 0.76f) m = true;                                         // lozenge
        if (dx * dx * 3f + (dy - 0.12f) * (dy - 0.12f) * 1.4f < 0.05f) m = true;          // bud
        if (dy < -0.05f && dy > -0.45f && dx < 0.06f) m = true;                          // stem
        float leaf = dy + 0.22f - dx * 0.9f;
        if (dx > 0.08f && dx < 0.38f && Mathf.Abs(leaf) < 0.07f) m = true;               // leaves
        if (dy > 0.36f && dy < 0.46f && dx < 0.14f) m = true;                            // crown
        if (dia < 0.08f && dy > 0.48f) m = true;
        var c = Add(m ? fg : bg, Noise(u, v, seed, 2));
        if (Rand(u >> 3, v >> 3, seed + 1) < 0.1f) c = Add(c, -4);                       // age stains
        if (Rand(u >> 1, v >> 4, seed + 2) < 0.05f) c = Add(c, -3);
        return c;
    }
    static Color32 Wainscot(int u, int v, float top)
    {
        int rel = v - VWall, topRel = VFirst(top) - VWall, fromTop = topRel - 1 - rel;
        var g = Add(Wood, Noise(u, v, 230, 2) + (Rand(u, v >> 3, 231) < 0.1f ? -5 : 0));
        if (fromTop < 5) return fromTop == 0 ? Add(WoodDk, 4) : fromTop == 1 ? Add(WoodLt, 4) : fromTop == 2 ? WoodLt : fromTop == 3 ? Wood : WoodDk;   // chair rail
        if (rel < 6) return rel == 5 ? WoodLt : rel == 4 ? Add(Wood, 4) : rel < 2 ? Add(WoodDk, -6) : WoodDk;                       // skirting
        int pu = u % 40, pv = rel - 6, ph = topRel - 5 - 6;
        if (pu < 6) return pu == 0 ? Add(WoodDk, -4) : pu == 1 ? Add(g, 6) : g;            // stile
        if (pv < 4 || pv >= ph - 4) return pv == ph - 4 ? Add(g, -10) : pv == 3 ? Add(g, 6) : g;
        int i = pu - 6, j = pv - 4, w = 34, h = ph - 8;
        int e = Mathf.Min(Mathf.Min(i, w - 1 - i), Mathf.Min(j, h - 1 - j));
        if (e == 0) return Add(WoodDk, -2);
        if (e < 4)
        {
            if (i == e) return Add(g, 7);
            if (h - 1 - j == e) return Add(g, 10);
            if (j == e) return Add(g, -12);
            return Add(g, -8);
        }
        return Add(g, 3 + (int)(Rand(u / 40, 0, 232) * 6) - 3);
    }
    static Color32 HallBrick(int u, int v)
    {
        int rel = v - VWall, course = rel / 7, lv = rel % 7;
        int a = u + (course % 2) * 8, k = a / 16, lu = a % 16;
        var c = Add(Brick, (int)(Rand(k, course, 240) * 18) - 9 + Noise(u, v, 241, 3));
        float r = Rand(k, course, 242);
        if (r < 0.12f) c = Add(c, -16); else if (r > 0.93f) c = Mix(c, C(110, 80, 72), 0.35f);     // burnt / pale bricks
        if (Rand(u >> 1, v >> 1, 243) < 0.05f) c = Add(c, -8);                                    // pitting
        if (Rand(u >> 4, v >> 3, 244) * 0.6f + Rand(u >> 2, v >> 2, 245) * 0.4f > 0.82f) c = Mix(c, C(96, 84, 84), 0.4f);   // old limewash
        if (lu == 0 || lv == 0) return Add(BrickMortar, Noise(u, v, 246, 3));
        if (lv == 6) c = Add(c, 7); else if (lv == 1) c = Add(c, -6); else if (lu == 1) c = Add(c, 4);
        return c;
    }
    static Color32 StoneTexel(int u, int v)
    {
        int rel = v - VWall, course = rel / 16, lv = rel % 16;
        Bond(u, course, 40, 10, 43, out int k, out int lu, out int w);
        var s = Add(Stone, (int)(Rand(k, course, 44) * 16) - 8 + Noise(u, v, 45, 3));
        float tint = Rand(k, course, 46);
        if (tint < 0.14f) s = Mix(s, C(62, 52, 66), 0.4f); else if (tint > 0.9f) s = Add(s, -10);
        if (Rand(u, v, 48) < 0.025f) s = Add(s, -12);
        if (lu == 0 || lv == 0) s = Mortar;
        else if (lv == 15) s = Add(s, 11); else if (lv == 1) s = Add(s, -8); else if (lu == w - 1) s = Add(s, -6);
        return s;
    }
    static Color32 WallBaseTexel(int u, int v)
    {
        float x = X(u), y = Y(v);
        int rel = v - VWall;
        Color32 c;
        if (x < HallL) c = y < 2.45f ? Wainscot(u, v, 2.45f) : Damask(u, v, C(58, 16, 26), C(80, 28, 38), 210);
        else if (x < GalL) c = HallBrick(u, v);
        else if (x < ChapL) c = y < 2.5f ? Wainscot(u, v, 2.5f) : Damask(u, v, C(40, 24, 46), C(58, 38, 66), 220);
        else c = StoneTexel(u, v);
        if (x >= HallL && x < GalL && rel < 8)
        {   // stone plinth course under the brick
            c = Add(C(62, 52, 58), Noise(u, v, 250, 3));
            if (rel == 7) c = Add(c, 14); else if (rel == 6) c = Add(c, 6); else if ((u + 11) % 37 == 0) c = Mortar;
        }
        return c;
    }
    static Color32 WallTexel(int u, int v)
    {
        var c = WallBaseTexel(u, v);
        int r = FH - 1 - v;   // rows down from the top: the cornice
        if (r < 11)
        {
            var m = Add(C(46, 32, 32), Noise(u, v, 251, 1));
            c = r switch
            {
                0 or 1 => C(16, 10, 14),
                2 => Add(m, 18),
                3 or 4 => m,
                5 => Add(m, -14),
                6 or 7 => (u % 6) < 3 ? Add(m, r == 7 ? 16 : 8) : Add(m, -16),   // dentils
                8 => Add(m, 12),
                9 => Add(m, -10),
                _ => Add(c, -18),                                                  // shadow under it
            };
        }
        return Scale(c, Fade(Y(v)));
    }

    // ---------------- Floor base texels ----------------
    static bool InMarble(float x, float y) => x >= MarbleL && x < MarbleR && y >= MarbleB && y < MarbleT;
    static Color32 FloorTexel(int u, int v)
    {
        float x = X(u), y = Y(v);
        int rel = v - VFront;
        if (InMarble(x, y))
        {
            float bx = Mathf.Min(x - MarbleL, MarbleR - x), by = Mathf.Min(y - MarbleB, MarbleT - y);
            if (bx < 0.19f || by < 0.16f)
            {   // dark stone border with a lit inner edge
                var b = Add(C(44, 36, 42), Noise(u, v, 260, 2));
                if (bx < Px || by < Px) b = C(20, 14, 18);
                else if ((bx > 0.19f - 2 * Px && bx < 0.19f) || (by > 0.16f - 2 * Px && by < 0.16f)) b = Add(b, 14);
                return b;
            }
            int lu = (u - UFirst(MarbleL)) % 16, ti = (u - UFirst(MarbleL)) / 16;
            int lv = (v - VFirst(MarbleB)) % 12, tj = (v - VFirst(MarbleB)) / 12;
            bool red = ((ti + tj) & 1) == 0;
            var c = red ? C(88, 22, 30) : C(26, 22, 30);
            c = Add(c, (int)(Rand(ti, tj, 261) * 8) - 4 + Noise(u, v, 262, 1));
            float vein = Mathf.Abs(Mathf.Sin(lu * 0.35f + lv * 0.8f + Rand(ti, tj, 263) * 9f + Mathf.Sin(lv * 0.9f + ti) * 1.5f));
            if (vein < 0.07f) c = red ? Add(c, 26) : Add(c, 22);
            if (lu == 0 || lv == 0) return C(14, 10, 14);
            if (lv == 11) c = Add(c, 9); else if (lu == 1) c = Add(c, 4); else if (lu == 15) c = Add(c, -5);
            return c;
        }
        {   // basket-weave parquet: 16x12 px blocks, three planks each, alternating direction
            int bi = u / 16, bj = rel / 12, lu = u % 16, lv = rel % 12;
            bool horiz = ((bi + bj) & 1) == 0;
            int plank = horiz ? lv / 4 : lu / 4;
            var c = Add(C(54, 34, 30), (int)(Rand(bi * 4 + plank, bj, 270) * 14) - 7 + Noise(u, v, 271, 2));
            if (horiz ? Rand(u >> 2, v, 272) < 0.12f : Rand(u, v >> 2, 273) < 0.12f) c = Add(c, -6);   // grain
            if (Rand(bi, bj, 274) < 0.08f) c = Add(c, -8);                                                 // a darker, older block
            if (lu == 0 || lv == 0) return C(22, 13, 14);
            if (horiz ? lv % 4 == 0 : lu % 4 == 0) return Add(c, -14);
            if (horiz ? lv % 4 == 3 : lu % 4 == 1) c = Add(c, 5);
            return c;
        }
    }
    static Color32 LedgeTexel(int u, int v)
    {
        int r = VFront - 1 - v;
        if (r == 0) return Add(C(88, 62, 52), Noise(u, v, 280, 2));
        if (r == 1) return C(62, 42, 38);
        if (r == 2) return C(26, 16, 18);
        if (v < 3) return C(18, 11, 13);
        var c = Add(C(40, 25, 25), Noise(u, v, 281, 2));
        // carved quatrefoils every 2 u
        float cx = (u % 64) - 31.5f, cy = v - 6.5f;
        float d = Mathf.Sqrt(cx * cx + cy * cy * 1.4f);
        float ang = Mathf.Atan2(cy, cx);
        float lobe = 3.2f + 1.3f * Mathf.Cos(4f * ang);
        if (d < lobe && d > lobe - 1.2f) c = cy > 0 ? Add(c, -10) : Add(c, 12);
        if (v == 3) c = Add(c, 8);
        return c;
    }

    // ---------------- Wall pieces ----------------
    // Ancestral portrait in a gilt frame. kind: 0 count, 1 countess, 2 old patriarch.
    static void Portrait(float cx, float yb, int w, int h, int kind)
    {
        int u0 = U(cx) - w / 2, v0 = VFirst(yb);
        for (int j = -3; j < h - 3; j++) for (int i = 3; i < w + 3; i++) F.Shade(u0 + i, v0 + j, -12);   // shadow on the wall
        int pw = w - 8, ph = h - 8; float pc = pw / 2f;
        float faceY = ph * 0.58f;
        var pc0 = new Canvas(pw, ph);
        for (int y = 0; y < ph; y++) for (int x = 0; x < pw; x++)
        {
            var bg = Mix(C(26, 16, 20), C(48, 30, 30), y / (float)ph);
            if (kind == 1) bg = Mix(C(24, 18, 30), C(40, 30, 46), y / (float)ph);
            float vig = Mathf.Abs(x - pc) / pc;
            pc0.Set(x, y, Add(Scale(bg, 1f - 0.25f * vig), Noise(x, y, 290 + kind, 2)));
        }
        Color32 skin = C(150, 132, 132), skinSh = C(110, 92, 96);
        Color32 coat = kind == 1 ? C(92, 16, 30) : C(20, 16, 22);
        Ell(pc0, pc, -2f, pw * 0.46f, ph * 0.42f, coat);
        if (kind == 1)
        {   // bare shoulders, low neckline, pearls
            Ell(pc0, pc, ph * 0.33f, 6f, 3.2f, skinSh);
            Ell(pc0, pc, ph * 0.34f, 5f, 2.6f, skin);
            for (int i = -4; i <= 4; i += 2) pc0.Set(Mathf.FloorToInt(pc + i), Mathf.FloorToInt(ph * 0.31f) + (Mathf.Abs(i) > 2 ? 1 : 0), C(186, 180, 170));
        }
        else
        {   // high collar with red lining
            Poly(pc0, C(104, 18, 30), V2(pc - 3, ph * 0.3f), V2(pc - 9.5f, ph * 0.56f), V2(pc - 6, ph * 0.3f));
            Poly(pc0, C(104, 18, 30), V2(pc + 3, ph * 0.3f), V2(pc + 9.5f, ph * 0.56f), V2(pc + 6, ph * 0.3f));
            pc0.Rect(Mathf.FloorToInt(pc) - 1, Mathf.FloorToInt(ph * 0.24f), Mathf.FloorToInt(pc), Mathf.FloorToInt(ph * 0.33f), C(150, 140, 132));   // cravat
        }
        pc0.Rect(Mathf.FloorToInt(pc) - 2, Mathf.FloorToInt(ph * 0.33f), Mathf.FloorToInt(pc) + 1, Mathf.FloorToInt(faceY - 4), skinSh);       // neck
        if (kind == 1)
        {
            Ell(pc0, pc, faceY + 2.5f, 7f, 7.5f, C(70, 22, 24));
            Ell(pc0, pc, faceY + 6.5f, 4f, 3.5f, C(80, 26, 26));   // up-do
        }
        if (kind == 2) Ell(pc0, pc, faceY - 3.5f, 5.2f, 5.5f, C(150, 146, 140));   // white beard
        Ell(pc0, pc, faceY, 4.4f, 5.8f, skin);
        for (int y = 0; y < ph; y++) for (int x = Mathf.FloorToInt(pc + 1.5f); x < pw; x++)
            if (pc0.Get(x, y).r == skin.r && pc0.Get(x, y).g == skin.g) pc0.Set(x, y, skinSh);   // shaded cheek
        if (kind == 2) Ell(pc0, pc, faceY - 3.2f, 3.6f, 3.2f, C(156, 150, 144));
        if (kind == 0)
        {   // black hair with a widow's peak
            for (int y = Mathf.FloorToInt(faceY); y < Mathf.CeilToInt(faceY + 7); y++) for (int x = Mathf.FloorToInt(pc - 6); x <= Mathf.CeilToInt(pc + 6); x++)
            {
                float dx = x + 0.5f - pc, dy = y + 0.5f - faceY;
                if (dx * dx / 30f + (dy - 1.2f) * (dy - 1.2f) / 24f < 1f && dy > 2.4f - (2.2f - Mathf.Abs(dx) * 0.7f)) pc0.Set(x, y, C(14, 10, 14));
            }
        }
        if (kind == 2) Ell(pc0, pc, faceY + 4.2f, 4.6f, 2.0f, C(120, 116, 112));
        int ey = Mathf.FloorToInt(faceY + 0.6f);
        pc0.Set(Mathf.FloorToInt(pc - 2.5f), ey, C(30, 10, 14)); pc0.Set(Mathf.FloorToInt(pc + 1.5f), ey, C(30, 10, 14));
        if (kind != 2) { pc0.Set(Mathf.FloorToInt(pc - 2.5f), ey, C(120, 20, 28)); }   // a red glint in one eye
        pc0.Set(Mathf.FloorToInt(pc - 1), Mathf.FloorToInt(faceY - 3.2f), C(96, 26, 34)); pc0.Set(Mathf.FloorToInt(pc), Mathf.FloorToInt(faceY - 3.2f), C(96, 26, 34));
        // craquelure
        for (int y = 0; y < ph; y++) for (int x = 0; x < pw; x++) if (Rand(x, y, 295) < 0.025f) pc0.Shade(x, y, -10);

        for (int j = 0; j < h; j++) for (int i = 0; i < w; i++)
        {
            int e = Mathf.Min(Mathf.Min(i, w - 1 - i), Mathf.Min(j, h - 1 - j));
            Color32 c;
            if (e < 4)
            {
                bool litSide = i < w / 2 && i == e || j > h / 2 && h - 1 - j == e;
                c = e switch { 0 => GoldRamp[0], 1 => litSide ? GoldRamp[4] : GoldRamp[2], 2 => ((i + j) % 3 == 0) ? GoldRamp[1] : GoldRamp[3], _ => GoldRamp[0] };
                bool corner = (i < 6 || i > w - 7) && (j < 6 || j > h - 7);
                if (corner && e >= 1) c = (i + j) % 2 == 0 ? GoldRamp[4] : GoldRamp[2];
            }
            else c = pc0.Get(i - 4, j - 4);
            F.Set(u0 + i, v0 + j, Scale(c, Fade(Y(v0 + j))));
        }
        // a small brass plaque below
        int pu = u0 + w / 2 - 4, pv = v0 - 4;
        for (int i = 0; i < 8; i++) for (int j = 0; j < 3; j++) F.Set(pu + i, pv + j, j == 2 ? GoldRamp[3] : i == 7 || j == 0 ? GoldRamp[0] : GoldRamp[2]);
    }

    // The dressing table with its tall arched mirror (which reflects the room but nobody in it).
    static readonly Vector2 DressingCandle = new(9.0f, 2.28125f);   // flame base
    static void DressingTable()
    {
        float L = MirrorX - 0.66f, R = MirrorX + 0.66f, B = 2.25f, T = 4.75f;
        float rArch = (R - L) / 2f, archC = T - rArch;
        bool InM(float x, float y) => y >= B && x >= L && x <= R && (y <= archC || (x - MirrorX) * (x - MirrorX) + (y - archC) * (y - archC) * 1.0f <= rArch * rArch);
        bool InGlass(float x, float y) => y >= B + 4 * Px && x >= L + 4 * Px && x <= R - 4 * Px && (y <= archC || (x - MirrorX) * (x - MirrorX) + (y - archC) * (y - archC) <= (rArch - 4 * Px) * (rArch - 4 * Px));
        Carve(L, B, R, T + 0.32f, (x, y) => InM(x, y) || (y > T - 0.06f && y < T + 0.3f && Mathf.Abs(x - MirrorX) < 0.16f - (y - T) * 0.3f), (u, v, x, y) =>
        {
            if (InGlass(x, y))
            {
                var g = Mix(C(56, 46, 66), C(30, 26, 40), (y - B) / (T - B));
                float sh = Mathf.Repeat(x * 1.2f - y * 0.9f, 1.6f);
                if (sh < 0.12f) g = Add(g, 14); else if (sh < 0.3f) g = Add(g, 6);
                if (y < B + 0.5f) g = Mix(g, C(70, 40, 40), 0.3f);   // the room's red reflected low down
                return Add(g, Noise(u, v, 300, 1));
            }
            int k = (u + v) % 4;
            return k == 0 ? GoldRamp[1] : k == 2 ? GoldRamp[3] : GoldRamp[2];
        }, 10, -10, -16);
        // glass reveal: dark inner edge of the frame
        Each(L, B, R, T, (u, v, x, y) => { if (InGlass(x, y) && (!InGlass(x - Px, y) || !InGlass(x, y + Px))) F.Shade(u, v, -16); });
        // table: top, apron with a drawer, cabriole legs standing forward onto the floor
        float tL = MirrorX - 0.95f, tR = MirrorX + 0.95f;
        Each(tL, 1.12f, tR, 2.2f, (u, v, x, y) =>
        {
            Color32 c = Clear;
            if (y > 2.06f) c = y > 2.16f ? WoodRamp[4] : WoodRamp[3];                                                   // top
            else if (y > 1.66f && x > tL + 0.04f && x < tR - 0.04f)
            {
                c = Add(Wood, Noise(u, v, 301, 2));
                if (Mathf.Abs(x - MirrorX) < 0.5f && y > 1.72f && y < 1.98f) c = Mathf.Abs(x - MirrorX) > 0.5f - 2 * Px || y < 1.72f + Px ? WoodDk : y > 1.98f - Px ? WoodLt : Add(Wood, 4);
                if (Mathf.Abs(x - MirrorX) < 1.5f * Px && Mathf.Abs(y - 1.85f) < 1.5f * Px) c = GoldRamp[3];
                if (y < 1.66f + 2 * Px) c = WoodDk;
            }
            else
            {
                foreach (float lx in new[] { tL + 0.12f, tR - 0.12f })
                {
                    float off = Mathf.Sin((2.06f - y) * 3.2f) * 0.06f * (lx < MirrorX ? -1 : 1);
                    if (Mathf.Abs(x - (lx + off)) < 2.2f * Px) c = x < lx + off ? WoodRamp[3] : WoodRamp[1];
                }
            }
            if (c.a > 0) F.Set(u, v, c);
        });
        ShadeW(tL, 1.12f, tR, 1.4f, -10);
        // perfume bottles, a jewel box and a candlestick
        Each(7.55f, 2.2f, 7.65f, 2.5f, (u, v, x, y) => F.Set(u, v, y > 2.44f ? GoldRamp[3] : Add(C(96, 40, 120), (u & 1) == 0 ? 20 : 0)));
        Each(7.72f, 2.2f, 7.84f, 2.38f, (u, v, x, y) => F.Set(u, v, y > 2.34f ? C(40, 20, 30) : Add(C(130, 30, 50), (u & 1) == 0 ? 20 : 0)));
        Each(8.25f, 2.2f, 8.62f, 2.36f, (u, v, x, y) => F.Set(u, v, y > 2.31f ? GoldRamp[3] : x < 8.28f ? GoldRamp[0] : Add(C(70, 20, 30), 0)));
        Each(DressingCandle.x - 0.09f, 2.2f, DressingCandle.x + 0.09f, 2.25f, (u, v, x, y) => F.Set(u, v, GoldRamp[2]));
        Each(DressingCandle.x - 2 * Px, 2.25f, DressingCandle.x + 2 * Px, DressingCandle.y, (u, v, x, y) => F.Set(u, v, x < DressingCandle.x ? Wax : WaxSh));
    }

    // Stone hearth slab on the floor in front of the fireplace.
    static void Hearth()
    {
        Each(FireX - 1.6f, 1.0f, FireX + 1.6f, WallBase, (u, v, x, y) =>
        {
            var c = Add(C(60, 50, 56), Noise(u, v, 310, 3));
            if (y < 1.0f + 3 * Px) c = y < 1.0f + Px ? C(22, 16, 20) : Add(c, 14);
            if ((u - UFirst(FireX - 1.6f)) % 24 == 0) c = Mortar;
            if (Rand(u, v, 311) < 0.03f) c = Add(c, -14);   // soot / ash
            F.Set(u, v, c);
        });
        ShadeW(FireX - 1.2f, 1.1f, FireX + 1.2f, WallBase, -6);
    }

    // ---- Stained-glass windows (shared by the floor opening and the glass sprite) ----
    const int WinW = 70, WinH = 102; const float WA = 35f, WR = 70f;
    static readonly float WSpring = WinH - Mathf.Sqrt(WR * WR - (WR - WA) * (WR - WA));
    static bool InWin(float px, float py) => InPointed(px - WA, py, WA, WR, WSpring);
    const float RoseCY = 84f;
    // 0 = outside, 1 = stone tracery, 2 = glass
    static int WinCell(float px, float py)
    {
        if (!InWin(px, py)) return 0;
        float dx = px - WA;
        const float la = 15f, lR = 30f;
        bool inL = InPointed(dx + 17.5f, py, la, lR, WSpring), inR = InPointed(dx - 17.5f, py, la, lR, WSpring);
        bool inLo = InPointed(dx + 17.5f, py, la + 2.5f, lR + 2.5f, WSpring), inRo = InPointed(dx - 17.5f, py, la + 2.5f, lR + 2.5f, WSpring);
        float rx = dx, ry = py - RoseCY, rr = Mathf.Sqrt(rx * rx + ry * ry);
        if (Mathf.Abs(rr - 11.5f) < 1.4f) return 1;
        if (rr < 10.1f) return 2;
        if ((inLo && !inL) || (inRo && !inR)) return 1;
        if (py < 3f) return 1;   // sill bar
        return 2;
    }
    static void WindowOpening(float cx)
    {
        int u0 = Mathf.RoundToInt(cx * PPU - WA), v0 = Mathf.RoundToInt((WinCY - Y0) * PPU - WinH / 2f);
        float bottom = Y0 + v0 / (float)PPU;
        const float T = 9f;   // surround thickness, px
        for (int j = -8; j < WinH + 14; j++) for (int i = -14; i < WinW + 14; i++)
        {
            float px = i + 0.5f, py = j + 0.5f;
            int u = u0 + i, v = v0 + j;
            if (!F.In(u, v)) continue;
            int cell = WinCell(px, py);
            float y = Y(v);
            if (cell == 2)
            {   // dark glass with its leads faintly visible
                var g = Mix(C(20, 10, 20), C(14, 8, 16), py / WinH);
                if (GlassLead(px, py)) g = C(10, 6, 10);
                F.Set(u, v, g); continue;
            }
            if (cell == 1)
            {
                var s = Add(C(84, 72, 78), Noise(u, v, 320, 3));
                bool edgeTop = WinCell(px, py + 1) != 1 || WinCell(px - 1, py) != 1;
                bool edgeBot = WinCell(px, py - 1) != 1 || WinCell(px + 1, py) != 1;
                if (edgeTop) s = Add(s, 14); else if (edgeBot) s = Add(s, -18);
                F.Set(u, v, Scale(s, Fade(y))); continue;
            }
            float dx = px - WA;
            bool inSur = InPointed(dx, py + 6f, WA + T, WR + T, WSpring + 6f);
            if (inSur && py > -6f)
            {
                var s = Add(C(86, 72, 78), (int)(Rand(u >> 2, v >> 2, 321) * 10) - 5 + Noise(u, v, 322, 2));
                bool joint = py <= WSpring ? ((j + 200) % 13 == 0) : Mathf.Repeat(Mathf.Atan2(py - WSpring, Mathf.Abs(dx - (dx < 0 ? WR - WA : -(WR - WA)))) * (WR + T * 0.5f), 9f) < 1f;
                if (py < 0f) { joint = (i + 300) % 17 == 0; s = Add(s, py > -2f ? 16 : -4); }   // sill
                if (joint) s = Mortar;
                if (InWin(px + 1, py) || InWin(px - 1, py) || InWin(px, py - 1) || InWin(px, py + 1)) s = Add(s, -20);   // reveal shadow
                else if (!InPointed(dx - 1, py + 6f, WA + T, WR + T, WSpring + 6f) || !InPointed(dx, py + 7f, WA + T, WR + T, WSpring + 6f)) s = Add(s, 12);
                F.Set(u, v, Scale(s, Fade(y)));
            }
            else if (InPointed(dx, py + 6f, WA + T + 3f, WR + T + 3f, WSpring + 6f) && py > WSpring - 2f)
            {   // hood mould
                bool top = !InPointed(dx, py + 7f, WA + T + 3f, WR + T + 3f, WSpring + 6f);
                F.Set(u, v, Scale(Add(C(96, 82, 86), top ? 14 : -4), Fade(y)));
            }
            else if (py > WSpring - 3f && py < WSpring + 2f && Mathf.Abs(dx) > WA + T && Mathf.Abs(dx) < WA + T + 6f)
                F.Set(u, v, Scale(Add(C(92, 78, 82), py > WSpring ? 10 : -6), Fade(y)));   // label stops
            else if (InPointed(dx - 2, py + 9f, WA + T + 3f, WR + T + 3f, WSpring + 6f) && py > -8f) F.Shade(u, v, -12);   // cast shadow
        }
        // a carved bat keystone at the apex
        var bat = new Canvas(13, 6); Bat(bat, 0, 0, C(70, 58, 66), C(104, 92, 96));
        int bu = u0 + (int)WA - 6, bv = v0 + WinH + 7;
        for (int y = 0; y < 6; y++) for (int x = 0; x < 13; x++) if (bat.Has(x, y)) { F.Set(bu + x, bv + y, Scale(bat.Get(x, y), Fade(Y(bv + y)))); F.Shade(bu + x + 1, bv + y - 1, -10); }
    }
    static bool GlassLead(float px, float py)
    {
        float dx = px - WA, rx = dx, ry = py - RoseCY, rr = Mathf.Sqrt(rx * rx + ry * ry);
        if (rr < 10.1f)
        {
            float ang = Mathf.Atan2(ry, rx);
            if (Mathf.Abs(rr - 4f) < 0.6f) return true;
            return rr > 4f && Mathf.Abs(Mathf.Repeat(ang / (Mathf.PI / 3f) + 0.5f, 1f) - 0.5f) * (Mathf.PI / 3f) * rr < 0.55f;
        }
        if (py < WSpring + 30f && py > 3f && Mathf.Abs(dx) > 2f)
        {
            float lc = dx < 0 ? dx + 17.5f : dx - 17.5f;
            if (InPointed(lc, py, 12f, 24f, WSpring) && !InPointed(lc, py, 11f, 23f, WSpring)) return true;   // border line
            int a = Mathf.FloorToInt(px + py), b = Mathf.FloorToInt(px - py + 400);
            return a % 9 == 0 || b % 9 == 0;
        }
        int q = Mathf.FloorToInt(py);
        return q % 11 == 0 || Mathf.FloorToInt(px + q * 0.3f) % 12 == 0;
    }

    // ---- Rose window ----
    const int RoseD = 84; const float RoseR = 41f;
    // 0 outside, 1 stone, 2 glass
    static int RoseCell(float px, float py)
    {
        float dx = px - 42f, dy = py - 42f, r = Mathf.Sqrt(dx * dx + dy * dy);
        if (r > RoseR) return 0;
        if (r > 38.5f) return 1;
        if (Mathf.Abs(r - 11f) < 1.5f) return 1;
        if (r < 9.5f) return 2;
        float ang = Mathf.Atan2(dy, dx), sector = Mathf.PI / 6f;
        float local = (Mathf.Repeat(ang / sector, 1f) - 0.5f) * sector;   // angle from the sector centre
        if (r > 27f)
        {   // outer foils
            float fx = r * Mathf.Cos(local) - 32.8f, fy = r * Mathf.Sin(local), fd = Mathf.Sqrt(fx * fx + fy * fy);
            if (fd < 4.6f) return 2;
            return 1;
        }
        if (Mathf.Abs(r - 26f) < 1.3f) return 1;
        float bar = Mathf.Abs(Mathf.Repeat(ang / sector, 1f) - 0f);
        float toSpoke = Mathf.Min(bar, 1f - bar) * sector * r;
        if (toSpoke < 1.2f) return 1;
        return 2;
    }
    static void RoseOpening()
    {
        int u0 = Mathf.RoundToInt(RoseX * PPU - RoseD / 2f), v0 = Mathf.RoundToInt((RoseY - Y0) * PPU - RoseD / 2f);
        for (int j = -12; j < RoseD + 12; j++) for (int i = -12; i < RoseD + 12; i++)
        {
            float px = i + 0.5f, py = j + 0.5f, dx = px - 42f, dy = py - 42f, r = Mathf.Sqrt(dx * dx + dy * dy);
            int u = u0 + i, v = v0 + j; float y = Y(v);
            int cell = RoseCell(px, py);
            if (cell == 2) { F.Set(u, v, Mix(C(20, 10, 20), C(14, 8, 16), py / RoseD)); continue; }
            if (cell == 1)
            {
                var s = Add(C(84, 72, 78), Noise(u, v, 330, 3));
                if (RoseCell(px, py + 1) == 2 || RoseCell(px - 1, py) == 2) s = Add(s, -16);
                else if (RoseCell(px, py - 1) == 2 || RoseCell(px + 1, py) == 2) s = Add(s, 12);
                F.Set(u, v, Scale(s, Fade(y))); continue;
            }
            if (r < RoseR + 8f)
            {   // moulded ring with radial joints
                var s = Add(C(88, 74, 80), Noise(u, v, 331, 3));
                float ang = Mathf.Atan2(dy, dx);
                if (Mathf.Repeat(ang * (RoseR + 4f), 10f) < 1f) s = Mortar;
                if (r < RoseR + 1.5f) s = Add(s, -18);
                else if (r > RoseR + 6.5f) s = dy > 0 ? Add(s, 14) : Add(s, -10);
                else if (Mathf.Abs(r - (RoseR + 4f)) < 0.7f) s = Add(s, dy > 0 ? -8 : 8);
                F.Set(u, v, Scale(s, Fade(y)));
            }
            else if (r < RoseR + 11f && dx > -6f && dy < 6f) F.Shade(u, v, -12);
        }
    }

    // ---- The gothic tracery booth with red curtains (grand hall) ----
    static void Booth()
    {
        const float Spring = 3.65f, BeamB = 4.78f, BeamT = 4.96f, Crest = 5.16f, Tie = 2.7f, PostW = 0.16f;
        float mid = (BoothL + BoothR) / 2f;
        float[] bl = { BoothL + PostW, mid + PostW / 2f }, br = { mid - PostW / 2f, BoothR - PostW };
        // curtains and the dark booth behind
        Each(BoothL, WallBase, BoothR, BeamB, (u, v, x, y) =>
        {
            int b = x < mid ? 0 : 1; float bc = (bl[b] + br[b]) / 2f, hw = (br[b] - bl[b]) / 2f;
            float gap = y >= Tie ? hw * 0.72f * (BeamB - y) / (BeamB - Tie) : hw * (0.62f + 0.12f * (Tie - y) / (Tie - WallBase));
            float ax = Mathf.Abs(x - bc);
            if (ax < gap)
            {
                var c = Mix(C(30, 12, 18), C(20, 8, 14), (y - WallBase) / 3f);
                if (y < 2.05f && y > 1.5f) c = Add(C(52, 12, 22), y > 2.0f ? 10 : 0);   // a velvet bench inside
                F.Set(u, v, Add(c, Noise(u, v, 340, 1))); return;
            }
            float fx = (ax - gap) / Mathf.Max(0.05f, hw - gap);
            float folds = Mathf.Sin(fx * Mathf.PI * (y > Tie ? 5f : 3f) + (x < bc ? 0.6f : 0f));
            float b2 = 0.42f + 0.32f * folds + (ax - gap < 2 * Px ? 0.3f : 0f) - (1f - fx) * 0.05f;
            var cc = Tone(VelvetRamp, b2 + (Dith(u, v) - 0.5f) * 0.12f);
            if (Mathf.Abs(y - Tie) < 2.5f * Px && fx > 0.2f) cc = (u % 3 == 0) ? GoldRamp[1] : GoldRamp[3];   // tie-back cord
            F.Set(u, v, Scale(cc, Fade(y)));
        });
        // tassels
        foreach (float tx in new[] { BoothL + 0.24f, mid - 0.18f, mid + 0.18f, BoothR - 0.24f })
            Each(tx - 2 * Px, Tie - 0.3f, tx + 2 * Px, Tie, (u, v, x, y) => F.Set(u, v, (u + v) % 2 == 0 ? GoldRamp[2] : GoldRamp[1]));
        // carved wood frame: posts, pointed arches with an inner moulding, pierced spandrels, beam and cresting
        float hwA = (br[0] - bl[0]) / 2f, rise = BeamB - 0.06f - Spring, Ra = (rise * rise + hwA * hwA) / (2f * hwA);
        bool InArchB(float x, float y, float shrink)
        {
            int b = x < mid ? 0 : 1; float bc = (bl[b] + br[b]) / 2f;
            return InPointed(x - bc, y - WallBase, hwA - shrink, Ra - shrink, Spring - WallBase);
        }
        bool Solid(float x, float y)
        {
            if (x < BoothL || x > BoothR || y < WallBase) return false;
            if (y > BeamT) return y < Crest && Mathf.Repeat(x - BoothL, 0.25f) < 0.16f && (y - BeamT) < 0.2f - Mathf.Abs(Mathf.Repeat(x - BoothL, 0.25f) - 0.08f) * 2.2f;
            if (y > BeamB) return true;
            if (x < BoothL + PostW || x > BoothR - PostW || Mathf.Abs(x - mid) < PostW / 2f) return true;
            if (!InArchB(x, y, 0f))
            {   // spandrel: pierced with trefoils and a quatrefoil over the middle post
                foreach (float sx in new[] { BoothL + 0.36f, mid, BoothR - 0.36f })
                {
                    float dx = x - sx, dy = y - 4.5f, d = Mathf.Sqrt(dx * dx + dy * dy * 1.2f), ang = Mathf.Atan2(dy, dx);
                    if (d < 0.1f + 0.04f * Mathf.Cos(4f * ang + 0.78f)) return false;
                }
                return true;
            }
            if (!InArchB(x, y, 3 * Px)) return true;                                  // arch ring
            if (y > Spring + 0.2f && !InArchB(x, y, 5 * Px) && InArchB(x, y, 4 * Px)) return true;   // inner moulding
            return false;
        }
        Carve(BoothL, WallBase, BoothR, Crest, Solid, (u, v, x, y) => Add(WoodRamp[2], Noise(u, v, 341, 2) + ((u + v) % 7 == 0 ? -4 : 0)), 14, -12, -18);
    }

    // Tracery panels behind the CRT shelf (gallery).
    static void GalleryPanels()
    {
        const float L = 42.3f, R = 45.7f, T = 3.95f;
        Each(L, WallBase, R, T, (u, v, x, y) => F.Set(u, v, Add(C(34, 18, 38), Noise(u, v, 350, 2) + (int)(Mathf.Sin(x * 30f) * 4f))));
        float w = (R - L) / 3f;
        bool Solid(float x, float y)
        {
            if (x < L || x > R || y < WallBase || y > T) return false;
            if (y > T - 0.12f || x < L + 0.1f || x > R - 0.1f) return true;
            int k = Mathf.Clamp(Mathf.FloorToInt((x - L) / w), 0, 2); float cx = L + (k + 0.5f) * w;
            if (Mathf.Abs(x - (L + k * w)) < 0.05f || Mathf.Abs(x - (L + (k + 1) * w)) < 0.05f) return true;
            float a = w / 2f - 0.08f;
            bool inA = InPointed(x - cx, y - WallBase, a, a * 1.6f, 1.6f);
            if (!inA) return true;
            if (!InPointed(x - cx, y - WallBase, a - 2 * Px, a * 1.6f - 2 * Px, 1.6f)) return true;
            // cusped head: three lobes
            float dy = y - (WallBase + 1.95f), dx = x - cx;
            float d = Mathf.Sqrt(dx * dx + dy * dy), ang = Mathf.Atan2(dy, dx);
            if (y > WallBase + 1.7f && Mathf.Abs(d - (0.24f + 0.07f * Mathf.Cos(3f * ang - 1.57f))) < 1.5f * Px) return true;
            return false;
        }
        Carve(L, WallBase, R, T, Solid, (u, v, x, y) => Add(WoodRamp[2], Noise(u, v, 351, 2)), 14, -12, -16);
    }

    // ---- Clustered stone pier at each room boundary ----
    static void Pier(float p)
    {
        const float Shaft = 0.17f, Side = 0.27f, SideR = 0.09f;
        float baseT = WallBase + 0.42f, capB = 5.08f, capT = 5.4f, abT = 5.48f;
        bool Solid(float x, float y)
        {
            float dx = x - p, ax = Mathf.Abs(dx);
            if (y < WallBase) return false;
            if (y < WallBase + 0.14f) return ax < 0.48f;
            if (y < baseT) return ax < 0.42f - (y - WallBase - 0.14f) * 0.2f;
            if (y < capB) return ax < Shaft || Mathf.Abs(ax - Side) < SideR;
            if (y < capT) return ax < 0.34f + (y - capB) * 0.45f;
            if (y < abT) return ax < 0.5f;
            float rib = 0.2f + (y - abT) * 1.9f;
            return ax < 0.1f || Mathf.Abs(ax - rib) < 0.07f;
        }
        Carve(p - 0.6f, WallBase, p + 1.6f, Top, Solid, (u, v, x, y) =>
        {
            float dx = x - p, ax = Mathf.Abs(dx);
            var c = Add(C(80, 68, 74), Noise(u, v, 360, 3));
            if (y >= baseT && y < capB)
            {   // cylinder shading per shaft
                float s = ax < Shaft ? dx / Shaft : (ax - Side) / SideR * Mathf.Sign(dx);
                c = Add(c, s < -0.45f ? 14 : s > 0.45f ? -16 : 0);
                if ((v - VWall) % 48 == 0) c = Mortar;
            }
            else if (y < baseT) c = Add(c, (v - VWall) % 5 == 0 ? -12 : 2);
            else if (y < capT)
            {   // capital: leaves
                float t = (y - capB) / (capT - capB);
                if (Mathf.Sin(dx * 40f + t * 3f) > 0.6f) c = Add(c, 10); else if (Mathf.Sin(dx * 40f + t * 3f) < -0.7f) c = Add(c, -12);
            }
            return c;
        }, 12, -14, -14);
        // a carved bat on the abacus
        var bat = new Canvas(13, 6); Bat(bat, 0, 0, C(52, 44, 50), C(70, 60, 66));
        int bu = U(p) - 6, bv = VFirst(capB + 0.05f);
        for (int y = 0; y < 6; y++) for (int x = 0; x < 13; x++) if (bat.Has(x, y)) F.Set(bu + x, bv + y, Scale(bat.Get(x, y), Fade(Y(bv + y))));
    }

    // Sagging cobweb in a corner; dir +1 spreads right, -1 left.
    static void Cobweb(float cx, float cy, int dir, float size, int seed)
    {
        Each(cx - size - 0.1f, cy - size - 0.1f, cx + size + 0.1f, cy + 0.05f, (u, v, x, y) =>
        {
            float lx = (x - cx) * dir, ly = cy - y;
            if (lx < 0 || ly < 0) return;
            float r = Mathf.Sqrt(lx * lx + ly * ly) * PPU;
            if (r > size * PPU) return;
            float ang = Mathf.Atan2(ly, lx);
            const int N = 6; float step = (Mathf.PI / 2f) / N;
            float a = Mathf.Repeat(ang, step), frac = a / step;
            bool thread = Mathf.Min(a, step - a) * r < 0.5f;
            bool ring = false;
            for (int k = 1; k <= 4; k++)
            {
                float rk = size * PPU * k / 4.6f * (1f - 0.16f * Mathf.Sin(frac * Mathf.PI));
                if (Mathf.Abs(r - rk) < 0.5f) ring = true;
            }
            if ((thread || ring) && Rand(u, v, seed) > 0.18f) F.Blend(u, v, Web, 0.42f * (1f - r / (size * PPU) * 0.5f));
        });
    }

    // ---- Chapel pieces ----
    static readonly List<Vector2> RackFlames = new();
    static void CandleRack()
    {
        RackFlames.Clear();
        const float L = 62.5f, R = 65.5f;
        float[] tiers = { 1.78f, 2.08f, 2.38f };
        // iron frame
        Each(L, WallBase, R, 2.42f, (u, v, x, y) =>
        {
            bool leg = Mathf.Abs(x - (L + 0.1f)) < 1.5f * Px || Mathf.Abs(x - (R - 0.1f)) < 1.5f * Px;
            bool shelf = false; foreach (float t in tiers) if (y < t && y > t - 3 * Px && x > L + 0.05f + (t - 1.78f) * 0.6f && x < R - 0.05f - (t - 1.78f) * 0.6f) shelf = true;
            if (leg && y < 2.38f) F.Set(u, v, x < L + 0.1f || (x > R - 0.12f && x < R - 0.1f) ? IronLt : Iron);
            if (shelf) F.Set(u, v, y > tiers[0] - Px && y < tiers[0] ? IronLt : Iron);
        });
        foreach (float t in tiers)
        {
            float inset = 0.18f + (t - 1.78f) * 0.6f;
            int n = 0;
            for (float cx = L + inset; cx < R - inset + 0.01f; cx += 0.25f, n++)
            {
                float ccx = Mathf.Round(cx * PPU) / PPU;
                int h = 3 + (int)(Rand(n, (int)(t * 10), 370) * 5);
                for (int j = 0; j < h; j++) for (int i = -1; i <= 0; i++) F.Set(U(ccx) + i, VFirst(t) + j, i < 0 ? Wax : WaxSh);
                if (Rand(n, (int)(t * 10), 371) < 0.5f) F.Set(U(ccx) - 2, VFirst(t) + h - 2, Wax);   // drip
                RackFlames.Add(new Vector2(ccx, Y0 + (VFirst(t) + h) / (float)PPU));
            }
        }
        // wax pooled under the rack
        Each(L + 0.2f, 1.2f, R - 0.2f, WallBase, (u, v, x, y) => { if (Rand(u >> 1, v, 372) < 0.25f) F.Set(u, v, Add(WaxSh, -20)); });
    }
    static void Banner(float cx, float top, float bottom, float hw)
    {
        // rod
        Each(cx - hw - 0.08f, top, cx + hw + 0.08f, top + 3 * Px, (u, v, x, y) => F.Set(u, v, Scale(y > top + 2 * Px ? GoldRamp[3] : GoldRamp[1], Fade(y))));
        Each(cx - hw, bottom - 0.3f, cx + hw, top, (u, v, x, y) =>
        {
            float dx = (x - cx) / hw;
            float hem = bottom + Mathf.Abs(dx) * 0.0f + (Mathf.Abs(dx) < 0.5f ? -0.25f * (1f - Mathf.Abs(dx) * 2f) : 0f) + (Rand(u >> 1, 0, 380) - 0.5f) * 0.08f;   // swallow tail point
            if (y < hem) return;
            if (Rand(u >> 1, v >> 2, 381) < 0.04f) return;   // moth holes
            float fold = Mathf.Sin(dx * 5f);
            var c = Tone(VelvetRamp, 0.38f + 0.22f * fold + (Dith(u, v) - 0.5f) * 0.1f);
            if (Mathf.Abs(dx) > 0.82f) c = GoldRamp[1];
            // a bat sigil
            float sy = y - (top - 0.9f);
            if (Mathf.Abs(dx) < 0.62f && Mathf.Abs(sy) < 0.2f && Mathf.Abs(sy - (0.12f - Mathf.Abs(dx) * 0.25f + Mathf.Abs(Mathf.Sin(dx * 9f)) * 0.06f)) < 0.07f) c = GoldRamp[2];
            if (Mathf.Abs(dx) < 0.1f && Mathf.Abs(sy) < 0.14f) c = GoldRamp[2];
            F.Set(u, v, Scale(c, Fade(y)));
        });
        ShadeW(cx + hw, bottom, cx + hw + 4 * Px, top, -10);
    }
    // A carved skull with stone wings above the secret bookcase.
    static void SkullBoss(float cx, float cy)
    {
        bool Wing(float x, float y)
        {
            float dx = Mathf.Abs(x - cx), dy = y - cy;
            if (dx < 0.18f || dx > 0.85f) return false;
            float top = 0.18f + (dx - 0.18f) * 0.35f, bot = -0.05f - Mathf.Abs(Mathf.Sin((dx - 0.18f) * 11f)) * 0.12f + (dx - 0.18f) * 0.15f;
            return dy < top && dy > bot;
        }
        Carve(cx - 0.9f, cy - 0.3f, cx + 0.9f, cy + 0.5f, Wing, (u, v, x, y) => Add(C(78, 66, 72), (Mathf.FloorToInt(Mathf.Abs(x - cx) * 40f) % 4 == 0 ? -10 : 0) + Noise(u, v, 390, 2)), 12, -12, -14);
        var sk = new Canvas(8, 7); Skull(sk, 0, 0, 0.62f);
        int su = U(cx) - 4, sv = V(cy) - 3;
        for (int y = 0; y < 7; y++) for (int x = 0; x < 8; x++) if (sk.Has(x, y)) { F.Set(su + x, sv + y, sk.Get(x, y)); F.Shade(su + x + 1, sv + y - 1, -6); }
    }

    // ---- Gargoyle shadow on the brick ----
    static void GargoyleShadow(Canvas g)
    {
        int u0 = Mathf.RoundToInt(GargX * PPU - g.W / 2f), v0 = Mathf.RoundToInt((GargY - Y0) * PPU - g.H / 2f);
        var done = new HashSet<int>();
        for (int y = 0; y < g.H; y++) for (int x = 0; x < g.W; x++)
        {
            if (!g.Has(x, y)) continue;
            foreach (var (ox, oy, d) in new[] { (5, -8, -20), (8, -12, -10) })
            {
                int u = u0 + x + ox, v = v0 + y + oy, key = v * 4096 + u;
                if (g.Has(x + ox, y + oy) || done.Contains(key)) continue;
                done.Add(key); F.Shade(u, v, d);
            }
        }
    }

    // ---------------- Floor features ----------------
    static float Gloss(float x, float y) => InMarble(x, y) ? 0.55f : 0.3f;
    static void Reflections()
    {
        const float Depth = 1.3f;
        for (int v = VFront; v < VWall; v++)
        {
            float d = WallBase - Y(v);
            if (d > Depth) continue;
            int rv = VWall + (VWall - 1 - v);
            for (int u = 0; u < F.W; u++)
            {
                float g = Gloss(X(u), Y(v));
                var cur = F.Get(u, v);
                bool seam = cur.r < 24 && cur.g < 16;
                float k = g * 0.5f * Mathf.Pow(1f - d / Depth, 1.4f) * (seam ? 0.3f : 1f);
                if (k < 0.01f) continue;
                F.Px[v * F.W + u] = Mix(cur, Scale(F.Get(u, rv), 0.85f), k);
            }
        }
    }
    static void Rug()
    {
        Each(RugL - 0.1f, RugB - 0.1f, RugR + 0.1f, RugT + 0.05f, (u, v, x, y) =>
        {
            float l = RugL + (Rand(0, v, 400) - 0.5f) * 0.06f, r = RugR + (Rand(1, v, 400) - 0.5f) * 0.06f;
            if (y < RugB || y > RugT) { if (y < RugB && y > RugB - 3 * Px && x > l && x < r) F.Shade(u, v, -14); return; }
            if (x < l - 0.12f || x > r + 0.12f) return;
            if (x < l || x > r)
            {   // fringe
                if ((v & 1) == 0 && Rand(u, v, 401) < 0.85f) F.Set(u, v, Add(C(120, 104, 86), Noise(u, v, 402, 6)));
                return;
            }
            int iu = u - UFirst(RugL), iv = v - VFirst(RugB), ih = VFirst(RugT) - VFirst(RugB);
            int e = Mathf.Min(iv, ih - 1 - iv);
            Color32 c;
            if (e < 2) c = C(48, 10, 18);
            else if (e < 6)
            {   // gold border with a running diamond
                int m = (iu + (e - 4 < 0 ? 0 : 2)) % 8;
                c = (Mathf.Abs(m - 4) + Mathf.Abs(e - 3.5f) < 2.6f) ? C(70, 14, 22) : C(124, 86, 44);
            }
            else if (e < 7) c = C(40, 8, 16);
            else
            {   // field with medallions every 2 u
                c = C(98, 22, 30);
                float mx = Mathf.Repeat(x - RugL, 2f) - 1f, my = (y - (RugB + RugT) / 2f) / ((RugT - RugB) / 2f - 0.25f);
                float dia = Mathf.Abs(mx) / 0.55f + Mathf.Abs(my);
                if (dia < 1f && dia > 0.78f) c = C(124, 86, 44);
                else if (dia < 0.5f) c = C(60, 12, 26);
                else if (dia < 0.56f) c = C(130, 92, 48);
                if (Mathf.Abs(my) < 0.1f && Mathf.Abs(mx) > 0.62f && Mathf.Abs(mx) < 0.95f && (iu & 1) == 0) c = C(66, 14, 26);
            }
            c = Add(c, Noise(u, v, 403, 3));
            // wear: threadbare along the walking line, darker grime at the edges
            float wear = Rand(u >> 3, v >> 2, 404) * 0.6f + Rand(u >> 1, v, 405) * 0.4f;
            float center = 1f - Mathf.Abs(y - (RugB + RugT) / 2f) / ((RugT - RugB) / 2f);
            if (wear * center > 0.45f) c = Mix(c, C(118, 82, 70), 0.35f);
            if (wear > 0.88f) c = Add(c, -10);
            if ((u & 1) == 0 && (v & 1) == 0) c = Add(c, -3);   // weave
            if (iv == ih - 1) c = Add(c, 8);
            F.Set(u, v, c);
        });
    }
    static void Thresholds()
    {
        foreach (float g in Gates)
            Each(g - 0.16f, FloorFront, g + 0.16f, WallBase, (u, v, x, y) =>
            {
                if (y > RugB - 0.1f && y < RugT + 0.03f) return;
                var c = Add(C(66, 56, 62), Noise(u, v, 410, 3));
                if (x < g - 0.16f + Px) c = C(22, 16, 20); else if (x < g - 0.16f + 2 * Px) c = Add(c, 14); else if (x > g + 0.16f - Px) c = Add(c, -18);
                if ((v - VFront) % 22 == 0) c = Mortar;
                F.Set(u, v, c);
            });
    }
    static void FloorDetails()
    {
        var rng = new System.Random(66);
        // rose petals and wax drops in the bedchamber, a trail of blood drops toward the hall
        for (int k = 0; k < 28; k++)
        {
            float x = 1f + (float)rng.NextDouble() * 12f, y = -4.5f + (float)rng.NextDouble() * 5.2f;
            float px = PX(x), py = PY(y);
            Ell(F, px, py, 1.6f, 1.0f, C(110, 18, 30)); F.Set(Mathf.FloorToInt(px) - 1, Mathf.FloorToInt(py), C(140, 30, 40));
        }
        for (int k = 0; k < 9; k++)
        {
            float x = 6f + k * 1.1f + (float)rng.NextDouble() * 0.4f, y = -0.8f - k * 0.08f + (float)rng.NextDouble() * 0.2f;
            Ell(F, PX(x), PY(y), 1.3f + (float)rng.NextDouble(), 0.9f, C(60, 6, 12));
        }
        // dripped wax under the candelabras
        foreach (var p in Placement) if (p.name == "Candelabra")
                for (int k = 0; k < 4; k++) Ell(F, PX(p.pos.x + ((float)rng.NextDouble() - 0.5f) * 0.4f), PY(p.pos.y - 0.05f - (float)rng.NextDouble() * 0.25f), 1.3f, 0.8f, Add(WaxSh, -10));
        // scuffs across the parquet
        for (int k = 0; k < 60; k++)
        {
            float x = (float)rng.NextDouble() * 72f, y = -5.2f + (float)rng.NextDouble() * 6.3f;
            if (y > RugB - 0.1f && y < RugT + 0.1f) continue;
            int len = 3 + rng.Next(8);
            for (int i = 0; i < len; i++) F.Shade(U(x) + i, V(y), rng.NextDouble() < 0.5 ? 6 : -6);
        }
    }

    // ---------------- The floor (72 x 12 u) ----------------
    static Canvas PaintFloor()
    {
        F = new Canvas((int)(Len * PPU), FH);
        for (int v = 0; v < F.H; v++) for (int u = 0; u < F.W; u++)
            F.Px[v * F.W + u] = v < VFront ? LedgeTexel(u, v) : v < VWall ? FloorTexel(u, v) : WallTexel(u, v);

        // bedchamber
        Portrait(1.6f, 3.0f, 40, 52, 1);
        Portrait(FireX, 4.56f, 46, 36, 0);
        DressingTable();
        Hearth();
        // grand hall
        foreach (float w in Windows) WindowOpening(w);
        Booth();
        GargoyleShadow(Gargoyle());
        // gallery
        GalleryPanels();
        Portrait(40.6f, 3.75f, 38, 50, 2);
        Portrait(47.4f, 3.75f, 38, 50, 0);
        Portrait(52.7f, 2.95f, 34, 42, 1);
        // chapel
        RoseOpening();
        CandleRack();
        Banner(55.1f, 5.4f, 3.0f, 0.36f);
        Banner(71.25f, 5.4f, 3.3f, 0.3f);
        SkullBoss(SecretX, 5.18f);
        // structure
        foreach (float g in Gates) Pier(g);
        foreach (float cx in ChandelierXs)
            Each(cx - 0.12f, 5.68f, cx + 0.12f, 5.75f, (u, v, x, y) => F.Set(u, v, y > 5.72f ? IronLt : Iron));   // ceiling hooks
        Cobweb(0f, 5.66f, 1, 0.9f, 420); Cobweb(72f, 5.66f, -1, 0.8f, 421);
        foreach (float g in Gates) { Cobweb(g - 0.5f, 5.66f, -1, 0.55f, 422 + (int)g); Cobweb(g + 0.5f, 5.66f, 1, 0.45f, 423 + (int)g); }
        Cobweb(BoothR, 5.16f, -1, 0.35f, 430);

        Reflections();
        Thresholds();
        Rug();
        FloorDetails();
        // contact shadow along the wall base and the fall-off toward the front ledge
        for (int v = VFront; v < VWall; v++)
        {
            float y = Y(v);
            int d = y > WallBase - 0.3f ? -(int)((y - (WallBase - 0.3f)) / 0.3f * 14f) : 0;
            float f = y < FloorFront + 0.7f ? (FloorFront + 0.7f - y) / 0.7f * 0.4f : 0f;
            for (int u = 0; u < F.W; u++)
            {
                if (d != 0) F.Shade(u, v, d);
                if (f > 0) F.Px[v * F.W + u] = Mix(F.Px[v * F.W + u], C(16, 10, 14), f);
            }
        }
        return F;
    }

    // ================= Props =================

    // ---- Canopy bed: 132x110, pivot bottom-centre at the front feet (world y 0.90625) ----
    const int BedW = 132, BedH = 110, BedMatTop = 28;   // mattress top surface rows 22..28 => world y 1.59..1.81
    static Canvas CanopyBed()
    {
        var cv = new Canvas(BedW, BedH);
        // back drape hanging behind the bed down to the wall line
        for (int y = 16; y < 98; y++) for (int x = 10; x < 122; x++)
        {
            float f = Mathf.Sin(x * 0.42f + Mathf.Sin(y * 0.05f) * 0.8f);
            var c = Tone(VelvetRamp, 0.28f + 0.2f * f - (y < 30 ? 0.1f : 0f) + (Dith(x, y) - 0.5f) * 0.1f);
            cv.Set(x, y, c);
        }
        // headboard (left) with a pointed carved top, footboard (right)
        Fill(cv, 14, 14, 30, 62, (x, y) => x >= 14 && x <= 30 && y >= 14 && y <= 54 + Mathf.Sqrt(Mathf.Max(0f, 64f - (x + 0.5f - 22.5f) * (x + 0.5f - 22.5f))), (x, y) =>
        {
            var c = Add(WoodRamp[2], Noise(x, y, 500, 2));
            if (y > 34 && y < 54 && x > 16 && x < 28) c = (x == 17 || y == 53) ? WoodRamp[1] : (x == 27 || y == 35) ? WoodRamp[3] : Add(WoodRamp[2], -4);   // panel
            if (Mathf.Abs(y - 58) < 2 && Mathf.Abs(x + 0.5f - 22.5f) < 2f) c = GoldRamp[2];   // a gilt boss
            return c;
        });
        Fill(cv, 110, 10, 121, 46, (x, y) => x >= 110 && x <= 121 && y >= 10 && y <= 40 + (Mathf.Abs(x - 115.5f) < 3f ? 3 : 0), (x, y) => Add(WoodRamp[2], Noise(x, y, 501, 2) + (x == 113 || x == 118 ? -6 : 0)));
        // carved rail under the mattress
        Fill(cv, 14, 4, 118, 12, (x, y) => x >= 14 && x <= 118 && y >= 4 && y <= 12, (x, y) =>
        {
            var c = Add(WoodRamp[2], Noise(x, y, 502, 2));
            int lx = (x - 14) % 13;
            if (y >= 6 && y <= 10 && lx >= 2 && lx <= 10) c = (lx == 2 || y == 10) ? WoodRamp[1] : WoodRamp[3];
            return c;
        });
        // mattress top: coverlet with diamond quilting, a turned-down sheet and pillows at the head
        for (int y = 22; y <= BedMatTop; y++) for (int x = 18; x <= 114; x++)
        {
            var c = Tone(VelvetRamp, 0.62f + (y - 22) * 0.02f + (Dith(x, y) - 0.5f) * 0.1f);
            if (((x + y * 2) % 10 == 0) || ((x - y * 2 + 200) % 10 == 0)) c = VelvetRamp[2];
            if (x < 44) c = x < 42 ? Tone(IvoryRamp, 0.55f + (y - 22) * 0.04f) : IvoryRamp[1];   // sheet turned down
            if (y == BedMatTop) c = x < 44 ? IvoryRamp[4] : VelvetRamp[4];
            cv.Set(x, y, c);
        }
        Blob(cv, 27f, 31f, 8.5f, 4.6f, IvoryRamp, 503, 0.05f);
        Blob(cv, 38f, 30.5f, 7.5f, 4.2f, IvoryRamp, 504, 0.1f);
        Ell(cv, 32f, 26.5f, 2f, 0.8f, IvoryRamp[1]);
        // coverlet hanging over the front of the bed, scalloped hem with gold fringe
        for (int y = 8; y < 22; y++) for (int x = 16; x <= 116; x++)
        {
            float hem = 10 + 2f * Mathf.Abs(Mathf.Sin((x - 16) * Mathf.PI / 14f));
            if (y < hem) continue;
            float f = Mathf.Sin(x * 0.5f);
            var c = Tone(VelvetRamp, 0.42f + 0.18f * f - (21 - y) * 0.005f + (Dith(x, y) - 0.5f) * 0.1f);
            if (y < hem + 2) c = (x % 2 == 0) ? GoldRamp[2] : GoldRamp[1];
            if (y == 21) c = GoldRamp[3];
            cv.Set(x, y, c);
        }
        // a few rose petals on the coverlet
        foreach (var (px, py) in new[] { (70, 25), (78, 26), (91, 24), (62, 27) }) { cv.Set(px, py, C(150, 26, 40)); cv.Set(px + 1, py, C(120, 20, 34)); }
        // valance and tester (canopy top)
        for (int y = 84; y < 100; y++) for (int x = 2; x < 130; x++)
        {
            float hem = 86 + 4f * (1f - Mathf.Abs(Mathf.Sin((x - 2) * Mathf.PI / 16f)));
            if (y < hem) continue;
            var c = Tone(VelvetRamp, 0.5f + 0.15f * Mathf.Sin(x * 0.4f) + (Dith(x, y) - 0.5f) * 0.1f);
            if (y < hem + 2) c = (x % 2 == 0) ? GoldRamp[3] : GoldRamp[1];
            cv.Set(x, y, c);
        }
        Fill(cv, 0, 98, 131, 109, (x, y) =>
        {
            if (x < 0 || x > 131 || y < 98) return false;
            if (y < 106) return true;
            return y < 110 && ((x % 8) < 4 || x < 4 || x > 127);   // crenellated cresting
        }, (x, y) =>
        {
            var c = Add(WoodRamp[2], Noise(x, y, 505, 2));
            if (y >= 100 && y <= 104)
            {   // a band of quatrefoils
                int lx = x % 12; float dx = lx - 5.5f, dy = y - 102f;
                if (Mathf.Abs(dx) + Mathf.Abs(dy) < 2.6f) c = GoldRamp[2];
            }
            if (y == 98) c = WoodRamp[0];
            return c;
        });
        // gathered side drapes, tied back with gold cords
        foreach (int side in new[] { -1, 1 })
            for (int y = 14; y < 98; y++) for (int x = 0; x < 26; x++)
            {
                float halfTop = 12f, tieY = 46f;
                float w = y >= tieY ? Mathf.Lerp(4f, halfTop, (y - tieY) / (98f - tieY)) : Mathf.Lerp(4f, 9f, (tieY - y) / (tieY - 14f));
                float cx = 8f;
                if (Mathf.Abs(x + 0.5f - cx) > w) continue;
                int px = side < 0 ? x : BedW - 1 - x;
                float fx = (x + 0.5f - cx) / w;
                var c = Tone(VelvetRamp, 0.42f + 0.25f * Mathf.Sin(fx * 7f) + (Dith(px, y) - 0.5f) * 0.1f);
                if (Mathf.Abs(y - tieY) < 2) c = (x % 2 == 0) ? GoldRamp[3] : GoldRamp[1];
                cv.Set(px, y, c);
            }
        foreach (int tx in new[] { 13, BedW - 14 })
            for (int y = 37; y < 45; y++) for (int x = tx - 1; x <= tx + 1; x++) cv.Set(x, y, y < 40 ? GoldRamp[1 + ((x + y) & 1)] : GoldRamp[3]);
        // turned bedposts in front
        foreach (int px in new[] { 4, BedW - 8 })
            Fill(cv, px - 2, 0, px + 5, 98, (x, y) =>
            {
                if (y < 0 || y > 98) return false;
                float cx = px + 1.5f, hw = 2f;
                if (y < 7) hw = 3f;
                else if (y > 16 && y < 26) hw = 2f + 1.4f * Mathf.Sin((y - 16) / 10f * Mathf.PI);
                else if (y > 52 && y < 58) hw = 2.8f;
                return Mathf.Abs(x + 0.5f - cx) <= hw;
            }, (x, y) =>
            {
                float d = x + 0.5f - (px + 1.5f);
                var c = d < -0.5f ? WoodRamp[3] : d > 1f ? WoodRamp[1] : WoodRamp[2];
                if (y == 54 || y == 21) c = GoldRamp[2];
                return c;
            }, 8, -6);
        cv.OutlineEdges();
        return cv;
    }

    // ---- Fireplace: 96x96, pivot bottom-centre on the wall line ----
    const int FireW = 96, FireH = 96;
    static readonly Vector2Int[] MantelCandles = { new(10, 72), new(86, 72) };   // candle tops (x = flame centre)
    const int FireBase = 9;   // row the fire sits on (top of the log bed)
    static Canvas Fireplace()
    {
        var cv = new Canvas(FireW, FireH);
        bool Opening(int x, int y) => y >= 3 && x >= 21 && x <= 74 && (y <= 40 || (y <= 50 && Mathf.Abs(x - 47.5f) <= 26.5f - (y - 40) * (y - 40) * 0.12f));
        Fill(cv, 0, 0, FireW - 1, 92, (x, y) =>
        {
            if (y < 0 || x < 0 || x >= FireW) return false;
            if (y <= 60) return x >= 4 && x <= 91;
            if (y <= 66) return true;                                    // mantel shelf
            if (y <= 88) return x >= 14 && x <= 81;                      // overmantel
            return y <= 92 && Mathf.Abs(x - 47.5f) < 34 - (y - 88) * 5 || (y <= 92 && (Mathf.Abs(x - 15.5f) < 2 || Mathf.Abs(x - 79.5f) < 2));
        }, (x, y) =>
        {
            var c = Add(StoneRamp[2], Noise(x, y, 510, 3));
            if (Rand(x >> 2, y >> 2, 511) < 0.12f) c = Add(c, -6);
            if (y <= 60 && (x < 18 || x > 77))
            {   // jamb pilasters with colonettes
                int lx = x < 18 ? x - 4 : 91 - x;
                if (lx >= 5 && lx <= 9) c = lx == 5 ? StoneRamp[3] : lx == 9 ? StoneRamp[1] : StoneRamp[2];
                if (y > 48 && y < 56) c = Add(c, ((x + y) % 3 == 0) ? -10 : 6);   // corbel leaves
            }
            if (y > 50 && y <= 60 && x >= 18 && x <= 77)
            {   // frieze of quatrefoils
                float dx = (x - 18) % 12 - 5.5f, dy = y - 55f, d = Mathf.Sqrt(dx * dx + dy * dy), ang = Mathf.Atan2(dy, dx);
                if (d < 2.8f + 1.2f * Mathf.Cos(4f * ang)) c = d < 1.2f ? StoneRamp[0] : StoneRamp[1];
            }
            if (y > 60 && y <= 66) c = y == 66 ? StoneRamp[4] : y == 65 ? StoneRamp[3] : y == 61 ? StoneRamp[0] : StoneRamp[2];
            if (y > 66 && y <= 88)
            {   // overmantel: a pointed panel with a carved bat
                float dx = x - 47.5f;
                bool panel = InPointed(dx, y - 69, 22f, 34f, 8f);
                if (panel) c = Add(StoneRamp[1], Noise(x, y, 512, 2));
                if (panel && !InPointed(dx, y - 70, 21f, 33f, 8f)) c = StoneRamp[0];
            }
            return c;
        }, 12, -14);
        // firebox
        for (int y = 3; y <= 50; y++) for (int x = 21; x <= 74; x++)
        {
            if (!Opening(x, y)) continue;
            float depth = Mathf.Clamp01((y - 3) / 47f);
            var c = Mix(C(30, 20, 20), C(14, 9, 11), depth);
            int course = y / 4; int lx = (x + (course % 2) * 4) % 8;
            if (y > 10 && (y % 4 == 0 || lx == 0)) c = Add(c, -6);             // sooty firebrick
            if (x < 26 || x > 69) c = Add(c, -6);                               // side cheeks
            if (y < 6) c = C(34, 26, 26);                                        // hearth
            cv.Set(x, y, Add(c, Noise(x, y, 513, 1)));
        }
        // logs and andirons
        foreach (var (lx, ly, rx) in new[] { (34f, 6.5f, 9f), (49f, 6.2f, 10f), (61f, 6.8f, 8f), (43f, 9.8f, 10f), (55f, 10.2f, 7f) })
        {
            for (int y = Mathf.FloorToInt(ly - 3); y <= Mathf.CeilToInt(ly + 3); y++) for (int x = Mathf.FloorToInt(lx - rx); x <= Mathf.CeilToInt(lx + rx); x++)
            {
                float dx = (x + 0.5f - lx) / rx, dy = (y + 0.5f - ly) / 2.6f;
                if (dx * dx + dy * dy > 1f) continue;
                var c = dy > 0.3f ? C(58, 40, 34) : dy < -0.4f ? C(22, 14, 14) : C(40, 26, 24);
                if (Rand(x, y, 514) < 0.12f) c = C(120, 50, 24);   // embers (glow is the separate fire sprite)
                cv.Set(x, y, c);
            }
            Ell(cv, lx + rx - 0.5f, ly, 1.3f, 2.2f, C(96, 70, 52));   // cut end
        }
        foreach (int ax in new[] { 27, 68 })
        {
            for (int y = 3; y <= 16; y++) { cv.Set(ax, y, IronLt); cv.Set(ax + 1, y, Iron); }
            Ell(cv, ax + 1, 17.5f, 2.2f, 2.2f, Iron); cv.Set(ax, 18, IronLt);
            for (int x = ax - 3; x <= ax + 4; x++) cv.Set(x, 3, IronDk);
        }
        // mantel: candlesticks, a skull and an hourglass
        foreach (var t in MantelCandles)
        {
            for (int y = 67; y <= 68; y++) for (int x = t.x - 3; x < t.x + 3; x++) cv.Set(x, y, y == 68 ? GoldRamp[3] : GoldRamp[1]);
            for (int y = 69; y <= 70; y++) for (int x = t.x - 1; x < t.x + 1; x++) cv.Set(x, y, GoldRamp[2]);
            for (int y = 70; y < t.y; y++) for (int x = t.x - 1; x < t.x + 1; x++) cv.Set(x, y, x < t.x ? Wax : WaxSh);
            cv.Set(t.x - 2, t.y - 2, Wax);
        }
        Skull(cv, 22, 67, 0.75f);
        for (int y = 67; y <= 74; y++) { int hw = Mathf.Abs(y - 70) + 1; for (int x = 72 - hw; x <= 72 + hw; x++) cv.Set(x, y, (y == 67 || y == 74) ? WoodRamp[3] : x == 72 - hw || x == 72 + hw ? C(110, 104, 110) : y < 70 ? C(150, 120, 80) : C(60, 56, 64)); }
        // a carved bat in the overmantel
        var bat = new Canvas(13, 6); Bat(bat, 0, 0, StoneRamp[0], StoneRamp[3]);
        for (int y = 0; y < 6; y++) for (int x = 0; x < 13; x++) if (bat.Has(x, y)) cv.Set(41 + x, 76 + y, bat.Get(x, y));
        cv.OutlineEdges();
        return cv;
    }
    static Canvas FireplaceFire(int k)
    {
        var cv = new Canvas(44, 30);
        float[] cxs = { 10f, 17f, 22f, 28f, 34f };
        for (int t = 0; t < cxs.Length; t++)
        {
            float h = 12f + Rand(t, k, 520) * 16f, sway = (Rand(t, k, 521) - 0.5f) * 5f, w = 4f + Rand(t, k, 522) * 2.5f;
            for (int y = 0; y < 30; y++) for (int x = 0; x < 44; x++)
            {
                float ty = y / h; if (ty > 1f) continue;
                float cx = cxs[t] + ty * ty * sway;
                float hw = w * Mathf.Pow(Mathf.Max(0f, Mathf.Sin(Mathf.PI * Mathf.Min(1f, 0.3f + ty * 0.8f))), 0.8f);
                float d = Mathf.Abs(x + 0.5f - cx) / Mathf.Max(0.5f, hw);
                if (d > 1f) continue;
                float heat = (1f - d) * (1f - ty * 0.7f);
                var c = heat > 0.62f ? C(255, 236, 160) : heat > 0.42f ? C(255, 190, 76) : heat > 0.22f ? C(238, 116, 34) : C(190, 56, 22);
                var cur = cv.Get(x, y);
                if (cur.a == 0 || c.r + c.g > cur.r + cur.g) cv.Set(x, y, c);
            }
        }
        // sparks
        for (int s = 0; s < 4; s++) cv.Set(6 + (int)(Rand(s, k, 524) * 32), 18 + (int)(Rand(s, k, 525) * 11), C(255, 200, 90));
        return cv;
    }

    // ---- Flames ----
    static Canvas Flame(int w, int h, int k, float size)
    {
        var cv = new Canvas(w, h);
        float[] sway = { -1.2f, 0.3f, 1.1f }; float[] height = { 1f, 0.84f, 0.95f };
        float H = h * height[k];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
        {
            float ty = y / H;
            if (ty > 1f) continue;
            float cx = w / 2f + ty * ty * sway[k] * size;
            float hw = w * 0.46f * Mathf.Pow(Mathf.Max(0f, Mathf.Sin(Mathf.PI * Mathf.Min(1f, 0.22f + ty * 0.85f))), 0.8f);
            if (y < 1) hw = Mathf.Min(hw, 1.0f);
            float d = Mathf.Abs(x + 0.5f - cx) / Mathf.Max(0.5f, hw);
            if (d > 1f) continue;
            float heat = (1f - d) * (1f - ty * 0.7f);
            Color32 c = heat > 0.55f ? C(255, 244, 190) : heat > 0.36f ? C(255, 200, 90) : heat > 0.16f ? C(244, 128, 40) : C(200, 70, 28);
            if (y == 0 && Mathf.Abs(x + 0.5f - w / 2f) < 0.6f) c = C(110, 60, 70);   // blue-ish root
            cv.Set(x, y, c);
        }
        return cv;
    }

    // ---- Chandelier: 96x45, pivot top-centre ----
    const int ChW = 96, ChH = 45;
    static readonly List<Vector2Int> ChCandleTops = new();   // flame base pixels (x = flame centre boundary)
    static Canvas Chandelier()
    {
        var cv = new Canvas(ChW, ChH);
        ChCandleTops.Clear();
        const float cx = 48f, cy = 12f, rx = 44f, ry = 6.5f;
        Vector2 Rim(float a, float r = 1f) => new(cx + rx * r * Mathf.Cos(a), cy + ry * r * Mathf.Sin(a));
        void Chain(Vector2 a, Vector2 b)
        {
            int n = Mathf.CeilToInt((b - a).magnitude);
            for (int i = 0; i <= n; i++)
            {
                var p = Vector2.Lerp(a, b, i / (float)n);
                cv.Set(Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.y), i % 3 == 0 ? IronLt : i % 3 == 1 ? Iron : IronDk);
            }
        }
        var crown = new Vector2(cx, 37f);
        var hooks = new[] { Mathf.PI * 0.25f, Mathf.PI * 0.75f, Mathf.PI * 1.25f, Mathf.PI * 1.75f };
        // back chains
        foreach (float a in hooks) if (Mathf.Sin(a) > 0) Chain(Rim(a) + new Vector2(0, 1), crown);
        void RimBand(bool back)
        {
            for (int s = 0; s < 900; s++)
            {
                float a = s / 900f * Mathf.PI * 2f;
                if ((Mathf.Sin(a) > 0) != back) continue;
                foreach (float r in new[] { 1f, 0.95f })
                {
                    var p = Rim(a, r);
                    int x = Mathf.FloorToInt(p.x), y = Mathf.FloorToInt(p.y);
                    cv.Set(x, y + 1, r < 1f ? Iron : IronLt);
                    cv.Set(x, y, Iron);
                    cv.Set(x, y - 1, IronDk);
                    if (r == 1f && Mathf.Sin(a) < 0) cv.Set(x, y - 2, IronDk);
                }
            }
        }
        var angles = new List<float>();
        for (int i = 0; i < 10; i++) angles.Add(i / 10f * Mathf.PI * 2f + 0.16f);
        void Candles(bool back)
        {
            foreach (float a in angles)
            {
                if ((Mathf.Sin(a) > 0) != back) continue;
                var p = Rim(a);
                int x = Mathf.RoundToInt(p.x), y0 = Mathf.FloorToInt(p.y) + 2;
                int h = 6 + (int)(Rand((int)(a * 10), 0, 530) * 3);
                for (int j = 0; j < h; j++) { cv.Set(x - 1, y0 + j, Wax); cv.Set(x, y0 + j, WaxSh); }
                if (Rand((int)(a * 10), 1, 531) < 0.6f) cv.Set(x - 2, y0 + h - 2, Wax);    // drips
                if (Rand((int)(a * 10), 2, 532) < 0.6f) cv.Set(x + 1, y0 + h - 3, WaxSh);
                cv.Set(x - 2, y0, Iron); cv.Set(x + 1, y0, Iron);                            // cup
                ChCandleTops.Add(new Vector2Int(x, y0 + h));
            }
        }
        Candles(true);
        RimBand(true);
        // spokes and hub, with a pendant finial
        for (int i = 0; i < 8; i++)
        {
            float a = i / 8f * Mathf.PI * 2f + Mathf.PI / 8f;
            var p = Rim(a, 0.95f);
            Stroke(cv, cx, cy, p.x, p.y, 0.6f, Mathf.Sin(a) > 0 ? IronDk : Iron);
        }
        Ell(cv, cx, cy, 4.5f, 2.2f, Iron); Ell(cv, cx - 1, cy + 0.6f, 2.5f, 1f, IronLt);
        for (int y = 2; y < 11; y++) { float hw = (y - 2) * 0.28f + 0.5f; for (int x = Mathf.FloorToInt(cx - hw); x < Mathf.CeilToInt(cx + hw); x++) cv.Set(x, y, x < cx ? IronLt : IronDk); }
        cv.Set(47, 1, Iron); cv.Set(48, 1, IronDk);
        RimBand(false);
        Candles(false);
        foreach (float a in hooks) if (Mathf.Sin(a) <= 0) Chain(Rim(a) + new Vector2(0, 1), crown);
        Ell(cv, crown.x, crown.y, 3.5f, 1.6f, Iron); cv.Set(46, 38, IronLt); cv.Set(47, 38, IronLt);
        for (int y = 39; y < ChH; y++) { cv.Set(47, y, y % 2 == 0 ? IronLt : Iron); cv.Set(48, y, y % 2 == 1 ? Iron : IronDk); }
        return cv;
    }

    // ---- Glass (unlit) ----
    static Canvas WindowGlass()
    {
        var cv = new Canvas(WinW, WinH);
        Color32[] reds = { C(214, 34, 50), C(176, 20, 44), C(232, 62, 64), C(150, 16, 40) };
        Color32 violet = C(150, 64, 214), amber = C(246, 172, 64), deep = C(96, 30, 150);
        for (int y = 0; y < WinH; y++) for (int x = 0; x < WinW; x++)
        {
            float px = x + 0.5f, py = y + 0.5f;
            if (WinCell(px, py) != 2) continue;
            if (GlassLead(px, py)) { cv.Set(x, y, C(28, 12, 22)); continue; }
            float dx = px - WA, ry = py - RoseCY, rr = Mathf.Sqrt(dx * dx + ry * ry);
            Color32 c;
            if (rr < 10.1f)
            {
                float ang = Mathf.Atan2(ry, dx);
                c = rr < 4f ? amber : (Mathf.FloorToInt(Mathf.Repeat(ang / (Mathf.PI / 3f), 6f)) % 2 == 0 ? reds[0] : violet);
            }
            else if (py < WSpring + 30f && py > 3f)
            {
                float lc = dx < 0 ? dx + 17.5f : dx - 17.5f;
                bool border = !InPointed(lc, py, 11f, 23f, WSpring);
                int a = Mathf.FloorToInt((px + py) / 9f), b = Mathf.FloorToInt((px - py + 400) / 9f);
                float r = Rand(a, b, 540);
                c = border ? ((Mathf.FloorToInt(py / 4f) % 2 == 0) ? violet : amber) : reds[(int)(r * 4) % 4];
                if (!border && r > 0.9f) c = amber; else if (!border && r < 0.08f) c = violet;
                // a medallion: a heart in each lancet
                float hx = Mathf.Abs(lc) / 6f, hy = (py - 50f) / 6f;
                float heart = hx * hx + Mathf.Pow(hy - Mathf.Sqrt(Mathf.Abs(hx)) * 0.7f, 2f);
                if (heart < 1f) c = heart < 0.6f ? C(250, 40, 70) : amber;
            }
            else c = (Mathf.FloorToInt(px / 6f) + Mathf.FloorToInt(py / 6f)) % 2 == 0 ? deep : violet;
            float glow = 0.85f + 0.15f * (1f - py / WinH) + (Rand(x >> 2, y >> 2, 541) - 0.5f) * 0.12f;
            c = Scale(c, glow);
            if (Rand(x, y, 542) < 0.05f) c = Add(c, 18);   // seeds and bubbles in the glass
            cv.Set(x, y, c);
        }
        return cv;
    }
    static Canvas RoseWindow()
    {
        var cv = new Canvas(RoseD, RoseD);
        for (int y = 0; y < RoseD; y++) for (int x = 0; x < RoseD; x++)
        {
            float px = x + 0.5f, py = y + 0.5f;
            if (RoseCell(px, py) != 2) continue;
            float dx = px - 42f, dy = py - 42f, r = Mathf.Sqrt(dx * dx + dy * dy), ang = Mathf.Atan2(dy, dx);
            int sector = Mathf.FloorToInt(Mathf.Repeat(ang / (Mathf.PI / 6f), 12f));
            Color32 c;
            if (r < 9.5f)
            {   // amber centre with a red star
                float star = r / (3.5f + 3f * Mathf.Abs(Mathf.Cos(ang * 2.5f)));
                c = star < 1f ? C(236, 40, 56) : C(248, 176, 70);
                if (Mathf.Abs(r - 6.5f) < 0.5f) c = C(40, 14, 24);
            }
            else if (r < 27f)
            {
                c = sector % 2 == 0 ? C(204, 28, 50) : C(140, 60, 210);
                float local = (Mathf.Repeat(ang / (Mathf.PI / 6f), 1f) - 0.5f);
                if (Mathf.Abs(local) < 0.08f && r > 14f && r < 24f) c = C(248, 176, 70);   // petal vein
                if (Mathf.Abs(r - 18.5f) < 0.5f) c = C(40, 14, 24);
            }
            else
            {
                float local = (Mathf.Repeat(ang / (Mathf.PI / 6f), 1f) - 0.5f) * (Mathf.PI / 6f);
                float fx = r * Mathf.Cos(local) - 32.8f, fy = r * Mathf.Sin(local), fd = Mathf.Sqrt(fx * fx + fy * fy);
                c = fd < 1.6f ? C(248, 176, 70) : sector % 2 == 0 ? C(170, 18, 44) : C(110, 40, 180);
            }
            c = Scale(c, 0.88f + (Rand(x >> 2, y >> 2, 550) - 0.5f) * 0.14f);
            if (Rand(x, y, 551) < 0.05f) c = Add(c, 18);
            cv.Set(x, y, c);
        }
        return cv;
    }

    // ---- Gargoyle: 96x102, pivot centre, mounted on the hall wall ----
    static Canvas gargCache;
    static Canvas Gargoyle()
    {
        if (gargCache != null) return gargCache;
        var cv = new Canvas(96, 102);
        Color32 mem = C(58, 50, 60), memLt = C(72, 64, 74), bone = StoneRamp[3], boneDk = StoneRamp[1];
        // wings (left, then mirrored)
        foreach (int side in new[] { -1, 1 })
        {
            Vector2 M(float x, float y) => side < 0 ? new Vector2(x, y) : new Vector2(96f - x, y);
            Vector2 S = M(38, 60), W = M(17, 86);
            Vector2[] tips = { M(3, 100), M(0, 76), M(4, 54), M(16, 42), M(34, 44) };
            var poly = new List<Vector2> { S, W }; poly.AddRange(tips);
            var arr = poly.ToArray();
            var lw = new Canvas(96, 102);
            Poly(lw, mem, arr);
            // scallop the trailing edge between finger tips
            for (int i = 0; i < tips.Length - 1; i++)
            {
                Vector2 a = tips[i], b = tips[i + 1], mid = (a + b) * 0.5f;
                float h = (b - a).magnitude * 0.5f, d = h * 0.34f, k = (h * h - d * d) / (2f * d);
                Vector2 outward = (mid - W).normalized; Vector2 c0 = mid + outward * k; float rr = k + d;
                for (int y = 0; y < 102; y++) for (int x = 0; x < 96; x++)
                    if ((x + 0.5f - c0.x) * (x + 0.5f - c0.x) + (y + 0.5f - c0.y) * (y + 0.5f - c0.y) < rr * rr) lw.Set(x, y, Clear);
            }
            for (int y = 0; y < 102; y++) for (int x = 0; x < 96; x++)
                if (lw.Has(x, y))
                {
                    float t = (y - 40f) / 60f;
                    var c = Mix(mem, memLt, t);
                    if (Rand(x >> 1, y >> 1, 560) < 0.12f) c = Add(c, -5);
                    cv.Set(x, y, Add(c, Noise(x, y, 561, 2)));
                }
            // bones: arm, then fingers fanning from the wrist
            Tube(cv, S.x, S.y, W.x, W.y, 2.6f, bone, StoneRamp[2], boneDk);
            for (int i = 0; i < 4; i++) Tube(cv, W.x, W.y, tips[i].x, tips[i].y, i == 0 ? 1.7f : 1.1f, bone, StoneRamp[2], boneDk);
            Ell(cv, W.x, W.y, 2.8f, 2.8f, bone);
            // thumb claw on the wrist
            var cl = M(15, 92); Stroke(cv, W.x, W.y + 2, cl.x, cl.y, 1f, StoneRamp[3]); cv.Set(Mathf.FloorToInt(cl.x), Mathf.FloorToInt(cl.y) + 1, StoneRamp[4]);
        }
        // corbel the gargoyle crouches on, with a skull on its face
        Fill(cv, 30, 0, 66, 23, (x, y) =>
        {
            if (y < 0 || y > 23) return false;
            float hw = y > 18 ? 17f : 8f + y * 0.5f;
            return Mathf.Abs(x + 0.5f - 48f) <= hw;
        }, (x, y) =>
        {
            var c = Add(StoneRamp[2], Noise(x, y, 562, 3));
            if (y == 18 || y == 14) c = StoneRamp[0]; else if (y == 19 || y == 15) c = StoneRamp[3];
            if (x > 52 && y < 18) c = Add(c, -10);
            return c;
        });
        Skull(cv, 44, 3, 0.75f);
        // haunches, feet with claws over the corbel's edge
        foreach (int side in new[] { -1, 1 })
        {
            float sx = 48f + side * 11f;
            Blob(cv, sx, 31f, 10f, 9f, StoneRamp, 563, side < 0 ? 0.05f : -0.05f);
            for (int t = 0; t < 3; t++)
            {
                float tx = sx + side * 2f + (t - 1) * 3.2f;
                Stroke(cv, tx, 24f, tx + (t - 1) * 0.6f, 19.5f, 1.3f, StoneRamp[2]);
                cv.Set(Mathf.FloorToInt(tx + (t - 1) * 0.6f), 18, StoneRamp[4]); cv.Set(Mathf.FloorToInt(tx + (t - 1) * 0.6f), 17, StoneRamp[0]);
            }
        }
        // torso hunched forward, belly plates
        Blob(cv, 48f, 45f, 13f, 16f, StoneRamp, 564);
        for (int y = 32; y <= 46; y += 3) for (int x = 43; x <= 53; x++) if (cv.Has(x, y)) cv.Set(x, y, StoneRamp[1]);
        // shoulders, arms down to the knees, hands
        foreach (int side in new[] { -1, 1 })
        {
            float sx = 48f + side * 11f;
            Blob(cv, sx, 55f, 7f, 6f, StoneRamp, 565, 0.05f);
            Tube(cv, sx, 53f, sx + side * 4f, 40f, 3.2f, StoneRamp[3], StoneRamp[2], StoneRamp[1]);
            Tube(cv, sx + side * 4f, 40f, 48f + side * 6f, 27f, 2.6f, StoneRamp[3], StoneRamp[2], StoneRamp[1]);
            Blob(cv, 48f + side * 6f, 26f, 3.2f, 2.6f, StoneRamp, 566, 0.1f);
            for (int t = 0; t < 3; t++) cv.Set(Mathf.FloorToInt(48f + side * 6f + (t - 1) * 2f), 23, StoneRamp[4]);
        }
        // horns
        foreach (int side in new[] { -1, 1 })
        {
            Vector2[] pts = { new(48 + side * 5, 71), new(48 + side * 10, 80), new(48 + side * 14, 88), new(48 + side * 15, 96) };
            for (int i = 0; i < pts.Length - 1; i++)
            {
                float r = 2.8f - i * 0.8f;
                Tube(cv, pts[i].x, pts[i].y, pts[i + 1].x, pts[i + 1].y, r, StoneRamp[4], StoneRamp[2], StoneRamp[0]);
            }
            for (int i = 0; i < 6; i++) { var p = Vector2.Lerp(pts[0], pts[2], i / 6f); cv.Set(Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.y), StoneRamp[1]); }
            // pointed ears
            Poly(cv, StoneRamp[2], V2(48 + side * 7, 66), V2(48 + side * 17, 73), V2(48 + side * 8, 71));
            Poly(cv, StoneRamp[1], V2(48 + side * 8, 67), V2(48 + side * 14, 71.5f), V2(48 + side * 9, 70));
        }
        // head: skull, brow, muzzle, open fanged mouth
        Blob(cv, 48f, 66f, 10f, 9f, StoneRamp, 567, 0.05f);
        Blob(cv, 48f, 59.5f, 7f, 5f, StoneRamp, 568, 0.12f);
        for (int x = 40; x <= 56; x++) { cv.Set(x, 68, StoneRamp[0]); if (Mathf.Abs(x - 48) > 1) cv.Set(x, 69, StoneRamp[4]); }   // brow ridge
        foreach (int ex in new[] { 44, 51 }) { cv.Set(ex, 66, C(22, 14, 20)); cv.Set(ex + 1, 66, C(22, 14, 20)); cv.Set(ex, 65, C(22, 14, 20)); cv.Set(ex + 1, 65, C(70, 24, 28)); }
        cv.Set(46, 62, C(24, 16, 22)); cv.Set(50, 62, C(24, 16, 22));   // nostrils
        Ell(cv, 48f, 56.5f, 5f, 2.4f, C(20, 12, 18));
        foreach (int fx in new[] { 45, 51 }) { cv.Set(fx, 58, StoneRamp[4]); cv.Set(fx, 57, StoneRamp[4]); cv.Set(fx, 56, StoneRamp[3]); }
        foreach (int fx in new[] { 46, 50 }) { cv.Set(fx, 55, StoneRamp[3]); cv.Set(fx, 56, StoneRamp[4]); }
        for (int x = 44; x <= 52; x++) if (cv.Get(x, 54).r > 30) cv.Set(x, 54, StoneRamp[1]);
        // weathering
        for (int y = 0; y < 102; y++) for (int x = 0; x < 96; x++) if (cv.Has(x, y) && Rand(x, y, 569) < 0.03f) cv.Shade(x, y, -10);
        cv.OutlineEdges();
        gargCache = cv;
        return cv;
    }

    // ---- Furniture ----
    static Canvas Armchair()
    {
        var cv = new Canvas(38, 38);
        Color32 V(float b, int x, int y) => Tone(VelvetRamp, b + (Dith(x, y) - 0.5f) * 0.12f);
        // back with wings, rounded top
        Fill(cv, 4, 14, 33, 37, (x, y) =>
        {
            if (y < 14 || y > 37) return false;
            float dx = x + 0.5f - 19f;
            if (Mathf.Abs(dx) <= 12.5f && y <= 29) return true;
            return (dx * dx) / (12.5f * 12.5f) + (y - 29f) * (y - 29f) / 64f <= 1f || (Mathf.Abs(dx) > 9f && Mathf.Abs(dx) < 15f && y < 31 - (Mathf.Abs(dx) - 9f));
        }, (x, y) =>
        {
            float dx = x + 0.5f - 19f;
            var c = V(0.5f - Mathf.Abs(dx) / 30f + (y - 14) * 0.01f, x, y);
            int tx = (x + ((y / 5) % 2) * 3) % 6, ty = y % 5;
            if (y > 17 && y < 33 && Mathf.Abs(dx) < 10f && tx == 0 && ty == 0) c = GoldRamp[3];        // tufting buttons
            else if (y > 17 && y < 33 && Mathf.Abs(dx) < 10f && (tx + ty) % 6 == 0) c = VelvetRamp[1];
            return c;
        }, 10, -10);
        // seat cushion
        Fill(cv, 8, 10, 30, 17, (x, y) => x >= 8 && x <= 30 && y >= 10 && y <= 17, (x, y) => V(y > 14 ? 0.72f : 0.44f, x, y), 10, -10);
        // rolled arms
        foreach (int side in new[] { -1, 1 })
        {
            int ax = side < 0 ? 2 : 27;
            Fill(cv, ax, 4, ax + 9, 22, (x, y) => x >= ax && x <= ax + 8 && y >= 4 && y <= 20, (x, y) => V(side < 0 ? 0.55f : 0.36f, x, y), 8, -10);
            Blob(cv, ax + 4.5f, 20.5f, 4.8f, 2.8f, VelvetRamp, 570, side < 0 ? 0.08f : -0.04f);
            for (int y = 6; y <= 18; y += 4) cv.Set(ax + 4, y, GoldRamp[2]);   // nailhead trim
        }
        // skirt with gold trim and cabriole legs
        for (int x = 4; x <= 33; x++) { cv.Set(x, 5, GoldRamp[x % 2 == 0 ? 3 : 1]); for (int y = 6; y <= 9; y++) if (!cv.Has(x, y)) cv.Set(x, y, V(0.32f, x, y)); }
        foreach (int lx in new[] { 5, 31 })
            for (int y = 0; y < 5; y++) { int o = y < 2 ? (lx < 19 ? -1 : 1) : 0; cv.Set(lx + o, y, WoodRamp[3]); cv.Set(lx + o + 1, y, WoodRamp[1]); }
        cv.OutlineEdges();
        return cv;
    }
    static Canvas BistroTable()
    {
        var cv = new Canvas(30, 38);
        // base: three curled iron feet
        for (int x = 4; x <= 25; x++) { float dx = Mathf.Abs(x + 0.5f - 15f); int y = dx > 8 ? 1 : 0; cv.Set(x, y, Iron); cv.Set(x, y + 1, dx > 8 ? IronLt : Iron); }
        foreach (int fx in new[] { 4, 25 }) { cv.Set(fx, 3, Iron); cv.Set(fx + (fx < 15 ? 1 : -1), 4, IronLt); }
        // pedestal with a knop
        for (int y = 2; y < 31; y++)
        {
            int hw = (y > 14 && y < 18) ? 2 : y < 5 ? 2 : 1;
            for (int x = 15 - hw; x < 15 + hw; x++) cv.Set(x, y, x < 15 ? IronLt : Iron);
        }
        // round top in perspective, dark wood with a rim
        for (int y = 27; y < 38; y++) for (int x = 0; x < 30; x++)
        {
            float dx = (x + 0.5f - 15f) / 14.5f, dyTop = (y + 0.5f - 33.5f) / 4f, dyRim = (y + 0.5f - 31.5f) / 4f;
            bool top = dx * dx + dyTop * dyTop <= 1f, rim = dx * dx + dyRim * dyRim <= 1f;
            if (top) cv.Set(x, y, Add(Tone(WoodRamp, 0.62f + dyTop * 0.15f - dx * 0.1f), Noise(x, y, 580, 2)));
            else if (rim) cv.Set(x, y, dx < -0.5f ? WoodRamp[2] : WoodRamp[1]);
        }
        // a violet glass votive
        for (int y = 34; y < 37; y++) for (int x = 14; x < 17; x++) cv.Set(x, y, x == 14 ? C(130, 90, 160) : C(84, 52, 110));
        cv.OutlineEdges();
        return cv;
    }
    static Canvas BarTable()
    {
        var cv = new Canvas(26, 54);
        for (int x = 2; x <= 23; x++) { cv.Set(x, 0, IronDk); cv.Set(x, 1, Iron); }
        for (int x = 7; x <= 18; x++) cv.Set(x, 2, IronLt);
        for (int y = 2; y < 48; y++)
        {
            int hw = (y > 20 && y < 23) || (y > 38 && y < 41) ? 2 : 1;
            for (int x = 13 - hw; x < 13 + hw; x++) cv.Set(x, y, x < 13 ? IronLt : Iron);
        }
        // foot ring
        for (int s = 0; s < 120; s++)
        {
            float a = s / 120f * Mathf.PI * 2f;
            int x = Mathf.FloorToInt(13f + 7f * Mathf.Cos(a)), y = Mathf.FloorToInt(16f + 1.8f * Mathf.Sin(a));
            if (Mathf.Sin(a) > 0 && Mathf.Abs(x - 12.5f) < 1.5f) continue;
            cv.Set(x, y, Mathf.Sin(a) < 0 ? IronLt : Iron);
        }
        for (int y = 42; y < 54; y++) for (int x = 0; x < 26; x++)
        {
            float dx = (x + 0.5f - 13f) / 12.5f, dyTop = (y + 0.5f - 50f) / 3.6f, dyRim = (y + 0.5f - 48f) / 3.6f;
            bool top = dx * dx + dyTop * dyTop <= 1f, rim = dx * dx + dyRim * dyRim <= 1f;
            if (top) cv.Set(x, y, Add(Tone(WoodRamp, 0.62f + dyTop * 0.15f - dx * 0.1f), Noise(x, y, 581, 2)));
            else if (rim) cv.Set(x, y, dx < -0.5f ? WoodRamp[2] : WoodRamp[1]);
        }
        // an empty wine glass
        cv.Set(17, 51, C(120, 110, 130)); cv.Set(17, 52, C(120, 110, 130)); cv.Set(16, 53, C(90, 30, 40)); cv.Set(17, 53, C(140, 130, 150)); cv.Set(18, 53, C(110, 100, 120));
        cv.OutlineEdges();
        return cv;
    }
    static Canvas SuitOfArmour()
    {
        var cv = new Canvas(28, 70);
        Color32 S(float b, int x, int y) => Tone(SteelRamp, b + (Dith(x, y) - 0.5f) * 0.1f);
        // stone plinth
        Fill(cv, 2, 0, 25, 6, (x, y) => x >= 2 && x <= 25 && y >= 0 && y <= 6, (x, y) => Add(StoneRamp[y == 6 ? 3 : 2], Noise(x, y, 590, 2)));
        // sabatons and greaves
        foreach (int lx in new[] { 8, 16 })
        {
            Fill(cv, lx - 2, 7, lx + 4, 10, (x, y) => y >= 7 && y <= 9 && x >= lx - 2 + (y == 9 ? 1 : 0) && x <= lx + 4, (x, y) => S(0.45f, x, y));
            Fill(cv, lx, 10, lx + 4, 31, (x, y) => y >= 10 && y <= 31 && x >= lx && x <= lx + 3 + (y > 18 && y < 24 ? 1 : 0), (x, y) =>
            {
                var c = S(x == lx ? 0.8f : x == lx + 1 ? 0.62f : 0.38f, x, y);
                if (y == 20 || y == 21) c = S(0.85f, x, y);   // knee cop
                return c;
            });
        }
        // the sword, point down between the feet
        for (int y = 8; y < 34; y++) { cv.Set(13, y, y < 10 ? SteelRamp[3] : SteelRamp[4]); cv.Set(14, y, SteelRamp[2]); }
        for (int x = 9; x <= 18; x++) cv.Set(x, 34, GoldRamp[2]);
        for (int y = 35; y < 38; y++) { cv.Set(13, y, WoodRamp[2]); cv.Set(14, y, WoodRamp[1]); }
        Ell(cv, 13.5f, 38.5f, 1.6f, 1.2f, GoldRamp[3]);
        // faulds / tassets
        for (int y = 30; y < 37; y++) for (int x = 7; x < 21; x++)
        {
            if (x >= 12 && x <= 15 && y < 34) continue;
            cv.Set(x, y, (y - 30) % 2 == 0 ? S(0.7f - (x - 7) * 0.025f, x, y) : S(0.35f, x, y));
        }
        // breastplate with a central ridge
        Fill(cv, 6, 36, 21, 52, (x, y) => y >= 36 && y <= 52 && Mathf.Abs(x + 0.5f - 14f) <= 7.5f - (y < 40 ? (40 - y) * 0.5f : 0f), (x, y) =>
        {
            float dx = x + 0.5f - 14f;
            var c = S(0.58f - dx * 0.035f + (y - 36) * 0.008f, x, y);
            if (Mathf.Abs(dx) < 1f) c = SteelRamp[4];
            if (y == 50 && Mathf.Abs(dx) < 6f) c = GoldRamp[2];
            return c;
        }, 10, -10);
        // pauldrons and arms, gauntlets on the pommel
        foreach (int side in new[] { -1, 1 })
        {
            float sx = 14f + side * 8.5f;
            Blob(cv, sx, 50f, 4.5f, 4f, SteelRamp, 591, side < 0 ? 0.1f : -0.05f);
            Tube(cv, sx, 47f, sx + side * 0.5f, 40f, 2.2f, SteelRamp[3], SteelRamp[2], SteelRamp[1]);
            Tube(cv, sx + side * 0.5f, 40f, 14f + side * 2.5f, 37.5f, 2f, SteelRamp[3], SteelRamp[2], SteelRamp[1]);
        }
        Blob(cv, 14f, 37.5f, 3.5f, 2.2f, SteelRamp, 592, 0.05f);
        // helm with a visor slit, and a red plume
        Fill(cv, 9, 52, 19, 66, (x, y) => y >= 52 && y <= 65 && Mathf.Abs(x + 0.5f - 14f) <= 4.8f - (y > 61 ? (y - 61) * 0.9f : 0f), (x, y) =>
        {
            float dx = x + 0.5f - 14f;
            var c = S(0.6f - dx * 0.06f, x, y);
            if (y == 58 && Mathf.Abs(dx) < 3.6f) c = C(12, 10, 16);
            if (y == 56 && Mathf.Abs(dx) < 3f && (x & 1) == 0) c = C(20, 18, 24);
            if (Mathf.Abs(dx) < 0.6f && y > 58) c = SteelRamp[4];
            return c;
        }, 10, -10);
        for (int y = 64; y < 70; y++) for (int x = 12; x < 20; x++)
        {
            float t = (y - 64) / 6f; float cx = 14f + t * 3.5f;
            if (Mathf.Abs(x + 0.5f - cx) < 2.2f - t * 0.8f) cv.Set(x, y, Tone(VelvetRamp, 0.5f + (x < cx ? 0.2f : -0.1f)));
        }
        cv.OutlineEdges();
        return cv;
    }
    static readonly Vector2Int[] CandelabraTops = { new(3, 0), new(10, 0), new(17, 0) };   // filled in by Candelabra()
    static Canvas Candelabra()
    {
        var cv = new Canvas(20, 58);
        // tripod feet
        for (int x = 1; x <= 18; x++) { float dx = Mathf.Abs(x + 0.5f - 10f); int y = Mathf.FloorToInt(Mathf.Max(0f, 4f - dx * 0.45f)); cv.Set(x, y, Iron); cv.Set(x, y + 1, IronLt); }
        cv.Set(1, 2, IronLt); cv.Set(18, 2, Iron);
        // shaft with knops
        for (int y = 4; y < 46; y++)
        {
            int hw = (y % 12 >= 10) ? 2 : 1;
            for (int x = 10 - hw; x < 10 + hw; x++) cv.Set(x, y, x < 10 ? IronLt : Iron);
        }
        for (int x = 7; x < 13; x++) cv.Set(x, 45, IronLt);   // drip pan
        // arms curling up to the side cups
        for (int i = 0; i <= 12; i++)
        {
            float t = i / 12f; float ax = Mathf.Lerp(10f, 3f, t), ay = 44f + Mathf.Sin(t * Mathf.PI) * 3f + t * 3f;
            cv.Set(Mathf.FloorToInt(ax), Mathf.FloorToInt(ay), IronLt); cv.Set(Mathf.FloorToInt(20f - ax), Mathf.FloorToInt(ay), Iron);
        }
        int[] cxs = { 3, 10, 17 }, bases = { 48, 49, 48 }, hs = { 7, 8, 6 };
        for (int k = 0; k < 3; k++)
        {
            int cx = cxs[k], b = bases[k], w = k == 1 ? 2 : 1;
            for (int x = cx - w - 1; x < cx + w + 1; x++) cv.Set(x, b - 1, k == 1 ? IronLt : Iron);   // cup
            for (int y = b; y < b + hs[k]; y++) for (int x = cx - w; x < cx + w; x++) cv.Set(x, y, x < cx ? Wax : WaxSh);
            cv.Set(cx - w - 1, b + hs[k] - 2, Wax); cv.Set(cx - w - 1, b + hs[k] - 3, Wax); cv.Set(cx + w, b + 1, WaxSh);   // drips
            CandelabraTops[k] = new Vector2Int(cx, b + hs[k]);
        }
        cv.OutlineEdges();
        return cv;
    }

    // ---- TV shelf with CRTs; screens are overlaid by TVStatic_k ----
    const int TVW = 84, TVH = 64;
    static readonly RectInt[] Screens = { new(7, 31, 13, 11), new(32, 32, 19, 14), new(61, 31, 13, 10), new(64, 49, 9, 7) };
    static RectInt StaticBox
    {
        get
        {
            int x0 = 999, y0 = 999, x1 = -1, y1 = -1;
            foreach (var s in Screens) { x0 = Mathf.Min(x0, s.xMin); y0 = Mathf.Min(y0, s.yMin); x1 = Mathf.Max(x1, s.xMax); y1 = Mathf.Max(y1, s.yMax); }
            if (((x1 - x0) & 1) == 1) x1++;
            return new RectInt(x0, y0, x1 - x0, y1 - y0);
        }
    }
    static Canvas TVShelf()
    {
        var cv = new Canvas(TVW, TVH);
        // console cabinet with carved tracery front
        Fill(cv, 0, 0, TVW - 1, 28, (x, y) => x >= 1 && x <= TVW - 2 && y >= 0 && y <= 27 || (y == 28 && x >= 0 && x <= TVW - 1), (x, y) =>
        {
            var c = Add(WoodRamp[2], Noise(x, y, 600, 2));
            if (y >= 26) c = y == 28 ? WoodRamp[4] : WoodRamp[3];
            int lx = (x - 4) % 19;
            if (y > 4 && y < 23 && x > 3 && x < TVW - 4 && lx < 16)
            {
                float dx = lx - 7.5f;
                bool arch = InPointed(dx, y - 5, 6.5f, 10f, 9f);
                c = arch ? (InPointed(dx, y - 6, 5.5f, 9f, 9f) ? Add(C(40, 14, 26), Noise(x, y, 601, 2)) : WoodRamp[1]) : c;
                if (arch && y > 15 && Mathf.Abs(dx) < 1f) c = WoodRamp[3];
            }
            if (y < 2) c = WoodRamp[0];
            return c;
        });
        // CRTs: casings around each screen
        Color32[] casing = { C(60, 56, 62), C(72, 64, 56), C(38, 36, 42), C(84, 78, 74) };
        for (int i = 0; i < Screens.Length; i++)
        {
            var s = Screens[i]; var cs = casing[i];
            int x0 = s.xMin - 3, x1 = s.xMax + (i == 1 ? 5 : 3), y0 = s.yMin - (i == 3 ? 2 : 3), y1 = s.yMax + 2;
            Fill(cv, x0, y0, x1, y1, (x, y) => x >= x0 && x <= x1 && y >= y0 && y <= y1, (x, y) =>
            {
                var c = Add(cs, Noise(x, y, 602 + i, 2));
                if (i == 1 && x > s.xMax + 1)
                {   // control panel on the big set
                    c = Add(cs, -8);
                    if ((y - y0) % 4 == 1 && x == s.xMax + 3) c = C(140, 130, 120);
                }
                return c;
            }, 12, -14);
            for (int y = s.yMin - 1; y <= s.yMax; y++) for (int x = s.xMin - 1; x <= s.xMax; x++) cv.Set(x, y, C(16, 14, 18));   // bezel
            for (int y = s.yMin; y < s.yMax; y++) for (int x = s.xMin; x < s.xMax; x++)
            {
                bool corner = (x == s.xMin || x == s.xMax - 1) && (y == s.yMin || y == s.yMax - 1);
                if (corner) continue;
                var c = Mix(C(34, 40, 40), C(24, 28, 30), (y - s.yMin) / (float)s.height);
                if (x == s.xMin + 1 && y > s.yMin + s.height / 2) c = Add(c, 14);   // curved glass catches light
                cv.Set(x, y, c);
            }
        }
        // rabbit-ear antenna on the big set
        Stroke(cv, 40f, 49f, 34f, 62f, 0.55f, IronLt); Stroke(cv, 43f, 49f, 51f, 61f, 0.55f, IronLt);
        cv.Rect(39, 48, 44, 49, IronDk);
        // tangled cables down the side
        for (int y = 2; y < 30; y++) { cv.Set(81 + (int)(Mathf.Sin(y * 0.5f) * 1.2f), y, C(20, 18, 22)); }
        cv.OutlineEdges();
        // re-open the screens (outline must not eat them)
        foreach (var s in Screens) for (int y = s.yMin; y < s.yMax; y++) for (int x = s.xMin; x < s.xMax; x++) if (!cv.Has(x, y)) { }
        return cv;
    }
    static Canvas TVStatic(int k)
    {
        var box = StaticBox;
        var cv = new Canvas(box.width, box.height);
        foreach (var s in Screens)
        {
            int roll = (k * 7 + s.xMin) % s.height;
            for (int y = s.yMin; y < s.yMax; y++) for (int x = s.xMin; x < s.xMax; x++)
            {
                bool corner = (x == s.xMin || x == s.xMax - 1) && (y == s.yMin || y == s.yMax - 1);
                if (corner) continue;
                float n = Rand(x, y, 610 + k * 13);
                float g = 70f + n * 170f;
                if (((y - s.yMin) & 1) == 1) g *= 0.82f;                                      // scanlines
                if (Mathf.Abs((y - s.yMin) - roll) < 2) g *= 1.25f;                           // rolling bar
                float edge = Mathf.Min(Mathf.Min(x - s.xMin, s.xMax - 1 - x), Mathf.Min(y - s.yMin, s.yMax - 1 - y));
                if (edge < 1) g *= 0.75f;
                var c = C((int)(g * 0.92f), (int)(g * 0.95f), (int)(g * 1.08f));
                if (k == 2 && s.width > 15)
                {   // a skull in the snow, now and then
                    int sx = x - (s.xMin + s.width / 2 - 8), sy = y - (s.yMin + 0);
                    int r = 6 - sy / 2, i = sx / 2;
                    if (r >= 0 && r < 7 && i >= 0 && i < 8 && sx >= 0 && sy >= 0 && SkullRows[r][i] != '.') c = SkullRows[r][i] == 'o' ? C(30, 20, 34) : Mix(c, C(220, 210, 230), 0.3f);
                }
                cv.Set(x - box.xMin, y - box.yMin, c);
            }
        }
        return cv;
    }

    // ---- Pipe organ: 128x116 ----
    static Canvas PipeOrgan()
    {
        var cv = new Canvas(128, 116);
        Color32 W(int x, int y, float b) => Add(Tone(WoodRamp, b), Noise(x, y, 620, 2));
        // case back panel behind the pipes
        Fill(cv, 4, 38, 123, 104, (x, y) => x >= 4 && x <= 123 && y >= 38 && y <= 92 + (Mathf.Abs(x - 63.5f) < 16 ? 12 : 0), (x, y) => W(x, y, 0.15f), 6, -6);
        // pipes: towers and flats
        void Pipe(int x, int top, int foot)
        {
            int mouth = foot + 7;
            for (int y = foot; y <= top; y++) for (int i = 0; i < 4; i++)
            {
                Color32 c;
                if (y < mouth - 3)
                {   // conical foot
                    float w = 0.6f + (y - foot) * 0.5f; if (Mathf.Abs(i - 1.5f) > w) continue;
                    c = i == 0 ? C(120, 112, 116) : i == 3 ? C(56, 50, 58) : C(88, 82, 90);
                }
                else c = i == 0 ? C(150, 142, 144) : i == 1 ? C(112, 106, 112) : i == 2 ? C(86, 80, 88) : C(54, 48, 56);
                if (y == mouth && i > 0 && i < 3) c = C(14, 10, 16);
                if (y == mouth + 1 && i > 0 && i < 3) c = C(130, 122, 126);
                if (y == top) c = i == 0 || i == 3 ? C(70, 64, 72) : C(20, 16, 22);
                cv.Set(x + i, y, Scale(c, 0.8f));
            }
        }
        for (int x = 50; x <= 74; x += 4) Pipe(x, 100 - Mathf.Abs(x - 62) / 2, 42);             // centre tower
        for (int x = 18; x <= 46; x += 4) Pipe(x, 74 + (x - 18) / 2, 44);                      // left flat (rising toward centre)
        for (int x = 78; x <= 106; x += 4) Pipe(x, 88 - (x - 78) / 2, 44);                     // right flat
        for (int x = 5; x <= 13; x += 4) Pipe(x, 92, 42);                                      // outer towers
        for (int x = 111; x <= 119; x += 4) Pipe(x, 92, 42);
        // tower hoods with pointed gables and finials, gilt edging
        void Hood(int x0, int x1, int yb, int peak)
        {
            float cx = (x0 + x1) / 2f, hw = (x1 - x0) / 2f;
            Fill(cv, x0 - 1, yb, x1 + 1, yb + peak + 6, (x, y) =>
            {
                if (y < yb) return false;
                float dx = Mathf.Abs(x + 0.5f - cx);
                if (y <= yb + 4) return dx <= hw + 1;
                return dx <= (hw + 1) * (1f - (y - yb - 4f) / peak) || (dx < 1f && y <= yb + peak + 6);
            }, (x, y) =>
            {
                float dx = Mathf.Abs(x + 0.5f - cx);
                var c = W(x, y, 0.4f);
                if (y == yb + 4 || y == yb) c = GoldRamp[2];
                if (y > yb + 4 && dx > (hw + 1) * (1f - (y - yb - 4f) / peak) - 1.5f) c = GoldRamp[3];
                if (y > yb + 6 && y < yb + peak - 2 && Mathf.Abs(dx - hw * 0.35f) < 1f) c = WoodRamp[0];   // carved slots
                return c;
            });
        }
        Hood(48, 79, 101, 10);
        Hood(2, 17, 93, 12);
        Hood(110, 125, 93, 12);
        // carved posts between towers and flats
        foreach (int px in new[] { 16, 46, 79, 109 })
            Fill(cv, px, 38, px + 2, 98, (x, y) => x >= px && x <= px + 2 && y >= 38 && y <= 94 + (x == px + 1 ? 3 : 0), (x, y) => W(x, y, x == px ? 0.7f : 0.35f), 6, -6);
        // base cabinet with pointed panels
        Fill(cv, 2, 0, 125, 40, (x, y) => x >= 2 && x <= 125 && y >= 0 && y <= 40, (x, y) =>
        {
            var c = W(x, y, 0.4f);
            if (y >= 38) c = y == 40 ? GoldRamp[2] : WoodRamp[3];
            int lx = (x - 4) % 15;
            if (y > 4 && y < 34 && (x < 36 || x > 91) && lx < 12)
            {
                float dx = lx - 5.5f;
                if (InPointed(dx, y - 5, 4.5f, 7f, 18f)) c = InPointed(dx, y - 6, 3.5f, 6f, 18f) ? W(x, y, 0.2f) : WoodRamp[1];
            }
            if (y < 3) c = WoodRamp[0];
            return c;
        }, 10, -12);
        // console: three manuals stepping back, music desk, stop knobs
        for (int y = 14; y < 38; y++) for (int x = 38; x < 90; x++) cv.Set(x, y, W(x, y, 0.12f));
        int[] manY = { 17, 22, 27 };
        foreach (int my in manY)
            for (int x = 42; x < 86; x++)
            {
                int k = (x - 42) % 14;
                bool black = k == 2 || k == 4 || k == 8 || k == 10 || k == 12;
                cv.Set(x, my, (x - 42) % 2 == 0 ? IvoryRamp[3] : IvoryRamp[2]);
                cv.Set(x, my + 1, black && (x & 1) == 1 ? C(16, 12, 16) : IvoryRamp[4]);
                cv.Set(x, my + 2, black ? C(20, 16, 20) : IvoryRamp[3]);
                cv.Set(x, my - 1, WoodRamp[0]);
            }
        for (int y = 31; y < 37; y++) for (int x = 54; x < 74; x++) cv.Set(x, y, (y == 31) ? WoodRamp[4] : (x == 63 || x == 64) ? IvoryRamp[1] : ((y + (x < 64 ? 0 : 1)) % 2 == 0 ? IvoryRamp[2] : IvoryRamp[0]));   // sheet music
        foreach (int sx in new[] { 39, 87 })
            for (int y = 18; y < 36; y += 3) { cv.Set(sx, y, IvoryRamp[3]); cv.Set(sx + 1, y, IvoryRamp[1]); }
        // bench
        Fill(cv, 46, 0, 81, 11, (x, y) => (y >= 8 && y <= 11 && x >= 46 && x <= 81) || (y < 8 && (x == 48 || x == 49 || x == 78 || x == 79)), (x, y) => y >= 8 ? (y == 11 ? Tone(VelvetRamp, 0.7f) : Tone(VelvetRamp, 0.4f)) : W(x, y, 0.5f), 8, -8);
        cv.OutlineEdges();
        return cv;
    }

    // ---- Bookcases ----
    static void BookShelf(Canvas cv, int x0, int x1, int y, int h, int seed, bool objects = true)
    {
        Color32[] leather = { C(84, 20, 28), C(42, 54, 40), C(70, 46, 30), C(54, 32, 62), C(30, 26, 30), C(96, 70, 40), C(60, 18, 22) };
        int x = x0; int n = 0;
        while (x < x1 - 1)
        {
            float r = Rand(n, seed, 630);
            if (objects && r < 0.06f && x + 9 < x1) { Skull(cv, x, y, 0.6f); x += 10; n++; continue; }
            if (objects && r < 0.1f && x + 4 < x1)
            {   // candle stub on a dish
                for (int i = 0; i < 4; i++) cv.Set(x + i, y, GoldRamp[1]);
                for (int j = 1; j < 5; j++) { cv.Set(x + 1, y + j, Wax); cv.Set(x + 2, y + j, WaxSh); }
                x += 6; n++; continue;
            }
            if (objects && r < 0.16f && x + 8 < x1)
            {   // a stack lying flat
                for (int j = 0; j < 3; j++) { var c = leather[(n + j) % leather.Length]; for (int i = 0; i < 7 - j; i++) for (int k = 0; k < 2; k++) cv.Set(x + i + j / 2, y + j * 2 + k, k == 1 ? Add(c, 14) : c); }
                x += 9; n++; continue;
            }
            int w = 2 + (int)(Rand(n, seed, 631) * 3), bh = Mathf.Min(h - 1, 8 + (int)(Rand(n, seed, 632) * (h - 8)));
            var col = leather[(int)(Rand(n, seed, 633) * leather.Length)];
            for (int j = 0; j < bh; j++) for (int i = 0; i < w; i++)
            {
                var c = i == 0 ? Add(col, 14) : i == w - 1 ? Add(col, -12) : col;
                if ((j == 2 || j == bh - 3) && w > 2) c = GoldRamp[2];
                if (j == bh - 1) c = Add(col, 18);
                cv.Set(x + i, y + j, c);
            }
            x += w + (Rand(n, seed, 634) < 0.15f ? 1 : 0); n++;
        }
    }
    static Canvas Bookcase()
    {
        var cv = new Canvas(64, 102);
        Fill(cv, 0, 0, 63, 101, (x, y) =>
        {
            if (x < 0 || x > 63 || y < 0) return false;
            if (y <= 95) return true;
            float dx = Mathf.Abs(x + 0.5f - 32f);
            return (dx < 13f - (y - 95) * 1.6f) || ((x < 4 || x > 59) && y < 100);
        }, (x, y) =>
        {
            var c = Add(WoodRamp[2], Noise(x, y, 640, 2));
            if (y >= 91 && y <= 95) c = y == 95 ? WoodRamp[4] : y == 91 ? WoodRamp[0] : WoodRamp[3];
            if (y > 95 && Mathf.Abs(x + 0.5f - 32f) < 2f && y < 100) c = GoldRamp[2];
            return c;
        }, 10, -12);
        int[] shelves = { 6, 23, 40, 57, 74 };
        for (int s = 0; s < shelves.Length; s++)
        {
            int y0 = shelves[s], y1 = s + 1 < shelves.Length ? shelves[s + 1] - 2 : 90;
            for (int y = y0; y <= y1; y++) for (int x = 4; x < 60; x++) cv.Set(x, y, Mix(C(18, 10, 12), C(28, 16, 18), (y - y0) / 17f));
            for (int x = 4; x < 60; x++) { cv.Set(x, y0 - 1, WoodRamp[4]); cv.Set(x, y0 - 2, WoodRamp[2]); }
            BookShelf(cv, 5, 59, y0, y1 - y0 + 1, s * 31 + 7);
            for (int x = 4; x < 60; x++) cv.Shade(x, y1, -10);   // shadow under the shelf above
        }
        // cobweb in the top corner
        for (int i = 0; i < 9; i++) { cv.Blend(4 + i, 90 - i / 2, Web, 0.4f); cv.Blend(4 + i / 2, 90 - i, Web, 0.4f); cv.Blend(4 + i, 90 - i, Web, 0.3f); }
        cv.OutlineEdges();
        return cv;
    }
    // Secret bookcase: 70x108, pivot (0.5, 0) at (69, wall line). Its border is the chapel wall itself, so it sits seamlessly.
    const int SecW = 70, SecH = 108; const float SecA = 29f, SecR = 34f, SecSpring = 66f;
    static Canvas SecretBookcase(bool open)
    {
        var cv = new Canvas(SecW, SecH);
        int u0 = Mathf.RoundToInt(SecretX * PPU) - SecW / 2;
        for (int y = 0; y < SecH; y++) for (int x = 0; x < SecW; x++) cv.Set(x, y, Scale(StoneTexel(u0 + x, VWall + y), Fade(Y(VWall + y))));
        bool InO(float px, float py) => InPointed(px - 35f, py, SecA, SecR, SecSpring);
        bool InF(float px, float py) => InPointed(px - 35f, py, SecA + 4f, SecR + 4f, SecSpring);
        // carved frame
        for (int y = 0; y < SecH; y++) for (int x = 0; x < SecW; x++)
        {
            float px = x + 0.5f, py = y + 0.5f;
            if (InF(px, py) && !InO(px, py))
            {
                var c = Add(C(90, 76, 82), Noise(x, y, 650, 3));
                if (InO(px + 1, py) || InO(px, py - 1) || InO(px - 1, py)) c = Add(c, -20);
                else if (!InF(px - 1, py) || !InF(px, py + 1)) c = Add(c, 14);
                if (py <= SecSpring && y % 12 == 0) c = Mortar;
                cv.Set(x, y, Scale(c, Fade(Y(VWall + y))));
            }
            else if (!InF(px, py) && InF(px - 2, py + 3) && py > 2) cv.Shade(x, y, -14);
        }
        if (!open)
        {
            for (int y = 0; y < SecH; y++) for (int x = 0; x < SecW; x++)
                if (InO(x + 0.5f, y + 0.5f)) cv.Set(x, y, Add(WoodRamp[2], Noise(x, y, 651, 2)));
            int[] shelves = { 6, 24, 42, 60 };
            for (int s = 0; s < shelves.Length; s++)
            {
                int y0 = shelves[s], y1 = s + 1 < shelves.Length ? shelves[s + 1] - 2 : 76;
                for (int y = y0; y <= y1; y++) for (int x = 10; x < 60; x++) cv.Set(x, y, Mix(C(18, 10, 12), C(28, 16, 18), (y - y0) / 17f));
                for (int x = 10; x < 60; x++) { cv.Set(x, y0 - 1, WoodRamp[4]); cv.Set(x, y0 - 2, WoodRamp[2]); }
                BookShelf(cv, 11, 59, y0, y1 - y0 + 1, s * 17 + 101, s != 2);
                for (int x = 10; x < 60; x++) cv.Shade(x, y1, -10);
            }
            // one book pulled out a little: the lever
            for (int j = 0; j < 13; j++) for (int i = 0; i < 3; i++) cv.Set(30 + i, 42 + j, i == 0 ? C(120, 30, 40) : C(90, 20, 30));
            for (int i = 0; i < 3; i++) cv.Set(30 + i, 47, GoldRamp[3]);
            // arched top: a carved bat in a roundel
            for (int y = 77; y < SecH; y++) for (int x = 0; x < SecW; x++)
                if (InO(x + 0.5f, y + 0.5f) && !InPointed(x + 0.5f - 35f, y + 0.5f - 2f, SecA - 4f, SecR - 4f, SecSpring - 2f)) cv.Set(x, y, WoodRamp[3]);
            var bat = new Canvas(13, 6); Bat(bat, 0, 0, WoodRamp[0], GoldRamp[2]);
            for (int y = 0; y < 6; y++) for (int x = 0; x < 13; x++) if (bat.Has(x, y)) cv.Set(29 + x, 84 + y, bat.Get(x, y));
            for (int y = 0; y < SecH; y++) for (int x = 0; x < SecW; x++)
                if (InO(x + 0.5f, y + 0.5f) && (!InO(x - 0.5f, y + 0.5f) || !InO(x + 1.5f, y + 0.5f) || !InO(x + 0.5f, y + 1.5f))) cv.Set(x, y, C(10, 6, 10));   // seam
            for (int x = 6; x < 64; x++) if (InO(x + 0.5f, 0.5f)) { cv.Set(x, 0, WoodRamp[0]); cv.Set(x, 1, WoodRamp[1]); }
        }
        else
        {
            for (int y = 0; y < SecH; y++) for (int x = 0; x < SecW; x++)
            {
                float px = x + 0.5f, py = y + 0.5f;
                if (!InO(px, py)) continue;
                float depth = py / 100f;
                float ex = 3f + depth * 14f;   // side walls close in
                Color32 c;
                float sd = Mathf.Pow(Mathf.Clamp01(depth), 0.8f) * 10f;
                int step = Mathf.FloorToInt(sd); float inStep = sd - step;
                var stone = Scale(C(84, 68, 74), Mathf.Lerp(0.95f, 0.25f, depth));
                c = inStep < 0.55f ? stone : Scale(stone, 0.55f);
                if (inStep < 0.08f) c = Add(c, 10);
                c = Add(c, Noise(x, y, 652, 2));
                if (Mathf.Abs(px - 35f) > SecA - ex)
                {
                    c = Scale(Add(C(72, 60, 68), Noise(x, y, 653, 3)), Mathf.Lerp(0.8f, 0.25f, depth));
                    if (((y + (px < 35f ? 0 : 4)) % 9) == 0) c = Scale(Mortar, Mathf.Lerp(1f, 0.4f, depth));
                }
                // red-violet glow from below
                float glow = Smooth(0.45f, 0.85f, depth) * (1f - Smooth(0.9f, 1.05f, depth)) * (1f - Mathf.Abs(px - 35f) / 30f);
                c = Mix(c, C(118, 30, 84), glow * 0.55f);
                if (depth > 0.9f) c = Mix(c, C(12, 6, 12), Smooth(0.9f, 1.02f, depth));
                cv.Set(x, y, c);
            }
            // the bookcase, slid right into its pocket: its leading edge shows inside the right jamb
            for (int y = 0; y < 98; y++) for (int x = 51; x < 64; x++)
            {
                if (!InO(x + 0.5f, y + 0.5f)) continue;
                Color32 c = Add(WoodRamp[2], Noise(x, y, 654, 2));
                if (x <= 52) c = x == 51 ? WoodRamp[4] : WoodRamp[3];
                else if (y % 18 < 2) c = y % 18 == 0 ? WoodRamp[1] : WoodRamp[4];
                else if (x > 54)
                {
                    var leather = new[] { C(84, 20, 28), C(42, 54, 40), C(54, 32, 62), C(70, 46, 30) };
                    var b = leather[(x / 3 + y / 18) % 4];
                    c = (y % 18) > 14 ? C(20, 12, 14) : (x % 3 == 0 ? Add(b, 12) : b);
                }
                cv.Set(x, y, c);
            }
            for (int y = 0; y < 98; y++) { cv.Shade(49, y, -10); cv.Shade(50, y, -18); }   // shadow on the steps
        }
        return cv;
    }

    // ---- Room gate doors: 26x96, the door plane runs across the floor (front-left low, back-right high) ----
    const int DoorW = 26, DoorH = 96;
    static Canvas ManorDoor(bool open)
    {
        var cv = new Canvas(DoorW, DoorH);
        const float X0 = 1f, Wd = 23f, Rise = 12f, Hgt = 70f;
        // plane coords: s in [0,1] across the doorway, t = height above its threshold
        void PlaneOf(float px, float py, out float s, out float t) { s = (px - X0) / Wd; t = py - 1f - s * Rise; }
        float ArchTop(float s) { float k = Mathf.Abs(s - 0.5f) / 0.4f; return Hgt + 10f * Mathf.Sqrt(Mathf.Max(0f, 1f - k * k)); }
        for (int y = 0; y < DoorH; y++) for (int x = 0; x < DoorW; x++)
        {
            PlaneOf(x + 0.5f, y + 0.5f, out float s, out float t);
            if (s < 0f || s > 1f || t < 0f) continue;
            bool jamb = s < 0.12f || s > 0.88f;
            float top = ArchTop(s);
            Color32 c = Clear;
            if (jamb && t < Hgt + 16f)
            {   // carved posts: the front post lit, the far one in shade
                bool front = s < 0.5f;
                c = Add(front ? WoodRamp[3] : WoodRamp[1], Noise(x, y, 660, 2));
                if ((int)t % 16 == 0) c = GoldRamp[2];
                if (t > Hgt + 12f) c = front ? GoldRamp[3] : GoldRamp[1];   // finials
            }
            else if (!jamb && t > top && t < Hgt + 16f) c = Add(WoodRamp[2], Noise(x, y, 661, 2) + (t > Hgt + 14f ? 14 : 0));   // tympanum
            else if (!jamb && t <= top)
            {
                if (!open)
                {   // two leaves with pointed panels and iron straps
                    float ls = s < 0.5f ? (s - 0.12f) / 0.38f : (s - 0.5f) / 0.38f;
                    c = Add(s < 0.5f ? WoodRamp[2] : WoodRamp[1], Noise(x, y, 662, 2));
                    if (Mathf.Abs(s - 0.5f) < 0.025f) c = WoodRamp[0];
                    bool panel = ls > 0.18f && ls < 0.82f && ((t > 8f && t < 30f) || (t > 36f && t < top - 10f));
                    if (panel) c = Add(c, -8);
                    if (panel && (ls < 0.24f || t < 10f || (t > 36f && t < 38f))) c = Add(c, 16);
                    foreach (float bt in new[] { 12f, 48f }) if (Mathf.Abs(t - bt) < 1.5f) c = t > bt ? IronLt : Iron;
                    if (Mathf.Abs(t - 33f) < 2f && Mathf.Abs(ls - (s < 0.5f ? 0.85f : 0.15f)) < 0.12f) c = GoldRamp[3];   // ring pulls
                }
                else
                {   // leaves swung back flat against the posts: thin slabs, the doorway open
                    if (s < 0.2f || s > 0.8f)
                    {
                        c = Add(s < 0.5f ? WoodRamp[3] : WoodRamp[1], Noise(x, y, 663, 2));
                        if (Mathf.Abs(t - 12f) < 1.5f || Mathf.Abs(t - 48f) < 1.5f) c = Iron;
                        if (s > 0.17f && s < 0.2f || s > 0.8f && s < 0.83f) c = WoodRamp[0];
                    }
                }
            }
            if (c.a > 0) cv.Set(x, y, c);
        }
        cv.OutlineEdges();
        return cv;
    }

    // ---- Neon sign: a red script "SATÃ" with a violet horned heart (for unlit rendering) ----
    static Canvas Neon(int w, int h, List<(Vector2 a, Vector2 b, Color32 col)> segs)
    {
        var cv = new Canvas(w, h);
        const float Core = 0.75f, TubeR = 1.6f, Halo = 7f;
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
        {
            float best = float.MaxValue; Color32 col = Clear;
            foreach (var s in segs)
            {
                float d = SegDist(x + 0.5f, y + 0.5f, s.a.x, s.a.y, s.b.x, s.b.y, out _, Vector2.up);
                if (d < best) { best = d; col = s.col; }
            }
            if (best <= Core) cv.Set(x, y, Mix(col, C(255, 255, 255), 0.7f));
            else if (best <= TubeR) cv.Set(x, y, Mix(col, C(255, 255, 255), 0.3f * (TubeR - best) / (TubeR - Core)));
            else if (best < Halo)
            {
                float t = 1f - (best - TubeR) / (Halo - TubeR);
                float a = t * t * 0.62f;
                int step = Mathf.FloorToInt(a * 8f + Dith(x, y) - 0.5f);
                if (step <= 0) continue;
                var c = Scale(col, 0.85f); c.a = (byte)Mathf.Min(255, step * 32);
                cv.Set(x, y, c);
            }
        }
        return cv;
    }
    static Canvas NeonManor()
    {
        var red = C(255, 34, 60); var violet = C(186, 70, 255);
        var strokes = new List<(Vector2[] pts, Color32 col)>
        {
            (new[] { V2(13, 21), V2(9, 24.5f), V2(3.5f, 23.5f), V2(1.5f, 19.5f), V2(4.5f, 15), V2(10.5f, 11.5f), V2(12.5f, 6), V2(9.5f, 1), V2(3.5f, 0), V2(0, 3.5f) }, red),
            (new[] { V2(12, -1), V2(15, 2), V2(18.5f, 10), V2(23, 24), V2(26, 12), V2(28, 2), V2(31, 0), V2(34, 3) }, red),
            (new[] { V2(17.5f, 8), V2(23, 9.5f), V2(28.5f, 10) }, red),
            (new[] { V2(32, 21), V2(36, 24.5f), V2(43, 22.5f), V2(50, 23), V2(54, 25.5f) }, red),
            (new[] { V2(43, 22.5f), V2(42.5f, 12), V2(41, 3), V2(37.5f, 0), V2(34, 2) }, red),
            (new[] { V2(48, 0), V2(51, 3), V2(54.5f, 10), V2(58.5f, 21), V2(61, 10), V2(63, 2), V2(66, 0), V2(69, 3) }, red),
            (new[] { V2(53, 8), V2(58, 9), V2(62.5f, 9.5f) }, red),
            (new[] { V2(52.5f, 25.5f), V2(55.5f, 28.5f), V2(59.5f, 25.5f), V2(63, 28.5f) }, red),
            (new[] { V2(-1, -5), V2(20, -7), V2(46, -6), V2(70, -2.5f) }, red),
        };
        // horned heart with a devil's tail
        var heart = new List<Vector2>();
        for (int i = 0; i <= 40; i++)
        {
            float t = i / 40f * Mathf.PI * 2f;
            float hx = 16f * Mathf.Pow(Mathf.Sin(t), 3), hy = 13f * Mathf.Cos(t) - 5f * Mathf.Cos(2 * t) - 2f * Mathf.Cos(3 * t) - Mathf.Cos(4 * t);
            heart.Add(V2(-19f + hx * 0.52f, 12f + hy * 0.52f));
        }
        strokes.Add((heart.ToArray(), violet));
        strokes.Add((new[] { V2(-24.5f, 17), V2(-28.5f, 22), V2(-28.5f, 27.5f), V2(-26, 30) }, violet));
        strokes.Add((new[] { V2(-13.5f, 17), V2(-9.5f, 22), V2(-9.5f, 27.5f), V2(-12, 30) }, violet));
        strokes.Add((new[] { V2(-19, 3), V2(-21, -2), V2(-17, -6), V2(-12, -4.5f) }, violet));
        strokes.Add((new[] { V2(-14.5f, -2.5f), V2(-11.5f, -4.5f), V2(-14, -7) }, violet));
        const float Slant = 0.26f;
        var segs = new List<(Vector2, Vector2, Color32)>();
        float minX = 999, minY = 999, maxX = -999, maxY = -999;
        var smoothed = new List<(List<Vector2>, Color32)>();
        foreach (var (pts, col) in strokes)
        {
            var sp = CatmullRom(pts, 6);
            for (int i = 0; i < sp.Count; i++) { var p = sp[i]; if (col.r > 200) p.x += p.y * Slant; sp[i] = p; minX = Mathf.Min(minX, p.x); minY = Mathf.Min(minY, p.y); maxX = Mathf.Max(maxX, p.x); maxY = Mathf.Max(maxY, p.y); }
            smoothed.Add((sp, col));
        }
        const float M = 9f;
        int w = Mathf.CeilToInt(maxX - minX + 2 * M), h = Mathf.CeilToInt(maxY - minY + 2 * M);
        w += w & 1; h += h & 1;
        foreach (var (sp, col) in smoothed)
            for (int i = 0; i + 1 < sp.Count; i++) segs.Add((sp[i] - new Vector2(minX - M, minY - M), sp[i + 1] - new Vector2(minX - M, minY - M), col));
        return Neon(w, h, segs);
    }

    // ================= Assets =================
    static string Write(string name, Canvas cv, Vector2 pivot)
    {
        string path = $"{Dir}/{name}.png";
        var t = new Texture2D(cv.W, cv.H, TextureFormat.RGBA32, false); t.SetPixels32(cv.Px);
        File.WriteAllBytes(path, t.EncodeToPNG()); Object.DestroyImmediate(t);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        imp.textureType = TextureImporterType.Sprite;
        imp.spriteImportMode = SpriteImportMode.Single;
        imp.spritePixelsPerUnit = PPU;
        var s = new TextureImporterSettings(); imp.ReadTextureSettings(s);
        s.spriteAlignment = (int)SpriteAlignment.Custom; s.spritePivot = pivot; s.spriteMeshType = SpriteMeshType.FullRect;
        imp.SetTextureSettings(s);
        imp.filterMode = FilterMode.Point; imp.mipmapEnabled = false;
        imp.textureCompression = TextureImporterCompression.Uncompressed;
        imp.maxTextureSize = Mathf.Max(32, Mathf.NextPowerOfTwo(Mathf.Max(cv.W, cv.H)));
        imp.alphaIsTransparency = true;
        imp.SaveAndReimport();
        return $"{path}  {cv.W}x{cv.H}px ({cv.W / (float)PPU:0.###}x{cv.H / (float)PPU:0.###}u)  pivot ({pivot.x:0.#####}, {pivot.y:0.#####})\n";
    }

    static readonly Vector2 BottomCentre = new(0.5f, 0f), Centre = new(0.5f, 0.5f), TopCentre = new(0.5f, 1f);
    static List<(string name, Canvas cv, Vector2 pivot)> AllSprites()
    {
        gargCache = null;
        var list = new List<(string, Canvas, Vector2)>
        {
            ("ManorFloor", PaintFloor(), Vector2.zero),
            ("CanopyBed", CanopyBed(), BottomCentre), ("Fireplace", Fireplace(), BottomCentre),
            ("Chandelier", Chandelier(), TopCentre),
            ("WindowGlass", WindowGlass(), Centre), ("RoseWindow", RoseWindow(), Centre),
            ("Gargoyle", Gargoyle(), Centre),
            ("Armchair", Armchair(), BottomCentre), ("BistroTable", BistroTable(), BottomCentre), ("BarTable", BarTable(), BottomCentre),
            ("SuitOfArmour", SuitOfArmour(), BottomCentre), ("Candelabra", Candelabra(), BottomCentre),
            ("TVShelf", TVShelf(), BottomCentre), ("PipeOrgan", PipeOrgan(), BottomCentre), ("Bookcase", Bookcase(), BottomCentre),
            ("SecretBookcase_Closed", SecretBookcase(false), BottomCentre), ("SecretBookcase_Open", SecretBookcase(true), BottomCentre),
            ("ManorDoor_Closed", ManorDoor(false), BottomCentre), ("ManorDoor_Open", ManorDoor(true), BottomCentre),
            ("NeonSign_Manor", NeonManor(), Centre),
        };
        for (int k = 0; k < 3; k++)
        {
            list.Add(($"ChandelierFlame_{k}", Flame(4, 8, k, 0.6f), BottomCentre));
            list.Add(($"CandelabraFlame_{k}", Flame(6, 11, k, 1f), BottomCentre));
            list.Add(($"FireplaceFire_{k}", FireplaceFire(k), BottomCentre));
            list.Add(($"TVStatic_{k}", TVStatic(k), BottomCentre));
        }
        F = null;
        return list;
    }

    // ---------------- Placement: world position of each pivot, matching the floor art ----------------
    // Flames and screen overlays are children of their prop; their offsets from the prop's pivot are below,
    // and the table also lists their resting world positions.
    static (string name, Vector2 pos) P(string n, float x, float y) => (n, new Vector2(Snap(x), Snap(y)));
    public static Vector2 FireOffset => new(0f, FireBase / (float)PPU);
    public static Vector2 TVStaticOffset { get { var b = StaticBox; return new Vector2((b.xMin + b.width / 2f - TVW / 2f) / PPU, b.yMin / (float)PPU); } }
    public static List<Vector2> ChandelierFlameOffsets()
    {
        if (ChCandleTops.Count == 0) Chandelier();
        var o = new List<Vector2>();
        foreach (var t in ChCandleTops) o.Add(new Vector2((t.x - ChW / 2f) / PPU, (t.y - ChH) / (float)PPU));
        return o;
    }
    public static List<Vector2> CandelabraFlameOffsets()
    {
        Candelabra();
        var o = new List<Vector2>();
        foreach (var t in CandelabraTops) o.Add(new Vector2((t.x - 10f) / PPU, t.y / (float)PPU));
        return o;
    }
    public static List<Vector2> MantelFlameOffsets()
    {
        var o = new List<Vector2>();
        foreach (var t in MantelCandles) o.Add(new Vector2((t.x - FireW / 2f) / PPU, t.y / (float)PPU));
        return o;
    }

    public static readonly (string name, Vector2 pos)[] Placement =
    {
        // bedchamber
        P("CanopyBed", BedX, BedY), P("Fireplace", FireX, WallBase),
        P("Armchair", 13.0f, 0.75f), P("Candelabra", 2.5f, 1.0f),
        // grand hall
        P("WindowGlass", Windows[0], WinCY), P("WindowGlass", Windows[1], WinCY), P("WindowGlass", Windows[2], WinCY),
        P("Gargoyle", GargX, GargY),
        P("Armchair", 19.9f, 1.09375f), P("Armchair", 22.1f, 1.09375f), P("BistroTable", 21.0f, 0.84375f),
        P("BarTable", 27.0f, 0.8125f), P("BarTable", 31.9f, 0.8125f),
        P("Candelabra", 15.3f, 1.0f), P("Candelabra", 35.0f, 1.0f),
        // gallery
        P("Bookcase", 38.1f, 1.25f), P("Bookcase", 50.4f, 1.25f),
        P("SuitOfArmour", 40.6f, 1.1875f), P("SuitOfArmour", 47.4f, 1.1875f),
        P("TVShelf", TVX, TVY), P("NeonSign_Manor", TVX, 4.75f),
        P("Armchair", 42.0f, 0.625f), P("Armchair", 46.0f, 0.625f), P("BistroTable", 52.6f, 0.75f),
        // chapel
        P("PipeOrgan", OrganX, OrganY), P("RoseWindow", RoseX, RoseY),
        P("Candelabra", 55.3f, 1.0f), P("Candelabra", 61.0f, 1.0f), P("Candelabra", 66.9f, 1.0f), P("Candelabra", 71.4f, 1.0f),
        P("SecretBookcase_Closed", SecretX, WallBase),
        // hanging from the ceiling (pivot top-centre at y 6)
        P("Chandelier", ChandelierXs[0], Top), P("Chandelier", ChandelierXs[1], Top), P("Chandelier", ChandelierXs[2], Top), P("Chandelier", ChandelierXs[3], Top), P("Chandelier", ChandelierXs[4], Top),
        // room gates across the floor
        P("ManorDoor_Closed", Gates[0], -2.0f), P("ManorDoor_Closed", Gates[1], -2.0f), P("ManorDoor_Closed", Gates[2], -2.0f),
    };

    // Placement plus every child glow (flames, fire, TV static) at its resting world position.
    public static List<(string name, Vector2 pos)> FullPlacement()
    {
        var all = new List<(string, Vector2)>(Placement);
        var ch = ChandelierFlameOffsets(); var ca = CandelabraFlameOffsets();
        int k = 0;
        foreach (var (name, pos) in Placement)
        {
            if (name == "Chandelier") foreach (var o in ch) all.Add(($"ChandelierFlame_{k++ % 3}", pos + o));
            if (name == "Candelabra") foreach (var o in ca) all.Add(($"CandelabraFlame_{k++ % 3}", pos + o));
            if (name == "Fireplace") { all.Add(("FireplaceFire_0", pos + FireOffset)); foreach (var o in MantelFlameOffsets()) all.Add(($"ChandelierFlame_{k++ % 3}", pos + o)); }
            if (name == "TVShelf") all.Add(("TVStatic_0", pos + TVStaticOffset));
        }
        all.Add(("CandelabraFlame_1", DressingCandle));
        if (RackFlames.Count == 0) { F = new Canvas((int)(Len * PPU), FH); CandleRack(); F = null; }
        foreach (var r in RackFlames) all.Add(($"ChandelierFlame_{k++ % 3}", r));
        return all;
    }

    public static string BuildAssets()
    {
        Directory.CreateDirectory(Dir);
        var log = new System.Text.StringBuilder();
        foreach (var (name, cv, pivot) in AllSprites()) log.Append(Write(name, cv, pivot));
        AssetDatabase.SaveAssets();
        log.Append(PlacementReport());
        return log.ToString();
    }
    public static string PlacementReport()
    {
        var sb = new System.Text.StringBuilder();
        sb.Append($"wall base (first wall texel row) y = {WallBase}; floor front y = {FloorFront}\n");
        sb.Append("Placement (pivot world positions):\n");
        foreach (var (name, pos) in Placement) sb.Append($"  {name,-22} ({pos.x:0.#####}, {pos.y:0.#####})\n");
        sb.Append("child offsets from the parent's pivot:\n");
        sb.Append("  ChandelierFlame on Chandelier: " + string.Join(" ", ChandelierFlameOffsets().ConvertAll(o => $"({o.x:0.#####}, {o.y:0.#####})")) + "\n");
        sb.Append("  CandelabraFlame on Candelabra: " + string.Join(" ", CandelabraFlameOffsets().ConvertAll(o => $"({o.x:0.#####}, {o.y:0.#####})")) + "\n");
        sb.Append($"  FireplaceFire on Fireplace: ({FireOffset.x:0.#####}, {FireOffset.y:0.#####})\n");
        sb.Append("  ChandelierFlame on Fireplace mantel candles: " + string.Join(" ", MantelFlameOffsets().ConvertAll(o => $"({o.x:0.#####}, {o.y:0.#####})")) + "\n");
        sb.Append($"  TVStatic on TVShelf: ({TVStaticOffset.x:0.#####}, {TVStaticOffset.y:0.#####})\n");
        sb.Append($"painted candles in the floor art (flame world positions): dressing table CandelabraFlame ({DressingCandle.x:0.#####}, {DressingCandle.y:0.#####}); chapel rack ChandelierFlame:");
        if (RackFlames.Count == 0) { F = new Canvas((int)(Len * PPU), FH); CandleRack(); F = null; }
        foreach (var r in RackFlames) sb.Append($" ({r.x:0.#####}, {r.y:0.#####})");
        sb.Append("\n");
        return sb.ToString();
    }

    // ---------------- Preview (not an asset: writes PNGs to outDir) ----------------
    public static string Preview(string outDir)
    {
        Directory.CreateDirectory(outDir);
        var sprites = new Dictionary<string, (Canvas cv, Vector2 pivot)>();
        foreach (var (name, cv, pivot) in AllSprites()) sprites[name] = (cv, pivot);
        var floor = sprites["ManorFloor"].cv;
        int W = floor.W, H = floor.H;
        var full = FullPlacement();

        // lights for the fake runtime look
        var lights = new List<(Vector2 p, Color c, float r)>();
        foreach (var (name, pos) in full)
        {
            if (name.Contains("Flame")) lights.Add((pos + new Vector2(0, 0.15f), new Color(1f, 0.62f, 0.3f), name.StartsWith("Chandelier") ? 1.3f : 1.8f));
            if (name.StartsWith("FireplaceFire")) lights.Add((pos + new Vector2(0, 0.4f), new Color(1f, 0.5f, 0.2f), 4.5f));
            if (name == "WindowGlass" || name == "RoseWindow") lights.Add((pos, new Color(0.9f, 0.15f, 0.3f), 3.2f));
            if (name.StartsWith("NeonSign")) lights.Add((pos, new Color(1f, 0.1f, 0.25f), 3.5f));
            if (name.StartsWith("TVStatic")) lights.Add((pos + new Vector2(0, 0.4f), new Color(0.5f, 0.55f, 0.9f), 2.2f));
        }
        Color LightAt(float wx, float wy, bool wall)
        {
            float t = Mathf.Repeat(wx, 18f) / 18f;
            var amb = Color.Lerp(new Color(0.62f, 0.22f, 0.36f), new Color(0.42f, 0.24f, 0.6f), 0.5f + 0.5f * Mathf.Sin(wx * 0.35f));
            amb *= 0.85f;
            var c = amb;
            foreach (var (p, col, r) in lights)
            {
                float dx = wx - p.x, dy = (wy - p.y) * (wall ? 1f : 1.6f), d2 = (dx * dx + dy * dy) / (r * r);
                if (d2 < 1f) c += col * (1f - d2) * (1f - d2) * 0.9f;
            }
            return c;
        }
        var img = new Color[W * H];
        for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
        {
            float wx = (x + 0.5f) / PPU, wy = Y0 + (y + 0.5f) / PPU;
            Color c = floor.Px[y * W + x]; c *= LightAt(wx, wy, wy > WallBase); c.a = 1; img[y * W + x] = c;
        }
        var raw = new Color[W * H]; for (int i = 0; i < raw.Length; i++) raw[i] = floor.Px[i];

        void Blit(Color[] dst, int dw, int dh, Canvas cv, Vector2 pivot, Vector2 world, bool unlit, bool lit)
        {
            int ox = Mathf.RoundToInt(world.x * PPU - pivot.x * cv.W), oy = Mathf.RoundToInt((world.y - Y0) * PPU - pivot.y * cv.H);
            for (int y = 0; y < cv.H; y++) for (int x = 0; x < cv.W; x++)
            {
                int dx = ox + x, dy = oy + y; if (dx < 0 || dy < 0 || dx >= dw || dy >= dh) continue;
                Color s = cv.Px[y * cv.W + x]; if (s.a <= 0) continue;
                if (lit && !unlit) s *= LightAt((dx + 0.5f) / PPU, Y0 + (dy + 0.5f) / PPU, true);
                int i = dy * dw + dx;
                dst[i] = Color.Lerp(dst[i], s, s.a); dst[i].a = 1;
            }
        }
        bool Unlit(string n) => n.Contains("Flame") || n.Contains("Fire_") || n.StartsWith("TVStatic") || n.StartsWith("Neon") || n == "WindowGlass" || n == "RoseWindow";
        // wall-mounted first, then floor props back to front, then chandeliers, then glows
        var order = new List<(string, Vector2)>();
        foreach (var p in full) if (p.name == "WindowGlass" || p.name == "RoseWindow" || p.name == "Gargoyle") order.Add(p);
        var props = new List<(string, Vector2)>();
        foreach (var p in Placement) if (p.name != "WindowGlass" && p.name != "RoseWindow" && p.name != "Gargoyle" && p.name != "Chandelier" && !p.name.StartsWith("Neon")) props.Add(p);
        props.Sort((a, b) => b.Item2.y.CompareTo(a.Item2.y));
        order.AddRange(props);
        foreach (var p in Placement) if (p.name == "Chandelier") order.Add(p);
        foreach (var p in full) if (Unlit(p.name) && p.name != "WindowGlass" && p.name != "RoseWindow") order.Add(p);
        foreach (var (name, pos) in order) Blit(img, W, H, sprites[name].cv, sprites[name].pivot, pos, Unlit(name), true);
        // the raw-albedo composite too (props placed, no lighting)
        var rawc = (Color[])raw.Clone();
        foreach (var (name, pos) in order) Blit(rawc, W, H, sprites[name].cv, sprites[name].pivot, pos, true, false);

        SavePng(Path.Combine(outDir, "scene_lit_1x.png"), img, W, H, 1);
        SavePng(Path.Combine(outDir, "scene_albedo_1x.png"), rawc, W, H, 1);
        for (int k = 0; k < 4; k++) SavePng(Path.Combine(outDir, $"scene_lit_{k}.png"), Crop(img, W, k * 576, 0, 576, H), 576, H, 2);
        for (int k = 0; k < 4; k++) SavePng(Path.Combine(outDir, $"scene_albedo_{k}.png"), Crop(rawc, W, k * 576, 0, 576, H), 576, H, 2);
        for (int k = 0; k < 4; k++) SavePng(Path.Combine(outDir, $"floor_raw_{k}.png"), Crop(raw, W, k * 576, 0, 576, H), 576, H, 2);

        // sprite sheet against a dark backdrop
        int SW = 760, SH = 300;
        var sheet = new Color[SW * SH];
        for (int i = 0; i < sheet.Length; i++) sheet[i] = new Color(0.07f, 0.05f, 0.08f);
        int cx = 4, cy = 4, rowH = 0;
        foreach (var (name, (cv, pivot)) in sprites)
        {
            if (name == "ManorFloor") continue;
            if (cx + cv.W > SW - 4) { cx = 4; cy += rowH + 6; rowH = 0; }
            Blit(sheet, SW, SH, cv, Vector2.zero, new Vector2(cx / (float)PPU, Y0 + cy / (float)PPU), true, false);
            cx += cv.W + 6; rowH = Mathf.Max(rowH, cv.H);
        }
        SavePng(Path.Combine(outDir, "sprites_2x.png"), sheet, SW, SH, 2);
        return $"wrote previews to {outDir}\n" + PlacementReport();
    }
    static Color[] Crop(Color[] src, int sw, int x0, int y0, int w, int h)
    {
        var o = new Color[w * h];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) o[y * w + x] = src[(y0 + y) * sw + x0 + x];
        return o;
    }
    static void SavePng(string path, Color[] px, int w, int h, int scale)
    {
        var t = new Texture2D(w * scale, h * scale, TextureFormat.RGBA32, false);
        var o = new Color[w * h * scale * scale];
        for (int y = 0; y < h * scale; y++) for (int x = 0; x < w * scale; x++) { var c = px[(y / scale) * w + x / scale]; c.a = 1; o[y * w * scale + x] = c; }
        t.SetPixels(o); File.WriteAllBytes(path, t.EncodeToPNG()); Object.DestroyImmediate(t);
    }
}

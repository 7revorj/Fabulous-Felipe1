using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

// Pixel-art sprites for "The Basement" (level 3), an extremely foggy underground club (32 px/unit, Point filtered):
//  - BasementFloor: the 64x12u level art, pivot bottom-left so it spans world (0,-6)..(64,6):
//      x 0-15  entrance stairwell (12 steps on the line (1.2,5.8)->(5.2,1.3)) and the back bar (mirror, backlit bottle shelves),
//      x 16-44 dance floor (poured concrete, brick patches, pipes, cable runs, acoustic wall, steel truss + 7 fixtures),
//      x 44-58 back corridor (painted block, crates, cable coils, fluorescent tube, dead EXIT sign, graffiti),
//      x 58-64 the way out (the club wall crumbles into the catacombs' gothic stonework around an old iron door).
//    The floor is dark glossy tile with the wall mirrored into it and painted pink/cyan specular streaks.
//  - props: Bar, BarStool, SpeakerStack, DJBooth, CrateStack, SteelColumn, ExitDoor_Closed/Open (pivot bottom-centre),
//  - Dancer_0..5 _a/_b: dark crowd silhouettes (tint at runtime),
//  - NeonSign_Bar / NeonSign_Club: tube + halo, meant to be rendered unlit (pivot centre).
// Albedo only (values in the mid-dark range); Light2D and fog overlays do the lighting at runtime.
// Run: unity command script run --file AgentScripts/BasementArt.cs --entry BasementArt.BuildAssets
// Check: unity command script run --file AgentScripts/BasementArt.cs --entry BasementArt.Preview --args '["<out dir>"]'
// Writes only Assets/Sprites/Basement/ (Preview writes only to the given directory). Re-runnable.
public static class BasementArt
{
    const string Dir = "Assets/Sprites/Basement";
    const int PPU = 32;
    const float Px = 1f / PPU;

    // ---- Layout (world units) ----
    const float Len = 64f, Y0 = -6f, Top = 6f;
    const float WallBase = 1.40625f;   // first wall texel row starts here (= texel boundary nearest 1.4)
    const float FloorFront = -5.5f;
    static readonly Vector2 StairTop = new(1.2f, 5.8f), StairBot = new(5.2f, 1.3f);
    const int Steps = 12;
    const float StepW = (5.2f - 1.2f) / Steps, StepRise = (5.8f - 1.3f) / Steps;
    const float BarCx = 11f, BarFrontY = 1.2f, MirrorL = 7.6f, MirrorR = 14.4f, MirrorB = 2.2f, MirrorT = 4.86f;
    static readonly float[] Shelves = { 2.56f, 3.3f, 4.04f };
    const float TrussL = 15.6f, TrussR = 44.4f, ChordTop = 5.9f, ChordBot = 5.3f, FixtureY = 5.4f;
    static readonly float[] Fixtures = { 18f, 22f, 26f, 30f, 34f, 38f, 42f };
    const float DJX = 30f, PanelL = 27.3f, PanelR = 32.7f, PanelT = 4.05f;
    const float CorrL = 44.2f, DoorX = 61f;
    const float PipeY = 4.55f, SprinklerY = 5.0f;

    // ---- Palette ----
    static readonly Color32 Clear = new(0, 0, 0, 0), Outline = C(16, 13, 20);
    static readonly Color32 Conc = C(70, 66, 78), Seam = C(38, 35, 46), Skirt = C(48, 44, 56);
    static readonly Color32 Brick = C(94, 54, 54), BrickMortar = C(54, 45, 50);
    static readonly Color32 Steel = C(76, 78, 92), SteelLt = C(124, 126, 140), SteelDk = C(40, 40, 52), Rust = C(104, 62, 44);
    static readonly Color32 Wood = C(66, 42, 38), WoodLt = C(96, 62, 48), WoodDk = C(42, 27, 27);
    static readonly Color32 Pink = C(222, 74, 158), Cyan = C(58, 196, 210);
    static readonly Color32 Hazard = C(152, 124, 52), HazardDk = C(36, 32, 34);
    // gothic stonework, same values as DungeonArt
    static readonly Color32 Stone = C(72, 58, 64), StoneLt = C(88, 72, 76), Mortar = C(34, 25, 31);
    static readonly Color32 Flag = C(64, 52, 58), Grout = C(30, 22, 28), Moss = C(52, 64, 46), MossDk = C(38, 48, 36);
    static readonly Color32 IronDk = C(34, 31, 38), Iron = C(62, 58, 68), IronLt = C(104, 98, 108);
    static readonly Color32 Silhouette = C(26, 22, 32);

    // ---------------- Helpers (same hash as StreetStage / DungeonArt) ----------------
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
        if (n.y < -1e-4f || (Mathf.Abs(n.y) <= 1e-4f && n.x > 0)) n = -n;   // light from above / the left
        return n;
    }
    // A round tube (pipe, rail, cable) with a lit upper side.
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

    // Running-bond blocks (as DungeonArt): block index k, pixel offset into the block, block width.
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

    // A front-facing skull, 8x7 px (DungeonArt's), bottom-left at (x, y).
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

    // ---------------- Floor canvas, world <-> texel ----------------
    static Canvas F;
    static float X(int u) => (u + 0.5f) / PPU;
    static float Y(int v) => Y0 + (v + 0.5f) / PPU;
    static int U(float x) => Mathf.FloorToInt(x * PPU);
    static int V(float y) => Mathf.FloorToInt((y - Y0) * PPU);
    static int UFirst(float x) => Mathf.CeilToInt(x * PPU - 0.5f);
    static int VFirst(float y) => Mathf.CeilToInt((y - Y0) * PPU - 0.5f);
    static readonly int VWall = VFirst(WallBase), VFront = VFirst(FloorFront);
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

    static float Fade(float y) => y < 3.4f ? 1f : Mathf.Lerp(1f, 0.6f, Smooth(3.4f, 6f, y));   // ceiling shadow

    // ---------------- Wall base texels ----------------
    static Color32 Concrete(int u, int v, int seed)
    {
        int rel = v - VWall, pu = u / 64, pv = rel / 32, lu = u % 64, lv = rel % 32;
        var c = Add(Conc, (int)(Rand(pu, pv, seed) * 14) - 7 + Noise(u, v, seed + 1, 3));
        if (Rand(u >> 2, v >> 2, seed + 2) < 0.14f) c = Add(c, -4);
        if (Rand(u, v, seed + 3) < 0.03f) c = Add(c, -10); else if (Rand(u, v, seed + 4) < 0.015f) c = Add(c, 7);
        if (Rand(u >> 1, pv, seed + 5) < 0.09f && 31 - lv < 6 + (int)(Rand(u >> 1, pv, seed + 6) * 22)) c = Add(c, -6);   // water stains
        if (lu == 0 || lv == 0) return Seam;
        if (lv == 31) c = Add(c, 6); else if (lu == 1) c = Add(c, 4); else if (lu == 63) c = Add(c, -4);
        if ((lu == 16 || lu == 17 || lu == 47 || lu == 48) && (lv == 8 || lv == 9 || lv == 23 || lv == 24)) c = Add(Seam, 6);
        return c;
    }
    static Color32 Cmu(int u, int v)
    {
        int rel = v - VWall, course = rel / 12, lv = rel % 12;
        int lu = (u + (course % 2) * 12) % 24, k = (u + (course % 2) * 12) / 24;
        float y = Y(v);
        bool lower = y < 2.55f;
        var baseC = lower ? C(46, 58, 62) : C(76, 74, 82);
        var c = Add(baseC, (int)(Rand(k, course, 70) * 8) - 4 + Noise(u, v, 71, 3));
        if (Rand(u >> 2, v >> 2, 72) < 0.1f) c = Add(c, -5);                       // pocked block face
        if (!lower && Rand(u >> 3, v >> 3, 73) < 0.08f) c = Mix(c, C(60, 64, 58), 0.4f);   // grime
        if (lower && Rand(u, v >> 1, 74) < 0.04f) c = Add(c, 10);                   // scuffed paint
        if (y >= 2.55f && y < 2.55f + 3 * Px) c = Add(C(98, 42, 48), Noise(u, v, 75, 3));   // painted stripe
        if (lu == 0 || lv == 0) c = Add(c, -16);
        else if (lv == 11) c = Add(c, 5);
        return c;
    }
    static Color32 WoodPanel(int u, int v)
    {
        int board = u / 8, lu = u % 8;
        var c = Add(Wood, (int)(Rand(board, 0, 80) * 10) - 5 + Noise(u, v, 81, 2));
        if (Rand(u, v >> 3, 82) < 0.12f) c = Add(c, -5);
        if (lu == 0) c = WoodDk; else if (lu == 1) c = Add(c, 6);
        return c;
    }
    static Color32 WallTexel(int u, int v)
    {
        float x = X(u), y = Y(v);
        int rel = v - VWall;
        bool bar = x >= 7f && x < 15f && y < 5.0f;
        Color32 c = x >= CorrL ? Cmu(u, v) : bar ? WoodPanel(u, v) : Concrete(u, v, x < 7f ? 10 : 20);
        if (rel < 5 && !bar && x < CorrL)
        {
            c = Add(Skirt, Noise(u, v, 30, 2));
            if (rel == 4) c = Add(c, 12); else if (rel == 0) c = Add(c, -8);
        }
        return Scale(c, Fade(y));
    }

    // ---------------- Floor base texels ----------------
    static float FloorCrumbleX(float y) => 58.6f + 0.3f * Mathf.Sin(y * 1.7f) + 0.2f * Mathf.Sin(y * 4.3f + 2f);
    static Color32 FloorTexel(int u, int v)
    {
        float x = X(u), y = Y(v);
        int rel = v - VFront;
        Color32 c;
        if (x < 15.5f)
        {   // polished concrete slabs
            int lu = u % 64, row = rel / 44, lv = rel % 44;
            c = Add(C(50, 46, 58), (int)(Rand(u / 64, row, 90) * 8) - 4 + (int)(Rand(u >> 3, v >> 3, 91) * 6) - 3 + Noise(u, v, 92, 2));
            if (Rand(u, v, 93) < 0.04f) c = Add(c, 7);
            if (lu == 0 || lv == 0) c = C(30, 28, 38); else if (lv == 43) c = Add(c, 5);
        }
        else if (x < CorrL)
        {   // dance floor: dark glossy tiles, 1u x 0.75u, two tones
            int lu = u % 32, row = rel / 24, lv = rel % 24;
            bool alt = ((u / 32) + row) % 2 == 0;
            c = Add(alt ? C(38, 34, 50) : C(31, 29, 42), (int)(Rand(u / 32, row, 94) * 6) - 3 + Noise(u, v, 95, 1));
            if (Rand(u >> 1, v >> 1, 96) < 0.03f) c = Add(c, -5);    // scuffs
            if (lu == 0 || lv == 0) c = C(20, 18, 28);
            else if (lv == 23) c = Add(c, 9); else if (lv == 22) c = Add(c, 3);
            else if (lu == 1) c = Add(c, 4); else if (lu == 31) c = Add(c, -5);
        }
        else if (x < FloorCrumbleX(y))
        {   // matte service concrete with saw cuts
            int lu = (u + 20) % 96, lv = rel % 64;
            c = Add(C(56, 52, 60), Noise(u, v, 97, 3) + (int)(Rand(u >> 2, v >> 2, 98) * 4) - 2 + (int)(Rand(u >> 4, v >> 4, 106) * 4) - 2);
            if (Rand(u >> 3, v, 99) < 0.025f) c = Add(c, -9);
            if (Rand(u >> 4, v >> 4, 100) * 0.7f + Rand(u >> 2, v >> 2, 107) * 0.3f < 0.05f) c = Mix(c, C(40, 36, 44), 0.3f);  // oil stain
            if (lu == 0 || lv == 0) c = C(36, 33, 42);
        }
        else
        {   // the catacombs' flagstones push through
            int row = rel / 22, lv = rel % 22;
            Bond(u, row, 44, 16, 101, out int k, out int lu, out int w);
            c = Add(Flag, (int)(Rand(k, row, 102) * 18) - 9 + Noise(u, v, 103, 3));
            if (Rand(k, row, 104) < 0.2f) c = Mix(c, C(60, 60, 56), 0.4f);
            if (lu == 0 || lv == 0) c = Rand(u >> 2, v >> 2, 105) < 0.45f ? Add(Moss, -8) : Grout;
            else if (lv == 21) c = Add(c, 11); else if (lu == 1) c = Add(c, 4); else if (lu == w - 1) c = Add(c, -6);
        }
        return c;
    }
    static Color32 LedgeTexel(int u, int v)
    {
        int r = VFront - 1 - v;   // 0 = top row
        if (r == 0) return Add(C(80, 74, 90), Noise(u, v, 110, 2));
        if (r == 1) return C(56, 52, 64);
        if (r == 2) return C(28, 24, 34);
        if (v < 3) return C(24, 20, 30);
        var c = Add(C(38, 34, 46), Noise(u, v, 111, 1));
        int m = (u + v * 2) % 6;
        if (v % 3 == 1 && m == 0) c = Add(c, 14); else if (v % 3 == 1 && m == 1) c = Add(c, -6);   // diamond plate
        if (u % 48 == 24 && v == 8) c = C(92, 88, 100);
        if (u % 48 == 24 && v == 7) c = C(22, 20, 28);
        return c;
    }

    // ---------------- Section: entrance stairwell ----------------
    static float StairL(float x) => StairTop.y + (x - StairTop.x) * (StairBot.y - StairTop.y) / (StairBot.x - StairTop.x);
    static int StepAt(float x) => Mathf.Clamp(Mathf.FloorToInt((x - StairTop.x) / StepW), -1, Steps - 1);
    static float TreadTop(int i) => StairTop.y - (i + 0.5f) * StepRise;   // the walk line crosses each tread's centre
    const int TreadBand = 5;   // visible tread depth, px

    static void Entrance()
    {
        const float SlotR = 2.7f;
        // the stairwell: a tall dark slot in the wall that the flight comes down out of
        Each(0f, 3.6f, SlotR, Top, (u, v, x, y) =>
        {
            int i = StepAt(x);
            if (y <= TreadTop(i) + TreadBand * Px) return;
            float h = Smooth(3.6f, 6f, y);
            var c = Mix(C(42, 44, 60), C(28, 28, 42), h);
            float shaft = x - (6f - y) * 0.55f;                  // cool spill from the street above
            if (shaft > 0.3f && shaft < 1.3f) c = Add(c, 6 + (shaft > 0.55f && shaft < 1.05f ? 5 : 0));
            c = Add(c, Noise(u, v, 120, 1));
            F.Set(u, v, c);
        });
        Each(SlotR, 3.9f, SlotR + 0.16f, Top, (u, v, x, y) =>
        {
            if (y <= TreadTop(StepAt(x)) + TreadBand * Px) return;
            var c = Scale(Add(C(88, 84, 96), Noise(u, v, 121, 3)), Fade(y));
            if (x < SlotR + Px) c = Scale(C(30, 28, 40), Fade(y)); else if (x > SlotR + 4 * Px) c = Add(c, -14);
            F.Set(u, v, c);
        });
        Each(SlotR + 0.16f, 3.9f, SlotR + 0.34f, Top, (u, v, x, y) => F.Shade(u, v, -10));   // jamb shadow

        // shadow in the undercroft beneath the flight
        Each(1.0f, WallBase, 5.2f, 5.0f, (u, v, x, y) =>
        {
            float under = StairL(x) - 0.95f;
            if (y < under) F.Shade(u, v, -(int)Mathf.Lerp(8, 20, Smooth(under - 1.2f, under, y)));
        });
        // breaker box under the stairs, with conduit
        Each(2.15f, 1.85f, 3.0f, 2.8f, (u, v, x, y) =>
        {
            var c = Add(C(74, 76, 86), Noise(u, v, 122, 2));
            if (x < 2.15f + Px || y > 2.8f - Px) c = Add(c, 16); else if (x > 3.0f - 2 * Px || y < 1.85f + Px) c = Add(c, -20);
            if (Mathf.Abs(x - 2.575f) < Px * 0.6f) c = C(44, 44, 54);
            F.Set(u, v, Scale(c, 0.85f));
        });
        Each(2.28f, 2.44f, 2.46f, 2.6f, (u, v, x, y) => F.Set(u, v, C(128, 106, 46)));   // hazard sticker
        TubeW(2.85f, 2.8f, 2.85f, StairL(2.85f) - 0.95f, 1.2f, C(96, 96, 106), C(70, 70, 80), C(46, 46, 56));

        // the flight: side face (stringer), tread tops, nosings with hazard tape
        Each(0f, WallBase, StairBot.x + 0.06f, Top, (u, v, x, y) =>
        {
            int i = StepAt(x);
            float top = TreadTop(i), under = StairL(x) - 0.95f;
            if (y <= top && y >= under)
            {
                var c = Add(C(64, 60, 72), Noise(u, v, 123, 3) + (int)(Rand(u >> 3, v >> 3, 124) * 6) - 3);
                if (y > top - 2 * Px) c = Add(c, -10);                       // under the nosing
                if (x > StairTop.x + (i + 1) * StepW - 2 * Px && i < Steps - 1) c = Add(c, 8);   // riser corner catches light
                if (y < under + 3 * Px) c = y < under + Px ? SteelDk : Steel;  // steel stringer
                F.Set(u, v, c);
            }
            else if (y > top && y <= top + TreadBand * Px)
            {
                int r = Mathf.FloorToInt((y - top) * PPU);
                Color32 c;
                if (r == 0) c = SteelLt;
                else if (r == 1) c = ((u + (v * 0)) / 3) % 2 == 0 ? Hazard : HazardDk;
                else c = Add(C(90, 86, 98), Noise(u, v, 125, 3) - r * 3 + ((u & 1) == 0 && r == 3 ? -6 : 0));
                F.Set(u, v, Scale(c, Mathf.Lerp(Fade(y), 1f, 0.5f)));
            }
        });
        // bottom landing on the floor, with a hazard-striped edge
        Each(4.3f, 0.66f, 6.7f, WallBase, (u, v, x, y) =>
        {
            var c = Add(C(66, 62, 74), Noise(u, v, 126, 3));
            if (y < 0.66f + 4 * Px) c = ((u + v) / 4) % 2 == 0 ? Scale(Hazard, 0.9f) : HazardDk;
            else if (y < 0.66f + 5 * Px) c = SteelLt;
            if (x < 4.3f + Px || x > 6.7f - Px) c = C(34, 30, 40);
            F.Set(u, v, c);
        });

        // handrail: tube parallel to the walk line, posts down to the treads, shadow on the wall
        float RailY(float x) => StairL(x) + 0.95f;
        var posts = new[] { 1.5f, 2.5f, 3.5f, 4.5f, 5.4f };
        LineShadow(0.4f, RailY(0.4f), 5.4f, RailY(5.4f));
        foreach (float p in posts) LineShadow(p, RailY(p), p, p < 5.2f ? TreadTop(StepAt(p)) : 1.42f);
        foreach (float p in posts) TubeW(p, p < 5.2f ? TreadTop(StepAt(p)) : 1.42f, p, RailY(p), 1.1f, SteelLt, Steel, SteelDk);
        TubeW(0.4f, RailY(0.4f), 5.4f, RailY(5.4f), 1.6f, SteelLt, Steel, SteelDk);

        // caged bulb over the landing
        TubeW(6.1f, 4.3f, 6.1f, 4.0f, 1.1f, Steel, Steel, SteelDk);
        Ell(F, PX(6.1f), PY(3.86f), 3.4f, 4.2f, C(46, 44, 54));
        Ell(F, PX(6.1f), PY(3.86f), 2.2f, 3f, C(176, 158, 116));
        F.Set(U(6.1f) - 1, V(3.92f), C(214, 200, 160));
        for (int k = -1; k <= 1; k++) TubeW(6.1f + k * 0.09f, 3.74f, 6.1f + k * 0.09f, 4.0f, 0.6f, SteelDk, SteelDk, SteelDk);
    }
    static void LineShadow(float x0, float y0, float x1, float y1) =>
        Tube(F, PX(x0) + 2, PY(y0) - 4, PX(x1) + 2, PY(y1) - 4, 1.4f, C(0, 0, 0), C(0, 0, 0), C(0, 0, 0), true);
    // shading variant of Tube: darkens what is there instead of painting
    static void Tube(Canvas cv, float ax, float ay, float bx, float by, float r, Color32 a, Color32 b, Color32 c, bool shade)
    {
        var n = UpNormal(bx - ax, by - ay);
        for (int y = Mathf.FloorToInt(Mathf.Min(ay, by) - r - 1); y <= Mathf.CeilToInt(Mathf.Max(ay, by) + r + 1); y++)
            for (int x = Mathf.FloorToInt(Mathf.Min(ax, bx) - r - 1); x <= Mathf.CeilToInt(Mathf.Max(ax, bx) + r + 1); x++)
                if (SegDist(x + 0.5f, y + 0.5f, ax, ay, bx, by, out _, n) <= r) cv.Shade(x, y, -12);
    }

    // ---------------- Section: the back bar ----------------
    static void BackBar()
    {
        // top trim of the panelling
        Each(7f, 4.98f, 15f, 5.06f, (u, v, x, y) => F.Set(u, v, y > 5.02f ? Scale(SteelLt, 0.8f) : Scale(Steel, 0.8f)));
        // mirror: smoky glass, lighter low down (backlit), diagonal sheen
        Each(MirrorL, MirrorB, MirrorR, MirrorT, (u, v, x, y) =>
        {
            bool frame = x < MirrorL + 3 * Px || x > MirrorR - 3 * Px || y < MirrorB + 3 * Px || y > MirrorT - 3 * Px;
            if (frame)
            {
                var f = (x < MirrorL + Px || y > MirrorT - Px) ? SteelLt : (x > MirrorR - Px || y < MirrorB + Px) ? SteelDk : Steel;
                F.Set(u, v, Scale(f, Fade(y))); return;
            }
            var c = Mix(C(64, 58, 82), C(40, 38, 58), (y - MirrorB) / (MirrorT - MirrorB));
            float sh = Mathf.Repeat(x - y * 0.8f, 2.3f);
            if (sh < 0.22f) c = Add(c, 12); else if (sh < 0.5f) c = Add(c, 5);
            c = Add(c, Noise(u, v, 130, 1));
            F.Set(u, v, c);
        });
        // a few crowd heads in the mirror's lower half
        var rng = new System.Random(310);
        for (int k = 0; k < 7; k++)
        {
            float hx = MirrorL + 0.4f + k * 0.95f + (float)rng.NextDouble() * 0.3f, hy = 2.95f + (float)rng.NextDouble() * 0.25f;
            Ell(F, PX(hx), PY(hy), 3.2f, 3.8f, C(34, 30, 46));
            Ell(F, PX(hx), PY(hy - 0.28f), 6.5f, 3.6f, C(34, 30, 46));
        }
        // shelves with backlit bottles
        int seed = 0;
        foreach (float sy in Shelves)
        {
            int vTop = VFirst(sy);
            // warm wash on the mirror above each shelf
            Each(MirrorL + 3 * Px, sy, MirrorR - 3 * Px, sy + 0.32f, (u, v, x, y) => F.Blend(u, v, C(150, 112, 92), 0.22f * (1f - (y - sy) / 0.32f)));
            for (int u = UFirst(MirrorL + 2 * Px); u < U(MirrorR - 2 * Px); u++)
            {
                F.Set(u, vTop - 1, C(150, 156, 170));      // glass edge
                F.Set(u, vTop - 2, C(84, 88, 104));
                F.Set(u, vTop - 3, C(176, 142, 104));      // LED strip
                F.Set(u, vTop - 4, Add(F.Get(u, vTop - 4), -10));
            }
            int ub = UFirst(MirrorL + 4 * Px), ue = U(MirrorR - 4 * Px);
            while (ub < ue - 8)
            {
                int type = (int)(Rand(ub, seed, 131) * 4);
                int w = Bottle(F, ub, vTop, type, (int)(Rand(ub, seed, 132) * 7), ub + seed * 977);
                ub += w + 1 + (int)(Rand(ub, seed, 133) * 3);
            }
            seed++;
        }
    }

    static readonly Color32[] Glass = { C(150, 92, 40), C(52, 100, 62), C(128, 136, 150), C(52, 80, 140), C(148, 48, 72), C(62, 42, 34), C(120, 110, 60) };
    // A bottle standing at (x, y) bottom-left; returns its width.
    static int Bottle(Canvas cv, int x, int y, int type, int glass, int seed)
    {
        int bw, bh, nw, nh, sh;
        switch (type)
        {
            case 0: bw = 7; bh = 12; nw = 3; nh = 5; sh = 2; break;   // tall liquor
            case 1: bw = 8; bh = 8; nw = 2; nh = 4; sh = 2; break;    // squat
            case 2: bw = 5; bh = 11; nw = 2; nh = 6; sh = 2; break;   // wine
            default: bw = 7; bh = 10; nw = 3; nh = 3; sh = 1; break;  // square
        }
        var g = Glass[glass];
        bool label = Rand(seed, 0, 134) < 0.55f;
        int fill = bh - 2 - (int)(Rand(seed, 1, 135) * 4);
        for (int j = 0; j < bh; j++) for (int i = 0; i < bw; i++)
        {
            var c = j < fill ? g : Scale(g, 0.6f);
            if (i == 0) c = Add(c, 34); else if (i == bw - 1) c = Add(c, 22); else if (i == 1) c = Add(c, 10);   // backlit rims
            if (label && j >= 2 && j <= 5 && i > 0 && i < bw - 1) c = (seed & 1) == 0 ? C(150, 140, 116) : C(40, 34, 40);
            cv.Set(x + i, y + j, c);
        }
        int nx = x + (bw - nw) / 2;
        for (int j = 0; j < sh; j++) for (int i = -1 + j; i < nw + 1 - j; i++) cv.Set(nx + i, y + bh + j, Scale(g, 0.8f));
        for (int j = 0; j < nh; j++) for (int i = 0; i < nw; i++) cv.Set(nx + i, y + bh + sh + j, i == 0 ? Add(g, 30) : Scale(g, 0.75f));
        var cap = (seed & 2) == 0 ? C(150, 140, 120) : C(110, 40, 44);
        for (int i = 0; i < nw; i++) cv.Set(nx + i, y + bh + sh + nh, cap);
        return bw;
    }

    // ---------------- Section: dance floor wall ----------------
    static readonly (float x, float y, float rx, float ry)[] BrickPatches =
        { (18.7f, 2.6f, 1.3f, 0.7f), (23.9f, 3.95f, 1.0f, 0.5f), (35.9f, 3.0f, 1.5f, 0.85f), (41.1f, 4.15f, 0.9f, 0.5f), (11f, 5.55f, 0.9f, 0.32f), (3.7f, 2.6f, 0.5f, 0.35f) };
    static bool InPatch(int u, int v, (float x, float y, float rx, float ry) p)
    {
        float dx = (X(u) - p.x) / p.rx, dy = (Y(v) - p.y) / p.ry;
        return dx * dx + dy * dy < 1f + (Rand(u >> 2, v >> 2, 140) - 0.5f) * 0.6f;
    }
    static Color32 BrickTexel(int u, int v)
    {
        int rel = v - VWall, course = rel / 8, lv = rel % 8;
        int a = u + (course % 2) * 9, k = a / 18, lu = a % 18;
        var c = Add(Brick, (int)(Rand(k, course, 141) * 16) - 8 + Noise(u, v, 142, 3));
        if (Rand(k, course, 143) < 0.15f) c = Add(c, -14);
        if (lu == 0 || lv == 0) return BrickMortar;
        if (lv == 7) c = Add(c, 7); else if (lv == 1) c = Add(c, -6);
        return c;
    }
    static void Bricks()
    {
        foreach (var p in BrickPatches)
        {
            Each(p.x - p.rx - 0.2f, p.y - p.ry - 0.2f, p.x + p.rx + 0.2f, p.y + p.ry + 0.2f, (u, v, x, y) =>
            {
                if (InPatch(u, v, p))
                {
                    var c = BrickTexel(u, v);
                    if (!InPatch(u, v + 1, p) || !InPatch(u, v + 2, p)) c = Add(c, -18);   // lip shadow
                    else if (!InPatch(u - 1, v, p)) c = Add(c, -10);
                    F.Set(u, v, Scale(c, Fade(y)));
                }
                else if (InPatch(u, v + 1, p) || InPatch(u + 1, v, p)) F.Shade(u, v, 14);       // broken plaster edge
            });
        }
    }

    static void Pilaster(float cx)
    {
        Each(cx - 0.3f, WallBase, cx + 0.3f, Top, (u, v, x, y) =>
        {
            float lx = x - (cx - 0.3f);
            var c = Add(C(82, 78, 90), Noise(u, v, 150, 3) + (int)(Rand(u >> 3, v >> 3, 151) * 6) - 3);
            if (lx < 2 * Px) c = Add(c, 14); else if (lx > 0.6f - 3 * Px) c = Add(c, -18);
            if ((v - VWall) % 64 == 0) c = Seam;
            F.Set(u, v, Scale(c, Fade(y)));
        });
        ShadeW(cx + 0.3f, WallBase, cx + 0.3f + 5 * Px, Top, -12);
    }

    static void AcousticWall()
    {
        Each(PanelL, WallBase, PanelR, PanelT, (u, v, x, y) =>
        {
            bool frame = x < PanelL + 2 * Px || x > PanelR - 2 * Px || y > PanelT - 2 * Px;
            if (frame) { F.Set(u, v, x < PanelL + Px || y > PanelT - Px ? SteelLt : Steel); return; }
            int lu = (u - UFirst(PanelL)) % 8, lv = (v - VWall) % 8;
            var c = Add(C(46, 42, 58), Noise(u, v, 152, 1));
            bool top = lv > lu && lv > 7 - lu, bottom = lv < lu && lv < 7 - lu, left = lu < lv && lu < 7 - lv;
            c = Add(c, top ? 9 : bottom ? -10 : left ? 3 : -5);
            F.Set(u, v, c);
        });
        ShadeW(PanelR, WallBase, PanelR + 4 * Px, PanelT - 2 * Px, -12);
    }

    static void Pipes()
    {
        Color32 pl = C(112, 108, 122), pm = C(78, 74, 88), pd = C(46, 42, 54);
        float x0 = 15.85f, x1 = 57.9f;
        ShadeW(x0, PipeY - 0.34f, x1, PipeY - 0.16f, -12);
        ShadeW(x0, SprinklerY - 0.16f, x1, SprinklerY - 0.07f, -10);
        TubeW(x0, PipeY, x1, PipeY, 5.2f, pl, pm, pd);
        for (float fx = 17.0f; fx < x1; fx += 3f)
        {   // flanges and hanger clamps
            Each(fx, PipeY - 0.2f, fx + 3 * Px, PipeY + 0.2f, (u, v, x, y) => F.Set(u, v, y > PipeY + 0.1f ? pl : y < PipeY - 0.1f ? pd : Add(pm, 10)));
            float hx = fx + 1.5f;
            TubeW(hx, PipeY + 0.16f, hx, PipeY + 0.42f, 0.8f, SteelDk, SteelDk, SteelDk);
            Each(hx - Px, PipeY - 0.17f, hx + Px, PipeY + 0.17f, (u, v, x, y) => F.Set(u, v, SteelDk));
        }
        // red sprinkler line with pendant heads
        TubeW(x0, SprinklerY, x1, SprinklerY, 2.2f, C(150, 60, 64), C(112, 38, 44), C(70, 24, 30));
        for (float sx = 17.6f; sx < x1; sx += 4f)
        {
            Each(sx - Px, SprinklerY - 0.16f, sx + Px, SprinklerY - 0.05f, (u, v, x, y) => F.Set(u, v, C(150, 118, 62)));
            Each(sx - 2 * Px, SprinklerY - 0.19f, sx + 2 * Px, SprinklerY - 0.15f, (u, v, x, y) => F.Set(u, v, C(110, 86, 48)));
        }
        // vertical drops with a valve
        foreach (float dx in new[] { 20.6f, 37.5f, 47.6f })
        {
            ShadeW(dx + 0.1f, WallBase, dx + 0.25f, PipeY - 0.1f, -12);
            TubeW(dx, WallBase + 0.05f, dx, PipeY - 0.05f, 3.2f, pl, pm, pd);
            Ell(F, PX(dx), PY(PipeY - 0.02f), 4.2f, 4.2f, pm);
            Each(dx - 4 * Px, WallBase + 0.04f, dx + 4 * Px, WallBase + 0.14f, (u, v, x, y) => F.Set(u, v, pd));
        }
        float vx = 20.6f, vy = 2.6f;
        Tube(F, PX(vx) - 5, PY(vy), PX(vx) + 5, PY(vy), 1.4f, C(160, 60, 60), C(124, 40, 44), C(80, 26, 32));
        for (int a = 0; a < 24; a++)
        {
            float ang = a / 24f * Mathf.PI * 2f;
            F.Set(Mathf.FloorToInt(PX(vx) + Mathf.Cos(ang) * 5.5f), Mathf.FloorToInt(PY(vy) + 2 + Mathf.Sin(ang) * 2.4f), ang < Mathf.PI ? C(160, 60, 60) : C(96, 30, 36));
        }
    }

    // sagging cable between two world points
    static void Cable(float x0, float y0, float x1, float y1, float sag, float r, Color32 c)
    {
        int n = Mathf.Max(4, Mathf.CeilToInt((x1 - x0) * 6));
        float px = x0, py = y0;
        for (int i = 1; i <= n; i++)
        {
            float t = i / (float)n, x = Mathf.Lerp(x0, x1, t), y = Mathf.Lerp(y0, y1, t) - sag * 4f * t * (1f - t);
            Tube(F, PX(px), PY(py), PX(x), PY(y), r, Add(c, 18), c, Add(c, -8));
            px = x; py = y;
        }
    }
    static void CableRuns()
    {
        var cols = new[] { C(34, 32, 40), C(70, 34, 44), C(36, 46, 72) };
        float yA = 4.18f;
        var hooks = new List<float>();
        for (float hx = 16.2f; hx < 44f; hx += 2.35f) hooks.Add(hx);
        for (int k = 0; k + 1 < hooks.Count; k++)
            for (int c = 0; c < 3; c++)
            {
                float sag = 0.12f + c * 0.06f + Rand(k, c, 160) * 0.05f;
                ShadeW(hooks[k], yA - sag - 0.12f, hooks[k + 1], yA - sag - 0.04f, 0);
                Cable(hooks[k], yA - c * 0.03f, hooks[k + 1], yA - c * 0.03f, sag, c == 0 ? 1.3f : 0.9f, Scale(cols[c], Fade(yA)));
            }
        foreach (float hx in hooks) Each(hx - Px, yA - 2 * Px, hx + Px, yA + 3 * Px, (u, v, x, y) => F.Set(u, v, SteelLt));
        // drops from the truss to the booth and the speaker stacks
        Cable(31.7f, ChordBot, 31.5f, 3.5f, 0.05f, 1.3f, C(32, 30, 38));
        Cable(26.6f, ChordBot, 26.4f, 4.32f, 0.03f, 1.1f, C(32, 30, 38));
        Cable(33.4f, ChordBot, 33.6f, 4.32f, 0.03f, 1.1f, C(32, 30, 38));
    }

    static void Truss()
    {
        Color32 lt = C(130, 132, 146), md = C(86, 88, 102), dk = C(50, 50, 62);
        Color32 blt = Scale(lt, 0.55f), bmd = Scale(md, 0.55f), bdk = Scale(dk, 0.55f);
        // chain hoists up into the dark
        foreach (float hx in new[] { 16.6f, 29.9f, 43.4f })
            for (int v = VFirst(ChordTop); v < F.H; v++) F.Set(U(hx) + (v % 2), v, v % 3 == 0 ? Steel : SteelDk);
        // back face (offset up-right) then front face
        for (int pass = 0; pass < 2; pass++)
        {
            float ox = pass == 0 ? 3 * Px : 0, oy = pass == 0 ? 4 * Px : 0;
            Color32 a = pass == 0 ? blt : lt, b = pass == 0 ? bmd : md, c = pass == 0 ? bdk : dk;
            for (float x = TrussL; x < TrussR - 0.01f; x += 0.6f)
            {
                TubeW(x + ox, ChordBot + oy, x + 0.3f + ox, ChordTop + oy, 0.9f, a, b, c);
                TubeW(x + 0.3f + ox, ChordTop + oy, x + 0.6f + ox, ChordBot + oy, 0.9f, a, b, c);
            }
            TubeW(TrussL + ox, ChordTop + oy, TrussR + ox, ChordTop + oy, 1.7f, a, b, c);
            TubeW(TrussL + ox, ChordBot + oy, TrussR + ox, ChordBot + oy, 1.7f, a, b, c);
        }
        // joint plates every 4 u and the end plates
        for (float jx = TrussL; jx <= TrussR + 0.01f; jx += 4.8f)
            Each(jx - 2 * Px, ChordBot - 3 * Px, jx + 2 * Px, ChordTop + 3 * Px, (u, v, x, y) =>
            {
                var c = x < jx - Px ? lt : x > jx + Px ? dk : md;
                if ((v % 6 == 0) && Mathf.Abs(x - jx) < Px) c = C(150, 150, 160);
                F.Set(u, v, c);
            });
        for (int i = 0; i < Fixtures.Length; i++) Fixture(Fixtures[i], i % 2 == 0 ? Pink : Cyan);
    }

    // A moving-head can hanging from the truss; its lens is centred on (fx, FixtureY).
    static void Fixture(float fx, Color32 tint)
    {
        float hw = 6.5f * Px;
        Color32 body = C(52, 50, 62);
        // clamp + yoke
        Each(fx - 2 * Px, ChordTop - 3 * Px, fx + 2 * Px, ChordTop + 3 * Px, (u, v, x, y) => F.Set(u, v, x < fx - Px ? SteelLt : SteelDk));
        TubeW(fx, ChordTop - 3 * Px, fx, 5.82f, 1.2f, SteelLt, Steel, SteelDk);
        TubeW(fx - hw - 2 * Px, 5.82f, fx + hw + 2 * Px, 5.82f, 1.2f, SteelLt, Steel, SteelDk);
        TubeW(fx - hw - 2 * Px, 5.82f, fx - hw - 2 * Px, 5.6f, 1.2f, SteelLt, Steel, SteelDk);
        TubeW(fx + hw + 2 * Px, 5.82f, fx + hw + 2 * Px, 5.6f, 1.2f, SteelLt, Steel, SteelDk);
        // can body, slightly tapered toward the lens
        Each(fx - hw - Px, FixtureY + Px, fx + hw + Px, 5.78f, (u, v, x, y) =>
        {
            float t = (y - FixtureY) / (5.78f - FixtureY), w = Mathf.Lerp(hw + 0.5f * Px, hw - 1.5f * Px, t);
            float dx = x - fx;
            if (Mathf.Abs(dx) > w) return;
            float s = dx / w;
            var c = s < -0.5f ? Add(body, 26) : s > 0.55f ? Add(body, -14) : body;
            if ((v - VFirst(FixtureY)) % 3 == 2 && Mathf.Abs(s) < 0.8f) c = Add(c, -10);   // cooling fins
            F.Set(u, v, c);
        });
        Ell(F, PX(fx - hw - 2 * Px), PY(5.62f), 1.6f, 1.6f, SteelLt);
        Ell(F, PX(fx + hw + 2 * Px), PY(5.62f), 1.6f, 1.6f, Steel);
        // lens: rim ring + tinted glass, centred exactly on (fx, FixtureY)
        Ell(F, PX(fx), PY(FixtureY), hw * PPU + 0.6f, 2.4f, C(30, 28, 38));
        Ell(F, PX(fx), PY(FixtureY), hw * PPU - 1.2f, 1.6f, Mix(tint, C(170, 170, 186), 0.45f));
        F.Set(U(fx) - 2, V(FixtureY), Mix(tint, C(230, 230, 240), 0.7f));
    }

    // ---------------- Section: back corridor ----------------
    static readonly Dictionary<char, string[]> Mini = new()
    {
        ['E'] = new[] { "###", "#..", "##.", "#..", "###" },
        ['X'] = new[] { "#.#", "#.#", ".#.", "#.#", "#.#" },
        ['I'] = new[] { "###", ".#.", ".#.", ".#.", "###" },
        ['T'] = new[] { "###", ".#.", ".#.", ".#.", ".#." },
    };
    static void Corridor()
    {
        // wall-side crates
        void Crate(float x0, float y0, float x1, float y1, int seed)
        {
            ShadeW(x1, y0, x1 + 5 * Px, y1 - 2 * Px, -14);
            Each(x0, y0, x1, y1, (u, v, x, y) =>
            {
                int lv = v - VFirst(y0);
                var c = Add(C(96, 66, 48), (int)(Rand(lv / 6, seed, 170) * 10) - 5 + Noise(u, v, 171, 3));
                if (lv % 6 == 0) c = C(52, 36, 30);
                bool rim = x < x0 + 3 * Px || x > x1 - 3 * Px || y < y0 + 3 * Px || y > y1 - 3 * Px;
                if (rim) c = Add(C(84, 58, 44), Noise(u, v, 172, 3));
                float diag = (x - x0) / (x1 - x0) - (y - y0) / (y1 - y0);
                if (!rim && Mathf.Abs(diag) < 0.07f) c = Add(C(88, 60, 44), 4);
                if (y > y1 - Px) c = Add(c, 16); else if (x > x1 - Px) c = Add(c, -16);
                F.Set(u, v, Scale(c, 0.9f));
            });
        }
        Crate(44.9f, WallBase, 46.7f, 2.45f, 1);
        Crate(45.25f, 2.45f, 46.35f, 3.25f, 2);
        Each(45.5f, 1.75f, 46.1f, 2.0f, (u, v, x, y) => { if (((u + v) & 1) == 0) F.Set(u, v, C(132, 124, 104)); });   // stencil

        // cable coils on wall hooks
        void Coil(float cx, float cy, Color32 col, int seed)
        {
            Each(cx - Px, cy + 0.4f, cx + 2 * Px, cy + 0.52f, (u, v, x, y) => F.Set(u, v, SteelLt));
            Each(cx - 0.4f, cy - 0.6f, cx + 0.5f, cy + 0.4f, (u, v, x, y) => { });
            ShadeW(cx - 0.25f, cy - 0.62f, cx + 0.42f, cy + 0.3f, -10);
            for (int k = 0; k < 5; k++)
            {
                float rx = (0.26f + 0.025f * k) * PPU, ry = (0.38f + 0.02f * k) * PPU, ox = (Rand(k, seed, 173) - 0.5f) * 2f;
                for (int a = 0; a < 90; a++)
                {
                    float ang = a / 90f * Mathf.PI * 2f;
                    int x = Mathf.FloorToInt(PX(cx) + ox + Mathf.Cos(ang) * rx), y = Mathf.FloorToInt(PY(cy) - 2 + Mathf.Sin(ang) * ry);
                    F.Set(x, y, Mathf.Sin(ang) > 0.3f ? Add(col, 26) : Mathf.Cos(ang) > 0.4f ? Add(col, -10) : col);
                    F.Set(x + 1, y, Add(col, -6));
                }
            }
        }
        Coil(49.2f, 3.2f, C(40, 38, 46), 1);
        Coil(50.2f, 3.05f, C(132, 72, 40), 2);
        // a cable from the coil snakes off across the floor
        Cable(50.5f, 2.55f, 50.9f, 1.3f, -0.1f, 1.1f, C(132, 72, 40));

        // fluorescent tube fixture on chains (one tube end burnt out)
        float fy = 5.32f, fl = 50.2f, fr = 52.6f;
        foreach (float cx in new[] { fl + 0.3f, fr - 0.3f }) for (int v = VFirst(fy + 0.1f); v < F.H; v++) F.Set(U(cx) + (v % 2), v, SteelDk);
        Each(fl, fy, fr, fy + 0.16f, (u, v, x, y) => F.Set(u, v, y > fy + 0.12f ? SteelLt : y < fy + 0.04f ? SteelDk : Steel));
        Each(fl + 0.08f, fy - 0.1f, fr - 0.08f, fy, (u, v, x, y) =>
        {
            var c = x > fr - 0.45f ? C(86, 90, 92) : C(176, 192, 186);
            if (y < fy - 0.07f) c = Add(c, -26);
            if (x > fr - 0.5f && x < fr - 0.45f) c = C(60, 60, 64);
            F.Set(u, v, c);
        });
        Cable(fr - 0.1f, fy + 0.04f, fr + 0.4f, 4.7f, 0.08f, 0.8f, C(36, 34, 42));
        Each(fr + 0.3f, 4.52f, fr + 0.62f, 4.82f, (u, v, x, y) => F.Set(u, v, x < fr + 0.32f || y > 4.8f ? SteelLt : Steel));   // junction box

        // dead fire-exit sign, hung a little crooked
        float ex = 47.6f, ey = 3.92f; int ew = 32, eh = 13;
        int eu = UFirst(ex - ew / 2f / PPU), ev = VFirst(ey);
        TubeW(ex, ey + eh * Px, ex, ey + eh * Px + 0.16f, 1.2f, SteelLt, Steel, SteelDk);
        for (int j = 0; j < eh; j++) for (int i = 0; i < ew; i++)
        {
            int jj = j + (i < ew / 2 ? 0 : 1);        // one bracket slipped a pixel
            bool frame = i == 0 || i == ew - 1 || j == 0 || j == eh - 1;
            var c = frame ? (j == eh - 1 ? C(112, 114, 118) : C(70, 72, 78)) : Add(C(38, 58, 48), Noise(i, j, 174, 2));
            F.Set(eu + i, ev + jj, c);
        }
        int lx = eu + 4;
        foreach (char ch in "EXIT")
        {
            var g = Mini[ch];
            for (int r = 0; r < 5; r++) for (int i = 0; i < 3; i++)
                if (g[r][i] == '#') F.Set(lx + i, ev + 2 + 4 - r + (lx + i - eu < ew / 2 ? 0 : 1) + 2, C(74, 108, 84));
            lx += 4;
        }
        // arrow (unlit) and a crack across the face
        for (int i = 0; i < 6; i++) F.Set(eu + 21 + i, ev + 6 + 1, C(74, 108, 84));
        F.Set(eu + 25, ev + 8, C(74, 108, 84)); F.Set(eu + 25, ev + 6, C(74, 108, 84));
        for (int i = 0; i < 9; i++) F.Set(eu + 9 + i, ev + 11 - (i * 9 / 9) + (i > 4 ? 1 : 0) - i / 2, C(24, 30, 28));
        Cable(ex + 0.3f, ey, ex + 0.45f, ey - 0.45f, -0.04f, 0.6f, C(36, 34, 42));

        Graffiti();
    }

    // stroke font on a 4x6 grid (shared by graffiti and the neon signs)
    static readonly Dictionary<char, float[][]> Glyphs = new()
    {
        ['A'] = new[] { new float[] { 0, 0, 0, 4, 2, 6, 4, 4, 4, 0 }, new float[] { 0, 2.6f, 4, 2.6f } },
        ['B'] = new[] { new float[] { 0, 0, 0, 6, 3, 6, 4, 5, 4, 4, 3, 3, 0, 3 }, new float[] { 3, 3, 4, 2, 4, 1, 3, 0, 0, 0 } },
        ['R'] = new[] { new float[] { 0, 0, 0, 6, 3, 6, 4, 5, 4, 4, 3, 3, 0, 3 }, new float[] { 2, 3, 4, 0 } },
        ['S'] = new[] { new float[] { 4, 5, 3, 6, 1, 6, 0, 5, 0, 4, 1, 3, 3, 3, 4, 2, 4, 1, 3, 0, 1, 0, 0, 1 } },
        ['U'] = new[] { new float[] { 0, 6, 0, 1, 1, 0, 3, 0, 4, 1, 4, 6 } },
        ['T'] = new[] { new float[] { 0, 6, 4, 6 }, new float[] { 2, 6, 2, 0 } },
        ['E'] = new[] { new float[] { 4, 6, 0, 6, 0, 0, 4, 0 }, new float[] { 0, 3, 3, 3 } },
        ['D'] = new[] { new float[] { 0, 0, 0, 6, 2.5f, 6, 4, 4.5f, 4, 1.5f, 2.5f, 0, 0, 0 } },
        ['O'] = new[] { new float[] { 1, 0, 0, 1, 0, 5, 1, 6, 3, 6, 4, 5, 4, 1, 3, 0, 1, 0 } },
        ['W'] = new[] { new float[] { 0, 6, 0.8f, 0, 2, 3.5f, 3.2f, 0, 4, 6 } },
        ['N'] = new[] { new float[] { 0, 0, 0, 6, 4, 0, 4, 6 } },
    };
    // Calls seg(ax, ay, bx, by) for each stroke of text laid out at origin with the given scale, letter gap and shear.
    static float Text(string s, float ox, float oy, float sc, float gap, float shear, System.Action<float, float, float, float> seg)
    {
        float x = ox;
        foreach (char ch in s)
        {
            foreach (var pl in Glyphs[ch])
                for (int i = 0; i + 3 < pl.Length; i += 2)
                    seg(x + (pl[i] + pl[i + 1] * shear) * sc, oy + pl[i + 1] * sc, x + (pl[i + 2] + pl[i + 3] * shear) * sc, oy + pl[i + 3] * sc);
            x += 4 * sc + gap;
        }
        return x - gap - ox;
    }

    static void Graffiti()
    {
        float ox = PX(52.9f), oy = PY(2.45f);
        var pink = C(160, 66, 118); var dark = C(40, 30, 48); var teal = C(54, 132, 134); var cream = C(150, 138, 110);
        System.Action<float, float, float, float> under = (a, b, c, d) => Stroke(F, a, b, c, d, 2.9f, dark);
        System.Action<float, float, float, float> fill = (a, b, c, d) => Stroke(F, a, b, c, d, 1.6f, pink);
        Text("DOWN", ox, oy, 5.2f, 6f, 0.18f, under);
        Text("DOWN", ox, oy, 5.2f, 6f, 0.18f, fill);
        // drips
        var rng = new System.Random(41);
        for (int k = 0; k < 9; k++)
        {
            int x = (int)(ox + rng.Next(0, 118)), y0 = (int)oy + 1, len = 3 + rng.Next(0, 9);
            if (!(F.Get(x, y0 + 1).r == pink.r)) continue;
            for (int j = 0; j < len; j++) F.Set(x, y0 - j, j == len - 1 ? Add(pink, -20) : pink);
        }
        // teal arrow pointing on toward the exit
        float ay = oy - 12;
        Stroke(F, ox + 10, ay, ox + 104, ay - 2, 2.6f, dark);
        Stroke(F, ox + 104, ay - 2, ox + 94, ay + 6, 2.6f, dark);
        Stroke(F, ox + 104, ay - 2, ox + 95, ay - 10, 2.6f, dark);
        Stroke(F, ox + 10, ay, ox + 104, ay - 2, 1.4f, teal);
        Stroke(F, ox + 104, ay - 2, ox + 94, ay + 6, 1.4f, teal);
        Stroke(F, ox + 104, ay - 2, ox + 95, ay - 10, 1.4f, teal);
        // a cream scribble tag
        float tx = PX(55.6f), ty = PY(4.05f);
        for (int i = 0; i < 26; i++)
        {
            float a = tx + i * 1.4f, b = ty + Mathf.Sin(i * 0.9f) * 4f + (i % 5 == 0 ? 4 : 0);
            float c = tx + (i + 1) * 1.4f, d = ty + Mathf.Sin((i + 1) * 0.9f) * 4f + ((i + 1) % 5 == 0 ? 4 : 0);
            Stroke(F, a, b, c, d, 0.7f, cream);
        }
    }

    // ---------------- Section: the way out ----------------
    static float CrumbleX(int v)
    {
        float y = Y(v);
        return 58.3f + 0.35f * Mathf.Sin(y * 2.3f + 1f) + 0.22f * Mathf.Sin(y * 5.7f) - Mathf.Max(0f, y - 4.6f) * 0.9f
             + (Rand(0, v / 3, 300) - 0.5f) * 0.16f;
    }
    static Color32 StoneTexel(int u, int v)
    {
        float y = Y(v);
        int rel = v - VWall, course = rel / 16, lv = rel % 16;
        Bond(u, course, 40, 10, 43, out int k, out int lu, out int w);
        var s = Add(Stone, (int)(Rand(k, course, 44) * 18) - 9 + Noise(u, v, 45, 3));
        float tint = Rand(k, course, 46);
        if (tint < 0.14f) s = Mix(s, C(58, 64, 54), 0.35f); else if (tint > 0.9f) s = Add(s, -10);
        if (Rand(u, v, 48) < 0.025f) s = Add(s, -12);
        if (lu == 0 || lv == 0) s = Mortar;
        else if (lv == 15) s = Add(s, 11); else if (lv == 1) s = Add(s, -8); else if (lu == w - 1) s = Add(s, -6);
        if (y < WallBase + 0.9f && Rand(u >> 3, v >> 3, 80) * 0.55f + Rand(u >> 2, v >> 2, 81) * 0.45f > 0.68f && Rand(u, v, 50) < 0.55f) s = Mix(s, MossDk, 0.5f);
        return Scale(s, Fade(y));
    }
    static bool InPointed(float dx, float dy, float a, float R, float spring)
    {
        if (dy < 0f) return false;
        if (dy <= spring) return Mathf.Abs(dx) <= a;
        float c1 = dx - (-a + R), c2 = dx - (a - R), e = dy - spring;
        return c1 * c1 + e * e <= R * R && c2 * c2 + e * e <= R * R;
    }
    // ExitDoor opening in door-sprite pixels (x from the left edge, y from the threshold).
    const int DoorW = 58, DoorH = 90; const float DoorA = 29f, DoorR = 40f, DoorSpring = 51f;
    static bool InDoor(float px, float py) => InPointed(px - DoorA, py, DoorA, DoorR, DoorSpring);

    static void WayOut()
    {
        // stonework behind the crumbling club wall
        for (int v = VWall; v < F.H; v++)
        {
            float cx = CrumbleX(v);
            for (int u = UFirst(cx - 0.2f); u < F.W; u++)
            {
                float x = X(u);
                if (x >= cx) F.Set(u, v, StoneTexel(u, v));
                if (x >= cx && x < cx + 4 * Px) F.Shade(u, v, -14);              // shadow of the concrete
                else if (x < cx && x >= cx - 2 * Px) F.Shade(u, v, 14);          // broken concrete edge
            }
        }
        // holes in the concrete revealing stone, and concrete crumbs left on the stone
        foreach (var (hx, hy, rx, ry) in new[] { (56.9f, 4.95f, 0.38f, 0.3f), (56.5f, 2.05f, 0.3f, 0.24f), (57.4f, 3.3f, 0.18f, 0.22f) })
            Each(hx - rx - 0.1f, hy - ry - 0.1f, hx + rx + 0.1f, hy + ry + 0.1f, (u, v, x, y) =>
            {
                float d = Mathf.Pow((x - hx) / rx, 2) + Mathf.Pow((y - hy) / ry, 2) + (Rand(u >> 1, v >> 1, 301) - 0.5f) * 0.5f;
                if (d < 1f) F.Set(u, v, Add(StoneTexel(u, v), d > 0.6f && y > hy ? -16 : 0));
                else if (d < 1.35f && y < hy) F.Shade(u, v, 12);
            });
        // rebar sticking out of the broken edge
        foreach (float ry in new[] { 2.15f, 3.35f, 4.4f, 5.3f })
        {
            int v = VFirst(ry); float cx = CrumbleX(v);
            TubeW(cx - 0.05f, ry, cx + 0.22f + Rand(v, 0, 302) * 0.15f, ry - 0.03f, 0.8f, Rust, Rust, Rust);
            ShadeW(cx, ry - 3 * Px, cx + 0.3f, ry - Px, -10);
        }

        // gothic arch framing the old iron door
        float a = DoorA / PPU, R = DoorR / PPU, spring = DoorSpring / PPU, t = 0.27f;
        Each(DoorX - a - t - 0.12f, WallBase, DoorX + a + t + 0.12f, WallBase + 3.3f, (u, v, x, y) =>
        {
            float dx = x - DoorX, dy = y - WallBase;
            if (InPointed(dx, dy, a, R, spring))
            {
                F.Set(u, v, Mix(C(26, 20, 28), C(18, 14, 20), dy / 2.8f));    // behind the door
                return;
            }
            if (InPointed(dx, dy, a + t, R + t, spring))
            {
                var c = Add(C(90, 74, 78), (int)(Rand(u >> 2, v >> 2, 303) * 10) - 5 + Noise(u, v, 304, 2));
                bool joint;
                if (dy <= spring) joint = (v - VWall) % 11 == 0;
                else
                {
                    float ccx = dx < 0 ? -a + R : a - R;
                    joint = Mathf.Repeat(Mathf.Atan2(dy - spring, Mathf.Abs(dx - ccx)) * (R + t * 0.5f) * PPU, 9f) < 1f;
                }
                if (joint) c = Mortar;
                if (InPointed(dx + Px, dy, a, R, spring) || InPointed(dx - Px, dy, a, R, spring) || InPointed(dx, dy - Px, a, R, spring)) c = Add(c, -18);
                else if (!InPointed(dx - Px, dy, a + t, R + t, spring) || !InPointed(dx, dy + Px, a + t, R + t, spring)) c = Add(c, 12);
                F.Set(u, v, Scale(c, Fade(y)));
            }
            else if (InPointed(dx, dy, a + t + 3 * Px, R + t + 3 * Px, spring + 0.1f) && dy > spring - 0.05f)
                F.Set(u, v, Scale(Add(C(98, 82, 84), dy > spring + 0.2f && !InPointed(dx, dy + Px, a + t + 3 * Px, R + t + 3 * Px, spring + 0.1f) ? 14 : -2), Fade(y)));   // hood mould
        });
        float apex = WallBase + spring + Mathf.Sqrt(R * R - (R - a) * (R - a));
        Skull(F, U(DoorX) - 4, VFirst(apex + t + 0.05f), 0.85f);
        // colonettes either side
        foreach (float side in new[] { -1f, 1f })
        {
            float cx = DoorX + side * (a + t + 0.17f);
            Each(cx - 3 * Px, WallBase, cx + 3 * Px, WallBase + spring + 0.2f, (u, v, x, y) =>
            {
                float s = (x - cx) / (3 * Px);
                var c = Add(C(86, 70, 74), Noise(u, v, 305, 2) + (s < -0.4f ? 12 : s > 0.4f ? -14 : 0));
                if (y > WallBase + spring + 0.05f) c = Add(C(100, 84, 86), (v % 3 == 0 ? -12 : 4) + (s < -0.4f ? 10 : 0));
                if (y < WallBase + 0.15f) c = Add(C(80, 64, 68), (v % 4 == 0 ? -14 : 0));
                F.Set(u, v, Scale(c, Fade(y)));
            });
        }
        // stone threshold on the floor
        Each(DoorX - a - 0.12f, WallBase - 0.26f, DoorX + a + 0.12f, WallBase, (u, v, x, y) =>
        {
            var c = Add(C(84, 70, 74), Noise(u, v, 306, 3));
            if (y > WallBase - 2 * Px) c = Add(c, -16); else if (y < WallBase - 0.26f + 2 * Px) c = Add(c, 14);
            if ((u + 3) % 19 == 0) c = Grout;
            F.Set(u, v, c);
        });

        // the floor boundary: club concrete breaks onto old flagstones, rubble along it
        for (int v = VFront; v < VWall; v++)
        {
            float bx = FloorCrumbleX(Y(v));
            for (int u = UFirst(bx - 3 * Px); u < UFirst(bx); u++) F.Shade(u, v, 12);
            for (int u = UFirst(bx); u < UFirst(bx + 4 * Px); u++) F.Shade(u, v, -12);
        }
        var rng = new System.Random(911);
        for (int k = 0; k < 40; k++)
        {
            float y = Mathf.Lerp(WallBase - 0.1f, -3.5f, (float)System.Math.Pow(rng.NextDouble(), 1.6));
            float x = FloorCrumbleX(y) + (float)(rng.NextDouble() - 0.5) * 1.4f + (y > 0.5f ? -0.6f * (float)rng.NextDouble() : 0);
            float r = 1.2f + (float)rng.NextDouble() * 2.2f;
            bool conc = rng.NextDouble() < 0.6;
            var col = conc ? C(78, 74, 86) : C(84, 68, 72);
            Ell(F, PX(x) + 1, PY(y) - 1, r, r * 0.7f, C(28, 24, 32));
            Ell(F, PX(x), PY(y), r, r * 0.7f, col);
            F.Set(Mathf.FloorToInt(PX(x) - r * 0.4f), Mathf.FloorToInt(PY(y) + r * 0.3f), Add(col, 22));
        }
    }

    // ---------------- Floor features ----------------
    static float Gloss(float x) => x < 15.5f ? 0.55f : x < CorrL ? 1f : x < 58.4f ? 0.15f : 0.25f;

    static void Reflections()
    {
        const float Depth = 1.5f;
        for (int v = VFront; v < VWall; v++)
        {
            float d = WallBase - Y(v);
            if (d > Depth) continue;
            int rv = VWall + (VWall - 1 - v);
            int wob = Mathf.RoundToInt(Mathf.Sin(v * 0.8f) * 0.8f);
            for (int u = 0; u < F.W; u++)
            {
                float g = Gloss(X(u));
                var cur = F.Get(u, v);
                bool grout = cur.r < 23 && cur.g < 21;
                float k = g * 0.5f * Mathf.Pow(1f - d / Depth, 1.4f) * (grout ? 0.3f : 1f);
                if (k < 0.01f) continue;
                var refl = F.Get(Mathf.Clamp(u + wob, 0, F.W - 1), rv);
                F.Px[v * F.W + u] = Mix(cur, Scale(refl, 0.85f), k);
            }
        }
    }

    // Pink/cyan specular streaks: each fixture's colour mirrored straight down in the glossy tiles,
    // plus glints on tile bevels and scattered sparkle across the whole dance floor.
    static void Streaks()
    {
        for (int i = 0; i < Fixtures.Length; i++)
        {
            float fx = Fixtures[i]; var col = i % 2 == 0 ? Pink : Cyan;
            Each(fx - 1.4f, -4.6f, fx + 1.4f, WallBase, (u, v, x, y) =>
            {
                float down = WallBase - y;
                float w = 0.1f + down * 0.035f;
                float lean = (x - fx) - (down * 0.04f * (i - 3));             // fan out a touch with the beams
                float core = Mathf.Exp(-(lean * lean) / (w * w));
                float along = Smooth(0f, 0.5f, down) * (1f - Smooth(2.6f, 5.6f, down));
                float broken = 0.55f + 0.45f * Mathf.Sin(down * 9f + Rand(u >> 1, 0, 320) * 2f) * Rand(v >> 1, u >> 2, 321);
                float s = core * along * broken;
                var cur = F.Get(u, v);
                bool grout = cur.r < 23 && cur.g < 21;
                if (grout) s *= 0.25f;
                // glints along the tile bevels near the streak
                int rel = v - VFront;
                if ((rel % 24 == 23 || rel % 24 == 22) && Mathf.Abs(lean) < 0.9f) s = Mathf.Max(s, 0.45f * along * (1f - Mathf.Abs(lean) / 0.9f));
                float q = Mathf.Floor(s * 4f + Dith(u, v)) / 4f;                 // 4 dithered levels, stays pixel art
                if (q > 0f) F.Px[v * F.W + u] = Mix(cur, col, q * 0.62f);
            });
        }
        // a pool of each colour where the fixtures' beams land
        for (int i = 0; i < Fixtures.Length; i++)
        {
            float px = Fixtures[i] + (i - 3) * 0.35f, py = -1.1f - (i % 3) * 0.5f;
            var col = i % 2 == 0 ? Pink : Cyan;
            Each(px - 1.2f, py - 0.4f, px + 1.2f, py + 0.4f, (u, v, x, y) =>
            {
                float e = Mathf.Pow((x - px) / 1.1f, 2) + Mathf.Pow((y - py) / 0.34f, 2);
                if (e >= 1f) return;
                float q = Mathf.Floor((1f - e) * 0.6f * 3f + Dith(u, v)) / 3f;
                if (q > 0f) F.Blend(u, v, col, q * 0.32f);
            });
        }
        // sparse horizontal glints over the rest of the glossy floors
        for (int v = VFront + 4; v < VWall - 4; v++)
            for (int u = 0; u < U(CorrL); u++)
            {
                if (Rand(u >> 3, v, 322) > 0.004f || (v & 1) == 1) continue;
                var col = X(u) < 30f ^ Rand(u >> 3, v, 323) < 0.3f ? Pink : Cyan;
                float g = Gloss(X(u)) * 0.28f;
                int len = 2 + (int)(Rand(u >> 3, v, 324) * 6);
                if ((u & 7) < len) F.Blend(u, v, col, g);
            }
        // bar area: warm reflections of the backlit shelves
        Each(MirrorL, 0.2f, MirrorR, 1.2f, (u, v, x, y) =>
        {
            if (Rand(u >> 1, 0, 325) < 0.22f && Rand(u >> 1, v >> 1, 326) < 0.6f) F.Blend(u, v, C(176, 132, 96), 0.18f * Smooth(0.2f, 1.3f, y));
        });
    }

    static void Puddle(float cx, float cy, float rx, float ry)
    {
        Each(cx - rx - 0.2f, cy - ry - 0.2f, cx + rx + 0.2f, cy + ry + 0.2f, (u, v, x, y) =>
        {
            float e = Mathf.Pow((x - cx) / rx, 2) + Mathf.Pow((y - cy) / ry, 2) + (Rand(u >> 2, v >> 1, 330) - 0.5f) * 0.4f;
            if (e > 1f) return;
            var c = Mix(C(30, 32, 42), C(38, 40, 52), (y - cy + ry) / (2 * ry));
            if (Mathf.Abs(x - 51.4f) < 0.5f && Rand(u, v >> 1, 331) < 0.8f) c = Mix(c, C(150, 168, 160), 0.45f * (1f - Mathf.Abs(x - 51.4f) / 0.5f));   // the tube reflected
            if (e > 0.82f && y > cy) c = Add(c, 14);
            F.Set(u, v, c);
        });
    }

    static void Cracks()
    {
        var rng = new System.Random(4242);
        for (int n = 0; n < 9; n++)
        {
            float x = 44.6f + (float)rng.NextDouble() * 13.5f, y = -5f + (float)rng.NextDouble() * 6f;
            float ang = (float)(rng.NextDouble() * Mathf.PI);
            for (int s = 0; s < 14; s++)
            {
                ang += (float)(rng.NextDouble() - 0.5) * 0.9f;
                float nx = x + Mathf.Cos(ang) * 0.09f, ny = y + Mathf.Sin(ang) * 0.06f;
                if (ny > WallBase - 0.05f) break;
                TubeW(x, y, nx, ny, 0.55f, C(32, 30, 38), C(32, 30, 38), C(32, 30, 38));
                x = nx; y = ny;
            }
        }
    }

    static void FloorDetails()
    {
        Puddle(51.4f, -1.9f, 1.3f, 0.32f);
        Cracks();
        // floor drain in the corridor
        Each(54.4f, -0.7f, 54.9f, -0.45f, (u, v, x, y) => F.Set(u, v, (u % 2 == 0) ? C(26, 24, 32) : C(70, 68, 78)));
        // gaffer-taped cable run from the booth along the wall
        Each(31.4f, 1.0f, 40.5f, 1.07f, (u, v, x, y) => F.Set(u, v, y > 1.04f ? C(50, 48, 58) : C(28, 26, 34)));
        for (float tx = 32.5f; tx < 40.5f; tx += 1.6f)
            Each(tx, 0.97f, tx + 0.16f, 1.11f, (u, v, x, y) => F.Set(u, v, C(54, 52, 60)));
        // gum, stains and a dropped wristband on the dance floor
        var rng = new System.Random(77);
        for (int k = 0; k < 40; k++)
        {
            float x = 16f + (float)rng.NextDouble() * 28f, y = -5f + (float)rng.NextDouble() * 6f;
            Ell(F, PX(x), PY(y), 1.2f + (float)rng.NextDouble(), 0.8f, C(24, 22, 30));
        }
        Each(24.3f, -2.42f, 24.55f, -2.38f, (u, v, x, y) => F.Set(u, v, C(150, 120, 52)));
    }

    // ---------------- The floor (64 x 12 u) ----------------
    static Canvas PaintFloor()
    {
        F = new Canvas((int)(Len * PPU), 12 * PPU);
        for (int v = 0; v < F.H; v++) for (int u = 0; u < F.W; u++)
            F.Px[v * F.W + u] = v < VFront ? LedgeTexel(u, v) : v < VWall ? FloorTexel(u, v) : WallTexel(u, v);

        Bricks();
        Pilaster(15.5f); Pilaster(CorrL);
        Entrance();
        BackBar();
        AcousticWall();
        Pipes();
        CableRuns();
        Corridor();
        WayOut();
        Truss();

        Reflections();
        Streaks();
        FloorDetails();
        // contact shadow along the base of the wall and the fall-off toward the front ledge
        for (int v = VFront; v < VWall; v++)
        {
            float y = Y(v);
            int d = y > WallBase - 0.3f ? -(int)((y - (WallBase - 0.3f)) / 0.3f * 14f) : 0;
            float f = y < FloorFront + 0.7f ? (FloorFront + 0.7f - y) / 0.7f * 0.4f : 0f;
            for (int u = 0; u < F.W; u++)
            {
                if (d != 0) F.Shade(u, v, d);
                if (f > 0) F.Px[v * F.W + u] = Mix(F.Px[v * F.W + u], C(24, 20, 30), f);
            }
        }
        return F;
    }

    // ---------------- Props (pivot at the ground point) ----------------
    static Canvas Bar()
    {
        var cv = new Canvas(256, 58);
        const int Lip = 38, TopY = 42, Back = 50;
        Color32 chromeLt = C(176, 176, 192), chrome = C(118, 118, 134), chromeDk = C(56, 56, 70);
        for (int y = 0; y <= Back; y++) for (int x = 0; x < 256; x++)
        {
            Color32 c;
            if (y < 4) c = Add(C(42, 42, 52), (y == 3 ? 14 : 0) + Noise(x, y, 400, 2));
            else if (y < Lip)
            {   // raised wood panels
                int lu = x % 32;
                c = Add(Wood, (int)(Rand(x / 32, 0, 401) * 8) - 4 + Noise(x, y, 402, 2));
                if (Rand(x, y >> 2, 403) < 0.12f) c = Add(c, -6);
                bool inner = lu >= 5 && lu <= 26 && y >= 9 && y <= 32;
                if (inner)
                {
                    c = Add(c, 10);
                    if (lu == 5 || y == 32) c = Add(c, 14); else if (lu == 26 || y == 9) c = Add(c, -14);
                }
                if (lu == 0) c = WoodDk;
                if (y >= Lip - 3) c = Add(c, -16);                           // under the counter lip
            }
            else if (y < TopY) c = y == Lip ? chromeDk : y == Lip + 1 ? chrome : y == Lip + 2 ? chromeLt : C(160, 160, 176);
            else if (y < Back)
            {   // polished dark top with long specular glints
                c = Add(C(46, 34, 42), Noise(x, y, 404, 2) + (y - TopY) * -1);
                if (y == TopY + 2 && Rand(x >> 3, 0, 405) < 0.4f) c = Mix(c, Pink, 0.35f);
                if (y == TopY + 5 && Rand(x >> 4, 1, 406) < 0.4f) c = Mix(c, Cyan, 0.3f);
            }
            else c = C(30, 22, 30);
            if (x < 2 && y < Lip) c = Add(c, 12); else if (x > 253 && y < Lip) c = Add(c, -14);
            cv.Set(x, y, c);
        }
        // brass foot rail on brackets
        for (int bx = 14; bx < 256; bx += 46) cv.Rect(bx, 4, bx + 1, 9, C(100, 72, 40));
        Tube(cv, 2, 10, 253, 10, 1.6f, C(196, 160, 96), C(150, 112, 58), C(100, 72, 40));

        // things on the counter (their bases sit on the top surface)
        int gy = TopY + 3;
        void Shadow(int x0, int x1) { for (int x = x0; x <= x1; x++) { cv.Shade(x, gy - 1, -12); cv.Shade(x, gy - 2, -6); } }
        Color32 gl = C(150, 160, 182), glD = C(100, 108, 128);
        void Martini(int x, Color32 drink)
        {
            Shadow(x - 2, x + 2);
            cv.Rect(x - 2, gy, x + 2, gy, glD); cv.Rect(x, gy + 1, x, gy + 5, gl);
            for (int r = 0; r < 4; r++) for (int i = -1 - r; i <= 1 + r; i++)
                cv.Set(x + i, gy + 6 + r, (i == -1 - r || i == 1 + r) ? gl : r < 3 ? drink : gl);
        }
        void Tumbler(int x, Color32 drink)
        {
            Shadow(x - 1, x + 4);
            for (int j = 0; j < 6; j++) for (int i = 0; i < 5; i++)
                cv.Set(x + i, gy + j, i == 0 ? gl : i == 4 ? glD : j < 3 ? drink : j == 5 ? gl : Mix(gl, C(40, 40, 52), 0.6f));
            cv.Set(x + 2, gy + 3, C(200, 210, 220));
        }
        void Pint(int x)
        {
            Shadow(x - 1, x + 6);
            for (int j = 0; j < 11; j++)
            {
                int inset = j < 3 ? 1 : 0;
                for (int i = inset; i < 6 - inset; i++)
                    cv.Set(x + i, gy + j, i == inset ? gl : j >= 9 ? C(206, 196, 168) : i == 5 - inset ? C(128, 86, 30) : C(168, 116, 40));
            }
        }
        void Wine(int x)
        {
            Shadow(x - 2, x + 2);
            cv.Rect(x - 2, gy, x + 2, gy, glD); cv.Rect(x, gy + 1, x, gy + 3, gl);
            Ell(cv, x + 0.5f, gy + 6.5f, 2.6f, 3.2f, gl);
            Ell(cv, x + 0.5f, gy + 5.6f, 1.8f, 1.8f, C(120, 30, 52));
        }
        Martini(34, C(176, 70, 116)); Tumbler(52, C(150, 96, 40)); Tumbler(60, C(60, 44, 34));
        Martini(92, C(70, 160, 170)); Pint(112); Wine(212); Pint(226); Tumbler(236, C(150, 96, 40));
        // bottle and ice bucket
        Shadow(16, 22); Bottle(cv, 16, gy, 0, 1, 5);
        Shadow(70, 80);
        for (int j = 0; j < 8; j++) for (int i = 0; i < 10; i++) cv.Set(70 + i, gy + j, i < 2 ? chromeLt : i > 7 ? chromeDk : j == 7 ? chromeLt : chrome);
        for (int i = 1; i < 9; i++) cv.Set(70 + i, gy + 8, i % 2 == 0 ? C(190, 206, 216) : C(150, 170, 184));
        Bottle(cv, 72, gy + 6, 2, 1, 9);
        // beer tap tower: drip tray, column, crossbar, three handles
        for (int x = 142; x <= 178; x++) { cv.Set(x, gy - 1, chromeDk); cv.Set(x, gy, x % 2 == 0 ? chrome : chromeDk); }
        for (int y = gy; y <= gy + 6; y++) for (int x = 157; x <= 163; x++) cv.Set(x, y, x == 157 ? chromeLt : x == 163 ? chromeDk : chrome);
        Tube(cv, 144, gy + 7.5f, 176, gy + 7.5f, 1.9f, chromeLt, chrome, chromeDk);
        int hi = 0;
        foreach (int hx in new[] { 148, 160, 172 })
        {
            cv.Rect(hx, gy + 3, hx + 1, gy + 5, chromeDk);
            var hc = hi == 0 ? C(140, 40, 48) : hi == 1 ? C(40, 38, 48) : C(168, 120, 48);
            for (int y = gy + 9; y <= gy + 12; y++) for (int x = hx - 1; x <= hx + 2; x++) cv.Set(x, y, x == hx - 1 ? Add(hc, 30) : hc);
            hi++;
        }
        cv.OutlineEdges();
        return cv;
    }

    static Canvas BarStool()
    {
        var cv = new Canvas(20, 36);
        Color32 cl = C(170, 172, 186), cm = C(112, 114, 128), cd = C(56, 56, 70);
        Ell(cv, 10, 2f, 7.5f, 2.2f, cd); Ell(cv, 10, 2.6f, 6.5f, 1.6f, cm);
        for (int y = 3; y < 27; y++) { cv.Set(9, y, cl); cv.Set(10, y, cd); }
        for (int a = 0; a < 40; a++)
        {
            float ang = Mathf.PI + a / 40f * Mathf.PI;      // front arc of the foot ring
            cv.Set(Mathf.FloorToInt(10 + Mathf.Cos(ang) * 6.2f), Mathf.FloorToInt(12.5f + Mathf.Sin(ang) * 1.6f), a < 20 ? cl : cm);
        }
        cv.Set(4, 12, cm); cv.Set(15, 12, cd);
        cv.Rect(6, 25, 13, 27, cd);
        for (int y = 27; y <= 31; y++) for (int x = 1; x <= 18; x++) cv.Set(x, y, Add(C(94, 38, 56), x < 4 ? 14 : x > 15 ? -16 : 0));
        Ell(cv, 9.9f, 32.2f, 9f, 2.6f, C(124, 54, 74));
        Ell(cv, 8.5f, 33f, 4f, 1f, C(150, 74, 96));
        cv.OutlineEdges();
        return cv;
    }

    static Canvas SpeakerStack()
    {
        var cv = new Canvas(52, 96);
        Color32 box = C(38, 36, 46), corner = C(96, 96, 108), grill = C(30, 28, 38);
        void Cab(int y0, int y1)
        {
            for (int y = y0; y <= y1; y++) for (int x = 0; x < 52; x++)
            {
                var c = Add(box, Noise(x, y, 410, 2));
                if (x < 2 || y == y1 || y == y1 - 1) c = Add(c, 14); else if (x > 49 || y == y0) c = Add(c, -10);
                bool face = x >= 4 && x <= 47 && y >= y0 + 4 && y <= y1 - 4;
                if (face) c = ((x + y) & 1) == 0 ? grill : Add(grill, 8);
                cv.Set(x, y, c);
            }
            foreach (int cx in new[] { 0, 47 }) foreach (int cy in new[] { y0, y1 - 4 })
                    for (int j = 0; j < 5; j++) for (int i = 0; i < 5; i++) cv.Set(cx + i, cy + j, i + j == 4 ? Add(corner, 20) : corner);
        }
        void Driver(float cx, float cy, float r)
        {
            Ell(cv, cx, cy, r, r, C(56, 54, 66));
            Ell(cv, cx, cy, r - 1.5f, r - 1.5f, C(22, 20, 28));
            Ell(cv, cx, cy, r - 3f, r - 3f, C(34, 32, 42));
            Ell(cv, cx - r * 0.15f, cy + r * 0.15f, r * 0.32f, r * 0.32f, C(70, 68, 80));
            for (int a = 0; a < 30; a++)
            {
                float ang = 0.5f + a / 30f * 1.6f;
                cv.Set(Mathf.FloorToInt(cx + Mathf.Cos(ang) * (r - 0.7f)), Mathf.FloorToInt(cy + Mathf.Sin(ang) * (r - 0.7f)), C(92, 90, 104));
            }
        }
        Cab(0, 46);
        Driver(26, 23, 17);
        cv.Rect(2, 0, 6, 1, C(24, 22, 30)); cv.Rect(45, 0, 49, 1, C(24, 22, 30));
        Cab(47, 95);
        Driver(15, 63, 8.5f); Driver(37, 63, 8.5f);
        // horn
        for (int y = 76; y <= 90; y++) for (int x = 8; x <= 43; x++)
        {
            float tx = Mathf.Abs(x - 25.5f) / 17.5f, ty = Mathf.Abs(y - 83f) / 7f;
            float t = Mathf.Max(tx, ty);
            var c = Mix(C(20, 18, 26), C(70, 68, 82), t);
            if (t > 0.92f) c = y > 83 ? C(96, 94, 108) : C(50, 48, 60);
            cv.Set(x, y, c);
        }
        cv.Rect(22, 50, 29, 51, C(120, 116, 104));   // badge
        cv.OutlineEdges();
        return cv;
    }

    static Canvas DJBooth()
    {
        var cv = new Canvas(128, 70);
        const int FrontTop = 40, TopEnd = 48;
        Color32 trim = C(150, 152, 164), trimDk = C(84, 86, 98);
        for (int y = 0; y < TopEnd; y++) for (int x = 0; x < 128; x++)
        {
            Color32 c;
            if (y < 6)
            {   // diamond-plate kick
                c = Add(C(64, 64, 76), Noise(x, y, 420, 2));
                if ((x + y * 2) % 6 == 0 && y % 3 == 1) c = Add(c, 22);
            }
            else if (y < FrontTop)
            {
                c = Add(C(46, 42, 56), Noise(x, y, 421, 2));
                bool slot = x >= 14 && x <= 113 && y >= 18 && y <= 28;      // perforated front
                if (slot) c = ((x + y) % 3 == 0) ? C(26, 24, 34) : C(58, 56, 70);
                if (slot && (y == 28 || x == 14)) c = C(24, 22, 30);
                if (x % 42 == 0 && y > 8 && y < FrontTop - 2) c = trimDk;
            }
            else c = Add(C(34, 32, 42), (y - FrontTop) * -1 + Noise(x, y, 422, 1));
            if (y == FrontTop - 1 || y == FrontTop - 2 || y == 6) c = y == FrontTop - 1 ? trim : trimDk;
            if (x < 2) c = Add(c, 16); else if (x > 125) c = Add(c, -12);
            cv.Set(x, y, c);
        }
        // rivets along the trims, stickers
        for (int x = 4; x < 124; x += 8) { cv.Set(x, 8, trim); cv.Set(x, FrontTop - 4, trim); }
        cv.Rect(100, 10, 108, 14, C(150, 60, 100)); cv.Rect(18, 9, 30, 13, C(60, 130, 140)); cv.Rect(20, 11, 28, 11, C(30, 60, 70));
        // cables dangling over the front edge
        Stroke(cv, 6, FrontTop, 9, 22, 0.9f, C(24, 22, 30));
        Stroke(cv, 9, 22, 7, 6, 0.9f, C(24, 22, 30));
        Stroke(cv, 120, FrontTop, 118, 26, 0.9f, C(60, 30, 40));

        // decks
        void Deck(int x0)
        {
            for (int y = FrontTop; y <= FrontTop + 5; y++) for (int x = x0; x < x0 + 30; x++)
                cv.Set(x, y, y == FrontTop + 5 ? C(90, 92, 104) : Add(C(56, 56, 68), x == x0 ? 14 : 0));
            for (int x = x0 + 3; x < x0 + 27; x += 4) cv.Set(x, FrontTop + 2, (x / 4) % 3 == 0 ? C(220, 120, 60) : C(90, 200, 210));
            Ell(cv, x0 + 15, FrontTop + 9.5f, 13, 4.8f, C(60, 60, 72));
            Ell(cv, x0 + 15, FrontTop + 9.8f, 11.5f, 4f, C(150, 152, 166));
            Ell(cv, x0 + 15, FrontTop + 10f, 10f, 3.4f, C(28, 26, 34));
            Ell(cv, x0 + 15, FrontTop + 10f, 2.5f, 1f, C(170, 70, 110));
            Stroke(cv, x0 + 27, FrontTop + 13, x0 + 21, FrontTop + 9, 0.7f, C(170, 172, 186));
        }
        Deck(8); Deck(90);
        // mixer
        for (int y = FrontTop; y <= FrontTop + 12; y++) for (int x = 46; x <= 81; x++)
        {
            var c = y > FrontTop + 6 ? C(48, 48, 60) : C(62, 62, 76);
            if (y == FrontTop + 6) c = C(96, 98, 112);
            if (y > FrontTop + 6 && (x - 48) % 5 == 0 && (y - FrontTop) % 2 == 0) c = C(150, 150, 164);    // knobs
            if (y <= FrontTop + 5 && (x - 50) % 7 == 0 && y >= FrontTop + 1) c = C(26, 24, 32);           // fader slots
            if (y == FrontTop + 3 && (x - 50) % 7 == 0) c = C(200, 200, 210);
            if (x == 46) c = Add(c, 16); else if (x == 81) c = Add(c, -16);
            cv.Set(x, y, c);
        }
        // laptop on a stand, its screen spilling cyan onto the gear
        cv.Rect(58, FrontTop + 13, 69, FrontTop + 14, C(90, 92, 104));
        for (int y = FrontTop + 15; y <= FrontTop + 28; y++) for (int x = 52; x <= 75; x++)
        {
            var c = Add(C(74, 76, 90), Noise(x, y, 423, 1));
            if (x == 52 || y == FrontTop + 28) c = C(116, 118, 132);
            cv.Set(x, y, c);
        }
        Ell(cv, 64, FrontTop + 22, 2, 2, C(150, 152, 166));
        for (int x = 51; x <= 76; x++) cv.Set(x, FrontTop + 29, C(110, 210, 226));
        for (int y = FrontTop + 15; y <= FrontTop + 29; y++) { cv.Set(51, y, C(90, 180, 200)); cv.Set(76, y, C(90, 180, 200)); }
        for (int x = 46; x <= 81; x++) { cv.Blend(x, FrontTop + 12, C(110, 210, 226), 0.5f); cv.Blend(x, FrontTop + 11, C(110, 210, 226), 0.25f); }
        // headphones on the right deck
        for (int a = 0; a < 20; a++)
        {
            float ang = a / 19f * Mathf.PI;
            cv.Set(Mathf.FloorToInt(108 + Mathf.Cos(ang) * 6), Mathf.FloorToInt(FrontTop + 17 + Mathf.Sin(ang) * 5), C(40, 38, 48));
        }
        Ell(cv, 102.5f, FrontTop + 16, 2, 2.5f, C(40, 38, 48)); Ell(cv, 113.5f, FrontTop + 16, 2, 2.5f, C(40, 38, 48));
        cv.OutlineEdges();
        // keep the glow edge bright after outlining
        for (int x = 52; x <= 75; x++) cv.Set(x, FrontTop + 29, C(110, 210, 226));
        return cv;
    }

    static Canvas CrateStack()
    {
        var cv = new Canvas(52, 52);
        // flight case
        for (int y = 0; y < 28; y++) for (int x = 0; x < 52; x++)
        {
            var c = Add(C(42, 40, 50), Noise(x, y, 430, 2));
            bool edge = x < 3 || x > 48 || y < 3 || y > 24 || (y >= 13 && y <= 14);
            if (edge) c = y == 27 || x < 1 ? C(150, 152, 164) : C(104, 106, 118);
            cv.Set(x, y, c);
        }
        foreach (int cx in new[] { 0, 47 }) foreach (int cy in new[] { 0, 23 })
                Ell(cv, cx + 2.5f, cy + 2.5f, 2.6f, 2.6f, C(140, 142, 154));
        cv.Rect(14, 15, 19, 18, C(160, 160, 170)); cv.Rect(32, 15, 37, 18, C(160, 160, 170));
        cv.Rect(15, 16, 18, 17, C(70, 70, 82)); cv.Rect(33, 16, 36, 17, C(70, 70, 82));
        for (int x = 8; x < 44; x += 2) if (Rand(x, 0, 431) < 0.7f) cv.Set(x, 7, C(130, 124, 104));   // stencilled lettering
        for (int x = 8; x < 30; x += 2) cv.Set(x + 1, 9, C(130, 124, 104));
        // wooden crate on top
        for (int y = 28; y < 52; y++) for (int x = 3; x < 35; x++)
        {
            int ly = y - 28;
            var c = Add(C(104, 72, 52), (int)(Rand(ly / 6, 0, 432) * 10) - 5 + Noise(x, y, 433, 3));
            if (ly % 6 == 0) c = C(56, 38, 32);
            bool rim = x < 6 || x > 31 || ly < 3 || ly > 20;
            if (rim) c = Add(C(90, 62, 46), Noise(x, y, 434, 2));
            float d = (x - 6) / 25f - (ly - 3) / 17f;
            if (!rim && Mathf.Abs(d) < 0.08f) c = C(96, 66, 48);
            if (x == 3 || ly == 23) c = Add(c, 16); else if (x == 34) c = Add(c, -16);
            cv.Set(x, y, c);
        }
        // small cardboard box
        for (int y = 28; y < 40; y++) for (int x = 36; x < 50; x++)
        {
            var c = Add(C(122, 94, 66), Noise(x, y, 435, 2));
            if (y == 39 || x == 36) c = Add(c, 14); else if (x == 49) c = Add(c, -14);
            if (x == 42 || x == 43) c = C(150, 140, 110);
            cv.Set(x, y, c);
        }
        cv.OutlineEdges();
        return cv;
    }

    static Canvas SteelColumn()
    {
        var cv = new Canvas(22, 160);
        Color32 paint = C(62, 66, 82);
        for (int y = 0; y < 160; y++) for (int x = 0; x < 22; x++)
        {
            Color32 c;
            if (y < 6)
            {   // base plate
                c = Add(C(70, 72, 84), Noise(x, y, 440, 2));
                if (y == 5) c = Add(c, 18); else if (y == 0) c = Add(c, -16);
                if ((x == 2 || x == 19) && y == 3) c = C(150, 150, 160);
            }
            else if (y >= 154)
            {
                c = Add(C(72, 74, 88), y == 159 ? 18 : y == 154 ? -16 : 0);
            }
            else
            {
                if (x < 2 || x > 19) { if (y < 8 || y > 152) continue; c = Scale(paint, 0.65f); }   // flange edges
                else c = Add(paint, Noise(x, y, 441, 2) + (x < 4 ? 14 : x > 17 ? -12 : 0));
                if ((x == 5 || x == 16) && y % 9 == 4) c = C(132, 134, 148);      // rivet heads
                if ((x == 5 || x == 16) && y % 9 == 3) c = Add(paint, -18);
                if (Rand(x, y >> 2, 442) < 0.05f) c = Mix(c, Rust, 0.7f);           // chipped paint
                if (Rand(x >> 1, 0, 443) < 0.25f && y < 60 && Rand(x, y, 444) < 0.5f && y > 20) c = Mix(c, Rust, 0.3f);
                if (y >= 14 && y <= 24) c = ((x + y) / 4) % 2 == 0 ? Hazard : HazardDk;   // hazard wrap
            }
            cv.Set(x, y, c);
        }
        cv.OutlineEdges();
        return cv;
    }

    static Canvas ExitDoor(bool open)
    {
        var cv = new Canvas(DoorW, DoorH);
        for (int y = 0; y < DoorH; y++) for (int x = 0; x < DoorW; x++)
        {
            if (!InDoor(x + 0.5f, y + 0.5f)) continue;
            Color32 c;
            if (!open)
            {
                int plate = x < 29 ? 0 : 1;
                c = Add(C(56, 50, 60), (int)(Rand(plate, y >> 3, 450) * 6) - 3 + Noise(x, y, 451, 3));
                if (x == 28 || x == 29) c = C(30, 26, 34);                        // seam between leaves
                if (Rand(x >> 1, y >> 3, 452) < 0.08f) c = Mix(c, Rust, 0.5f);
                if (Rand(x, 0, 453) < 0.15f && y < 60 && Rand(x, y >> 1, 454) < 0.6f) c = Mix(c, Rust, 0.25f);   // rust runs
                foreach (int by in new[] { 12, 38, 64 })
                {   // strap hinges/bands
                    if (y >= by && y <= by + 4)
                    {
                        c = y == by + 4 ? IronLt : y == by ? IronDk : Iron;
                        if ((x % 6 == 3) && y == by + 2) c = C(140, 132, 140);
                    }
                }
                if (x < 2 || y < 2) c = Add(c, -10);
            }
            else
            {   // dark stone steps going down, side walls closing in, a faint warm glow far below
                float depth = y / (float)DoorH;
                int step = (int)(Mathf.Pow(depth, 0.75f) * 9f);
                float inStep = Mathf.Pow(depth, 0.75f) * 9f - step;
                var stone = Scale(C(84, 68, 72), Mathf.Lerp(0.95f, 0.22f, depth));
                c = inStep < 0.55f ? stone : Scale(stone, 0.6f);                      // tread / riser
                if (inStep < 0.08f) c = Add(c, 10);
                c = Add(c, Noise(x, y, 455, 2));
                float wall = Mathf.Lerp(3f, 16f, depth);
                if (x < wall || x > DoorW - wall)
                {
                    c = Scale(Add(Stone, Noise(x, y, 456, 3)), Mathf.Lerp(0.8f, 0.25f, depth));
                    if (((y + (x < 29 ? 0 : 3)) % 8) == 0) c = Scale(Mortar, Mathf.Lerp(1f, 0.4f, depth));
                }
                if (depth > 0.55f) c = Mix(c, C(78, 40, 26), 0.18f * Smooth(0.55f, 0.85f, depth) * (1f - Mathf.Abs(x - 29) / 29f));
                if (depth > 0.8f) c = Mix(c, C(14, 10, 16), Smooth(0.8f, 1f, depth));
                // the door leaf, swung in against the left jamb
                float leafW = 11f - depth * 3f;
                if (x < leafW && y < 78)
                {
                    c = Add(C(46, 40, 50), Noise(x, y, 457, 3) + (x > leafW - 2 ? 16 : 0));
                    foreach (int by in new[] { 12, 38, 64 }) if (y >= by + 2 && y <= by + 5) c = Iron;
                }
            }
            cv.Set(x, y, c);
        }
        if (!open)
        {   // ring pull, lock plate, studs
            for (int a = 0; a < 28; a++)
            {
                float ang = a / 28f * Mathf.PI * 2f;
                cv.Set(Mathf.FloorToInt(40 + Mathf.Cos(ang) * 4f), Mathf.FloorToInt(46 + Mathf.Sin(ang) * 4.5f), ang < Mathf.PI ? IronLt : IronDk);
            }
            cv.Rect(38, 50, 42, 54, IronDk); cv.Rect(39, 51, 41, 53, Iron); cv.Set(40, 52, C(14, 10, 16));
            cv.Rect(17, 46, 20, 54, IronDk); cv.Set(18, 50, C(14, 10, 16)); cv.Set(18, 49, C(14, 10, 16));
            for (int y = 22; y < 80; y += 8) for (int x = 6; x < 54; x += 8)
                if (InDoor(x + 0.5f, y + 4.5f) && (y < 34 || y > 44 || x < 12)) { cv.Set(x, y, IronLt); cv.Set(x + 1, y - 1, IronDk); }
        }
        cv.OutlineEdges();
        return cv;
    }

    // ---------------- Dancers (pure silhouettes) ----------------
    const int DW = 30, DH = 56;
    // Draws one person; s scales around the feet; positions are canvas pixels.
    static void Person(Canvas cv, float cx, float s, float bob, float lean, Vector2 eL, Vector2 hL, Vector2 eR, Vector2 hR, int hair, bool skirt, bool phone = false)
    {
        var col = Silhouette;
        float Yp(float y) => y * s;
        float hip = Yp(23) - bob, sh = Yp(37) - bob;
        float hx = cx + lean * 1.3f, hy = Yp(44.5f) - bob;
        // legs
        foreach (float side in new[] { -1f, 1f })
        {
            float kx = cx + side * (2.4f + bob * 0.8f) * s, ky = Yp(12.5f) - bob * 0.5f;
            Stroke(cv, cx + side * 2.2f * s, hip, kx, ky, 2.3f * s, col);
            Stroke(cv, kx, ky, cx + side * 3f * s, Yp(2.5f), 2.0f * s, col);
            Ell(cv, cx + side * 3.6f * s, Yp(1.4f), 2.6f * s, 1.4f, col);
        }
        if (skirt) Poly(cv, col, V2(cx - 4.2f * s, hip + 4), V2(cx + 4.2f * s, hip + 4), V2(cx + 6.8f * s, Yp(12f)), V2(cx - 6.8f * s, Yp(12f)));
        // torso
        Ell(cv, cx, hip, 4.2f * s, 2.6f, col);
        Poly(cv, col, V2(cx - 3.8f * s, hip), V2(cx + 3.8f * s, hip), V2(cx + 5.6f * s + lean, sh), V2(cx - 5.6f * s + lean, sh));
        Stroke(cv, cx - 4.6f * s + lean, sh - 0.5f, cx + 4.6f * s + lean, sh - 0.5f, 1.7f * s, col);
        Stroke(cv, cx + lean * 1.1f, sh, hx, hy - 3f, 1.5f * s, col);
        // head and hair
        Ell(cv, hx, hy, 3.4f * s, 4.1f * s, col);
        switch (hair)
        {
            case 1: Stroke(cv, hx + 2.6f * s, hy + 1.5f, hx + 5f * s, hy - 4.5f, 1.4f, col); break;                 // ponytail
            case 2: Stroke(cv, hx, hy + 2.8f * s, hx + 6f * s, hy + 2.3f * s, 0.9f, col); Ell(cv, hx, hy + 1.8f, 3.8f * s, 2.8f, col); break;   // cap
            case 3: Poly(cv, col, V2(hx - 4.2f * s, hy + 2), V2(hx + 4.2f * s, hy + 2), V2(hx + 4.6f * s, hy - 7f * s), V2(hx - 4.6f * s, hy - 7f * s)); break;   // long hair
            case 4: Ell(cv, hx - 0.5f, hy + 4.8f * s, 2.2f, 2.1f, col); break;                                         // bun
            case 5: Ell(cv, hx, hy + 0.8f, 4.8f * s, 4.8f * s, col); break;                                             // big curls
        }
        // arms
        var sL = V2(cx - 5f * s + lean, sh - 1f); var sR = V2(cx + 5f * s + lean, sh - 1f);
        Stroke(cv, sL.x, sL.y, eL.x, eL.y, 1.8f * s, col); Stroke(cv, eL.x, eL.y, hL.x, hL.y, 1.5f * s, col); Ell(cv, hL.x, hL.y, 1.8f * s, 1.8f * s, col);
        Stroke(cv, sR.x, sR.y, eR.x, eR.y, 1.8f * s, col); Stroke(cv, eR.x, eR.y, hR.x, hR.y, 1.5f * s, col); Ell(cv, hR.x, hR.y, 1.8f * s, 1.8f * s, col);
        if (phone) cv.Rect(Mathf.FloorToInt(hR.x - 1.5f), Mathf.FloorToInt(hR.y), Mathf.FloorToInt(hR.x + 1.5f), Mathf.FloorToInt(hR.y + 5f), col);
    }
    static Canvas Dancer(int kind, int frame)
    {
        var cv = new Canvas(DW, DH);
        float c = 15f, b = frame;   // frame b bobs down a pixel
        switch (kind)
        {
            case 0:   // both hands up
                if (frame == 0) Person(cv, c, 1f, 0, 0, V2(c - 8, 44), V2(c - 7, 53), V2(c + 8, 45), V2(c + 7, 54), 0, false);
                else Person(cv, c, 1f, 1, 0.8f, V2(c - 9, 42), V2(c - 10, 50), V2(c + 8, 46), V2(c + 4, 53), 0, false);
                break;
            case 1:   // phone up, filming the DJ
                if (frame == 0) Person(cv, c, 1f, 0, -0.5f, V2(c - 7, 28), V2(c - 4, 24), V2(c + 8, 42), V2(c + 6, 48), 4, false, true);
                else Person(cv, c, 1f, 1, 0.5f, V2(c - 7, 27), V2(c - 3, 24), V2(c + 8, 41), V2(c + 7, 47), 4, false, true);
                break;
            case 2:   // swaying couple, arms around each other
            {
                float l = frame == 0 ? 1f : -1f;
                Person(cv, 9.5f, 0.94f, b, 0.8f + l, V2(5, 26), V2(6, 22), V2(14, 32), V2(18.5f, 30), 0, false);
                Person(cv, 20.5f, 0.88f, b, -0.8f + l, V2(16, 33), V2(12, 35), V2(25, 27), V2(24, 22), 3, true);
                break;
            }
            case 3:   // fist pump
                if (frame == 0) Person(cv, c, 1f, 0, 0.5f, V2(c - 7, 28), V2(c - 6, 23), V2(c + 6.5f, 45), V2(c + 5.5f, 53), 1, false);
                else Person(cv, c, 1f, 1, -0.5f, V2(c - 7, 27), V2(c - 5, 22), V2(c + 9, 40), V2(c + 8, 46), 1, false);
                break;
            case 4:   // cap, arms bent at the chest, hips swaying
            {
                float l = frame == 0 ? 1.5f : -1.5f;
                Person(cv, c + l * 0.4f, 1f, b, l, V2(c - 6 + l, 29), V2(c - 2 + l, 34), V2(c + 6 + l, 29), V2(c + 3 + l, 35), 2, false);
                break;
            }
            default:  // long hair, arms swinging out
                if (frame == 0) Person(cv, c, 0.96f, 0, 0, V2(c - 8, 36), V2(c - 12, 39), V2(c + 8, 35), V2(c + 12, 37), 3, true);
                else Person(cv, c, 0.96f, 1, 0.6f, V2(c - 8, 39), V2(c - 11, 45), V2(c + 9, 31), V2(c + 12, 30), 3, true);
                break;
        }
        return cv;
    }

    // ---------------- Neon (for unlit rendering) ----------------
    // Tube core near white, coloured tube, and a dithered halo whose alpha falls off over ~6 px.
    static Canvas Neon(int w, int h, List<(Vector2 a, Vector2 b, Color32 col)> segs)
    {
        var cv = new Canvas(w, h);
        const float Core = 0.75f, TubeR = 1.7f, Halo = 7.5f;
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
        {
            float best = float.MaxValue; Color32 col = Pink;
            foreach (var s in segs)
            {
                float d = SegDist(x + 0.5f, y + 0.5f, s.a.x, s.a.y, s.b.x, s.b.y, out _, Vector2.up);
                if (d < best) { best = d; col = s.col; }
            }
            if (best <= Core) cv.Set(x, y, Mix(col, C(255, 255, 255), 0.72f));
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
    static void Poly(List<(Vector2, Vector2, Color32)> segs, Color32 col, params Vector2[] p)
    {
        for (int i = 0; i + 1 < p.Length; i++) segs.Add((p[i], p[i + 1], col));
    }
    static Canvas NeonBar()
    {
        var segs = new List<(Vector2, Vector2, Color32)>();
        var pink = C(255, 72, 176); var cyan = C(70, 228, 255);
        float ox = 9, oy = 9, s = 3.5f;
        // cocktail glass + olive
        Poly(segs, cyan, V2(ox, oy + 21), V2(ox + 20, oy + 21), V2(ox + 10, oy + 9), V2(ox, oy + 21));
        Poly(segs, cyan, V2(ox + 10, oy + 9), V2(ox + 10, oy + 1));
        Poly(segs, cyan, V2(ox + 4, oy), V2(ox + 16, oy));
        Poly(segs, pink, V2(ox + 9, oy + 16), V2(ox + 17, oy + 25));
        var olive = new List<Vector2>();
        for (int k = 0; k <= 8; k++) olive.Add(V2(ox + 13 + Mathf.Cos(k / 8f * Mathf.PI * 2) * 2.2f, oy + 18.5f + Mathf.Sin(k / 8f * Mathf.PI * 2) * 2.2f));
        Poly(segs, pink, olive.ToArray());
        Text("BAR", ox + 31, oy, s, 6, 0, (a, b, c, d) => segs.Add((V2(a, b), V2(c, d), pink)));
        return Neon(108, 40, segs);
    }
    static Canvas NeonClub()
    {
        var segs = new List<(Vector2, Vector2, Color32)>();
        var cyan = C(64, 222, 255); var pink = C(255, 62, 166);
        float ox = 9, oy = 15, s = 3.5f;
        float w = Text("SUBTERRA", ox, oy, s, 6, 0.12f, (a, b, c, d) => segs.Add((V2(a, b), V2(c, d), cyan)));
        // underline that dives down into an arrow: the way is down
        float uy = oy - 6;
        Poly(segs, pink, V2(ox, uy), V2(ox + w - 12, uy), V2(ox + w - 6, uy - 5));
        Poly(segs, pink, V2(ox + w - 10, uy - 5), V2(ox + w - 6, uy - 5), V2(ox + w - 6, uy - 1));
        return Neon(Mathf.CeilToInt(ox * 2 + w + 3), 48, segs);
    }

    // ---------------- Assets ----------------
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

    static readonly Vector2 BottomCentre = new(0.5f, 0f), Centre = new(0.5f, 0.5f);
    static List<(string name, Canvas cv, Vector2 pivot)> AllSprites()
    {
        var list = new List<(string, Canvas, Vector2)>
        {
            ("BasementFloor", PaintFloor(), Vector2.zero),
            ("Bar", Bar(), BottomCentre), ("BarStool", BarStool(), BottomCentre), ("SpeakerStack", SpeakerStack(), BottomCentre),
            ("DJBooth", DJBooth(), BottomCentre), ("CrateStack", CrateStack(), BottomCentre), ("SteelColumn", SteelColumn(), BottomCentre),
            ("ExitDoor_Closed", ExitDoor(false), BottomCentre), ("ExitDoor_Open", ExitDoor(true), BottomCentre),
            ("NeonSign_Bar", NeonBar(), Centre), ("NeonSign_Club", NeonClub(), Centre),
        };
        for (int k = 0; k < 6; k++) for (int f = 0; f < 2; f++) list.Add(($"Dancer_{k}_{(f == 0 ? 'a' : 'b')}", Dancer(k, f), BottomCentre));
        F = null;
        return list;
    }

    public static string BuildAssets()
    {
        Directory.CreateDirectory(Dir);
        var log = new System.Text.StringBuilder();
        foreach (var (name, cv, pivot) in AllSprites())
        {
            // SpriteCook art (AgentScripts/BasementPropArt.cs) owns this sprite now: don't paint over it.
            if (File.Exists($"SpriteBackups/BasementProps/src/{name}.png")) { log.Append($"{name}: kept (SpriteCook art, BasementPropArt)\n"); continue; }
            log.Append(Write(name, cv, pivot));
        }
        AssetDatabase.SaveAssets();
        log.Append($"wall base (first wall texel row) y = {WallBase}; stair walk line ({StairTop.x}, {StairTop.y}) -> ({StairBot.x}, {StairBot.y}), tread tops at x centre:");
        for (int i = 0; i < Steps; i++) log.Append($" ({StairTop.x + (i + 0.5f) * StepW:0.###}, {TreadTop(i):0.###})");
        log.Append($"\nfixture lenses at y {FixtureY}: x {string.Join(", ", Fixtures)} (pink at 18/26/34/42, cyan at 22/30/38)\n");
        return log.ToString();
    }

    // ---------------- Preview (not an asset: writes PNGs to outDir) ----------------
    // Where the props go to match the floor art (world position of each pivot).
    public static readonly (string name, Vector2 pos)[] Placement =
    {
        ("Bar", new(BarCx, BarFrontY)),
        ("BarStool", new(8.6f, 0.45f)), ("BarStool", new(10.2f, 0.45f)), ("BarStool", new(11.8f, 0.45f)), ("BarStool", new(13.4f, 0.45f)),
        ("SpeakerStack", new(27.15f, 1.3f)), ("SpeakerStack", new(32.85f, 1.3f)), ("DJBooth", new(DJX, 1.3f)),
        ("SteelColumn", new(16.3f, 1.2f)), ("SteelColumn", new(43.7f, 1.2f)),
        ("CrateStack", new(48.6f, 1.05f)), ("CrateStack", new(57.3f, 0.85f)),
        ("ExitDoor_Closed", new(DoorX, WallBase)),
        ("NeonSign_Bar", new(BarCx, 5.45f)), ("NeonSign_Club", new(DJX, 4.5f)),
    };

    public static string Preview(string outDir)
    {
        Directory.CreateDirectory(outDir);
        var sprites = new Dictionary<string, (Canvas cv, Vector2 pivot)>();
        foreach (var (name, cv, pivot) in AllSprites()) sprites[name] = (cv, pivot);
        var floor = sprites["BasementFloor"].cv;
        int W = floor.W, H = floor.H;
        var img = new Color[W * H];
        for (int i = 0; i < img.Length; i++) img[i] = floor.Px[i];

        void Blit(Color[] dst, int dw, int dh, Canvas cv, Vector2 pivot, Vector2 world, Color tint, bool add = false)
        {
            int ox = Mathf.RoundToInt(world.x * PPU - pivot.x * cv.W), oy = Mathf.RoundToInt((world.y - Y0) * PPU - pivot.y * cv.H);
            for (int y = 0; y < cv.H; y++) for (int x = 0; x < cv.W; x++)
            {
                int dx = ox + x, dy = oy + y; if (dx < 0 || dy < 0 || dx >= dw || dy >= dh) continue;
                Color s = cv.Px[y * cv.W + x]; if (s.a <= 0) continue;
                s *= tint;
                int i = dy * dw + dx;
                dst[i] = add ? dst[i] + new Color(s.r, s.g, s.b) * s.a : Color.Lerp(dst[i], s, s.a);
                dst[i].a = 1;
            }
        }
        // props, back to front
        var props = new List<(string, Vector2)>();
        foreach (var p in Placement) if (!p.name.StartsWith("Neon")) props.Add(p);
        var rng = new System.Random(5);
        for (int k = 0; k < 34; k++)
            props.Add(($"Dancer_{rng.Next(6)}_{(rng.Next(2) == 0 ? 'a' : 'b')}", new Vector2(17f + (float)rng.NextDouble() * 26f, -4.2f + (float)rng.NextDouble() * 4.4f)));
        props.Sort((a, b) => b.Item2.y.CompareTo(a.Item2.y));

        var lit = (Color[])img.Clone();
        foreach (var (name, pos) in props) Blit(lit, W, H, sprites[name].cv, sprites[name].pivot, pos, name.StartsWith("Dancer") ? new Color(0.9f, 0.85f, 1f) : Color.white);
        // fake runtime look: dim pink->teal ambient, heavy fog, beams from the fixtures, neon unlit on top
        for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
        {
            float wx = (x + 0.5f) / PPU, wy = Y0 + (y + 0.5f) / PPU;
            float t = Mathf.SmoothStep(0, 1, wx / 64f);
            var tint = Color.Lerp(new Color(1f, 0.55f, 0.85f), new Color(0.5f, 0.95f, 1f), t + 0.15f * Mathf.Sin(wx * 0.7f));
            var fog = Color.Lerp(new Color(0.55f, 0.2f, 0.42f), new Color(0.12f, 0.42f, 0.48f), t + 0.15f * Mathf.Sin(wx * 0.5f + 1f));
            float fa = 0.32f + 0.1f * Mathf.Sin(wx * 0.9f + wy * 0.6f) + 0.08f * Mathf.Sin(wx * 2.3f - wy);
            var c = lit[y * W + x] * tint * 0.75f;
            c = Color.Lerp(c, fog, fa);
            foreach (float fx in Fixtures)
            {
                int i = System.Array.IndexOf(Fixtures, fx);
                if (wy > FixtureY) continue;
                float down = FixtureY - wy, cx = fx + down * 0.06f * (i - 3), hw = 0.15f + down * 0.16f;
                float k = Mathf.Clamp01(1f - Mathf.Abs(wx - cx) / hw) * (1f - Mathf.Clamp01(down / 7.5f));
                c += (i % 2 == 0 ? new Color(0.9f, 0.25f, 0.6f) : new Color(0.2f, 0.75f, 0.85f)) * k * 0.28f;
            }
            c.a = 1; lit[y * W + x] = c;
        }
        foreach (var p in Placement) if (p.name.StartsWith("Neon")) Blit(lit, W, H, sprites[p.name].cv, sprites[p.name].pivot, p.pos, Color.white);
        SavePng(Path.Combine(outDir, "scene_fog_1x.png"), lit, W, H, 1);
        for (int k = 0; k < 4; k++) SavePng(Path.Combine(outDir, $"scene_fog_{k}.png"), Crop(lit, W, k * 512, 0, 512, H), 512, H, 2);
        for (int k = 0; k < 4; k++) SavePng(Path.Combine(outDir, $"floor_raw_{k}.png"), Crop(img, W, k * 512, 0, 512, H), 512, H, 2);

        // sprite sheet: raw on the left half, fogged on the right half
        int SW = 820, SH = 440;
        var sheet = new Color[SW * SH];
        for (int y = 0; y < SH; y++) for (int x = 0; x < SW; x++)
            sheet[y * SW + x] = x < SW / 2 ? new Color(0.16f, 0.15f, 0.2f) : Color.Lerp(new Color(0.3f, 0.12f, 0.26f), new Color(0.08f, 0.26f, 0.3f), x / (float)SW);
        var order = new[] { "Bar", "BarStool", "SpeakerStack", "DJBooth", "CrateStack", "SteelColumn", "ExitDoor_Closed", "ExitDoor_Open", "NeonSign_Bar", "NeonSign_Club" };
        foreach (int half in new[] { 0, 1 })
        {
            int cx = 4 + half * SW / 2, cy = 4, rowH = 0;
            var all = new List<string>(order);
            for (int k = 0; k < 6; k++) { all.Add($"Dancer_{k}_a"); all.Add($"Dancer_{k}_b"); }
            foreach (var n in all)
            {
                var cv = sprites[n].cv;
                if (cx + cv.W > (half + 1) * SW / 2 - 4) { cx = 4 + half * SW / 2; cy += rowH + 6; rowH = 0; }
                bool neon = n.StartsWith("Neon");
                var tint = half == 1 && !neon ? new Color(0.75f, 0.7f, 0.85f) : Color.white;
                Blit(sheet, SW, SH, cv, Vector2.zero, new Vector2(cx / (float)PPU, Y0 + cy / (float)PPU), tint);
                cx += cv.W + 6; rowH = Mathf.Max(rowH, cv.H);
            }
        }
        SavePng(Path.Combine(outDir, "sprites_3x.png"), sheet, SW, SH, 3);
        return $"wrote previews to {outDir}";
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

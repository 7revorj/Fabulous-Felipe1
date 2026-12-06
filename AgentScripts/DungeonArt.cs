using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

// Pixel-art sprites for the gothic dungeon (32 px/unit, Point filtered), in the street stage's palette:
//  - DungeonFloor: the 76x12u level art (back wall, vaults, alcoves, banners, stair arch, ladder shaft, flagstones,
//    ossuary ritual circle, sewer culvert, gate slots, front ledge), pivot bottom-left so it spans world (0,-6)..(76,6),
//  - props (Pillar, Candelabra, Sarcophagus, BonePile), gate bar (Sliced), torch flames + sconce, culvert water,
//    moonlight shaft, and the Brawler manhole pieces (cover / open hole / sprite mask) matching Street.png.
// Values sit in the street's mid range so a ~0.25 global Light2D leaves them murky and torches bring them up.
// Run: unity command script run --file AgentScripts/DungeonArt.cs --entry DungeonArt.BuildAssets
// Writes only Assets/Sprites/Dungeon/. Re-runnable.
public static class DungeonArt
{
    const string Dir = "Assets/Sprites/Dungeon";
    const string StreetPng = "Assets/Sprites/Stage/Street.png";
    const int PPU = 32;
    const float Px = 1f / PPU;

    // ---- Floor layout (world units) ----
    const float Len = 76f, Y0 = -6f, Top = 6f;
    const float WallBase = 1.4f, FloorFront = -5.5f, Capital = 4.6f;
    const float CulvertL = 40f, CulvertR = 62f, CulvertBottom = 0.2f, CulvertTop = 1.3f, CopingH = 0.14f, WaterLine = 0.95f;
    static readonly float[] GateXs = { 20f, 40f, 60f };
    const float SlotY0 = -5.25f, SlotStep = 0.5f; const int SlotCount = 14;
    const float LadderX = 70f, ShaftY = 5.62f;
    static readonly float[] Pilasters = { 4.4f, 9.6f, 14.8f, 20f, 25f, 30f, 35f, 40f, 45.5f, 51f, 56.5f, 62f, 67f, 73f };
    static readonly Vector2 RitualC = new(30f, -2.0f); const float RitualRx = 3.1f, RitualRy = 2.4f;

    // ---- Palette (street: slab 66,49,53 / grout 36,25,31 / dark band 28,20,26 / lip 70,52,56 / neon red 140,36,38) ----
    static readonly Color32 Clear = new(0, 0, 0, 0), Outline = C(16, 12, 18);
    static readonly Color32 Stone = C(72, 58, 64), StoneLt = C(88, 72, 76), Mortar = C(34, 25, 31);
    static readonly Color32 Flag = C(64, 52, 58), Grout = C(30, 22, 28), Band = C(28, 20, 26), Lip = C(70, 52, 56);
    static readonly Color32 Void = C(12, 9, 14), Moss = C(52, 64, 46), MossDk = C(38, 48, 36);
    static readonly Color32 IronDk = C(34, 31, 38), Iron = C(62, 58, 68), IronLt = C(104, 98, 108), Rust = C(96, 58, 40);
    static readonly Color32 Bone = C(166, 154, 132), BoneSh = C(118, 106, 92), BoneDk = C(64, 54, 50);
    static readonly Color32 Crimson = C(124, 26, 34), CrimsonDk = C(78, 16, 26), Gold = C(150, 112, 58), GoldDk = C(100, 72, 40);
    static readonly Color32 Ritual = C(126, 30, 32), Web = C(150, 146, 152);

    // ---------------- Helpers (same hash as StreetStage) ----------------
    static uint Hash(int x, int y, int s = 0) { unchecked { uint h = (uint)(x * 374761393 + y * 668265263 + s * 2147483647); h = (h ^ (h >> 13)) * 1274126177; return h ^ (h >> 16); } }
    static float Rand(int x, int y, int s = 0) => (Hash(x, y, s) & 0xFFFF) / 65535f;
    static Color32 C(int r, int g, int b, int a = 255) => new((byte)Mathf.Clamp(r, 0, 255), (byte)Mathf.Clamp(g, 0, 255), (byte)Mathf.Clamp(b, 0, 255), (byte)Mathf.Clamp(a, 0, 255));
    static Color32 Add(Color32 c, int d) => C(c.r + d, c.g + d, c.b + d, c.a);
    static Color32 Mix(Color32 a, Color32 b, float t) => Color32.Lerp(a, b, Mathf.Clamp01(t));
    static Color32 Scale(Color32 c, float f) => C(Mathf.RoundToInt(c.r * f), Mathf.RoundToInt(c.g * f), Mathf.RoundToInt(c.b * f), c.a);
    static float Smooth(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3f - 2f * t); }
    static int Noise(int u, int v, int s, int amp) => (int)(Rand(u, v, s) * (2 * amp + 1)) - amp;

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
        public void Blend(int x, int y, Color32 c, float t) { if (In(x, y)) Px[y * W + x] = Mix(Px[y * W + x], c, t); }
        public void Rect(int x0, int y0, int x1, int y1, Color32 c) { for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++) Set(x, y, c); }
        // Dark outline on every opaque pixel that touches transparency.
        public void OutlineEdges()
        {
            var edge = new bool[Px.Length];
            for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
                if (Has(x, y) && (!Has(x - 1, y) || !Has(x + 1, y) || !Has(x, y - 1) || !Has(x, y + 1))) edge[y * W + x] = true;
            for (int i = 0; i < Px.Length; i++) if (edge[i]) Px[i] = Outline;
        }
    }

    // Pixel-space line (canvas coords, pixel centres at +0.5); plot gets the step index.
    static void Line(float x0, float y0, float x1, float y1, System.Action<int, int, int> plot)
    {
        int n = Mathf.CeilToInt(Mathf.Max(Mathf.Abs(x1 - x0), Mathf.Abs(y1 - y0)) * 2f) + 1;
        int lu = int.MinValue, lv = int.MinValue, k = 0;
        for (int i = 0; i < n; i++)
        {
            float t = n == 1 ? 0 : i / (float)(n - 1);
            int u = Mathf.FloorToInt(Mathf.Lerp(x0, x1, t)), v = Mathf.FloorToInt(Mathf.Lerp(y0, y1, t));
            if (u == lu && v == lv) continue;
            lu = u; lv = v; plot(u, v, k++);
        }
    }

    // A front-facing skull, 8x7 px, bottom-left at (x, y).
    static readonly string[] SkullRows = { "..XXXX..", ".XXXXXX.", "XXXXXXXX", "XooXXooX", "XooXXooX", ".XXnnXX.", "..tttt.." };
    static void Skull(Canvas cv, int x, int y, bool shadow, bool flip = false, float dim = 1f)
    {
        for (int r = 0; r < 7; r++) for (int i = 0; i < 8; i++)
        {
            char ch = SkullRows[r][flip ? 7 - i : i];
            if (ch == '.') continue;
            int px = x + i, py = y + 6 - r;
            if (shadow) { cv.Shade(px + 1, py - 1, -16); continue; }
            Color32 c = ch switch
            {
                'o' => C(14, 10, 14),
                'n' => C(30, 22, 26),
                't' => i % 2 == 0 ? C(150, 138, 116) : C(60, 50, 50),
                _ => r < 2 ? C(178, 166, 142) : (flip ? i < 2 : i > 5) ? BoneSh : C(156, 144, 122),
            };
            cv.Set(px, py, Scale(c, dim));
        }
    }

    // A small bone: shaft with knobbed ends (pixel coords).
    static void BoneAt(Canvas cv, float x0, float y0, float x1, float y1, bool shadow, float dim = 1f)
    {
        if (shadow) { Line(x0 + 1, y0 - 1, x1 + 1, y1 - 1, (u, v, i) => cv.Shade(u, v, -14)); cv.Shade((int)x0 + 1, (int)y0 - 2, -14); cv.Shade((int)x1 + 1, (int)y1 - 2, -14); return; }
        Line(x0, y0, x1, y1, (u, v, i) => cv.Set(u, v, Scale(Bone, dim)));
        Line(x0, y0 - 1, x1, y1 - 1, (u, v, i) => cv.Set(u, v, Scale(BoneSh, dim)));
        foreach (var (ex, ey) in new[] { (x0, y0), (x1, y1) })
        {
            int ix = Mathf.FloorToInt(ex), iy = Mathf.FloorToInt(ey);
            cv.Set(ix - 1, iy, Scale(Bone, dim)); cv.Set(ix + 1, iy, Scale(Bone, dim));
            cv.Set(ix - 1, iy - 1, Scale(BoneSh, dim)); cv.Set(ix + 1, iy - 1, Scale(BoneSh, dim));
        }
    }

    // ---------------- Floor (76 x 12 u) ----------------
    static Canvas F; static float[] Lift; static bool[] WebMask;
    static int FW => F.W;
    static float X(int u) => (u + 0.5f) / PPU;
    static float Y(int v) => Y0 + (v + 0.5f) / PPU;
    static int U(float x) => Mathf.FloorToInt(x * PPU);
    static int V(float y) => Mathf.FloorToInt((y - Y0) * PPU);
    static int UFirst(float x) => Mathf.CeilToInt(x * PPU - 0.5f);
    static int VFirst(float y) => Mathf.CeilToInt((y - Y0) * PPU - 0.5f);
    static readonly int VWall = VFirst(WallBase), VFront = VFirst(FloorFront);

    // Every floor texel whose centre lies in [x0,x1) x [y0,y1).
    static void Each(float x0, float y0, float x1, float y1, System.Action<int, int, float, float> f)
    {
        for (int v = Mathf.Max(0, VFirst(y0)); v < F.H && Y(v) < y1; v++)
            for (int u = Mathf.Max(0, UFirst(x0)); u < F.W && X(u) < x1; u++) f(u, v, X(u), Y(v));
    }
    static void LineW(float x0, float y0, float x1, float y1, System.Action<int, int, int> plot) =>
        Line(x0 * PPU, (y0 - Y0) * PPU, x1 * PPU, (y1 - Y0) * PPU, plot);
    static void SetLift(int u, int v, float l) { if (F.In(u, v)) Lift[v * FW + u] = Mathf.Max(Lift[v * FW + u], l); }

    static float MossField(int u, int v) => Rand(u >> 3, v >> 3, 80) * 0.55f + Rand(u >> 2, v >> 2, 81) * 0.45f;

    // Running-bond blocks: returns block index k, the pixel's offset into the block and the block width.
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

    static Color32 WallTexel(int u, int v)
    {
        float y = Y(v);
        int rel = v - VWall;
        if (rel < 11)
        {   // plinth course
            int lu = (u + 13) % 48;
            var c = Add(C(80, 64, 68), (int)(Rand((u + 13) / 48, 0, 40) * 12) - 6 + Noise(u, v, 41, 2));
            if (rel == 10) c = Add(c, 16); else if (rel == 9) c = Add(c, 6); else if (rel == 0) c = Add(c, -16); else if (rel == 1) c = Add(c, -8);
            if (lu == 0) c = Mortar;
            if (MossField(u, v) > 0.66f && Rand(u, v, 42) < 0.7f) c = Mix(c, rel < 4 ? MossDk : Moss, 0.6f);
            return c;
        }
        int r2 = rel - 11, course = r2 / 16, lv = r2 % 16;
        Bond(u, course, 40, 10, 43, out int k, out int lu2, out int w);
        var s = Add(Stone, (int)(Rand(k, course, 44) * 18) - 9 + Noise(u, v, 45, 3));
        float tint = Rand(k, course, 46);
        if (tint < 0.14f) s = Mix(s, C(58, 64, 54), 0.35f);      // damp, greenish block
        else if (tint > 0.9f) s = Add(s, -10);                    // sooty block
        if (Rand(u >> 3, v >> 4, 47) > 0.86f) s = Add(s, -5);      // weathering
        if (Rand(u, v, 48) < 0.025f) s = Add(s, -12); else if (Rand(u, v, 49) < 0.02f) s = Add(s, 8);
        if (lu2 == 0 || lv == 0) return Mortar;
        if (lv == 15) s = Add(s, 11); else if (lv == 14) s = Add(s, 4); else if (lv == 1) s = Add(s, -8);
        if (lu2 == 1) s = Add(s, 4); else if (lu2 == w - 1) s = Add(s, -6);
        if (y < WallBase + 0.9f && MossField(u, v) > 0.72f && Rand(u, v, 50) < 0.5f) s = Mix(s, MossDk, 0.45f);
        return s;
    }

    static Color32 FloorTexel(int u, int v)
    {
        float y = Y(v);
        int rel = v - VFront, row = rel / 22, lv = rel % 22;
        Bond(u, row, 44, 16, 51, out int k, out int lu, out int w);
        var c = Add(Flag, (int)(Rand(k, row, 52) * 20) - 10 + Noise(u, v, 53, 3));
        float tint = Rand(k, row, 54);
        if (tint < 0.18f) c = Mix(c, C(60, 60, 56), 0.4f); else if (tint > 0.85f) c = Add(c, -7);
        float n = Rand(u >> 4, v >> 4, 55) * 0.6f + Rand(u >> 3, v >> 3, 56) * 0.4f;
        if (n > 0.72f) c = Mix(Add(c, -6), MossDk, 0.12f);
        if (Rand(u >> 2, v >> 2, 57) < 0.08f) c = Add(c, -7);
        float sp = Rand(u, v, 58); if (sp < 0.03f) c = Add(c, 8); else if (sp > 0.97f) c = Add(c, -8);
        bool chip = Rand(k, row, 59) < 0.3f && lu <= 2 && lv >= 19;
        float m = MossField(u, v);
        float nearWall = Smooth(WallBase - 1.2f, WallBase, y);
        if (lu == 0 || lv == 0 || chip)
        {
            c = Add(Grout, Noise(u, v, 60, 2));
            if (m > 0.6f - nearWall * 0.15f && Rand(u, v, 61) < 0.6f) c = Add(Moss, Noise(u, v, 62, 5) - 6);
        }
        else
        {
            if (lv == 21) c = Add(c, 12); else if (lv == 20) c = Add(c, 4); else if (lv == 1) c = Add(c, -8);
            if (lu == 1) c = Add(c, 5); else if (lu == w - 1) c = Add(c, -7);
            if (m > 0.78f - nearWall * 0.12f && Rand(u, v, 63) < 0.55f) c = Mix(c, Moss, 0.55f);
        }
        if (y > WallBase - 0.4f) c = Add(c, -(int)((y - (WallBase - 0.4f)) / 0.4f * 20f));     // contact shadow under the wall
        if (y < FloorFront + 0.7f) c = Mix(c, Band, (FloorFront + 0.7f - y) / 0.7f * 0.4f);     // falls away to the ledge
        return c;
    }

    static Color32 LedgeTexel(int u, int v)
    {
        if (v == VFront - 1) return Add(Lip, Noise(u, v, 64, 2));
        if (v == VFront - 2) return C(46, 34, 40);
        var c = Add(Band, (int)(Rand(u, v, 65) * 4));
        if ((u + 7) % 48 == 0) c = Add(c, -8);
        if (v < 3) c = C(20, 14, 20);
        return c;
    }

    static bool InArch(float x, float y, float cx, float ys, float a, float R, float yb)
    {
        if (y < yb) return false;
        if (y <= ys) return Mathf.Abs(x - cx) <= a;
        float dx1 = x - (cx - a + R), dx2 = x - (cx + a - R), dy = y - ys;
        return dx1 * dx1 + dy * dy <= R * R && dx2 * dx2 + dy * dy <= R * R;
    }
    static float ArchApex(float a, float R) => Mathf.Sqrt(R * R - (R - a) * (R - a));
    // Distance along the arch ring from its springing (for radial voussoir joints).
    static float ArcPos(float x, float y, float cx, float ys, float a, float R)
    {
        float ccx = x < cx ? cx - a + R : cx + a - R;
        return Mathf.Atan2(y - ys, Mathf.Abs(x - ccx)) * R;
    }

    // An arch frame of voussoirs between the inner (a,R) and outer (a+t,R+t) shapes.
    static void ArchFrame(float cx, float ys, float a, float R, float t, float yb, int seed, int jambJoint)
    {
        float apexIn = ys + ArchApex(a, R);
        Each(cx - a - t - Px, yb, cx + a + t + Px, ys + ArchApex(a + t, R + t) + Px, (u, v, x, y) =>
        {
            if (!InArch(x, y, cx, ys, a + t, R + t, yb) || InArch(x, y, cx, ys, a, R, yb)) return;
            var c = Add(C(86, 70, 74), (int)(Rand(u >> 2, v >> 2, seed) * 10) - 5 + Noise(u, v, seed + 1, 2));
            bool joint = y <= ys ? (v - VWall) % jambJoint == 0 : Mathf.Repeat(ArcPos(x, y, cx, ys, a + t * 0.5f, R + t * 0.5f) * PPU, 8f) < 1f;
            if (y > apexIn - 2 * Px && Mathf.Abs(x - cx) < 3 * Px) { c = Add(c, 12); joint = Mathf.Abs(x - cx) > 2.5f * Px; }   // keystone
            if (joint) c = Mortar;
            if (InArch(x + Px, y, cx, ys, a, R, yb) || InArch(x, y - Px, cx, ys, a, R, yb) || InArch(x - Px, y, cx, ys, a, R, yb)) c = Add(c, -16);  // inner edge
            else if (!InArch(x - Px, y, cx, ys, a + t, R + t, yb) || !InArch(x, y + Px, cx, ys, a + t, R + t, yb)) c = Add(c, 10);   // lit outer edge
            F.Set(u, v, c);
        });
    }

    const float Sill = 1.95f, Spring = 2.85f;
    static void Alcove(float cx, string kind, float a = 0.62f)
    {
        float R = a * 1.6f, t = 0.15f;
        float apexIn = Spring + ArchApex(a, R);
        bool Inner(float x, float y) => InArch(x, y, cx, Spring, a, R, Sill);
        // Niche interior.
        Each(cx - a, Sill, cx + a, apexIn, (u, v, x, y) =>
        {
            if (!Inner(x, y)) return;
            float h = (y - Sill) / (apexIn - Sill);
            var c = Mix(C(28, 20, 26), C(11, 8, 13), h);
            if (x < cx - a + 3 * Px) c = Mix(C(50, 39, 45), C(20, 15, 20), h);   // lit inner jamb
            if (y < Sill + 2 * Px) c = C(40, 31, 37);
            F.Set(u, v, c);
        });
        ArchFrame(cx, Spring, a, R, t, Sill, 66, 9);
        // Sill and its shadow.
        Each(cx - a - 0.2f, Sill - 0.14f - 2 * Px, cx + a + 0.2f, Sill - 0.14f, (u, v, x, y) => F.Shade(u, v, -14));
        Each(cx - a - 0.2f, Sill - 0.14f, cx + a + 0.2f, Sill, (u, v, x, y) =>
        {
            var c = Add(C(94, 78, 82), Noise(u, v, 67, 3));
            if (y > Sill - 1.5f * Px) c = Add(c, 16); else if (y < Sill - 0.14f + Px) c = Add(c, -22);
            if ((u + 5) % 21 == 0) c = Mortar;
            F.Set(u, v, c);
        });

        int v0 = VFirst(Sill);
        switch (kind)
        {
            case "cell":
            {
                var bars = new List<int>();
                for (int k = 1; k <= 4; k++) bars.Add(U(cx - a + k * (2 * a / 5)));
                Each(cx - a, Sill, cx + a, apexIn, (u, v, x, y) =>
                {   // bar shadows on the back of the niche
                    if (Inner(x, y) && bars.Contains(u - 2)) F.Shade(u, v, -6);
                });
                Each(cx - a - t, Sill, cx + a + t, apexIn + Px, (u, v, x, y) =>
                {
                    if (!Inner(x, y) && !Inner(x, y - 2 * Px)) return;
                    foreach (int b in bars)
                    {
                        int d = u - b;
                        if (d < -1 || d > 1) continue;
                        var c = d < 0 ? IronLt : d == 0 ? Iron : IronDk;
                        if (Rand(u, v, 68) < 0.1f) c = Mix(c, Rust, 0.6f);
                        F.Set(u, v, c);
                    }
                });
                foreach (float cy in new[] { Sill + 0.3f, Spring - 0.12f })
                    Each(cx - a, cy, cx + a, cy + 2 * Px, (u, v, x, y) => { if (Inner(x, y)) F.Set(u, v, y < cy + Px ? IronDk : IronLt); });
                break;
            }
            case "skulls":
            {
                int uL = UFirst(cx - a), uR = U(cx + a);
                void BoneEnds(int vb)
                {
                    for (int u = uL; u <= uR; u++) for (int dv = 0; dv < 3; dv++)
                    {
                        if (!Inner(X(u), Y(vb + dv))) continue;
                        bool gap = (u + vb) % 3 == 0;
                        F.Set(u, vb + dv, gap ? C(22, 16, 20) : dv == 1 ? Scale(Bone, 0.85f) : Scale(BoneSh, 0.85f));
                    }
                }
                void SkullRow(int vb, int shift)
                {
                    for (int u = uL + shift; u + 7 <= uR; u += 9)
                        if (Inner(X(u), Y(vb + 7)) && Inner(X(u + 7), Y(vb + 7))) Skull(F, u, vb, false, (u / 9) % 3 == 0, 0.9f);
                }
                BoneEnds(v0); SkullRow(v0 + 3, 1);
                BoneEnds(v0 + 10); SkullRow(v0 + 13, 5);
                BoneEnds(v0 + 20); SkullRow(v0 + 23, 1);
                BoneEnds(v0 + 30);
                break;
            }
            case "cobweb":
            {
                var hub = new Vector2(cx - a * 0.25f, Spring + 0.32f);
                var ends = new List<Vector2>();
                for (int j = 0; j < 8; j++)
                {
                    float ang = (j * 45f + 12f) * Mathf.Deg2Rad;
                    var p = hub;
                    while (Inner(p.x, p.y) && (p - hub).magnitude < 1.2f) p += new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * Px * 0.5f;
                    ends.Add(p);
                    LineW(hub.x, hub.y, p.x, p.y, (u, v, i) => F.Blend(u, v, Web, 0.5f));
                }
                foreach (float rr in new[] { 0.1f, 0.2f, 0.32f })
                    for (int j = 0; j < 8; j++)
                    {
                        Vector2 d0 = (ends[j] - hub), d1 = (ends[(j + 1) % 8] - hub);
                        if (d0.magnitude < rr || d1.magnitude < rr) continue;
                        Vector2 p0 = hub + d0.normalized * rr, p1 = hub + d1.normalized * rr, mid = (p0 + p1) * 0.5f + Vector2.down * rr * 0.12f;
                        LineW(p0.x, p0.y, mid.x, mid.y, (u, v, i) => F.Blend(u, v, Web, 0.38f));
                        LineW(mid.x, mid.y, p1.x, p1.y, (u, v, i) => F.Blend(u, v, Web, 0.38f));
                    }
                // a dangling strand with a spider
                float sx = cx + a * 0.45f;
                LineW(sx, apexIn - 0.25f, sx, Spring - 0.35f, (u, v, i) => F.Blend(u, v, Web, 0.35f));
                F.Set(U(sx), V(Spring - 0.37f), C(10, 8, 10)); F.Set(U(sx) - 1, V(Spring - 0.37f), C(10, 8, 10)); F.Set(U(sx), V(Spring - 0.37f) - 1, C(10, 8, 10));
                break;
            }
            case "candle":
            {
                int cu = U(cx + 0.22f);
                for (int dv = 0; dv < 6; dv++) for (int du = 0; du < 3; du++) F.Set(cu + du, v0 + dv, du == 0 ? C(176, 162, 132) : C(140, 126, 104));
                F.Set(cu - 1, v0, C(150, 136, 110)); F.Set(cu + 3, v0, C(150, 136, 110)); F.Set(cu + 3, v0 + 1, C(150, 136, 110));
                F.Set(cu + 1, v0 + 6, C(30, 22, 20));
                break;
            }
        }
    }

    // Small round-topped niche with a skull (ossuary).
    static void SkullNiche(float cx, float y0)
    {
        const float hw = 0.17f, h = 0.2f;
        bool InN(float x, float y, float g) => y >= y0 - g && ((y <= y0 + h && Mathf.Abs(x - cx) <= hw + g) || Vector2.Distance(new Vector2(x, y), new Vector2(cx, y0 + h)) <= hw + g);
        Each(cx - hw - 0.1f, y0 - 0.1f, cx + hw + 0.1f, y0 + h + hw + 0.1f, (u, v, x, y) =>
        {
            if (InN(x, y, 0)) F.Set(u, v, Mix(C(26, 19, 24), C(12, 9, 13), (y - y0) / (h + hw)));
            else if (InN(x, y, 2.5f * Px))
            {
                var c = Add(C(86, 70, 74), Noise(u, v, 69, 3));
                if (y < y0) c = Add(C(94, 78, 82), y < y0 - 1.5f * Px ? -18 : 14);
                F.Set(u, v, c);
            }
        });
        Skull(F, U(cx) - 4, VFirst(y0), false, Rand(U(cx), 0, 70) < 0.5f, 0.88f);
    }

    static void Banner(float cx)
    {
        const float hw = 0.55f, top = 4.68f;
        int seed = U(cx);
        var holes = new List<Vector3>();
        for (int k = 0; k < 3; k++)
            holes.Add(new Vector3(cx + (Rand(seed, k, 72) - 0.5f) * 0.8f, 2.95f + Rand(seed, k, 73) * 1.35f, 0.035f + Rand(seed, k, 74) * 0.045f));
        float BottomAt(int u, float x) => 2.5f + 0.42f * (1f - Mathf.Abs(x - cx) / hw) + Rand(u, 0, 75) * 0.08f + (Rand(u >> 1, 1, 76) < 0.18f ? 0.14f : 0f);
        bool InB(int u, int v, float x, float y)
        {
            if (x < cx - hw || x > cx + hw || y > top || y < BottomAt(u, x)) return false;
            foreach (var hole in holes)
                if (Mathf.Pow((x - hole.x) / hole.z, 2) + Mathf.Pow((y - hole.y) / (hole.z * 1.4f), 2) < 1f + (Rand(u, v, 77) - 0.5f) * 0.7f) return false;
            return true;
        }
        var mask = new HashSet<int>();
        Each(cx - hw, 2.3f, cx + hw, top, (u, v, x, y) => { if (InB(u, v, x, y)) mask.Add(v * FW + u); });
        foreach (int i in mask) { int u = i % FW + 3, v = i / FW - 3; if (!mask.Contains(v * FW + u)) F.Shade(u, v, -12); }   // cast shadow
        foreach (int i in mask)
        {
            int u = i % FW, v = i / FW; float x = X(u), y = Y(v);
            float fold = Mathf.Sin((u - U(cx)) * 2f * Mathf.PI / 9f + 0.6f);
            var c = Add(Crimson, (int)(fold * 14) + Noise(u, v, 78, 3));
            if (Rand(u >> 1, v >> 1, 79) < 0.06f) c = Add(c, -16);
            if (x < cx - hw + 2 * Px || x > cx + hw - 2 * Px) c = Mix(GoldDk, Gold, fold * 0.5f + 0.5f);
            if (y > top - 4 * Px) c = y > top - 1.5f * Px ? C(70, 40, 30) : Mix(GoldDk, Gold, fold * 0.5f + 0.5f);
            if (!mask.Contains((v - 1) * FW + u)) c = CrimsonDk;     // frayed lower edge
            // emblem: a ring and a sword, faded gold
            float er = Vector2.Distance(new Vector2(x, y), new Vector2(cx, 3.78f));
            bool emblem = Mathf.Abs(er - 0.21f) < 0.75f * Px || (Mathf.Abs(x - cx) < Px && y > 3.42f && y < 4.12f) || (y > 3.93f && y < 3.99f && Mathf.Abs(x - cx) < 0.11f);
            if (emblem && Rand(u, v, 80) > 0.15f) c = Mix(c, Gold, 0.7f);
            F.Set(u, v, c);
        }
        // rod with finials and wall hooks
        Each(cx - 0.66f, top, cx + 0.66f, top + 2 * Px, (u, v, x, y) => F.Set(u, v, y < top + Px ? IronDk : IronLt));
        foreach (float ex in new[] { cx - 0.69f, cx + 0.66f })
            Each(ex, top - Px, ex + 3 * Px, top + 3 * Px, (u, v, x, y) => F.Set(u, v, y > top + 1.5f * Px ? IronLt : Iron));
        foreach (float hx in new[] { cx - 0.45f, cx + 0.45f })
            Each(hx, top + 2 * Px, hx + Px, top + 5 * Px, (u, v, x, y) => F.Set(u, v, IronDk));
    }

    static void StairArch()
    {
        const float cx = 2.1f, a = 1.5f, R = 2.2f, ys = 2.6f;
        float apex = ys + ArchApex(a, R);
        Each(cx - a, WallBase, cx + a, apex, (u, v, x, y) =>
        {
            if (!InArch(x, y, cx, ys, a, R, WallBase)) return;
            int k = Mathf.FloorToInt((y - WallBase) / 0.3f);
            float xk = 3.45f - k * 0.36f, dk = 1f - k * 0.085f;
            float topOfStep = WallBase + (k + 1) * 0.3f;
            Color32 c;
            if (x < xk)
            {
                c = y > topOfStep - 3 * Px ? Add(C(92, 76, 80), Noise(u, v, 81, 3)) : Add(C(60, 48, 54), Noise(u, v, 82, 3));
                if (y > topOfStep - Px) c = Add(c, 10);
                if (x > xk - 2 * Px) c = Add(c, -12);            // step end
                if ((u + k * 11) % 37 == 0 && y < topOfStep - 3 * Px) c = Mortar;
                c = Scale(c, Mathf.Max(0.12f, dk));
            }
            else c = Mix(C(20, 15, 20), Void, (y - WallBase) / (apex - WallBase));
            if (y > apex - 0.9f) c = Scale(c, Mathf.Lerp(1f, 0.35f, (y - (apex - 0.9f)) / 0.9f));   // stairwell disappears into dark
            F.Set(u, v, c);
        });
        ArchFrame(cx, ys, a, R, 0.22f, WallBase, 83, 12);
        // worn threshold slab in front of it
        Each(cx - a - 0.1f, WallBase - 0.42f, cx + a + 0.1f, WallBase, (u, v, x, y) =>
        {
            var c = Add(C(76, 62, 66), Noise(u, v, 84, 3));
            if (y > WallBase - 2 * Px) c = Add(c, -16); else if (y < WallBase - 0.42f + Px) c = Grout; else if (y < WallBase - 0.42f + 2 * Px) c = Add(c, 12);
            if (Rand(u >> 2, v >> 1, 85) < 0.15f) c = Add(c, -6);
            F.Set(u, v, c);
        });
    }

    static void Pilaster(float p)
    {
        // cast shadow to the right
        Each(p + 0.4f, WallBase, p + 0.55f, Capital, (u, v, x, y) => F.Shade(u, v, -(int)(14 * (1f - (x - p - 0.4f) / 0.15f))));
        Each(p - 0.5f, WallBase, p + 0.5f, Top, (u, v, x, y) =>
        {
            float lx = x - p;
            Color32 c;
            if (y < WallBase + 0.42f)
            {   // base
                if (Mathf.Abs(lx) > 0.5f - (y > WallBase + 0.25f ? 0.05f : 0f)) return;
                c = Add(C(88, 72, 76), Noise(u, v, 86, 3));
                float ry = y - WallBase;
                if (ry > 0.4f) c = Add(c, 16); else if (ry > 0.25f && ry < 0.25f + Px) c = Add(c, 14); else if (ry > 0.22f && ry < 0.25f) c = Add(c, -20); else if (ry < Px) c = Add(c, -18);
                if (lx < -0.44f) c = Add(c, 12); else if (lx > 0.42f) c = Add(c, -16);
            }
            else if (y < Capital - 0.25f)
            {   // shaft
                if (Mathf.Abs(lx) > 0.4f) return;
                int rel = v - VWall + 8;
                c = Add(Add(StoneLt, (int)(Rand(rel / 16, U(p), 87) * 12) - 6), Noise(u, v, 88, 3));
                if (rel % 16 == 0) c = Mortar; else if (rel % 16 == 15) c = Add(c, 8);
                int col = u - UFirst(p - 0.4f), cols = 26;
                if (col <= 1) c = Add(c, col == 0 ? 18 : 9); else if (col >= cols - 3) c = Add(c, -10 * (col - cols + 4));
                if (y < WallBase + 1.0f && MossField(u, v) > 0.7f && Rand(u, v, 89) < 0.5f) c = Mix(c, MossDk, 0.4f);
            }
            else if (y < Capital)
            {   // capital: leafy band, lit top, dark undercut
                if (Mathf.Abs(lx) > 0.52f) return;
                float ry = y - (Capital - 0.25f);
                c = Add(C(92, 76, 80), Noise(u, v, 90, 3));
                if (ry < 2 * Px) c = Add(c, -28);
                else if (ry > 0.25f - 2 * Px) c = Add(c, 18);
                else if (((u >> 2) + (v >> 2)) % 2 == 0) c = Add(c, ((u & 3) < 2 ? 10 : -10));
                if (lx < -0.46f) c = Add(c, 10); else if (lx > 0.44f) c = Add(c, -14);
            }
            else
            {   // the transverse rib rising from the capital
                if (Mathf.Abs(lx) > 0.2f) return;
                c = Add(C(90, 74, 78), Noise(u, v, 91, 3));
                if (lx < -0.15f) c = Add(c, 12); else if (lx > 0.14f) c = Add(c, -14);
                SetLift(u, v, 0.3f);
            }
            F.Set(u, v, c);
        });
    }

    static void Formeret(float L, float R)
    {
        const float H = 1.35f, kk = Mathf.PI * 0.5f * 0.8f;
        float YA(float x) { float t = Mathf.Clamp01((x - L) / (R - L)); float s = 1f - Mathf.Abs(2f * t - 1f); return Capital + H * Mathf.Sin(s * kk) / Mathf.Sin(kk); }
        Each(L, Capital, R, Top, (u, v, x, y) =>
        {
            float ya = YA(x), slope = (YA(x + Px) - YA(x - Px)) / (2 * Px);
            float perp = (ya - y) / Mathf.Sqrt(1f + slope * slope);
            if (perp < 0) { F.Set(u, v, Add(F.Get(u, v), -14)); WebMask[v * FW + u] = true; return; }
            if (perp > 5 * Px) return;
            var c = Add(C(90, 74, 78), Noise(u, v, 92, 3));
            if (perp > 4 * Px) c = Add(c, 12); else if (perp < Px) c = Add(c, -14);
            if (Mathf.Repeat(Mathf.Abs(x - (L + R) * 0.5f) * PPU * 1.3f + y * PPU, 13f) < 1f) c = Mortar;
            F.Set(u, v, c); SetLift(u, v, 0.35f);
        });
    }

    static void Skeleton(float cx)
    {
        // wall shackles
        foreach (float sx in new[] { cx - 0.58f, cx + 0.58f })
            Each(sx - 2 * Px, 4.02f, sx + 2 * Px, 4.15f, (u, v, x, y) => F.Set(u, v, y > 4.12f ? IronLt : (u + v) % 3 == 0 ? Rust : Iron));
        var bones = new List<(Vector2, Vector2, int)>
        {
            (new(cx - 0.2f, 3.3f), new(cx - 0.45f, 3.62f), 2), (new(cx - 0.45f, 3.62f), new(cx - 0.56f, 3.94f), 1),   // left arm up to shackle
            (new(cx + 0.2f, 3.3f), new(cx + 0.47f, 3.6f), 2), (new(cx + 0.47f, 3.6f), new(cx + 0.56f, 3.94f), 1),
            (new(cx - 0.21f, 3.3f), new(cx + 0.21f, 3.3f), 1),                                                       // clavicles
            (new(cx, 3.28f), new(cx, 2.56f), 2),                                                                     // spine
            (new(cx - 0.1f, 2.44f), new(cx - 0.16f, 1.98f), 2), (new(cx - 0.16f, 1.98f), new(cx - 0.12f, 1.62f), 1),  // legs dangling
            (new(cx + 0.1f, 2.44f), new(cx + 0.22f, 2.02f), 2), (new(cx + 0.22f, 2.02f), new(cx + 0.16f, 1.64f), 1),
        };
        void Bones(bool shadow)
        {
            foreach (var (a, b, w) in bones)
                for (int k = 0; k < w; k++)
                    LineW(a.x + k * Px, a.y, b.x + k * Px, b.y, (u, v, i) =>
                    {
                        if (shadow) { F.Shade(u + 1, v - 1, -18); return; }
                        F.Set(u, v, k == 0 ? Bone : BoneSh);
                        if (w == 2 && (i % 4 == 0) && a.x == b.x) F.Set(u, v, BoneDk);   // vertebrae
                    });
        }
        Bones(true); Bones(false);
        // ribs
        for (int r = 0; r < 5; r++)
        {
            float ry = 3.18f - r * 0.1f, wr = 0.2f - r * 0.018f;
            LineW(cx - Px, ry, cx - wr, ry - 0.07f, (u, v, i) => { F.Shade(u + 1, v - 1, -12); F.Set(u, v, r == 0 ? Bone : BoneSh); });
            LineW(cx + 2 * Px, ry, cx + wr + Px, ry - 0.07f, (u, v, i) => { F.Shade(u + 1, v - 1, -12); F.Set(u, v, r == 0 ? Bone : BoneSh); });
        }
        // pelvis
        Each(cx - 0.2f, 2.4f, cx + 0.22f, 2.58f, (u, v, x, y) =>
        {
            float e = Mathf.Pow((x - cx) / 0.2f, 2) + Mathf.Pow((y - 2.49f) / 0.09f, 2);
            if (e > 1f) return;
            bool hole = Mathf.Pow((Mathf.Abs(x - cx) - 0.09f) / 0.045f, 2) + Mathf.Pow((y - 2.47f) / 0.04f, 2) < 1f;
            F.Set(u, v, hole ? C(30, 22, 26) : y > 2.53f ? Bone : BoneSh);
        });
        // feet
        F.Set(U(cx - 0.12f) - 1, V(1.61f), BoneSh); F.Set(U(cx - 0.12f) - 2, V(1.61f), BoneSh);
        F.Set(U(cx + 0.16f) + 1, V(1.63f), BoneSh); F.Set(U(cx + 0.16f) + 2, V(1.63f), BoneSh);
        // skull, slumped forward
        int su = U(cx) - 4, sv = V(3.34f);
        Skull(F, su, sv, true); Skull(F, su, sv, false);
        // chains from shackles
        foreach (float sx in new[] { cx - 0.58f, cx + 0.58f })
            LineW(sx, 4.02f, sx + (sx < cx ? 0.02f : -0.02f), 3.9f, (u, v, i) => F.Set(u, v, i % 2 == 0 ? IronLt : IronDk));
    }

    static void LadderAndShaft()
    {
        float rx = 0.78f, ry = 0.26f;
        // moonlight on the surrounding vault
        Each(LadderX - 1.4f, 4.2f, LadderX + 1.4f, Top, (u, v, x, y) =>
        {
            float d = Vector2.Distance(new Vector2(x, y), new Vector2(LadderX, 5.45f)) / 1.4f;
            if (d >= 1f) return;
            F.Blend(u, v, C(60, 66, 92), (1f - d) * 0.35f); SetLift(u, v, (1f - d) * 0.6f);
        });
        // shaft rising out of the ceiling
        Each(LadderX - rx, ShaftY, LadderX + rx, Top, (u, v, x, y) =>
        {
            float hw = rx * Mathf.Sqrt(0.62f), q = Mathf.Abs(x - LadderX) / hw;
            if (q > 1f) return;
            var c = Mix(C(66, 76, 104), C(40, 46, 66), q * q);
            c = Mix(c, C(78, 90, 120), Smooth(ShaftY + 0.1f, Top, y) * 0.5f);
            if ((v - V(ShaftY)) % 6 == 0) c = Add(c, -10);
            F.Set(u, v, c); SetLift(u, v, 1f);
        });
        // its rim
        Each(LadderX - rx, ShaftY - ry, LadderX + rx, ShaftY + ry, (u, v, x, y) =>
        {
            float e = Mathf.Pow((x - LadderX) / rx, 2) + Mathf.Pow((y - ShaftY) / ry, 2);
            if (e > 1f) return;
            if (e > 0.62f)
            {
                var c = Add(C(96, 86, 96), Noise(u, v, 93, 3) + (y < ShaftY ? 10 : -12));
                if (Mathf.Repeat(Mathf.Atan2((y - ShaftY) / ry, (x - LadderX) / rx) * 6f, 1f) < 0.1f) c = Mortar;
                F.Set(u, v, c); SetLift(u, v, 0.85f);
            }
            else { F.Set(u, v, Mix(C(70, 80, 110), C(46, 54, 76), (ShaftY - y) / ry * 0.5f + 0.5f)); SetLift(u, v, 1f); }
        });
        // ladder: shadow, rails, rungs, brackets
        float l = LadderX - 0.28f, r = LadderX + 0.28f, yTop = ShaftY + 0.12f;
        bool IsLadder(float x, float y)
        {
            if (y < WallBase || y > yTop) return false;
            if (Mathf.Abs(x - l) < 1.5f * Px || Mathf.Abs(x - r) < 1.5f * Px) return true;
            if (x < l || x > r) return false;
            for (int k = 0; k < 9; k++) { float ry0 = 1.85f + k * 0.45f; if (y >= ry0 && y < ry0 + 2 * Px) return true; }
            return false;
        }
        Each(l - 0.1f, WallBase, r + 0.12f, yTop, (u, v, x, y) => { if (!IsLadder(x, y) && IsLadder(x - 2 * Px, y + 2 * Px) && y < ShaftY - ry) F.Shade(u, v, -16); });
        Each(l - 2 * Px, WallBase, r + 2 * Px, yTop, (u, v, x, y) =>
        {
            if (!IsLadder(x, y)) return;
            Color32 c;
            bool rail = Mathf.Abs(x - l) < 1.5f * Px || Mathf.Abs(x - r) < 1.5f * Px;
            if (rail) { float d = x - (Mathf.Abs(x - l) < 1.5f * Px ? l : r); c = d < -0.5f * Px ? IronLt : d < 0.5f * Px ? Iron : IronDk; }
            else c = Mathf.Repeat(y - 1.85f, 0.45f) < Px ? IronDk : IronLt;   // rung: dark underside, lit top
            if (Rand(u, v, 94) < 0.12f) c = Mix(c, Rust, 0.55f);
            float moon = Smooth(4.2f, 5.6f, y);
            if (moon > 0) c = Mix(c, C(120, 128, 156), moon * 0.25f);
            F.Set(u, v, c); SetLift(u, v, moon * 0.75f);
        });
        foreach (float by in new[] { 2.2f, 3.6f, 5.0f })
            foreach (float bx in new[] { l - 3 * Px, r + 2 * Px })
                Each(bx, by, bx + Px, by + 3 * Px, (u, v, x, y) => F.Set(u, v, IronDk));
    }

    static void Culvert()
    {
        // damp stain on the wall above it
        Each(CulvertL, WallBase, CulvertR, WallBase + 0.8f, (u, v, x, y) =>
            F.Blend(u, v, C(40, 50, 40), MossField(u, v) * (1f - (y - WallBase) / 0.8f) * 0.4f));
        Each(CulvertL, CulvertBottom, CulvertR, CulvertTop, (u, v, x, y) =>
        {
            bool endL = x < CulvertL + 0.16f, endR = x > CulvertR - 0.16f;
            bool front = y < CulvertBottom + CopingH, back = y > CulvertTop - CopingH;
            Color32 c;
            if (front || back || endL || endR)
            {
                int bu = u + (back ? 12 : 0);
                c = Add(C(82, 66, 70), (int)(Rand(bu / 24, back ? 1 : 0, 95) * 12) - 6 + Noise(u, v, 96, 3));
                if ((front || back) && bu % 24 == 0) c = Mortar;
                if (front) { if (y > CulvertBottom + CopingH - Px) c = Add(c, 14); else if (y < CulvertBottom + Px) c = Add(c, -12); }
                else if (back) { if (y < CulvertTop - CopingH + Px) c = Add(c, 12); else if (y > CulvertTop - Px) c = Add(c, -14); }
                else if ((endL && x > CulvertL + 0.16f - Px) || (endR && x < CulvertR - 0.16f + Px)) c = Add(c, -14);
                if (MossField(u, v) > 0.62f && Rand(u, v, 97) < 0.6f) c = Mix(c, Moss, 0.55f);
            }
            else if (y > WaterLine)
            {   // the channel's back wall, small wet bricks with slime at the waterline
                int bv = v - VFirst(WaterLine), row = bv / 4, bu = u + (row % 2) * 4;
                c = bv % 4 == 0 || bu % 8 == 0 ? C(24, 18, 24) : Add(C(48, 40, 46), (int)(Rand(bu / 8, row, 98) * 10) - 5);
                c = Scale(c, Mathf.Lerp(0.7f, 1f, (y - WaterLine) / (CulvertTop - CopingH - WaterLine)));
                if (y < WaterLine + 0.07f) c = Mix(c, C(48, 66, 46), 0.7f);
            }
            else c = Add(C(16, 18, 22), Noise(u, v, 99, 2));
            F.Set(u, v, c);
        });
        // outfall arch with a grate, at the base of the wall
        const float ox = 59.25f, oy = WallBase + 0.32f, orr = 0.48f;
        bool InO(float x, float y, float g) => y >= WallBase && ((y <= oy && Mathf.Abs(x - ox) <= orr + g) || Vector2.Distance(new Vector2(x, y), new Vector2(ox, oy)) <= orr + g);
        Each(ox - orr - 0.2f, WallBase, ox + orr + 0.2f, oy + orr + 0.2f, (u, v, x, y) =>
        {
            if (InO(x, y, 0))
            {
                var c = Mix(C(16, 14, 18), Void, (y - WallBase) / (orr + 0.3f));
                if ((u - U(ox)) % 5 == 0) c = Rand(u, v, 100) < 0.15f ? Rust : Iron;
                if (Mathf.Abs(y - (WallBase + 0.25f)) < Px) c = IronDk;
                F.Set(u, v, c);
            }
            else if (InO(x, y, 0.17f))
            {
                var c = Add(C(84, 70, 72), Noise(u, v, 101, 3));
                if (Mathf.Repeat(Mathf.Atan2(y - oy, x - ox) * 7f, 1f) < 0.12f && y > oy) c = Mortar;
                if (InO(x, y - Px, 0) || InO(x + Px, y, 0) || InO(x - Px, y, 0)) c = Add(c, -16);
                c = Mix(c, MossDk, 0.25f);
                F.Set(u, v, c);
            }
        });
        // slime trickle from the outfall down into the channel
        Each(ox - 0.3f, CulvertTop - CopingH, ox + 0.3f, WallBase + 0.05f, (u, v, x, y) =>
        {
            if (Rand(u, 0, 102) < 0.6f) F.Blend(u, v, C(44, 62, 44), 0.6f);
        });
    }

    static void GateSlots(float g)
    {
        bool Skip(float y) => g >= CulvertL - 0.3f && g <= CulvertR + 0.3f && y > CulvertBottom - 0.1f && y < WallBase;
        // iron track plate along the gate line
        Each(g - 6 * Px, FloorFront + 0.08f, g + 6 * Px, WallBase - 0.04f, (u, v, x, y) =>
        {
            if (Skip(y)) return;
            var c = Add(C(46, 42, 50), Noise(u, v, 103, 3));
            if (Rand(u, v, 104) < 0.08f) c = Mix(c, Rust, 0.5f);
            if (x < g - 5 * Px) c = Add(c, 12); else if (x > g + 4.5f * Px) c = C(22, 18, 24);
            if (Mathf.Abs(Mathf.Repeat(y - SlotY0, SlotStep) - SlotStep * 0.5f) < 0.6f * Px && Mathf.Abs(x - g) > 4 * Px) c = IronLt;   // rivets
            F.Set(u, v, c);
        });
        for (int i = 0; i < SlotCount; i++)
        {
            float sy = SlotY0 + i * SlotStep;
            if (Skip(sy)) continue;
            Each(g - 4 * Px, sy - 2.5f * Px, g + 4 * Px, sy + 2.5f * Px, (u, v, x, y) =>
                F.Set(u, v, y > sy + 1.5f * Px ? C(40, 36, 44) : y < sy - 1.5f * Px ? C(96, 90, 100) : C(8, 6, 10)));
        }
    }

    // Worn floor paint, like the street's road markings.
    static void Paint(int u, int v, Color32 col, int seed)
    {
        if (!F.In(u, v)) return;
        float wear = Rand(u >> 3, v >> 2, seed) * 0.65f + Rand(u >> 1, v >> 1, seed + 7) * 0.35f;
        if (wear < 0.22f) return;
        F.Blend(u, v, col, wear < 0.34f ? 0.3f : 0.6f);
    }

    static void RitualCircle()
    {
        Vector2 c0 = RitualC;
        float E(float x, float y) => Mathf.Sqrt(Mathf.Pow((x - c0.x) / RitualRx, 2) + Mathf.Pow((y - c0.y) / RitualRy, 2));
        Each(c0.x - RitualRx - 0.1f, c0.y - RitualRy - 0.1f, c0.x + RitualRx + 0.1f, c0.y + RitualRy + 0.1f, (u, v, x, y) =>
        {
            float e = E(x, y);
            bool ring = Mathf.Abs(e - 1f) * RitualRy < 1.5f * Px || Mathf.Abs(e - 0.84f) * RitualRy < 1f * Px || Mathf.Abs(e - 0.2f) * RitualRy < 1f * Px;
            if (!ring && e > 0.865f && e < 0.975f)
            {   // glyph band: little hashed 4x4 runes
                float ang = Mathf.Atan2((y - c0.y) / RitualRy, (x - c0.x) / RitualRx) + Mathf.PI;
                float slotF = ang / (2f * Mathf.PI) * 28f; int slot = Mathf.FloorToInt(slotF);
                float along = (slotF - slot) * 5f - 0.5f, across = (e - 0.865f) / 0.11f * 4f;
                int gx = Mathf.FloorToInt(along), gy = Mathf.FloorToInt(across);
                ring = gx >= 0 && gx < 4 && gy >= 0 && gy < 4 && ((Hash(slot, 0, 105) >> (gy * 4 + gx)) & 1) == 1;
            }
            if (ring) Paint(u, v, Ritual, 106);
        });
        var pts = new Vector2[5];
        for (int k = 0; k < 5; k++)
        {
            float a = (90f + 72f * k) * Mathf.Deg2Rad;
            pts[k] = c0 + new Vector2(Mathf.Cos(a) * RitualRx * 0.84f, Mathf.Sin(a) * RitualRy * 0.84f);
        }
        for (int k = 0; k < 5; k++)
        {
            Vector2 a = pts[k], b = pts[(k + 2) % 5];
            LineW(a.x, a.y, b.x, b.y, (u, v, i) => { Paint(u, v, Ritual, 107); Paint(u, v + 1, Ritual, 108); });
        }
        // melted candle stubs at the star's points
        for (int k = 0; k < 5; k++)
        {
            float a = (90f + 72f * k) * Mathf.Deg2Rad;
            int cu = U(c0.x + Mathf.Cos(a) * RitualRx * 1.08f), cv = V(c0.y + Mathf.Sin(a) * RitualRy * 1.08f);
            for (int du = -2; du <= 3; du++) F.Blend(cu + du, cv - 1, C(150, 136, 110), 0.6f);
            for (int dv = 0; dv < 3 + k % 2; dv++) for (int du = 0; du < 2; du++) F.Set(cu + du, cv + dv, du == 0 ? C(176, 162, 132) : C(138, 124, 102));
            F.Set(cu, cv + 3 + k % 2, C(30, 22, 20));
        }
    }

    static void Puddles()
    {
        var list = new (float x, float y, float rx, float ry, int seed, bool moon)[]
        {
            (5.8f, -1.2f, 0.6f, 0.18f, 2, false), (12.6f, -3.6f, 0.9f, 0.26f, 1, false), (35.4f, -4.3f, 0.7f, 0.2f, 3, false),
            (46.5f, -1.8f, 1.1f, 0.3f, 4, false), (55.0f, -4.0f, 0.6f, 0.18f, 5, false), (65.6f, -3.0f, 0.8f, 0.22f, 6, false),
            (70.1f, 0.55f, 0.9f, 0.25f, 7, true),
        };
        foreach (var (sx, sy, rx, ry, seed, moon) in list)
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
            Each(sx - rx * 1.6f, sy - ry * 1.5f, sx + rx * 1.6f, sy + ry * 1.5f, (u, v, x, y) =>
            {
                if (!In(x, y)) return;
                bool rim = !In(x + Px, y) || !In(x - Px, y) || !In(x, y + Px) || !In(x, y - Px);
                F.Set(u, v, rim ? C(56, 52, 64) : Add(C(24, 24, 34), (int)((y - sy) / ry * -4)));
            });
            Color32 hi = moon ? C(110, 124, 160) : C(150, 96, 48), lo = moon ? C(76, 86, 116) : C(104, 66, 40);
            for (int k = 0; k < 5; k++)
            {
                float yy = sy + (Rand(seed, k, 23) - 0.5f) * ry * 0.9f, xx = sx + (Rand(seed, k, 24) - 0.5f) * rx * 1.2f;
                int len = 4 + (int)(Rand(seed, k, 25) * 10);
                for (int i = 0; i < len; i++)
                {
                    float x = xx + i * Px;
                    if (!In(x, yy) || !In(x, yy + Px)) continue;
                    F.Set(U(x), V(yy), i == 0 || i == len - 1 ? lo : hi);
                }
            }
        }
    }

    static void Cracks(System.Random rng)
    {
        for (int n = 0; n < 60; n++)
        {
            bool wall = n >= 44;
            float x = (float)(rng.NextDouble() * 74 + 1), y = wall ? (float)(WallBase + 0.4f + rng.NextDouble() * 2.6f) : (float)(FloorFront + 0.2f + rng.NextDouble() * 6.4f);
            float a = (float)(rng.NextDouble() * Mathf.PI * 2);
            int len = rng.Next(16, 50);
            for (int i = 0; i < len; i++)
            {
                a += (float)(rng.NextDouble() - 0.5) * 0.9f;
                if (wall) a = Mathf.Lerp(a, -Mathf.PI / 2, 0.15f);
                x += Mathf.Cos(a) * Px; y += Mathf.Sin(a) * Px;
                if (!wall && (y > WallBase - Px || y < FloorFront)) break;
                F.Shade(U(x), V(y), -16);
                if (rng.NextDouble() < 0.05)
                {
                    float b = a + 1.2f;
                    for (int j = 0; j < 6; j++) F.Shade(U(x + Mathf.Cos(b) * Px * j), V(y + Mathf.Sin(b) * Px * j), -12);
                }
            }
        }
    }

    static void FloorBones(System.Random rng)
    {
        bool Blocked(float x, float y)
        {
            foreach (float g in GateXs) if (Mathf.Abs(x - g) < 0.35f) return true;
            if (x > CulvertL - 0.2f && x < CulvertR + 0.2f && y > CulvertBottom - 0.15f) return true;
            if (x < 4f && y > WallBase - 0.5f) return true;
            float e = Mathf.Pow((x - RitualC.x) / RitualRx, 2) + Mathf.Pow((y - RitualC.y) / RitualRy, 2);
            return e < 1.1f && rng.NextDouble() < 0.85;
        }
        for (int n = 0; n < 110; n++)
        {
            float x = (float)(4.5 + rng.NextDouble() * 71), y = (float)(FloorFront + 0.25 + rng.NextDouble() * 6.5);
            bool oss = x > 20f && x < 40f;
            if (!oss && rng.NextDouble() < 0.6) continue;
            if (Blocked(x, y)) continue;
            float ang = (float)(rng.NextDouble() * Mathf.PI), len = 5 + (float)rng.NextDouble() * 5;
            float px0 = x * PPU, py0 = (y - Y0) * PPU, px1 = px0 + Mathf.Cos(ang) * len, py1 = py0 + Mathf.Sin(ang) * len * 0.7f;
            BoneAt(F, px0, py0, px1, py1, true); BoneAt(F, px0, py0, px1, py1, false, 0.9f);
        }
        for (int n = 0; n < 22; n++)
        {
            float x = (float)(4.5 + rng.NextDouble() * 71), y = (float)(FloorFront + 0.3 + rng.NextDouble() * 6.3);
            if (!(x > 20f && x < 40f) && rng.NextDouble() < 0.55) continue;
            if (Blocked(x, y)) continue;
            Skull(F, U(x), V(y), true); Skull(F, U(x), V(y), false, rng.NextDouble() < 0.5, 0.9f);
        }
        // bones heaped against the wall base in the ossuary
        foreach (float hx in new[] { 21.6f, 26.2f, 28.9f, 36.4f, 38.6f })
        {
            for (int k = 0; k < 9; k++)
            {
                float x = hx + (float)(rng.NextDouble() - 0.5) * 0.7f, y = WallBase - 0.12f - (float)rng.NextDouble() * 0.25f;
                float ang = (float)(rng.NextDouble() * Mathf.PI), len = 5 + (float)rng.NextDouble() * 4;
                float px0 = x * PPU, py0 = (y - Y0) * PPU;
                BoneAt(F, px0, py0, px0 + Mathf.Cos(ang) * len, py0 + Mathf.Sin(ang) * len * 0.6f, true);
                BoneAt(F, px0, py0, px0 + Mathf.Cos(ang) * len, py0 + Mathf.Sin(ang) * len * 0.6f, false, 0.92f);
            }
            Skull(F, U(hx) - 4, V(WallBase - 0.2f), true); Skull(F, U(hx) - 4, V(WallBase - 0.2f), false, hx > 30f, 0.92f);
        }
    }

    static Canvas PaintFloor()
    {
        F = new Canvas((int)(Len * PPU), 12 * PPU);
        Lift = new float[F.W * F.H]; WebMask = new bool[F.W * F.H];
        for (int v = 0; v < F.H; v++) for (int u = 0; u < F.W; u++)
            F.Px[v * F.W + u] = v < VFront ? LedgeTexel(u, v) : v < VWall ? FloorTexel(u, v) : WallTexel(u, v);

        // vault: wall arches between pilasters (and past both ends of the hall)
        var edges = new List<float> { -0.8f }; edges.AddRange(Pilasters); edges.Add(78.8f);
        for (int i = 0; i + 1 < edges.Count; i++) Formeret(edges[i], edges[i + 1]);
        foreach (float p in Pilasters) Pilaster(p);

        StairArch();
        Skeleton(7.0f);
        Alcove(12.2f, "cell");
        Banner(17.4f);
        Alcove(22.5f, "skulls"); SkullNiche(22.5f - 1.45f, 3.75f); SkullNiche(22.5f + 1.45f, 3.75f);
        Alcove(27.5f, "skulls"); SkullNiche(27.5f - 1.45f, 3.75f); SkullNiche(27.5f + 1.45f, 3.75f);
        Banner(32.5f); SkullNiche(32.5f - 1.55f, 2.2f); SkullNiche(32.5f + 1.55f, 2.2f);
        Alcove(37.5f, "skulls"); SkullNiche(37.5f - 1.45f, 3.75f); SkullNiche(37.5f + 1.45f, 3.75f);
        Alcove(42.75f, "cobweb");
        Banner(48.25f);
        Alcove(53.75f, "cell");
        Banner(64.5f);
        Alcove(74.6f, "candle", 0.5f);
        Culvert();
        LadderAndShaft();

        var rng = new System.Random(2077);
        Cracks(rng);
        RitualCircle();
        Puddles();
        foreach (float g in GateXs) GateSlots(g);
        FloorBones(rng);

        // the vault fades to black overhead
        for (int v = VWall; v < F.H; v++)
        {
            float y = Y(v), f = y < 4.3f ? 1f : 1f - Smooth(4.3f, 5.95f, y);
            for (int u = 0; u < F.W; u++)
            {
                int i = v * F.W + u;
                float fi = Mathf.Lerp(WebMask[i] ? f * 0.55f : f, 1f, Lift[i]);
                if (fi < 0.999f) F.Px[i] = Scale(F.Px[i], fi);
            }
        }
        return F;
    }

    // ---------------- Props (pivot at the ground point) ----------------
    static Canvas Pillar()
    {
        var cv = new Canvas(32, 176);
        Color32 dark = C(52, 40, 48), mid = C(84, 68, 72), light = C(124, 106, 104);
        Color32 Cyl(int x, int x0, int w) { float t = (x - x0 + 0.5f) / w, s = 1f - Mathf.Abs(t - 0.32f) * 1.9f; return s > 0.5f ? Mix(mid, light, (s - 0.5f) * 2f) : Mix(dark, mid, s * 2f); }
        for (int y = 0; y < 12; y++) for (int x = 0; x < 32; x++)
        {
            bool upper = y >= 6; if (upper && (x < 2 || x > 29)) continue;
            var c = Add(upper ? C(88, 72, 76) : C(80, 64, 68), Noise(x, y, 110, 3));
            if (y == 5 || y == 11) c = Add(c, 18); else if (y == 0 || y == 6) c = Add(c, -14);
            if (x < (upper ? 4 : 2)) c = Add(c, 12); else if (x > (upper ? 27 : 29)) c = Add(c, -16);
            if (MossField(x, y) > 0.62f && Rand(x, y, 111) < 0.6f) c = Mix(c, MossDk, 0.5f);
            cv.Set(x, y, c);
        }
        for (int y = 12; y < 150; y++)
        {
            int j = (y - 12) % 18;
            for (int x = 3; x <= 28; x++)
            {
                Color32 c;
                if (x == 8 || x == 23) c = C(36, 28, 34);
                else if (x >= 9 && x <= 22) c = Cyl(x, 9, 14);
                else if (x >= 4 && x <= 7) c = Cyl(x, 4, 4);
                else if (x >= 24 && x <= 27) c = Cyl(x, 24, 4);
                else continue;
                c = Add(c, Noise(x, y, 112, 3));
                if (j == 0) c = Add(c, -22); else if (j == 1) c = Add(c, 8);
                if (Rand(x >> 1, y >> 1, 113) < 0.04f) c = Add(c, -12);
                if (y < 40 && MossField(x, y) > 0.66f && Rand(x, y, 114) < 0.5f) c = Mix(c, MossDk, 0.45f);
                cv.Set(x, y, c);
            }
        }
        for (int y = 150; y < 164; y++) for (int x = 1; x <= 30; x++)
        {
            int ry = y - 150; if (ry < 2 && (x < 3 || x > 28)) continue;
            var c = Add(C(92, 76, 80), Noise(x, y, 115, 3));
            if (ry < 2) c = Add(c, -24);
            else if (((x >> 2) + (y >> 2)) % 2 == 0) c = Add(c, (x & 3) < 2 ? 12 : -10);
            if (x < 4) c = Add(c, 10); else if (x > 27) c = Add(c, -14);
            cv.Set(x, y, c);
        }
        for (int y = 164; y < 170; y++) for (int x = 0; x < 32; x++)
            cv.Set(x, y, Add(C(96, 80, 84), (y == 169 ? 16 : y == 164 ? -18 : 0) + (x < 2 ? 10 : x > 29 ? -14 : 0) + Noise(x, y, 116, 2)));
        for (int y = 170; y < 176; y++) for (int x = 0; x < 32; x++)
        {
            int d = y - 170;
            if (x >= 13 - d && x <= 18 + d) continue;    // two ribs springing apart
            cv.Set(x, y, Scale(Add(C(90, 74, 78), Noise(x, y, 117, 3)), 0.75f - d * 0.06f));
        }
        cv.OutlineEdges();
        return cv;
    }

    static Canvas Candelabra()
    {
        var cv = new Canvas(24, 56);
        void Iron(int x, int y, int tone) => cv.Set(x, y, tone > 0 ? IronLt : tone == 0 ? DungeonArt.Iron : IronDk);
        Line(2.5f, 0.5f, 10.5f, 8.5f, (x, y, i) => { Iron(x, y, 0); Iron(x, y + 1, 1); });
        Line(21.5f, 0.5f, 13.5f, 8.5f, (x, y, i) => { Iron(x, y, -1); Iron(x, y + 1, 0); });
        cv.Rect(1, 0, 3, 0, IronDk); cv.Rect(20, 0, 22, 0, IronDk); cv.Rect(11, 0, 12, 2, DungeonArt.Iron);
        for (int y = 3; y <= 41; y++) { Iron(11, y, 1); Iron(12, y, -1); }
        foreach (var (y0, y1, x0, x1) in new[] { (12, 14, 9, 14), (24, 25, 10, 13), (34, 35, 7, 16) })
            for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++) Iron(x, y, y == y1 ? 1 : x < 11 ? 0 : -1);
        Line(11, 36.5f, 5.5f, 37.5f, (x, y, i) => Iron(x, y, 0)); Line(5.5f, 37.5f, 4.5f, 40.5f, (x, y, i) => Iron(x, y, 1));
        Line(12, 36.5f, 18.5f, 37.5f, (x, y, i) => Iron(x, y, -1)); Line(18.5f, 37.5f, 19.5f, 40.5f, (x, y, i) => Iron(x, y, 0));
        foreach (var (x0, x1, y) in new[] { (2, 6, 40), (9, 14, 42), (17, 21, 40) })
        { for (int x = x0; x <= x1; x++) { Iron(x, y, -1); Iron(x, y + 1, 1); } }
        Color32 wax = C(196, 180, 150), waxSh = C(150, 134, 110);
        foreach (var (x0, y0, h) in new[] { (3, 42, 7), (10, 44, 8), (18, 42, 6) })
        {
            for (int y = y0; y < y0 + h; y++) for (int x = x0; x < x0 + 3; x++) cv.Set(x, y, x == x0 ? wax : waxSh);
            cv.Set(x0 - 1, y0 + 1, waxSh); cv.Set(x0 + 3, y0 + 2, waxSh); cv.Set(x0 + 3, y0 + 1, waxSh);
            int ty = y0 + h;
            cv.Set(x0 + 1, ty, C(30, 22, 20));
            cv.Set(x0 + 1, ty + 1, C(255, 160, 50)); cv.Set(x0, ty + 1, C(220, 90, 30)); cv.Set(x0 + 2, ty + 1, C(220, 90, 30));
            cv.Set(x0 + 1, ty + 2, C(255, 224, 120)); cv.Set(x0 + 1, ty + 3, C(255, 244, 190));
        }
        cv.OutlineEdges();
        return cv;
    }

    static Canvas Sarcophagus()
    {
        var cv = new Canvas(72, 46);
        Color32 st = C(84, 70, 74);
        for (int y = 0; y < 5; y++) for (int x = 0; x < 72; x++) cv.Set(x, y, Add(C(66, 52, 58), (y == 4 ? 14 : 0) + Noise(x, y, 120, 3)));
        for (int y = 5; y < 27; y++) for (int x = 3; x < 69; x++)
        {
            var c = Add(st, Noise(x, y, 121, 3) + (x < 5 ? 10 : x > 66 ? -14 : 0));
            if (y < 9 && MossField(x, y) > 0.6f && Rand(x, y, 122) < 0.6f) c = Mix(c, MossDk, 0.5f);
            cv.Set(x, y, c);
        }
        foreach (var (x0, x1) in new[] { (8, 24), (28, 43), (47, 63) })
        {
            for (int y = 9; y <= 23; y++) for (int x = x0; x <= x1; x++)
            {
                var c = Add(cv.Get(x, y), -10);
                if (y == 23 || x == x0) c = Add(c, -14); else if (y == 9 || x == x1) c = Add(c, 14);
                cv.Set(x, y, c);
            }
            if (x0 == 28) Skull(cv, 32, 12, false, false, 0.62f);
            else
            {   // carved pointed arches
                int mx = (x0 + x1) / 2;
                for (int k = -1; k <= 1; k += 2)
                {
                    int ax = mx + k * 4;
                    for (int y = 11; y <= 18; y++) { cv.Shade(ax - 2, y, -14); cv.Shade(ax + 2, y, -14); }
                    cv.Shade(ax - 1, 19, -14); cv.Shade(ax + 1, 19, -14); cv.Shade(ax, 20, -14);
                }
            }
        }
        for (int y = 26; y < 29; y++) for (int x = 1; x < 71; x++) cv.Set(x, y, Add(C(92, 78, 82), (y == 28 ? 16 : y == 26 ? -20 : 0) + Noise(x, y, 123, 2)));
        // lid pushed aside: a dark gap at the left end
        for (int y = 29; y < 41; y++) for (int x = 2; x < 72; x++)
        {
            int ry = y - 29, gapEdge = 9 - ry / 2;
            Color32 c;
            if (x < gapEdge) c = x < 4 || ry > 9 ? Add(C(80, 66, 70), x < 3 ? 10 : 0) : Void;
            else c = Add(C(98, 84, 86), -ry + Noise(x, y, 124, 3));
            if (x >= gapEdge && x <= gapEdge + 1) c = Add(c, 10);
            if (x >= 14 && x <= 64 && ry >= 4 && ry <= 6) c = Add(c, ry == 6 ? 12 : ry == 4 ? -12 : 6);   // effigy cross
            if (x >= 21 && x <= 23 && ry >= 1 && ry <= 9) c = Add(c, x == 21 ? 12 : x == 23 ? -12 : 6);
            if (y == 40) c = Add(c, 8);
            cv.Set(x, y, c);
        }
        // finger bones curling over the rim
        foreach (var (x, y) in new[] { (5, 33), (6, 34), (7, 34), (5, 31), (6, 31), (7, 32), (4, 30) }) cv.Set(x, y, Bone);
        var rng = new System.Random(31);
        for (int n = 0; n < 4; n++)
        {
            float x = 6 + (float)rng.NextDouble() * 60, y = 6 + (float)rng.NextDouble() * 30, a = -1.2f + (float)rng.NextDouble() * 0.6f;
            for (int i = 0; i < 9; i++) { a += (float)(rng.NextDouble() - 0.5) * 0.8f; x += Mathf.Cos(a); y += Mathf.Sin(a); cv.Shade((int)x, (int)y, -16); }
        }
        cv.OutlineEdges();
        return cv;
    }

    static Canvas BonePile()
    {
        var cv = new Canvas(40, 22);
        var rng = new System.Random(404);
        for (int n = 0; n < 38; n++)
        {
            float t = (float)rng.NextDouble(), x = 4 + t * 32, hMax = 15f * Mathf.Sin(t * Mathf.PI);
            float y = 1.5f + (float)rng.NextDouble() * Mathf.Max(1f, hMax - 3f);
            float a = (float)(rng.NextDouble() * Mathf.PI), len = 5 + (float)rng.NextDouble() * 4;
            float dim = 0.7f + 0.3f * (y / 16f) + (float)rng.NextDouble() * 0.1f;
            float x1 = Mathf.Clamp(x + Mathf.Cos(a) * len, 1, 38), y1 = Mathf.Clamp(y + Mathf.Sin(a) * len * 0.6f, 1, 20);
            BoneAt(cv, x, y, x1, y1, true); BoneAt(cv, x, y, x1, y1, false, dim);
        }
        Skull(cv, 7, 6, false, true, 0.95f); Skull(cv, 21, 12, false, false, 1f); Skull(cv, 28, 3, false, false, 0.85f);
        cv.OutlineEdges();
        return cv;
    }

    // ---------------- Gate bar, flames, sconce ----------------
    static Canvas GateBar()
    {
        var cv = new Canvas(6, 80);
        Color32[] shaft = { Outline, Iron, IronLt, Iron, IronDk, Outline };
        for (int y = 0; y < 70; y++) for (int x = 0; x < 6; x++) cv.Set(x, y, shaft[x]);
        for (int x = 0; x < 6; x++) { cv.Set(x, 70, x == 0 || x == 5 ? Outline : IronDk); cv.Set(x, 71, x == 0 || x == 5 ? Outline : C(120, 114, 124)); }
        int[][] tip = { new[] { 1, 4 }, new[] { 0, 5 }, new[] { 0, 5 }, new[] { 1, 4 }, new[] { 1, 4 }, new[] { 2, 3 }, new[] { 2, 3 }, new[] { 2, 2 } };
        for (int r = 0; r < tip.Length; r++)
            for (int x = tip[r][0]; x <= tip[r][1]; x++)
            {
                bool edge = x == tip[r][0] || x == tip[r][1];
                cv.Set(x, 72 + r, edge && tip[r][1] - tip[r][0] > 1 ? Outline : x <= 2 ? C(128, 122, 132) : IronDk);
            }
        return cv;
    }

    static Canvas Flame(int k)
    {
        var cv = new Canvas(10, 16);
        float[] sway = { -1.4f, 0.3f, 1.3f }; float[] height = { 15f, 13f, 16f };
        for (int y = 0; y < 16; y++) for (int x = 0; x < 10; x++)
        {
            float ty = y / height[k];
            if (ty > 1f) continue;
            float cx = 5f + ty * ty * sway[k];
            float hw = 4.4f * Mathf.Pow(Mathf.Sin(Mathf.PI * Mathf.Min(1f, 0.25f + ty * 0.85f)), 0.8f) * (1f + 0.12f * Mathf.Sin(y * 0.9f + k * 2.1f));
            if (y < 2) hw = Mathf.Min(hw, 2.6f + y);
            float d = Mathf.Abs(x + 0.5f - cx) / Mathf.Max(0.5f, hw);
            if (d > 1f) continue;
            if (ty > 0.6f && Rand(x, y, 130 + k) < (ty - 0.6f) * 1.2f) continue;   // ragged tongues
            float heat = (1f - d) * (1f - ty * 0.75f);
            Color32 c = heat > 0.6f ? C(255, 240, 170) : heat > 0.4f ? C(255, 196, 80) : heat > 0.2f ? C(240, 124, 34) : C(196, 62, 22);
            cv.Set(x, y, c);
        }
        return cv;
    }

    static Canvas Sconce()
    {
        var cv = new Canvas(12, 20);
        for (int y = 0; y <= 8; y++) for (int x = 4; x <= 7; x++) cv.Set(x, y, x == 4 ? IronLt : x == 7 ? IronDk : Iron);
        cv.Set(5, 2, IronLt); cv.Set(6, 6, IronLt);
        for (int y = 9; y <= 11; y++) { cv.Set(5, y, IronLt); cv.Set(6, y, IronDk); }
        foreach (var (y, x0, x1) in new[] { (11, 4, 7), (12, 3, 8), (13, 2, 9), (14, 2, 9) })
            for (int x = x0; x <= x1; x++) cv.Set(x, y, y == 14 ? IronLt : (x - x0) % 2 == 0 ? Iron : IronDk);
        for (int y = 15; y <= 19; y++) for (int x = 4; x <= 7; x++)
            cv.Set(x, y, y == 19 ? C(160, 70, 30) : (y + x) % 3 == 0 ? C(84, 60, 40) : C(52, 36, 28));
        cv.Set(3, 15, IronDk); cv.Set(8, 15, IronDk); cv.Set(3, 16, IronDk); cv.Set(8, 16, IronDk);
        cv.OutlineEdges();
        cv.Set(5, 19, C(200, 96, 36)); cv.Set(6, 19, C(200, 96, 36));
        return cv;
    }

    // ---------------- Water and moonlight ----------------
    static readonly int WaterV0 = 198, WaterH = 35;   // floor texel rows covered by the strip (world y 0.1875 .. 1.28125)
    static Canvas Water(int k)
    {
        var cv = new Canvas((int)((CulvertR - CulvertL) * PPU), WaterH);
        for (int j = 0; j < WaterH; j++) for (int i = 0; i < cv.W; i++)
        {
            float x = CulvertL + (i + 0.5f) / PPU, y = Y(WaterV0 + j);
            if (y < CulvertBottom + CopingH || y > WaterLine || x < CulvertL + 0.16f || x > CulvertR - 0.16f) continue;
            float depth = (y - CulvertBottom - CopingH) / (WaterLine - CulvertBottom - CopingH);
            var c = Mix(C(26, 38, 40), C(34, 48, 48), depth);
            c = Add(c, Noise(i >> 2, j, 140, 2));
            int xs = ((i - 16 * k) % 48 + 48) % 48;           // the ripple pattern scrolls 16 px a frame and loops every 3
            int cell = xs / 8, inCell = xs % 8;
            if (Rand(cell, j, 141) < 0.22f && inCell < 2 + (int)(Rand(cell, j, 142) * 4)) c = C(62, 86, 84);
            else if (Rand(xs, j, 143) < 0.02f) c = C(96, 116, 104);
            if (y > WaterLine - Px) c = C(56, 74, 68);          // meniscus at the waterline
            if (y < CulvertBottom + CopingH + 2 * Px) c = Add(c, -10);   // under the front coping
            c.a = 232;
            cv.Set(i, j, c);
        }
        return cv;
    }

    static Canvas MoonShaft()
    {
        var cv = new Canvas(80, 160);
        int[] bayer = { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };
        const float poolY = 12f, poolRx = 34f, poolRy = 10f;
        for (int y = 0; y < 160; y++) for (int x = 0; x < 80; x++)
        {
            float fy = (y + 0.5f) / 160f;
            float hw = Mathf.Lerp(29f, 17f, fy);
            float t = Mathf.Abs(x + 0.5f - 40f) / hw;
            float beam = (1f - Smooth(0.45f, 1f, t)) * Smooth(1f, 0.86f, fy) * Mathf.Lerp(0.55f, 1f, Smooth(0f, 0.3f, fy)) * 0.3f;
            beam *= 0.85f + 0.3f * Rand(x >> 1, 0, 150);       // faint vertical streaks
            float e = Mathf.Pow((x + 0.5f - 40f) / poolRx, 2) + Mathf.Pow((y + 0.5f - poolY) / poolRy, 2);
            float pool = e < 1f ? Mathf.Pow(1f - e, 0.7f) * 0.42f : 0f;
            float a = Mathf.Max(beam, pool);
            // quantise to 16 steps with ordered dither so it stays pixel art
            float q = a * 16f + (bayer[(y & 3) * 4 + (x & 3)] / 16f - 0.5f);
            int step = Mathf.Clamp(Mathf.RoundToInt(q), 0, 16);
            if (step == 0) continue;
            cv.Set(x, y, new Color32(255, 255, 255, (byte)(step * 255 / 16)));
        }
        var rng = new System.Random(77);
        for (int n = 0; n < 16; n++)
        {   // dust motes
            int y = 20 + rng.Next(130), x = 40 + (int)((rng.NextDouble() - 0.5) * 2 * Mathf.Lerp(26f, 15f, y / 160f));
            cv.Set(x, y, new Color32(255, 255, 255, 150));
        }
        return cv;
    }

    // ---------------- Manhole pieces (exact copy of StreetStage's painted cover) ----------------
    const float MhX = -1.0f, MhY = -3.35f, MhR = 0.42f;
    static int SU(float x) => Mathf.FloorToInt((x + 10f) * PPU);
    static int SV(float y) => Mathf.FloorToInt((y + 6f) * PPU);

    // Replays StreetStage.PaintStreet's manhole loop (same float steps), keyed by street texel.
    static Dictionary<(int, int), (Color32 c, float d, float y)> ManholeTexels()
    {
        var o = new Dictionary<(int, int), (Color32, float, float)>();
        float px = 1f / PPU, cx = MhX, cy = MhY, r = MhR;
        for (float y = cy - r; y <= cy + r; y += px) for (float x = cx - r; x <= cx + r; x += px)
        {
            float d = Mathf.Sqrt(Mathf.Pow(x - cx, 2) + Mathf.Pow((y - cy) / 0.8f, 2));
            if (d > r) continue;
            Color32 c = d > r - 1.5f * px ? C(20, 16, 22) : d > r - 3f * px ? C(70, 62, 70) : C(48, 42, 50);
            if (d < r - 4f * px && (Mathf.Repeat((x - cx) * 32, 5) < 1 || Mathf.Repeat((y - cy) * 32, 4) < 1)) c = C(36, 31, 38);
            if (d < r - 4f * px && Rand(Mathf.FloorToInt(x * 32), Mathf.FloorToInt(y * 32), 14) < 0.06f) c = C(80, 56, 46);
            o[(SU(x), SV(y))] = (c, d, y);
        }
        return o;
    }

    static string Manhole()
    {
        var tex = ManholeTexels();
        int u0 = int.MaxValue, v0 = int.MaxValue, u1 = int.MinValue, v1 = int.MinValue;
        foreach (var (u, v) in tex.Keys) { u0 = Mathf.Min(u0, u); v0 = Mathf.Min(v0, v); u1 = Mathf.Max(u1, u); v1 = Mathf.Max(v1, v); }
        int w = u1 - u0 + 1, h = v1 - v0 + 1;
        // The pivot sits on the hole centre, so a transform at world (-1.0, -3.35) lines the texels up with Street.png's.
        Vector2 Pivot(int bu, int bv, int pw, int ph) => new((MhX - (-10f + bu / (float)PPU)) / (pw / (float)PPU), (MhY - (-6f + bv / (float)PPU)) / (ph / (float)PPU));
        var pivot = Pivot(u0, v0, w, h);

        // Street.png is the ground truth when it exists: copy its texels and report any drift from the replay.
        Color32[] street = null; int sw = 0;
        if (File.Exists(StreetPng))
        {
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false); t.LoadImage(File.ReadAllBytes(StreetPng));
            street = t.GetPixels32(); sw = t.width; Object.DestroyImmediate(t);
        }
        var cover = new Canvas(w, h); var hole = new Canvas(w, h);
        int mismatch = 0;
        foreach (var kv in tex)
        {
            var (u, v) = kv.Key; var (c, d, y) = kv.Value;
            var sc = street != null ? street[v * sw + u] : c;
            if (street != null && !sc.Equals(c)) mismatch++;
            cover.Set(u - u0, v - v0, sc);
            float px = 1f / PPU;
            Color32 hc;
            if (d > MhR - 3f * px) hc = sc;                      // the same two-tone rim
            else
            {   // dark shaft: far wall faintly lit, near wall black, the top rungs of a ladder on the far side
                float ty = Mathf.Clamp01((y - MhY) / (MhR * 0.8f) * 0.5f + 0.5f);
                hc = Mix(C(8, 6, 10), C(30, 24, 32), ty * ty);
                float x = -10f + (u + 0.5f) / PPU, yy = -6f + (v + 0.5f) / PPU;
                float fade = Mathf.Clamp01((yy - (MhY - 0.12f)) / 0.3f);
                bool rail = Mathf.Abs(Mathf.Abs(x - MhX) - 0.13f) < 0.75f * px;
                bool inRails = Mathf.Abs(x - MhX) < 0.13f;
                float rungPhase = Mathf.Repeat(yy - (MhY - 0.09f), 0.14f);
                if (fade > 0 && (rail || (inRails && rungPhase < 2f * px)))
                    hc = Mix(hc, rail ? C(70, 62, 70) : rungPhase < px ? C(46, 40, 48) : C(84, 76, 84), fade);
            }
            hole.Set(u - u0, v - v0, hc);
        }

        // Mask: inner ellipse (rx 0.36, ry 0.29) joined with a 3x3u rectangle above the centre line, on the street's grid.
        int mu0 = SU(MhX - 1.5f), mu1 = SU(MhX + 1.5f) - 1, mv0 = SV(MhY - 0.29f), mv1 = SV(MhY + 3f) - 1;
        while (-6f + (mv1 + 1.5f) / PPU <= MhY + 3f) mv1++;
        int mw = mu1 - mu0 + 1, mh = mv1 - mv0 + 1;
        var mask = new Canvas(mw, mh);
        for (int v = mv0; v <= mv1; v++) for (int u = mu0; u <= mu1; u++)
        {
            float x = -10f + (u + 0.5f) / PPU, y = -6f + (v + 0.5f) / PPU;
            bool ell = Mathf.Pow((x - MhX) / 0.36f, 2) + Mathf.Pow((y - MhY) / 0.29f, 2) <= 1f;
            bool rect = y >= MhY && y <= MhY + 3f && Mathf.Abs(x - MhX) <= 1.5f;
            if (ell || rect) mask.Set(u - mu0, v - mv0, new Color32(255, 255, 255, 255));
        }
        var mpivot = Pivot(mu0, mv0, mw, mh);

        var log = new System.Text.StringBuilder();
        log.Append(Write("ManholeCover", cover, pivot));
        log.Append(Write("ManholeHole", hole, pivot));
        log.Append(Write("ManholeMask", mask, mpivot));
        log.Append(street == null ? "  (Street.png not found: cover colours replayed from StreetStage's loop)\n"
                                  : $"  cover vs StreetStage replay: {tex.Count} texels, {mismatch} differ (Street.png used as source)\n");
        return log.ToString();
    }

    // ---------------- Assets ----------------
    static string Write(string name, Canvas cv, Vector2 pivot, Vector4 border = default)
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
        s.spriteBorder = border;
        imp.SetTextureSettings(s);
        imp.filterMode = FilterMode.Point; imp.mipmapEnabled = false;
        imp.textureCompression = TextureImporterCompression.Uncompressed;
        imp.maxTextureSize = Mathf.Max(32, Mathf.NextPowerOfTwo(Mathf.Max(cv.W, cv.H)));   // the floor is 2432 px wide
        imp.alphaIsTransparency = true;
        imp.SaveAndReimport();
        var b = border == default ? "" : $" border(L{border.x} B{border.y} R{border.z} T{border.w})";
        return $"{path}  {cv.W}x{cv.H}px ({cv.W / (float)PPU:0.###}x{cv.H / (float)PPU:0.###}u)  pivot ({pivot.x:0.#####}, {pivot.y:0.#####}){b}\n";
    }

    public static string BuildAssets()
    {
        Directory.CreateDirectory(Dir);
        var log = new System.Text.StringBuilder();
        log.Append(Write("DungeonFloor", PaintFloor(), Vector2.zero));
        F = null; Lift = null; WebMask = null;

        foreach (var (name, cv) in new[] { ("Pillar", Pillar()), ("Candelabra", Candelabra()), ("Sarcophagus", Sarcophagus()), ("BonePile", BonePile()) })
            log.Append(Write(name, cv, new Vector2(0.5f, 0f)));

        log.Append(Write("GateBar", GateBar(), new Vector2(0.5f, 0f), new Vector4(0, 0, 0, 10)));
        for (int k = 0; k < 3; k++) log.Append(Write($"TorchFlame_{k}", Flame(k), new Vector2(0.5f, 0f)));
        log.Append(Write("TorchSconce", Sconce(), new Vector2(0.5f, 19f / 20f)));   // pivot where the flame's base sits

        // Water strip: covers floor texel rows WaterV0.. so it sits on the floor's pixel grid; pivot puts a transform at (40, 0.2).
        float stripBottom = Y0 + WaterV0 / (float)PPU;
        var wPivot = new Vector2(0f, (CulvertBottom - stripBottom) / (WaterH / (float)PPU));
        for (int k = 0; k < 3; k++) log.Append(Write($"Water_{k}", Water(k), wPivot));

        log.Append(Write("MoonShaft", MoonShaft(), new Vector2(0.5f, 12f / 160f)));   // pivot on the pool's centre
        log.Append(Manhole());

        AssetDatabase.SaveAssets();
        log.Append($"gate slot centres: x {string.Join(", ", GateXs)} at y {SlotY0} + {SlotStep}*i (i 0..{SlotCount - 1}, skipping the culvert band)\n");
        return log.ToString();
    }
}

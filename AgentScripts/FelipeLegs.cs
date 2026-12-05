using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

// Felipe's walk and run art never moves his legs: every frame holds the same stride. This keeps each frame's
// upper body (arm swing, bob) and redraws the legs on a real gait cycle: two-bone IK legs in his baggy pants,
// half a cycle apart, the far leg darker, his own sneaker (cut from the sheet) rolling heel-to-toe.
// Walk: one foot always down. Run: short stance, a flight phase, a high heel kick behind.
//   Preview(path)  writes a strip of all 16 frames for inspection
//   All()          writes Assets/Sprites/Felipe/FelipeLegs_Sheet.png and points Felipe_Walk/Felipe_Run at it
// The original sheet is untouched; Revert() points the clips back at it.
public static class FelipeLegs
{
    const string SrcPath = "Assets/Sprites/FabulousFelipe_Full.png";
    const string OutPath = "Assets/Sprites/Felipe/FelipeLegs_Sheet.png";
    const string WalkClip = "Assets/Animations/Felipe/Felipe_Walk.anim";
    const string RunClip = "Assets/Animations/Felipe/Felipe_Run.anim";
    const int CW = 254, CH = 208;                // frame size on the source sheet
    const float PivotX = 127f, PivotY = 4f;      // source pivot (pixels from bottom-left)
    const int Ground = 203;                      // sole row, top-down within a frame

    static Texture2D src;
    static Dictionary<string, Sprite> sprites;

    // ---------- small helpers (frame-local, top-down coords) ----------
    class Img
    {
        public int w, h; public Color32[] p;
        public Img(int w, int h) { this.w = w; this.h = h; p = new Color32[w * h]; }
        public bool In(int x, int y) => x >= 0 && y >= 0 && x < w && y < h;
        public Color32 Get(int x, int y) => In(x, y) ? p[y * w + x] : new Color32(0, 0, 0, 0);
        public void Set(int x, int y, Color32 c) { if (In(x, y)) p[y * w + x] = c; }
    }

    static Img Frame(string name)
    {
        var r = sprites[name].rect; var o = new Img(CW, CH);
        for (int y = 0; y < CH; y++) for (int x = 0; x < CW; x++) o.p[y * CW + x] = src.GetPixel((int)r.x + x, (int)r.y + CH - 1 - y);
        return o;
    }

    static float Lum(Color32 c) => (0.3f * c.r + 0.59f * c.g + 0.11f * c.b) / 255f;
    static bool Skin(Color32 c) => c.a > 0 && c.r > 120 && c.r > c.g + 25 && c.g > c.b - 10 && c.r > c.b + 40;
    static bool Dark(Color32 c) => c.a > 0 && Mathf.Max(c.r, Mathf.Max(c.g, c.b)) < 45;
    static Color32 Scale(Color32 c, float k) => new((byte)Mathf.Clamp(c.r * k, 0, 255), (byte)Mathf.Clamp(c.g * k, 0, 255), (byte)Mathf.Clamp(c.b * k, 0, 255), c.a);
    static readonly Color32 Outline = new(18, 12, 22, 255);
    static bool Navy(Color32 c) => c.a > 0 && !Dark(c) && c.b >= c.r - 4 && Lum(c) < 0.4f;
    static bool NearWarm(Img f, int x, int y)
    {
        for (int dy = -2; dy <= 2; dy++) for (int dx = -2; dx <= 2; dx++)
        { var c = f.Get(x + dx, y + dy); if (c.a > 0 && !Dark(c) && c.r > c.b + 8) return true; }
        return false;
    }

    // ---------- the sneaker (from Walk_00's planted foot) ----------
    static Img shoe; static Vector2 shoeAnchor;   // anchor: the ankle, where the shin meets the shoe

    static void CutShoe()
    {
        var f = Frame("Walk_00");
        int x0 = 116, x1 = 164, y0 = 181, y1 = 205, w = x1 - x0, h = y1 - y0;
        // Everything in the foot's box that isn't the navy pants cuff, then the largest connected piece.
        bool Pants(Color32 c) => c.b >= c.g + 6 && Lum(c) < 0.33f && !Dark(c);
        var m = new bool[w * h];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) { var c = f.Get(x0 + x, y0 + y); m[y * w + x] = c.a > 0 && !Pants(c); }
        var lab = new int[w * h]; int best = 0, bestN = 0, n = 0;
        var st = new Stack<int>();
        for (int s0 = 0; s0 < m.Length; s0++)
        {
            if (!m[s0] || lab[s0] != 0) continue;
            n++; int cnt = 0; lab[s0] = n; st.Push(s0);
            while (st.Count > 0)
            {
                int i = st.Pop(), x = i % w, y = i / w; cnt++;
                for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++)
                {
                    int nx = x + dx, ny = y + dy; if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                    int j = ny * w + nx; if (m[j] && lab[j] == 0) { lab[j] = n; st.Push(j); }
                }
            }
            if (cnt > bestN) { bestN = cnt; best = n; }
        }
        int minX = 999, maxX = -1, minY = 999, maxY = -1;
        for (int i = 0; i < m.Length; i++) if (lab[i] == best) { int x = i % w, y = i / w; minX = Mathf.Min(minX, x); maxX = Mathf.Max(maxX, x); minY = Mathf.Min(minY, y); maxY = Mathf.Max(maxY, y); }
        shoe = new Img(maxX - minX + 1, maxY - minY + 1);
        for (int i = 0; i < m.Length; i++) if (lab[i] == best) { int x = i % w, y = i / w; shoe.Set(x - minX, y - minY, f.Get(x0 + x, y0 + y)); }
        shoeAnchor = new Vector2(shoe.w * 0.34f, 3f);
    }

    // ---------- pants palette (sampled from the art) ----------
    static Color32 pBase, pHi, pLo;

    static void SamplePants()
    {
        var f = Frame("Walk_00"); var px = new List<Color32>();
        for (int y = 150; y < 182; y++) for (int x = 95; x < 160; x++)
        {
            var c = f.Get(x, y);
            if (c.a > 0 && c.b >= c.r && !Dark(c) && Lum(c) < 0.4f) px.Add(c);
        }
        px.Sort((a, b) => Lum(a).CompareTo(Lum(b)));
        pLo = px[(int)(px.Count * 0.2f)]; pBase = px[(int)(px.Count * 0.5f)]; pHi = px[(int)(px.Count * 0.88f)];
    }

    // ---------- body measurements per frame ----------
    // Waist: the lowest bare-belly row in the body's middle columns. Hip joint sits a little below it.
    static (int waist, int hipX) Measure(Img f)
    {
        var rows = new List<int>(); var cols = new List<int>();
        for (int x = 100; x <= 150; x++)
        {
            int low = -1;
            for (int y = 95; y < 150; y++) if (Skin(f.Get(x, y)) && Skin(f.Get(x, y - 1))) low = y;
            if (low > 0) { rows.Add(low); cols.Add(x); }
        }
        rows.Sort();
        int waist = rows.Count > 0 ? rows[rows.Count / 2] : 128;
        int hipX = cols.Count > 0 ? (int)cols.Average() : 125;
        return (waist, hipX);
    }

    // The bare belly: the big skin patch at the middle of the body. Its edges are where the arms are cut off.
    static (int l, int r, int top) Belly(Img f)
    {
        var lab = new int[CW * CH]; var st = new Stack<int>(); int n = 0;
        (int l, int r, int top, int cnt) best = (110, 145, 112, 0);
        for (int s0 = 0; s0 < lab.Length; s0++)
        {
            int sx = s0 % CW, sy = s0 / CW;
            if (sy < 95 || sy > 150 || lab[s0] != 0 || !Skin(f.p[s0])) continue;
            n++; lab[s0] = n; st.Push(s0);
            int cnt = 0, l = 999, r = -1, top = 999; float cxs = 0, cys = 0;
            while (st.Count > 0)
            {
                int i = st.Pop(), x = i % CW, y = i / CW; cnt++; cxs += x; cys += y;
                l = Mathf.Min(l, x); r = Mathf.Max(r, x); top = Mathf.Min(top, y);
                for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++)
                {
                    int nx = x + dx, ny = y + dy; if (!f.In(nx, ny) || ny < 95 || ny > 150) continue;
                    int j = ny * CW + nx; if (lab[j] == 0 && Skin(f.p[j])) { lab[j] = n; st.Push(j); }
                }
            }
            float cx = cxs / cnt, cy = cys / cnt;
            if (cnt > 120 && cx > 112 && cx < 148 && cy > 105 && cy < 135 && cnt > best.cnt) best = (l, r, top, cnt);
        }
        return (best.l, best.r, best.top);
    }

    // ---------- gait ----------
    struct Gait { public float stance, stride, lift, kick, hop, lean; public bool run, skip, heely; }
    // Skips: step, hop on the same foot (body airborne), the free knee lifting up in front. Bouncy, legs nearly straight.
    static readonly Gait WalkG = new() { heely = true, stride = 30f, lift = 22f };   // Heelys: glide on the heel wheels, toes up
    static readonly Gait RunG = new() { heely = true, stride = 40f, lift = 26f, run = true };
    // Skip (unused; kept for reference).
    static readonly Gait SkipWalk = new() { skip = true, stride = 46f, lift = 24f, hop = 7f };

    // Body height offset (px, + = down): dips as each foot takes the weight, rises on the passing step / in flight.
    static float Bob(Gait g, float p)
    {
        if (g.heely) return 0f;   // smooth glide
        if (g.skip)
        {
            // Each half cycle: land (low), then the hop lifts him (up = negative).
            float h = Mathf.Repeat(p * 2f, 1f);
            return -g.hop * Mathf.Sin(Mathf.PI * Mathf.Clamp01((h - 0.45f) / 0.55f));
        }
        return g.run ? 3f * Mathf.Cos(4f * Mathf.PI * (p - 0.18f)) : 2f * Mathf.Cos(4f * Mathf.PI * p);
    }
    // Arm swing away from the drawn pose (deg). At phase 0 the art already has the near arm back and far arm forward,
    // matching the near leg forward; half a cycle later the arms have swapped.
    static float ArmSwing(Gait g, float p) => g.skip || g.heely ? 0f : (g.run ? 24f : 14f) * (1f - Mathf.Cos(2f * Mathf.PI * p));

    static float Smooth(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }

    // Foot pose for a leg at phase p (0..1): ankle offset from the hip's x, height off the ground, shoe pitch (deg, + = toe down).
    static (float dx, float up, float pitch, bool planted) Foot(Gait g, float p)
    {
        p = Mathf.Repeat(p, 1f);
        float half = g.stride * 0.5f;
        if (g.skip)
        {
            if (p < 0.5f)
            {
                // Support: planted and sliding back under him, then the hop carries it off the ground, toe pointed.
                float q = p / 0.5f;
                return (Mathf.Lerp(half, -half, q), 0f, 40f * Smooth((q - 0.5f) / 0.5f), true);
            }
            // Free leg: the knee pops up in front, then the foot reaches forward to land.
            float sw = (p - 0.5f) / 0.5f;
            // Swings through from well behind (heel flicked up) to high and out in front, then drops to land.
            return (Mathf.Lerp(-half, half, Smooth(Mathf.Pow(sw, 0.75f))), g.lift * Mathf.Sin(Mathf.PI * Mathf.Pow(sw, 0.7f)), Mathf.Lerp(45f, -10f, Smooth(sw)), false);
        }
        if (p < g.stance)
        {
            float q = p / g.stance;
            float pitch = g.run ? Mathf.Lerp(-6f, 30f, Smooth((q - 0.4f) / 0.6f)) : Mathf.Lerp(-10f, 0f, Smooth(q / 0.15f)) + 26f * Smooth((q - 0.68f) / 0.32f);
            return (Mathf.Lerp(half, -half, q), 0f, pitch, true);
        }
        float s = (p - g.stance) / (1f - g.stance);
        if (!g.run)
        {
            float x = Mathf.Lerp(-half, half, Smooth(s));
            return (x, g.lift * Mathf.Sin(Mathf.PI * s), Mathf.Lerp(26f, -12f, Smooth(s)), false);
        }
        // Run: the heel kicks up behind first, then the knee drives the foot forward and down.
        float xr = Mathf.Lerp(-half - 4f, half, Smooth(Mathf.Pow(s, 1.35f)));
        float up = g.lift * Mathf.Sin(Mathf.PI * s) + g.kick * Mathf.Sin(Mathf.PI * Mathf.Clamp01(s / 0.7f)) * (1f - s);
        float pit = s < 0.45f ? Mathf.Lerp(30f, 78f, Smooth(s / 0.3f)) : Mathf.Lerp(78f, -8f, Smooth((s - 0.45f) / 0.55f));
        return (xr, up, pit, false);
    }

    // ---------- drawing ----------
    // Shoe rotated about its anchor, placed with the anchor at (ax, ay). Returns the lowest drawn row.
    static int StampShoe(Img dst, float ax, float ay, float pitchDeg, float shade, bool draw)
    {
        float a = -pitchDeg * Mathf.Deg2Rad, ca = Mathf.Cos(a), sa = Mathf.Sin(a);   // + pitch = toe down (clockwise on screen)
        int lowest = -999;
        int R = Mathf.CeilToInt(Mathf.Sqrt(shoe.w * shoe.w + shoe.h * shoe.h)) + 2;
        for (int y = -R; y <= R; y++) for (int x = -R; x <= R; x++)
        {
            // inverse rotate the destination offset into shoe space (y down)
            float sx = ca * x + sa * y + shoeAnchor.x, sy = -sa * x + ca * y + shoeAnchor.y;
            var c = shoe.Get(Mathf.FloorToInt(sx), Mathf.FloorToInt(sy));
            if (c.a == 0) continue;
            int dx = Mathf.RoundToInt(ax) + x, dy = Mathf.RoundToInt(ay) + y;
            lowest = Mathf.Max(lowest, dy);
            if (draw) dst.Set(dx, dy, shade < 1f ? Scale(c, shade) : c);
        }
        return lowest;
    }

    static float SegDist(Vector2 p, Vector2 a, Vector2 b, out float t, out float side)
    {
        Vector2 ab = b - a; t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
        Vector2 q = a + ab * t, n = new Vector2(-ab.y, ab.x).normalized;
        side = Vector2.Dot(p - q, n);
        return (p - q).magnitude;
    }

    // A leg of baggy pants: thigh hip→knee, shin knee→ankle, with an outline, cylinder shading and fold creases.
    static void DrawLeg(Img dst, Vector2 hip, Vector2 knee, Vector2 ankle, float shade, int seed)
    {
        int x0 = (int)Mathf.Min(hip.x, Mathf.Min(knee.x, ankle.x)) - 16, x1 = (int)Mathf.Max(hip.x, Mathf.Max(knee.x, ankle.x)) + 16;
        int y0 = (int)Mathf.Min(hip.y, Mathf.Min(knee.y, ankle.y)) - 16, y1 = (int)Mathf.Max(hip.y, Mathf.Max(knee.y, ankle.y)) + 16;
        float L1 = (knee - hip).magnitude, L2 = (ankle - knee).magnitude;
        for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++)
        {
            var p = new Vector2(x + 0.5f, y + 0.5f);
            float d1 = SegDist(p, hip, knee, out float t1, out float s1), r1 = Mathf.Lerp(11f, 9.5f, t1);
            float d2 = SegDist(p, knee, ankle, out float t2, out float s2), r2 = Mathf.Lerp(9f, 10.5f, t2 * t2);   // bunches at the cuff
            float e1 = d1 - r1, e2 = d2 - r2;
            bool thigh = e1 <= e2;
            float e = thigh ? e1 : e2, r = thigh ? r1 : r2, side = thigh ? s1 : s2, along = thigh ? t1 * L1 : L1 + t2 * L2;
            if (e > 2f) continue;
            if (e > 0f) { dst.Set(x, y, Scale(Outline, 1f)); continue; }
            float u = Mathf.Clamp(side / r, -1f, 1f);   // across the limb: -1 front/top edge .. 1 back
            Color32 c = u < -0.5f ? pHi : u > 0.45f ? pLo : pBase;
            // Creases: short diagonal folds, more at the knee and the cuff.
            float fold = Mathf.Repeat(along + u * 3f + seed * 2.3f, 7.5f);
            bool crease = fold < 1.1f && Mathf.Abs(u) < 0.75f && (along > 6f);
            if (crease) c = Scale(c, 0.72f);
            if (Mathf.Abs(along - L1) < 4f && u > -0.2f && u < 0.6f && ((x + y) & 1) == 0) c = Scale(c, 0.8f);   // knee bunching
            dst.Set(x, y, shade < 1f ? Scale(c, shade) : c);
        }
    }

    static Vector2 Knee(Vector2 hip, Vector2 ankle, float L1, float L2)
    {
        Vector2 d = ankle - hip; float dist = Mathf.Clamp(d.magnitude, 4f, L1 + L2 - 0.01f);
        float a = Mathf.Atan2(d.y, d.x);
        float th = Mathf.Acos(Mathf.Clamp((L1 * L1 + dist * dist - L2 * L2) / (2f * L1 * dist), -1f, 1f));
        float k = a - th;   // facing right, y down: the knee bends forward (+x)
        return hip + new Vector2(Mathf.Cos(k), Mathf.Sin(k)) * L1;
    }

    // ---------- one frame ----------
    static Img Build(string name, Gait g, float phase, float refWaist)
    {
        var f = Frame(name);
        var (waist, hipX) = Measure(f);
        var (bl, br, btop) = Belly(f);
        // Even out the art's own bob, then bob in step with the legs.
        int shift = Mathf.RoundToInt(refWaist + Bob(g, phase) - waist);
        int cut = waist + 4;
        var hip = new Vector2(hipX - 1f, waist + 11f);

        // Upper body: drop everything below the cut except the hands: skin connected to the arms above the cut
        // (the old shoes and pants patches have skin-like colours, but they don't connect), plus the hands' outline.
        var hand = new bool[CW * CH];
        var st = new Stack<int>();
        // Arms reach below the cut as bare skin or mesh sleeve: both warm. Pants (navy) and shoes (grey) never are.
        bool Warm(Color32 c) => c.a > 0 && !Dark(c) && c.r > c.b + 8;
        for (int x = 0; x < CW; x++) if (Warm(f.Get(x, cut - 1)) && Warm(f.Get(x, cut))) { hand[cut * CW + x] = true; st.Push(cut * CW + x); }
        while (st.Count > 0)
        {
            int i = st.Pop(), x = i % CW, y = i / CW;
            for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++)
            {
                int nx = x + dx, ny = y + dy;
                if (ny < cut || !f.In(nx, ny) || hand[ny * CW + nx] || !Warm(f.Get(nx, ny))) continue;
                hand[ny * CW + nx] = true; st.Push(ny * CW + nx);
            }
        }
        var upper = new Img(CW, CH);
        for (int y = 0; y < CH; y++) for (int x = 0; x < CW; x++)
        {
            var c = f.Get(x, y);
            if (y < cut)
            {
                // At the waistband, drop the old legs' pants that reach out past the pelvis.
                if (y >= waist - 3 && Mathf.Abs(x - hipX) > 17 && (Navy(c) || (Dark(c) && !NearWarm(f, x, y)))) continue;
                upper.Set(x, y, c); continue;
            }
            bool keep = hand[y * CW + x];
            if (!keep && Dark(c)) for (int dy = -2; dy <= 2 && !keep; dy++) for (int dx = -2; dx <= 2 && !keep; dx++)
                keep = f.In(x + dx, y + dy) && hand[(y + dy) * CW + x + dx];
            if (keep) upper.Set(x, y, c);
        }

        // Split the upper body: near arm (behind/left of the belly, in front of everything), far arm (ahead of the belly,
        // behind the torso), torso. Each arm swings as a piece about its shoulder.
        var torso = new Img(CW, CH); var near = new Img(CW, CH); var far = new Img(CW, CH);
        int shoulderY = btop - 22;
        var nearPivot = new Vector2(bl - 8f, btop - 22f); var farPivot = new Vector2(br - 6f, btop - 20f);
        for (int y = 0; y < CH; y++) for (int x = 0; x < CW; x++)
        {
            var c = upper.Get(x, y); if (c.a == 0) continue;
            // Near arm: everything behind the belly below the shoulder top, except a small cap round the joint that stays put.
            if (x < bl - 1 && y >= shoulderY - 8 && (new Vector2(x + 0.5f, y + 0.5f) - nearPivot).magnitude > 9f) near.Set(x, y, c);
            else if (x > br + 1 && (y >= btop - 4 || (x > br + 12 && y >= btop - 18))) far.Set(x, y, c);   // fist, never the chin
            else torso.Set(x, y, c);
        }
        float swing = ArmSwing(g, phase);

        var o = new Img(CW, CH);
        var hipS = hip + new Vector2(0f, shift);
        // Back to front: far leg, far arm, near leg, torso, near arm.
        DrawLegPair(o, g, phase + 0.5f, hipS + new Vector2(-3f, 0f), 0.68f, 2);
        Paste(o, far, farPivot, swing, shift);
        DrawLegPair(o, g, phase, hipS + new Vector2(3f, 0f), 1f, 1);
        Paste(o, torso, Vector2.zero, 0f, shift);
        Paste(o, near, nearPivot, -swing, shift);

        // Outline any light edge left open by the cuts (hips, arm sockets).
        var fixedUp = (Color32[])o.p.Clone();
        for (int y = Mathf.Max(0, shoulderY - 12 + shift); y < CH; y++) for (int x = 0; x < CW; x++)
        {
            var c = o.Get(x, y); if (c.a == 0 || Dark(c)) continue;
            if (o.Get(x - 1, y).a == 0 || o.Get(x + 1, y).a == 0 || o.Get(x, y - 1).a == 0 || o.Get(x, y + 1).a == 0) fixedUp[y * CW + x] = Outline;
        }
        o.p = fixedUp;
        RemoveSpecks(o, 12);
        return o;
    }

    // Clears detached bits smaller than minSize pixels (slivers left where pieces were cut apart).
    static void RemoveSpecks(Img o, int minSize)
    {
        var seen = new bool[o.p.Length]; var st = new Stack<int>(); var members = new List<int>();
        for (int s0 = 0; s0 < o.p.Length; s0++)
        {
            if (seen[s0] || o.p[s0].a == 0) continue;
            members.Clear(); seen[s0] = true; st.Push(s0);
            while (st.Count > 0)
            {
                int i = st.Pop(), x = i % o.w, y = i / o.w; members.Add(i);
                for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++)
                {
                    int nx = x + dx, ny = y + dy; if (!o.In(nx, ny)) continue;
                    int j = ny * o.w + nx; if (!seen[j] && o.p[j].a > 0) { seen[j] = true; st.Push(j); }
                }
            }
            if (members.Count < minSize) foreach (int i in members) o.p[i] = new Color32(0, 0, 0, 0);
        }
    }

    const float L1 = 22.5f, L2 = 23f;

    // One leg: shoe, then the pants over the shoe's top.
    static void DrawLegPair(Img o, Gait g, float ph, Vector2 h, float shade, int seed)
    {
        var (dx, up, pitch, planted) = g.heely ? HeelyFoot(g, ph, seed == 1) : Foot(g, ph);
        float ax = h.x + dx, ay = Ground - (shoe.h - shoeAnchor.y) - up;
        int low = StampShoe(o, ax, ay, pitch, shade, false);   // keep a rolled, planted shoe out of the street
        if (low > Ground) ay -= low - Ground;
        if (g.heely) ay -= WheelR;   // ride on the wheel, not the sole
        // Out of reach (the body has hopped up): the foot comes off the ground rather than the leg stretching.
        var reach = new Vector2(ax, ay - 1f) - h;
        if (reach.magnitude > L1 + L2 - 0.5f) { reach = reach.normalized * (L1 + L2 - 0.5f); ax = h.x + reach.x; ay = h.y + reach.y + 1f; }
        var ankle = new Vector2(ax, ay - 1f);
        var knee = Knee(h, ankle, L1, L2);
        StampShoe(o, ax, ay, pitch, shade, true);
        DrawLeg(o, h, knee, ankle, shade, seed);
        if (g.heely) DrawWheel(o, ax, ay, pitch, shade, ph);
    }

    // Heelys stance: one foot ahead, toes tipped up so he rolls on the heel wheels; a slight sway as he balances.
    static (float dx, float up, float pitch, bool planted) HeelyFoot(Gait g, float ph, bool front)
    {
        float half = g.stride * 0.5f, sway = Mathf.Sin(2f * Mathf.PI * ph);
        return front ? (half + 1.5f * sway, 0f, -g.lift, true) : (-half + 1.5f * sway, 0f, -g.lift * 0.6f, true);
    }

    const float WheelR = 4.5f;

    // The skate wheel in the heel: outline, grey tyre, light hub, and a spoke that turns frame to frame.
    static void DrawWheel(Img o, float ax, float ay, float pitch, float shade, float ph)
    {
        float a = -pitch * Mathf.Deg2Rad, ca = Mathf.Cos(a), sa = Mathf.Sin(a);
        // heel bottom in shoe space (relative to the ankle anchor), rotated like StampShoe
        float u = 6f - shoeAnchor.x, v = shoe.h - 1f - shoeAnchor.y;
        float hx = Mathf.Round(ax) + ca * u - sa * v, hy = Mathf.Round(ay) + sa * u + ca * v;
        var c = new Vector2(hx + 2f, hy + WheelR - 0.5f);
        float spin = -ph * 4f * Mathf.PI;
        var tyre = Scale(new Color32(120, 118, 135, 255), shade); var hub = Scale(new Color32(215, 215, 225, 255), shade);
        for (int y = (int)(c.y - 6); y <= c.y + 6; y++) for (int x = (int)(c.x - 6); x <= c.x + 6; x++)
        {
            var p = new Vector2(x + 0.5f, y + 0.5f) - c; float d = p.magnitude;
            if (d > WheelR + 1f) continue;
            Color32 col = d > WheelR ? Outline : d < 1.3f ? hub : tyre;
            if (d <= WheelR && d >= 1.3f && Mathf.Abs(Mathf.DeltaAngle(Mathf.Atan2(p.y, p.x) * Mathf.Rad2Deg, spin * Mathf.Rad2Deg)) < 30f) col = Outline;
            o.Set(x, y, col);
        }
    }

    // Draws a piece over dst, rotated by deg (+ = clockwise on screen) about pivot, moved down by dy.
    static void Paste(Img dst, Img piece, Vector2 pivot, float deg, int dy)
    {
        if (Mathf.Abs(deg) < 0.01f)
        {
            for (int y = 0; y < CH; y++) for (int x = 0; x < CW; x++) { var c = piece.Get(x, y); if (c.a > 0) dst.Set(x, y + dy, c); }
            return;
        }
        float a = deg * Mathf.Deg2Rad, ca = Mathf.Cos(a), sa = Mathf.Sin(a);
        for (int y = 0; y < CH; y++) for (int x = 0; x < CW; x++)
        {
            float rx = x + 0.5f - pivot.x, ry = y - dy + 0.5f - pivot.y;      // destination, relative to the pivot
            float sx = ca * rx + sa * ry + pivot.x, sy = -sa * rx + ca * ry + pivot.y;   // inverse rotation
            var c = piece.Get(Mathf.FloorToInt(sx), Mathf.FloorToInt(sy));
            if (c.a > 0) dst.Set(x, y, c);
        }
    }

    // Phase per frame. The original frames' arms swing a full cycle over 8 frames; Offset lines the legs up opposite them.
    const float WalkOffset = 0.0f, RunOffset = 0.0f;

    static void Load()
    {
        src = new Texture2D(2, 2); src.LoadImage(File.ReadAllBytes(SrcPath));
        sprites = AssetDatabase.LoadAllAssetsAtPath(SrcPath).OfType<Sprite>().ToDictionary(s => s.name);
        CutShoe(); SamplePants();
    }

    static List<(string name, Img img)> BuildAll(float walkOff, float runOff)
    {
        var list = new List<(string, Img)>();
        float Ref(string prefix) => (float)Enumerable.Range(0, 8).Average(i => Measure(Frame($"{prefix}_{i:00}")).waist);
        float walkRef = Ref("Walk"), runRef = Ref("Run");
        for (int i = 0; i < 8; i++) list.Add(($"WalkLegs_{i:00}", Build($"Walk_{i:00}", WalkG, i / 8f + walkOff, walkRef)));
        for (int i = 0; i < 8; i++) list.Add(($"RunLegs_{i:00}", Build($"Run_{i:00}", RunG, i / 8f + runOff, runRef)));
        return list;
    }

    public static string Preview(string path, float walkOff, float runOff, int scale)
    {
        Load();
        var frames = BuildAll(walkOff, runOff);
        int cols = 8, rows = 2;
        var t = new Texture2D(CW * cols * scale, CH * rows * scale);
        for (int k = 0; k < frames.Count; k++)
        {
            var img = frames[k].img; int cx = (k % cols) * CW * scale, cy = (rows - 1 - k / cols) * CH * scale;
            var bg = (k % 2 == 0) ? new Color(0.55f, 0.75f, 0.55f) : new Color(0.5f, 0.69f, 0.5f);
            for (int y = 0; y < CH * scale; y++) for (int x = 0; x < CW * scale; x++)
            {
                var c = img.Get(x / scale, CH - 1 - y / scale); var col = Color.Lerp(bg, c, c.a / 255f);
                if (CH - 1 - y / scale == Ground + 1) col = Color.Lerp(col, Color.black, 0.3f);
                t.SetPixel(cx + x, cy + y, col);
            }
        }
        File.WriteAllBytes(path, t.EncodeToPNG());
        return $"shoe {shoe.w}x{shoe.h}; pants {pBase}";
    }

    public static string All()
    {
        Load();
        var frames = BuildAll(WalkOffset, RunOffset);
        int cols = 8, rows = 2, W = CW * cols, H = CH * rows;
        var sheet = new Color32[W * H];
        var rects = new List<UnityEditor.SpriteRect>();
        for (int k = 0; k < frames.Count; k++)
        {
            int cx = (k % cols) * CW, cy = (rows - 1 - k / cols) * CH;
            var img = frames[k].img;
            for (int y = 0; y < CH; y++) for (int x = 0; x < CW; x++) sheet[(cy + CH - 1 - y) * W + cx + x] = img.p[y * CW + x];
            rects.Add(new UnityEditor.SpriteRect { name = frames[k].name, rect = new Rect(cx, cy, CW, CH),
                alignment = SpriteAlignment.Custom, pivot = new Vector2(PivotX / CW, PivotY / CH), spriteID = GUID.Generate() });
        }
        Directory.CreateDirectory(Path.GetDirectoryName(OutPath));
        var tex = new Texture2D(W, H, TextureFormat.RGBA32, false); tex.SetPixels32(sheet);
        File.WriteAllBytes(OutPath, tex.EncodeToPNG()); Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(OutPath, ImportAssetOptions.ForceSynchronousImport);

        // Same import settings as the source sheet.
        var srcImp = (TextureImporter)AssetImporter.GetAtPath(SrcPath);
        var imp = (TextureImporter)AssetImporter.GetAtPath(OutPath);
        imp.textureType = TextureImporterType.Sprite; imp.spriteImportMode = SpriteImportMode.Multiple;
        imp.spritePixelsPerUnit = srcImp.spritePixelsPerUnit; imp.filterMode = srcImp.filterMode;
        imp.mipmapEnabled = false; imp.alphaIsTransparency = true; imp.textureCompression = TextureImporterCompression.Uncompressed;
        imp.maxTextureSize = 4096;
        imp.SaveAndReimport();
        var fac = new UnityEditor.U2D.Sprites.SpriteDataProviderFactories(); fac.Init();
        var dp = fac.GetSpriteEditorDataProviderFromObject(imp); dp.InitSpriteEditorDataProvider();
        var existing = dp.GetSpriteRects().ToDictionary(s => s.name, s => s.spriteID);
        foreach (var r in rects) if (existing.TryGetValue(r.name, out var id)) r.spriteID = id;
        dp.SetSpriteRects(rects.ToArray());
        dp.GetDataProvider<UnityEditor.U2D.Sprites.ISpriteNameFileIdDataProvider>()?.SetNameFileIdPairs(rects.Select(r => new UnityEditor.SpriteNameFileIdPair(r.name, r.spriteID)));
        dp.Apply(); imp.SaveAndReimport();

        var legs = AssetDatabase.LoadAllAssetsAtPath(OutPath).OfType<Sprite>().ToDictionary(s => s.name);
        string a = Retarget(WalkClip, n => legs.TryGetValue(n.Replace("Walk_", "WalkLegs_"), out var s) ? s : null);
        string b = Retarget(RunClip, n => legs.TryGetValue(n.Replace("Run_", "RunLegs_"), out var s) ? s : null);
        AssetDatabase.SaveAssets();
        return $"{rects.Count} frames -> {OutPath}; walk {a}; run {b}";
    }

    /// <summary>Points the clips back at the original sheet's frames.</summary>
    public static string Revert()
    {
        sprites = AssetDatabase.LoadAllAssetsAtPath(SrcPath).OfType<Sprite>().ToDictionary(s => s.name);
        string a = Retarget(WalkClip, n => sprites.TryGetValue(n.Replace("WalkLegs_", "Walk_"), out var s) ? s : null);
        string b = Retarget(RunClip, n => sprites.TryGetValue(n.Replace("RunLegs_", "Run_"), out var s) ? s : null);
        AssetDatabase.SaveAssets();
        return $"walk {a}; run {b}";
    }

    // Swap each sprite keyframe for its counterpart, keeping the timing.
    static string Retarget(string clipPath, System.Func<string, Sprite> map)
    {
        var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(clipPath);
        var binding = AnimationUtility.GetObjectReferenceCurveBindings(clip).First(b => b.propertyName == "m_Sprite");
        var keys = AnimationUtility.GetObjectReferenceCurve(clip, binding);
        int n = 0;
        for (int i = 0; i < keys.Length; i++)
        {
            var s = keys[i].value as Sprite; if (s == null) continue;
            var to = map(s.name); if (to == null) continue;
            keys[i].value = to; n++;
        }
        AnimationUtility.SetObjectReferenceCurve(clip, binding, keys);
        EditorUtility.SetDirty(clip);
        return $"{n}/{keys.Length} keys";
    }
}

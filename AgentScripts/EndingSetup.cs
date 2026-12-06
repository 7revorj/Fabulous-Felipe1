using System.Collections.Generic;
using System.IO;
using System.Linq;
using Ghastly;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.U2D.Sprites;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

// The ending of the game (after the gargoyle's K.O. on Rua 1033):
//  - the red and black building gets a front door (code-drawn pixel art, Assets/Sprites/Ending/Door_*.png), which
//    Trevor and Marina open from inside (EndingDoor),
//  - Trevor and Marina, drawn by SpriteCook from the photos in ReferenceImages/TrevorandMarina, one pose sheet each
//    (SpriteBackups/Ending/src/<Name>.png, ids in SpriteBackups/Ending/spritecook-assets.json): two bands,
//      band 1: Idle x2, Walk x4     band 2: Wave x2, Cheer x2
//    cut out, scaled and packed into Assets/Sprites/Ending/<Name>_Sheet.png like the other characters (NewEnemies),
//  - EndingCutscene in Brawler.unity, which WaveManager runs after the victory,
//  - Ending.unity: the SpriteCook still of the three in a Brazilian açaí shop (SpriteBackups/Ending/src/AcaiShop.png),
//    then the credits (AcaiEnding), then back to the title.
// Re-runnable: EndingSetup.All()  (= Sheets + Art + Street + EndingScene). Run MusicBuilder.AcaiOnly() for the music.
public static class EndingSetup
{
    const string RawDir = "SpriteBackups/Ending/src";
    const string Dir = "Assets/Sprites/Ending";
    const string EndingScenePath = "Assets/Scenes/Ending.unity";
    const string BrawlerPath = "Assets/Scenes/Brawler.unity";
    const int Cell = 320;
    const byte AlphaCut = 40;

    // Bands: figures per row of the source sheet. Poses: what each figure is, in reading order ("-" = skip it).
    class Spec { public string Name; public int Height; public int[] Bands; public string[] Poses; }
    static readonly Spec[] Cast =
    {
        // Height: px at 100 PPU (Felipe and the Os Caras are ~145). Trevor is tall, Marina petite.
        // Trevor's sheet drew an extra standing pose between his waves and cheers: skipped.
        new() { Name = "Trevor", Height = 166, Bands = new[] { 6, 5 },
                Poses = new[] { "Idle", "Idle", "Walk", "Walk", "Walk", "Walk", "Wave", "Wave", "-", "Cheer", "Cheer" } },
        new() { Name = "Marina", Height = 136, Bands = new[] { 6, 4 },
                Poses = new[] { "Idle", "Idle", "Walk", "Walk", "Walk", "Walk", "Wave", "Wave", "Cheer", "Cheer" } },
    };
    static readonly (string anim, int count)[] Order = { ("Idle", 2), ("Walk", 4), ("Wave", 2), ("Cheer", 2) };
    static readonly string[] Anims = { "Idle", "Walk", "Wave", "Cheer" };

    public static string All() => Sheets() + " | " + Art() + " | " + Still() + " | " + Street() + " | " + EndingScene();

    // ============================================================ character sheets

    static readonly Dictionary<string, Rect> heads = new();   // per character: the head square in its Idle_0 cell (0..1)

    public static string Sheets()
    {
        Directory.CreateDirectory(Dir);
        return string.Join("; ", Cast.Select(PackSheet));
    }

    static string PackSheet(Spec s)
    {
        string path = $"{RawDir}/{s.Name}.png";
        if (!File.Exists(path)) throw new System.Exception($"missing {path}");
        var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        tex.LoadImage(File.ReadAllBytes(path));
        int W = tex.width, H = tex.height;
        var all = tex.GetPixels32();
        Object.DestroyImmediate(tex);
        KeyOutBackground(all, W, H);
        bool On(int x, int y) => all[y * W + x].a >= AlphaCut;

        var bands = Runs(H, r => { int y = H - 1 - r, c = 0; for (int x = 0; x < W; x++) if (On(x, y)) c++; return c; }, 4, s.Bands.Length, s.Name + " bands");
        var figures = new List<(Color32[] px, int w, int h)>();
        for (int bi = 0; bi < bands.Count; bi++)
            figures.AddRange(Segment(all, W, H - bands[bi].b, H - bands[bi].a, s.Bands[bi], $"{s.Name} band {bi + 1}"));
        var frames = new List<(string anim, int i, Color32[] px, int w, int h)>();
        var seen = new Dictionary<string, int>();
        for (int f0 = 0; f0 < figures.Count && f0 < s.Poses.Length; f0++)
        {
            string anim = s.Poses[f0];
            if (anim == "-") continue;
            seen.TryGetValue(anim, out int i); seen[anim] = i + 1;
            frames.Add((anim, i, figures[f0].px, figures[f0].w, figures[f0].h));
        }

        int idleH = frames.Where(f => f.anim == "Idle").Select(f => Opaque(f.px, f.w, f.h).h).Max();
        float scale = s.Height / (float)Mathf.Max(1, idleH);

        int maxCols = Order.Max(o => o.count);
        int outW = NextPow2(maxCols * Cell), outH = NextPow2(Anims.Length * Cell);
        var outPx = new Color32[outW * outH];
        var rects = new List<SpriteRect>();
        const int Base = 6;
        for (int r = 0; r < Anims.Length; r++)
        foreach (var f in frames.Where(f => f.anim == Anims[r]))
        {
            var b = Opaque(f.px, f.w, f.h);
            var (crop, cw, ch) = Crop(f.px, f.w, b);
            var (img, iw, ih) = Resize(crop, cw, ch, scale);
            float feet = (FeetX(f.px, f.w, f.h, b.y) - b.x) * scale;
            int cellX = f.i * Cell, cellY = (Anims.Length - 1 - r) * Cell;
            int ox = Mathf.Clamp(Mathf.RoundToInt(Cell / 2f - feet), 0, Mathf.Max(0, Cell - iw));
            for (int y = 0; y < Mathf.Min(ih, Cell - Base); y++)
            for (int x = 0; x < Mathf.Min(iw, Cell - ox); x++)
                outPx[(cellY + Base + y) * outW + cellX + ox + x] = img[y * iw + x];
            if (Anims[r] == "Idle" && f.i == 0)
            {   // Head: a square at the top of the figure, about a quarter of its height, centred on its top rows.
                int side = Mathf.RoundToInt(ih * 0.3f);
                int top = Base + ih, cx = ox + HeadCentre(img, iw, ih);
                heads[s.Name] = new Rect((cx - side / 2f) / Cell, (top - side * 0.98f) / Cell, side / (float)Cell, side / (float)Cell);
            }
            rects.Add(new SpriteRect
            {
                name = $"{s.Name}_{Anims[r]}_{f.i}",
                rect = new Rect(cellX, cellY, Cell, Cell),
                alignment = SpriteAlignment.Custom,
                pivot = new Vector2(0.5f, (float)Base / Cell),
                spriteID = GUID.Generate(),
            });
        }

        string outPath = $"{Dir}/{s.Name}_Sheet.png";
        WritePng(outPath, outPx, outW, outH);
        var imp = SpriteImporter(outPath, 100, SpriteImportMode.Multiple);
        var factory = new SpriteDataProviderFactories(); factory.Init();
        var dp = factory.GetSpriteEditorDataProviderFromObject(imp);
        dp.InitSpriteEditorDataProvider();
        var existing = dp.GetSpriteRects().ToDictionary(r => r.name, r => r.spriteID);
        foreach (var sr in rects) if (existing.TryGetValue(sr.name, out var id)) sr.spriteID = id;
        dp.SetSpriteRects(rects.ToArray());
        dp.GetDataProvider<ISpriteNameFileIdDataProvider>()?.SetNameFileIdPairs(rects.Select(r => new SpriteNameFileIdPair(r.name, r.spriteID)));
        dp.Apply();
        imp.SaveAndReimport();
        File.WriteAllText($"{RawDir}/../{s.Name}_head.txt", JsonUtility.ToJson(heads[s.Name]));
        return $"{s.Name}: {rects.Count} frames x{scale:0.00}";
    }

    // SpriteCook usually hands back a transparent sheet; if it came on a flat backdrop, key that colour out
    // (flood from the borders, so the same colour inside a figure stays).
    static void KeyOutBackground(Color32[] px, int W, int H)
    {
        int transparent = 0;
        for (int x = 0; x < W; x++) { if (px[x].a < AlphaCut) transparent++; if (px[(H - 1) * W + x].a < AlphaCut) transparent++; }
        if (transparent > W) return;
        var bg = px[0];
        bool Near(Color32 c) => Mathf.Abs(c.r - bg.r) + Mathf.Abs(c.g - bg.g) + Mathf.Abs(c.b - bg.b) < 36;
        var seen = new bool[W * H]; var st = new Stack<int>();
        for (int x = 0; x < W; x++) { st.Push(x); st.Push((H - 1) * W + x); }
        for (int y = 0; y < H; y++) { st.Push(y * W); st.Push(y * W + W - 1); }
        while (st.Count > 0)
        {
            int i = st.Pop();
            if (seen[i] || !Near(px[i])) continue;
            seen[i] = true; px[i] = new Color32(0, 0, 0, 0);
            int x = i % W, y = i / W;
            if (x > 0) st.Push(i - 1); if (x < W - 1) st.Push(i + 1);
            if (y > 0) st.Push(i - W); if (y < H - 1) st.Push(i + W);
        }
    }

    static int HeadCentre(Color32[] img, int w, int h)
    {
        long sum = 0; int n = 0;
        for (int y = h - Mathf.Max(1, h / 8); y < h; y++)
        for (int x = 0; x < w; x++)
            if (img[y * w + x].a >= AlphaCut) { sum += x; n++; }
        return n > 0 ? (int)(sum / n) : w / 2;
    }

    // ---- figure cutting (as in NewEnemies) ----
    static List<(int a, int b)> Runs(int n, System.Func<int, int> weight, int minGap, int want, string what)
    {
        var w = Enumerable.Range(0, n).Select(weight).ToArray();
        int Sum((int a, int b) r) { int t = 0; for (int k = r.a; k < r.b; k++) t += w[k]; return t; }
        var runs = new List<(int a, int b)>();
        int i = 0;
        while (i < n)
        {
            if (w[i] == 0) { i++; continue; }
            int a = i, last = i;
            for (int j = i; j < n; j++) { if (w[j] > 0) last = j; else if (j - last >= minGap) break; }
            runs.Add((a, last + 1));
            i = last + 1;
        }
        runs = runs.Where(r => Sum(r) > 12).ToList();
        while (runs.Count > want)
        {
            int k = Enumerable.Range(0, runs.Count).OrderBy(x => Sum(runs[x])).First();
            var r = runs[k];
            int gapL = k > 0 ? r.a - runs[k - 1].b : int.MaxValue, gapR = k < runs.Count - 1 ? runs[k + 1].a - r.b : int.MaxValue;
            int m = gapL <= gapR ? k - 1 : k + 1;
            runs[m] = (Mathf.Min(runs[m].a, r.a), Mathf.Max(runs[m].b, r.b));
            runs.RemoveAt(k);
        }
        if (runs.Count != want) throw new System.Exception($"{what}: found {runs.Count} parts, expected {want}");
        return runs;
    }

    static List<(Color32[] px, int w, int h)> Segment(Color32[] all, int W, int yBot, int yTop, int want, string what)
    {
        int h = yTop - yBot;
        var label = new int[W * h];
        var blobs = new List<(int x0, int x1, List<int> px)>();
        var stack = new Stack<int>();
        for (int i = 0; i < W * h; i++)
        {
            if (label[i] != 0 || all[(yBot + i / W) * W + i % W].a < AlphaCut) continue;
            var list = new List<int>();
            int x0 = int.MaxValue, x1 = -1;
            label[i] = blobs.Count + 1; stack.Push(i);
            while (stack.Count > 0)
            {
                int p = stack.Pop(), px = p % W, py = p / W;
                list.Add(p);
                x0 = Mathf.Min(x0, px); x1 = Mathf.Max(x1, px);
                for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int nx = px + dx, ny = py + dy;
                    if (nx < 0 || ny < 0 || nx >= W || ny >= h) continue;
                    int q = ny * W + nx;
                    if (label[q] != 0 || all[(yBot + ny) * W + nx].a < AlphaCut) continue;
                    label[q] = blobs.Count + 1; stack.Push(q);
                }
            }
            blobs.Add((x0, x1 + 1, list));
        }
        int biggest = blobs.Max(b => b.px.Count);
        var groups = blobs.Where(b => b.px.Count >= biggest * 0.25f).OrderBy(b => b.x0)
            .Select(b => (x0: b.x0, x1: b.x1, px: new List<int>(b.px))).ToList();
        foreach (var b in blobs.Where(b => b.px.Count < biggest * 0.25f))
        {
            int best = -1, bestGap = int.MaxValue;
            for (int g = 0; g < groups.Count; g++)
            {
                int gap = Mathf.Max(0, Mathf.Max(groups[g].x0 - b.x1, b.x0 - groups[g].x1));
                if (gap < bestGap) { bestGap = gap; best = g; }
            }
            if (best >= 0 && bestGap <= 4 && b.px.Count >= 6)
                groups[best] = (Mathf.Min(groups[best].x0, b.x0), Mathf.Max(groups[best].x1, b.x1), groups[best].px.Concat(b.px).ToList());
        }
        while (groups.Count > want)
        {
            int k = Enumerable.Range(0, groups.Count - 1).OrderBy(g => groups[g + 1].x0 - groups[g].x1).First();
            groups[k] = (groups[k].x0, Mathf.Max(groups[k].x1, groups[k + 1].x1), groups[k].px.Concat(groups[k + 1].px).ToList());
            groups.RemoveAt(k + 1);
        }
        while (groups.Count < want && groups.Count > 0)
        {
            int k = Enumerable.Range(0, groups.Count).OrderByDescending(g => groups[g].x1 - groups[g].x0).First();
            var g0 = groups[k];
            var colW = new int[W];
            foreach (int p in g0.px) colW[p % W]++;
            int lo = g0.x0 + (g0.x1 - g0.x0) / 4, hi = g0.x1 - (g0.x1 - g0.x0) / 4, cut = lo;
            for (int c = lo; c < hi; c++) if (colW[c] < colW[cut]) cut = c;
            groups[k] = (g0.x0, cut, g0.px.Where(p => p % W < cut).ToList());
            groups.Insert(k + 1, (cut, g0.x1, g0.px.Where(p => p % W >= cut).ToList()));
        }
        if (groups.Count != want) throw new System.Exception($"{what}: found {groups.Count} figures, expected {want}");
        var result = new List<(Color32[], int, int)>();
        foreach (var g in groups)
        {
            int w = g.x1 - g.x0;
            var outPx = new Color32[w * h];
            foreach (int p in g.px) outPx[(p / W) * w + p % W - g.x0] = all[(yBot + p / W) * W + p % W];
            result.Add((outPx, w, h));
        }
        return result;
    }

    static (int x, int y, int w, int h) Opaque(Color32[] px, int w, int h)
    {
        int x0 = w, y0 = h, x1 = -1, y1 = -1;
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
            if (px[y * w + x].a >= AlphaCut) { x0 = Mathf.Min(x0, x); x1 = Mathf.Max(x1, x); y0 = Mathf.Min(y0, y); y1 = Mathf.Max(y1, y); }
        return x1 < 0 ? (0, 0, 1, 1) : (x0, y0, x1 - x0 + 1, y1 - y0 + 1);
    }

    static (Color32[], int, int) Crop(Color32[] px, int w, (int x, int y, int w, int h) b)
    {
        var o = new Color32[b.w * b.h];
        for (int y = 0; y < b.h; y++) System.Array.Copy(px, (b.y + y) * w + b.x, o, y * b.w, b.w);
        return (o, b.w, b.h);
    }

    // Nearest-neighbour, keeping pixel edges crisp (the art is pixel art; scaling down picks the dominant texel).
    static (Color32[], int, int) Resize(Color32[] px, int w, int h, float s)
    {
        int nw = Mathf.Max(1, Mathf.RoundToInt(w * s)), nh = Mathf.Max(1, Mathf.RoundToInt(h * s));
        var o = new Color32[nw * nh];
        for (int y = 0; y < nh; y++)
        for (int x = 0; x < nw; x++)
        {
            int sx = Mathf.Min(w - 1, (int)((x + 0.5f) / s)), sy = Mathf.Min(h - 1, (int)((y + 0.5f) / s));
            o[y * nw + x] = px[sy * w + sx];
        }
        for (int i = 0; i < o.Length; i++) if (o[i].a < AlphaCut) o[i] = new Color32(0, 0, 0, 0); else o[i].a = 255;
        return (o, nw, nh);
    }

    // Centre of the feet: the mean column of the bottom few opaque rows.
    static float FeetX(Color32[] px, int w, int h, int bottom)
    {
        long sum = 0; int n = 0;
        for (int y = bottom; y < Mathf.Min(h, bottom + 6); y++)
        for (int x = 0; x < w; x++)
            if (px[y * w + x].a >= AlphaCut) { sum += x; n++; }
        return n > 0 ? sum / (float)n : w / 2f;
    }

    static int NextPow2(int v) { int p = 1; while (p < v) p <<= 1; return p; }

    // ============================================================ door, light, still

    // The door's chunky pixels match the building art's (about 3 art px per pixel at 140 PPU).
    const float DoorPPU = 140f / 3f;
    const int DW = 40, DH = 94;          // whole doorway with its stone frame
    const int LeafX = 4, LeafW = 32, LeafH = 80;   // the leaf inside the frame, from the bottom-left
    static readonly Vector2 DoorBottomLeft = new(5.986f, 0.09f);   // world: Building.png col 695, row 824

    static readonly Color32 Out = new(18, 11, 14, 255), StoneHi = new(128, 108, 98, 255), Stone = new(92, 76, 70, 255),
        StoneLo = new(58, 46, 44, 255), Lacquer = new(44, 12, 18, 255), LacquerHi = new(92, 26, 34, 255), LacquerLo = new(24, 6, 10, 255),
        Brass = new(236, 184, 84, 255), BrassLo = new(150, 98, 40, 255), RedGlass = new(255, 60, 48, 255), RedGlassLo = new(170, 22, 26, 255),
        Bar = new(30, 18, 20, 255);

    public static string Art()
    {
        Directory.CreateDirectory(Dir);
        // Frame: stone jambs, a lintel, a barred transom glowing red like the windows, a stone step.
        var f = new Color32[DW * DH];
        void P(int x, int y, Color32 c) { if (x >= 0 && y >= 0 && x < DW && y < DH) f[y * DW + x] = c; }
        for (int y = 0; y < DH; y++)
        for (int x = 0; x < DW; x++)
        {
            bool jamb = x < LeafX || x >= LeafX + LeafW;
            bool lintel = y >= LeafH && (y < LeafH + 2 || y >= DH - 4);
            bool transom = y >= LeafH + 2 && y < DH - 4 && !jamb;
            if (jamb || lintel)
            {
                bool edge = x == 0 || x == DW - 1 || y == DH - 1;
                var c = (x + y * 3) % 7 == 0 ? StoneLo : (x == 1 || y == DH - 2) ? StoneHi : Stone;
                if (y % 9 == 0 && jamb) c = StoneLo;                       // stone courses
                P(x, y, edge ? Out : c);
            }
            else if (transom)
            {
                int tx = x - LeafX, ty = y - LeafH - 2;
                bool bar = tx % 6 == 0 || ty == 0 || ty == DH - 4 - LeafH - 3;
                P(x, y, bar ? Bar : (ty > 4 ? RedGlass : RedGlassLo));
            }
        }
        for (int x = 0; x < DW; x++) { P(x, 0, Out); P(x, 1, StoneLo); P(x, 2, StoneHi); }   // the step
        for (int y = 3; y < LeafH; y++) { P(LeafX - 1, y, Out); P(LeafX + LeafW, y, Out); } // inner edges
        for (int x = LeafX - 1; x <= LeafX + LeafW; x++) P(x, LeafH, Out);
        var frame = Save("Door_Frame", f, DW, DH, DoorPPU, Vector2.zero);

        // Leaf: oxblood lacquer, two raised panels, a brass knob and letter slot. Pivot on the hinge (left) edge.
        var l = new Color32[LeafW * (LeafH - 3)];
        int lh = LeafH - 3;
        for (int y = 0; y < lh; y++)
        for (int x = 0; x < LeafW; x++)
        {
            Color32 c = x % 6 == 3 && (y / 7 + x) % 4 != 0 ? LacquerLo : Lacquer;   // vertical grain
            bool panel(int x0, int y0, int x1, int y1) => x >= x0 && x <= x1 && y >= y0 && y <= y1;
            foreach (var (x0, y0, x1, y1) in new[] { (5, 6, 26, 33), (5, 41, 26, 71) })
                if (panel(x0, y0, x1, y1))
                {
                    if (x == x0 || y == y1) c = LacquerHi; else if (x == x1 || y == y0) c = LacquerLo;
                    else c = (x - x0) % 5 == 2 && (y / 6) % 3 != 1 ? LacquerLo : Lacquer;
                }
            if (x == 0 || x == LeafW - 1 || y == lh - 1) c = Out;
            if (x == 1) c = LacquerHi;
            l[y * LeafW + x] = c;
        }
        void L(int x, int y, Color32 c) { if (x >= 0 && y >= 0 && x < LeafW && y < lh) l[y * LeafW + x] = c; }
        for (int dy = 0; dy < 3; dy++) for (int dx = 0; dx < 3; dx++) L(26 + dx, 36 + dy, dx + dy < 2 ? Brass : BrassLo);   // knob
        L(26, 39, Out); L(27, 39, Out);
        for (int x = 11; x <= 20; x++) { L(x, 38, Out); L(x, 37, BrassLo); }                                               // letter slot
        var leaf = Save("Door_Leaf", l, LeafW, lh, DoorPPU, new Vector2(0f, 0f));

        // The hallway behind it: red neon light, brightest at the floor and the far end, a runner rug.
        var h = new Color32[LeafW * (LeafH - 3)];
        for (int y = 0; y < lh; y++)
        for (int x = 0; x < LeafW; x++)
        {
            float cx = Mathf.Abs(x - LeafW / 2f) / (LeafW / 2f), v = y / (float)lh;
            float glow = Mathf.Clamp01(1.1f - cx * 0.7f - Mathf.Abs(v - 0.45f) * 0.9f);
            Color c = Color.Lerp(new Color(0.25f, 0.02f, 0.05f), new Color(1f, 0.42f, 0.3f), glow);
            if (y < 14 && Mathf.Abs(x - LeafW / 2f) < 6f - y * 0.25f) c = Color.Lerp(c, new Color(0.55f, 0.05f, 0.12f), 0.7f);   // rug
            int q = Mathf.FloorToInt(glow * 6f); c = Color.Lerp(new Color(0.25f, 0.02f, 0.05f), new Color(1f, 0.42f, 0.3f), q / 6f) * 0.5f + c * 0.5f;   // banded
            h[y * LeafW + x] = c;
        }
        var inside = Save("Door_Inside", h, LeafW, lh, DoorPPU, Vector2.zero);

        // A soft wedge of light thrown down the pavement.
        const int sw = 48, sh = 24;
        var sp = new Color32[sw * sh];
        for (int y = 0; y < sh; y++)
        for (int x = 0; x < sw; x++)
        {
            float v = y / (float)sh, half = Mathf.Lerp(23f, 9f, v), dx = Mathf.Abs(x - sw / 2f + 0.5f);
            float a = Mathf.Clamp01((half - dx) / 4f) * Mathf.Lerp(0.15f, 1f, v);
            a = Mathf.Floor(a * 4f) / 4f;   // stepped, like the rest of the pixel lighting
            sp[y * sw + x] = new Color(1f, 1f, 1f, a);
        }
        Save("Door_Spill", sp, sw, sh, DoorPPU * 0.9f, new Vector2(0.5f, 1f));

        // A four-point twinkle for the açaí shop.
        var tw = new Color32[7 * 7];
        foreach (var (x, y) in new[] { (3, 0), (3, 1), (3, 2), (3, 3), (3, 4), (3, 5), (3, 6), (0, 3), (1, 3), (2, 3), (4, 3), (5, 3), (6, 3) })
            tw[y * 7 + x] = (Mathf.Abs(x - 3) + Mathf.Abs(y - 3)) <= 1 ? new Color32(255, 255, 255, 255) : new Color32(255, 236, 200, 170);
        Save("Twinkle", tw, 7, 7, 32f, new Vector2(0.5f, 0.5f));

        AssetDatabase.SaveAssets();
        return $"door {DW}x{DH} @ {DoorPPU:0.0} PPU, leaf, hallway, spill, twinkle";
    }

    // The açaí shop still, kept as SpriteCook drew it.
    public static string Still()
    {
        Directory.CreateDirectory(Dir);
        string src = $"{RawDir}/AcaiShop.png";
        if (!File.Exists(src)) throw new System.Exception($"missing {src}");
        File.Copy(src, $"{Dir}/AcaiShop.png", true);
        AssetDatabase.ImportAsset($"{Dir}/AcaiShop.png", ImportAssetOptions.ForceSynchronousImport);
        var imp = SpriteImporter($"{Dir}/AcaiShop.png", 100, SpriteImportMode.Single);
        imp.maxTextureSize = 4096; imp.SaveAndReimport();
        AssetDatabase.SaveAssets();
        return $"açaí still {imp.GetType().Name} imported";
    }

    static Sprite Save(string name, Color32[] px, int w, int h, float ppu, Vector2 pivot)
    {
        string path = $"{Dir}/{name}.png";
        WritePng(path, px, w, h);
        var imp = SpriteImporter(path, ppu, SpriteImportMode.Single);
        var s = new TextureImporterSettings(); imp.ReadTextureSettings(s);
        s.spriteAlignment = (int)SpriteAlignment.Custom; s.spritePivot = pivot; s.spriteMeshType = SpriteMeshType.FullRect;
        imp.SetTextureSettings(s); imp.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    static void WritePng(string path, Color32[] px, int w, int h)
    {
        var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
        t.SetPixels32(px);
        File.WriteAllBytes(path, t.EncodeToPNG());
        Object.DestroyImmediate(t);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
    }

    static TextureImporter SpriteImporter(string path, float ppu, SpriteImportMode mode)
    {
        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        imp.textureType = TextureImporterType.Sprite;
        imp.spriteImportMode = mode;
        imp.spritePixelsPerUnit = ppu;
        imp.filterMode = FilterMode.Point;
        imp.mipmapEnabled = false;
        imp.alphaIsTransparency = true;
        imp.textureCompression = TextureImporterCompression.Uncompressed;
        imp.SaveAndReimport();
        return imp;
    }

    static Material Unlit() => AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(AssetDatabase.FindAssets("Sprite-Unlit-Default t:Material").First()));
    static Sprite Load(string name) => AssetDatabase.LoadAssetAtPath<Sprite>($"{Dir}/{name}.png");
    static Sprite[] Frames(string who, string anim) => AssetDatabase.LoadAllAssetsAtPath($"{Dir}/{who}_Sheet.png").OfType<Sprite>()
        .Where(s => s.name.StartsWith($"{who}_{anim}_")).OrderBy(s => s.name).ToArray();

    // ============================================================ the street (Brawler.unity)

    public static string Street()
    {
        var scene = EditorSceneManager.OpenScene(BrawlerPath, OpenSceneMode.Single);
        var roots = scene.GetRootGameObjects();
        var arena = roots.First(g => g.name == "Arena").transform;
        var building = arena.Find("Building");
        var player = roots.Select(g => g.GetComponentInChildren<PlayerController>(true)).First(p => p);
        var follow = Object.FindAnyObjectByType<CameraFollow>();
        var unlit = Unlit();
        var log = new System.Text.StringBuilder();

        foreach (var n in new[] { "Front Door" }) for (Transform t; (t = building.Find(n)) != null;) Object.DestroyImmediate(t.gameObject);
        foreach (var n in new[] { "Door Spill", "Trevor", "Marina", "Ending" }) for (Transform t; (t = arena.Find(n)) != null;) Object.DestroyImmediate(t.gameObject);
        foreach (var g in roots.Where(g => g && g.name == "Ending")) Object.DestroyImmediate(g);

        // ---- the door, set into the wall between the window and the RUA 1033 pillar ----
        var door = new GameObject("Front Door").transform;
        door.SetParent(building, false);
        door.position = DoorBottomLeft;
        SpriteRenderer Part(string name, Transform parent, Sprite s, int order, Vector3 local, Material m = null)
        {
            var r = new GameObject(name).AddComponent<SpriteRenderer>();
            r.transform.SetParent(parent, false);
            r.transform.localPosition = local;
            r.sprite = s; r.sortingOrder = order;
            if (m) r.sharedMaterial = m;
            return r;
        }
        var buildingArt = building.GetComponentInChildren<SpriteRenderer>();
        int baseOrder = buildingArt ? buildingArt.sortingOrder : 0;
        var leafPos = new Vector3(LeafX / DoorPPU, 3f / DoorPPU, 0f);
        var inside = Part("Hallway", door, Load("Door_Inside"), baseOrder + 1, leafPos, unlit);
        Part("Frame", door, Load("Door_Frame"), baseOrder + 2, Vector3.zero, buildingArt ? buildingArt.sharedMaterial : null);
        var leafT = new GameObject("Leaf").transform;
        leafT.SetParent(door, false); leafT.localPosition = leafPos;
        var leafArt = Part("Art", leafT, Load("Door_Leaf"), baseOrder + 3, Vector3.zero, buildingArt ? buildingArt.sharedMaterial : null);
        var glow = new GameObject("Hallway Light").AddComponent<Light2D>();
        glow.transform.SetParent(door, false);
        glow.transform.localPosition = new Vector3(DW / 2f / DoorPPU, 0.5f, 0f);
        glow.lightType = Light2D.LightType.Point;
        glow.color = new Color(1f, 0.38f, 0.28f);
        glow.pointLightOuterRadius = 3.2f; glow.pointLightInnerRadius = 0.3f; glow.falloffIntensity = 0.6f;
        glow.intensity = 0f; glow.enabled = false;
        var threshold = new GameObject("Threshold").transform;
        threshold.SetParent(door, false);
        threshold.localPosition = new Vector3(DW / 2f / DoorPPU, 0.38f + 0.05f, 0f);   // a character's root: 0.38 above the feet

        var spill = Part("Door Spill", arena, Load("Door_Spill"), -900, Vector3.zero, unlit);
        spill.transform.position = new Vector3(DoorBottomLeft.x + DW / 2f / DoorPPU, DoorBottomLeft.y + 0.05f, 0f);
        spill.color = Color.clear;

        var ed = door.gameObject.AddComponent<EndingDoor>();
        Set(ed, "leaf", leafT); Set(ed, "leafArt", leafArt); Set(ed, "inside", inside); Set(ed, "spill", spill);
        Set(ed, "glow", glow); Set(ed, "threshold", threshold);
        log.Append($"door at {DoorBottomLeft}; ");

        // ---- Trevor and Marina, waiting inside (inactive until they step out) ----
        var felipeArt = player.GetComponentsInChildren<SpriteRenderer>(true).First(r => r.name == "Felipe");
        var shadow = player.transform.Find("Shadow");
        EndingActor Actor(string name, float x)
        {
            var root = new GameObject(name);
            root.transform.SetParent(arena, false);
            root.transform.position = new Vector3(x, 0.5f, 0f);
            root.AddComponent<SortingGroup>(); root.AddComponent<YSort>();
            if (shadow) { var sh = Object.Instantiate(shadow.gameObject, root.transform); sh.name = "Shadow"; sh.transform.localPosition = shadow.localPosition; }
            var body = new GameObject("Body").AddComponent<SpriteRenderer>();
            body.transform.SetParent(root.transform, false);
            body.transform.localPosition = felipeArt.transform.localPosition.y < 0f ? new Vector3(0f, felipeArt.transform.localPosition.y, 0f) : new Vector3(0f, -0.38f, 0f);
            body.sharedMaterial = felipeArt.sharedMaterial;
            body.sortingOrder = felipeArt.sortingOrder;
            var a = root.AddComponent<EndingActor>();
            Set(a, "body", body);
            SetArr(a, "idle", Frames(name, "Idle")); SetArr(a, "walk", Frames(name, "Walk"));
            SetArr(a, "wave", Frames(name, "Wave")); SetArr(a, "cheer", Frames(name, "Cheer"));
            body.sprite = Frames(name, "Idle").FirstOrDefault();
            string headFile = $"{RawDir}/../{name}_head.txt";
            if (File.Exists(headFile)) Set(a, "portraitRegion", JsonUtility.FromJson<Rect>(File.ReadAllText(headFile)));
            root.SetActive(false);
            return a;
        }
        var trevor = Actor("Trevor", 6.6f);
        var marina = Actor("Marina", 6.3f);

        // ---- the cutscene ----
        var ending = new GameObject("Ending").AddComponent<EndingCutscene>();
        Set(ending, "door", ed); Set(ending, "trevor", trevor); Set(ending, "marina", marina);
        Set(ending, "cameraFollow", follow);
        var felipePortrait = AssetDatabase.LoadAllAssetsAtPath("Assets/Sprites/FabulousFelipe_Sheet.png").OfType<Sprite>().First(s => s.name == "UI_Portrait");
        Set(ending, "felipePortrait", felipePortrait);
        log.Append($"actors + cutscene (Felipe art local y {felipeArt.transform.localPosition.y:0.00}, shadow {(shadow ? "cloned" : "none")})");

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        return log.ToString();
    }

    // ============================================================ Ending.unity

    public static string EndingScene()
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
        var cam = camGo.AddComponent<Camera>();
        cam.orthographic = true; cam.orthographicSize = 5f; cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = Color.black;
        camGo.transform.position = new Vector3(0, 0, -10);
        camGo.AddComponent<AudioListener>();

        var still = new GameObject("Acai Shop").AddComponent<SpriteRenderer>();
        still.sprite = Load("AcaiShop");
        still.sharedMaterial = Unlit();
        var ending = camGo.AddComponent<AcaiEnding>();
        Set(ending, "still", still);
        Set(ending, "twinkle", Load("Twinkle"));
        EditorSceneManager.SaveScene(scene, EndingScenePath);

        // Into the build, straight after the street.
        var list = EditorBuildSettings.scenes.Where(s => s.path != EndingScenePath).ToList();
        int at = list.FindIndex(s => s.path == BrawlerPath);
        list.Insert(at < 0 ? list.Count : at + 1, new EditorBuildSettingsScene(EndingScenePath, true));
        EditorBuildSettings.scenes = list.ToArray();
        AssetDatabase.SaveAssets();
        string size = still.sprite ? $"{still.sprite.rect.width}x{still.sprite.rect.height}" : "missing";
        EditorSceneManager.OpenScene(BrawlerPath, OpenSceneMode.Single);
        return $"Ending.unity (still {size}), build index {at + 1}";
    }

    // ---- serialized-field helpers ----
    static void Set(Object o, string field, object value)
    {
        var so = new SerializedObject(o);
        var p = so.FindProperty(field) ?? throw new System.Exception($"{o.GetType().Name}.{field} not found");
        switch (value)
        {
            case Object obj: p.objectReferenceValue = obj; break;
            case Rect r: p.rectValue = r; break;
            case float f: p.floatValue = f; break;
            case Vector2 v: p.vector2Value = v; break;
            case null: p.objectReferenceValue = null; break;
        }
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    static void SetArr(Object o, string field, Object[] values)
    {
        var so = new SerializedObject(o);
        var p = so.FindProperty(field);
        p.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        so.ApplyModifiedPropertiesWithoutUndo();
    }
}

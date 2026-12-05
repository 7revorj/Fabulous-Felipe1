using System.Collections.Generic;
using System.IO;
using System.Linq;
using Ghastly;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.U2D.Sprites;
using UnityEngine;
using UnityEngine.SceneManagement;

// Builds the title screen, Assets/Scenes/Title.unity, from the art on FabulousFelipe_Sheet.png:
//  - slices the FABULOUS FELIPE logo (UI_Title) into its letters, the swoosh and the crown, each with a white
//    silhouette for flashes, packed into Assets/Sprites/Title/TitleParts.png
//  - paints a sunburst background, CRT scanlines, a vignette and a pixel-font PRESS START
//  - lays out the scene (logo, portrait, background, overlays) with a TitleScreen component wired up
//  - puts Title first in the build so the game boots into it, then Brawler.
// Re-runnable: TitleScreenBuilder.All()
public static class TitleScreenBuilder
{
    const string SheetPath = "Assets/Sprites/FabulousFelipe_Sheet.png";
    const string Dir = "Assets/Sprites/Title";
    const string ScenePath = "Assets/Scenes/Title.unity";
    const float PPU = 100f;

    static Color[] sheet; static int SW, SH;
    static Dictionary<string, Sprite> sprites;

    static void Load()
    {
        var t = new Texture2D(2, 2); t.LoadImage(File.ReadAllBytes(SheetPath));
        SW = t.width; SH = t.height; sheet = t.GetPixels(); Object.DestroyImmediate(t);
        sprites = AssetDatabase.LoadAllAssetsAtPath(SheetPath).OfType<Sprite>().ToDictionary(s => s.name);
    }

    // ---------------- Logo segmentation ----------------
    public class Piece { public string name; public int x0 = int.MaxValue, y0 = int.MaxValue, x1 = -1, y1 = -1; public List<int> px = new(); public float cx, cy; }

    // Labels every opaque logo pixel. Returns pieces in order: FABULOUS letters, FELIPE letters, swoosh, crown.
    public static List<Piece> Segment(out Color[] logo, out int w, out int h)
    {
        var r = sprites["UI_Title"].rect;
        w = (int)r.width; h = (int)r.height;
        logo = new Color[w * h];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) logo[y * w + x] = sheet[((int)r.y + y) * SW + (int)r.x + x];
        var L = logo; int W = w, H = h;
        int TD(int i) => H - 1 - i / W;   // top-down row
        bool Opaque(int i) => L[i].a > 0.5f;
        bool Dark(int i) => Mathf.Max(L[i].r, Mathf.Max(L[i].g, L[i].b)) < 0.27f;
        // Only the crown's gold (and its bright glints): the top of the F shares this corner.
        bool Gold(int i) { var c = L[i]; return c.r > 0.35f && c.b < c.g * 0.95f; }   // yellows/oranges, not pinks (pink has more blue than green)
        bool Crown(int i) => TD(i) < 60 && i % W < 100 && Gold(i);
        int Hue(int i) => L[i].r > L[i].b * 1.05f ? 1 : 2;   // 1 pink, 2 purple

        var label = new int[W * H];   // 0 none, else piece index + 1
        var pieces = new List<Piece>();
        // Fill components by hue.
        var seen = new bool[W * H]; var st = new Stack<int>();
        var comps = new List<(List<int> px, int hue)>();
        for (int s = 0; s < W * H; s++)
        {
            if (seen[s] || !Opaque(s) || Dark(s) || Crown(s)) continue;
            int hue = Hue(s); var list = new List<int>();
            seen[s] = true; st.Push(s);
            while (st.Count > 0)
            {
                int i = st.Pop(); list.Add(i); int x = i % W, y = i / W;
                for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++)
                {
                    int nx = x + dx, ny = y + dy; if (nx < 0 || ny < 0 || nx >= W || ny >= H) continue;
                    int j = ny * W + nx;
                    if (!seen[j] && Opaque(j) && !Dark(j) && !Crown(j) && Hue(j) == hue) { seen[j] = true; st.Push(j); }
                }
            }
            if (list.Count >= 80) comps.Add((list, hue));
        }
        float CY(List<int> l) => (float)l.Average(i => TD(i));
        float CX(List<int> l) => (float)l.Average(i => i % W);
        var swooshPx = comps.Where(c => c.hue == 1 && CY(c.px) > 175).SelectMany(c => c.px).ToList();
        var fab = comps.Where(c => c.hue == 1 && CY(c.px) <= 175).OrderBy(c => CX(c.px)).ToList();
        var fel = comps.Where(c => c.hue == 2).OrderBy(c => CX(c.px)).ToList();
        // Merge pieces of one letter (a highlight that split off): overlapping column ranges.
        List<List<int>> Merge(List<(List<int> px, int hue)> cs)
        {
            var o = new List<List<int>>();
            foreach (var c in cs)
            {
                int a0 = c.px.Min(i => i % W), a1 = c.px.Max(i => i % W);
                var hit = o.FirstOrDefault(l => { int b0 = l.Min(i => i % W), b1 = l.Max(i => i % W); return Mathf.Min(a1, b1) - Mathf.Max(a0, b0) > (a1 - a0) * 0.6f; });
                if (hit != null) hit.AddRange(c.px); else o.Add(new List<int>(c.px));
            }
            return o;
        }
        // Split letters whose fills touch (FELIPE's F and E): erode until the bridge breaks, then grow the halves back.
        List<List<int>> Split(List<List<int>> letters, int expected)
        {
            while (letters.Count < expected)
            {
                var widest = letters.OrderByDescending(l => l.Max(i => i % W) - l.Min(i => i % W)).First();
                var set = new HashSet<int>(widest);
                List<List<int>> parts = null;
                var core = set;
                for (int it = 0; it < 6 && (parts == null || parts.Count < 2); it++)
                {
                    core = new HashSet<int>(core.Where(i => { int x = i % W, y = i / W;
                        for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++) if (!core.Contains((y + dy) * W + x + dx)) return false; return true; }));
                    var seenC = new HashSet<int>(); parts = new List<List<int>>();
                    foreach (var s0 in core)
                    {
                        if (seenC.Contains(s0)) continue;
                        var part = new List<int>(); var stk = new Stack<int>(); stk.Push(s0); seenC.Add(s0);
                        while (stk.Count > 0) { int i = stk.Pop(); part.Add(i); int x = i % W, y = i / W;
                            for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++) { int j = (y + dy) * W + x + dx; if (core.Contains(j) && seenC.Add(j)) stk.Push(j); } }
                        if (part.Count >= 60) parts.Add(part);
                    }
                }
                if (parts == null || parts.Count < 2) break;
                // Grow the cores back over the original pixels.
                var own = new Dictionary<int, int>(); var bq = new Queue<int>();
                for (int k = 0; k < parts.Count; k++) foreach (var i in parts[k]) { own[i] = k; bq.Enqueue(i); }
                while (bq.Count > 0) { int i = bq.Dequeue(), x = i % W, y = i / W;
                    foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }) { int j = (y + dy) * W + x + dx; if (set.Contains(j) && !own.ContainsKey(j)) { own[j] = own[i]; bq.Enqueue(j); } } }
                int at = letters.IndexOf(widest);
                letters.RemoveAt(at);
                letters.InsertRange(at, parts.Select((_, k) => own.Where(kv => kv.Value == k).Select(kv => kv.Key).ToList()).OrderBy(l => l.Average(i => i % W)));
            }
            return letters;
        }
        var fabL = Split(Merge(fab), 8); var felL = Split(Merge(fel), 6);
        string[] fabNames = "FABULOUS".Select(c => c.ToString()).ToArray(), felNames = "FELIPE".Select(c => c.ToString()).ToArray();
        void Add(string name, List<int> px) { var p = new Piece { name = name }; pieces.Add(p); foreach (var i in px) label[i] = pieces.Count; }
        for (int k = 0; k < fabL.Count; k++) Add("Fab_" + k + "_" + (k < fabNames.Length ? fabNames[k] : "?"), fabL[k]);
        for (int k = 0; k < felL.Count; k++) Add("Fel_" + k + "_" + (k < felNames.Length ? felNames[k] : "?"), felL[k]);
        Add("Swoosh", swooshPx);
        Add("Crown", Enumerable.Range(0, W * H).Where(i => Opaque(i) && Crown(i)).ToList());

        // Outlines and stray bits go to the nearest piece (multi-source BFS through opaque pixels).
        var q = new Queue<int>();
        for (int i = 0; i < W * H; i++) if (label[i] > 0) q.Enqueue(i);
        while (q.Count > 0)
        {
            int i = q.Dequeue(), x = i % W, y = i / W;
            foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                int nx = x + dx, ny = y + dy; if (nx < 0 || ny < 0 || nx >= W || ny >= H) continue;
                int j = ny * W + nx;
                if (label[j] == 0 && Opaque(j)) { label[j] = label[i]; q.Enqueue(j); }
            }
        }
        for (int i = 0; i < W * H; i++)
        {
            if (label[i] == 0) continue;
            var p = pieces[label[i] - 1]; int x = i % W, y = i / W;
            p.px.Add(i); p.x0 = Mathf.Min(p.x0, x); p.x1 = Mathf.Max(p.x1, x); p.y0 = Mathf.Min(p.y0, y); p.y1 = Mathf.Max(p.y1, y);
        }
        foreach (var p in pieces) { p.cx = (p.x0 + p.x1 + 1) * 0.5f; p.cy = (p.y0 + p.y1 + 1) * 0.5f; }
        return pieces;
    }

    public static string Probe(string outPath)
    {
        Load();
        var pieces = Segment(out var logo, out int w, out int h);
        var o = new Texture2D(w * 2, h * 2);
        var cols = new[] { Color.red, Color.green, Color.blue, Color.yellow, Color.cyan, Color.magenta, new Color(1, 0.5f, 0), new Color(0.5f, 0, 1), Color.white, new Color(0.3f, 0.8f, 0.3f) };
        var lab = new int[w * h]; for (int k = 0; k < pieces.Count; k++) foreach (var i in pieces[k].px) lab[i] = k + 1;
        for (int y = 0; y < h * 2; y++) for (int x = 0; x < w * 2; x++)
        {
            int i = (y / 2) * w + x / 2;
            o.SetPixel(x, y, lab[i] == 0 ? Color.black : Color.Lerp(cols[(lab[i] - 1) % cols.Length], logo[i], 0.35f));
        }
        File.WriteAllBytes(outPath, o.EncodeToPNG());
        return string.Join(", ", pieces.Select(p => $"{p.name}({p.px.Count})"));
    }

    // ---------------- Textures ----------------
    static Sprite SaveSprite(string name, Color32[] px, int w, int h, float ppu, Vector2 pivot, FilterMode filter = FilterMode.Point, TextureWrapMode wrap = TextureWrapMode.Clamp)
    {
        string path = $"{Dir}/{name}.png";
        var t = new Texture2D(w, h, TextureFormat.RGBA32, false); t.SetPixels32(px);
        File.WriteAllBytes(path, t.EncodeToPNG()); Object.DestroyImmediate(t);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        imp.textureType = TextureImporterType.Sprite; imp.spriteImportMode = SpriteImportMode.Single;
        imp.spritePixelsPerUnit = ppu;
        var st = new TextureImporterSettings(); imp.ReadTextureSettings(st);
        st.spriteAlignment = (int)SpriteAlignment.Custom; st.spritePivot = pivot; st.spriteMeshType = SpriteMeshType.FullRect;
        imp.SetTextureSettings(st);
        imp.filterMode = filter; imp.wrapMode = wrap; imp.mipmapEnabled = false; imp.alphaIsTransparency = true;
        imp.textureCompression = TextureImporterCompression.Uncompressed; imp.maxTextureSize = 2048;
        imp.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    static readonly float[,] Bayer = { { 0, 8, 2, 10 }, { 12, 4, 14, 6 }, { 3, 11, 1, 9 }, { 15, 7, 13, 5 } };

    // Retro sunburst: alternating purple rays, a hot pink glow in the middle, ordered dithering instead of smooth gradients.
    static Sprite Sunburst()
    {
        const int N = 256; var px = new Color32[N * N];
        Color a = new Color32(54, 30, 100, 255), b = new Color32(36, 20, 70, 255), glow = new Color32(150, 48, 140, 255), edge = new Color32(16, 9, 30, 255);
        for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
        {
            float dx = x + 0.5f - N / 2f, dy = y + 0.5f - N / 2f, r = Mathf.Sqrt(dx * dx + dy * dy) / (N / 2f);
            float ang = Mathf.Atan2(dy, dx) / (Mathf.PI * 2f) + 0.5f;
            var c = Mathf.Repeat(ang * 20f, 1f) < 0.5f ? a : b;
            float th = (Bayer[y % 4, x % 4] + 0.5f) / 16f;
            float g = Mathf.Clamp01(1f - r / 0.45f);           // centre glow, dithered in steps
            if (g * 1.2f > th) c = Color.Lerp(c, glow, Mathf.Round(g * 3f) / 3f * 0.7f);
            float e = Mathf.Clamp01((r - 0.55f) / 0.45f);       // darkening toward the corners, dithered
            if (e > th) c = Color.Lerp(c, edge, 0.4f + 0.6f * Mathf.Round(e * 3f) / 3f);
            px[y * N + x] = c;
        }
        return SaveSprite("Sunburst", px, N, N, 18f, new Vector2(0.5f, 0.5f));
    }

    static Sprite Solid(string name, Color32 c) { var px = Enumerable.Repeat(c, 16).ToArray(); return SaveSprite(name, px, 4, 4, 4f, new Vector2(0.5f, 0.5f)); }

    static Sprite Scanlines()
    {
        // 128 wide so the tiled overlay needs few tiles (a 1px-wide tile would need ~1M vertices).
        const int W = 128; var px = new Color32[W * 3];
        for (int x = 0; x < W; x++) { px[x] = new Color32(0, 0, 0, 150); px[W + x] = px[2 * W + x] = new Color32(0, 0, 0, 0); }
        return SaveSprite("Scanlines", px, W, 3, 100f, new Vector2(0.5f, 0.5f), FilterMode.Point, TextureWrapMode.Repeat);
    }

    static Sprite Vignette()
    {
        const int W = 160, H = 90; var px = new Color32[W * H];
        for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
        {
            float dx = (x + 0.5f) / W * 2f - 1f, dy = (y + 0.5f) / H * 2f - 1f;
            float d = Mathf.Sqrt(dx * dx * 0.8f + dy * dy);
            px[y * W + x] = new Color32(8, 4, 16, (byte)(Mathf.Clamp01((d - 0.65f) / 0.6f) * 230));
        }
        return SaveSprite("Vignette", px, W, H, 16f, new Vector2(0.5f, 0.5f), FilterMode.Bilinear);
    }

    // 5x7 pixel font, just the letters needed.
    static readonly Dictionary<char, string[]> Font = new()
    {
        ['P'] = new[] { "####.", "#...#", "#...#", "####.", "#....", "#....", "#...." },
        ['R'] = new[] { "####.", "#...#", "#...#", "####.", "#.#..", "#..#.", "#...#" },
        ['E'] = new[] { "#####", "#....", "#....", "####.", "#....", "#....", "#####" },
        ['S'] = new[] { ".####", "#....", "#....", ".###.", "....#", "....#", "####." },
        ['T'] = new[] { "#####", "..#..", "..#..", "..#..", "..#..", "..#..", "..#.." },
        ['A'] = new[] { ".###.", "#...#", "#...#", "#####", "#...#", "#...#", "#...#" },
    };

    // Arcade text: yellow-to-pink gradient by row, dark outline, drop shadow. white = flash silhouette.
    static Sprite PixelText(string name, string text, bool white)
    {
        int gw = 6, pad = 2, w = text.Sum(c => c == ' ' ? 4 : gw) - 1 + pad * 2 + 1, h = 7 + pad * 2 + 1;
        var fill = new bool[w * h];
        int cx = pad;
        foreach (char ch in text)
        {
            if (ch == ' ') { cx += 4; continue; }
            var g = Font[ch];
            for (int r = 0; r < 7; r++) for (int c = 0; c < 5; c++) if (g[r][c] == '#') fill[(h - 1 - pad - r) * w + cx + c] = true;
            cx += gw;
        }
        Color32[] grad = { new(255, 240, 140, 255), new(255, 222, 110, 255), new(255, 190, 80, 255), new(255, 150, 90, 255), new(255, 110, 130, 255), new(250, 80, 160, 255), new(220, 60, 170, 255) };
        var px = new Color32[w * h];
        bool F(int x, int y) => x >= 0 && y >= 0 && x < w && y < h && fill[y * w + x];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
        {
            int i = y * w + x;
            if (F(x, y)) { int row = h - 1 - pad - y; px[i] = white ? new Color32(255, 255, 255, 255) : grad[Mathf.Clamp(row, 0, 6)]; continue; }
            bool near = false; for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++) near |= F(x + dx, y + dy);
            if (near) { px[i] = white ? new Color32(255, 255, 255, 255) : new Color32(40, 10, 50, 255); continue; }
            if (!white && (F(x - 1, y + 1) || F(x - 2, y + 2))) px[i] = new Color32(20, 6, 30, 200);   // drop shadow
        }
        return SaveSprite(name, px, w, h, 14f, new Vector2(0.5f, 0.5f));
    }

    // ---------------- Gothic subtitle ----------------
    // Hand-drawn pixel blackletter: 11 rows (0-2 ascenders, 3-8 x-height, 9-10 descenders), 2px stems.
    static string[] G(int top, params string[] rows)
    {
        int w = rows[0].Length; var o = new string[11];
        for (int r = 0; r < 11; r++) o[r] = r >= top && r - top < rows.Length ? rows[r - top] : new string('.', w);
        return o;
    }
    static readonly Dictionary<char, string[]> Goth = new()
    {
        ['E'] = G(0, "..####.", ".##..##", "##...#.", "##.....", "#####..", "##.....", "##....#", ".##..##", "..####."),
        ['M'] = G(0, "#.##.##..", "########.", "##.##.##.", "##.##.##.", "##.##.##.", "##.##.##.", "##.##.##.", "##.##.##.", "#..#..###"),
        ['S'] = G(0, "..####.", ".##..##", "##.....", ".##....", "..###..", "....##.", ".....##", "##..##.", ".####.."),
        ['s'] = G(3, ".###", "##..", ".##.", "..##", "..##", "###."),
        ['c'] = G(3, ".###", "##..", "##..", "##..", "##..", ".###"),
        ['a'] = G(3, ".###.", "...##", ".####", "##.##", "##.##", ".####"),
        ['p'] = G(3, "####.", "##.##", "##.##", "##.##", "####.", "##...", "##...", "#...."),
        ['e'] = G(3, ".##.", "##.#", "##.#", "###.", "##..", ".###"),
        ['f'] = G(0, "..##", ".##.", "##..", "##..", "####", "##..", "##..", "##..", "##..", "##..", "#..."),
        ['r'] = G(3, "##.#", "####", "##..", "##..", "##..", "##.."),
        ['o'] = G(3, ".###.", "##.##", "##.##", "##.##", "##.##", ".###."),
        ['m'] = G(3, "#######.", "##.##.##", "##.##.##", "##.##.##", "##.##.##", "##.##.##"),
        ['n'] = G(3, "####.", "##.##", "##.##", "##.##", "##.##", "##.##"),
        ['d'] = G(0, "..##.", "...##", "...##", ".####", "##.##", "##.##", "##.##", "##.##", ".####"),
        ['t'] = G(1, ".#..", "##..", "####", "##..", "##..", "##..", "##.#", ".##."),
        ['*'] = G(3, "..#..", ".###.", "#####", ".###.", "..#.."),
    };

    // mode 0: blood-red letters with drips, outline and shadow; 1: white silhouette; 2: soft red glow.
    static Sprite GothicText(string name, string text, int mode)
    {
        const int pad = 5, H = 11;
        int w = pad * 2 + text.Sum(c => c == ' ' ? 4 : Goth[c][0].Length + 1) - 1, h = H + pad * 2;
        var fill = new int[w * h];   // 0 empty, 1+row letter pixel, 100 drip
        int cx = pad;
        foreach (char ch in text)
        {
            if (ch == ' ') { cx += 4; continue; }
            var g = Goth[ch];
            for (int r = 0; r < H; r++) for (int c = 0; c < g[r].Length; c++)
                if (g[r][c] == '#') fill[(h - 1 - pad - r) * w + cx + c] = 1 + r;
            cx += g[0].Length + 1;
        }
        bool In(int x, int y) => x >= 0 && y >= 0 && x < w && y < h;
        int At(int x, int y) => In(x, y) ? fill[y * w + x] : 0;
        // Drips: a few stem bottoms on the baseline bleed downward.
        int baseY = h - 1 - pad - 8;
        for (int x = 0; x < w; x++)
        {
            if (At(x, baseY) == 0 || At(x, baseY - 1) != 0) continue;
            int hash = (x * 73 + 41) % 11;
            if (hash > 2) continue;
            int len = 1 + hash;
            for (int k = 1; k <= len && In(x, baseY - k); k++) fill[(baseY - k) * w + x] = 100;
        }
        Color32[] grad = { new(255, 120, 110, 255), new(255, 90, 90, 255), new(240, 60, 70, 255), new(225, 40, 55, 255), new(205, 25, 45, 255),
                           new(185, 15, 40, 255), new(165, 10, 35, 255), new(145, 6, 32, 255), new(125, 4, 30, 255), new(110, 3, 28, 255), new(95, 2, 25, 255) };
        var px = new Color32[w * h];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
        {
            int i = y * w + x, f = fill[i];
            if (mode == 2)
            {   // glow: distance to nearest letter pixel, stepped falloff
                float best = 99f;
                for (int dy = -4; dy <= 4; dy++) for (int dx = -4; dx <= 4; dx++) if (At(x + dx, y + dy) > 0) best = Mathf.Min(best, Mathf.Sqrt(dx * dx + dy * dy));
                float a = best > 4.5f ? 0f : Mathf.Round((1f - best / 4.5f) * 4f) / 4f * 0.8f;
                px[i] = new Color32(200, 0, 30, (byte)(a * 255));
                continue;
            }
            if (f > 0)
            {
                if (mode == 1) { px[i] = new Color32(255, 255, 255, 255); continue; }
                // a pale glint on the top-left edges of strokes, like candlelight on wet paint
                bool edge = f != 100 && At(x, y + 1) == 0 && At(x - 1, y) == 0;
                px[i] = f == 100 ? (At(x, y - 1) == 0 ? new Color32(150, 0, 25, 255) : new Color32(120, 0, 25, 255))
                      : edge ? new Color32(255, 190, 170, 255) : grad[Mathf.Clamp(f - 1, 0, 10)];
                continue;
            }
            bool near = false; for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++) near |= At(x + dx, y + dy) > 0;
            if (near) { px[i] = mode == 1 ? new Color32(255, 255, 255, 255) : new Color32(18, 0, 8, 255); continue; }
            if (mode == 0 && (At(x - 1, y + 1) > 0 || At(x - 2, y + 2) > 0)) px[i] = new Color32(10, 0, 6, 190);
        }
        return SaveSprite(name, px, w, h, 26f, new Vector2(0.5f, 0.5f));
    }


    // Packs every piece and its white silhouette into one texture; returns the sprites by name and each piece's pivot.
    static Dictionary<string, Sprite> LogoAtlas(List<Piece> pieces, Color[] logo, int w, int h, out Dictionary<string, Vector2> pivots)
    {
        const string path = Dir + "/TitleParts.png";
        const int AW = 1024, P = 2;
        var rects = new List<(string name, RectInt r, Piece p, bool white)>();
        int x = 0, y = 0, rowH = 0;
        foreach (var white in new[] { false, true })
            foreach (var p in pieces)
            {
                int pw = p.x1 - p.x0 + 1 + P * 2, ph = p.y1 - p.y0 + 1 + P * 2;
                if (x + pw > AW) { x = 0; y += rowH; rowH = 0; }
                rects.Add((p.name + (white ? "_White" : ""), new RectInt(x, y, pw, ph), p, white));
                x += pw; rowH = Mathf.Max(rowH, ph);
            }
        int AH = 1; while (AH < y + rowH) AH <<= 1;
        var px = new Color32[AW * AH];
        var piv = new Dictionary<string, Vector2>();
        pivots = piv;
        foreach (var (name, r, p, white) in rects)
        {
            foreach (var i in p.px)
            {
                int lx = i % w - p.x0 + P, ly = i / w - p.y0 + P;
                Color c = logo[i];
                px[(r.y + ly) * AW + r.x + lx] = white ? new Color32(255, 255, 255, (byte)(c.a * 255)) : (Color32)c;
            }
            Vector2 pivot = new(0.5f, 0.5f);
            if (p.name == "Swoosh")
            {   // the left tip, so it can brush in from there
                var left = p.px.Where(i => i % w < p.x0 + 12).ToList();
                pivot = new Vector2((float)P / r.width, ((float)left.Average(i => i / w) - p.y0 + P + 0.5f) / r.height);
            }
            piv[name] = pivot;
        }
        var t = new Texture2D(AW, AH, TextureFormat.RGBA32, false); t.SetPixels32(px);
        File.WriteAllBytes(path, t.EncodeToPNG()); Object.DestroyImmediate(t);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        imp.textureType = TextureImporterType.Sprite; imp.spriteImportMode = SpriteImportMode.Multiple;
        imp.spritePixelsPerUnit = PPU; imp.filterMode = FilterMode.Point; imp.mipmapEnabled = false;
        imp.textureCompression = TextureImporterCompression.Uncompressed; imp.alphaIsTransparency = true;
        imp.SaveAndReimport();
        var f = new SpriteDataProviderFactories(); f.Init();
        var dp = f.GetSpriteEditorDataProviderFromObject(imp); dp.InitSpriteEditorDataProvider();
        var existing = dp.GetSpriteRects().ToDictionary(s => s.name, s => s.spriteID);
        var srs = rects.Select(r => new SpriteRect
        {
            name = r.name, rect = new Rect(r.r.x, r.r.y, r.r.width, r.r.height), alignment = SpriteAlignment.Custom,
            pivot = piv[r.name], spriteID = existing.TryGetValue(r.name, out var id) ? id : GUID.Generate(),
        }).ToArray();
        dp.SetSpriteRects(srs);
        dp.GetDataProvider<ISpriteNameFileIdDataProvider>()?.SetNameFileIdPairs(srs.Select(s => new SpriteNameFileIdPair(s.name, s.spriteID)));
        dp.Apply(); imp.SaveAndReimport();
        return AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>().ToDictionary(s => s.name);
    }

    static Sprite WhiteOf(string name, Sprite src)
    {
        var r = src.rect; int w = (int)r.width, h = (int)r.height; var px = new Color32[w * h];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
        {
            var c = sheet[((int)r.y + y) * SW + (int)r.x + x];
            px[y * w + x] = new Color32(255, 255, 255, (byte)(c.a * 255));
        }
        return SaveSprite(name, px, w, h, src.pixelsPerUnit, new Vector2(src.pivot.x / w, src.pivot.y / h));
    }

    // ---------------- Scene ----------------
    public static string All()
    {
        Load();
        Directory.CreateDirectory(Dir);
        var pieces = Segment(out var logo, out int lw, out int lh);
        var atlas = LogoAtlas(pieces, logo, lw, lh, out var pivots);
        var sun = Sunburst(); var white = Solid("White", new Color32(255, 255, 255, 255)); var black = Solid("Black", new Color32(6, 3, 12, 255));
        var scan = Scanlines(); var vig = Vignette();
        var press = PixelText("PressStart", "PRESS START", false); var pressW = PixelText("PressStart_White", "PRESS START", true);
        var portraitW = WhiteOf("Portrait_White", sprites["UI_Portrait"]);
        var unlit = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(AssetDatabase.FindAssets("Sprite-Unlit-Default t:Material").First()));

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
        var cam = camGo.AddComponent<Camera>();
        cam.orthographic = true; cam.orthographicSize = 3f; cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color32(14, 8, 26, 255);
        camGo.transform.position = new Vector3(0, 0, -10);
        camGo.AddComponent<AudioListener>();

        SpriteRenderer SR(string name, Transform parent, Sprite s, int order, Vector3 pos, float scale = 1f)
        {
            var r = new GameObject(name).AddComponent<SpriteRenderer>();
            r.transform.SetParent(parent, false);
            r.transform.localPosition = pos; r.transform.localScale = Vector3.one * scale;
            r.sprite = s; r.sortingOrder = order; r.sharedMaterial = unlit;
            return r;
        }

        var root = new GameObject("Title").transform;
        var sunR = SR("Sunburst", root, sun, -100, new Vector3(0.6f, 0.4f, 0));

        // Portrait (left), as on the sheet: Felipe pointing at you.
        var portrait = new GameObject("Portrait").transform;
        portrait.SetParent(root, false); portrait.localPosition = new Vector3(-3.25f, 0.2f, 0); portrait.localScale = Vector3.one * 1.12f;
        SR("Art", portrait, sprites["UI_Portrait"], 10, Vector3.zero);
        var pFlash = SR("Flash", portrait, portraitW, 11, Vector3.zero);

        // Logo (right), each piece at its place in the original art.
        var logoT = new GameObject("Logo").transform;
        logoT.SetParent(root, false); logoT.localPosition = new Vector3(2.05f, 1.0f, 0); logoT.localScale = Vector3.one * 1.35f;
        TitleScreen.Part MakePart(Piece p, int order, bool ghosts)
        {
            var pv = pivots[p.name];
            var a = atlas[p.name];
            // Pivot position in logo pixels -> local units around the logo's centre.
            float px = p.x0 - 2 + pv.x * a.rect.width, py = p.y0 - 2 + pv.y * a.rect.height;
            var t = new GameObject(p.name).transform;
            t.SetParent(logoT, false); t.localPosition = new Vector3((px - lw / 2f) / PPU, (py - lh / 2f) / PPU, 0);
            var part = new TitleScreen.Part { root = t };
            part.art = SR("Art", t, a, order, Vector3.zero);
            part.flash = SR("Flash", t, atlas[p.name + "_White"], order + 20, Vector3.zero);
            if (ghosts)
            {
                part.ghostA = SR("GhostCyan", t, atlas[p.name + "_White"], order - 2, Vector3.zero); part.ghostA.color = new Color(0.2f, 1f, 1f, 0.75f);
                part.ghostB = SR("GhostMagenta", t, atlas[p.name + "_White"], order - 1, Vector3.zero); part.ghostB.color = new Color(1f, 0.2f, 0.75f, 0.75f);
            }
            var c = part.flash.color; c.a = 0; part.flash.color = c;
            return part;
        }
        var fab = pieces.Where(p => p.name.StartsWith("Fab_")).Select(p => MakePart(p, 24, false)).ToArray();
        var fel = pieces.Where(p => p.name.StartsWith("Fel_")).Select(p => MakePart(p, 22, true)).ToArray();
        var swoosh = MakePart(pieces.First(p => p.name == "Swoosh"), 20, false);
        var crown = MakePart(pieces.First(p => p.name == "Crown"), 30, false);

        // Subtitle: gothic, pops in after the crown's flash.
        const string sub = "Escape from Madame Satan";
        var subT = new GameObject("Subtitle").transform; subT.SetParent(root, false); subT.localPosition = new Vector3(2.1f, -0.75f, 0);
        var subGlow = SR("Glow", subT, GothicText("Subtitle_Glow", sub, 2), 39, Vector3.zero);
        var subPart = new TitleScreen.Part { root = subT, art = SR("Art", subT, GothicText("Subtitle", sub, 0), 40, Vector3.zero), flash = SR("Flash", subT, GothicText("Subtitle_White", sub, 1), 41, Vector3.zero) };
        { var c = subPart.flash.color; c.a = 0; subPart.flash.color = c; }

        var press0 = SR("PressStart", root, press, 50, new Vector3(2.05f, -2.4f, 0));
        var pressF = SR("Flash", press0.transform, pressW, 51, Vector3.zero);

        // Overlays: vignette, CRT scanlines, flash and fade.
        var vigR = SR("Vignette", root, vig, 90, Vector3.zero); vigR.transform.localScale = new Vector3(11.5f / (160 / 16f), 6.6f / (90 / 16f), 1);
        var scanR = SR("Scanlines", root, scan, 95, Vector3.zero);
        scanR.drawMode = SpriteDrawMode.Tiled; scanR.size = new Vector2(12f, 7f); scanR.color = new Color(1, 1, 1, 0.55f);
        var flashR = SR("ScreenFlash", root, white, 100, Vector3.zero); flashR.transform.localScale = new Vector3(12f, 7f, 1f);
        var fadeR = SR("Fade", root, black, 110, Vector3.zero); fadeR.transform.localScale = new Vector3(12f, 7f, 1f);

        var ts = root.gameObject.AddComponent<TitleScreen>();
        var so = new SerializedObject(ts);
        void Parts(string field, TitleScreen.Part[] parts)
        {
            var arr = so.FindProperty(field); arr.arraySize = parts.Length;
            for (int k = 0; k < parts.Length; k++) WritePart(arr.GetArrayElementAtIndex(k), parts[k]);
        }
        void WritePart(SerializedProperty e, TitleScreen.Part p)
        {
            e.FindPropertyRelative("root").objectReferenceValue = p.root;
            e.FindPropertyRelative("art").objectReferenceValue = p.art;
            e.FindPropertyRelative("flash").objectReferenceValue = p.flash;
            e.FindPropertyRelative("ghostA").objectReferenceValue = p.ghostA;
            e.FindPropertyRelative("ghostB").objectReferenceValue = p.ghostB;
        }
        Parts("fabulous", fab); Parts("felipe", fel);
        WritePart(so.FindProperty("swoosh"), swoosh); WritePart(so.FindProperty("crown"), crown);
        so.FindProperty("logo").objectReferenceValue = logoT;
        WritePart(so.FindProperty("subtitle"), subPart);
        so.FindProperty("subtitleGlow").objectReferenceValue = subGlow;
        so.FindProperty("portrait").objectReferenceValue = portrait;
        so.FindProperty("portraitFlash").objectReferenceValue = pFlash;
        so.FindProperty("sunburst").objectReferenceValue = sunR.transform;
        var sb = so.FindProperty("sunburstRenderers"); sb.arraySize = 1; sb.GetArrayElementAtIndex(0).objectReferenceValue = sunR;
        so.FindProperty("pressStart").objectReferenceValue = press0;
        so.FindProperty("pressStartFlash").objectReferenceValue = pressF;
        so.FindProperty("screenFlash").objectReferenceValue = flashR;
        so.FindProperty("fade").objectReferenceValue = fadeR;
        void Sprites(string field, params string[] names)
        {
            var arr = so.FindProperty(field); var list = names.Where(sprites.ContainsKey).ToArray(); arr.arraySize = list.Length;
            for (int k = 0; k < list.Length; k++) arr.GetArrayElementAtIndex(k).objectReferenceValue = sprites[list[k]];
        }
        Sprites("floaters", "Extra_Heart_0", "Extra_Heart_1", "Extra_Sparkle_0", "Extra_SparkleTiny", "Extra_Heart_0");
        Sprites("sparkles", "Extra_Sparkle_0", "Extra_Sparkle_1", "Extra_SparkleTiny", "Extra_Heart_1");
        so.FindProperty("unlit").objectReferenceValue = unlit;
        so.FindProperty("gameScene").stringValue = "Brawler";
        so.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.SaveScene(scene, ScenePath);

        // Boot into the title, then the game.
        var list2 = EditorBuildSettings.scenes.Where(s => s.path != ScenePath).ToList();
        list2.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
        int bi = list2.FindIndex(s => s.path.EndsWith("Brawler.unity"));
        if (bi > 1) { var b = list2[bi]; list2.RemoveAt(bi); list2.Insert(1, b); }
        EditorBuildSettings.scenes = list2.ToArray();
        AssetDatabase.SaveAssets();
        return $"{pieces.Count} logo pieces; scene {ScenePath}; build order: {string.Join(", ", EditorBuildSettings.scenes.Select(s => Path.GetFileNameWithoutExtension(s.path)))}";
    }
}

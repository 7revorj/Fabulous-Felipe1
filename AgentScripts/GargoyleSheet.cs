using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.U2D.Sprites;
using UnityEngine;

// Cuts the Demon Gargoyle frames out of a sheet whose background is a foggy red gradient (not a flat colour).
// The background is modelled per pixel with an iterative masked blur, figures are pixels that differ from it,
// then each figure is cleaned up, packed into Assets/Sprites/Gargoyle/Gargoyle_Sheet.png and sliced.
public static class GargoyleSheet
{
    public const string SrcPath = "Assets/Sprites/eb50b975-0307-4212-b8e3-0398bb930ed2.png";
    public const string OutPath = "Assets/Sprites/Gargoyle/Gargoyle_Sheet.png";
    const string Scratch = "/private/tmp/claude-501/s/909650978578/";

    static int W, H;
    static Color[] img;   // top-down rows

    static void Load()
    {
        var t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        t.LoadImage(File.ReadAllBytes(SrcPath));
        W = t.width; H = t.height;
        var px = t.GetPixels();
        img = new Color[W * H];
        for (int y = 0; y < H; y++) System.Array.Copy(px, (H - 1 - y) * W, img, y * W, W);
        Object.DestroyImmediate(t);
    }

    // Box blur of colours where weight=1, normalised (ignores masked-out pixels). Integral images, O(N).
    static Color[] MaskedBlur(Color[] src, bool[] use, int r)
    {
        var sr = new double[(W + 1) * (H + 1)]; var sg = new double[sr.Length]; var sb = new double[sr.Length]; var sw = new double[sr.Length];
        for (int y = 0; y < H; y++)
        {
            double rr = 0, gg = 0, bb = 0, ww = 0;
            for (int x = 0; x < W; x++)
            {
                int i = y * W + x;
                if (use[i]) { rr += src[i].r; gg += src[i].g; bb += src[i].b; ww += 1; }
                int o = (y + 1) * (W + 1) + x + 1, up = y * (W + 1) + x + 1;
                sr[o] = sr[up] + rr; sg[o] = sg[up] + gg; sb[o] = sb[up] + bb; sw[o] = sw[up] + ww;
            }
        }
        var outp = new Color[W * H];
        for (int y = 0; y < H; y++)
        for (int x = 0; x < W; x++)
        {
            int x0 = Mathf.Max(0, x - r), x1 = Mathf.Min(W, x + r + 1), y0 = Mathf.Max(0, y - r), y1 = Mathf.Min(H, y + r + 1);
            int a = y0 * (W + 1) + x0, b = y0 * (W + 1) + x1, c = y1 * (W + 1) + x0, d = y1 * (W + 1) + x1;
            double w = sw[d] - sw[b] - sw[c] + sw[a];
            if (w < 1) { outp[y * W + x] = new Color(0, 0, 0, 0); continue; }
            outp[y * W + x] = new Color((float)((sr[d] - sr[b] - sr[c] + sr[a]) / w), (float)((sg[d] - sg[b] - sg[c] + sg[a]) / w), (float)((sb[d] - sb[b] - sb[c] + sb[a]) / w), 1);
        }
        return outp;
    }

    // Local standard deviation of brightness (0-255) in a (2r+1)^2 window: smooth fog ≈ low, shaded pixel art ≈ high.
    static float[] Texture(int r)
    {
        var s1 = new double[(W + 1) * (H + 1)]; var s2 = new double[s1.Length];
        for (int y = 0; y < H; y++)
        {
            double a1 = 0, a2 = 0;
            for (int x = 0; x < W; x++)
            {
                double l = img[y * W + x].grayscale * 255.0; a1 += l; a2 += l * l;
                int o = (y + 1) * (W + 1) + x + 1, up = y * (W + 1) + x + 1;
                s1[o] = s1[up] + a1; s2[o] = s2[up] + a2;
            }
        }
        var t = new float[W * H];
        for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
        {
            int x0 = Mathf.Max(0, x - r), x1 = Mathf.Min(W, x + r + 1), y0 = Mathf.Max(0, y - r), y1 = Mathf.Min(H, y + r + 1);
            int A = y0 * (W + 1) + x0, B = y0 * (W + 1) + x1, C = y1 * (W + 1) + x0, D = y1 * (W + 1) + x1;
            double n = (x1 - x0) * (y1 - y0), m = (s1[D] - s1[B] - s1[C] + s1[A]) / n, v = (s2[D] - s2[B] - s2[C] + s2[A]) / n - m * m;
            t[y * W + x] = (float)System.Math.Sqrt(System.Math.Max(0, v));
        }
        return t;
    }

    static bool[] Morph(bool[] m, int w, int h, int r, bool dilate)
    {
        var o = new bool[m.Length];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
        {
            bool v = !dilate;
            for (int dy = -r; dy <= r && v != dilate; dy++) for (int dx = -r; dx <= r; dx++)
            {
                if (dx * dx + dy * dy > r * r) continue;
                int nx = x + dx, ny = y + dy;
                bool p = nx >= 0 && ny >= 0 && nx < w && ny < h && m[ny * w + nx];
                if (dilate && p) { v = true; break; }
                if (!dilate && !p) { v = false; break; }
            }
            o[y * w + x] = v;
        }
        return o;
    }

    static float Dist(Color a, Color b) => Mathf.Sqrt((a.r - b.r) * (a.r - b.r) + (a.g - b.g) * (a.g - b.g) + (a.b - b.b) * (a.b - b.b)) * 255f;

    public static float[] Difference(int radius, float thresh, int iters)
    {
        var use = Enumerable.Repeat(true, W * H).ToArray();
        Color[] bg = null;
        for (int it = 0; it < iters; it++)
        {
            bg = MaskedBlur(img, use, radius);
            for (int i = 0; i < use.Length; i++) use[i] = bg[i].a > 0 && Dist(img[i], bg[i]) < thresh;
        }
        var diff = new float[W * H];
        for (int i = 0; i < diff.Length; i++) diff[i] = bg[i].a > 0 ? Dist(img[i], bg[i]) : 0f;
        return diff;
    }

    // Writes the difference map (grey) and the thresholded mask (white) for inspection, and lists blobs.
    public static string Analyze(int radius, float thresh, float maskThresh)
    {
        Load();
        var diff = Difference(radius, thresh, 3);
        var vis = new Texture2D(W, H);
        var visPx = new Color[W * H];
        for (int y = 0; y < H; y++)
        for (int x = 0; x < W; x++)
        {
            float d = diff[y * W + x];
            visPx[(H - 1 - y) * W + x] = d > maskThresh ? Color.white : new Color(d / maskThresh * 0.5f, 0, 0, 1);
        }
        vis.SetPixels(visPx);
        File.WriteAllBytes(Scratch + "garg_mask.png", vis.EncodeToPNG());

        var mask = diff.Select(d => d > maskThresh).ToArray();
        var sb = new StringBuilder($"{W}x{H}\n");
        foreach (var b in Blobs(mask).Where(b => b.count > 1500).OrderBy(b => b.y0 / 60).ThenBy(b => b.x0))
            sb.AppendLine($"x={b.x0}-{b.x1} y={b.y0}-{b.y1} ({b.x1 - b.x0 + 1}x{b.y1 - b.y0 + 1}) n={b.count}");
        return sb.ToString();
    }

    public class Blob { public int x0 = int.MaxValue, y0 = int.MaxValue, x1, y1, count; }

    static List<Blob> Blobs(bool[] mask)
    {
        var seen = new bool[mask.Length];
        var res = new List<Blob>();
        var st = new Stack<int>();
        for (int s = 0; s < mask.Length; s++)
        {
            if (!mask[s] || seen[s]) continue;
            var b = new Blob(); st.Push(s); seen[s] = true;
            while (st.Count > 0)
            {
                int i = st.Pop(), x = i % W, y = i / W; b.count++;
                b.x0 = Mathf.Min(b.x0, x); b.x1 = Mathf.Max(b.x1, x); b.y0 = Mathf.Min(b.y0, y); b.y1 = Mathf.Max(b.y1, y);
                for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++)
                {
                    int nx = x + dx, ny = y + dy; if (nx < 0 || ny < 0 || nx >= W || ny >= H) continue;
                    int j = ny * W + nx; if (mask[j] && !seen[j]) { seen[j] = true; st.Push(j); }
                }
            }
            res.Add(b);
        }
        return res;
    }

    // Frame boxes (x0, y0, x1, y1), top-down image space, from Analyze. Run_0's top is trimmed to drop the row label.
    static readonly (string name, int x0, int y0, int x1, int y1)[] Boxes =
    {
        ("Idle_0", 593, 58, 756, 222), ("Idle_1", 787, 55, 948, 224), ("Idle_2", 971, 52, 1122, 227), ("Idle_3", 1155, 48, 1309, 227), ("Idle_4", 1338, 55, 1499, 227),
        ("Walk_0", 23, 272, 198, 421), ("Walk_1", 225, 276, 389, 419), ("Walk_2", 415, 271, 584, 417), ("Walk_3", 602, 274, 767, 417),
        ("Walk_4", 790, 276, 953, 419), ("Walk_5", 978, 272, 1133, 419), ("Walk_6", 1160, 274, 1315, 417), ("Walk_7", 1341, 272, 1497, 417),
        ("Run_0", 23, 455, 205, 582), ("Run_1", 222, 451, 396, 582), ("Run_2", 410, 451, 591, 581), ("Run_3", 605, 451, 763, 580),
        ("Run_4", 782, 453, 944, 584), ("Run_5", 964, 455, 1127, 580), ("Run_6", 1146, 450, 1307, 581), ("Run_7", 1327, 459, 1501, 586),
        ("Attack_0", 17, 628, 184, 784), ("Attack_1", 200, 618, 382, 785), ("Attack_2", 391, 622, 564, 786), ("Attack_3", 577, 620, 748, 786),
        ("Attack_4", 768, 619, 959, 783), ("Attack_5", 938, 624, 1138, 779), ("Attack_6", 1156, 639, 1333, 785), ("Attack_7", 1338, 621, 1519, 788),
        ("Hurt_0", 21, 826, 201, 989), ("Hurt_1", 220, 829, 404, 989), ("Hurt_2", 439, 827, 596, 989), ("Hurt_3", 635, 850, 791, 989), ("Hurt_4", 826, 859, 1007, 988),
    };

    const float MaskT = 22f, SoftT = 9f, TexT = 7f, GapT = 12f, GapTexT = 5f;
    const int CloseR = 2;
    const int Cell = 224;

    // Cuts one frame out. Returns bottom-up RGBA pixels trimmed to the figure.
    static (Color[] px, int w, int h) Extract(float[] diff, float[] tex, (string name, int x0, int y0, int x1, int y1) b)
    {
        int pad = 3, x0 = Mathf.Max(0, b.x0 - pad), y0 = Mathf.Max(0, b.y0 - pad);
        int w = Mathf.Min(W, b.x1 + pad + 1) - x0, h = Mathf.Min(H, b.y1 + pad + 1) - y0;
        float D(int x, int y) => diff[(y0 + y) * W + x0 + x];
        float T(int x, int y) => tex[(y0 + y) * W + x0 + x];
        var fg = new bool[w * h];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            fg[y * w + x] = D(x, y) > MaskT || (D(x, y) > SoftT && T(x, y) > TexT);
        // Run_0 and Walk_0 sit under their row labels/dividers: ignore anything above the figure's own top.
        int cut = b.name == "Run_0" ? b.y0 - y0 : b.name == "Walk_0" ? 278 - y0 : 0;
        for (int y = 0; y < Mathf.Min(h, cut); y++) for (int x = 0; x < w; x++) fg[y * w + x] = false;

        // Components of the foreground; keep the biggest plus nearby pieces (wing tips, claws) that aren't cut by the box edge.
        var lab = Label(fg, w, h, out int n, out var size, out var bx0, out var by0, out var bx1, out var by1);
        int best = 1; for (int l = 1; l <= n; l++) if (size[l] > size[best]) best = l;
        var keep = new bool[n + 1];
        for (int l = 1; l <= n; l++)
        {
            if (l == best) { keep[l] = true; continue; }
            bool edge = bx0[l] <= 1 || by0[l] <= 1 || bx1[l] >= w - 2 || by1[l] >= h - 2;
            int gx = Mathf.Max(0, Mathf.Max(bx0[best] - bx1[l], bx0[l] - bx1[best])), gy = Mathf.Max(0, Mathf.Max(by0[best] - by1[l], by0[l] - by1[best]));
            bool inside = bx0[l] >= bx0[best] && bx1[l] <= bx1[best] && by0[l] >= by0[best] && by1[l] <= by1[best];
            keep[l] = !edge && (inside || (size[l] >= 20 && gx <= 10 && gy <= 10));
        }
        var raw = new bool[w * h];
        for (int i = 0; i < raw.Length; i++) raw[i] = keep[lab[i]];
        // Close small breaks in the outline so the body's insides count as enclosed.
        var on = Morph(Morph(raw, w, h, CloseR, true), w, h, CloseR, false);
        for (int i = 0; i < on.Length; i++) on[i] |= raw[i];

        // Enclosed gaps: keep textured ones (body interior), drop smooth background-coloured ones (gaps between limbs).
        var off = new bool[w * h]; for (int i = 0; i < off.Length; i++) off[i] = !on[i];
        var glab = Label(off, w, h, out int gn, out var gsize, out var gx0, out var gy0, out var gx1, out var gy1);
        var gsum = new float[gn + 1]; var tsum = new float[gn + 1];
        for (int i = 0; i < glab.Length; i++) if (glab[i] > 0) { gsum[glab[i]] += D(i % w, i / w); tsum[glab[i]] += T(i % w, i / w); }
        for (int i = 0; i < on.Length; i++)
        {
            int g = glab[i]; if (g == 0) continue;
            bool outside = gx0[g] == 0 || gy0[g] == 0 || gx1[g] == w - 1 || gy1[g] == h - 1;
            if (outside) continue;
            bool backgroundGap = gsize[g] >= 20 && gsum[g] / gsize[g] < GapT && tsum[g] / gsize[g] < GapTexT;
            if (!backgroundGap) on[i] = true;
        }

        // Drop lone pixels on the silhouette edge.
        var cleaned = (bool[])on.Clone();
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
        {
            if (!on[y * w + x]) continue;
            int nb = 0;
            for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++)
            { int nx = x + dx, ny = y + dy; if ((dx != 0 || dy != 0) && nx >= 0 && ny >= 0 && nx < w && ny < h && on[ny * w + nx]) nb++; }
            if (nb <= 1) cleaned[y * w + x] = false;
        }

        var outPx = new Color[w * h];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
        {
            var c = img[(y0 + y) * W + x0 + x];
            outPx[(h - 1 - y) * w + x] = cleaned[y * w + x] ? new Color(c.r, c.g, c.b, 1) : Color.clear;
        }
        return Trim(outPx, w, h);
    }

    static int[] Label(bool[] m, int w, int h, out int n, out int[] size, out int[] x0, out int[] y0, out int[] x1, out int[] y1)
    {
        var lab = new int[w * h]; n = 0;
        var sizes = new List<int> { 0 }; var X0 = new List<int> { 0 }; var Y0 = new List<int> { 0 }; var X1 = new List<int> { 0 }; var Y1 = new List<int> { 0 };
        var st = new Stack<int>();
        for (int s = 0; s < m.Length; s++)
        {
            if (!m[s] || lab[s] != 0) continue;
            n++; int c = 0, ax = w, ay = h, bx = 0, by = 0;
            lab[s] = n; st.Push(s);
            while (st.Count > 0)
            {
                int i = st.Pop(), x = i % w, y = i / w; c++;
                ax = Mathf.Min(ax, x); bx = Mathf.Max(bx, x); ay = Mathf.Min(ay, y); by = Mathf.Max(by, y);
                for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++)
                {
                    int nx = x + dx, ny = y + dy; if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                    int j = ny * w + nx; if (m[j] && lab[j] == 0) { lab[j] = n; st.Push(j); }
                }
            }
            sizes.Add(c); X0.Add(ax); Y0.Add(ay); X1.Add(bx); Y1.Add(by);
        }
        size = sizes.ToArray(); x0 = X0.ToArray(); y0 = Y0.ToArray(); x1 = X1.ToArray(); y1 = Y1.ToArray();
        return lab;
    }

    static (Color[], int, int) Trim(Color[] p, int w, int h)
    {
        int ax = w, ay = h, bx = -1, by = -1;
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            if (p[y * w + x].a > 0) { ax = Mathf.Min(ax, x); bx = Mathf.Max(bx, x); ay = Mathf.Min(ay, y); by = Mathf.Max(by, y); }
        int nw = bx - ax + 1, nh = by - ay + 1; var o = new Color[nw * nh];
        for (int y = 0; y < nh; y++) for (int x = 0; x < nw; x++) o[y * nw + x] = p[(y + ay) * w + x + ax];
        return (o, nw, nh);
    }

    // Builds the packed sheet (and a green-background preview). preview=true writes only the preview.
    public static string Build(bool preview)
    {
        Load();
        var diff = Difference(30, 22, 3);
        var texMap = Texture(2);
        int cols = 8, rows = Mathf.CeilToInt(Boxes.Length / (float)cols);
        int outW = NextPow2(cols * Cell), outH = NextPow2(rows * Cell);
        var sheet = new Color[outW * outH];
        var rects = new List<SpriteRect>();
        var log = new StringBuilder();
        for (int i = 0; i < Boxes.Length; i++)
        {
            var (px, fw, fh) = Extract(diff, texMap, Boxes[i]);
            float sum = 0; int cnt = 0;
            for (int y = 0; y < Mathf.Min(10, fh); y++) for (int x = 0; x < fw; x++) if (px[y * fw + x].a > 0) { sum += x; cnt++; }
            float feetX = cnt > 0 ? sum / cnt : fw / 2f;
            int c = i % cols, r = i / cols;
            int cx = c * Cell, cy = (rows - 1 - r) * Cell;
            int ox = Mathf.Clamp(Mathf.RoundToInt(Cell / 2f - feetX), 0, Cell - fw), oy = 4;
            for (int y = 0; y < fh; y++) for (int x = 0; x < fw; x++) sheet[(cy + oy + y) * outW + cx + ox + x] = px[y * fw + x];
            rects.Add(new SpriteRect { name = "Gargoyle_" + Boxes[i].name, rect = new Rect(cx, cy, Cell, Cell), alignment = SpriteAlignment.Custom,
                pivot = new Vector2((ox + feetX) / Cell, (float)oy / Cell), spriteID = GUID.Generate() });
            log.Append($"{Boxes[i].name} {fw}x{fh}; ");
        }

        // Preview on a green checker.
        int pw = cols * Cell, ph = rows * Cell;
        var pv = new Texture2D(pw, ph);
        var g1 = new Color(0.55f, 0.75f, 0.55f); var g2 = g1 * 0.85f; g2.a = 1;
        var pvPx = new Color[pw * ph];
        for (int y = 0; y < ph; y++) for (int x = 0; x < pw; x++)
        {
            var s = sheet[y * outW + x]; var g = ((x / Cell + y / Cell) % 2 == 0) ? g1 : g2;
            pvPx[y * pw + x] = Color.Lerp(g, s, s.a);
        }
        pv.SetPixels(pvPx);
        File.WriteAllBytes(Scratch + "garg_preview.png", pv.EncodeToPNG());
        if (preview) return log.ToString();

        Directory.CreateDirectory(Path.GetDirectoryName(OutPath));
        var tex = new Texture2D(outW, outH, TextureFormat.RGBA32, false);
        tex.SetPixels(sheet);
        File.WriteAllBytes(OutPath, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(OutPath, ImportAssetOptions.ForceUpdate);
        var imp = (TextureImporter)AssetImporter.GetAtPath(OutPath);
        imp.textureType = TextureImporterType.Sprite;
        imp.spriteImportMode = SpriteImportMode.Multiple;
        imp.spritePixelsPerUnit = 90;   // ~1.9 units tall: a head taller than Felipe
        imp.filterMode = FilterMode.Point;
        imp.textureCompression = TextureImporterCompression.Uncompressed;
        imp.mipmapEnabled = false;
        imp.alphaIsTransparency = true;
        imp.SaveAndReimport();
        var f = new SpriteDataProviderFactories(); f.Init();
        var dp = f.GetSpriteEditorDataProviderFromObject(imp); dp.InitSpriteEditorDataProvider();
        var existing = dp.GetSpriteRects().ToDictionary(s => s.name, s => s.spriteID);
        foreach (var sr in rects) if (existing.TryGetValue(sr.name, out var id)) sr.spriteID = id;
        dp.SetSpriteRects(rects.ToArray());
        dp.GetDataProvider<ISpriteNameFileIdDataProvider>()?.SetNameFileIdPairs(rects.Select(s => new SpriteNameFileIdPair(s.name, s.spriteID)));
        dp.Apply(); imp.SaveAndReimport();
        return $"{rects.Count} sprites -> {OutPath} ({outW}x{outH})";
    }

    static int NextPow2(int v) { int p = 1; while (p < v) p <<= 1; return p; }

    public static string Zoom(string names)
    {
        Load();
        var diff = Difference(30, 22, 3); var texMap = Texture(2);
        var list = names.Split(',');
        int sc = 3, cw = 210, ch = 180;
        var o = new Texture2D(cw * sc * list.Length, ch * sc * 2);
        var bgc = new Color(0.55f, 0.75f, 0.55f);
        for (int k = 0; k < list.Length; k++)
        {
            var b = Boxes.First(x => x.name == list[k]);
            var (px, fw, fh) = Extract(diff, texMap, b);
            for (int y = 0; y < ch * sc; y++) for (int x = 0; x < cw * sc; x++)
            {
                int sx = x / sc, sy = y / sc;
                // bottom half: cut-out
                Color c = sx < fw && sy < fh ? px[sy * fw + sx] : Color.clear;
                o.SetPixel(k * cw * sc + x, y, Color.Lerp(bgc, c, c.a));
                // top half: source
                int ix = b.x0 + sx, iy = b.y1 - sy;
                var s0 = ix < W && iy >= 0 ? img[iy * W + ix] : Color.black;
                o.SetPixel(k * cw * sc + x, ch * sc + y, s0);
            }
        }
        File.WriteAllBytes(Scratch + "garg_zoom.png", o.EncodeToPNG());
        return "ok";
    }
}

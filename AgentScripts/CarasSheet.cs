using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.U2D.Sprites;
using UnityEngine;

// Cuts the Os Caras poses out of the source sheet, removes the navy background, normalises scale,
// packs them into Assets/Sprites/OsCaras/OsCaras_Sheet.png and slices it with feet-centred pivots.
public static class CarasSheet
{
    public const string SrcPath = "Assets/Sprites/Os Caras Pixel Gang Sprite Sheet copy.png";
    public const string OutPath = "Assets/Sprites/OsCaras/OsCaras_Sheet.png";
    public static readonly string[] Chars = { "Big", "Cap", "Tank", "Afro", "Track" };
    const int Cell = 176;
    const float BgThreshold = 40f, HoleKeep = 14f;
    const float IdleScale = 0.79f;   // idle row is drawn larger than the other rows

    // Source bounding boxes (x0, y0, x1, y1), top-left image space, from CarasAnalyze.
    static readonly Dictionary<string, (int, int, int, int)> Src = new()
    {
        ["Big_Idle"] = (861, 45, 984, 238), ["Cap_Idle"] = (1028, 57, 1119, 238), ["Tank_Idle"] = (1160, 56, 1255, 238),
        ["Afro_Idle"] = (1297, 45, 1387, 238), ["Track_Idle"] = (1429, 60, 1505, 238),

        ["Big_Walk"] = (51, 295, 144, 444), ["Cap_Walk"] = (174, 297, 258, 444), ["Cap_Walk2"] = (296, 297, 380, 444),
        ["Tank_Walk"] = (424, 297, 494, 443), ["Afro_Walk"] = (538, 292, 616, 444), ["Track_Walk"] = (654, 303, 738, 444),

        ["Big_Run"] = (848, 300, 984, 440), ["Cap_Run"] = (1001, 307, 1103, 444), ["Tank_Run"] = (1133, 309, 1243, 437),
        ["Afro_Run"] = (1279, 297, 1384, 441), ["Track_Run"] = (1409, 318, 1511, 445),

        ["Big_Attack"] = (838, 517, 982, 643), ["Cap_Attack"] = (978, 518, 1099, 643), ["Tank_Attack"] = (1118, 517, 1276, 643),
        ["Afro_Attack"] = (1269, 493, 1393, 643), ["Track_Attack"] = (1409, 521, 1508, 643),

        ["Big_Hurt"] = (30, 686, 149, 812), ["Cap_Hurt"] = (195, 686, 267, 811), ["Tank_Hurt"] = (304, 671, 394, 808),
        ["Afro_Hurt"] = (451, 665, 531, 812), ["Track_Hurt"] = (565, 679, 655, 812),

        ["Big_Die"] = (797, 695, 919, 808), ["Cap_Die"] = (933, 710, 1046, 806), ["Tank_Die"] = (1057, 736, 1190, 810),
        ["Afro_Die"] = (1205, 740, 1338, 800), ["Track_Die"] = (1353, 752, 1512, 808),

        ["Big_Celebrate"] = (38, 860, 160, 1003), ["Cap_Celebrate"] = (186, 860, 297, 1005), ["Tank_Celebrate"] = (328, 852, 437, 1007),
        ["Afro_Celebrate"] = (460, 853, 547, 1007), ["Track_Celebrate"] = (600, 855, 702, 1007),
    };

    static readonly string[] Poses = { "Idle", "Walk", "Walk2", "Run", "Attack", "Hurt", "Die", "Celebrate" };

    public static string Build()
    {
        var srcTex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        srcTex.LoadImage(File.ReadAllBytes(SrcPath));
        int W = srcTex.width, H = srcTex.height;
        var px = srcTex.GetPixels32();
        Color32 bg = px[(H - 1 - 300) * W + 760];

        int cols = Poses.Length, rows = Chars.Length;
        int outW = NextPow2(cols * Cell), outH = NextPow2(rows * Cell);
        var outPx = new Color32[outW * outH];
        var rects = new List<SpriteRect>();

        for (int r = 0; r < rows; r++)
        for (int c = 0; c < cols; c++)
        {
            string name = $"{Chars[r]}_{Poses[c]}";
            if (!Src.TryGetValue(name, out var box)) continue;
            var (frame, fw, fh) = Extract(px, W, H, bg, box);
            float s = Poses[c] == "Idle" ? IdleScale : 1f;
            if (s != 1f) (frame, fw, fh) = Resize(frame, fw, fh, s);

            // Feet centre: mean x of opaque pixels in the bottom 12 rows.
            float sum = 0; int n = 0;
            for (int y = 0; y < Mathf.Min(12, fh); y++)
            for (int x = 0; x < fw; x++)
                if (frame[y * fw + x].a > 0) { sum += x; n++; }
            float feetX = n > 0 ? sum / n : fw / 2f;

            // Place in cell, bottom-aligned with 4px margin, feet centred horizontally where possible.
            int cellX = c * Cell, cellY = (rows - 1 - r) * Cell;   // texture space, bottom-up
            int ox = Mathf.Clamp(Mathf.RoundToInt(Cell / 2f - feetX), 0, Cell - fw);
            int oy = 4;
            for (int y = 0; y < fh; y++)
            for (int x = 0; x < fw; x++)
                outPx[(cellY + oy + y) * outW + cellX + ox + x] = frame[y * fw + x];

            rects.Add(new SpriteRect
            {
                name = name,
                rect = new Rect(cellX, cellY, Cell, Cell),
                alignment = SpriteAlignment.Custom,
                pivot = new Vector2((ox + feetX) / Cell, (float)oy / Cell),
                spriteID = GUID.Generate(),
            });
        }

        Directory.CreateDirectory(Path.GetDirectoryName(OutPath));
        var outTex = new Texture2D(outW, outH, TextureFormat.RGBA32, false);
        outTex.SetPixels32(outPx);
        File.WriteAllBytes(OutPath, outTex.EncodeToPNG());
        Object.DestroyImmediate(outTex);
        Object.DestroyImmediate(srcTex);
        AssetDatabase.ImportAsset(OutPath, ImportAssetOptions.ForceUpdate);

        var imp = (TextureImporter)AssetImporter.GetAtPath(OutPath);
        imp.textureType = TextureImporterType.Sprite;
        imp.spriteImportMode = SpriteImportMode.Multiple;
        imp.spritePixelsPerUnit = 100;
        imp.filterMode = FilterMode.Point;
        imp.textureCompression = TextureImporterCompression.Uncompressed;
        imp.mipmapEnabled = false;
        imp.alphaIsTransparency = true;
        imp.SaveAndReimport();

        var factory = new SpriteDataProviderFactories();
        factory.Init();
        var dp = factory.GetSpriteEditorDataProviderFromObject(imp);
        dp.InitSpriteEditorDataProvider();
        // Keep IDs stable across re-runs so clips don't lose references.
        var existing = dp.GetSpriteRects().ToDictionary(s => s.name, s => s.spriteID);
        foreach (var sr in rects) if (existing.TryGetValue(sr.name, out var id)) sr.spriteID = id;
        dp.SetSpriteRects(rects.ToArray());
        var names = dp.GetDataProvider<ISpriteNameFileIdDataProvider>();
        names?.SetNameFileIdPairs(rects.Select(s => new SpriteNameFileIdPair(s.name, s.spriteID)));
        dp.Apply();
        imp.SaveAndReimport();

        return $"{rects.Count} sprites, {outW}x{outH}";
    }

    // Returns the figure inside box with transparent background, bottom-up rows.
    static (Color32[], int, int) Extract(Color32[] px, int W, int H, Color32 bg, (int x0, int y0, int x1, int y1) box)
    {
        int pad = 2;
        int x0 = box.x0 - pad, y0 = box.y0 - pad, w = box.x1 - box.x0 + 1 + pad * 2, h = box.y1 - box.y0 + 1 + pad * 2;
        var dist = new float[w * h];
        var col = new Color32[w * h];
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            int sx = x0 + x, sy = y0 + y;   // top-down
            var c = px[(H - 1 - sy) * W + sx];
            col[y * w + x] = c;
            dist[y * w + x] = Mathf.Sqrt((c.r - bg.r) * (c.r - bg.r) + (c.g - bg.g) * (c.g - bg.g) + (c.b - bg.b) * (c.b - bg.b));
        }

        // Largest connected figure = the character (drops neighbouring bits that crept into the box).
        var fg = new bool[w * h];
        for (int i = 0; i < fg.Length; i++) fg[i] = dist[i] > BgThreshold;
        var label = new int[w * h];
        int best = 0, bestCount = 0, next = 0;
        var stack = new Stack<int>();
        for (int i = 0; i < fg.Length; i++)
        {
            if (!fg[i] || label[i] != 0) continue;
            next++; int count = 0; stack.Push(i); label[i] = next;
            while (stack.Count > 0)
            {
                int j = stack.Pop(); count++;
                int x = j % w, y = j / w;
                for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int nx = x + dx, ny = y + dy;
                    if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                    int k = ny * w + nx;
                    if (fg[k] && label[k] == 0) { label[k] = next; stack.Push(k); }
                }
            }
            if (count > bestCount) { bestCount = count; best = next; }
        }
        // Keep small satellites that sit close (muzzle flash, hearts, etc.): any blob > 40 px.
        // Satellites must be sizeable, not cut by the crop border (i.e. not part of a neighbour),
        // and close to the main figure's bounds.
        var sizes = new int[next + 1];
        var bx0 = new int[next + 1]; var by0 = new int[next + 1]; var bx1 = new int[next + 1]; var by1 = new int[next + 1];
        for (int l = 0; l <= next; l++) { bx0[l] = by0[l] = int.MaxValue; bx1[l] = by1[l] = -1; }
        for (int i = 0; i < label.Length; i++)
        {
            int l = label[i]; if (l == 0) continue;
            int x = i % w, y = i / w; sizes[l]++;
            bx0[l] = Mathf.Min(bx0[l], x); bx1[l] = Mathf.Max(bx1[l], x); by0[l] = Mathf.Min(by0[l], y); by1[l] = Mathf.Max(by1[l], y);
        }
        var ok = new bool[next + 1];
        for (int l = 1; l <= next; l++)
        {
            if (l == best) { ok[l] = true; continue; }
            bool touchesBorder = bx0[l] <= pad || by0[l] <= pad || bx1[l] >= w - 1 - pad || by1[l] >= h - 1 - pad;
            int gapX = Mathf.Max(0, Mathf.Max(bx0[best] - bx1[l], bx0[l] - bx1[best]));
            int gapY = Mathf.Max(0, Mathf.Max(by0[best] - by1[l], by0[l] - by1[best]));
            ok[l] = sizes[l] > 40 && !touchesBorder && gapX <= 12 && gapY <= 12;
        }
        var keep = new bool[w * h];
        for (int i = 0; i < keep.Length; i++) keep[i] = ok[label[i]];

        // Outside = background reachable from the border through non-kept pixels.
        var outside = new bool[w * h];
        for (int x = 0; x < w; x++) { Seed(x, 0); Seed(x, h - 1); }
        for (int y = 0; y < h; y++) { Seed(0, y); Seed(w - 1, y); }
        void Seed(int x, int y) { int i = y * w + x; if (!keep[i] && !outside[i]) { outside[i] = true; stack.Push(i); } }
        while (stack.Count > 0)
        {
            int j = stack.Pop(); int x = j % w, y = j / w;
            if (x > 0) Seed(x - 1, y); if (x < w - 1) Seed(x + 1, y);
            if (y > 0) Seed(x, y - 1); if (y < h - 1) Seed(x, y + 1);
        }

        // Output, flipped to bottom-up. Enclosed pixels survive unless they are pure background colour.
        var result = new Color32[w * h];
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            int i = y * w + x;
            bool on = keep[i] || (!outside[i] && dist[i] > HoleKeep);
            var c = col[i];
            result[(h - 1 - y) * w + x] = on ? new Color32(c.r, c.g, c.b, 255) : new Color32(0, 0, 0, 0);
        }
        return Trim(result, w, h);
    }

    static (Color32[], int, int) Trim(Color32[] p, int w, int h)
    {
        int minX = w, minY = h, maxX = -1, maxY = -1;
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            if (p[y * w + x].a > 0) { minX = Mathf.Min(minX, x); maxX = Mathf.Max(maxX, x); minY = Mathf.Min(minY, y); maxY = Mathf.Max(maxY, y); }
        int nw = maxX - minX + 1, nh = maxY - minY + 1;
        var o = new Color32[nw * nh];
        for (int y = 0; y < nh; y++) for (int x = 0; x < nw; x++) o[y * nw + x] = p[(y + minY) * w + x + minX];
        return (o, nw, nh);
    }

    // Nearest-neighbour downscale keeps the pixel-art look crisp.
    static (Color32[], int, int) Resize(Color32[] p, int w, int h, float s)
    {
        int nw = Mathf.RoundToInt(w * s), nh = Mathf.RoundToInt(h * s);
        var o = new Color32[nw * nh];
        for (int y = 0; y < nh; y++) for (int x = 0; x < nw; x++)
            o[y * nw + x] = p[Mathf.Min(h - 1, (int)((y + 0.5f) / s)) * w + Mathf.Min(w - 1, (int)((x + 0.5f) / s))];
        return (o, nw, nh);
    }

    static int NextPow2(int v) { int p = 1; while (p < v) p <<= 1; return p; }
}

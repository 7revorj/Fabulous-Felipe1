using System.Linq;
using System.IO;
using UnityEditor;
using UnityEngine;

// Pickup and UI pixel art, drawn in code (Point filtered, uncompressed), written to Assets/Resources/UI so the game
// loads it by name (HealthPickup, BossPortrait, LevelCard):
//  - Pickup_Lipstick, Pickup_DiscoBall_0..7 (a turning mirror ball), Pickup_Shadow: 32 px/unit, pivot bottom-centre,
//  - Portrait_ShyBuff, Portrait_Gargoyle, Portrait_DJBlackout, Portrait_TwoGuysOnMoto: 80x80 framed busts cropped from the bosses' own sprite sheets,
//  - LevelCard_1..4: 192x64 framed scenes shown over the LEVEL cards (street, dungeon, basement, manor).
// Run: unity command script run --file AgentScripts/UiArt.cs --entry UiArt.BuildAssets
// Writes only Assets/Resources/UI/. Re-runnable.
public static class UiArt
{
    const string Dir = "Assets/Resources/UI";
    const string CarasPng = "Assets/Sprites/OsCaras/OsCaras_Sheet.png";
    const string GargoylePng = "Assets/Sprites/Gargoyle/Gargoyle_Sheet.png";
    const string DJPng = "Assets/Sprites/DJBoss/DJ_Sheet.png";
    const string MotoPng = "Assets/Sprites/MotoBoss/Moto_Sheet.png";
    const int PPU = 32;
    public const int DiscoFrames = 8;

    static readonly Color32 Clear = new(0, 0, 0, 0), Outline = C(16, 12, 18);

    // ---------------- Helpers ----------------
    static uint Hash(int x, int y, int s = 0) { unchecked { uint h = (uint)(x * 374761393 + y * 668265263 + s * 2147483647); h = (h ^ (h >> 13)) * 1274126177; return h ^ (h >> 16); } }
    static float Rand(int x, int y, int s = 0) => (Hash(x, y, s) & 0xFFFF) / 65535f;
    static Color32 C(int r, int g, int b, int a = 255) => new((byte)Mathf.Clamp(r, 0, 255), (byte)Mathf.Clamp(g, 0, 255), (byte)Mathf.Clamp(b, 0, 255), (byte)Mathf.Clamp(a, 0, 255));
    static Color32 Add(Color32 c, int d) => C(c.r + d, c.g + d, c.b + d, c.a);
    static Color32 Mix(Color32 a, Color32 b, float t) => Color32.Lerp(a, b, Mathf.Clamp01(t));

    // Bottom-up pixel canvas.
    class Cv
    {
        public readonly int W, H; public readonly Color32[] Px;
        public Cv(int w, int h) { W = w; H = h; Px = new Color32[w * h]; }
        public bool In(int x, int y) => x >= 0 && y >= 0 && x < W && y < H;
        public void Set(int x, int y, Color32 c) { if (In(x, y)) Px[y * W + x] = c; }
        public Color32 Get(int x, int y) => In(x, y) ? Px[y * W + x] : Clear;
        public bool Has(int x, int y) => Get(x, y).a > 0;
        public void Blend(int x, int y, Color32 c, float t) { if (In(x, y)) { var o = Px[y * W + x]; var m = Mix(o, c, t); m.a = (byte)Mathf.Max(o.a, Mathf.RoundToInt(255 * Mathf.Clamp01(t))); Px[y * W + x] = o.a == 0 ? C(c.r, c.g, c.b, Mathf.RoundToInt(255 * Mathf.Clamp01(t))) : m; } }
        public void Rect(int x0, int y0, int x1, int y1, Color32 c) { for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++) Set(x, y, c); }
        public void Circle(float cx, float cy, float r, Color32 c)
        {
            for (int y = Mathf.FloorToInt(cy - r); y <= Mathf.CeilToInt(cy + r); y++)
                for (int x = Mathf.FloorToInt(cx - r); x <= Mathf.CeilToInt(cx + r); x++)
                    if ((x + 0.5f - cx) * (x + 0.5f - cx) + (y + 0.5f - cy) * (y + 0.5f - cy) <= r * r) Set(x, y, c);
        }
        public void Ellipse(float cx, float cy, float rx, float ry, Color32 c)
        {
            for (int y = Mathf.FloorToInt(cy - ry); y <= Mathf.CeilToInt(cy + ry); y++)
                for (int x = Mathf.FloorToInt(cx - rx); x <= Mathf.CeilToInt(cx + rx); x++)
                {
                    float u = (x + 0.5f - cx) / rx, v = (y + 0.5f - cy) / ry;
                    if (u * u + v * v <= 1f) Set(x, y, c);
                }
        }
        // Even-odd scanline fill of a polygon (canvas coords).
        public void Poly(Color32 c, params Vector2[] p)
        {
            float minY = float.MaxValue, maxY = float.MinValue;
            foreach (var q in p) { minY = Mathf.Min(minY, q.y); maxY = Mathf.Max(maxY, q.y); }
            for (int y = Mathf.FloorToInt(minY); y <= Mathf.CeilToInt(maxY); y++)
            {
                float sy = y + 0.5f;
                for (int x = 0; x < W; x++)
                {
                    float sx = x + 0.5f; bool inside = false;
                    for (int i = 0, j = p.Length - 1; i < p.Length; j = i++)
                        if ((p[i].y > sy) != (p[j].y > sy) && sx < (p[j].x - p[i].x) * (sy - p[i].y) / (p[j].y - p[i].y) + p[i].x) inside = !inside;
                    if (inside) Set(x, y, c);
                }
            }
        }
        public void Line(int x0, int y0, int x1, int y1, Color32 c)
        {
            int dx = Mathf.Abs(x1 - x0), dy = -Mathf.Abs(y1 - y0), sx = x0 < x1 ? 1 : -1, sy = y0 < y1 ? 1 : -1, err = dx + dy;
            while (true)
            {
                Set(x0, y0, c);
                if (x0 == x1 && y0 == y1) break;
                int e2 = 2 * err;
                if (e2 >= dy) { err += dy; x0 += sx; }
                if (e2 <= dx) { err += dx; y0 += sy; }
            }
        }
        // Additive-ish soft light: blends toward c with a falloff, only over pixels already drawn.
        public void Glow(float cx, float cy, float r, Color32 c, float strength)
        {
            for (int y = Mathf.FloorToInt(cy - r); y <= Mathf.CeilToInt(cy + r); y++)
                for (int x = Mathf.FloorToInt(cx - r); x <= Mathf.CeilToInt(cx + r); x++)
                {
                    if (!Has(x, y)) continue;
                    float d = Mathf.Sqrt((x + 0.5f - cx) * (x + 0.5f - cx) + (y + 0.5f - cy) * (y + 0.5f - cy)) / r;
                    if (d < 1f) { var o = Get(x, y); var m = Mix(o, c, strength * (1f - d) * (1f - d)); m.a = o.a; Set(x, y, m); }
                }
        }
        // Dark outline on every opaque pixel that touches transparency.
        public void OutlineEdges()
        {
            var edge = new bool[Px.Length];
            for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
                if (Has(x, y) && (!Has(x - 1, y) || !Has(x + 1, y) || !Has(x, y - 1) || !Has(x, y + 1))) edge[y * W + x] = true;
            for (int i = 0; i < Px.Length; i++) if (edge[i]) Px[i] = Outline;
        }
        // A bevelled picture frame `t` px thick: outline, light top-left, dark bottom-right.
        public void Frame(int t, Color32 face)
        {
            for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
            {
                int d = Mathf.Min(Mathf.Min(x, y), Mathf.Min(W - 1 - x, H - 1 - y));
                if (d >= t) continue;
                if (d == 0 || d == t - 1) { Set(x, y, Outline); continue; }
                // top and left faces catch the light, bottom and right are in shade
                bool top = H - 1 - y == d, left = x == d, bottom = y == d, right = W - 1 - x == d;
                Color32 c = top || left ? Add(face, 40) : bottom || right ? Add(face, -40) : face;
                if (d == 1 && (top || left)) c = Add(face, 70);
                Set(x, y, c);
            }
        }
    }

    // ---------------- Save ----------------
    static void Save(Cv cv, string name, Vector2 pivot, int ppu)
    {
        Directory.CreateDirectory(Dir);
        string path = $"{Dir}/{name}.png";
        var t = new Texture2D(cv.W, cv.H, TextureFormat.RGBA32, false);
        t.SetPixels32(cv.Px); t.Apply();
        File.WriteAllBytes(path, t.EncodeToPNG()); Object.DestroyImmediate(t);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        imp.textureType = TextureImporterType.Sprite;
        imp.spriteImportMode = SpriteImportMode.Single;
        imp.spritePixelsPerUnit = ppu;
        var s = new TextureImporterSettings(); imp.ReadTextureSettings(s);
        s.spriteAlignment = (int)SpriteAlignment.Custom; s.spritePivot = pivot; s.spriteMeshType = SpriteMeshType.FullRect;
        imp.SetTextureSettings(s);
        imp.filterMode = FilterMode.Point;
        imp.mipmapEnabled = false;
        imp.wrapMode = TextureWrapMode.Clamp;
        imp.textureCompression = TextureImporterCompression.Uncompressed;
        imp.maxTextureSize = Mathf.Max(32, Mathf.NextPowerOfTwo(Mathf.Max(cv.W, cv.H)));
        imp.alphaIsTransparency = true;
        imp.SaveAndReimport();
    }

    static Color32[] LoadPng(string path, out int w)
    {
        var t = new Texture2D(2, 2, TextureFormat.RGBA32, false); t.LoadImage(File.ReadAllBytes(path));
        var px = t.GetPixels32(); w = t.width; Object.DestroyImmediate(t); return px;
    }

    public static string BuildAssets()
    {
        Lipstick(); DiscoBall(); Shadow();
        Portraits();
        CardStreet(); CardDungeon(); CardBasement(); CardManor();
        AssetDatabase.Refresh();
        return $"UI art written to {Dir}";
    }

    // ================================================================ Pickups

    // A gold lipstick tube with a slanted red bullet: 12x26 px.
    static void Lipstick()
    {
        var cv = new Cv(14, 28);
        Color32 gold = C(206, 160, 64), goldLt = C(250, 222, 132), goldDk = C(132, 92, 36);
        Color32 red = C(214, 28, 64), redLt = C(255, 110, 140), redDk = C(130, 12, 40);
        // tube: x 1..12, y 1..12
        for (int y = 1; y <= 12; y++) for (int x = 1; x <= 12; x++)
        {
            float u = (x - 1) / 11f;
            Color32 c = u < 0.12f ? goldDk : u < 0.38f ? goldLt : u < 0.75f ? gold : goldDk;
            if (y == 10 || y == 3) c = Add(c, -38);   // engraved rings
            cv.Set(x, y, c);
        }
        // sleeve: x 3..10, y 13..16
        for (int y = 13; y <= 16; y++) for (int x = 3; x <= 10; x++)
        {
            float u = (x - 3) / 7f;
            cv.Set(x, y, u < 0.15f ? C(150, 150, 160) : u < 0.45f ? C(236, 236, 240) : u < 0.8f ? C(190, 190, 200) : C(120, 118, 130));
        }
        // bullet: x 4..9, slanted top from y 26 (left) to y 22 (right)
        for (int x = 4; x <= 9; x++)
        {
            int top = 26 - Mathf.RoundToInt((x - 4) * 0.8f);
            for (int y = 17; y <= top; y++)
            {
                Color32 c = x == 4 ? redDk : x == 5 ? redLt : x >= 8 ? redDk : red;
                if (y == top) c = Add(c, 30);   // the cut face catches the light
                cv.Set(x, y, c);
            }
        }
        cv.Set(5, 24, C(255, 220, 230)); cv.Set(5, 23, redLt);   // shine
        cv.OutlineEdges();
        Save(cv, "Pickup_Lipstick", new Vector2(0.5f, 0f), PPU);
    }

    // A faceted mirror ball. Facets are flat-shaded from their centre normal, so turning it just slides the grid.
    static void DrawMirrorBall(Cv cv, float cx, float cy, float r, float phase, int bands = 8)
    {
        Vector3 key = new Vector3(-0.45f, 0.6f, 0.66f).normalized;     // white key light, upper left
        Vector3 pink = new Vector3(-0.85f, -0.35f, 0.4f).normalized;   // coloured club lights bouncing off it
        Vector3 cyan = new Vector3(0.8f, -0.2f, 0.55f).normalized;
        float step = Mathf.PI / bands;
        for (int y = Mathf.FloorToInt(cy - r); y <= Mathf.CeilToInt(cy + r); y++)
            for (int x = Mathf.FloorToInt(cx - r); x <= Mathf.CeilToInt(cx + r); x++)
            {
                float nx = (x + 0.5f - cx) / r, ny = (y + 0.5f - cy) / r, q = nx * nx + ny * ny;
                if (q > 1f) continue;
                float nz = Mathf.Sqrt(1f - q);
                float lon = Mathf.Atan2(nx, nz) + phase, lat = Mathf.Asin(Mathf.Clamp(ny, -1f, 1f));
                int li = Mathf.FloorToInt(lon / step), ai = Mathf.FloorToInt(lat / step);
                float lonC = (li + 0.5f) * step - phase, latC = (ai + 0.5f) * step;
                var n = new Vector3(Mathf.Sin(lonC) * Mathf.Cos(latC), Mathf.Sin(latC), Mathf.Cos(lonC) * Mathf.Cos(latC));
                float k = Vector3.Dot(n, key), checker = ((li + ai) & 1) == 0 ? 10 : -10;
                Color32 c;
                if (n.z < 0.05f) c = C(70, 70, 92);                                // facets turning away
                else if (k > 0.93f) c = C(255, 255, 255);                           // the hot glint
                else if (Vector3.Dot(n, pink) > 0.8f) c = C(255, 120, 210);
                else if (Vector3.Dot(n, cyan) > 0.85f) c = C(110, 230, 255);
                else { int v = Mathf.RoundToInt(Mathf.Lerp(96, 228, Mathf.Clamp01(k * 0.9f + 0.25f)) + checker); c = C(v - 8, v - 4, v + 12); }
                // grout between facets: darken where the next pixel is a different facet
                float lonR = Mathf.Atan2(nx + 1f / r, nz) + phase, latU = Mathf.Asin(Mathf.Clamp(ny + 1f / r, -1f, 1f));
                if (Mathf.FloorToInt(lonR / step) != li || Mathf.FloorToInt(latU / step) != ai) c = Mix(c, C(40, 40, 60), 0.45f);
                cv.Set(x, y, c);
            }
    }

    static void DiscoBall()
    {
        for (int f = 0; f < DiscoFrames; f++)
        {
            var cv = new Cv(22, 24);
            cv.Rect(10, 20, 11, 22, C(150, 150, 165));   // the hanging loop it was ripped down by
            cv.Set(9, 22, C(150, 150, 165)); cv.Set(12, 22, C(150, 150, 165)); cv.Set(10, 23, C(150, 150, 165)); cv.Set(11, 23, C(150, 150, 165));
            DrawMirrorBall(cv, 11f, 10.5f, 9.5f, f * (2f * Mathf.PI / 8f) / DiscoFrames * 2f);   // 8 frames = two facets of turn
            cv.OutlineEdges();
            // a twinkle that wanders round the rim
            int tx = new[] { 6, 8, 5, 7, 6, 9, 5, 8 }[f], ty = new[] { 15, 16, 14, 15, 16, 15, 14, 16 }[f];
            if ((f & 1) == 0) { cv.Set(tx, ty, C(255, 255, 255)); cv.Set(tx - 1, ty, C(230, 240, 255)); cv.Set(tx + 1, ty, C(230, 240, 255)); cv.Set(tx, ty + 1, C(230, 240, 255)); cv.Set(tx, ty - 1, C(230, 240, 255)); }
            Save(cv, "Pickup_DiscoBall_" + f, new Vector2(0.5f, 0f), PPU);
        }
    }

    static void Shadow()
    {
        var cv = new Cv(18, 6);
        for (int y = 0; y < 6; y++) for (int x = 0; x < 18; x++)
        {
            float u = (x + 0.5f - 9f) / 9f, v = (y + 0.5f - 3f) / 3f, d = u * u + v * v;
            if (d <= 1f) cv.Set(x, y, C(0, 0, 0, d < 0.45f ? 120 : 70));
        }
        Save(cv, "Pickup_Shadow", new Vector2(0.5f, 0.5f), PPU);
    }

    // ================================================================ Boss portraits

    static void Portraits()
    {
        // ShyBuff: the Tank_Idle frame (176 px at x 0, y 352 of the Os Caras sheet); head and shoulders.
        Portrait("Portrait_ShyBuff", CarasPng, 56, 438, C(92, 86, 98), C(196, 104, 40), C(44, 12, 20));
        // The gargoyle: Gargoyle_Idle_0 (224 px at x 0, y 896); horns, eyes and jaws.
        Portrait("Portrait_Gargoyle", GargoylePng, 142, 960, C(110, 40, 40), C(190, 46, 30), C(22, 6, 12));
        // DJ Blackout: DJ_Idle_0 (top-left cell of DJ_Sheet, mohawk tip at y 2130); mohawk, visor and headphones,
        // in a hot-pink frame on a club-cyan glow.
        Portrait("Portrait_DJBlackout", DJPng, 161, 2062, C(214, 58, 160), C(40, 168, 214), C(20, 10, 40));
        // Two Guys on Moto (the fake final boss): both helmets, from Moto_Idle_0 (the top-left cell of Moto_Sheet),
        // found from the art since the cell size depends on the cut; chrome frame on a sodium-orange streetlight glow.
        if (File.Exists(MotoPng) && HelmetsCrop(MotoPng, out int mx, out int my))
            Portrait("Portrait_TwoGuysOnMoto", MotoPng, mx, my, C(170, 176, 186), C(214, 120, 48), C(26, 14, 22));
    }

    // The 72 px crop over the riders' heads in the sheet's top-left frame: centred on the ink in its top 40 rows,
    // with the helmet tops 4 px under the crop's top edge.
    static bool HelmetsCrop(string sheet, out int sx, out int sy)
    {
        sx = sy = 0;
        var sprite = AssetDatabase.LoadAllAssetsAtPath(sheet).OfType<Sprite>().FirstOrDefault(s => s.name == "Moto_Idle_0");
        if (!sprite) return false;
        var r = sprite.rect;
        var px = LoadPng(sheet, out int w);
        int top = -1;
        for (int y = (int)r.yMax - 1; y >= (int)r.y && top < 0; y--)
            for (int x = (int)r.x; x < (int)r.xMax; x++) if (px[y * w + x].a > 40) { top = y; break; }
        if (top < 0) return false;
        int x0 = int.MaxValue, x1 = -1;
        for (int y = top; y > top - 40 && y >= (int)r.y; y--)
            for (int x = (int)r.x; x < (int)r.xMax; x++) if (px[y * w + x].a > 40) { x0 = Mathf.Min(x0, x); x1 = Mathf.Max(x1, x); }
        sx = Mathf.Clamp((x0 + x1) / 2 - 36, 0, w - 72);
        sy = Mathf.Max(0, top + 4 - 72 + 1);
        return true;
    }

    static void Portrait(string name, string sheet, int sx, int sy, Color32 frame, Color32 bgCentre, Color32 bgEdge)
    {
        const int S = 80, B = 4, In = S - 2 * B;   // a 72 px crop inside a 4 px frame
        var src = LoadPng(sheet, out int sw);
        var cv = new Cv(S, S);
        for (int y = 0; y < In; y++) for (int x = 0; x < In; x++)
        {
            // backdrop: a glow behind the head, falling off to the edges, with a little dither
            float dx = (x - In * 0.5f) / In, dy = (y - In * 0.62f) / In, d = Mathf.Sqrt(dx * dx + dy * dy) * 1.6f;
            float t = Mathf.Clamp01(d + (Rand(x, y, 7) - 0.5f) * 0.12f);
            var bg = Mix(bgCentre, bgEdge, t);
            var p = src[(sy + y) * sw + sx + x];
            float a = p.a / 255f;
            cv.Set(B + x, B + y, a >= 0.99f ? p : Mix(bg, C(p.r, p.g, p.b), a));
        }
        // vignette along the bottom so the cut-off body fades into the frame
        for (int y = 0; y < 10; y++) for (int x = 0; x < In; x++) cv.Set(B + x, B + y, Mix(cv.Get(B + x, B + y), bgEdge, (10 - y) / 14f));
        cv.Frame(B, frame);
        // rivets in the corners
        foreach (var (rx, ry) in new[] { (1, 1), (S - 3, 1), (1, S - 3), (S - 3, S - 3) }) { cv.Rect(rx, ry, rx + 1, ry + 1, C(220, 186, 96)); cv.Set(rx, ry, C(130, 96, 40)); }
        Save(cv, name, new Vector2(0.5f, 0.5f), 100);
    }

    // ================================================================ Level cards (192x64)

    const int CW = 192, CH = 64;

    static void Sky(Cv cv, Color32 top, Color32 horizon, int y0, int y1)
    {
        for (int y = y0; y <= y1; y++)
        {
            float t = (y - y0) / (float)(y1 - y0);
            for (int x = 0; x < CW; x++)
            {
                float j = (Rand(x, y, 3) - 0.5f) * 0.08f;   // a little dither between bands
                cv.Set(x, y, Mix(horizon, top, Mathf.Round((t + j) * 8f) / 8f));
            }
        }
    }

    static void Stars(Cv cv, int y0, int seed, float density = 0.012f)
    {
        for (int y = y0; y < CH; y++) for (int x = 0; x < CW; x++)
            if (Rand(x, y, seed) < density) cv.Set(x, y, Rand(x, y, seed + 1) < 0.3f ? C(255, 240, 200) : C(170, 160, 200));
    }

    static void FinishCard(Cv cv, int number, Color32 frame)
    {
        cv.Frame(3, frame);
        Save(cv, "LevelCard_" + number, new Vector2(0.5f, 0.5f), 100);
    }

    // Level 1: Rua 1033 under the full moon, the gargoyle perched on the rooftops.
    static void CardStreet()
    {
        var cv = new Cv(CW, CH);
        Sky(cv, C(14, 12, 34), C(84, 40, 86), 14, CH - 1);
        Stars(cv, 30, 11);
        // moon with a halo
        cv.Circle(148, 44, 12, C(238, 232, 204));
        cv.Circle(143, 47, 2.5f, C(206, 198, 172)); cv.Circle(152, 40, 3.2f, C(210, 202, 176)); cv.Circle(151, 49, 1.6f, C(214, 206, 180));
        cv.Glow(148, 44, 26, C(255, 236, 200), 0.35f);
        // skyline
        Color32 bld = C(26, 18, 34), win = C(232, 184, 92);
        int bx = 0, i = 0;
        while (bx < CW)
        {
            int w = 9 + (int)(Rand(i, 0, 21) * 14), h = 20 + (int)(Rand(i, 1, 21) * 22);
            if (bx + w > 130 && bx < 168) h = Mathf.Min(h, 16);   // keep the moon clear
            cv.Rect(bx, 14, bx + w - 2, 14 + h, Add(bld, (i & 1) * 4));
            for (int wy = 18; wy < 12 + h; wy += 4) for (int wx = bx + 2; wx < bx + w - 3; wx += 3)
                if (Rand(wx, wy, 23) < 0.28f) { cv.Set(wx, wy, win); cv.Set(wx, wy + 1, win); }
            if (Rand(i, 2, 21) < 0.35f) { cv.Rect(bx + 2, 15 + h, bx + 5, 19 + h, bld); cv.Rect(bx + 3, 20 + h, bx + 4, 20 + h, bld); }   // water tank
            bx += w; i++;
        }
        // the gargoyle, crouched on a roof edge at x ~38
        int gy = 0; for (int y = CH - 1; y > 14; y--) if (cv.Get(38, y).Equals(bld) || cv.Get(38, y).Equals(Add(bld, 4))) { gy = y; break; }
        if (gy == 0) gy = 40;
        cv.Rect(30, gy + 1, 46, gy + 1, C(40, 30, 44));   // ledge
        var g = C(10, 6, 14);
        cv.Poly(g, new Vector2(34, gy + 2), new Vector2(42, gy + 2), new Vector2(41, gy + 9), new Vector2(35, gy + 9));   // body
        cv.Poly(g, new Vector2(35, gy + 7), new Vector2(26, gy + 15), new Vector2(29, gy + 9), new Vector2(24, gy + 10), new Vector2(34, gy + 4));   // left wing
        cv.Poly(g, new Vector2(41, gy + 7), new Vector2(50, gy + 15), new Vector2(47, gy + 9), new Vector2(52, gy + 10), new Vector2(42, gy + 4));   // right wing
        cv.Circle(38, gy + 11, 2.6f, g);
        cv.Set(36, gy + 14, g); cv.Set(40, gy + 14, g);   // horns
        cv.Set(37, gy + 11, C(255, 50, 30)); cv.Set(39, gy + 11, C(255, 50, 30));
        // street: curb and asphalt
        cv.Rect(0, 3, CW - 1, 13, C(38, 32, 44));
        cv.Rect(0, 13, CW - 1, 14, C(70, 56, 66));
        for (int x = 8; x < CW; x += 20) cv.Rect(x, 7, x + 8, 7, C(120, 104, 70));   // lane dashes
        // a manhole cover
        cv.Ellipse(96, 8, 10, 3, C(20, 16, 22)); cv.Ellipse(96, 8, 8.5f, 2.2f, C(58, 50, 58));
        cv.Line(90, 8, 102, 8, C(36, 30, 40));
        // street lamp at x 66 with its cone of light
        cv.Rect(66, 14, 66, 38, C(20, 16, 24)); cv.Rect(64, 38, 69, 39, C(20, 16, 24)); cv.Rect(68, 36, 70, 37, C(255, 230, 150));
        for (int y = 3; y < 36; y++) { float half = (36 - y) * 0.38f; for (int x = Mathf.RoundToInt(69 - half); x <= Mathf.RoundToInt(69 + half); x++) cv.Blend(x, y, C(255, 214, 130), 0.16f); }
        // the moon on a puddle
        cv.Ellipse(150, 6, 6, 1.4f, C(160, 150, 150));
        FinishCard(cv, 1, C(150, 112, 58));
    }

    // Level 2: vaulted catacombs, torches and the ritual circle.
    static void CardDungeon()
    {
        var cv = new Cv(CW, CH);
        Color32 stone = C(72, 58, 64), mortar = C(34, 25, 31), voidC = C(12, 9, 14);
        // brick wall
        for (int y = 0; y < CH; y++) for (int x = 0; x < CW; x++)
        {
            int row = y / 5, off = (row & 1) * 5;
            bool m = y % 5 == 0 || (x + off) % 10 == 0;
            var c = m ? mortar : Add(stone, (int)(Rand((x + off) / 10, row, 31) * 16) - 8);
            cv.Set(x, y, Mix(c, voidC, (y - 20) / 70f));   // darker toward the vault
        }
        // three arches
        foreach (int ax in new[] { 42, 96, 150 })
        {
            const int hw = 15, spring = 36;
            for (int y = 14; y < CH; y++) for (int x = ax - hw - 3; x <= ax + hw + 3; x++)
            {
                float dx = x + 0.5f - ax, dy = y + 0.5f - spring;
                bool inner = y < spring ? Mathf.Abs(dx) < hw : dx * dx + dy * dy < hw * hw;
                bool rim = !inner && (y < spring ? Mathf.Abs(dx) < hw + 3 : dx * dx + dy * dy < (hw + 3) * (hw + 3));
                if (inner) cv.Set(x, y, Mix(C(26, 18, 24), voidC, (y - 14) / 30f));
                else if (rim) cv.Set(x, y, (int)(Mathf.Atan2(dy, dx) * 5f) % 2 == 0 || y < spring ? C(92, 76, 80) : C(80, 64, 70));
            }
            // hanging chain
            for (int y = CH - 12; y > 30; y--) if ((y & 1) == 0) cv.Set(ax + 6, y, C(104, 98, 108)); else cv.Set(ax + 6, y, C(50, 46, 56));
        }
        // a skull and bones in the left arch
        cv.Circle(36, 19, 3.5f, C(166, 154, 132)); cv.Rect(35, 15, 38, 16, C(166, 154, 132));
        cv.Set(35, 19, voidC); cv.Set(37, 19, voidC); cv.Set(36, 17, C(64, 54, 50));
        cv.Line(41, 15, 50, 18, C(150, 138, 118)); cv.Line(42, 18, 49, 14, C(130, 120, 102));
        // torches between the arches
        foreach (int tx in new[] { 69, 123 })
        {
            cv.Rect(tx - 1, 30, tx + 1, 32, C(34, 31, 38)); cv.Rect(tx, 27, tx, 29, C(34, 31, 38));
            cv.Rect(tx - 1, 33, tx + 1, 35, C(255, 150, 40)); cv.Rect(tx, 36, tx, 38, C(255, 210, 90)); cv.Set(tx, 34, C(255, 246, 200));
            cv.Glow(tx, 34, 22, C(255, 140, 50), 0.45f);
        }
        // flagstone floor with the ritual circle
        for (int y = 2; y < 14; y++) for (int x = 0; x < CW; x++)
        {
            bool g = y == 8 || (x + (y > 8 ? 7 : 0)) % 14 == 0;
            cv.Set(x, y, g ? C(30, 22, 28) : Add(C(64, 52, 58), (int)(Rand(x / 14, y / 6, 33) * 12) - 6));
        }
        cv.Rect(0, 14, CW - 1, 14, C(70, 52, 56));
        for (float a = 0; a < Mathf.PI * 2f; a += 0.01f)
        {
            cv.Set(Mathf.RoundToInt(96 + Mathf.Cos(a) * 30), Mathf.RoundToInt(8 + Mathf.Sin(a) * 4.5f), C(150, 34, 36));
            cv.Set(Mathf.RoundToInt(96 + Mathf.Cos(a) * 22), Mathf.RoundToInt(8 + Mathf.Sin(a) * 3f), C(120, 26, 32));
        }
        for (int k = 0; k < 5; k++)   // pentagram points
        {
            float a0 = k * Mathf.PI * 2f / 5f + Mathf.PI / 2f, a1 = (k + 2) * Mathf.PI * 2f / 5f + Mathf.PI / 2f;
            cv.Line(Mathf.RoundToInt(96 + Mathf.Cos(a0) * 22), Mathf.RoundToInt(8 + Mathf.Sin(a0) * 3f), Mathf.RoundToInt(96 + Mathf.Cos(a1) * 22), Mathf.RoundToInt(8 + Mathf.Sin(a1) * 3f), C(120, 26, 32));
        }
        cv.Glow(96, 8, 30, C(200, 30, 30), 0.25f);
        FinishCard(cv, 2, C(110, 100, 110));
    }

    // Level 3: Club Subterra: mirror ball, beams, speaker stacks and a crowd with its hands up.
    static void CardBasement()
    {
        var cv = new Cv(CW, CH);
        for (int y = 0; y < CH; y++) for (int x = 0; x < CW; x++) cv.Set(x, y, Mix(C(30, 14, 40), C(10, 6, 18), y / (float)CH + (Rand(x, y, 41) - 0.5f) * 0.06f));
        // beams fanning from the ball
        var beams = new (float ang, Color32 c)[] { (-2.0f, C(255, 60, 190)), (-1.75f, C(70, 220, 255)), (-1.45f, C(170, 90, 255)), (-1.2f, C(255, 60, 190)), (-0.95f, C(70, 220, 255)), (-2.3f, C(255, 220, 90)), (-0.7f, C(255, 220, 90)) };
        foreach (var (ang, c) in beams)
            for (int y = 0; y < 52; y++) for (int x = 0; x < CW; x++)
            {
                float dx = x + 0.5f - 96f, dy = y + 0.5f - 50f, a = Mathf.Atan2(dy, dx);
                if (Mathf.Abs(Mathf.DeltaAngle(a * Mathf.Rad2Deg, ang * Mathf.Rad2Deg)) < 4.5f) cv.Blend(x, y, c, 0.22f);
            }
        // the ball on its line
        cv.Rect(96, 58, 96, CH - 1, C(90, 90, 100));
        DrawMirrorBall(cv, 96.5f, 51f, 7f, 0.3f, 6);
        cv.Glow(96, 51, 16, C(255, 255, 255), 0.25f);
        // speaker stacks
        foreach (int sx in new[] { 6, 162 })
            for (int k = 0; k < 2; k++)
            {
                int y0 = 10 + k * 18;
                cv.Rect(sx, y0, sx + 23, y0 + 16, C(18, 16, 22)); cv.Rect(sx + 1, y0 + 1, sx + 22, y0 + 15, C(34, 30, 40));
                cv.Circle(sx + 12, y0 + 8, 6.5f, C(14, 12, 18)); cv.Circle(sx + 12, y0 + 8, 4.5f, C(48, 44, 56)); cv.Circle(sx + 12, y0 + 8, 1.8f, C(20, 18, 24));
            }
        // neon cocktail glass sign
        var neon = C(120, 240, 255);
        cv.Line(132, 52, 146, 52, neon); cv.Line(132, 52, 139, 45, neon); cv.Line(146, 52, 139, 45, neon);
        cv.Line(139, 45, 139, 40, neon); cv.Line(135, 40, 143, 40, neon); cv.Set(143, 54, C(255, 80, 190)); cv.Set(144, 55, C(255, 80, 190));
        cv.Glow(139, 47, 12, neon, 0.3f);
        // neon lips sign on the left
        var lips = C(255, 70, 170);
        for (float a = 0; a < Mathf.PI; a += 0.02f) { cv.Set(Mathf.RoundToInt(52 + Mathf.Cos(a) * 10), Mathf.RoundToInt(48 - Mathf.Sin(a) * 4), lips); }
        for (float a = 0; a < Mathf.PI; a += 0.02f) { cv.Set(Mathf.RoundToInt(47 + Mathf.Cos(a) * 5), Mathf.RoundToInt(48 + Mathf.Sin(a) * 3), lips); cv.Set(Mathf.RoundToInt(57 + Mathf.Cos(a) * 5), Mathf.RoundToInt(48 + Mathf.Sin(a) * 3), lips); }
        cv.Line(42, 48, 62, 48, C(200, 40, 130));
        cv.Glow(52, 48, 14, lips, 0.3f);
        // lit dance floor
        var tiles = new[] { C(255, 70, 180), C(70, 220, 255), C(255, 220, 90), C(150, 80, 255) };
        for (int y = 2; y < 11; y++) for (int x = 0; x < CW; x++)
        {
            int tx = x / 8, ty = y / 3; bool on = Rand(tx, ty, 43) < 0.45f;
            var b = on ? tiles[(tx + ty * 3) % 4] : C(30, 22, 40);
            cv.Set(x, y, x % 8 == 0 || y % 3 == 2 ? C(14, 10, 20) : on ? Mix(b, C(30, 22, 40), 0.35f) : b);
        }
        // the crowd, rim-lit
        var crowd = C(8, 6, 12);
        for (int k = 0; k < 13; k++)
        {
            int px = 36 + k * 10 + (int)(Rand(k, 0, 45) * 3), h = 10 + (int)(Rand(k, 1, 45) * 5);
            cv.Rect(px - 2, 4, px + 2, 4 + h, crowd);                       // torso
            cv.Rect(px - 3, 2 + h, px + 3, 4 + h, crowd);                   // shoulders
            cv.Circle(px + 0.5f, 8 + h, 2.8f, crowd);                       // head
            bool up = Rand(k, 2, 45) < 0.6f;
            if (up) { cv.Line(px - 3, 4 + h, px - 6, 14 + h, crowd); cv.Line(px - 4, 4 + h, px - 7, 14 + h, crowd); cv.Line(px + 3, 4 + h, px + 6, 14 + h, crowd); cv.Line(px + 4, 4 + h, px + 7, 14 + h, crowd); }
            else { cv.Line(px + 3, 4 + h, px + 8, 11 + h, crowd); cv.Line(px + 4, 4 + h, px + 9, 11 + h, crowd); }   // one fist pumping
            var rim = (k & 1) == 0 ? C(255, 80, 190) : C(80, 220, 255);
            cv.Set(px - 2, 10 + h, rim); cv.Set(px - 3, 9 + h, rim); cv.Set(px - 3, 3 + h, rim); cv.Set(px - 2, 1 + h, rim); cv.Set(px - 2, h, rim);
        }
        FinishCard(cv, 3, C(200, 60, 160));
    }

    // Level 4: the manor on the hill in a thunderstorm.
    static void CardManor()
    {
        var cv = new Cv(CW, CH);
        Sky(cv, C(18, 14, 28), C(62, 50, 74), 0, CH - 1);
        // cloud banks
        for (int y = 34; y < CH; y++) for (int x = 0; x < CW; x++)
        {
            float n = Mathf.PerlinNoise(x * 0.05f, y * 0.12f) + Mathf.PerlinNoise(x * 0.11f + 9f, y * 0.25f) * 0.5f;
            if (n > 0.95f) cv.Set(x, y, Mix(cv.Get(x, y), C(96, 84, 110), (n - 0.95f) * 2.2f));
            else if (n < 0.55f) cv.Set(x, y, Mix(cv.Get(x, y), C(10, 8, 16), 0.4f));
        }
        // lightning
        var bolt = new[] { new Vector2Int(36, 63), new Vector2Int(32, 52), new Vector2Int(38, 46), new Vector2Int(30, 34), new Vector2Int(35, 30), new Vector2Int(28, 20) };
        cv.Glow(33, 44, 30, C(200, 180, 255), 0.4f);
        for (int k = 0; k + 1 < bolt.Length; k++)
        {
            cv.Line(bolt[k].x + 1, bolt[k].y, bolt[k + 1].x + 1, bolt[k + 1].y, C(170, 150, 255));
            cv.Line(bolt[k].x, bolt[k].y, bolt[k + 1].x, bolt[k + 1].y, C(250, 246, 255));
        }
        cv.Line(38, 46, 44, 40, C(200, 190, 255));
        // the hill
        var hill = C(18, 14, 22);
        for (int x = 0; x < CW; x++) { int top = 10 + Mathf.RoundToInt(10f * Mathf.Exp(-Mathf.Pow((x - 112f) / 48f, 2))); cv.Rect(x, 0, x, top, hill); }
        // the manor
        var house = C(12, 9, 16);
        cv.Rect(86, 18, 138, 38, house);                                               // main block
        cv.Poly(house, new Vector2(84, 38), new Vector2(140, 38), new Vector2(128, 46), new Vector2(96, 46));   // mansard
        cv.Rect(105, 30, 119, 52, house);                                              // tower
        cv.Poly(house, new Vector2(103, 52), new Vector2(121, 52), new Vector2(112, 63));   // spire
        cv.Poly(house, new Vector2(84, 38), new Vector2(94, 38), new Vector2(89, 47));      // gables
        cv.Poly(house, new Vector2(130, 38), new Vector2(140, 38), new Vector2(135, 47));
        cv.Rect(92, 44, 94, 50, house); cv.Rect(130, 44, 132, 49, house);              // chimneys
        cv.Line(112, 63, 112, 63, C(80, 70, 90));
        var lit = C(236, 168, 72);
        foreach (var (wx, wy) in new[] { (90, 30), (98, 30), (126, 30), (134, 30), (90, 22), (134, 22), (109, 44), (114, 44), (111, 36) })
        {
            if (Rand(wx, wy, 51) < 0.25f) continue;
            cv.Rect(wx, wy, wx + 1, wy + 3, lit); cv.Set(wx, wy + 4, C(190, 120, 50)); cv.Set(wx + 1, wy + 4, C(190, 120, 50));
            cv.Glow(wx + 1, wy + 2, 5, lit, 0.25f);
        }
        cv.Rect(109, 18, 114, 24, C(40, 24, 18)); cv.Poly(C(40, 24, 18), new Vector2(109, 24), new Vector2(115, 24), new Vector2(112, 27));   // door
        // dead tree
        var tree = C(14, 10, 18);
        cv.Line(160, 10, 162, 34, tree); cv.Line(161, 10, 163, 34, tree);
        cv.Line(162, 28, 172, 38, tree); cv.Line(162, 24, 152, 34, tree); cv.Line(156, 30, 152, 40, tree); cv.Line(170, 36, 176, 37, tree); cv.Line(163, 34, 166, 44, tree);
        // bats
        foreach (var (bx, by) in new[] { (62, 52), (70, 56), (146, 54), (156, 58), (78, 48) })
        { cv.Set(bx, by, C(6, 4, 10)); cv.Set(bx - 1, by + 1, C(6, 4, 10)); cv.Set(bx + 1, by + 1, C(6, 4, 10)); cv.Set(bx - 2, by + 2, C(6, 4, 10)); cv.Set(bx + 2, by + 2, C(6, 4, 10)); }
        // iron fence along the front
        var iron = C(8, 6, 12);
        cv.Rect(0, 5, CW - 1, 5, iron); cv.Rect(0, 11, CW - 1, 11, iron);
        for (int x = 2; x < CW; x += 4) { cv.Rect(x, 2, x, 13, iron); cv.Set(x, 14, iron); cv.Set(x - 1, 13, iron); cv.Set(x + 1, 13, iron); }
        FinishCard(cv, 4, C(120, 30, 40));
    }
}

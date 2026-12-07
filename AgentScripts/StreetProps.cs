using System.IO;
using System.Linq;
using Ghastly;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// Pixel-art trash cans and dumpsters (32 px/unit, same as the street) replacing the placeholder crates in Brawler.unity.
// Run after StreetStage. Re-runnable; edits the open scene without saving it.
public static class StreetProps
{
    const string Dir = "Assets/Sprites/Stage";
    const int PPU = 32;
    const float FeetToRoot = 0.38f;   // characters' root sits this far above their feet; props sort the same way

    static readonly Color32 Clear = new(0, 0, 0, 0), Outline = C(16, 12, 18);
    static Color32 C(int r, int g, int b) => new((byte)Mathf.Clamp(r, 0, 255), (byte)Mathf.Clamp(g, 0, 255), (byte)Mathf.Clamp(b, 0, 255), 255);
    static Color32 Add(Color32 c, int d) => C(c.r + d, c.g + d, c.b + d);
    static Color32 Lerp(Color32 a, Color32 b, float t) => Color32.Lerp(a, b, Mathf.Clamp01(t));
    static float Rand(int x, int y, int s) { unchecked { uint h = (uint)(x * 374761393 + y * 668265263 + s * 982451653); h = (h ^ (h >> 13)) * 1274126177; return ((h ^ (h >> 16)) & 0xFFFF) / 65535f; } }

    class Canvas
    {
        public readonly int W, H; public readonly Color32[] Px;
        public Canvas(int w, int h) { W = w; H = h; Px = new Color32[w * h]; }
        public void Set(int x, int y, Color32 c) { if (x >= 0 && y >= 0 && x < W && y < H) Px[y * W + x] = c; }
        public Color32 Get(int x, int y) => x >= 0 && y >= 0 && x < W && y < H ? Px[y * W + x] : Clear;
        public bool Has(int x, int y) => Get(x, y).a > 0;
        public void Ellipse(float cx, float cy, float rx, float ry, System.Func<int, int, float, Color32> col)
        {
            for (int y = (int)(cy - ry - 1); y <= cy + ry + 1; y++) for (int x = (int)(cx - rx - 1); x <= cx + rx + 1; x++)
            {
                float d = Mathf.Pow((x + 0.5f - cx) / rx, 2) + Mathf.Pow((y + 0.5f - cy) / ry, 2);
                if (d <= 1f) Set(x, y, col(x, y, d));
            }
        }
        // Dark outline on every opaque pixel that touches transparency (bottom-up coords).
        public void Outline_()
        {
            var edge = new bool[Px.Length];
            for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
                if (Has(x, y) && (!Has(x - 1, y) || !Has(x + 1, y) || !Has(x, y - 1) || !Has(x, y + 1))) edge[y * W + x] = true;
            for (int i = 0; i < Px.Length; i++) if (edge[i]) Px[i] = Outline;
        }
    }

    // ---------- Trash can: galvanised metal, ribbed, lid with handle ----------
    static Canvas TrashCan(int seed, bool overflowing)
    {
        var cv = new Canvas(26, overflowing ? 42 : 36);
        Color32 dark = C(42, 41, 52), mid = C(76, 76, 88), light = C(118, 116, 130);
        Color32 Shade(int x, int y)
        {
            float t = (x - 2) / 21f;
            float s = 1f - Mathf.Abs(t - 0.3f) * 1.9f;      // cylinder: lit from the upper left
            var c = s > 0.5f ? Lerp(mid, light, (s - 0.5f) * 2f) : Lerp(dark, mid, s * 2f);
            if (y == 9 || y == 19) c = Add(c, 22);           // ribs: lit top, shaded underside
            if (y == 8 || y == 18) c = Add(c, -18);
            if (Rand(x >> 1, y >> 1, seed) < 0.05f) c = Add(c, -14);   // dents and grime
            if (y < 7 && Rand(x, y, seed + 3) < 0.25f) c = Lerp(c, C(96, 62, 44), 0.5f);   // rust at the base
            return c;
        }
        cv.Ellipse(12.5f, 4.5f, 10.5f, 3.2f, (x, y, d) => Shade(x, y));            // rounded bottom
        for (int y = 4; y <= 27; y++) for (int x = 2; x <= 23; x++) cv.Set(x, y, Shade(x, y));
        // lid
        cv.Ellipse(12.5f, 28.5f, 12f, 4.2f, (x, y, d) => d > 0.62f && y < 29 ? Add(mid, -10) : Lerp(light, mid, (x - 2) / 26f + d * 0.3f));
        // handle
        for (int x = 10; x <= 15; x++) cv.Set(x, 32, x == 10 || x == 15 ? Add(dark, -8) : light);
        cv.Set(10, 31, Add(dark, -8)); cv.Set(15, 31, Add(dark, -8));
        if (overflowing)
        {   // a black bin bag stuffed under a lid pushed half open
            cv.Ellipse(11f, 33.5f, 8.5f, 5.5f, (x, y, d) => d < 0.25f && x < 10 ? C(70, 66, 78) : Add(C(30, 28, 36), (int)(Rand(x, y, seed + 5) * 8)));
            cv.Ellipse(19f, 30.5f, 4f, 3f, (x, y, d) => C(56, 74, 52));          // spilt greenery
        }
        cv.Outline_();
        return cv;
    }

    // ---------- Dumpster: green steel bin, ribbed front, two plastic lids (one ajar), wheels ----------
    static Canvas Dumpster(int seed)
    {
        var cv = new Canvas(66, 50);
        Color32 g = C(52, 84, 62), gl = C(80, 120, 88), gd = C(32, 52, 40), rust = C(112, 64, 40);
        Color32 lid = C(38, 38, 46), lidL = C(66, 66, 78);
        // wheels
        foreach (int wx in new[] { 9, 56 }) cv.Ellipse(wx, 2.5f, 2.6f, 2.5f, (x, y, d) => d < 0.3f ? C(90, 88, 96) : C(26, 24, 30));
        // front face (slight flare toward the top)
        for (int y = 3; y <= 31; y++)
        {
            int inset = y < 10 ? 1 : 0;
            for (int x = 3 + inset; x <= 62 - inset; x++)
            {
                var c = Add(g, (int)(Rand(x, y, seed) * 6) - 3);
                int rib = (x - 3) % 11;
                if (rib == 0) c = gl; else if (rib == 1) c = Add(g, 8); else if (rib == 10) c = gd;
                if (y >= 28) c = y == 31 ? gl : Add(g, 6);                         // rolled top lip
                if (y == 27) c = gd;
                if (y <= 5) c = Add(gd, -4);                                       // bottom rail
                float r = Rand(x >> 2, y >> 2, seed + 1) * 0.7f + Rand(x, y, seed + 2) * 0.3f;
                if (r > 0.78f && y < 27) c = Lerp(c, rust, 0.65f);                 // rust bloom
                cv.Set(x, y, c);
            }
        }
        // lift pockets on the sides
        foreach (int px in new[] { 6, 51 })
            for (int y = 14; y <= 19; y++) for (int x = px; x <= px + 8; x++) cv.Set(x, y, y == 19 ? gl : x == px || x == px + 8 ? Add(gd, -10) : gd);
        // graffiti tag across the middle
        { float x = 20, y = 17; float a = 0.3f;
          for (int i = 0; i < 40; i++)
          {
              a += (Rand(i, 0, seed + 9) - 0.5f) * 1.6f; x += Mathf.Cos(a) * 0.9f; y += Mathf.Sin(a) * 0.9f;
              y = Mathf.Clamp(y, 9, 24); if (x > 44) break;
              cv.Set((int)x, (int)y, C(196, 120, 150)); cv.Set((int)x, (int)y + 1, C(150, 82, 112));
          } }
        // lids in perspective: left one shut, right one propped open on a bag of rubbish
        for (int y = 32; y <= 41; y++)
        {
            int shift = (y - 32) / 3;
            for (int x = 4 + shift; x <= 32; x++) cv.Set(x, y, y == 41 || x == 32 ? lidL : Add(lid, (y - 32) * 2));
        }
        cv.Ellipse(46f, 36f, 11f, 6f, (x, y, d) => d < 0.2f && x < 45 ? C(72, 68, 80) : Add(C(28, 26, 34), (int)(Rand(x, y, seed + 4) * 8)));
        for (int y = 38; y <= 48; y++)
        {
            int shift = (y - 38) / 2;
            for (int x = 34 + shift; x <= 62; x++) cv.Set(x, y, y == 48 || y == 38 ? lidL : Add(lid, (y - 38) * 2));
        }
        cv.Outline_();
        return cv;
    }

    static Sprite Save(string name, Canvas cv, Vector2 pivot)
    {
        string path = $"{Dir}/{name}.png";
        var t = new Texture2D(cv.W, cv.H, TextureFormat.RGBA32, false); t.SetPixels32(cv.Px);
        File.WriteAllBytes(path, t.EncodeToPNG()); Object.DestroyImmediate(t);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        imp.textureType = TextureImporterType.Sprite; imp.spriteImportMode = SpriteImportMode.Single;
        imp.spritePixelsPerUnit = PPU;
        var s = new TextureImporterSettings(); imp.ReadTextureSettings(s);
        s.spriteAlignment = (int)SpriteAlignment.Custom; s.spritePivot = pivot; s.spriteMeshType = SpriteMeshType.FullRect;
        imp.SetTextureSettings(s);
        imp.filterMode = FilterMode.Point; imp.mipmapEnabled = false; imp.alphaIsTransparency = true;
        imp.textureCompression = TextureImporterCompression.Uncompressed;
        imp.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    public static string All()
    {
        Directory.CreateDirectory(Dir);
        var can = Save("TrashCan", TrashCan(1, false), new Vector2(0.5f, 1.5f / 36f));
        var canFull = Save("TrashCan_Full", TrashCan(2, true), new Vector2(0.5f, 1.5f / 42f));
        var dump = Save("Dumpster", Dumpster(3), new Vector2(0.5f, 1.5f / 50f));

        var scene = SceneManager.GetActiveScene();
        if (!scene.path.EndsWith("Brawler.unity")) return "open Brawler.unity first";
        var arena = scene.GetRootGameObjects().First(g => g.name == "Arena").transform;
        var log = new System.Text.StringBuilder();
        foreach (Transform t in arena.Cast<Transform>().ToArray())
            if (t.name == "Crate" || t.name.StartsWith("Dumpster") || t.name.StartsWith("TrashCan"))
            { log.Append($"removed {t.name} at {t.position}\n"); Undo.DestroyObjectImmediate(t.gameObject); }

        var circle = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Sprites/Placeholder/Circle.png");
        void Place(string name, Sprite sprite, Vector2 ground, Vector2 footprint, float shadowW, bool flip = false, float liftAboveBase = 0.5f)
        {
            var go = new GameObject(name);
            go.transform.SetParent(arena, false);
            go.transform.position = ground + Vector2.up * FeetToRoot;          // sorts like a character standing at its base
            go.AddComponent<SortingGroup>(); go.AddComponent<YSort>();
            var sh = new GameObject("Shadow").AddComponent<SpriteRenderer>();
            sh.transform.SetParent(go.transform, false);
            sh.transform.position = ground + new Vector2(0.05f, 0.08f);
            sh.transform.localScale = new Vector3(shadowW, shadowW * 0.3f, 1);
            sh.sprite = circle; sh.color = new Color(0, 0, 0, 0.35f); sh.sortingOrder = -1;
            var sr = new GameObject("Art").AddComponent<SpriteRenderer>();
            sr.transform.SetParent(go.transform, false);
            sr.transform.position = ground;
            sr.sprite = sprite; sr.flipX = flip;
            // Footprint collider. Characters collide with a 0.4 circle centred above their feet, so the box sits a little
            // behind the prop's base: feet then stop just in front of it, and just behind its back edge.
            var box = go.AddComponent<BoxCollider2D>();
            box.size = footprint; box.offset = new Vector2(0, liftAboveBase + footprint.y * 0.5f - FeetToRoot);
            log.Append($"placed {name} at {ground}\n");
        }
        var dumpFoot = new Vector2(1.85f, 0.35f); var canFoot = new Vector2(0.6f, 0.2f);
        // West corner block: a dumpster. Cross-street sidewalk beside the building: a pair of cans behind the pole, low enough
        // down the sidewalk that the wire from the pole to the building passes above their lids, not across them.
        Place("Dumpster", dump, new Vector2(-6.6f, 1.4f), dumpFoot, 2.1f);
        Place("TrashCan", canFull, new Vector2(1.6f, 2.55f), canFoot, 0.85f);
        Place("TrashCan (1)", can, new Vector2(2.3f, 2.25f), canFoot, 0.85f, flip: true);
        // South sidewalk: a second dumpster and a can.
        Place("Dumpster (1)", dump, new Vector2(5.0f, -5.35f), dumpFoot, 2.1f, flip: true);
        Place("TrashCan (2)", can, new Vector2(6.55f, -5.5f), canFoot, 0.85f);
        EditorSceneManager.MarkSceneDirty(scene);
        return log.ToString();
    }
}

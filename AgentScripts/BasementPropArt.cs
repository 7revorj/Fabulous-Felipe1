using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

// SpriteCook-drawn props for "The Basement" (level 3), replacing the 32 PPU code-drawn ones from BasementArt / DJBossSetup.
// Sources (raw SpriteCook PNGs, asset ids in spritecook-assets.json): SpriteBackups/BasementProps/src/<Name>.png
// Each source is trimmed to its opaque bounds and written over the existing sprite file (same path, so the same GUID:
// the Basement scene and the Record prefab keep their references). Its pixels-per-unit is chosen so the sprite keeps
// the old world size along one axis (Fit.W / Fit.H) and its pivot stays the same, so placements and colliders still line up.
// Run: unity command script run --file AgentScripts/BasementPropArt.cs --entry BasementPropArt.Build
// BasementArt.BuildAssets and DJBossSetup skip any sprite that has a source here, so they don't paint over it.
public static class BasementPropArt
{
    public const string SrcDir = "SpriteBackups/BasementProps/src";
    enum Fit { W, H }

    // aspect > 0: after trimming, the width is resampled (nearest) to height * aspect, so the doors fill the arch painted
    // into BasementFloor (58x90 at 32 PPU) like the old ones did.
    static readonly (string name, string dest, Fit fit, float size, Vector2 pivot, float aspect)[] Props =
    {
        ("Bar",             "Assets/Sprites/Basement/Bar.png",                Fit.W, 8f,      new(0.5f, 0f), 0f),
        ("BarStool",        "Assets/Sprites/Basement/BarStool.png",           Fit.H, 1.125f,  new(0.5f, 0f), 0f),
        ("SpeakerStack",    "Assets/Sprites/Basement/SpeakerStack.png",       Fit.H, 3f,      new(0.5f, 0f), 0f),
        ("DJBooth",         "Assets/Sprites/Basement/DJBooth.png",            Fit.W, 4f,      new(0.5f, 0f), 0f),
        ("CrateStack",      "Assets/Sprites/Basement/CrateStack.png",         Fit.H, 1.625f,  new(0.5f, 0f), 0f),
        ("SteelColumn",     "Assets/Sprites/Basement/SteelColumn.png",        Fit.H, 5f,      new(0.5f, 0f), 0f),
        ("ExitDoor_Closed", "Assets/Sprites/Basement/ExitDoor_Closed.png",    Fit.H, 2.8125f, new(0.5f, 0f), 58f / 90f),
        ("ExitDoor_Open",   "Assets/Sprites/Basement/ExitDoor_Open.png",      Fit.H, 2.8125f, new(0.5f, 0f), 58f / 90f),
        ("NeonSign_Bar",    "Assets/Sprites/Basement/NeonSign_Bar.png",       Fit.W, 3.375f,  new(0.5f, 0.5f), 0f),
        ("NeonSign_Club",   "Assets/Sprites/Basement/NeonSign_Club.png",      Fit.W, 5.47f,   new(0.5f, 0.5f), 0f),
        ("BarBottle",       "Assets/Sprites/BasementPlaceholder/BarBottle.png", Fit.H, 0.4375f, new(0.5f, 0f), 0f),
        ("Record",          "Assets/Sprites/DJBoss/Record.png",               Fit.W, 0.4375f, new(0.5f, 0.5f), 0f),
    };

    // The DJ rig is darkened so the club lights (Light2D, the neon, the strobe) read on it: c' = DimGain * c^DimGamma per
    // channel, which crushes the dark and mid tones more than the bright edges and LEDs.
    static readonly HashSet<string> Dimmed = new() { "DJBooth", "SpeakerStack" };
    const float DimGamma = 1.5f, DimGain = 0.85f;

    public static bool HasSource(string name) => File.Exists($"{SrcDir}/{name}.png");

    public static string Build()
    {
        var log = new System.Text.StringBuilder();
        foreach (var (name, dest, fit, size, pivot, aspect) in Props)
        {
            string src = $"{SrcDir}/{name}.png";
            if (!File.Exists(src)) { log.AppendLine($"skip {name}: no {src}"); continue; }
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            tex.LoadImage(File.ReadAllBytes(src));
            var t = Trim(tex);
            if (Dimmed.Contains(name)) Dim(t);
            if (aspect > 0f) { var r = ResampleWidth(t, Mathf.RoundToInt(t.height * aspect)); Object.DestroyImmediate(t); t = r; }
            File.WriteAllBytes(dest, t.EncodeToPNG());
            float ppu = (fit == Fit.W ? t.width : t.height) / size;
            Object.DestroyImmediate(tex); int w = t.width, h = t.height; Object.DestroyImmediate(t);

            AssetDatabase.ImportAsset(dest, ImportAssetOptions.ForceSynchronousImport);
            var imp = (TextureImporter)AssetImporter.GetAtPath(dest);
            imp.textureType = TextureImporterType.Sprite;
            imp.spriteImportMode = SpriteImportMode.Single;
            imp.spritePixelsPerUnit = ppu;
            var s = new TextureImporterSettings(); imp.ReadTextureSettings(s);
            s.spriteAlignment = (int)SpriteAlignment.Custom; s.spritePivot = pivot; s.spriteMeshType = SpriteMeshType.FullRect;
            imp.SetTextureSettings(s);
            imp.filterMode = FilterMode.Point; imp.mipmapEnabled = false;
            imp.textureCompression = TextureImporterCompression.Uncompressed;
            imp.maxTextureSize = Mathf.Max(32, Mathf.NextPowerOfTwo(Mathf.Max(w, h)));
            imp.alphaIsTransparency = true;
            imp.SaveAndReimport();
            log.AppendLine($"{name}: {w}x{h}px @ {ppu:0.#} PPU = {w / ppu:0.##}x{h / ppu:0.##}u -> {dest}");
        }
        AssetDatabase.SaveAssets();
        return log.ToString();
    }

    static void Dim(Texture2D t)
    {
        var px = t.GetPixels32();
        for (int i = 0; i < px.Length; i++)
        {
            var c = px[i];
            px[i] = new Color32(D(c.r), D(c.g), D(c.b), c.a);
        }
        t.SetPixels32(px); t.Apply();
        static byte D(byte v) => (byte)Mathf.RoundToInt(DimGain * Mathf.Pow(v / 255f, DimGamma) * 255f);
    }

    static Texture2D ResampleWidth(Texture2D src, int w)
    {
        var px = src.GetPixels32(); int W = src.width, H = src.height;
        var o = new Color32[w * H];
        for (int y = 0; y < H; y++) for (int x = 0; x < w; x++) o[y * w + x] = px[y * W + Mathf.Min(W - 1, (int)((x + 0.5f) * W / w))];
        var t = new Texture2D(w, H, TextureFormat.RGBA32, false); t.SetPixels32(o); t.Apply();
        return t;
    }

    // Crop to the pixels with any real opacity; faint fringe below the threshold is cleared.
    static Texture2D Trim(Texture2D src)
    {
        var px = src.GetPixels32();
        int W = src.width, H = src.height, x0 = W, y0 = H, x1 = -1, y1 = -1;
        for (int y = 0; y < H; y++)
        for (int x = 0; x < W; x++)
        {
            ref var c = ref px[y * W + x];
            if (c.a < 12) { c = new Color32(0, 0, 0, 0); continue; }
            if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y;
        }
        if (x1 < 0) { x0 = y0 = 0; x1 = W - 1; y1 = H - 1; }
        int w = x1 - x0 + 1, h = y1 - y0 + 1;
        var outPx = new Color32[w * h];
        for (int y = 0; y < h; y++) System.Array.Copy(px, (y + y0) * W + x0, outPx, y * w, w);
        var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
        t.SetPixels32(outPx); t.Apply();
        return t;
    }
}

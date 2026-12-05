using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

// Makes Felipe's idle shirt consistent: frames 1 and 4 draw an opaque black bralette (and frame 1 long sleeves)
// that frames 0/2/3 don't have. Copies frame 0's mesh top onto those frames' torsos, aligned to each frame.
// Writes new sprites to Assets/Sprites/FabulousFelipe_IdleFixed.png; the original sheet is untouched.
public static class FelipeShirtFix
{
    const string SheetPath = "Assets/Sprites/FabulousFelipe_Full.png";
    const string OutPath = "Assets/Sprites/FabulousFelipe_IdleFixed.png";
    const int W = 254, H = 208;

    static Texture2D ReadSheet()
    {
        var src = AssetDatabase.LoadAssetAtPath<Texture2D>(SheetPath);
        var rt = RenderTexture.GetTemporary(src.width, src.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        Graphics.Blit(src, rt);
        var prev = RenderTexture.active; RenderTexture.active = rt;
        var t = new Texture2D(src.width, src.height, TextureFormat.RGBA32, false);
        t.ReadPixels(new Rect(0, 0, src.width, src.height), 0, 0); t.Apply();
        RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt);
        return t;
    }

    static Color[] Frame(Texture2D sheet, Rect r) => sheet.GetPixels((int)r.x, (int)r.y, W, H);

    static bool Skin(Color c) => c.a > 0.5f && c.r > 0.55f && c.r - c.b > 0.25f && c.g > 0.3f;
    static bool Shirt(Color c) => c.a > 0.5f && !Skin(c) && Mathf.Max(c.r, c.g, c.b) < 0.5f;   // dark mesh, bralette, outline

    // Torso window (frame-local, bottom-up): from the crop-top hem up to the collarbone, between the shoulders.
    public static RectInt TorsoWindow = new(94, 88, 66, 35);

    // Find the offset that best aligns frame k's belly/necklace area with frame 0.
    static Vector2Int Align(Color[] f0, Color[] fk)
    {
        var win = new RectInt(100, 85, 60, 70);
        Vector2Int best = default; float bestErr = float.MaxValue;
        for (int dy = -8; dy <= 8; dy++)
        for (int dx = -10; dx <= 10; dx++)
        {
            float err = 0; int n = 0;
            for (int y = win.yMin; y < win.yMax; y++)
            for (int x = win.xMin; x < win.xMax; x++)
            {
                var a = f0[y * W + x];
                int kx = x + dx, ky = y + dy;
                if (kx < 0 || ky < 0 || kx >= W || ky >= H) continue;
                var b = fk[ky * W + kx];
                if (a.a < 0.5f || b.a < 0.5f) { err += 0.5f; n++; continue; }
                // Compare skin/non-skin layout (robust to the shirt itself differing).
                err += (Skin(a) == Skin(b) ? 0 : 1) + Mathf.Abs(a.grayscale - b.grayscale) * 0.3f; n++;
            }
            err /= Mathf.Max(1, n);
            if (err < bestErr) { bestErr = err; best = new Vector2Int(dx, dy); }
        }
        return best;
    }

    // Returns frame k with frame 0's shirt pixels painted over its own shirt pixels inside the torso window.
    static Color[] Patch(Color[] f0, Color[] fk, Vector2Int off)
    {
        var o = (Color[])fk.Clone();
        var win = TorsoWindow;
        for (int y = win.yMin; y < win.yMax; y++)
        for (int x = win.xMin; x < win.xMax; x++)
        {
            int kx = x + off.x, ky = y + off.y;
            if (kx < 0 || ky < 0 || kx >= W || ky >= H) continue;
            var src = f0[y * W + x];
            var dst = fk[ky * W + kx];
            // Wherever this frame draws shirt, take frame 0's pixel (mesh plus the skin showing through it).
            if (Shirt(dst) && src.a > 0.5f) o[ky * W + kx] = src;
        }
        return o;
    }

    // Writes the repaired wink frame (Idle_04) to its own sprite and rewires Felipe_Idle.anim to
    // 0, 0, 2, 3, 4-fixed, 4-fixed at 6 fps: frame 1 (long sleeves) is dropped, the loop stays 1 second.
    public static string Build()
    {
        var sheet = ReadSheet();
        var spr = AssetDatabase.LoadAllAssetsAtPath(SheetPath).OfType<Sprite>().Where(s => s.name.StartsWith("Idle_")).ToDictionary(s => s.name);
        var f0 = Frame(sheet, spr["Idle_00"].rect);
        var f4 = Frame(sheet, spr["Idle_04"].rect);
        var fixedPx = Patch(f0, f4, Align(f0, f4));

        var tex = new Texture2D(W, H, TextureFormat.RGBA32, false);
        tex.SetPixels(fixedPx); tex.Apply();
        File.WriteAllBytes(OutPath, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(OutPath);

        // Match the original sheet's import settings and Idle_04's pivot.
        var srcImp = (TextureImporter)AssetImporter.GetAtPath(SheetPath);
        var imp = (TextureImporter)AssetImporter.GetAtPath(OutPath);
        var s4 = spr["Idle_04"];
        imp.textureType = TextureImporterType.Sprite;
        imp.spriteImportMode = SpriteImportMode.Single;
        imp.spritePixelsPerUnit = srcImp.spritePixelsPerUnit;
        imp.filterMode = srcImp.filterMode;
        imp.textureCompression = srcImp.textureCompression;
        imp.mipmapEnabled = false;
        imp.alphaIsTransparency = true;
        var settings = new TextureImporterSettings();
        imp.ReadTextureSettings(settings);
        settings.spriteAlignment = (int)SpriteAlignment.Custom;
        settings.spritePivot = new Vector2(s4.pivot.x / s4.rect.width, s4.pivot.y / s4.rect.height);
        imp.SetTextureSettings(settings);
        imp.SaveAndReimport();
        var fixedSprite = AssetDatabase.LoadAssetAtPath<Sprite>(OutPath);

        const string clipPath = "Assets/Animations/Felipe/Felipe_Idle.anim";
        var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(clipPath);
        var binding = AnimationUtility.GetObjectReferenceCurveBindings(clip).First(b => b.propertyName == "m_Sprite");
        Sprite[] seq = { spr["Idle_00"], spr["Idle_00"], spr["Idle_02"], spr["Idle_03"], fixedSprite, fixedSprite };
        var keys = seq.Select((sp, i) => new ObjectReferenceKeyframe { time = i / 6f, value = sp }).ToArray();
        AnimationUtility.SetObjectReferenceCurve(clip, binding, keys);
        EditorUtility.SetDirty(clip);
        AssetDatabase.SaveAssets();
        return $"pivot {settings.spritePivot}, ppu {imp.spritePixelsPerUnit}, idle = " + string.Join(",", seq.Select(x => x.name));
    }

    // Close-up of the torso: F0 | F1 original | F1 patched | F4 original | F4 patched.
    public static string Closeup(string outPng)
    {
        var sheet = ReadSheet();
        var spr = AssetDatabase.LoadAllAssetsAtPath(SheetPath).OfType<Sprite>().Where(s => s.name.StartsWith("Idle_")).OrderBy(s => s.name).ToList();
        var f = spr.Select(s => Frame(sheet, s.rect)).ToList();
        var list = new List<Color[]> { f[0], f[1], Patch(f[0], f[1], Align(f[0], f[1])), f[4], Patch(f[0], f[4], Align(f[0], f[4])) };
        int sc = 5, cx = 78, cw = 100, cy = 70, ch = 90, gap = 8;
        var o = new Texture2D((cw * sc + gap) * list.Count, ch * sc);
        var bg = new Color(0.55f, 0.75f, 0.55f);
        for (int x = 0; x < o.width; x++) for (int y = 0; y < o.height; y++) o.SetPixel(x, y, Color.white);
        for (int i = 0; i < list.Count; i++)
            for (int y = 0; y < ch * sc; y++)
            for (int x = 0; x < cw * sc; x++)
            {
                var c = list[i][(cy + y / sc) * W + cx + x / sc];
                o.SetPixel(i * (cw * sc + gap) + x, y, Color.Lerp(bg, c, c.a));
            }
        File.WriteAllBytes(outPng, o.EncodeToPNG());
        return "ok";
    }

    // Preview: patched frames on the top row, originals below, enlarged.
    public static string Preview(string outPng)
    {
        var sheet = ReadSheet();
        var rects = AssetDatabase.LoadAllAssetsAtPath(SheetPath).OfType<Sprite>().Where(s => s.name.StartsWith("Idle_")).OrderBy(s => s.name).ToList();
        var frames = rects.Select(s => Frame(sheet, s.rect)).ToList();
        var log = new System.Text.StringBuilder();
        int sc = 3, cx = 70, cw = 120, cy = 50, ch = 120;
        var o = new Texture2D(cw * sc * frames.Count, ch * sc * 2);
        var bg = new Color(0.55f, 0.75f, 0.55f);
        for (int i = 0; i < frames.Count; i++)
        {
            var off = Align(frames[0], frames[i]);
            var patched = i is 1 or 4 ? Patch(frames[0], frames[i], off) : frames[i];
            log.Append($"Idle_0{i} offset {off}; ");
            for (int row = 0; row < 2; row++)
            {
                var f = row == 1 ? frames[i] : patched;   // bottom row = original
                for (int y = 0; y < ch * sc; y++)
                for (int x = 0; x < cw * sc; x++)
                {
                    var c = f[(cy + y / sc) * W + cx + x / sc];
                    o.SetPixel(i * cw * sc + x, row * ch * sc + y, Color.Lerp(bg, c, c.a));
                }
            }
        }
        File.WriteAllBytes(outPng, o.EncodeToPNG());
        return log.ToString();
    }
}

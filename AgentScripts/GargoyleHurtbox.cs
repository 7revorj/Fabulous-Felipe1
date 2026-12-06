using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

// Gives the gargoyles a hurtbox that matches their body instead of the small circle at their feet.
// Projectiles and attacks travel on the ground plane, but the gargoyle's art is big: a kiss could visibly fly through
// his chest or wings and still miss the feet circle. The hurtbox is a horizontal capsule on the ground plane, as wide as
// his body and deep enough to cover what reads as "him" on screen. It sits on the "Hurtbox" layer, which collides with
// nothing, so it only answers hit queries and never pushes anyone around.
// Re-runnable: GargoyleHurtbox.All()
public static class GargoyleHurtbox
{
    const string SheetPath = "Assets/Sprites/Gargoyle/Gargoyle_Sheet.png";
    const string LayerName = "Hurtbox";
    const int LayerIndex = 8;

    // Opaque bounds of a sprite frame, in sprite-local units relative to its pivot (art facing right).
    public static Rect Opaque(string spriteName)
    {
        var sprite = AssetDatabase.LoadAllAssetsAtPath(SheetPath).OfType<Sprite>().First(s => s.name == spriteName);
        var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        tex.LoadImage(File.ReadAllBytes(SheetPath));
        var r = sprite.rect;
        int x0 = int.MaxValue, x1 = int.MinValue, y0 = int.MaxValue, y1 = int.MinValue;
        for (int y = (int)r.y; y < (int)r.yMax; y++)
        for (int x = (int)r.x; x < (int)r.xMax; x++)
        {
            if (tex.GetPixel(x, y).a < 0.5f) continue;
            x0 = Mathf.Min(x0, x); x1 = Mathf.Max(x1, x); y0 = Mathf.Min(y0, y); y1 = Mathf.Max(y1, y);
        }
        Object.DestroyImmediate(tex);
        float ppu = sprite.pixelsPerUnit;
        var p = sprite.pivot + r.position;
        return Rect.MinMaxRect((x0 - p.x) / ppu, (y0 - p.y) / ppu, (x1 + 1 - p.x) / ppu, (y1 + 1 - p.y) / ppu);
    }

    public static string Measure()
    {
        var a = Opaque("Gargoyle_Idle_0");
        var b = Opaque("Gargoyle_Attack_3");
        return $"idle {a}  attack {b}";
    }

    static void EnsureLayer()
    {
        var tm = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
        var layers = tm.FindProperty("layers");
        var el = layers.GetArrayElementAtIndex(LayerIndex);
        if (el.stringValue != LayerName)
        {
            if (!string.IsNullOrEmpty(el.stringValue)) throw new System.Exception($"layer {LayerIndex} is already '{el.stringValue}'");
            el.stringValue = LayerName;
            tm.ApplyModifiedPropertiesWithoutUndo();
        }
        // Collide with nothing: only queries (casts/overlaps, which ignore this matrix) see it.
        for (int i = 0; i < 32; i++) Physics2D.IgnoreLayerCollision(LayerIndex, i, true);
        AssetDatabase.SaveAssets();
    }

    // widthFraction: share of the body's width (wings included) that counts as solid; depthBack/depthFront: how far the
    // hurtbox reaches behind (up the screen) and in front of (down the screen) his feet line, in world units.
    static string Apply(string prefabPath, float widthFraction, float depthBack, float depthFront)
    {
        var root = PrefabUtility.LoadPrefabContents(prefabPath);
        try
        {
            var visual = root.transform.Find("Visual");
            float scale = Mathf.Abs(visual.localScale.x);
            var body = Opaque("Gargoyle_Idle_0");
            // Symmetric about the pivot, so it stays right when the sprite flips.
            float half = Mathf.Min(-body.xMin, body.xMax) * scale;
            float width = Mathf.Max(half * 2f, (body.width * scale) * widthFraction);

            var hb = root.transform.Find("Hurtbox");
            if (hb == null)
            {
                hb = new GameObject("Hurtbox").transform;
                hb.SetParent(root.transform, false);
            }
            hb.gameObject.layer = LayerIndex;
            hb.localPosition = Vector3.zero;
            var cap = hb.GetComponent<CapsuleCollider2D>();
            if (cap == null) cap = hb.gameObject.AddComponent<CapsuleCollider2D>();
            cap.direction = CapsuleDirection2D.Horizontal;
            cap.isTrigger = false;   // hit queries skip triggers
            float depth = depthBack + depthFront;
            cap.size = new Vector2(Mathf.Max(width, depth), depth);
            cap.offset = new Vector2(0f, (depthBack - depthFront) * 0.5f);
            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            return $"{Path.GetFileNameWithoutExtension(prefabPath)}: size {cap.size} offset {cap.offset} (body {body.width * scale:0.00} x {body.height * scale:0.00})";
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    public static string All()
    {
        EnsureLayer();
        var a = Apply("Assets/Prefabs/Gargoyle/Gargoyle.prefab", 0.7f, 0.95f, 0.6f);
        var b = Apply("Assets/Prefabs/Gargoyle/GargoyleBoss.prefab", 0.7f, 1.6f, 0.75f);
        return a + " | " + b;
    }
}

using System.IO;
using System.Linq;
using Ghastly;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Felipe's blown kiss (left click): a floating heart projectile at mid range.
//  - Assets/Sprites/Kiss/Heart.png: pixel-art heart in the pink of the hearts on Felipe's sheet
//  - Assets/Prefabs/Kiss/KissPop.prefab: little hearts bursting outward where a kiss lands or fades
//  - Assets/Prefabs/Kiss/Kiss.prefab: the projectile (hits along the ground; the heart floats at hand height)
//  - Player.prefab: MeleeAttacker special 0 = Blow Kiss, playing the "Kiss" animator state (HookFelipe.Controller)
// Re-runnable: FelipeKiss.All()
public static class FelipeKiss
{
    const string SpriteDir = "Assets/Sprites/Kiss", PrefabDir = "Assets/Prefabs/Kiss";
    const string HeartPath = SpriteDir + "/Heart.png", KissPath = PrefabDir + "/Kiss.prefab", PopPath = PrefabDir + "/KissPop.prefab";
    const string PlayerPath = "Assets/Prefabs/Player.prefab";
    const float HandHeight = 0.6f;   // where the heart floats above the ground, matching Felipe's hand in the blow pose

    public static string All()
    {
        Directory.CreateDirectory(SpriteDir); Directory.CreateDirectory(PrefabDir);
        var heart = HeartSprite();
        var unlit = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(AssetDatabase.FindAssets("Sprite-Unlit-Default t:Material").First()));
        var pop = Pop(heart, unlit);
        var kiss = Kiss(heart, unlit, pop);
        Player(kiss);
        AssetDatabase.SaveAssets();
        return $"{AssetDatabase.GetAssetPath(kiss)}; Player special = Blow Kiss";
    }

    // 15x13 heart: dark outline, hot pink body, shaded lower right, highlight upper left.
    static Sprite HeartSprite()
    {
        const int W = 15, H = 13;
        bool In(int x, int y)
        {
            float fx = (x + 0.5f - W / 2f) / (W / 2f) * 1.25f, fy = (y + 0.5f - H * 0.55f) / (H / 2f) * 1.3f;
            float a = fx * fx + fy * fy - 1f;
            return a * a * a - fx * fx * fy * fy * fy <= 0f;
        }
        var px = new Color32[W * H];
        Color32 outline = new(110, 20, 60, 255), body = new(238, 70, 140, 255), shade = new(190, 38, 108, 255), hi = new(255, 196, 220, 255);
        for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
        {
            if (!In(x, y)) continue;
            bool edge = !In(x - 1, y) || !In(x + 1, y) || !In(x, y - 1) || !In(x, y + 1);
            Color32 c = edge ? outline : body;
            if (!edge && (x - W / 2) - (y - H / 2) > 3) c = shade;                 // y is bottom-up: lower right
            if (!edge && ((x == 3 && y == 9) || (x == 4 && y == 10) || (x == 3 && y == 8))) c = hi;
            px[y * W + x] = c;
        }
        var t = new Texture2D(W, H, TextureFormat.RGBA32, false); t.SetPixels32(px);
        File.WriteAllBytes(HeartPath, t.EncodeToPNG()); Object.DestroyImmediate(t);
        AssetDatabase.ImportAsset(HeartPath, ImportAssetOptions.ForceSynchronousImport);
        var imp = (TextureImporter)AssetImporter.GetAtPath(HeartPath);
        imp.textureType = TextureImporterType.Sprite; imp.spriteImportMode = SpriteImportMode.Single;
        imp.spritePixelsPerUnit = 40;   // ~0.38 units across
        imp.filterMode = FilterMode.Point; imp.mipmapEnabled = false; imp.alphaIsTransparency = true;
        imp.textureCompression = TextureImporterCompression.Uncompressed;
        imp.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Sprite>(HeartPath);
    }

    static GameObject Pop(Sprite heart, Material unlit)
    {
        var root = new GameObject("KissPop");
        try
        {
            var offsets = new[] { new Vector2(-0.14f, 0.08f), new Vector2(0.14f, 0.1f), new Vector2(-0.08f, -0.1f), new Vector2(0.1f, -0.08f), new Vector2(0f, 0.16f) };
            foreach (var o in offsets)
            {
                var r = new GameObject("Heart").AddComponent<SpriteRenderer>();
                r.transform.SetParent(root.transform, false);
                r.transform.localPosition = o; r.transform.localScale = Vector3.one * 0.45f;
                r.sprite = heart; r.sharedMaterial = unlit; r.sortingOrder = 32000;
            }
            var fade = root.AddComponent<FadeOut>();
            Set(fade, so => { so.FindProperty("lifetime").floatValue = 0.35f; so.FindProperty("growTo").floatValue = 2.4f; });
            return PrefabUtility.SaveAsPrefabAsset(root, PopPath);
        }
        finally { Object.DestroyImmediate(root); }
    }

    static GameObject Kiss(Sprite heart, Material unlit, GameObject pop)
    {
        var root = new GameObject("Kiss");
        try
        {
            root.AddComponent<SortingGroup>(); root.AddComponent<YSort>();   // sorts with the characters it flies past

            var shadow = new GameObject("Shadow").AddComponent<SpriteRenderer>();
            shadow.transform.SetParent(root.transform, false);
            shadow.transform.localScale = new Vector3(0.22f, 0.08f, 1f);
            shadow.sprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Sprites/Placeholder/Circle.png");
            shadow.color = new Color(0f, 0f, 0f, 0.3f); shadow.sortingOrder = -1;

            var h = new GameObject("Heart").AddComponent<SpriteRenderer>();
            h.transform.SetParent(root.transform, false);
            h.transform.localPosition = new Vector3(0f, HandHeight, 0f);
            h.sprite = heart; h.sharedMaterial = unlit;   // glows in the dark street
            h.gameObject.AddComponent<Wobble>();

            var light = new GameObject("Glow").AddComponent<Light2D>();
            light.transform.SetParent(h.transform, false);
            light.lightType = Light2D.LightType.Point; light.color = new Color(1f, 0.35f, 0.65f);
            light.intensity = 0.7f; light.pointLightInnerRadius = 0.05f; light.pointLightOuterRadius = 0.9f; light.falloffIntensity = 0.7f;
            light.targetSortingLayers = SortingLayer.layers.Select(l => l.id).ToArray();

            var p = root.AddComponent<Projectile>();
            Set(p, so =>
            {
                so.FindProperty("radius").floatValue = 0.2f;
                so.FindProperty("visual").objectReferenceValue = null;   // a heart stays upright
                so.FindProperty("hitStop").floatValue = 0.04f;
                so.FindProperty("endEffect").objectReferenceValue = pop;
                so.FindProperty("effectAnchor").objectReferenceValue = h.transform;
            });
            return PrefabUtility.SaveAsPrefabAsset(root, KissPath);
        }
        finally { Object.DestroyImmediate(root); }
    }

    static void Player(GameObject kiss)
    {
        var root = PrefabUtility.LoadPrefabContents(PlayerPath);
        try
        {
            Set(root.GetComponent<MeleeAttacker>(), so =>
            {
                var list = so.FindProperty("specials");
                if (list.arraySize < 1) list.arraySize = 1;
                var a = list.GetArrayElementAtIndex(0);   // PlayerController.KissSpecial
                a.FindPropertyRelative("name").stringValue = "Blow Kiss";
                a.FindPropertyRelative("damage").intValue = 9;
                a.FindPropertyRelative("knockback").floatValue = 4f;
                a.FindPropertyRelative("hitStun").floatValue = 0.3f;
                // Clip timing (HookFelipe.KissClip, 0.5s): the kiss leaves at 0.17 of 0.5 -> startup 0.16 of 0.46.
                a.FindPropertyRelative("startup").floatValue = 0.16f;
                a.FindPropertyRelative("active").floatValue = 0.04f;
                a.FindPropertyRelative("recovery").floatValue = 0.26f;
                a.FindPropertyRelative("range").floatValue = 0f;
                a.FindPropertyRelative("radius").floatValue = 0f;
                a.FindPropertyRelative("boxSize").vector2Value = Vector2.zero;
                a.FindPropertyRelative("lunge").floatValue = 0f;
                a.FindPropertyRelative("lungeAtStart").boolValue = false;
                a.FindPropertyRelative("hitStop").floatValue = 0f;
                a.FindPropertyRelative("projectile").objectReferenceValue = kiss.GetComponent<Projectile>();
                a.FindPropertyRelative("projectileSpeed").floatValue = 8f;
                a.FindPropertyRelative("projectileRange").floatValue = 5.5f;   // mid range: about a third of the screen
                a.FindPropertyRelative("muzzleOffset").vector2Value = new Vector2(0.45f, 0f);
                a.FindPropertyRelative("animTrigger").stringValue = "Kiss";
            });
            PrefabUtility.SaveAsPrefabAsset(root, PlayerPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    static void Set(Object t, System.Action<SerializedObject> edit) { var so = new SerializedObject(t); edit(so); so.ApplyModifiedPropertiesWithoutUndo(); }
}

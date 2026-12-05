using System.IO;
using System.Linq;
using Ghastly;
using UnityEditor;
using UnityEngine;

// Felipe's bubble gum (right click): he rapidly blows a gum bubble that pops in his face for area damage.
//  - Assets/Sprites/Bubble/Bubble.png, GumBlob.png, PopRing.png
//  - Assets/Prefabs/Bubble/Bubble.prefab: the bubble on his lips (Inflate), held through the attack's startup
//  - Assets/Prefabs/Bubble/BubblePop.prefab: gum splatter and ring where it bursts
//  - Player.prefab: MeleeAttacker special 1 = Bubble Gum, playing the "Bubble" animator state (HookFelipe.Controller)
// Run HookFelipe.Controller first (the clip timing below matches its Bubble clip). Re-runnable: FelipeBubble.All()
public static class FelipeBubble
{
    const string SpriteDir = "Assets/Sprites/Bubble", PrefabDir = "Assets/Prefabs/Bubble";
    const string PlayerPath = "Assets/Prefabs/Player.prefab";
    // Attack timing: the bubble swells over the startup and pops when the hit comes out (clip: pop at 0.3 of 0.6).
    const float Startup = 0.3f, Active = 0.06f, Recovery = 0.25f;
    static readonly Vector2 Lips = new(0.17f, 0.66f);   // Felipe's mouth in the pouting frames, from the Player root

    static readonly Color32 Outline = new(150, 30, 96, 255), Body = new(255, 128, 196, 230), Shade = new(226, 88, 162, 230), Shine = new(255, 238, 246, 255);

    public static string All()
    {
        Directory.CreateDirectory(SpriteDir); Directory.CreateDirectory(PrefabDir);
        var unlit = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(AssetDatabase.FindAssets("Sprite-Unlit-Default t:Material").First()));
        var bubble = Disc("Bubble", 30, 52, true);
        var blob = Disc("GumBlob", 7, 52, false);
        var ring = Ring("PopRing", 32, 40);
        var windup = BubblePrefab(bubble, unlit);
        var pop = PopPrefab(blob, ring, unlit);
        Player(windup, pop);
        AssetDatabase.SaveAssets();
        return "Bubble Gum set as Player special 1";
    }

    // A round gum bubble (or a blob of gum): outline, translucent pink, shaded lower right, shine upper left.
    static Sprite Disc(string name, int n, float ppu, bool shine)
    {
        var px = new Color32[n * n];
        float c = n / 2f, r = n / 2f - 0.5f;
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
        {
            float dx = x + 0.5f - c, dy = y + 0.5f - c, d = Mathf.Sqrt(dx * dx + dy * dy);
            if (d > r) continue;
            Color32 col = d > r - 1.2f ? Outline : (dx - dy) / r > 0.55f ? Shade : Body;
            if (shine)
            {
                float sx = dx + r * 0.42f, sy = dy - r * 0.42f;   // y is bottom-up: upper left
                if (sx * sx + sy * sy < r * r * 0.03f) col = Shine;
                else if (Mathf.Abs(d - r * 0.72f) < 0.7f && dx < -r * 0.2f && dy > r * 0.2f) col = Shine;   // rim glint
            }
            px[y * n + x] = col;
        }
        return Save(name, px, n, n, ppu);
    }

    static Sprite Ring(string name, int n, float ppu)
    {
        var px = new Color32[n * n];
        float c = n / 2f, r = n / 2f - 0.5f;
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
        {
            float d = new Vector2(x + 0.5f - c, y + 0.5f - c).magnitude;
            if (d <= r && d > r - 2f) px[y * n + x] = new Color32(255, 200, 230, 255);
        }
        return Save(name, px, n, n, ppu);
    }

    static Sprite Save(string name, Color32[] px, int w, int h, float ppu)
    {
        string path = $"{SpriteDir}/{name}.png";
        var t = new Texture2D(w, h, TextureFormat.RGBA32, false); t.SetPixels32(px);
        File.WriteAllBytes(path, t.EncodeToPNG()); Object.DestroyImmediate(t);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        imp.textureType = TextureImporterType.Sprite; imp.spriteImportMode = SpriteImportMode.Single;
        imp.spritePixelsPerUnit = ppu;
        imp.filterMode = FilterMode.Point; imp.mipmapEnabled = false; imp.alphaIsTransparency = true;
        imp.textureCompression = TextureImporterCompression.Uncompressed;
        imp.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    static GameObject BubblePrefab(Sprite bubble, Material unlit)
    {
        var go = new GameObject("Bubble");
        try
        {
            var r = go.AddComponent<SpriteRenderer>();
            r.sprite = bubble; r.sharedMaterial = unlit; r.sortingOrder = 10;   // in front of Felipe within his sorting group
            var inflate = go.AddComponent<Inflate>();
            var so = new SerializedObject(inflate); so.FindProperty("duration").floatValue = Startup; so.ApplyModifiedPropertiesWithoutUndo();
            return PrefabUtility.SaveAsPrefabAsset(go, $"{PrefabDir}/Bubble.prefab");
        }
        finally { Object.DestroyImmediate(go); }
    }

    static GameObject PopPrefab(Sprite blob, Sprite ring, Material unlit)
    {
        var root = new GameObject("BubblePop");
        try
        {
            var rr = new GameObject("Ring").AddComponent<SpriteRenderer>();
            rr.transform.SetParent(root.transform, false);
            rr.transform.localScale = Vector3.one * 0.8f;
            rr.sprite = ring; rr.sharedMaterial = unlit; rr.sortingOrder = 32000; rr.color = new Color(1f, 1f, 1f, 0.9f);
            for (int i = 0; i < 9; i++)
            {
                float a = i / 9f * Mathf.PI * 2f + 0.3f;
                var b = new GameObject("Gum").AddComponent<SpriteRenderer>();
                b.transform.SetParent(root.transform, false);
                b.transform.localPosition = new Vector2(Mathf.Cos(a), Mathf.Sin(a) * 0.8f) * (0.14f + 0.04f * (i % 3));
                b.transform.localScale = Vector3.one * (0.8f + 0.25f * (i % 2));
                b.sprite = blob; b.sharedMaterial = unlit; b.sortingOrder = 32001;
            }
            var fade = root.AddComponent<FadeOut>();
            var so = new SerializedObject(fade);
            so.FindProperty("lifetime").floatValue = 0.3f; so.FindProperty("growTo").floatValue = 3.2f;
            so.ApplyModifiedPropertiesWithoutUndo();
            return PrefabUtility.SaveAsPrefabAsset(root, $"{PrefabDir}/BubblePop.prefab");
        }
        finally { Object.DestroyImmediate(root); }
    }

    static void Player(GameObject windup, GameObject pop)
    {
        var root = PrefabUtility.LoadPrefabContents(PlayerPath);
        try
        {
            var so = new SerializedObject(root.GetComponent<MeleeAttacker>());
            var list = so.FindProperty("specials");
            if (list.arraySize < 2) list.arraySize = 2;
            var a = list.GetArrayElementAtIndex(1);   // PlayerController.BubbleSpecial
            a.FindPropertyRelative("name").stringValue = "Bubble Gum";
            a.FindPropertyRelative("damage").intValue = 14;
            a.FindPropertyRelative("knockback").floatValue = 7f;
            a.FindPropertyRelative("hitStun").floatValue = 0.4f;
            a.FindPropertyRelative("startup").floatValue = Startup;
            a.FindPropertyRelative("active").floatValue = Active;
            a.FindPropertyRelative("recovery").floatValue = Recovery;
            a.FindPropertyRelative("range").floatValue = 0.75f;    // the burst, centred just in front of him
            a.FindPropertyRelative("radius").floatValue = 0.95f;   // hits everyone close around the front
            a.FindPropertyRelative("boxSize").vector2Value = Vector2.zero;
            a.FindPropertyRelative("lunge").floatValue = 0f;
            a.FindPropertyRelative("lungeAtStart").boolValue = false;
            a.FindPropertyRelative("hitStop").floatValue = 0.06f;
            a.FindPropertyRelative("projectile").objectReferenceValue = null;
            a.FindPropertyRelative("animTrigger").stringValue = "Bubble";
            a.FindPropertyRelative("windupEffect").objectReferenceValue = windup;
            a.FindPropertyRelative("effectOffset").vector2Value = Lips;
            a.FindPropertyRelative("activeEffect").objectReferenceValue = pop;
            a.FindPropertyRelative("hideSlash").boolValue = true;
            so.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(root, PlayerPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }
}

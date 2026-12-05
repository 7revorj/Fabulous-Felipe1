using System.Collections.Generic;
using System.IO;
using System.Linq;
using Ghastly;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

// Final boss setup for Brawler.unity:
//  Split()  cuts the gargoyle statue off the roof of Assets/Sprites/Stage/Building.png into its own layered sprites
//           (stone, awakened flesh, glowing cracks, white flash), and repairs the roof crest behind it.
//  Boss()   builds Assets/Prefabs/Gargoyle/GargoyleBoss.prefab, a bigger, armoured variant of Gargoyle.prefab.
//  Scene()  places the statue on the building, adds BossIntro, sets WaveManager's boss, takes the Gargoyle out of the waves.
// Run All(). If StreetStage.BuildAssets/BuildScene are re-run they restore the statue to the building art and remove
// the statue object: run All() again afterwards.
public static class GargoyleStatue
{
    const string BuildingPath = "Assets/Sprites/Stage/Building.png";
    const string Backup = "SpriteBackups/Building_WithStatue.png";
    const string Dir = "Assets/Sprites/Stage";
    const string BossPath = "Assets/Prefabs/Gargoyle/GargoyleBoss.prefab";
    const string GargoylePath = "Assets/Prefabs/Gargoyle/Gargoyle.prefab";
    const float PPU = 140f;

    static int W, H;
    static Color32[] px;   // top-down rows
    static Color32 P(int x, int y) => px[y * W + x];

    static Color32[] LoadTopDown(byte[] png)
    {
        var t = new Texture2D(2, 2, TextureFormat.RGBA32, false); t.LoadImage(png);
        W = t.width; H = t.height;
        var b = t.GetPixels32(); var o = new Color32[b.Length];
        for (int y = 0; y < H; y++) System.Array.Copy(b, (H - 1 - y) * W, o, y * W, W);
        Object.DestroyImmediate(t);
        return o;
    }

    static byte[] EncodeTopDown(Color32[] td, int w, int h)
    {
        var b = new Color32[td.Length];
        for (int y = 0; y < h; y++) System.Array.Copy(td, y * w, b, (h - 1 - y) * w, w);
        var t = new Texture2D(w, h, TextureFormat.RGBA32, false); t.SetPixels32(b);
        var png = t.EncodeToPNG(); Object.DestroyImmediate(t);
        return png;
    }

    // Top of the roof crest in a column: the first opaque row after the last see-through row above it.
    static int CrestTop(int x) { int last = -1; for (int y = 0; y < 215; y++) if (P(x, y).a == 0) last = y; return last + 1; }

    // Statue geometry (Building.png pixels, top-down). The body merges with the crest over MergeX0..MergeX1,
    // and the claws hang over the crest's front over ClawX0..ClawX1 down to ClawBottom.
    const int MergeX0 = 548, MergeX1 = 662, ClawX0 = 550, ClawX1 = 632, ClawBottom = 190;

    public class Layout { public int x0, y0, x1, y1; public Vector2 eyeL, eyeR; }   // eyes: sprite-local units from the pivot

    public static Layout Split()
    {
        // Always cut from the art with the statue still on it.
        var cur = File.ReadAllBytes(BuildingPath);
        px = LoadTopDown(cur);
        if (P(600, 100).a > 0) { Directory.CreateDirectory(Path.GetDirectoryName(Backup)); File.WriteAllBytes(Backup, cur); }
        else px = LoadTopDown(File.ReadAllBytes(Backup));

        int crestL = CrestTop(MergeX0 - 3), crestR = CrestTop(MergeX1 + 3);
        int CutLine(int x) => Mathf.RoundToInt(Mathf.Lerp(crestL, crestR, (x - MergeX0) / (float)(MergeX1 - MergeX0)));
        int Cut(int x)
        {
            if (x >= ClawX0 && x <= ClawX1) return ClawBottom;
            if (x >= MergeX0 && x <= MergeX1) return CutLine(x);
            return Mathf.Min(CrestTop(x), 205);
        }

        // Flood fill the statue from its body and wings, above the cut line.
        var mask = new bool[W * H];
        var st = new Stack<int>();
        foreach (var (sx, sy) in new[] { (600, 100), (490, 120), (720, 120), (565, 60) })
            if (P(sx, sy).a > 0) { mask[sy * W + sx] = true; st.Push(sy * W + sx); }
        while (st.Count > 0)
        {
            int i = st.Pop(), x = i % W, y = i / W;
            for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++)
            {
                int nx = x + dx, ny = y + dy;
                if (nx < 440 || nx > 800 || ny < 0 || ny >= Cut(nx)) continue;
                int j = ny * W + nx;
                if (!mask[j] && px[j].a > 0) { mask[j] = true; st.Push(j); }
            }
        }

        var L = new Layout { x0 = W, y0 = H, x1 = -1, y1 = -1 };
        for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
            if (mask[y * W + x]) { L.x0 = Mathf.Min(L.x0, x); L.x1 = Mathf.Max(L.x1, x); L.y0 = Mathf.Min(L.y0, y); L.y1 = Mathf.Max(L.y1, y); }
        int w = L.x1 - L.x0 + 1, h = L.y1 - L.y0 + 1;
        float pivotX = L.x0 + w * 0.5f, pivotY = L.y1 + 1;   // bottom centre
        bool In(int x, int y) => x >= 0 && y >= 0 && x < W && y < H && mask[y * W + x];

        // Eyes: the glowing red pixels in the head.
        var eyes = new List<Vector2>();
        for (int y = L.y0; y < L.y0 + 110 && y < H; y++) for (int x = L.x0; x <= L.x1; x++)
        {
            if (!In(x, y)) continue; var c = P(x, y);
            if (c.r > 150 && c.r > c.g * 2.2f && c.r > c.b * 2f) eyes.Add(new Vector2(x, y));
        }
        float midX = eyes.Count > 0 ? eyes.Average(e => e.x) : pivotX;
        Vector2 Centroid(IEnumerable<Vector2> e, Vector2 fallback) => e.Any() ? new Vector2(e.Average(p => p.x), e.Average(p => p.y)) : fallback;
        var eL = Centroid(eyes.Where(e => e.x < midX && e.y < 90), new Vector2(558, 67));
        var eR = Centroid(eyes.Where(e => e.x >= midX && e.y < 90), new Vector2(583, 68));
        Vector2 Local(Vector2 p) => new((p.x + 0.5f - pivotX) / PPU, (pivotY - p.y - 0.5f) / PPU);
        L.eyeL = Local(eL); L.eyeR = Local(eR);

        // ---- Layers ----
        var stone = new Color32[w * h]; var awake = new Color32[w * h]; var flash = new Color32[w * h]; var cracks = new Color32[w * h];
        Color dark = new Color32(48, 10, 16, 255), mid = new Color32(142, 40, 36, 255), light = new Color32(222, 112, 88, 255);
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
        {
            int sx = x + L.x0, sy = y + L.y0; if (!In(sx, sy)) continue;
            var c = P(sx, sy); int o = y * w + x;
            stone[o] = c;
            flash[o] = new Color32(255, 255, 255, 255);
            Color cf = c;
            float lum = cf.r * 0.3f + cf.g * 0.59f + cf.b * 0.11f;
            Color a;
            if (c.r > 150 && c.r > c.g * 2.2f) a = new Color(1f, 0.35f, 0.15f);                 // eyes, mouth: hotter
            else if (Mathf.Max(cf.r, Mathf.Max(cf.g, cf.b)) < 0.12f) a = cf;                     // outline stays
            else
            {
                float t = Mathf.Clamp01((lum - 0.1f) / 0.6f);
                a = t < 0.5f ? Color.Lerp(dark, mid, t * 2f) : Color.Lerp(mid, light, (t - 0.5f) * 2f);
            }
            a.a = 1f; awake[o] = a;
        }

        // Fiery fissures: branching random walks across the body, kept off the outline.
        bool Deep(int x, int y) { for (int dy = -2; dy <= 2; dy++) for (int dx = -2; dx <= 2; dx++) if (!In(x + dx, y + dy)) return false; return true; }
        var rng = new System.Random(1033);
        void Plot(int sx, int sy, Color32 c, bool over)
        {
            int x = sx - L.x0, y = sy - L.y0; if (x < 0 || y < 0 || x >= w || y >= h || !In(sx, sy)) return;
            int o = y * w + x; if (over || cracks[o].a < c.a) cracks[o] = c;
        }
        void Walk(float x, float y, float ang, int len, int depth)
        {
            for (int s = 0; s < len; s++)
            {
                ang += (float)(rng.NextDouble() - 0.5) * 0.9f;
                x += Mathf.Cos(ang); y += Mathf.Sin(ang);
                int ix = Mathf.RoundToInt(x), iy = Mathf.RoundToInt(y);
                if (!Deep(ix, iy)) return;
                for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++) if (dx != 0 || dy != 0) Plot(ix + dx, iy + dy, new Color32(214, 54, 14, 150), false);
                Plot(ix, iy, new Color32(255, 196, 110, 255), true);
                if (depth < 2 && rng.NextDouble() < 0.06) Walk(x, y, ang + (rng.NextDouble() < 0.5 ? 0.9f : -0.9f), len / 2, depth + 1);
            }
        }
        var starts = new List<(int, int)>();
        for (int k = 0; k < 400 && starts.Count < 14; k++)
        {
            int x = rng.Next(L.x0, L.x1 + 1), y = rng.Next(L.y0, L.y1 + 1);
            if (Deep(x, y)) starts.Add((x, y));
        }
        foreach (var (x, y) in starts) { float a0 = (float)(rng.NextDouble() * Mathf.PI * 2); Walk(x, y, a0, rng.Next(18, 45), 0); Walk(x, y, a0 + Mathf.PI, rng.Next(10, 30), 0); }

        // ---- Building without the statue, crest repaired where the body covered it ----
        var bld = (Color32[])px.Clone();
        for (int i = 0; i < bld.Length; i++) if (mask[i]) bld[i] = new Color32(0, 0, 0, 0);
        for (int x = MergeX0; x <= MergeX1; x++)
        {
            int top = CutLine(x);
            int xr = x < (MergeX0 + MergeX1) / 2 ? MergeX0 - 17 + (x % 14) : MergeX1 + 1 + (x % 12);
            int rTop = CrestTop(xr);
            for (int y = top; y <= ClawBottom + 4; y++)
                if (mask[y * W + x]) bld[y * W + x] = P(xr, Mathf.Min(H - 1, rTop + (y - top)));
        }

        File.WriteAllBytes(BuildingPath, EncodeTopDown(bld, W, H));
        AssetDatabase.ImportAsset(BuildingPath, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
        var pivot = new Vector2(0.5f, 0f);
        WriteSprite($"{Dir}/GargoyleStatue_Stone.png", stone, w, h, pivot);
        WriteSprite($"{Dir}/GargoyleStatue_Awake.png", awake, w, h, pivot);
        WriteSprite($"{Dir}/GargoyleStatue_Cracks.png", cracks, w, h, pivot);
        WriteSprite($"{Dir}/GargoyleStatue_Flash.png", flash, w, h, pivot);
        return L;
    }

    static void WriteSprite(string path, Color32[] td, int w, int h, Vector2 pivot)
    {
        File.WriteAllBytes(path, EncodeTopDown(td, w, h));
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        imp.textureType = TextureImporterType.Sprite;
        imp.spriteImportMode = SpriteImportMode.Single;
        imp.spritePixelsPerUnit = PPU;
        var s = new TextureImporterSettings(); imp.ReadTextureSettings(s);
        s.spriteAlignment = (int)SpriteAlignment.Custom; s.spritePivot = pivot; s.spriteMeshType = SpriteMeshType.FullRect;
        imp.SetTextureSettings(s);
        imp.filterMode = FilterMode.Point; imp.mipmapEnabled = false;
        imp.textureCompression = TextureImporterCompression.Uncompressed; imp.alphaIsTransparency = true;
        imp.SaveAndReimport();
    }

    // ---------- Boss prefab ----------
    public static string Boss()
    {
        var garg = AssetDatabase.LoadAssetAtPath<GameObject>(GargoylePath);
        var preview = EditorSceneManager.NewPreviewScene();
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(garg, preview);
        try
        {
            inst.name = "GargoyleBoss";
            const float k = 1.5f;
            var visual = inst.transform.Find("Visual");
            visual.localScale = new Vector3(k, k, 1f);
            inst.transform.Find("HealthBar").gameObject.SetActive(false);   // the HUD shows a boss bar instead
            inst.transform.Find("Shadow").localScale = new Vector3(2.1f, 0.6f, 1f);
            inst.GetComponent<CircleCollider2D>().radius = 0.75f;
            inst.GetComponent<Rigidbody2D>().mass = 6f;
            var slash = inst.transform.Find("Slash"); if (slash) slash.localScale *= k;

            Set(inst.GetComponent<Health>(), so => { so.FindProperty("maxHealth").intValue = 450; so.FindProperty("superArmor").boolValue = true; });
            Set(inst.GetComponent<TopDownMover>(), so => so.FindProperty("moveSpeed").floatValue = 3.1f);
            Set(inst.GetComponent<EnemyBrain>(), so =>
            {
                so.FindProperty("aggroRange").floatValue = 40f;
                so.FindProperty("attackRange").floatValue = 2.0f;
                so.FindProperty("minAttackDistance").floatValue = 0.9f;
                so.FindProperty("laneTolerance").floatValue = 0.32f;
                so.FindProperty("cooldown").floatValue = 0.7f;
                so.FindProperty("corpseTime").floatValue = 2.5f;
            });
            Set(inst.GetComponent<MeleeAttacker>(), so =>
            {
                var p = so.FindProperty("combo").GetArrayElementAtIndex(0);
                p.FindPropertyRelative("name").stringValue = "Rend";
                p.FindPropertyRelative("damage").intValue = 15;
                p.FindPropertyRelative("knockback").floatValue = 10f;
                p.FindPropertyRelative("range").floatValue = 1.35f;
                p.FindPropertyRelative("radius").floatValue = 0.9f;
                p.FindPropertyRelative("boxSize").vector2Value = new Vector2(1.9f, 0.9f);
                p.FindPropertyRelative("lunge").floatValue = 5f;
                p.FindPropertyRelative("hitStop").floatValue = 0.09f;
            });
            Set(inst.GetComponent<LeapAttack>(), so =>
            {
                so.FindProperty("minRange").floatValue = 2.8f;
                so.FindProperty("maxRange").floatValue = 8f;
                so.FindProperty("cooldown").floatValue = 3f;
                so.FindProperty("firstLeapDelay").floatValue = 1.5f;
                so.FindProperty("height").floatValue = 2.2f;
                so.FindProperty("slamRadius").floatValue = 1.6f;
                so.FindProperty("damage").intValue = 22;
                so.FindProperty("knockback").floatValue = 13f;
            });
            var saved = PrefabUtility.SaveAsPrefabAsset(inst, BossPath);
            return AssetDatabase.GetAssetPath(saved);
        }
        finally { Object.DestroyImmediate(inst); EditorSceneManager.ClosePreviewScene(preview); }
    }

    static void Set(Object t, System.Action<SerializedObject> edit) { var so = new SerializedObject(t); edit(so); so.ApplyModifiedPropertiesWithoutUndo(); }

    // ---------- Scene ----------
    public static string Scene(Layout L)
    {
        var scene = SceneManager.GetActiveScene();
        if (!scene.path.EndsWith("Brawler.unity")) return "open Brawler.unity first";
        var roots = scene.GetRootGameObjects();
        var building = roots.First(g => g.name == "Arena").transform.Find("Building");
        var art = building.Find("Art");
        Vector2 artOrigin = art.position;
        for (Transform t; (t = building.Find("GargoyleStatue")) != null;) Object.DestroyImmediate(t.gameObject);

        var unlit = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(AssetDatabase.FindAssets("Sprite-Unlit-Default t:Material").First()));
        var circle = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Sprites/Placeholder/Circle.png");
        var square = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Sprites/Placeholder/Square.png");

        var statue = new GameObject("GargoyleStatue").transform;
        statue.SetParent(building, false);
        statue.position = artOrigin + new Vector2((L.x0 + (L.x1 - L.x0 + 1) * 0.5f) / PPU, (H - (L.y1 + 1)) / PPU);
        SpriteRenderer Layer(string name, int order, bool lit, Color color)
        {
            var r = new GameObject(name).AddComponent<SpriteRenderer>();
            r.transform.SetParent(statue, false);
            r.sprite = AssetDatabase.LoadAssetAtPath<Sprite>($"{Dir}/GargoyleStatue_{name}.png");
            r.sortingOrder = order; r.color = color;
            if (!lit) r.sharedMaterial = unlit;
            return r;
        }
        var stone = Layer("Stone", 1, true, Color.white);
        var awake = Layer("Awake", 2, true, new Color(1, 1, 1, 0));
        var cracks = Layer("Cracks", 3, false, new Color(1, 1, 1, 0));
        var flash = Layer("Flash", 4, false, new Color(1, 1, 1, 0));
        SpriteRenderer Eye(string name, Vector2 at)
        {
            var r = new GameObject(name).AddComponent<SpriteRenderer>();
            r.transform.SetParent(statue, false);
            r.transform.localPosition = at; r.transform.localScale = Vector3.one * 0.075f;
            r.sprite = circle; r.sharedMaterial = unlit; r.sortingOrder = 5; r.color = new Color(1f, 0.3f, 0.1f, 0f);
            return r;
        }
        var eyeL = Eye("EyeL", L.eyeL); var eyeR = Eye("EyeR", L.eyeR);
        var light = new GameObject("EyeLight").AddComponent<Light2D>();
        light.transform.SetParent(statue, false);
        light.transform.localPosition = (L.eyeL + L.eyeR) * 0.5f;
        light.lightType = Light2D.LightType.Point; light.color = new Color(1f, 0.2f, 0.1f); light.intensity = 0f;
        light.pointLightInnerRadius = 0.1f; light.pointLightOuterRadius = 1.6f; light.falloffIntensity = 0.6f;
        light.targetSortingLayers = SortingLayer.layers.Select(l => l.id).ToArray();

        var gm = roots.First(g => g.GetComponent<WaveManager>());
        var intro = gm.GetComponent<BossIntro>();
        if (!intro) intro = gm.AddComponent<BossIntro>();
        var globalLight = Object.FindObjectsByType<Light2D>(FindObjectsInactive.Include).First(l => l.lightType == Light2D.LightType.Global);
        var cam = roots.Select(g => g.GetComponent<CameraFollow>()).First(c => c);
        Set(intro, so =>
        {
            so.FindProperty("statue").objectReferenceValue = statue;
            so.FindProperty("stone").objectReferenceValue = stone;
            so.FindProperty("awake").objectReferenceValue = awake;
            so.FindProperty("cracks").objectReferenceValue = cracks;
            so.FindProperty("flash").objectReferenceValue = flash;
            var e = so.FindProperty("eyes"); e.arraySize = 2;
            e.GetArrayElementAtIndex(0).objectReferenceValue = eyeL; e.GetArrayElementAtIndex(1).objectReferenceValue = eyeR;
            so.FindProperty("eyeLight").objectReferenceValue = light;
            so.FindProperty("cameraFollow").objectReferenceValue = cam;
            so.FindProperty("globalLight").objectReferenceValue = globalLight;
            so.FindProperty("landingPoint").vector2Value = new Vector2(4.2f, -1.7f);
            so.FindProperty("square").objectReferenceValue = square;
            so.FindProperty("circle").objectReferenceValue = circle;
            so.FindProperty("unlit").objectReferenceValue = unlit;
        });

        var wm = gm.GetComponent<WaveManager>();
        var garg = AssetDatabase.LoadAssetAtPath<GameObject>(GargoylePath);
        Set(wm, so =>
        {
            so.FindProperty("bossPrefab").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>(BossPath);
            so.FindProperty("bossAfterWave").intValue = 5;
            so.FindProperty("bossIntro").objectReferenceValue = intro;
            // The Gargoyle is the final boss now, not a wave enemy.
            var table = so.FindProperty("spawnTable");
            for (int i = table.arraySize - 1; i >= 0; i--)
                if (table.GetArrayElementAtIndex(i).FindPropertyRelative("prefab").objectReferenceValue == garg) table.DeleteArrayElementAtIndex(i);
            var arr = so.FindProperty("enemyPrefabs");
            for (int i = arr.arraySize - 1; i >= 0; i--)
                if (arr.GetArrayElementAtIndex(i).objectReferenceValue == garg) { arr.GetArrayElementAtIndex(i).objectReferenceValue = null; arr.DeleteArrayElementAtIndex(i); }
        });

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        int entries = new SerializedObject(wm).FindProperty("spawnTable").arraySize;
        return $"statue {L.x1 - L.x0 + 1}x{L.y1 - L.y0 + 1}px at {statue.position}, eyes {L.eyeL} {L.eyeR}; spawn table now {entries} entries; scene saved";
    }

    public static string All()
    {
        var L = Split();
        string boss = Boss();
        AssetDatabase.SaveAssets();
        return boss + "\n" + Scene(L);
    }
}

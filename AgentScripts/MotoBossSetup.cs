using System.Collections.Generic;
using System.IO;
using System.Linq;
using Ghastly;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.U2D.Sprites;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Builds "Two Guys on Moto", the fake final boss of the street scene (MotoBoss.cs, MotoAmbush.cs).
//   Art: SpriteCook drew them as one pose sheet, SpriteBackups/MotoBoss/src/Moto.png (asset ids in
//        SpriteBackups/MotoBoss/spritecook-assets.json; style refs: the Os Caras sheet and DJ Blackout), 2 rows of 3:
//          row 1: Idle, Idle (revving), Ride      row 2: Ride, Snatch (passenger reaches back), Getaway (phone held up)
//        Sheet() cuts them out at their native pixels (exhaust puffs and speed lines that float free are dropped),
//        lines them up on the ground under the wheels and packs Assets/Sprites/MotoBoss/Moto_Sheet.png as
//        Moto_<Anim>_<i> sprites. The pixels-per-unit is chosen so they stand ~1.65 units tall (Felipe is ~1.45).
//   Boss:  Assets/Prefabs/Bosses/TwoGuysOnMoto.prefab: sprite, shadow, headlight, hurtbox, Health, HitFlash, MotoBoss.
//   Scene: Scene() adds a "Moto Ambush" (MotoAmbush) to Brawler.unity and plugs it into the StreetLevel, so it runs
//          between the manhole climb-out and the gargoyle's intro.
//   Also:  sounds (SfxBuilder.MotoOnly: moto_rev, moto_pass, moto_away, snatch, phew) and the boss-bar portrait
//          (UiArt.BuildAssets draws Portrait_TwoGuysOnMoto from this sheet).
// Re-runnable:  unity command script run --file AgentScripts/MotoBossSetup.cs --entry MotoBossSetup.All
//               unity command script run --file AgentScripts/SfxBuilder.cs --entry SfxBuilder.MotoOnly
//               unity command script run --file AgentScripts/UiArt.cs --entry UiArt.BuildAssets
public static class MotoBossSetup
{
    const string RawPath = "SpriteBackups/MotoBoss/src/Moto.png";
    const string SheetDir = "Assets/Sprites/MotoBoss";
    public const string SheetPath = SheetDir + "/Moto_Sheet.png";
    const string PrefabDir = "Assets/Prefabs/Bosses";
    public const string PrefabPath = PrefabDir + "/TwoGuysOnMoto.prefab";
    const string ScenePath = "Assets/Scenes/Brawler.unity";
    const int HurtboxLayer = 8;
    const byte AlphaCut = 40;
    const float Height = 1.65f;          // world units, wheels to helmet tops, in the idle pose
    public const float FeetToRoot = 0.38f;   // like every character, the root sits this far above the ground
    const int Pad = 4;

    static readonly int[] RowCounts = { 3, 3 };
    static readonly (string anim, int count)[] Order = { ("Idle", 2), ("Ride", 2), ("Snatch", 1), ("Getaway", 1) };

    public static string All() => Sheet() + " | " + Build() + " | " + Scene();

    // ================= Sheet =================

    struct Fig { public Color32[] px; public int w, h; }

    public static string Sheet()
    {
        Directory.CreateDirectory(SheetDir);
        if (!File.Exists(RawPath)) throw new System.Exception($"missing {RawPath}");
        var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        tex.LoadImage(File.ReadAllBytes(RawPath));
        int W = tex.width, H = tex.height;
        var all = tex.GetPixels32();   // bottom-up
        Object.DestroyImmediate(tex);
        bool On(int x, int y) => all[y * W + x].a >= AlphaCut;

        // Rows of figures: runs of rows with ink, top to bottom, ignoring thin slivers.
        var rows = Runs(H, i => { int y = H - 1 - i; for (int x = 0; x < W; x++) if (On(x, y)) return true; return false; }, 2)
            .Where(r => r.b - r.a + 1 >= 40).ToList();
        if (rows.Count != RowCounts.Length) throw new System.Exception($"expected {RowCounts.Length} rows of poses, found {rows.Count}");
        var figs = new List<Fig>();
        for (int r = 0; r < rows.Count; r++)
        {
            int yTop = H - 1 - rows[r].a, yBot = H - 1 - rows[r].b;
            // Columns with ink inside this row; small runs (exhaust puffs, speed lines) are dropped.
            var cols = Runs(W, x => { for (int y = yBot; y <= yTop; y++) if (On(x, y)) return true; return false; }, 0)
                .Where(c => c.b - c.a + 1 >= 48).ToList();
            if (cols.Count != RowCounts[r]) throw new System.Exception($"row {r + 1}: expected {RowCounts[r]} poses, found {cols.Count} ({string.Join(",", cols.Select(c => $"{c.a}-{c.b}"))})");
            foreach (var c in cols)
            {
                int w = c.b - c.a + 1, h = yTop - yBot + 1;
                var px = new Color32[w * h];
                for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
                {
                    var p = all[(yBot + y) * W + c.a + x];
                    px[y * w + x] = p.a >= AlphaCut ? p : new Color32(0, 0, 0, 0);
                }
                px = KeepMain(px, w, h);
                figs.Add(new Fig { px = px, w = w, h = h });
            }
        }

        // Ground line and wheel centre for each pose; the idle height sets the scale.
        var info = figs.Select(f =>
        {
            int bottom = int.MaxValue, top = -1, left = int.MaxValue, right = -1;
            for (int y = 0; y < f.h; y++) for (int x = 0; x < f.w; x++)
                if (f.px[y * f.w + x].a > 0) { bottom = Mathf.Min(bottom, y); top = Mathf.Max(top, y); left = Mathf.Min(left, x); right = Mathf.Max(right, x); }
            // the wheels: the inked span over the bottom few rows (centre), and the front wheel's leading edge
            // over the bottom 40 rows (stable in every pose: the grab arm and exhaust puffs are all at the back)
            int wl = int.MaxValue, wr = -1, front = -1;
            for (int y = bottom; y < bottom + 6; y++) for (int x = 0; x < f.w; x++)
                if (f.px[y * f.w + x].a > 0) { wl = Mathf.Min(wl, x); wr = Mathf.Max(wr, x); }
            for (int y = bottom; y < Mathf.Min(top, bottom + 40); y++) for (int x = 0; x < f.w; x++)
                if (f.px[y * f.w + x].a > 0) front = Mathf.Max(front, x);
            return (bottom, top, left, right, cx: (wl + wr) * 0.5f, front);
        }).ToList();
        // Line every pose up on the front wheel, at the idle pose's distance from it to the wheels' centre
        // (a wheelie lifts the front wheel off the bottom rows, which would drag the centre back).
        float frontToCentre = info[0].front - info[0].cx;
        info = info.Select(n => (n.bottom, n.top, n.left, n.right, cx: n.front - frontToCentre, n.front)).ToList();
        int idleH = info[0].top - info[0].bottom + 1;
        int ppu = Mathf.RoundToInt(idleH / Height);

        // Pack: one row per animation, every cell the same size, wheels centred, ground at Pad.
        int halfW = Mathf.CeilToInt(info.Select(i => Mathf.Max(i.cx - i.left, i.right - i.cx)).Max()) + Pad;
        int cellW = halfW * 2, cellH = info.Select(i => i.top - i.bottom + 1).Max() + Pad * 2;
        int cols2 = Order.Max(o => o.count);
        int outW = cellW * cols2, outH = cellH * Order.Length;
        var outPx = new Color32[outW * outH];
        var rects = new List<SpriteRect>();
        int fi = 0;
        for (int r = 0; r < Order.Length; r++)
            for (int i = 0; i < Order[r].count; i++, fi++)
            {
                var f = figs[fi]; var n = info[fi];
                int cellX = i * cellW, cellY = (Order.Length - 1 - r) * cellH;
                int ox = cellX + halfW - Mathf.RoundToInt(n.cx), oy = cellY + Pad - n.bottom;
                for (int y = n.bottom; y <= n.top; y++) for (int x = 0; x < f.w; x++)
                {
                    var p = f.px[y * f.w + x];
                    if (p.a == 0) continue;
                    int X = ox + x, Y = oy + y;
                    if (X < cellX || X >= cellX + cellW || Y < cellY || Y >= cellY + cellH) continue;
                    outPx[Y * outW + X] = p;
                }
                rects.Add(new SpriteRect
                {
                    name = $"Moto_{Order[r].anim}_{i}",
                    rect = new Rect(cellX, cellY, cellW, cellH),
                    alignment = SpriteAlignment.Custom,
                    pivot = new Vector2(0.5f, (float)Pad / cellH),
                    spriteID = GUID.Generate(),
                });
            }
        var outTex = new Texture2D(outW, outH, TextureFormat.RGBA32, false);
        outTex.SetPixels32(outPx);
        File.WriteAllBytes(SheetPath, outTex.EncodeToPNG());
        Object.DestroyImmediate(outTex);
        AssetDatabase.ImportAsset(SheetPath, ImportAssetOptions.ForceUpdate);
        ImportSprite(SheetPath, ppu, rects);
        return $"moto: {rects.Count} frames, cells {cellW}x{cellH}, {ppu} px/unit";
    }

    /// <summary>Runs of indices where ink(i) holds, merging gaps up to `gap` long; ignores runs under 6 long.</summary>
    static List<(int a, int b)> Runs(int n, System.Func<int, bool> ink, int gap)
    {
        var runs = new List<(int a, int b)>();
        int start = -1, lastInk = -1;
        for (int i = 0; i <= n; i++)
        {
            bool on = i < n && ink(i);
            if (on) { if (start < 0) start = i; lastInk = i; }
            else if (start >= 0 && (i == n || i - lastInk > gap)) { if (lastInk - start + 1 >= 6) runs.Add((start, lastInk)); start = -1; }
        }
        return runs;
    }

    /// <summary>Keeps the biggest blob and anything that touches its bounds; drops floating specks.</summary>
    static Color32[] KeepMain(Color32[] px, int w, int h)
    {
        var label = new int[w * h];
        var sizes = new List<int> { 0 };
        var boxes = new List<RectInt> { default };
        var stack = new Stack<int>();
        for (int i = 0; i < px.Length; i++)
        {
            if (px[i].a == 0 || label[i] != 0) continue;
            int id = sizes.Count, count = 0, x0 = w, x1 = 0, y0 = h, y1 = 0;
            stack.Push(i); label[i] = id;
            while (stack.Count > 0)
            {
                int j = stack.Pop(); count++;
                int x = j % w, y = j / w;
                x0 = Mathf.Min(x0, x); x1 = Mathf.Max(x1, x); y0 = Mathf.Min(y0, y); y1 = Mathf.Max(y1, y);
                for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++)
                {
                    int nx = x + dx, ny = y + dy;
                    if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                    int k = ny * w + nx;
                    if (px[k].a == 0 || label[k] != 0) continue;
                    label[k] = id; stack.Push(k);
                }
            }
            sizes.Add(count);
            boxes.Add(new RectInt(x0, y0, x1 - x0 + 1, y1 - y0 + 1));
        }
        int main = 1;
        for (int i = 2; i < sizes.Count; i++) if (sizes[i] > sizes[main]) main = i;
        var mb = boxes[main];
        var keep = new bool[sizes.Count];
        for (int i = 1; i < sizes.Count; i++)
        {
            var b = boxes[i];
            keep[i] = i == main || (sizes[i] >= 12 && b.xMax >= mb.xMin - 2 && b.xMin <= mb.xMax + 2 && b.yMax >= mb.yMin - 2 && b.yMin <= mb.yMax + 2);
        }
        var o = new Color32[px.Length];
        for (int i = 0; i < px.Length; i++) if (label[i] != 0 && keep[label[i]]) o[i] = px[i];
        return o;
    }

    static void ImportSprite(string path, int ppu, List<SpriteRect> rects)
    {
        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        imp.textureType = TextureImporterType.Sprite;
        imp.spriteImportMode = SpriteImportMode.Multiple;
        imp.spritePixelsPerUnit = ppu;
        imp.filterMode = FilterMode.Point;
        imp.textureCompression = TextureImporterCompression.Uncompressed;
        imp.mipmapEnabled = false;
        imp.alphaIsTransparency = true;
        imp.SaveAndReimport();

        var factory = new SpriteDataProviderFactories();
        factory.Init();
        var dp = factory.GetSpriteEditorDataProviderFromObject(imp);
        dp.InitSpriteEditorDataProvider();
        var existing = dp.GetSpriteRects().ToDictionary(r => r.name, r => r.spriteID);   // stable ids across re-runs
        foreach (var sr in rects) if (existing.TryGetValue(sr.name, out var id)) sr.spriteID = id;
        dp.SetSpriteRects(rects.ToArray());
        dp.GetDataProvider<ISpriteNameFileIdDataProvider>()?.SetNameFileIdPairs(rects.Select(r => new SpriteNameFileIdPair(r.name, r.spriteID)));
        dp.Apply();
        imp.SaveAndReimport();
    }

    // ================= Prefab =================

    public static string Build()
    {
        Directory.CreateDirectory(PrefabDir);
        var sprites = AssetDatabase.LoadAllAssetsAtPath(SheetPath).OfType<Sprite>().ToDictionary(s => s.name);
        if (sprites.Count == 0) throw new System.Exception($"no sprites in {SheetPath}: run Sheet first");
        Sprite[] F(string anim) { var l = new List<Sprite>(); for (int i = 0; sprites.TryGetValue($"Moto_{anim}_{i}", out var s); i++) l.Add(s); return l.ToArray(); }
        var circle = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Sprites/Placeholder/Circle.png");
        var idle0 = F("Idle")[0];
        float bikeW = idle0.bounds.size.x;

        var root = new GameObject("TwoGuysOnMoto");
        try
        {
            root.AddComponent<SortingGroup>();
            root.AddComponent<YSort>();

            if (circle)
            {
                var sh = new GameObject("Shadow").AddComponent<SpriteRenderer>();
                sh.transform.SetParent(root.transform, false);
                sh.transform.localPosition = new Vector3(0f, -FeetToRoot + 0.02f, 0f);
                sh.sprite = circle;
                sh.color = new Color(0f, 0f, 0f, 0.38f);
                sh.sortingOrder = -1;
                Vector2 cs = circle.bounds.size;
                sh.transform.localScale = new Vector3(bikeW * 0.85f / cs.x, 0.42f / cs.y, 1f);
            }

            var body = new GameObject("Sprite").AddComponent<SpriteRenderer>();
            body.transform.SetParent(root.transform, false);
            body.transform.localPosition = new Vector3(0f, -FeetToRoot, 0f);   // the sheet's pivot is on the ground
            body.sprite = idle0;

            // Headlight: a warm pool ahead of the bike, so they read on the night street.
            var lamp = new GameObject("Headlight").AddComponent<Light2D>();
            lamp.transform.SetParent(body.transform, false);
            lamp.transform.localPosition = new Vector3(bikeW * 0.42f, 0.75f, 0f);
            lamp.lightType = Light2D.LightType.Point;
            lamp.color = new Color(1f, 0.92f, 0.7f); lamp.intensity = 1.1f;
            lamp.pointLightInnerRadius = 0.2f; lamp.pointLightOuterRadius = 2.4f;
            lamp.falloffIntensity = 0.6f;
            lamp.targetSortingLayers = SortingLayer.layers.Select(l => l.id).ToArray();

            // Hurtbox over the bike and both riders: only hit queries see the Hurtbox layer.
            var hb = new GameObject("Hurtbox") { layer = HurtboxLayer };
            hb.transform.SetParent(root.transform, false);
            var box = hb.AddComponent<BoxCollider2D>();
            box.size = new Vector2(bikeW * 0.8f, Height * 0.9f);
            box.offset = new Vector2(0f, -FeetToRoot + Height * 0.5f);

            var health = root.AddComponent<Health>();
            Set(health, so =>
            {
                so.FindProperty("maxHealth").intValue = 600;
                so.FindProperty("team").enumValueIndex = (int)Team.Enemy;
                so.FindProperty("superArmor").boolValue = true;
            });
            var flash = root.AddComponent<HitFlash>();
            Set(flash, so => so.FindProperty("target").objectReferenceValue = body);

            var moto = root.AddComponent<MotoBoss>();
            Set(moto, so =>
            {
                so.FindProperty("body").objectReferenceValue = body;
                Arr(so, "idle", F("Idle"));
                Arr(so, "ride", F("Ride"));
                Arr(so, "snatch", F("Snatch"));
                Arr(so, "getaway", F("Getaway"));
            });

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            AssetDatabase.SaveAssets();
            return $"{AssetDatabase.GetAssetPath(prefab)} ({bikeW:0.00} units long)";
        }
        finally { Object.DestroyImmediate(root); }
    }

    static void Set(Object t, System.Action<SerializedObject> edit) { var so = new SerializedObject(t); edit(so); so.ApplyModifiedPropertiesWithoutUndo(); }

    static void Arr(SerializedObject so, string prop, Sprite[] items)
    {
        var p = so.FindProperty(prop);
        p.arraySize = items.Length;
        for (int i = 0; i < items.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = items[i];
    }

    // ================= Scene =================

    public static string Scene()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (!prefab) throw new System.Exception("no moto prefab: run Build first");
        var scene = UnityEngine.SceneManagement.SceneManager.GetSceneByPath(ScenePath);
        bool opened = !scene.isLoaded;
        if (opened) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
        try
        {
            var roots = scene.GetRootGameObjects();
            var waves = roots.SelectMany(g => g.GetComponentsInChildren<StreetLevel>(true)).First();
            var intro = roots.SelectMany(g => g.GetComponentsInChildren<BossIntro>(true)).FirstOrDefault();
            var camFollow = roots.SelectMany(g => g.GetComponentsInChildren<CameraFollow>(true)).FirstOrDefault();

            var ambush = roots.SelectMany(g => g.GetComponentsInChildren<MotoAmbush>(true)).FirstOrDefault();
            if (!ambush)
            {
                var go = new GameObject("Moto Ambush");
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, scene);
                go.transform.SetParent(waves.transform.parent, false);
                ambush = go.AddComponent<MotoAmbush>();
            }
            Transform statue = null;
            if (intro) statue = new SerializedObject(intro).FindProperty("statue").objectReferenceValue as Transform;
            Set(ambush, so =>
            {
                so.FindProperty("motoPrefab").objectReferenceValue = prefab;
                so.FindProperty("cameraFollow").objectReferenceValue = camFollow;
                so.FindProperty("startleAt").objectReferenceValue = statue;
                so.FindProperty("felipePortrait").objectReferenceValue = AssetDatabase
                    .LoadAllAssetsAtPath("Assets/Sprites/FabulousFelipe_Sheet.png").OfType<Sprite>().FirstOrDefault(s => s.name == "UI_Portrait");
            });
            Set(waves, so => so.FindProperty("fakeBoss").objectReferenceValue = ambush);
            EditorSceneManager.SaveScene(scene);
            return $"{ScenePath}: Moto Ambush wired (statue {(statue ? statue.name : "none")})";
        }
        finally { if (opened && UnityEngine.SceneManagement.SceneManager.sceneCount > 1) EditorSceneManager.CloseScene(scene, true); }
    }
}

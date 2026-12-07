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

// Builds DJ Blackout, the Basement's boss (DJBoss.cs). He fights from the DJ booth on the dance floor and takes over
// the "Dance Floor" encounter once its waves are down.
//   Art: SpriteCook drew him as one pose sheet, SpriteBackups/DJBoss/src/DJ.png (asset ids in
//        SpriteBackups/DJBoss/spritecook-assets.json): 9 poses in two bands,
//          band 1: Idle x2, Throw x2 (wind-up, release), Hype (arms up)
//          band 2: Slam (hands down on the decks), Hurt, KO x2
//        Sheet() cuts them out (same blob cutter as NewEnemies.cs), scales them to one height and packs them into
//        Assets/Sprites/DJBoss/DJ_Sheet.png as DJ_<Anim>_<i> sprites with feet-centred pivots.
//   Record: a little vinyl disc (drawn here) on a Projectile, Assets/Prefabs/Bosses/Record.prefab.
//   Boss:   Assets/Prefabs/Bosses/DJBlackout.prefab. No Animator: DJBoss flips the frames itself, on the beat.
//   Scene:  Scene() swaps the placeholder "DJ" dancer in Basement.unity for the boss and hooks him to the encounter.
//           BasementStage.BuildScene does the same on a full rebuild.
// Re-runnable:  DJBossSetup.All()   (= Sheet() + Build() + Scene())
public static class DJBossSetup
{
    const string RawPath = "SpriteBackups/DJBoss/src/DJ.png";
    const string SheetDir = "Assets/Sprites/DJBoss";
    const string SheetPath = SheetDir + "/DJ_Sheet.png";
    const string RecordPng = SheetDir + "/Record.png";
    const string PrefabDir = "Assets/Prefabs/Bosses";
    public const string PrefabPath = PrefabDir + "/DJBlackout.prefab";
    const string RecordPath = PrefabDir + "/Record.prefab";
    const string ScenePath = "Assets/Scenes/Basement.unity";
    const string UnlitGuid = "9dfc825aed78fcd4ba02077103263b40";   // URP Sprite-Unlit-Default
    const int HurtboxLayer = 8;
    const int Cell = 384;
    const int Height = 205;   // figure height in px at 100 PPU (an Os Cara is ~145; he's a big lad)
    const byte AlphaCut = 40;

    // Where he stands: behind the decks, centred on the booth (BasementStage: booth at x 30, front at y 1.25).
    public static readonly Vector2 Feet = new(30f, 2.45f);
    public const float FeetToRoot = 0.38f;

    public const string Title = "DJ BLACKOUT";
    public const string Subtitle = "Resident DJ of Club Subterra";
    public const string Line = "It seems nobody told you...";
    public const string Line2 = "It's a PRIVATE PARTY!!";

    static readonly int[] BandCounts = { 5, 4 };
    static readonly (string anim, int count)[] Order = { ("Idle", 2), ("Throw", 2), ("Hype", 1), ("Slam", 1), ("Hurt", 1), ("KO", 2) };
    static readonly string[] Rows = { "Idle", "Throw", "Hype", "Slam", "Hurt", "KO" };

    public static string All() => Sheet() + " | " + Build() + " | " + Scene();

    // ================= Sheet =================

    public static string Sheet()
    {
        Directory.CreateDirectory(SheetDir);
        if (!File.Exists(RawPath)) throw new System.Exception($"missing {RawPath}");
        var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        tex.LoadImage(File.ReadAllBytes(RawPath));
        int W = tex.width, H = tex.height;
        var all = tex.GetPixels32();
        Object.DestroyImmediate(tex);
        bool On(int x, int y) => all[y * W + x].a >= AlphaCut;

        var bands = Runs(H, r => { int y = H - 1 - r, c = 0; for (int x = 0; x < W; x++) if (On(x, y)) c++; return c; }, 4, BandCounts.Length, "DJ bands");
        var figures = new List<(Color32[] px, int w, int h)>();
        for (int bi = 0; bi < bands.Count; bi++)
        {
            int yTop = H - bands[bi].a, yBot = H - bands[bi].b;
            figures.AddRange(Segment(all, W, yBot, yTop, BandCounts[bi], $"DJ band {bi + 1}"));
        }
        var frames = new List<(string anim, int i, Color32[] px, int w, int h)>();
        int f0 = 0;
        foreach (var (anim, count) in Order)
            for (int i = 0; i < count; i++, f0++) frames.Add((anim, i, KeepMain(figures[f0].px, figures[f0].w, figures[f0].h), figures[f0].w, figures[f0].h));

        int idleH = frames.Where(f => f.anim == "Idle").Select(f => Opaque(f.px, f.w, f.h).h).Max();
        float scale = Height / (float)Mathf.Max(1, idleH);

        int maxCols = Order.Max(o => o.count);
        int outW = maxCols * Cell, outH = Rows.Length * Cell;   // uncompressed point-filtered sprites: no power-of-two needed
        var outPx = new Color32[outW * outH];
        var rects = new List<SpriteRect>();
        const int Base = 6;
        for (int r = 0; r < Rows.Length; r++)
        foreach (var f in frames.Where(f => f.anim == Rows[r]))
        {
            var b = Opaque(f.px, f.w, f.h);
            var (crop, cw, ch) = Crop(f.px, f.w, b);
            var (img, iw, ih) = Resize(crop, cw, ch, scale);
            float feet = (FeetX(f.px, f.w, f.h, b.y) - b.x) * scale;
            int cellX = f.i * Cell, cellY = (Rows.Length - 1 - r) * Cell;
            int ox = Mathf.Clamp(Mathf.RoundToInt(Cell / 2f - feet), 0, Mathf.Max(0, Cell - iw));
            for (int y = 0; y < Mathf.Min(ih, Cell - Base); y++)
            for (int x = 0; x < Mathf.Min(iw, Cell - ox); x++)
                outPx[(cellY + Base + y) * outW + cellX + ox + x] = img[y * iw + x];
            rects.Add(new SpriteRect
            {
                name = $"DJ_{Rows[r]}_{f.i}",
                rect = new Rect(cellX, cellY, Cell, Cell),
                alignment = SpriteAlignment.Custom,
                pivot = new Vector2(0.5f, (float)Base / Cell),
                spriteID = GUID.Generate(),
            });
        }

        var outTex = new Texture2D(outW, outH, TextureFormat.RGBA32, false);
        outTex.SetPixels32(outPx);
        File.WriteAllBytes(SheetPath, outTex.EncodeToPNG());
        Object.DestroyImmediate(outTex);
        AssetDatabase.ImportAsset(SheetPath, ImportAssetOptions.ForceUpdate);
        ImportSprite(SheetPath, 100, rects);
        return $"DJ: {rects.Count} frames x{scale:0.00}";
    }

    // Drops small pieces that float free of the figure (the record from the throw pose, which the cutter hands to the
    // next figure over): keeps the biggest blob and anything touching its bounds (within 2 px).
    static Color32[] KeepMain(Color32[] px, int w, int h)
    {
        var label = new int[w * h];
        var blobs = new List<(int x0, int x1, int y0, int y1, List<int> px)>();
        var stack = new Stack<int>();
        for (int i = 0; i < w * h; i++)
        {
            if (label[i] != 0 || px[i].a < AlphaCut) continue;
            var list = new List<int>();
            int x0 = int.MaxValue, x1 = -1, y0 = int.MaxValue, y1 = -1;
            label[i] = blobs.Count + 1; stack.Push(i);
            while (stack.Count > 0)
            {
                int p = stack.Pop(), x = p % w, y = p / w;
                list.Add(p);
                x0 = Mathf.Min(x0, x); x1 = Mathf.Max(x1, x); y0 = Mathf.Min(y0, y); y1 = Mathf.Max(y1, y);
                for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int nx = x + dx, ny = y + dy;
                    if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                    int q = ny * w + nx;
                    if (label[q] != 0 || px[q].a < AlphaCut) continue;
                    label[q] = blobs.Count + 1; stack.Push(q);
                }
            }
            blobs.Add((x0, x1, y0, y1, list));
        }
        if (blobs.Count <= 1) return px;
        var main = blobs.OrderByDescending(b => b.px.Count).First();
        var o = (Color32[])px.Clone();
        foreach (var b in blobs)
        {
            if (b.px == main.px) continue;
            bool touches = b.x1 >= main.x0 - 2 && b.x0 <= main.x1 + 2 && b.y1 >= main.y0 - 2 && b.y0 <= main.y1 + 2;
            if (touches && b.px.Count < main.px.Count * 0.15f) continue;   // a hand or a tuft of hair a pixel off the body
            if (!touches || b.px.Count < main.px.Count * 0.15f)
                foreach (int p in b.px) o[p] = new Color32(0, 0, 0, 0);
        }
        return o;
    }

    static void ImportSprite(string path, int ppu, List<SpriteRect> rects)
    {
        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        imp.textureType = TextureImporterType.Sprite;
        imp.spriteImportMode = rects == null ? SpriteImportMode.Single : SpriteImportMode.Multiple;
        imp.spritePixelsPerUnit = ppu;
        imp.filterMode = FilterMode.Point;
        imp.textureCompression = TextureImporterCompression.Uncompressed;
        imp.mipmapEnabled = false;
        imp.alphaIsTransparency = true;
        imp.SaveAndReimport();
        if (rects == null) return;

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

    // A 14 px vinyl record in the Basement's 32 PPU pixel style: grooves, a hot-pink label and a glint.
    static Sprite RecordSprite()
    {
        // SpriteCook art (AgentScripts/BasementPropArt.cs) owns the record now: keep it.
        if (File.Exists("SpriteBackups/BasementProps/src/Record.png") && AssetDatabase.LoadAssetAtPath<Sprite>(RecordPng))
            return AssetDatabase.LoadAssetAtPath<Sprite>(RecordPng);
        const int N = 14;
        var t = new Texture2D(N, N, TextureFormat.RGBA32, false);
        var px = new Color32[N * N];
        for (int y = 0; y < N; y++)
        for (int x = 0; x < N; x++)
        {
            float d = new Vector2(x + 0.5f - N / 2f, y + 0.5f - N / 2f).magnitude;
            Color32 c = new(0, 0, 0, 0);
            if (d <= 6.9f) c = new Color32(22, 20, 28, 255);
            if (d <= 6.9f && d > 6.0f) c = new Color32(52, 50, 64, 255);           // rim
            if (d <= 5.2f && d > 4.6f) c = new Color32(40, 38, 50, 255);           // groove
            if (d <= 3.6f && d > 3.1f) c = new Color32(40, 38, 50, 255);           // groove
            if (d <= 2.4f) c = (x < N / 2) ? new Color32(255, 64, 170, 255) : new Color32(60, 215, 255, 255);   // label
            if (d <= 0.8f) c = new Color32(10, 8, 14, 255);                        // spindle hole
            if (d > 3f && d < 6f && x - y == 3) c = new Color32(150, 150, 175, 255); // glint
            px[y * N + x] = c;
        }
        t.SetPixels32(px);
        File.WriteAllBytes(RecordPng, t.EncodeToPNG());
        Object.DestroyImmediate(t);
        AssetDatabase.ImportAsset(RecordPng, ImportAssetOptions.ForceUpdate);
        ImportSprite(RecordPng, 32, null);
        return AssetDatabase.LoadAssetAtPath<Sprite>(RecordPng);
    }

    // ================= Prefabs =================

    public static string Build()
    {
        Directory.CreateDirectory(PrefabDir);
        var sprites = AssetDatabase.LoadAllAssetsAtPath(SheetPath).OfType<Sprite>().ToDictionary(s => s.name);
        if (sprites.Count == 0) throw new System.Exception($"no sprites in {SheetPath}: run Sheet first");
        Sprite[] F(string anim) { var l = new List<Sprite>(); for (int i = 0; sprites.TryGetValue($"DJ_{anim}_{i}", out var s); i++) l.Add(s); return l.ToArray(); }

        var unlit = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(UnlitGuid));
        var record = BuildRecord(unlit);
        var circle = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Sprites/Placeholder/Circle.png");

        var root = new GameObject("DJBlackout");
        try
        {
            root.AddComponent<SortingGroup>();
            root.AddComponent<YSort>();

            var body = new GameObject("Sprite").AddComponent<SpriteRenderer>();
            body.transform.SetParent(root.transform, false);
            body.transform.localPosition = new Vector3(0f, -FeetToRoot, 0f);   // the sheet's pivot is at his feet
            body.sprite = F("Idle")[0];

            // Hurtbox: from his head down over the decks to the front edge of the booth, so Felipe can hit him from
            // the floor. It sits a touch in front of the booth's own collider, so kisses meet it first.
            var hb = new GameObject("Hurtbox") { layer = HurtboxLayer };
            hb.transform.SetParent(root.transform, false);
            var box = hb.AddComponent<BoxCollider2D>();
            float yLo = 1.02f - (Feet.y + FeetToRoot), yHi = 1.5f;
            box.size = new Vector2(3.4f, yHi - yLo);
            box.offset = new Vector2(0f, (yHi + yLo) * 0.5f);

            Transform Point(string n, float worldY)
            {
                var t = new GameObject(n).transform;
                t.SetParent(root.transform, false);
                t.localPosition = new Vector3(0f, worldY - (Feet.y + FeetToRoot), 0f);
                return t;
            }
            var muzzle = Point("Muzzle", 0.86f);       // under the booth's collider (1.1): records fly out over the floor
            var dropCentre = Point("DropCentre", 0.95f);

            // His own light: a booth spot, so he reads in full colour in the dark club.
            var spot = new GameObject("BoothSpot").AddComponent<Light2D>();
            spot.transform.SetParent(root.transform, false);
            spot.transform.localPosition = new Vector3(0f, 0.6f, 0f);
            spot.lightType = Light2D.LightType.Point;
            spot.color = new Color(1f, 0.55f, 0.95f); spot.intensity = 1.3f;
            spot.pointLightInnerRadius = 0.5f; spot.pointLightOuterRadius = 2.6f;
            spot.falloffIntensity = 0.6f;
            spot.targetSortingLayers = SortingLayer.layers.Select(l => l.id).ToArray();

            var health = root.AddComponent<Health>();
            Set(health, so =>
            {
                so.FindProperty("maxHealth").intValue = 300;
                so.FindProperty("team").enumValueIndex = (int)Team.Enemy;
                so.FindProperty("superArmor").boolValue = true;
            });
            var flash = root.AddComponent<HitFlash>();
            Set(flash, so => so.FindProperty("target").objectReferenceValue = body);

            var dj = root.AddComponent<DJBoss>();
            Set(dj, so =>
            {
                so.FindProperty("body").objectReferenceValue = body;
                Arr(so, "idle", F("Idle"));
                Arr(so, "throwing", F("Throw"));
                Arr(so, "hype", F("Hype").Concat(F("Slam")).ToArray());
                Arr(so, "hurt", F("Hurt"));
                Arr(so, "ko", F("KO"));
                so.FindProperty("record").objectReferenceValue = record;
                so.FindProperty("muzzle").objectReferenceValue = muzzle;
                so.FindProperty("dropCentre").objectReferenceValue = dropCentre;
                so.FindProperty("unlit").objectReferenceValue = unlit;
            });

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            AssetDatabase.SaveAssets();
            return AssetDatabase.GetAssetPath(prefab);
        }
        finally { Object.DestroyImmediate(root); }
    }

    static Projectile BuildRecord(Material unlit)
    {
        var disc = RecordSprite();
        var circle = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Sprites/Placeholder/Circle.png");
        var root = new GameObject("Record");
        try
        {
            root.AddComponent<SortingGroup>();
            root.AddComponent<YSort>();
            var shadow = new GameObject("Shadow").AddComponent<SpriteRenderer>();
            shadow.transform.SetParent(root.transform, false);
            shadow.sprite = circle; shadow.color = new Color(0f, 0f, 0f, 0.35f); shadow.sortingOrder = -1;
            shadow.transform.localScale = new Vector3(0.3f, 0.1f, 1f);
            var visual = new GameObject("Visual").transform;
            visual.SetParent(root.transform, false);
            visual.localPosition = new Vector3(0f, 0.6f, 0f);   // flung from the decks, about waist height
            var sr = new GameObject("Disc").AddComponent<SpriteRenderer>();
            sr.transform.SetParent(visual, false);
            sr.sprite = disc; sr.sharedMaterial = unlit; sr.sortingOrder = 1;
            sr.transform.localScale = new Vector3(1.15f, 1.15f, 1f);
            sr.gameObject.AddComponent<RecordSpin>();
            var p = root.AddComponent<Projectile>();
            Set(p, so =>
            {
                so.FindProperty("visual").objectReferenceValue = visual;
                so.FindProperty("radius").floatValue = 0.2f;
                so.FindProperty("effectAnchor").objectReferenceValue = visual;
                so.FindProperty("endSound").stringValue = "glass_clink";
            });
            return PrefabUtility.SaveAsPrefabAsset(root, RecordPath).GetComponent<Projectile>();
        }
        finally { Object.DestroyImmediate(root); }
    }

    static void Set(Object t, System.Action<SerializedObject> edit) { var so = new SerializedObject(t); edit(so); so.ApplyModifiedPropertiesWithoutUndo(); }

    static void Arr(SerializedObject so, string prop, Sprite[] items)
    {
        var a = so.FindProperty(prop); a.arraySize = items.Length;
        for (int i = 0; i < items.Length; i++) a.GetArrayElementAtIndex(i).objectReferenceValue = items[i];
    }

    // ================= Scene =================

    /// <summary>Puts the boss in the booth of a scene's Props (replacing the placeholder DJ dancer) and makes him the
    /// boss of the Dance Floor encounter. Used by Scene() and by BasementStage.BuildScene.</summary>
    public static DJBoss Place(Transform props, BasementLevel level)
    {
        var old = props.Find("DJ");
        if (old) Object.DestroyImmediate(old.gameObject);
        var existing = props.Find("DJBlackout");
        if (existing) Object.DestroyImmediate(existing.gameObject);
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (!prefab) return null;
        var dj = (GameObject)PrefabUtility.InstantiatePrefab(prefab, props);
        dj.name = "DJBlackout";
        dj.transform.position = Feet + Vector2.up * FeetToRoot;

        var so = new SerializedObject(level);
        var ep = so.FindProperty("encounters");
        for (int i = 0; i < ep.arraySize; i++)
        {
            var e = ep.GetArrayElementAtIndex(i);
            bool here = e.FindPropertyRelative("name").stringValue == "Dance Floor";
            e.FindPropertyRelative("boss").objectReferenceValue = here ? dj.GetComponent<DJBoss>() : null;
            e.FindPropertyRelative("bossTitle").stringValue = here ? Title : "";
            e.FindPropertyRelative("bossSubtitle").stringValue = here ? Subtitle : "";
            e.FindPropertyRelative("bossLine").stringValue = here ? Line : "";
            e.FindPropertyRelative("bossLine2").stringValue = here ? Line2 : "";
            e.FindPropertyRelative("bossIntro").floatValue = 3f;
        }
        so.ApplyModifiedPropertiesWithoutUndo();
        return dj.GetComponent<DJBoss>();
    }

    public static string Scene()
    {
        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
        try
        {
            var level = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<BasementLevel>(true)).First();
            var props = scene.GetRootGameObjects().First(g => g.name == "Arena").transform.Find("Props");
            var dj = Place(props, level);
            if (!dj) throw new System.Exception("no DJ prefab: run Build first");
            EditorSceneManager.SaveScene(scene);
            return $"{ScenePath}: {dj.name} at {dj.transform.position}";
        }
        finally { if (SceneManagerCount() > 1) EditorSceneManager.CloseScene(scene, true); }
    }

    static int SceneManagerCount() => UnityEngine.SceneManagement.SceneManager.sceneCount;

    // ================= Sheet cutting (from NewEnemies.cs) =================
    // Splits [0, n) into runs of non-empty entries separated by at least minGap empty ones, then merges the
    // smallest runs into their nearest neighbour until there are exactly want of them.
    static List<(int a, int b)> Runs(int n, System.Func<int, int> weight, int minGap, int want, string what)
    {
        var w = Enumerable.Range(0, n).Select(weight).ToArray();
        int Sum((int a, int b) r) { int t = 0; for (int k = r.a; k < r.b; k++) t += w[k]; return t; }
        var runs = new List<(int a, int b)>();
        int i = 0;
        while (i < n)
        {
            if (w[i] == 0) { i++; continue; }
            int a = i, last = i;
            for (int j = i; j < n; j++)
            {
                if (w[j] > 0) last = j;
                else if (j - last >= minGap) break;
            }
            runs.Add((a, last + 1));
            i = last + 1;
        }
        runs = runs.Where(r => Sum(r) > 12).ToList();   // specks
        while (runs.Count > want)
        {
            int k = Enumerable.Range(0, runs.Count).OrderBy(x => Sum(runs[x])).First();
            var r = runs[k];
            int gapL = k > 0 ? r.a - runs[k - 1].b : int.MaxValue, gapR = k < runs.Count - 1 ? runs[k + 1].a - r.b : int.MaxValue;
            int m = gapL <= gapR ? k - 1 : k + 1;
            runs[m] = (Mathf.Min(runs[m].a, r.a), Mathf.Max(runs[m].b, r.b));
            runs.RemoveAt(k);
        }
        while (runs.Count < want && runs.Count > 0)
        {
            // Two figures touching (an outstretched arm reaching the next pose): split the widest run at its thinnest column.
            int k = Enumerable.Range(0, runs.Count).OrderByDescending(x => runs[x].b - runs[x].a).First();
            var r = runs[k];
            int lo = r.a + (r.b - r.a) / 4, hi = r.b - (r.b - r.a) / 4, cut = lo;
            for (int c = lo; c < hi; c++) if (w[c] < w[cut]) cut = c;
            runs[k] = (r.a, cut);
            runs.Insert(k + 1, (cut, r.b));
        }
        if (runs.Count != want) throw new System.Exception($"{what}: found {runs.Count} parts, expected {want}");
        return runs;
    }

    // Cuts one band into `want` figures, left to right, by 8-connected pixel blobs: big blobs are figures, small bits
    // (a detached glow stick, a motion streak) join the nearest figure if they're within a few pixels and are dropped
    // otherwise (a thrown orb in flight: the game spawns its own). Figures whose limbs touch get split at their
    // thinnest column.
    static List<(Color32[] px, int w, int h)> Segment(Color32[] all, int W, int yBot, int yTop, int want, string what)
    {
        int h = yTop - yBot;
        var label = new int[W * h];
        var blobs = new List<(int x0, int x1, int y0, int y1, List<int> px)>();
        var stack = new Stack<int>();
        for (int i = 0; i < W * h; i++)
        {
            if (label[i] != 0 || all[(yBot + i / W) * W + i % W].a < AlphaCut) continue;
            var list = new List<int>();
            int x0 = int.MaxValue, x1 = -1, y0 = int.MaxValue, y1 = -1;
            label[i] = blobs.Count + 1; stack.Push(i);
            while (stack.Count > 0)
            {
                int p = stack.Pop(), px = p % W, py = p / W;
                list.Add(p);
                x0 = Mathf.Min(x0, px); x1 = Mathf.Max(x1, px); y0 = Mathf.Min(y0, py); y1 = Mathf.Max(y1, py);
                for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int nx = px + dx, ny = py + dy;
                    if (nx < 0 || ny < 0 || nx >= W || ny >= h) continue;
                    int q = ny * W + nx;
                    if (label[q] != 0 || all[(yBot + ny) * W + nx].a < AlphaCut) continue;
                    label[q] = blobs.Count + 1; stack.Push(q);
                }
            }
            blobs.Add((x0, x1 + 1, y0, y1 + 1, list));
        }

        int biggest = blobs.Max(b => b.px.Count);
        var groups = blobs.Where(b => b.px.Count >= biggest * 0.25f).OrderBy(b => b.x0)
            .Select(b => (x0: b.x0, x1: b.x1, px: new List<int>(b.px))).ToList();
        foreach (var b in blobs.Where(b => b.px.Count < biggest * 0.25f))
        {
            int best = -1, bestGap = int.MaxValue;
            for (int g = 0; g < groups.Count; g++)
            {
                int gap = Mathf.Max(0, Mathf.Max(groups[g].x0 - b.x1, b.x0 - groups[g].x1));
                if (gap < bestGap) { bestGap = gap; best = g; }
            }
            // Within the figure's columns or right beside them: part of it. Further off: stray, drop it.
            if (best >= 0 && bestGap <= 4 && b.px.Count >= 6)
                groups[best] = (Mathf.Min(groups[best].x0, b.x0), Mathf.Max(groups[best].x1, b.x1), groups[best].px.Concat(b.px).ToList());
        }
        while (groups.Count > want)   // a figure in two big pieces: join the pair with the smallest gap
        {
            int k = Enumerable.Range(0, groups.Count - 1).OrderBy(g => groups[g + 1].x0 - groups[g].x1).First();
            groups[k] = (groups[k].x0, Mathf.Max(groups[k].x1, groups[k + 1].x1), groups[k].px.Concat(groups[k + 1].px).ToList());
            groups.RemoveAt(k + 1);
        }
        while (groups.Count < want && groups.Count > 0)   // touching figures: cut the widest at its thinnest column
        {
            int k = Enumerable.Range(0, groups.Count).OrderByDescending(g => groups[g].x1 - groups[g].x0).First();
            var g0 = groups[k];
            var colW = new int[W];
            foreach (int p in g0.px) colW[p % W]++;
            int lo = g0.x0 + (g0.x1 - g0.x0) / 4, hi = g0.x1 - (g0.x1 - g0.x0) / 4, cut = lo;
            for (int c = lo; c < hi; c++) if (colW[c] < colW[cut]) cut = c;
            groups[k] = (g0.x0, cut, g0.px.Where(p => p % W < cut).ToList());
            groups.Insert(k + 1, (cut, g0.x1, g0.px.Where(p => p % W >= cut).ToList()));
        }
        if (groups.Count != want) throw new System.Exception($"{what}: found {groups.Count} figures, expected {want}");

        var result = new List<(Color32[], int, int)>();
        foreach (var g in groups)
        {
            int w = g.x1 - g.x0;
            var outPx = new Color32[w * h];
            foreach (int p in g.px) outPx[(p / W) * w + p % W - g.x0] = all[(yBot + p / W) * W + p % W];
            result.Add((outPx, w, h));
        }
        return result;
    }

    static (int x, int y, int w, int h) Opaque(Color32[] px, int w, int h)
    {
        int x0 = w, y0 = h, x1 = -1, y1 = -1;
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            if (px[y * w + x].a < 40) continue;
            if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y;
        }
        return x1 < 0 ? (0, 0, 0, 0) : (x0, y0, x1 - x0 + 1, y1 - y0 + 1);
    }

    static float FeetX(Color32[] px, int w, int h, int bottom)
    {
        float sum = 0; int n = 0;
        for (int y = bottom; y < Mathf.Min(h, bottom + 10); y++)
        for (int x = 0; x < w; x++)
            if (px[y * w + x].a >= 40) { sum += x; n++; }
        return n > 0 ? sum / n : w / 2f;
    }

    static (Color32[], int, int) Crop(Color32[] px, int w, (int x, int y, int w, int h) b)
    {
        var o = new Color32[b.w * b.h];
        for (int y = 0; y < b.h; y++)
        for (int x = 0; x < b.w; x++)
        {
            var c = px[(b.y + y) * w + b.x + x];
            if (c.a < 40) c = new Color32(0, 0, 0, 0);
            o[y * b.w + x] = c;
        }
        return (o, b.w, b.h);
    }

    // Nearest-neighbour resize: keeps the pixel art crisp.
    static (Color32[], int, int) Resize(Color32[] px, int w, int h, float s)
    {
        int nw = Mathf.Max(1, Mathf.RoundToInt(w * s)), nh = Mathf.Max(1, Mathf.RoundToInt(h * s));
        var o = new Color32[nw * nh];
        for (int y = 0; y < nh; y++)
        for (int x = 0; x < nw; x++)
            o[y * nw + x] = px[Mathf.Min(h - 1, (int)(y / s)) * w + Mathf.Min(w - 1, (int)(x / s))];
        return (o, nw, nh);
    }

    static int NextPow2(int v) { int p = 1; while (p < v) p <<= 1; return p; }
}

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

// The level before the street: a gothic dungeon under Rua 1033, ending at the ladder up to the street's manhole.
//   DungeonStage.BuildScene()   builds and saves Assets/Scenes/Dungeon.unity, adds it to Build Settings after Title,
//                               and points the title screen at it.
//   DungeonStage.ManholeSetup() adds the loose manhole cover, the open hole and ManholeEntrance to Brawler.unity, so
//                               the street opens with Felipe climbing out of the manhole in the junction.
// Art comes from Assets/Sprites/Dungeon (AgentScripts/DungeonArt.cs). Any sprite not there yet gets a flat
// placeholder in Assets/Sprites/DungeonPlaceholder, so the level can be built and played before the art lands.
// Both are re-runnable and leave the scene open in the editor alone (they work additively).
public static class DungeonStage
{
    const string ArtDir = "Assets/Sprites/Dungeon";
    const string PhDir = "Assets/Sprites/DungeonPlaceholder";
    const string ScenePath = "Assets/Scenes/Dungeon.unity";
    const string BrawlerPath = "Assets/Scenes/Brawler.unity";
    const string TitlePath = "Assets/Scenes/Title.unity";
    const string UnlitGuid = "9dfc825aed78fcd4ba02077103263b40";   // URP Sprite-Unlit-Default

    // ---- Layout (world units). Level x 0..76, y -6..6. Wall face from WallBase up; floor below. ----
    const float W = 76f, Bottom = -6f, Top = 6f, WallBase = 1.4f;
    const float FeetToRoot = 0.38f, CharRadius = 0.4f;
    const float BackFeet = 1.35f;          // furthest back the feet go along the wall
    const float CulvertFeet = 0.15f;       // ...and in front of the culvert (x 40..62)
    const float CulvertX0 = 40f, CulvertX1 = 62f, CulvertY0 = 0.2f, CulvertY1 = 1.3f;
    const float FrontFeet = -5.45f;        // nearest the feet go to the front ledge
    static readonly float[] GateX = { 20f, 40f, 60f };
    static readonly Vector2 LadderFoot = new(70f, 1.3f);
    static readonly Vector2 EntryFrom = new(1.5f, 2.8f);   // feet, on the steps inside the stair arch
    const string BasementPath = "Assets/Scenes/Basement.unity";
    const float LadderTop = 5.7f;
    // The Ossuary's painted ritual circle (DungeonArt.RitualC / RitualRx, RitualRy): the cultists' ritual is held on it.
    static readonly Vector2 RitualC = new(30f, -2.0f), RitualR = new(3.1f, 2.4f);
    // Feet on the k-th point of its star (k = 0 at the top, going anticlockwise), just inside the candle stubs.
    static Vector2 RitualPoint(int k)
    {
        float a = (90f + 72f * k) * Mathf.Deg2Rad;
        return RitualC + new Vector2(Mathf.Cos(a) * RitualR.x * 0.88f, Mathf.Sin(a) * RitualR.y * 0.88f);
    }

    static readonly System.Text.StringBuilder Log = new();

    // ---------------- Sprites ----------------
    static readonly Dictionary<string, Sprite> cache = new();

    static Sprite Spr(string name)
    {
        if (cache.TryGetValue(name, out var s) && s) return s;
        s = AssetDatabase.LoadAssetAtPath<Sprite>($"{ArtDir}/{name}.png");
        if (!s) s = Placeholder(name);
        return cache[name] = s;
    }

    static bool IsPlaceholder(Sprite s) => s && AssetDatabase.GetAssetPath(s).StartsWith(PhDir);

    static Color32 C(int r, int g, int b, int a = 255) => new((byte)r, (byte)g, (byte)b, (byte)a);

    // Flat stand-ins with the sizes and pivots DungeonArt.cs is asked for.
    static Sprite Placeholder(string name)
    {
        int w, h; Vector2 pivot = new(0.5f, 0f); Vector4 border = Vector4.zero;
        System.Func<int, int, Color32> px;
        switch (name)
        {
            case "DungeonFloor":
                w = 2432; h = 384; pivot = Vector2.zero;
                px = (x, y) =>
                {
                    float wx = x / 32f, wy = y / 32f + Bottom;
                    if (wy < -5.5f) return C(18, 15, 22);
                    if (wy >= CulvertY0 && wy < CulvertY1 && wx >= CulvertX0 && wx < CulvertX1) return C(24, 40, 44);
                    if (wy >= WallBase) return (x / 24 + y / 12) % 2 == 0 ? C(64, 58, 72) : C(58, 52, 66);
                    if (GateX.Any(g => Mathf.Abs(wx - g) < 0.08f)) return C(14, 12, 16);
                    return (x / 32 + y / 20) % 2 == 0 ? C(70, 62, 70) : C(62, 55, 63);
                };
                break;
            case "Pillar": w = 32; h = 176; px = (x, y) => x < 3 || x > 28 ? C(40, 36, 46) : C(88, 82, 96); break;
            case "Candelabra": w = 16; h = 48; px = (x, y) => (x > 6 && x < 9) || y > 40 ? C(30, 28, 32) : C(0, 0, 0, 0); break;
            case "Sarcophagus": w = 60; h = 30; px = (x, y) => C(84, 78, 88); break;
            case "BonePile": w = 24; h = 12; px = (x, y) => C(176, 164, 140); break;
            case "GateBar":
                w = 6; h = 80; border = new Vector4(0, 1, 0, 10);
                px = (x, y) => y > 70 && Mathf.Abs(x - 2.5f) > (79 - y) * 0.3f ? C(0, 0, 0, 0) : C(40, 38, 44);
                break;
            case "TorchSconce": w = 8; h = 10; px = (x, y) => C(36, 30, 28); break;
            case "MoonShaft":
                w = 64; h = 154; pivot = new Vector2(0.5f, 0f);
                px = (x, y) => C(255, 255, 255, (int)(255 * (1f - Mathf.Abs(x - 31.5f) / 32f) * (0.4f + 0.6f * y / 154f)));
                break;
            case "MoonPool":
                w = 77; h = 32; pivot = new Vector2(0.5f, 0.5f);
                px = (x, y) => { float d = new Vector2((x - 38f) / 38f, (y - 15.5f) / 15.5f).magnitude; return C(255, 255, 255, (int)(255 * Mathf.Clamp01(1 - d))); };
                break;
            case "ManholeCover":
            case "ManholeHole":
                w = 28; h = 22; pivot = new Vector2(0.5f, 0.5f);
                bool cover = name == "ManholeCover";
                px = (x, y) => new Vector2((x - 13.5f) / 13.5f, (y - 10.5f) / 10.5f).magnitude > 1f ? C(0, 0, 0, 0) : cover ? C(48, 42, 50) : C(6, 5, 8);
                break;
            case "ManholeMask":
                w = 96; h = 106; pivot = new Vector2(0.5f, 10f / 106f);
                px = (x, y) => y >= 10 || new Vector2((x - 47.5f) / 11.5f, (y - 10f) / 9.3f).magnitude <= 1f ? C(255, 255, 255) : C(0, 0, 0, 0);
                break;
            default:
                if (name.StartsWith("TorchFlame")) { w = 10; h = 16; px = (x, y) => new Vector2((x - 4.5f) / 4.5f, (y - 6f) / 9f).magnitude > 1f ? C(0, 0, 0, 0) : C(255, 170, 60); }
                else if (name.StartsWith("Water")) { w = 704; h = 35; pivot = Vector2.zero; px = (x, y) => (x + y * 3 + name[^1] * 7) % 23 == 0 ? C(70, 110, 110) : C(28, 46, 52); }
                else return null;
                break;
        }
        Directory.CreateDirectory(PhDir);
        string path = $"{PhDir}/{name}.png";
        var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
        var pix = new Color32[w * h];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) pix[y * w + x] = px(x, y);
        t.SetPixels32(pix);
        File.WriteAllBytes(path, t.EncodeToPNG()); Object.DestroyImmediate(t);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        imp.textureType = TextureImporterType.Sprite; imp.spriteImportMode = SpriteImportMode.Single;
        imp.spritePixelsPerUnit = 32;
        var st = new TextureImporterSettings(); imp.ReadTextureSettings(st);
        st.spriteAlignment = (int)SpriteAlignment.Custom; st.spritePivot = pivot; st.spriteMeshType = SpriteMeshType.FullRect;
        st.spriteBorder = border;
        imp.SetTextureSettings(st);
        imp.filterMode = FilterMode.Point; imp.mipmapEnabled = false; imp.alphaIsTransparency = true;
        imp.textureCompression = TextureImporterCompression.Uncompressed; imp.maxTextureSize = 4096;
        imp.SaveAndReimport();
        Log.Append($"placeholder: {name}\n");
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    // ---------------- Helpers ----------------
    static Material unlit;
    static int[] layers;

    static SpriteRenderer Sprite(Transform parent, string name, Sprite s, int order, Vector3 pos)
    {
        var sr = new GameObject(name).AddComponent<SpriteRenderer>();
        sr.transform.SetParent(parent, false);
        sr.transform.position = pos;
        sr.sprite = s; sr.sortingOrder = order;
        return sr;
    }

    // Puts a sprite so its bounds' bottom-left lands on a world point, whatever its pivot.
    static void PlaceMin(SpriteRenderer sr, Vector2 min) => sr.transform.position = (Vector3)(min - (Vector2)sr.sprite.bounds.min);
    static void PlaceCentre(SpriteRenderer sr, Vector2 c) => sr.transform.position = (Vector3)(c - (Vector2)sr.sprite.bounds.center);
    // Scales a sprite to a world size and puts its bottom-left on a point.
    static void Fit(SpriteRenderer sr, Vector2 min, Vector2 size)
    {
        var b = sr.sprite.bounds;
        var k = new Vector3(size.x / b.size.x, size.y / b.size.y, 1f);
        sr.transform.localScale = k;
        sr.transform.position = (Vector3)(min - Vector2.Scale(b.min, k));
    }

    // A y-sorted object whose art stands on a ground point (sorts like a character standing there).
    static Transform Standing(Transform parent, string name, Sprite s, Vector2 ground, float radius = 0f)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = ground + Vector2.up * FeetToRoot;
        go.AddComponent<SortingGroup>(); go.AddComponent<YSort>();
        Sprite(go.transform, "Art", s, 0, ground);
        if (radius > 0f) { var c = go.AddComponent<CircleCollider2D>(); c.radius = radius; c.offset = Vector2.down * FeetToRoot; }
        return go.transform;
    }

    static Light2D Light(Transform parent, string name, Vector2 pos, Color color, float intensity, float radius)
    {
        var l = new GameObject(name).AddComponent<Light2D>();
        l.transform.SetParent(parent, false);
        l.transform.position = pos;
        l.lightType = Light2D.LightType.Point;
        l.color = color; l.intensity = intensity;
        l.pointLightInnerRadius = radius * 0.12f; l.pointLightOuterRadius = radius;
        l.falloffIntensity = 0.65f;
        l.targetSortingLayers = layers;
        return l;
    }

    static Sprite[] Frames(string prefix) => Enumerable.Range(0, 3).Select(i => Spr($"{prefix}_{i}")).Where(s => s).ToArray();

    static void Box(Transform parent, string name, Vector2 min, Vector2 max)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = (min + max) * 0.5f;
        go.AddComponent<BoxCollider2D>().size = max - min;
    }

    static void SetObj(SerializedObject so, string prop, Object value) => so.FindProperty(prop).objectReferenceValue = value;

    static void SetArray<T>(SerializedProperty arr, IList<T> items) where T : Object
    {
        arr.arraySize = items.Count;
        for (int i = 0; i < items.Count; i++) arr.GetArrayElementAtIndex(i).objectReferenceValue = items[i];
    }

    static GameObject Prefab(string path) => AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Prefabs/{path}.prefab");

    static float BackLimit(float x) => x >= CulvertX0 && x <= CulvertX1 ? CulvertFeet : BackFeet;

    // ---------------- Dungeon scene ----------------
    public static string BuildScene()
    {
        Log.Clear(); cache.Clear();
        unlit = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(UnlitGuid));
        layers = SortingLayer.layers.Select(l => l.id).ToArray();
        var circle = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Sprites/Placeholder/Circle.png");

        // Additive scene work needs every open scene saved; an empty untitled scene is just replaced.
        // The dungeon itself is rebuilt from scratch, so it can't be the scene that's open.
        var active = SceneManager.GetActiveScene().path;
        if (string.IsNullOrEmpty(active) || active == ScenePath) EditorSceneManager.OpenScene(TitlePath, OpenSceneMode.Single);
        var previous = SceneManager.GetActiveScene();
        var existing = SceneManager.GetSceneByPath(ScenePath);
        if (existing.IsValid()) EditorSceneManager.CloseScene(existing, true);
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        SceneManager.SetActiveScene(scene);

        // Camera, dim cold ambient light.
        var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
        var cam = camGo.AddComponent<Camera>();
        cam.orthographic = true; cam.orthographicSize = 5.5f;
        cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.02f, 0.015f, 0.03f);
        camGo.transform.position = new Vector3(4f, 0f, -10f);
        camGo.AddComponent<AudioListener>();
        var follow = camGo.AddComponent<CameraFollow>();
        var global = new GameObject("Global Light 2D").AddComponent<Light2D>();
        global.lightType = Light2D.LightType.Global;
        global.color = new Color(0.62f, 0.57f, 0.85f); global.intensity = 0.32f;

        var arena = new GameObject("Arena").transform;
        var floor = Sprite(arena, "Floor", Spr("DungeonFloor"), -1000, Vector3.zero);
        PlaceMin(floor, new Vector2(0, Bottom));

        // Culvert water along the wall base, flowing.
        var water = Sprite(arena, "Culvert", Spr("Water_0"), -990, Vector3.zero);
        PlaceMin(water, new Vector2(CulvertX0, CulvertY0));
        var cycle = water.gameObject.AddComponent<SpriteCycle>();
        var cso = new SerializedObject(cycle);
        SetArray(cso.FindProperty("frames"), Frames("Water"));
        cso.FindProperty("fps").floatValue = 5f;
        cso.ApplyModifiedPropertiesWithoutUndo();

        // Bounds: back wall (lower where the culvert runs), front ledge, ends.
        var walls = new GameObject("Walls").transform; walls.SetParent(arena, false);
        float BackWall(float feet) => feet + FeetToRoot + CharRadius;
        Box(walls, "Wall_Back_A", new Vector2(-1, BackWall(BackFeet)), new Vector2(CulvertX0, Top + 1));
        Box(walls, "Wall_Back_Culvert", new Vector2(CulvertX0, BackWall(CulvertFeet)), new Vector2(CulvertX1, Top + 1));
        Box(walls, "Wall_Back_B", new Vector2(CulvertX1, BackWall(BackFeet)), new Vector2(W + 1, Top + 1));
        Box(walls, "Wall_Front", new Vector2(-1, Bottom - 1), new Vector2(W + 1, FrontFeet + FeetToRoot - CharRadius));
        Box(walls, "Wall_West", new Vector2(-1, Bottom - 1), new Vector2(0.2f, Top + 1));
        Box(walls, "Wall_East", new Vector2(W - 0.2f, Bottom - 1), new Vector2(W + 1, Top + 1));

        // Pillars: one at the back of each gate line (where its bars meet the wall), and some along the wall.
        var props = new GameObject("Props").transform; props.SetParent(arena, false);
        foreach (float gx in GateX)
        {
            Standing(props, $"Pillar_Back_{gx}", Spr("Pillar"), new Vector2(gx, BackLimit(gx) + 0.12f), 0.35f);
        }
        foreach (float px in new[] { 9.5f, 30f, 50f, 66f })
            Standing(props, $"Pillar_{px}", Spr("Pillar"), new Vector2(px, BackLimit(px) + 0.12f), 0.35f);
        Standing(props, "Sarcophagus", Spr("Sarcophagus"), new Vector2(26f, 0.75f), 0f).gameObject
            .AddComponent<BoxCollider2D>().size = new Vector2(1.7f, 0.5f);
        foreach (var b in new[] { new Vector2(12.5f, 1.05f), new Vector2(23f, -4.9f), new Vector2(36.5f, 1.0f), new Vector2(57f, -5.0f), new Vector2(73.5f, -4.6f) })
            Standing(props, "BonePile", Spr("BonePile"), b);

        // Fire: wall torches and standing candelabras, each a flickering flame with its own light.
        var lights = new GameObject("Lights").transform; lights.SetParent(arena, false);
        var flames = Frames("TorchFlame");
        var warm = new Color(1f, 0.58f, 0.28f);
        void Flame(Transform parent, Vector2 at, float scale, float intensity, float radius, int order)
        {
            var fl = Sprite(parent, "Flame", flames[0], order, at);
            fl.transform.localScale = Vector3.one * scale;
            fl.transform.position = (Vector3)at - new Vector3(fl.sprite.bounds.center.x, fl.sprite.bounds.min.y, 0) * scale;   // base of the flame on the wick
            fl.sharedMaterial = unlit;
            var l = Light(parent, "Light", at + Vector2.up * 0.2f, warm, intensity, radius);
            var fk = fl.gameObject.AddComponent<Flicker>();
            var so = new SerializedObject(fk);
            SetObj(so, "lightSource", l); SetObj(so, "flame", fl);
            SetArray(so.FindProperty("frames"), flames);
            so.ApplyModifiedPropertiesWithoutUndo();
        }
        foreach (float tx in new[] { 4f, 14.5f, 24f, 35f, 45f, 55f, 64f, 74f })
        {
            var torch = new GameObject($"Torch_{tx}").transform; torch.SetParent(lights, false);
            var sconce = Sprite(torch, "Sconce", Spr("TorchSconce"), -950, new Vector3(tx, 3.0f));
            PlaceCentre(sconce, new Vector2(tx, 3.0f));
            Flame(torch, new Vector2(tx, sconce.bounds.max.y - 0.05f), 1f, 1.15f, 4.8f, -940);
        }
        foreach (var c in new[] { new Vector2(6.5f, -3.2f), new Vector2(34.6f, -0.3f), new Vector2(33.5f, -4.3f), new Vector2(47f, -3.6f), new Vector2(66.5f, -2.2f) })
        {
            var cand = Standing(props, "Candelabra", Spr("Candelabra"), c, 0.15f);
            var art = cand.Find("Art").GetComponent<SpriteRenderer>();
            float top = art.bounds.max.y;
            foreach (float dx in new[] { -0.16f, 0f, 0.16f })
                Flame(cand, new Vector2(c.x + dx, top - 0.02f + (dx == 0 ? 0.06f : 0f)), 0.55f, dx == 0 ? 0.75f : 0f, dx == 0 ? 2.8f : 0.01f, 5);
            foreach (var l in cand.GetComponentsInChildren<Light2D>()) if (l.intensity <= 0f) Object.DestroyImmediate(l.gameObject);
        }

        // Moonlight down the manhole shaft over the ladder.
        var moon = new Color(0.62f, 0.76f, 1f);
        var shaft = Sprite(lights, "MoonShaft", Spr("MoonShaft"), 2000, Vector3.zero);
        shaft.sharedMaterial = unlit; shaft.color = new Color(moon.r, moon.g, moon.b, 0.22f);
        Fit(shaft, new Vector2(LadderFoot.x - 1.2f, LadderFoot.y - 0.6f), new Vector2(2.4f, Top - (LadderFoot.y - 0.6f)));
        var pool = Sprite(lights, "MoonPool", Spr("MoonPool"), -980, Vector3.zero);
        pool.sharedMaterial = unlit; pool.color = new Color(moon.r, moon.g, moon.b, 0.28f);
        Fit(pool, new Vector2(LadderFoot.x - 1.3f, LadderFoot.y - 0.9f), new Vector2(2.6f, 1.1f));
        Light(lights, "Moonlight", new Vector2(LadderFoot.x, 3.2f), moon, 1.3f, 4.2f);
        Light(lights, "Moonlight_Floor", new Vector2(LadderFoot.x, LadderFoot.y - 0.4f), moon, 0.7f, 2.6f);

        // Gates: iron bars in floor slots across each gate line.
        var gatesRoot = new GameObject("Gates").transform; gatesRoot.SetParent(arena, false);
        var gates = new Dictionary<float, DungeonGate>();
        var barSprite = Spr("GateBar");
        foreach (float gx in GateX)
        {
            var g = new GameObject($"Gate_{gx}").transform; g.SetParent(gatesRoot, false);
            g.position = new Vector3(gx, 0, 0);
            var bars = new List<SpriteRenderer>();
            float back = BackLimit(gx) - 0.05f;
            for (float y = FrontFeet - 0.05f; y <= back + 0.001f; y += 0.33f)
            {
                var bar = new GameObject("Bar").transform; bar.SetParent(g, false);
                bar.position = new Vector3(gx, y + FeetToRoot, 0);
                bar.gameObject.AddComponent<SortingGroup>(); bar.gameObject.AddComponent<YSort>();
                var sr = Sprite(bar, "Art", barSprite, 0, new Vector3(gx, y));
                sr.drawMode = SpriteDrawMode.Sliced;
                sr.size = new Vector2(barSprite.bounds.size.x, 2.5f);
                bars.Add(sr);
            }
            var block = g.gameObject.AddComponent<BoxCollider2D>();
            block.size = new Vector2(0.3f, Top - Bottom); block.offset = Vector2.zero;
            var gate = g.gameObject.AddComponent<DungeonGate>();
            var so = new SerializedObject(gate);
            SetArray(so.FindProperty("bars"), bars);
            SetObj(so, "blocker", block);
            so.FindProperty("startClosed").boolValue = gx > 20f;   // the way on is barred until the room is cleared
            so.ApplyModifiedPropertiesWithoutUndo();
            gates[gx] = gate;
        }

        // Player, entering from the stair arch at the far left.
        var player = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Player.prefab"));
        player.transform.position = new Vector3(2.6f, -1.2f + FeetToRoot, 0);
        var fso = new SerializedObject(follow);
        SetObj(fso, "target", player.transform);
        fso.FindProperty("bounds").rectValue = new Rect(0, Bottom, W, Top - Bottom);
        fso.ApplyModifiedPropertiesWithoutUndo();

        // Level director.
        var gm = new GameObject("GameManager");
        var level = gm.AddComponent<DungeonLevel>();
        var lso = new SerializedObject(level);
        SetObj(lso, "player", player.GetComponent<Health>());
        SetObj(lso, "cameraFollow", follow);
        SetObj(lso, "circle", circle);
        lso.FindProperty("levelBounds").rectValue = new Rect(0, Bottom, W, Top - Bottom);
        lso.FindProperty("ladderBase").vector2Value = LadderFoot;
        lso.FindProperty("ladderTop").floatValue = LadderTop;
        lso.FindProperty("nextScene").stringValue = "Brawler";
        lso.FindProperty("entryFrom").vector2Value = EntryFrom;   // down the stone steps from the club's back door

        // "LEVEL 2", shown once he's out of the stairwell (it stands in for the first room's title).
        var card = gm.AddComponent<LevelCard>();
        var cardSo = new SerializedObject(card);
        cardSo.FindProperty("number").intValue = 2;
        cardSo.FindProperty("title").stringValue = "THE DUNGEON";
        cardSo.FindProperty("subtitle").stringValue = "The catacombs beneath Rua 1033";
        cardSo.FindProperty("autoDelay").floatValue = -1f;
        cardSo.ApplyModifiedPropertiesWithoutUndo();
        SetObj(lso, "card", card);

        var areas = new (string t, string s, float x)[]
        {
            ("THE CATACOMBS", "Beneath Rua 1033", 0f),
            ("THE OSSUARY", "Where the gang buries its trouble", 21f),
            ("THE FLOODED NAVE", "The gang's back way to the street", 41f),
            ("THE SHAFT", "Moonlight, at last... and someone in the way", 61f),
        };
        var ap = lso.FindProperty("areas"); ap.arraySize = areas.Length;
        for (int i = 0; i < areas.Length; i++)
        {
            var e = ap.GetArrayElementAtIndex(i);
            e.FindPropertyRelative("title").stringValue = areas[i].t;
            e.FindPropertyRelative("subtitle").stringValue = areas[i].s;
            e.FindPropertyRelative("startX").floatValue = areas[i].x;
        }

        // Os Caras only: the gargoyle is saved for the final boss. The one in the wife-beater (Caras_Tank) is out of the
        // regular rotation: he's Shy LeBuff, the boss of this level, waiting at the foot of the ladder.
        GameObject cap = Prefab("OsCaras/Caras_Cap"), afro = Prefab("OsCaras/Caras_Afro"), big = Prefab("OsCaras/Caras_Big"),
            track = Prefab("OsCaras/Caras_Track"), shyBuff = Prefab("Bosses/ShyBuff");
        // The hooded cultist: a swift skirmisher who keeps his distance and throws hexes. One per room, the room's mini-boss.
        GameObject cultist = Prefab("OsCaras/Cultist");
        if (!cultist) throw new System.Exception("Assets/Prefabs/OsCaras/Cultist.prefab is missing: run NewEnemies.All first");
        // The shackled ghost: hovers in, phases out of reach, then lunges with a chill swipe.
        GameObject ghost = Prefab("OsCaras/Ghost");
        if (!ghost) throw new System.Exception("Assets/Prefabs/OsCaras/Ghost.prefab is missing: run NewEnemies.Ghost first");
        if (!shyBuff) throw new System.Exception("Assets/Prefabs/Bosses/ShyBuff.prefab is missing: run ShyBuffBossSetup.All first");
        // fwd < 0: no gate ahead to open. boss: the spawn that gets the name card, boss bar and K.O.
        var fights = new (string name, float trigger, float x0, float back, float fwd, (GameObject p, Vector2 at, int wave)[] spawns)[]
        {
            // Cultists only: five of them at a ritual on the circle's star points, until Felipe walks in (CultistRitual).
            ("Ossuary", 23f, 20f, 20f, 40f, new[]
            {
                (cultist, RitualPoint(0), 0), (cultist, RitualPoint(1), 0), (cultist, RitualPoint(2), 0),
                (cultist, RitualPoint(3), 0), (cultist, RitualPoint(4), 0),
            }),
            ("Flooded Nave", 43f, 40f, 40f, 60f, new[]
            {
                (cap, new Vector2(55f, -2.0f), 0), (track, new Vector2(57f, -4.2f), 0), (afro, new Vector2(52f, -0.4f), 0),
                (cultist, new Vector2(58.5f, -2.6f), 0),
                (cap, new Vector2(56.5f, -1.4f), 1), (big, new Vector2(44.5f, -4.4f), 1), (track, new Vector2(56f, -3.8f), 1),
                (cultist, new Vector2(42f, -1.0f), 1),
                (ghost, new Vector2(48f, -2.8f), 1),
            }),
            ("Shy LeBuff", 64.5f, 60f, 60f, -1f, new[]
            {
                (shyBuff, new Vector2(72f, -1.8f), 0),
            }),
        };
        var ep = lso.FindProperty("encounters"); ep.arraySize = fights.Length;
        for (int i = 0; i < fights.Length; i++)
        {
            var f = fights[i]; var e = ep.GetArrayElementAtIndex(i);
            e.FindPropertyRelative("name").stringValue = f.name;
            e.FindPropertyRelative("triggerX").floatValue = f.trigger;
            e.FindPropertyRelative("arena").rectValue = new Rect(f.x0, Bottom, Mathf.Min(20f, W - f.x0), Top - Bottom);
            SetArray(e.FindPropertyRelative("closeOnEnter"), new[] { gates[f.back] });
            SetArray(e.FindPropertyRelative("openOnClear"), f.fwd >= 0f ? new[] { gates[f.fwd] } : new DungeonGate[0]);
            bool bossRoom = f.spawns.Any(sp => sp.p == shyBuff);
            e.FindPropertyRelative("bossTitle").stringValue = bossRoom ? "SHY LEBUFF" : "";
            e.FindPropertyRelative("bossSubtitle").stringValue = bossRoom ? "Actual cannibal" : "";
            e.FindPropertyRelative("bossMusic").stringValue = bossRoom ? "music_boss" : "";
            e.FindPropertyRelative("bossIntro").floatValue = 1.8f;
            bool ritual = f.name == "Ossuary";
            e.FindPropertyRelative("ritual").boolValue = ritual;
            e.FindPropertyRelative("ritualCentre").vector2Value = ritual ? RitualC : Vector2.zero;
            e.FindPropertyRelative("ritualRadii").vector2Value = ritual ? RitualR : Vector2.zero;
            var sp = e.FindPropertyRelative("spawns"); sp.arraySize = f.spawns.Length;
            for (int j = 0; j < f.spawns.Length; j++)
            {
                var s = sp.GetArrayElementAtIndex(j);
                s.FindPropertyRelative("prefab").objectReferenceValue = f.spawns[j].p;
                s.FindPropertyRelative("position").vector2Value = f.spawns[j].at + Vector2.up * FeetToRoot;
                s.FindPropertyRelative("wave").intValue = f.spawns[j].wave;
                s.FindPropertyRelative("boss").boolValue = f.spawns[j].p == shyBuff;
            }
        }
        lso.ApplyModifiedPropertiesWithoutUndo();

        // GAME OVER when Felipe dies down here, the same finish as on the street.
        var finish = new GameObject("Finish").AddComponent<FinishSequence>();
        var fin = new SerializedObject(finish);
        SetObj(fin, "unlit", unlit);
        fin.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.SaveScene(scene, ScenePath);
        if (previous.IsValid()) SceneManager.SetActiveScene(previous);
        EditorSceneManager.CloseScene(scene, true);

        // Build order: Title -> (Basement ->) Dungeon -> Brawler.
        var list = EditorBuildSettings.scenes.Where(s => s.path != ScenePath).ToList();
        int at = list.FindIndex(s => s.path == BasementPath);
        if (at < 0) at = list.FindIndex(s => s.path == TitlePath);
        list.Insert(at + 1, new EditorBuildSettingsScene(ScenePath, true));
        EditorBuildSettings.scenes = list.ToArray();

        // The title screen starts the game here, unless the basement (level 3) comes first.
        if (File.Exists(BasementPath)) { Log.Append("built " + ScenePath + "\n"); return Log.ToString(); }
        var title = OpenAdditive(TitlePath, out bool wasOpen);
        foreach (var ts in title.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<TitleScreen>(true)))
        {
            var so = new SerializedObject(ts);
            so.FindProperty("gameScene").stringValue = "Dungeon";
            so.ApplyModifiedPropertiesWithoutUndo();
        }
        EditorSceneManager.SaveScene(title);
        if (!wasOpen) EditorSceneManager.CloseScene(title, true);

        Log.Append("built " + ScenePath + "\n");
        return Log.ToString();
    }

    static Scene OpenAdditive(string path, out bool wasOpen)
    {
        var s = SceneManager.GetSceneByPath(path);
        wasOpen = s.IsValid() && s.isLoaded;
        if (wasOpen && s.isDirty) throw new System.Exception(path + " is open with unsaved changes; save or close it first");
        return wasOpen ? s : EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
    }

    // ---------------- Brawler: the manhole ----------------
    static readonly Vector2 HoleCenter = new(-1.0f, -3.35f);   // where StreetStage paints the manhole

    public static string ManholeSetup()
    {
        Log.Clear(); cache.Clear();
        var scene = OpenAdditive(BrawlerPath, out bool wasOpen);
        var roots = scene.GetRootGameObjects();
        var arena = roots.First(g => g.name == "Arena").transform;
        var gm = roots.First(g => g.GetComponent<StreetLevel>());
        var player = roots.First(g => g.CompareTag("Player"));
        var cam = roots.First(g => g.GetComponent<CameraFollow>()).GetComponent<CameraFollow>();

        for (Transform t; (t = arena.Find("Manhole")) != null;) Object.DestroyImmediate(t.gameObject);
        foreach (var old in gm.GetComponents<ManholeEntrance>()) Object.DestroyImmediate(old);

        var root = new GameObject("Manhole").transform;
        root.SetParent(arena, false);
        var hole = Sprite(root, "Hole", Spr("ManholeHole"), -999, Vector3.zero);
        PlaceCentre(hole, HoleCenter);
        var coverPivot = new GameObject("Cover").transform;   // pivot at the cover's centre, so it can flip and tilt
        coverPivot.SetParent(root, false);
        coverPivot.position = HoleCenter;
        var cover = Sprite(coverPivot, "Art", Spr("ManholeCover"), -998, Vector3.zero);
        PlaceCentre(cover, HoleCenter);

        var me = gm.AddComponent<ManholeEntrance>();
        var so = new SerializedObject(me);
        SetObj(so, "player", player.GetComponent<Health>());
        SetObj(so, "cameraFollow", cam);
        SetObj(so, "cover", coverPivot);
        SetObj(so, "hole", hole);
        SetObj(so, "maskSprite", Spr("ManholeMask"));
        SetObj(so, "circle", AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Sprites/Placeholder/Circle.png"));
        so.FindProperty("holeCenter").vector2Value = HoleCenter;
        so.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        if (!wasOpen) EditorSceneManager.CloseScene(scene, true);
        Log.Append("manhole wired into Brawler\n");
        return Log.ToString();
    }

    public static string All() => BuildScene() + ManholeSetup();
}

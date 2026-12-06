using System;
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
using Object = UnityEngine.Object;

// Level 4, the first level: Madame Satan's dark manor, above the club. Felipe wakes in a canopy bed, fights through
// the grand hall and the chapel (rooms shut by slamming doors and a line of haunted armour), and leaves through a
// secret bookcase onto a stair down to the basement.
//   ManorStage.BuildScene()  builds Assets/Scenes/Manor.unity, sets the build order to
//                            Title -> Manor -> Basement -> Dungeon -> Brawler and starts the game from it.
// Art comes from Assets/Sprites/Manor (AgentScripts/ManorArt.cs; positions from its Placement table where it has
// them); anything missing gets a flat placeholder in Assets/Sprites/ManorPlaceholder. The storm, candlelight, bats
// and mirrors come from ManorAtmosphere when it exists; until then ManorFallbackFx stands in.
public static class ManorStage
{
    const string ArtDir = "Assets/Sprites/Manor";
    const string PhDir = "Assets/Sprites/ManorPlaceholder";
    const string ScenePath = "Assets/Scenes/Manor.unity";
    const string TitlePath = "Assets/Scenes/Title.unity";
    const string UnlitGuid = "9dfc825aed78fcd4ba02077103263b40";   // URP Sprite-Unlit-Default
    static readonly string[] Order = { TitlePath, ScenePath, "Assets/Scenes/Basement.unity", "Assets/Scenes/Dungeon.unity", "Assets/Scenes/Brawler.unity" };

    // ---- Layout (world units), shared with the art brief. Level x 0..72, y -6..6. ----
    const float W = 72f, Bottom = -6f, Top = 6f, WallBase = 1.4f;
    const float FeetToRoot = 0.38f, CharRadius = 0.4f;
    const float BackFeet = 1.35f, FrontFeet = -5.45f;
    const float BedX = 5f, BedFront = 0.9f;
    static readonly float[] WindowX = { 17f, 25f, 33f };
    static readonly float[] ChandelierX = { 8f, 21f, 29f, 45f, 60f };
    static readonly float[] GateX = { 14f, 36f, 46f };
    const float BookcaseX = 69f;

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

    static Color32 C(int r, int g, int b, int a = 255) => new((byte)r, (byte)g, (byte)b, (byte)a);
    static readonly Color32 Clear = new(0, 0, 0, 0);

    // Flat stand-ins with the sizes and pivots ManorArt.cs is asked for: (width px, height px, pivot, colour).
    static readonly Dictionary<string, (int w, int h, Vector2 pivot, Color32 c)> Boxes = new()
    {
        ["CanopyBed"] = (128, 109, new(0.5f, 0f), new Color32(110, 24, 40, 255)),
        ["Fireplace"] = (96, 96, new(0.5f, 0f), new Color32(70, 60, 64, 255)),
        ["Chandelier"] = (96, 45, new(0.5f, 1f), new Color32(40, 34, 30, 255)),
        ["WindowGlass"] = (70, 102, new(0.5f, 0.5f), new Color32(150, 30, 60, 255)),
        ["RoseWindow"] = (83, 83, new(0.5f, 0.5f), new Color32(140, 40, 120, 255)),
        ["Gargoyle"] = (96, 102, new(0.5f, 0.5f), new Color32(64, 60, 66, 255)),
        ["Armchair"] = (38, 38, new(0.5f, 0f), new Color32(120, 20, 40, 255)),
        ["BistroTable"] = (29, 38, new(0.5f, 0f), new Color32(50, 36, 30, 255)),
        ["BarTable"] = (26, 54, new(0.5f, 0f), new Color32(44, 32, 28, 255)),
        ["SuitOfArmour"] = (29, 70, new(0.5f, 0f), new Color32(120, 120, 130, 255)),
        ["Candelabra"] = (19, 58, new(0.5f, 0f), new Color32(150, 120, 60, 255)),
        ["TVShelf"] = (83, 64, new(0.5f, 0f), new Color32(40, 34, 40, 255)),
        ["PipeOrgan"] = (128, 115, new(0.5f, 0f), new Color32(90, 74, 50, 255)),
        ["Bookcase"] = (64, 102, new(0.5f, 0f), new Color32(70, 44, 30, 255)),
        ["SecretBookcase_Closed"] = (70, 109, new(0.5f, 0f), new Color32(76, 48, 32, 255)),
        ["SecretBookcase_Open"] = (70, 109, new(0.5f, 0f), new Color32(14, 8, 14, 255)),
        ["ManorDoor_Closed"] = (26, 96, new(0.5f, 0f), new Color32(60, 36, 26, 255)),
        ["ManorDoor_Open"] = (10, 96, new(0.5f, 0f), new Color32(60, 36, 26, 255)),
        ["NeonSign_Manor"] = (96, 32, new(0.5f, 0.5f), new Color32(255, 40, 90, 255)),
    };

    static Sprite Placeholder(string name)
    {
        int w, h; Vector2 pivot; Func<int, int, Color32> px;
        if (name == "ManorFloor")
        {
            w = 2304; h = 384; pivot = Vector2.zero;
            px = (x, y) =>
            {
                float wx = x / 32f, wy = y / 32f + Bottom;
                if (wy < -5.5f) return C(10, 6, 10);
                if (wy >= WallBase)
                {
                    foreach (float gx in WindowX)   // dark arches where the stained glass goes
                        if (Mathf.Abs(wx - gx) < 1.1f && wy > 2.4f && wy < 5.6f - Mathf.Max(0, Mathf.Abs(wx - gx) - 0.3f)) return C(14, 8, 16);
                    bool mortar = y % 8 == 0 || (x + (y / 8 % 2) * 8) % 16 == 0;
                    return mortar ? C(46, 18, 28) : C(84, 30, 44);   // old brick, lit red
                }
                if (wy > -2.6f && wy < -1.6f) return (x % 24 < 2) ? C(90, 20, 30) : C(120, 24, 40);   // the long runner
                if (wx > 16f && wx < 34f) return ((int)(wx * 1.2f) + (int)(wy * 1.2f)) % 2 == 0 ? C(30, 26, 30) : C(96, 30, 40);   // checker marble
                return (y % 10 == 0 || (x + (y / 10) * 37) % 64 == 0) ? C(28, 16, 12) : C(58, 34, 24);   // parquet
            };
        }
        else if (name.StartsWith("ChandelierFlame") || name.StartsWith("CandelabraFlame"))
        {
            w = 6; h = 10; pivot = new(0.5f, 0f);
            px = (x, y) => new Vector2((x - 2.5f) / 2.5f, (y - 3.5f) / 6f).magnitude > 1f ? Clear : C(255, 190, 90);
        }
        else if (name.StartsWith("TVStatic"))
        {
            w = 18; h = 14; pivot = new(0.5f, 0.5f);
            int seed = name[^1];
            px = (x, y) => { int v = 80 + (int)(Mathf.Abs(Mathf.Sin(x * 12.9898f + y * 78.233f + seed) * 43758.5453f) % 1f * 150); return C(v, v, v + 20); };
        }
        else if (Boxes.TryGetValue(name, out var box))
        {
            (w, h, pivot) = (box.w, box.h, box.pivot);
            var c = box.c;
            px = (x, y) => (x == 0 || y == 0 || x == w - 1 || y == h - 1) ? C(c.r / 2, c.g / 2, c.b / 2) : c;
        }
        else return null;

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
        imp.SetTextureSettings(st);
        imp.filterMode = FilterMode.Point; imp.mipmapEnabled = false; imp.alphaIsTransparency = true;
        imp.textureCompression = TextureImporterCompression.Uncompressed; imp.maxTextureSize = 4096;
        imp.SaveAndReimport();
        Log.Append($"placeholder: {name}\n");
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    // Where ManorArt says each prop goes to match the painted floor (copied from its Placement table, in its order);
    // anything not listed uses the position given at the call.
    static readonly (string name, Vector2 pos)[] ArtPlacement = { };
    static Dictionary<string, List<Vector2>> placement;
    static Vector2 At(string name, int index, Vector2 fallback)
    {
        if (placement == null)
        {
            placement = new Dictionary<string, List<Vector2>>();
            foreach (var (n, p) in ArtPlacement) { if (!placement.ContainsKey(n)) placement[n] = new List<Vector2>(); placement[n].Add(p); }
        }
        return placement.TryGetValue(name, out var list) && index < list.Count ? list[index] : fallback;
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

    static void PlaceMin(SpriteRenderer sr, Vector2 min) => sr.transform.position = (Vector3)(min - (Vector2)sr.sprite.bounds.min);

    // A y-sorted object standing on a ground point (art placed by its bounds' bottom-centre, whatever the pivot).
    static Transform Standing(Transform parent, string name, Sprite s, Vector2 ground, Vector2 collider = default)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = ground + Vector2.up * FeetToRoot;
        go.AddComponent<SortingGroup>(); go.AddComponent<YSort>();
        var sr = Sprite(go.transform, "Art", s, 0, ground);
        var b = s.bounds;
        sr.transform.position = (Vector3)(ground - new Vector2(b.center.x, b.min.y));
        if (collider != default)
        {
            var box = go.AddComponent<BoxCollider2D>();
            box.size = collider; box.offset = new Vector2(0, -FeetToRoot + collider.y * 0.5f);
        }
        return go.transform;
    }

    // A sprite on the back wall (behind everything that stands on the floor), by its pivot.
    static SpriteRenderer OnWall(Transform parent, string name, Sprite s, Vector2 at, int order = -950, bool glow = false)
    {
        var sr = Sprite(parent, name, s, order, at);
        if (glow) sr.sharedMaterial = unlit;
        return sr;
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
    static Type FindType(string name) => TypeCache.GetTypesDerivedFrom<MonoBehaviour>().FirstOrDefault(t => t.Name == name);

    static int armourCount;
    static Dancer Armour(Transform parent, Vector2 ground)
    {
        var s = Spr("SuitOfArmour");
        var root = Standing(parent, $"Armour_{armourCount}", s, ground);
        var sr = root.GetComponentInChildren<SpriteRenderer>();
        sr.flipX = armourCount % 2 == 1;
        var d = root.gameObject.AddComponent<Dancer>();
        d.Setup(sr, new[] { s }, armourCount * 0.3f, 1, 0f, 0f);   // stands stiff: no bob, no sway
        armourCount++;
        return d;
    }

    // ---------------- The scene ----------------
    public static string BuildScene()
    {
        Log.Clear(); cache.Clear(); placement = null; armourCount = 0;
        unlit = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(UnlitGuid));
        layers = SortingLayer.layers.Select(l => l.id).ToArray();
        var circle = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Sprites/Placeholder/Circle.png");
        var atmosphereType = FindType("ManorAtmosphere");

        var active = SceneManager.GetActiveScene().path;
        if (string.IsNullOrEmpty(active) || active == ScenePath) EditorSceneManager.OpenScene(TitlePath, OpenSceneMode.Single);
        var previous = SceneManager.GetActiveScene();
        var existing = SceneManager.GetSceneByPath(ScenePath);
        if (existing.IsValid()) EditorSceneManager.CloseScene(existing, true);
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        SceneManager.SetActiveScene(scene);

        var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
        var cam = camGo.AddComponent<Camera>();
        cam.orthographic = true; cam.orthographicSize = 5.5f;
        cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.03f, 0.01f, 0.02f);
        camGo.transform.position = new Vector3(5f, 0f, -10f);
        camGo.AddComponent<AudioListener>();
        var follow = camGo.AddComponent<CameraFollow>();
        var global = new GameObject("Global Light 2D").AddComponent<Light2D>();
        global.lightType = Light2D.LightType.Global;
        global.color = new Color(0.9f, 0.6f, 0.75f); global.intensity = 0.45f;

        var arena = new GameObject("Arena").transform;
        var floor = Sprite(arena, "Floor", Spr("ManorFloor"), -1000, Vector3.zero);
        PlaceMin(floor, new Vector2(0, Bottom));

        var walls = new GameObject("Walls").transform; walls.SetParent(arena, false);
        float BackWall(float feet) => feet + FeetToRoot + CharRadius;
        Box(walls, "Wall_Back", new Vector2(-1, BackWall(BackFeet)), new Vector2(W + 1, Top + 1));
        Box(walls, "Wall_Front", new Vector2(-1, Bottom - 1), new Vector2(W + 1, FrontFeet + FeetToRoot - CharRadius));
        Box(walls, "Wall_West", new Vector2(-1, Bottom - 1), new Vector2(0.2f, Top + 1));
        Box(walls, "Wall_East", new Vector2(W - 0.2f, Bottom - 1), new Vector2(W + 1, Top + 1));

        var props = new GameObject("Props").transform; props.SetParent(arena, false);
        var wallArt = new GameObject("Wall Art").transform; wallArt.SetParent(arena, false);
        var lights = new GameObject("Lights").transform; lights.SetParent(arena, false);
        var warm = new Color(1f, 0.6f, 0.32f);

        // ---- Bedchamber ----
        var bedAt = At("CanopyBed", 0, new Vector2(BedX, BedFront));
        var bed = Standing(props, "CanopyBed", Spr("CanopyBed"), bedAt);
        Box(bed, "Bed_Blocker", new Vector2(bedAt.x - 2f, 0.45f + FeetToRoot + CharRadius), new Vector2(bedAt.x + 2f, Top));   // feet stop in front of it
        int bedOrder = -Mathf.RoundToInt((bedAt.y + FeetToRoot) * 100f);
        Standing(props, "Fireplace", Spr("Fireplace"), At("Fireplace", 0, new Vector2(11f, WallBase)));
        Light(lights, "Hearth", new Vector2(11f, 1.8f), new Color(1f, 0.45f, 0.2f), 1.2f, 4.5f);
        Standing(props, "Candelabra", Spr("Candelabra"), At("Candelabra", 0, new Vector2(2.2f, 0.6f)), new Vector2(0.3f, 0.25f));

        // ---- Grand hall ----
        var windows = new List<SpriteRenderer>();
        for (int i = 0; i < WindowX.Length; i++)
            windows.Add(OnWall(wallArt, "WindowGlass", Spr("WindowGlass"), At("WindowGlass", i, new Vector2(WindowX[i], 4f)), -960, glow: true));
        windows.Add(OnWall(wallArt, "RoseWindow", Spr("RoseWindow"), At("RoseWindow", 0, new Vector2(64f, 4f)), -960, glow: true));
        foreach (var w in windows) w.color = new Color(0.55f, 0.4f, 0.5f);   // dim until lightning lights them
        OnWall(wallArt, "Gargoyle", Spr("Gargoyle"), At("Gargoyle", 0, new Vector2(29.5f, 3.8f)));
        foreach (var (p, i) in new[] { (new Vector2(19.5f, -3.6f), 0), (new Vector2(31f, -4.3f), 1) })
            Standing(props, "Armchair", Spr("Armchair"), At("Armchair", i, p), new Vector2(0.9f, 0.4f));
        foreach (var (p, i) in new[] { (new Vector2(22.5f, -0.6f), 0), (new Vector2(27.5f, -4.4f), 1) })
            Standing(props, "BistroTable", Spr("BistroTable"), At("BistroTable", i, p), new Vector2(0.6f, 0.3f));
        Standing(props, "BarTable", Spr("BarTable"), At("BarTable", 0, new Vector2(34.5f, -1.8f)), new Vector2(0.5f, 0.3f));
        Standing(props, "Candelabra", Spr("Candelabra"), At("Candelabra", 1, new Vector2(15.5f, 0.9f)), new Vector2(0.3f, 0.25f));

        // ---- Gallery ----
        foreach (var (x, i) in new[] { (38.6f, 0), (41.4f, 1), (49.6f, 2), (52.4f, 3) })
            Standing(props, "Bookcase", Spr("Bookcase"), At("Bookcase", i, new Vector2(x, WallBase)));
        Standing(props, "TVShelf", Spr("TVShelf"), At("TVShelf", 0, new Vector2(44f, WallBase)));
        var neon = OnWall(wallArt, "Neon_Manor", Spr("NeonSign_Manor"), At("NeonSign_Manor", 0, new Vector2(44f, 4.7f)), -940, glow: true);
        Light(lights, "Neon_Light", (Vector2)neon.transform.position + Vector2.down * 0.4f, new Color(1f, 0.2f, 0.4f), 1.1f, 4.5f);
        Light(lights, "TV_Glow", new Vector2(44f, 2.6f), new Color(0.6f, 0.75f, 1f), 0.6f, 2.6f);
        foreach (var (x, i) in new[] { (40f, 0), (51f, 1) })
            Standing(props, "SuitOfArmour", Spr("SuitOfArmour"), At("SuitOfArmour", i, new Vector2(x, 1.25f)), new Vector2(0.5f, 0.3f));

        // ---- Chapel ----
        Standing(props, "PipeOrgan", Spr("PipeOrgan"), At("PipeOrgan", 0, new Vector2(58f, WallBase)));
        foreach (var (p, i) in new[] { (new Vector2(56f, 0.9f), 2), (new Vector2(62f, 0.9f), 3), (new Vector2(66.5f, -4.6f), 4) })
            Standing(props, "Candelabra", Spr("Candelabra"), At("Candelabra", i, p), new Vector2(0.3f, 0.25f));
        var bookAt = At("SecretBookcase_Closed", 0, new Vector2(BookcaseX, WallBase));
        var secret = OnWall(wallArt, "SecretBookcase", Spr("SecretBookcase_Closed"), bookAt, -940);
        var stairGlow = Light(lights, "Stair_Glow", bookAt + Vector2.up * 0.9f, new Color(0.9f, 0.2f, 0.6f), 0.5f, 2.6f);
        stairGlow.enabled = false;

        // ---- Chandeliers, hanging from the ceiling ----
        var chandeliers = new List<Transform>();
        var candleLights = new List<Light2D>();
        for (int i = 0; i < ChandelierX.Length; i++)
        {
            var hang = At("Chandelier", i, new Vector2(ChandelierX[i], Top));
            var ch = OnWall(arena, $"Chandelier_{i}", Spr("Chandelier"), hang, 2500);
            chandeliers.Add(ch.transform);
            if (atmosphereType == null) candleLights.Add(Light(lights, $"Candlelight_{i}", new Vector2(hang.x, 1.2f), warm, 1.1f, 5f));
        }

        // ---- Gates: doors on the wall, armour across the floor ----
        var gates = new Dictionary<float, ManorGate>();
        var gatesRoot = new GameObject("Gates").transform; gatesRoot.SetParent(arena, false);
        foreach (float gx in GateX)
        {
            var g = new GameObject($"Gate_{gx}").transform; g.SetParent(gatesRoot, false);
            g.position = new Vector3(gx, 0, 0);
            var door = OnWall(g, "Door", Spr("ManorDoor_Open"), new Vector2(gx, WallBase), -930);
            var ds = new List<Dancer>(); var closed = new List<Vector2>(); var open = new List<Vector2>();
            int n = 0;
            for (float y = 1.1f; y >= FrontFeet + 0.05f; y -= 0.66f, n++)
            {
                ds.Add(Armour(g, new Vector2(gx, y)));
                closed.Add(new Vector2(gx, y) + Vector2.up * FeetToRoot);
                bool back = n < 5;
                float ox = gx + (n % 2 == 0 ? -1f : 1f) * (0.9f + (n % 3) * 0.6f);
                open.Add(new Vector2(ox, back ? 1.2f : -5.25f) + Vector2.up * FeetToRoot);
            }
            var block = g.gameObject.AddComponent<BoxCollider2D>();
            block.size = new Vector2(0.8f, Top - Bottom);
            var wall = g.gameObject.AddComponent<CrowdWall>();
            var so = new SerializedObject(wall);
            SetArray(so.FindProperty("dancers"), ds);
            var cp = so.FindProperty("closedAt"); cp.arraySize = closed.Count;
            var op = so.FindProperty("openAt"); op.arraySize = open.Count;
            for (int i = 0; i < closed.Count; i++) { cp.GetArrayElementAtIndex(i).vector2Value = closed[i]; op.GetArrayElementAtIndex(i).vector2Value = open[i]; }
            SetObj(so, "blocker", block);
            so.FindProperty("startClosed").boolValue = gx == 36f;   // the way on is shut until the hall is won
            so.ApplyModifiedPropertiesWithoutUndo();
            var gate = g.gameObject.AddComponent<ManorGate>();
            var gso = new SerializedObject(gate);
            SetObj(gso, "armour", wall); SetObj(gso, "door", door);
            SetObj(gso, "doorClosed", Spr("ManorDoor_Closed")); SetObj(gso, "doorOpen", Spr("ManorDoor_Open"));
            gso.ApplyModifiedPropertiesWithoutUndo();
            gates[gx] = gate;
        }

        // ---- Player, lying on the bed ----
        var player = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Player.prefab"));
        var bedFeet = new Vector2(bedAt.x, 1.75f);
        player.transform.position = bedFeet + Vector2.up * FeetToRoot;
        var fso = new SerializedObject(follow);
        SetObj(fso, "target", player.transform);
        fso.FindProperty("bounds").rectValue = new Rect(0, Bottom, W, Top - Bottom);
        fso.ApplyModifiedPropertiesWithoutUndo();

        // ---- Director ----
        var gm = new GameObject("GameManager");
        if (atmosphereType != null)
        {
            // Reference the shaders directly, so a player build keeps them (Shader.Find alone may not).
            var atmo = new SerializedObject(gm.AddComponent(atmosphereType));
            SetObj(atmo, "glowShader", AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/ManorGlow.shader"));
            SetObj(atmo, "mistShader", AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/ManorMist.shader"));
            SetObj(atmo, "mirrorShader", AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/ManorMirror.shader"));
            atmo.ApplyModifiedPropertiesWithoutUndo();
        }
        ManorFallbackFx fallback = null;
        if (atmosphereType == null)
        {
            fallback = gm.AddComponent<ManorFallbackFx>();
            var fb = new SerializedObject(fallback);
            SetObj(fb, "global", global);
            SetArray(fb.FindProperty("windows"), windows);
            SetArray(fb.FindProperty("candles"), candleLights);
            fb.ApplyModifiedPropertiesWithoutUndo();
        }
        var card = gm.AddComponent<LevelCard>();
        var cso = new SerializedObject(card);
        cso.FindProperty("number").intValue = 4;
        cso.FindProperty("title").stringValue = "THE DARK MANOR";
        cso.FindProperty("subtitle").stringValue = "The house of Madame Satan";
        cso.FindProperty("autoDelay").floatValue = -1f;
        cso.ApplyModifiedPropertiesWithoutUndo();

        var level = gm.AddComponent<ManorLevel>();
        var lso = new SerializedObject(level);
        SetObj(lso, "player", player.GetComponent<Health>());
        SetObj(lso, "cameraFollow", follow);
        SetObj(lso, "card", card);
        SetObj(lso, "fallbackFx", fallback);
        SetObj(lso, "circle", circle);
        SetArray(lso.FindProperty("chandeliers"), chandeliers);
        lso.FindProperty("levelBounds").rectValue = new Rect(0, Bottom, W, Top - Bottom);
        lso.FindProperty("bedFeet").vector2Value = bedFeet;
        lso.FindProperty("bedSortingOrder").intValue = bedOrder;
        lso.FindProperty("landFeet").vector2Value = new Vector2(bedAt.x + 1.1f, 0.15f);
        lso.FindProperty("introEndFeet").vector2Value = new Vector2(9.5f, -0.8f);
        SetObj(lso, "bookcase", secret);
        SetObj(lso, "bookcaseOpen", Spr("SecretBookcase_Open"));
        SetObj(lso, "stairGlow", stairGlow);
        lso.FindProperty("bookcaseFeet").vector2Value = new Vector2(bookAt.x, 1.2f);
        lso.FindProperty("nextScene").stringValue = "Basement";

        var areas = new (string t, string s, float x)[]
        {
            ("THE BEDCHAMBER", "", 0f),   // replaced by the level card
            ("THE GRAND HALL", "Madame Satan receives no guests", 14.5f),
            ("THE GALLERY", "Her ancestors are watching", 37f),
            ("THE CHAPEL", "Pray for a way out", 54f),
        };
        var ap = lso.FindProperty("areas"); ap.arraySize = areas.Length;
        for (int i = 0; i < areas.Length; i++)
        {
            var e = ap.GetArrayElementAtIndex(i);
            e.FindPropertyRelative("title").stringValue = areas[i].t;
            e.FindPropertyRelative("subtitle").stringValue = areas[i].s;
            e.FindPropertyRelative("startX").floatValue = areas[i].x;
        }

        GameObject cap = Prefab("OsCaras/Caras_Cap"), afro = Prefab("OsCaras/Caras_Afro"), big = Prefab("OsCaras/Caras_Big"),
            track = Prefab("OsCaras/Caras_Track");   // regular Os Caras only: the Tank is Shia (the dungeon's boss), the gargoyle the finale
        var fights = new (string name, float trigger, float x0, float[] close, float[] open, (GameObject p, Vector2 at, int wave)[] spawns)[]
        {
            ("Grand Hall", 17.5f, 12f, new[] { 14f }, new[] { 36f }, new[]
            {
                (cap, new Vector2(30f, -1.4f), 0), (afro, new Vector2(32f, -3.8f), 0), (track, new Vector2(26f, 0.6f), 0),
                (big, new Vector2(33f, -2.4f), 1), (cap, new Vector2(16.5f, -3.4f), 1), (track, new Vector2(29f, -4.6f), 1), (afro, new Vector2(23f, 0.7f), 1),
            }),
            ("Chapel", 50.5f, 48f, new[] { 46f }, new float[0], new[]
            {
                (cap, new Vector2(62f, -2.0f), 0), (track, new Vector2(64f, -4.2f), 0), (afro, new Vector2(60f, 0.4f), 0), (big, new Vector2(65f, -0.8f), 0),
                (big, new Vector2(63f, -1.6f), 1), (cap, new Vector2(48.5f, -4.2f), 1), (track, new Vector2(66f, -3.4f), 1), (afro, new Vector2(57f, -0.4f), 1),
            }),
        };
        var ep = lso.FindProperty("encounters"); ep.arraySize = fights.Length;
        for (int i = 0; i < fights.Length; i++)
        {
            var f = fights[i]; var e = ep.GetArrayElementAtIndex(i);
            e.FindPropertyRelative("name").stringValue = f.name;
            e.FindPropertyRelative("triggerX").floatValue = f.trigger;
            e.FindPropertyRelative("arena").rectValue = new Rect(f.x0, Bottom, 24f, Top - Bottom);   // 24u: wide enough for views up to ~2.2:1
            SetArray(e.FindPropertyRelative("closeOnEnter"), f.close.Select(x => gates[x]).ToList());
            SetArray(e.FindPropertyRelative("openOnClear"), f.open.Select(x => gates[x]).ToList());
            var sp = e.FindPropertyRelative("spawns"); sp.arraySize = f.spawns.Length;
            for (int j = 0; j < f.spawns.Length; j++)
            {
                var s = sp.GetArrayElementAtIndex(j);
                s.FindPropertyRelative("prefab").objectReferenceValue = f.spawns[j].p;
                s.FindPropertyRelative("position").vector2Value = f.spawns[j].at + Vector2.up * FeetToRoot;
                s.FindPropertyRelative("wave").intValue = f.spawns[j].wave;
            }
        }
        lso.ApplyModifiedPropertiesWithoutUndo();

        var finish = new GameObject("Finish").AddComponent<FinishSequence>();
        var fin = new SerializedObject(finish);
        SetObj(fin, "unlit", unlit);
        fin.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.SaveScene(scene, ScenePath);
        if (previous.IsValid()) SceneManager.SetActiveScene(previous);
        EditorSceneManager.CloseScene(scene, true);

        // Build order: the five game scenes first, in play order; anything else after.
        var rest = EditorBuildSettings.scenes.Where(s => !Order.Contains(s.path)).ToList();
        EditorBuildSettings.scenes = Order.Where(File.Exists).Select(p => new EditorBuildSettingsScene(p, true)).Concat(rest).ToArray();

        var title = SceneManager.GetSceneByPath(TitlePath);
        bool titleWasOpen = title.IsValid() && title.isLoaded;
        if (!titleWasOpen) title = EditorSceneManager.OpenScene(TitlePath, OpenSceneMode.Additive);
        foreach (var ts in title.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<TitleScreen>(true)))
        {
            var so = new SerializedObject(ts);
            so.FindProperty("gameScene").stringValue = "Manor";
            so.ApplyModifiedPropertiesWithoutUndo();
        }
        EditorSceneManager.SaveScene(title);
        if (!titleWasOpen) EditorSceneManager.CloseScene(title, true);

        Log.Append($"built {ScenePath} ({(atmosphereType != null ? "ManorAtmosphere" : "fallback fx")}, {armourCount} armour)\n");
        Log.Append("build order: " + string.Join(" -> ", EditorBuildSettings.scenes.Select(s => Path.GetFileNameWithoutExtension(s.path))) + "\n");
        return Log.ToString();
    }
}

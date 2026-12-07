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

// Level 3, the first level: the nightclub basement. Felipe comes down the stairs past the bar, fights on and past the
// dance floor among a silhouetted crowd in fog and strobe, and leaves through an old iron door down into the dungeon.
//   BasementStage.BuildScene()  builds Assets/Scenes/Basement.unity, puts the build order at
//                               Title -> Basement -> Dungeon -> Brawler and starts the game from it.
//   BasementStage.LevelCards()  adds the "LEVEL 1 / THE ESCAPE" card to Brawler (the dungeon's comes from DungeonStage).
// Art comes from Assets/Sprites/Basement (AgentScripts/BasementArt.cs); anything missing gets a flat placeholder in
// Assets/Sprites/BasementPlaceholder. The fog/beams/strobe and enemy silhouettes come from ClubAtmosphere and
// ClubSilhouette when those scripts exist; until then BasementFallbackFx and a dark tint stand in.
public static class BasementStage
{
    const string ArtDir = "Assets/Sprites/Basement";
    const string PhDir = "Assets/Sprites/BasementPlaceholder";
    const string ScenePath = "Assets/Scenes/Basement.unity";
    const string DungeonPath = "Assets/Scenes/Dungeon.unity";
    const string BrawlerPath = "Assets/Scenes/Brawler.unity";
    const string TitlePath = "Assets/Scenes/Title.unity";
    const string UnlitGuid = "9dfc825aed78fcd4ba02077103263b40";   // URP Sprite-Unlit-Default

    // ---- Layout (world units), shared with the art brief. Level x 0..64, y -6..6. ----
    const float W = 64f, Bottom = -6f, Top = 6f, WallBase = 1.4f;
    const float FeetToRoot = 0.38f, CharRadius = 0.4f;
    const float BackFeet = 1.35f, FrontFeet = -5.45f;
    static readonly Vector2 StairTop = new(1.2f, 5.8f), StairBottom = new(5.2f, 1.3f);
    const float BarX0 = 7f, BarX1 = 15f, BarFront = 1.2f, BarFeet = 0.75f;   // feet stop in front of the bar
    static readonly float[] Fixtures = { 18f, 22f, 26f, 30f, 34f, 38f, 42f };
    const float FixtureY = 5.4f;
    const float DoorX = 61f;
    static readonly float[] WallX = { 16f, 36f, 44f };   // crowd walls

    static readonly Color Pink = new(1f, 0.25f, 0.7f), Cyan = new(0.2f, 0.85f, 1f);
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

    static float Hash(int x, int y) { unchecked { uint h = (uint)(x * 374761393 + y * 668265263); h = (h ^ (h >> 13)) * 1274126177; return (h & 0xffff) / 65535f; } }

    // A dancer silhouette: head, torso, legs, arms in one of a few poses (variant), frame b a step on.
    static Func<int, int, Color32> DancerShape(int variant, bool b)
    {
        return (x, y) =>
        {
            float cx = 14f + (b ? (variant % 2 == 0 ? 1f : -1f) : 0f);
            Color32 k = C(30, 26, 36);
            // head
            if (new Vector2(x - cx, y - 46f).magnitude < 4.2f) return k;
            // torso
            if (y >= 24 && y <= 41 && Mathf.Abs(x - cx) <= 5f - (41 - y) * 0.06f) return k;
            // legs, apart on frame b
            float spread = b ? 3.5f : 2f;
            if (y < 24 && (Mathf.Abs(x - (cx - spread - (24 - y) * 0.05f)) < 2f || Mathf.Abs(x - (cx + spread + (24 - y) * 0.05f)) < 2f)) return k;
            // arms
            bool up = variant switch { 0 => true, 1 => b, 2 => !b, 3 => false, 4 => true, _ => b };
            for (int side = -1; side <= 1; side += 2)
            {
                Vector2 sh = new(cx + side * 4.5f, 39f);
                Vector2 hand = up ? new Vector2(cx + side * (variant == 4 ? 3f : 8f), 53f + (b ? 1 : 0)) : new Vector2(cx + side * 9f, 27f + (b ? 4 : 0));
                if (variant == 4 && side == 1) hand = new Vector2(cx + 6f, 52f);   // phone up
                Vector2 p = new(x, y), d = hand - sh;
                float t = Mathf.Clamp01(Vector2.Dot(p - sh, d) / d.sqrMagnitude);
                if ((sh + d * t - p).magnitude < 1.6f) return k;
                if (variant == 4 && side == 1 && Mathf.Abs(x - hand.x) < 1.6f && y >= hand.y && y < hand.y + 4) return C(170, 220, 255);   // the screen
            }
            return Clear;
        };
    }

    // Flat stand-ins with the sizes and pivots BasementArt.cs is asked for.
    static Sprite Placeholder(string name)
    {
        int w, h; Vector2 pivot = new(0.5f, 0f);
        Func<int, int, Color32> px;
        switch (name)
        {
            case "BasementFloor":
                w = 2048; h = 384; pivot = Vector2.zero;
                px = (x, y) =>
                {
                    float wx = x / 32f, wy = y / 32f + Bottom;
                    if (wy < -5.5f) return C(12, 10, 16);
                    if (wy >= WallBase)
                    {
                        // The flight of stairs down the wall at the left.
                        float along = Mathf.InverseLerp(StairTop.x - 0.7f, StairBottom.x + 0.3f, wx);
                        float treadY = Mathf.Lerp(StairTop.y + 0.2f, StairBottom.y, along);
                        if (wx > StairTop.x - 0.8f && wx < StairBottom.x + 0.6f && wy < treadY + 0.05f && wy > treadY - 0.9f)
                            return Mathf.Repeat(wx * 12f / (StairBottom.x - StairTop.x), 1f) < 0.12f ? C(90, 86, 100) : C(52, 48, 60);
                        if (wx > DoorX - 3.2f)   // old gothic stone round the door
                            return ((int)(wx * 2.2f) + (int)(wy * 3.3f)) % 2 == 0 ? C(58, 54, 66) : C(50, 46, 58);
                        if (wx > BarX0 && wx < BarX1 && wy > 2.6f && wy < 4.6f)   // backlit shelves of bottles
                            return Mathf.Repeat(wy * 2f, 1f) < 0.1f ? C(120, 90, 70) : (x / 5 + y / 9) % 3 == 0 ? C(110, 60, 120) : C(40, 34, 50);
                        if (wy > 5.15f) return (x / 6) % 4 == 0 ? C(80, 80, 92) : C(30, 28, 36);   // truss
                        return Hash(x / 8, y / 4) < 0.5f ? C(46, 42, 52) : C(42, 38, 48);
                    }
                    // Glossy floor: dark tiles, pink and cyan glints.
                    bool seam = x % 48 == 0 || y % 32 == 0;
                    float glint = Mathf.Sin(wx * 0.9f + wy * 0.3f) * Mathf.Sin(wx * 0.37f - wy * 0.8f);
                    if (seam) return C(16, 14, 22);
                    if (glint > 0.9f) return wx % 8f < 4f ? C(90, 40, 90) : C(40, 80, 100);
                    return C(28, 25, 36);
                };
                break;
            case "Bar":
                w = 256; h = 58;
                px = (x, y) => y > 50 ? C(110, 80, 60) : y > 46 ? C(60, 40, 30) : (x % 32 < 2 ? C(30, 22, 20) : C(70, 46, 36));
                break;
            case "BarStool": w = 20; h = 35; px = (x, y) => y > 30 ? C(140, 40, 60) : Mathf.Abs(x - 10) < 2 || y < 2 ? C(70, 70, 80) : Clear; break;
            case "SpeakerStack":
                w = 52; h = 96;
                px = (x, y) => { float d1 = new Vector2(x - 26, y - 28).magnitude, d2 = new Vector2(x - 26, y - 72).magnitude; return d1 < 14 || d2 < 9 ? C(18, 18, 22) : (d1 < 16 || d2 < 11) ? C(70, 70, 80) : C(34, 32, 40); };
                break;
            case "DJBooth": w = 128; h = 70; px = (x, y) => y > 62 ? (x > 30 && x < 98 ? C(60, 200, 255) : C(50, 46, 58)) : C(26, 24, 32); break;
            case "CrateStack": w = 52; h = 52; px = (x, y) => x % 26 < 2 || y % 26 < 2 ? C(40, 30, 22) : C(92, 70, 48); break;
            case "SteelColumn": w = 22; h = 160; px = (x, y) => x < 4 || x > 17 ? C(56, 58, 66) : (y % 20 == 0 ? C(90, 92, 100) : C(40, 42, 50)); break;
            case "ExitDoor_Closed":
            case "ExitDoor_Open":
                w = 58; h = 90;
                bool open = name.EndsWith("Open");
                px = (x, y) =>
                {
                    float arch = y < 66 ? 0f : (y - 66) * 0.9f;
                    bool inFrame = x >= 2 + arch * 0.4f && x < 56 - arch * 0.4f && y < 88;
                    if (!inFrame) return Clear;
                    bool frame = x < 7 || x > 50 || y > 82;
                    if (frame) return C(64, 58, 70);
                    if (!open) return (x % 10 == 0 || y % 22 == 0) ? C(30, 28, 30) : C(58, 46, 40);
                    if (x < 15) return C(50, 40, 36);   // the door, swung in
                    return (y % 9 < 2 && y < 40) ? C(30, 34, 48) : C(6, 7, 12);   // stone steps down into the dark
                };
                break;
            case "NeonSign_Bar":
                w = 64; h = 24; pivot = new Vector2(0.5f, 0.5f);
                px = (x, y) => (x is > 4 and < 60 && (y == 2 || y == 21)) || (y is > 2 and < 21 && (x == 5 || x == 59)) || (y is > 6 and < 17 && x % 14 < 3 && x > 10 && x < 54) ? C(255, 80, 190) : Clear;
                break;
            case "NeonSign_Club":
                w = 128; h = 28; pivot = new Vector2(0.5f, 0.5f);
                px = (x, y) => (x is > 2 and < 126 && (y == 2 || y == 25)) || (y is > 6 and < 21 && x % 15 < 3 && x > 8 && x < 120) ? C(80, 220, 255) : Clear;
                break;
            case "BarBottle":
                w = 6; h = 14;
                px = (x, y) => y > 9 ? (x is 2 or 3 ? C(70, 120, 70) : Clear) : C(60, 140, 80, 230);
                break;
            case "PhBeam":
                w = 64; h = 256; pivot = new Vector2(0.5f, 1f);
                px = (x, y) =>
                {
                    float down = 1f - y / 255f;                         // 0 at the lamp, 1 at the floor
                    float half = Mathf.Lerp(0.04f, 0.5f, down);
                    float across = Mathf.Abs((x + 0.5f) / w - 0.5f) / half;
                    if (across > 1f) return Clear;
                    float a = (1f - across * across) * Mathf.Lerp(0.9f, 0.25f, down);
                    return C(255, 255, 255, (int)(255 * a));
                };
                break;
            case "PhFog":
                w = 256; h = 96; pivot = new Vector2(0.5f, 0.5f);
                px = (x, y) =>
                {
                    float n = Mathf.PerlinNoise(x * 0.025f, y * 0.06f) * 0.65f + Mathf.PerlinNoise(x * 0.07f + 9f, y * 0.13f) * 0.35f;
                    float edge = Mathf.Clamp01(Mathf.Min(x, w - 1 - x) / 40f) * Mathf.Clamp01(Mathf.Min(y, h - 1 - y) / 28f);
                    return C(255, 255, 255, (int)(255 * Mathf.Clamp01(n * 1.3f - 0.2f) * edge));
                };
                break;
            default:
                if (name.StartsWith("Dancer_"))
                {
                    w = 28; h = 54;
                    int v = name[7] - '0'; bool b = name.EndsWith("_b");
                    px = DancerShape(v, b);
                    break;
                }
                return null;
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
        imp.SetTextureSettings(st);
        bool soft = name is "PhBeam" or "PhFog";
        imp.filterMode = soft ? FilterMode.Bilinear : FilterMode.Point; imp.mipmapEnabled = false; imp.alphaIsTransparency = true;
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

    static void PlaceMin(SpriteRenderer sr, Vector2 min) => sr.transform.position = (Vector3)(min - (Vector2)sr.sprite.bounds.min);

    // A y-sorted object standing on a ground point. Art is placed by its bounds' bottom-centre, whatever the pivot.
    static Transform Standing(Transform parent, string name, Sprite s, Vector2 ground, float radius = 0f)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = ground + Vector2.up * FeetToRoot;
        go.AddComponent<SortingGroup>(); go.AddComponent<YSort>();
        var sr = Sprite(go.transform, "Art", s, 0, ground);
        var b = s.bounds;
        sr.transform.position = (Vector3)(ground - new Vector2(b.center.x, b.min.y));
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
    static GameObject Need(string path) => Prefab(path) ?? throw new System.Exception($"Assets/Prefabs/{path}.prefab is missing: run NewEnemies.All first");

    static Type FindType(string name) => TypeCache.GetTypesDerivedFrom<MonoBehaviour>().FirstOrDefault(t => t.Name == name);

    static Sprite[] DancerFrames(int v) => new[] { Spr($"Dancer_{v}_a"), Spr($"Dancer_{v}_b") };

    static int dancerCount;
    static Dancer MakeDancer(Transform parent, Vector2 ground, int variant = -1)
    {
        int v = variant >= 0 ? variant : dancerCount % 6;
        var frames = DancerFrames(v);
        var root = Standing(parent, $"Dancer_{dancerCount}", frames[0], ground);
        var sr = root.GetComponentInChildren<SpriteRenderer>();
        sr.flipX = dancerCount % 3 == 1;
        float scale = 0.92f + (dancerCount * 37 % 17) / 100f;
        sr.transform.localScale = Vector3.one * scale;
        sr.transform.position = (Vector3)(ground - new Vector2(frames[0].bounds.center.x, frames[0].bounds.min.y) * scale);
        var d = root.gameObject.AddComponent<Dancer>();
        d.Setup(sr, frames, (dancerCount * 0.37f) % 2f, dancerCount % 4 == 3 ? 2 : 1);
        dancerCount++;
        return d;
    }

    // ---------------- The scene ----------------
    public static string BuildScene()
    {
        Log.Clear(); cache.Clear(); dancerCount = 0;
        unlit = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(UnlitGuid));
        layers = SortingLayer.layers.Select(l => l.id).ToArray();
        var circle = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Sprites/Placeholder/Circle.png");
        var atmosphereType = FindType("ClubAtmosphere");

        var active = SceneManager.GetActiveScene().path;
        if (string.IsNullOrEmpty(active) || active == ScenePath) EditorSceneManager.OpenScene(TitlePath, OpenSceneMode.Single);
        var previous = SceneManager.GetActiveScene();
        var existing = SceneManager.GetSceneByPath(ScenePath);
        if (existing.IsValid()) EditorSceneManager.CloseScene(existing, true);
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        SceneManager.SetActiveScene(scene);

        // Camera, dim violet ambient (the strobe lifts it on every beat).
        var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
        var cam = camGo.AddComponent<Camera>();
        cam.orthographic = true; cam.orthographicSize = 5.5f;
        cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.03f, 0.02f, 0.05f);
        camGo.transform.position = new Vector3(4f, 0f, -10f);
        camGo.AddComponent<AudioListener>();
        var follow = camGo.AddComponent<CameraFollow>();
        var global = new GameObject("Global Light 2D").AddComponent<Light2D>();
        global.lightType = Light2D.LightType.Global;
        global.color = new Color(0.78f, 0.6f, 0.95f); global.intensity = 0.42f;

        var arena = new GameObject("Arena").transform;
        var floor = Sprite(arena, "Floor", Spr("BasementFloor"), -1000, Vector3.zero);
        PlaceMin(floor, new Vector2(0, Bottom));

        var walls = new GameObject("Walls").transform; walls.SetParent(arena, false);
        float BackWall(float feet) => feet + FeetToRoot + CharRadius;
        Box(walls, "Wall_Back", new Vector2(-1, BackWall(BackFeet)), new Vector2(W + 1, Top + 1));
        Box(walls, "Wall_Front", new Vector2(-1, Bottom - 1), new Vector2(W + 1, FrontFeet + FeetToRoot - CharRadius));
        Box(walls, "Wall_West", new Vector2(-1, Bottom - 1), new Vector2(0.2f, Top + 1));
        Box(walls, "Wall_East", new Vector2(W - 0.2f, Bottom - 1), new Vector2(W + 1, Top + 1));

        // ---- The bar ----
        var props = new GameObject("Props").transform; props.SetParent(arena, false);
        var lights = new GameObject("Lights").transform; lights.SetParent(arena, false);
        var bar = Standing(props, "Bar", Spr("Bar"), new Vector2((BarX0 + BarX1) * 0.5f, BarFront));
        Box(bar, "Counter", new Vector2(BarX0 - 0.2f, BarFeet + FeetToRoot + CharRadius - 0.05f), new Vector2(BarX1 + 0.2f, BarFront + 1.4f));
        var barArt = bar.GetComponentInChildren<SpriteRenderer>();
        float barTop = barArt.bounds.max.y - 0.34f;   // on the counter top (bar art row 47 of 58), just behind the glasses
        var bottle = Sprite(bar, "Bottle", Spr("BarBottle"), 2, Vector3.zero);
        Vector2 bottleFrom = new(13.3f, barTop),   // between the beer taps and the wine glass
                bottleTo = new(10.8f, barTop);   // just short of the pint drawn at bar px 112-117 (x 10.5-10.69)
        bottle.transform.position = bottleFrom;
        foreach (float sx in new[] { 8.6f, 10.2f, 11.8f, 13.4f })   // positions from BasementArt.Placement
            Standing(props, "BarStool", Spr("BarStool"), new Vector2(sx, 0.45f));
        // The bartender behind the counter, and a couple of regulars on stools.
        var bartenderDancer = MakeDancer(props, new Vector2(12.6f, 2.05f), 3);
        var bartender = bartenderDancer.transform; bartender.name = "Bartender";
        Object.DestroyImmediate(bartenderDancer);   // he doesn't dance; he's working
        foreach (var (x, v) in new[] { (8.6f, 5), (13.4f, 2) })
        {
            var pat = MakeDancer(props, new Vector2(x, 0.5f), v);
            pat.GetComponentInChildren<SpriteRenderer>().transform.position += Vector3.up * 0.3f;   // perched on a stool
        }
        var neonBar = Sprite(lights, "Neon_Bar", Spr("NeonSign_Bar"), -900, new Vector3(11f, 5.45f));
        neonBar.sharedMaterial = unlit;
        Light(lights, "Neon_Bar_Light", new Vector2(11f, 4.3f), Pink, 1.1f, 4.5f);
        Light(lights, "Bar_Shelf_Light", new Vector2(11f, 2.6f), new Color(1f, 0.7f, 0.45f), 0.8f, 4f);
        Light(lights, "Stair_Light", new Vector2(2.5f, 4.2f), new Color(0.6f, 0.65f, 1f), 0.7f, 3.5f);

        // ---- Dance floor ----
        foreach (float sx in new[] { 26.4f, 33.6f })
        {
            var spk = Standing(props, "Speaker", Spr("SpeakerStack"), new Vector2(sx, 1.3f)).gameObject.AddComponent<BoxCollider2D>();
            spk.size = new Vector2(1.5f, 0.6f); spk.offset = new Vector2(0, -FeetToRoot + 0.2f);
        }
        var dj = Standing(props, "DJBooth", Spr("DJBooth"), new Vector2(30f, 1.25f));
        var djBox = dj.gameObject.AddComponent<BoxCollider2D>(); djBox.size = new Vector2(3.8f, 0.7f); djBox.offset = new Vector2(0, -FeetToRoot + 0.2f);
        // The DJ, raised behind the decks so he shows above them: DJ Blackout, the level's boss (DJBossSetup builds him),
        // or a placeholder dancer until he's been built.
        var djPrefab = Prefab("Bosses/DJBlackout");
        DJBoss djBoss = null;
        if (djPrefab)
        {
            var djGo = (GameObject)PrefabUtility.InstantiatePrefab(djPrefab, props);
            djGo.name = "DJBlackout";
            djGo.transform.position = new Vector2(30f, 2.45f) + Vector2.up * FeetToRoot;
            djBoss = djGo.GetComponent<DJBoss>();
        }
        else MakeDancer(props, new Vector2(30.4f, 2.45f), 0).name = "DJ";
        foreach (float cx in new[] { 16.3f, 43.7f })
            Standing(props, "Column", Spr("SteelColumn"), new Vector2(cx, 1.2f), 0.3f);
        var neonClub = Sprite(lights, "Neon_Club", Spr("NeonSign_Club"), -900, new Vector3(30f, 4.5f));
        neonClub.sharedMaterial = unlit;
        Light(lights, "Neon_Club_Light", new Vector2(30f, 4f), Cyan, 1.1f, 5f);

        // The crowd: a back row along the wall, a few at the front edge.
        var crowdRoot = new GameObject("Crowd").transform; crowdRoot.SetParent(arena, false);
        for (float x = 18.6f; x < 43f; x += 1.15f)
        {
            if (Mathf.Abs(x - 30f) < 4.6f) continue;   // the DJ booth and its speakers
            MakeDancer(crowdRoot, new Vector2(x + Mathf.Sin(x * 3f) * 0.25f, 1.05f + Mathf.Sin(x * 7f) * 0.15f));
        }
        foreach (float x in new[] { 20.5f, 27f, 33.5f, 40f })
            MakeDancer(crowdRoot, new Vector2(x, -5.3f));

        // Crowd walls: closed, a line packed across the floor; open, drawn back to the wall and the front edge.
        var crowdWalls = new Dictionary<float, CrowdWall>();
        foreach (float gx in WallX)
        {
            var g = new GameObject($"CrowdWall_{gx}").transform; g.SetParent(crowdRoot, false);
            g.position = new Vector3(gx, 0, 0);
            var ds = new List<Dancer>(); var closed = new List<Vector2>(); var open = new List<Vector2>();
            int n = 0;
            for (float y = 1.1f; y >= FrontFeet + 0.05f; y -= 0.62f, n++)
            {
                var d = MakeDancer(g, new Vector2(gx, y));
                ds.Add(d);
                closed.Add(new Vector2(gx + (n % 2 == 0 ? -0.22f : 0.22f), y) + Vector2.up * FeetToRoot);
                bool toBack = n < 6;
                float ox = gx + (n % 2 == 0 ? -1f : 1f) * (0.6f + (n % 3) * 0.55f);
                open.Add(new Vector2(ox, toBack ? 1.15f - (n % 2) * 0.2f : -5.25f + (n % 2) * 0.15f) + Vector2.up * FeetToRoot);
            }
            var block = g.gameObject.AddComponent<BoxCollider2D>();
            block.size = new Vector2(0.8f, Top - Bottom); block.offset = Vector2.zero;
            var wall = g.gameObject.AddComponent<CrowdWall>();
            var so = new SerializedObject(wall);
            SetArray(so.FindProperty("dancers"), ds);
            var cp = so.FindProperty("closedAt"); cp.arraySize = closed.Count;
            var op = so.FindProperty("openAt"); op.arraySize = open.Count;
            for (int i = 0; i < closed.Count; i++) { cp.GetArrayElementAtIndex(i).vector2Value = closed[i]; op.GetArrayElementAtIndex(i).vector2Value = open[i]; }
            SetObj(so, "blocker", block);
            so.FindProperty("startClosed").boolValue = gx == 36f;   // the far side of the floor is packed until the first fight is won
            so.ApplyModifiedPropertiesWithoutUndo();
            crowdWalls[gx] = wall;
        }

        // ---- Back corridor and the way out ----
        foreach (var c in new[] { new Vector2(48.6f, 1.05f), new Vector2(57.3f, 0.85f) })
        {
            var crate = Standing(props, "Crates", Spr("CrateStack"), c).gameObject.AddComponent<BoxCollider2D>();
            crate.size = new Vector2(1.4f, 0.5f); crate.offset = new Vector2(0, -FeetToRoot + 0.2f);
        }
        Light(lights, "Fluorescent", new Vector2(51f, 3.6f), new Color(0.75f, 1f, 0.9f), 0.6f, 4.5f);
        var doorSr = Sprite(arena, "ExitDoor", Spr("ExitDoor_Closed"), -950, Vector3.zero);
        var db = doorSr.sprite.bounds;
        doorSr.transform.position = (Vector3)(new Vector2(DoorX, WallBase) - new Vector2(db.center.x, db.min.y));
        var doorLight = Light(lights, "Door_Draft_Light", new Vector2(DoorX, WallBase + 0.4f), new Color(0.45f, 0.65f, 1f), 1.6f, 3.6f);
        doorLight.enabled = false;

        // ---- Atmosphere ----
        var gm = new GameObject("GameManager");
        var spots = new List<Transform>(); var fog = new List<SpriteRenderer>(); var fogSpeeds = new List<float>();
        if (atmosphereType != null)
        {
            // Reference the shaders and material directly, so a player build keeps them (Shader.Find alone may not).
            var atmo = new SerializedObject(gm.AddComponent(atmosphereType));
            SetObj(atmo, "fogShader", AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/ClubFog.shader"));
            SetObj(atmo, "flashShader", AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/ClubFlash.shader"));
            SetObj(atmo, "silhouetteMaterial", AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Silhouette.mat"));
            atmo.ApplyModifiedPropertiesWithoutUndo();
        }
        else
        {
            var fx = new GameObject("FallbackFx").transform; fx.SetParent(lights, false);
            for (int i = 0; i < Fixtures.Length; i++)
            {
                var col = i % 2 == 0 ? Pink : Cyan;
                var spot = new GameObject($"Spot_{Fixtures[i]}").transform; spot.SetParent(fx, false);
                spot.position = new Vector3(Fixtures[i], FixtureY, 0);
                var beam = Sprite(spot, "Beam", Spr("PhBeam"), 2400, spot.position);
                beam.sharedMaterial = unlit; beam.color = new Color(col.r, col.g, col.b, 0.22f);
                beam.transform.localScale = new Vector3(1.4f, (FixtureY + 0.6f) / 8f, 1f);
                var l = Light(spot, "Pool", new Vector2(Fixtures[i], -0.6f), col, 1.3f, 2.6f);
                spots.Add(spot);
            }
            var fogTints = new[] { new Color(0.9f, 0.45f, 0.85f, 0.3f), new Color(0.4f, 0.75f, 0.95f, 0.26f), new Color(0.85f, 0.5f, 0.9f, 0.22f), new Color(0.5f, 0.8f, 1f, 0.12f) };
            var fogAt = new[] { new Vector3(12f, 1.4f), new Vector3(38f, 0.6f), new Vector3(28f, -2.6f), new Vector3(46f, -4.4f) };
            for (int i = 0; i < fogAt.Length; i++)
            {
                var f = Sprite(fx, $"Fog_{i}", Spr("PhFog"), i < 3 ? -900 + i : 2600, fogAt[i]);
                f.sharedMaterial = unlit; f.color = fogTints[i];
                f.transform.localScale = new Vector3(4.6f, 2.6f, 1f);
                fog.Add(f); fogSpeeds.Add(0.15f + i * 0.07f);
            }
            for (int i = 0; i < 3; i++)   // the same fog again further along, so it fills the floor
            {
                var src = fog[i];
                var f = Object.Instantiate(src, fx); f.name = $"Fog_{i}b";
                f.transform.position = src.transform.position + new Vector3(i == 0 ? 36f : -22f, 0.3f, 0f);
                fog.Add(f); fogSpeeds.Add(0.12f + i * 0.05f);
            }
        }

        // ---- Player, at the top of the stairs (the intro walks him down) ----
        var player = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Player.prefab"));
        player.transform.position = StairTop + Vector2.up * FeetToRoot;
        var fso = new SerializedObject(follow);
        SetObj(fso, "target", player.transform);
        fso.FindProperty("bounds").rectValue = new Rect(0, Bottom, W, Top - Bottom);
        fso.ApplyModifiedPropertiesWithoutUndo();

        // ---- Director ----
        var card = gm.AddComponent<LevelCard>();
        var cso = new SerializedObject(card);
        cso.FindProperty("number").intValue = 3;
        cso.FindProperty("title").stringValue = "THE BASEMENT";
        cso.FindProperty("subtitle").stringValue = "Club Subterra, beneath Rua 1033";
        cso.FindProperty("autoDelay").floatValue = -1f;
        cso.ApplyModifiedPropertiesWithoutUndo();

        BasementFallbackFx fallback = null;
        if (atmosphereType == null)
        {
            fallback = gm.AddComponent<BasementFallbackFx>();
            var fb = new SerializedObject(fallback);
            SetObj(fb, "global", global);
            SetArray(fb.FindProperty("spots"), spots);
            SetArray(fb.FindProperty("fog"), fog);
            var fsp = fb.FindProperty("fogSpeed"); fsp.arraySize = fogSpeeds.Count;
            for (int i = 0; i < fogSpeeds.Count; i++) fsp.GetArrayElementAtIndex(i).floatValue = fogSpeeds[i];
            fb.ApplyModifiedPropertiesWithoutUndo();
        }

        var level = gm.AddComponent<BasementLevel>();
        var lso = new SerializedObject(level);
        SetObj(lso, "player", player.GetComponent<Health>());
        SetObj(lso, "cameraFollow", follow);
        SetObj(lso, "card", card);
        SetObj(lso, "fallbackFx", fallback);
        SetObj(lso, "circle", circle);
        SetObj(lso, "bartender", bartender);
        SetObj(lso, "bottle", bottle.transform);
        lso.FindProperty("bottleFrom").vector2Value = bottleFrom;
        lso.FindProperty("bottleTo").vector2Value = bottleTo;
        lso.FindProperty("levelBounds").rectValue = new Rect(0, Bottom, W, Top - Bottom);
        lso.FindProperty("stairTop").vector2Value = StairTop;
        lso.FindProperty("stairBottom").vector2Value = StairBottom;
        lso.FindProperty("barWalkY").floatValue = -0.25f;   // in front of the stools
        SetObj(lso, "door", doorSr);
        SetObj(lso, "doorOpen", Spr("ExitDoor_Open"));
        SetObj(lso, "doorLight", doorLight);
        lso.FindProperty("doorFeet").vector2Value = new Vector2(DoorX, 1.2f);
        lso.FindProperty("nextScene").stringValue = "Dungeon";

        var areas = new (string t, string s, float x)[]
        {
            ("THE BAR", "", 0f),   // replaced by the level card
            ("THE DANCE FLOOR", "Nobody leaves the floor", 17f),
            ("THE BACK CORRIDOR", "Staff only", 45f),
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
            track = Prefab("OsCaras/Caras_Track");   // regular Os Caras only: the Tank is ShyBuff (the dungeon's boss), the gargoyle the finale
        // The club's own: the bouncer (grabs and throws) and ravers who dash in out of the fog at the arena's edges.
        GameObject bouncer = Need("OsCaras/Bouncer"), raver = Need("OsCaras/Raver");
        var fights = new (string name, float trigger, float x0, float[] close, float[] open, (GameObject p, Vector2 at, int wave)[] spawns)[]
        {
            ("Dance Floor", 19.5f, 16f, new[] { 16f }, new[] { 36f }, new[]
            {
                (cap, new Vector2(32f, -1.2f), 0), (afro, new Vector2(33f, -4.0f), 0), (track, new Vector2(27f, 0.7f), 0),
                (raver, new Vector2(35.2f, -3.2f), 0),
                (bouncer, new Vector2(34f, -2.6f), 1), (cap, new Vector2(18.5f, -3.6f), 1), (afro, new Vector2(31f, -4.6f), 1), (track, new Vector2(24f, 0.8f), 1),
                (raver, new Vector2(16.8f, -1.0f), 1), (big, new Vector2(33f, 0.2f), 1),
            }),
            ("Back Corridor", 46.5f, 44f, new[] { 44f }, new float[0], new[]
            {
                (cap, new Vector2(57f, -2.0f), 0), (track, new Vector2(59f, -4.2f), 0), (bouncer, new Vector2(55f, 0.5f), 0),
                (raver, new Vector2(63.2f, -2.8f), 0),
                (big, new Vector2(58f, -1.5f), 1), (bouncer, new Vector2(46f, -4.4f), 1), (track, new Vector2(57f, -3.6f), 1), (cap, new Vector2(52f, -0.6f), 1),
                (raver, new Vector2(44.8f, -1.2f), 1), (raver, new Vector2(63.2f, -4.4f), 1), (afro, new Vector2(60f, 0.3f), 1),
            }),
        };
        var ep = lso.FindProperty("encounters"); ep.arraySize = fights.Length;
        for (int i = 0; i < fights.Length; i++)
        {
            var f = fights[i]; var e = ep.GetArrayElementAtIndex(i);
            e.FindPropertyRelative("name").stringValue = f.name;
            e.FindPropertyRelative("triggerX").floatValue = f.trigger;
            e.FindPropertyRelative("arena").rectValue = new Rect(f.x0, Bottom, 20f, Top - Bottom);
            SetArray(e.FindPropertyRelative("closeOnEnter"), f.close.Select(x => crowdWalls[x]).ToList());
            SetArray(e.FindPropertyRelative("openOnClear"), f.open.Select(x => crowdWalls[x]).ToList());
            var sp = e.FindPropertyRelative("spawns"); sp.arraySize = f.spawns.Length;
            for (int j = 0; j < f.spawns.Length; j++)
            {
                var s = sp.GetArrayElementAtIndex(j);
                s.FindPropertyRelative("prefab").objectReferenceValue = f.spawns[j].p;
                s.FindPropertyRelative("position").vector2Value = f.spawns[j].at + Vector2.up * FeetToRoot;
                s.FindPropertyRelative("wave").intValue = f.spawns[j].wave;
            }
            // The Dance Floor's boss: DJ Blackout takes over from his booth once its waves are down.
            bool bossRoom = f.name == "Dance Floor" && djBoss;
            e.FindPropertyRelative("boss").objectReferenceValue = bossRoom ? djBoss : null;
            e.FindPropertyRelative("bossTitle").stringValue = bossRoom ? "DJ BLACKOUT" : "";
            e.FindPropertyRelative("bossSubtitle").stringValue = bossRoom ? "Resident DJ of Club Subterra" : "";
            e.FindPropertyRelative("bossLine").stringValue = bossRoom ? "It seems nobody told you..." : "";
            e.FindPropertyRelative("bossLine2").stringValue = bossRoom ? "It's a PRIVATE PARTY!!" : "";
            e.FindPropertyRelative("bossMusic").stringValue = "music_djboss";   // his fight loop; the frenzy loop is on DJBoss
        }
        lso.ApplyModifiedPropertiesWithoutUndo();

        var finish = new GameObject("Finish").AddComponent<FinishSequence>();
        var fin = new SerializedObject(finish);
        SetObj(fin, "unlit", unlit);
        fin.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.SaveScene(scene, ScenePath);
        if (previous.IsValid()) SceneManager.SetActiveScene(previous);
        EditorSceneManager.CloseScene(scene, true);

        // Build order: Title -> Basement -> Dungeon -> Brawler.
        var list = EditorBuildSettings.scenes.Where(s => s.path != ScenePath).ToList();
        list.Insert(list.FindIndex(s => s.path == TitlePath) + 1, new EditorBuildSettingsScene(ScenePath, true));
        EditorBuildSettings.scenes = list.ToArray();

        var title = OpenAdditive(TitlePath, out bool wasOpen);
        foreach (var ts in title.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<TitleScreen>(true)))
        {
            var so = new SerializedObject(ts);
            so.FindProperty("gameScene").stringValue = "Basement";
            so.ApplyModifiedPropertiesWithoutUndo();
        }
        EditorSceneManager.SaveScene(title);
        if (!wasOpen) EditorSceneManager.CloseScene(title, true);

        Log.Append($"built {ScenePath} ({(atmosphereType != null ? "ClubAtmosphere" : "fallback fx")}, {dancerCount} dancers)\n");
        Log.Append("build order: " + string.Join(" -> ", EditorBuildSettings.scenes.Select(s => Path.GetFileNameWithoutExtension(s.path))) + "\n");
        return Log.ToString();
    }

    static Scene OpenAdditive(string path, out bool wasOpen)
    {
        var s = SceneManager.GetSceneByPath(path);
        wasOpen = s.IsValid() && s.isLoaded;
        if (wasOpen && s.isDirty) throw new Exception(path + " is open with unsaved changes; save or close it first");
        return wasOpen ? s : EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
    }

    // ---------------- Level 1's card, on the street ----------------
    public static string LevelCards()
    {
        var scene = OpenAdditive(BrawlerPath, out bool wasOpen);
        var gm = scene.GetRootGameObjects().First(g => g.GetComponent<StreetLevel>());
        foreach (var old in gm.GetComponents<LevelCard>()) Object.DestroyImmediate(old);
        var card = gm.AddComponent<LevelCard>();
        var so = new SerializedObject(card);
        so.FindProperty("number").intValue = 1;
        so.FindProperty("title").stringValue = "THE ESCAPE";
        so.FindProperty("subtitle").stringValue = "Rua 1033, under the full moon";
        so.FindProperty("autoDelay").floatValue = 0.4f;
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        if (!wasOpen) EditorSceneManager.CloseScene(scene, true);
        return "level 1 card on Brawler\n";
    }

    // ---------------- Level 2: arriving from the club ----------------
    // Patches the existing Dungeon scene instead of rebuilding it (it may hold work a rebuild would lose, e.g. its boss):
    // Felipe walks down out of the stair arch at the start, then the "LEVEL 2" card shows.
    public static string DungeonHooks()
    {
        var scene = OpenAdditive(DungeonPath, out bool wasOpen);
        var level = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<DungeonLevel>(true)).First();
        foreach (var old in level.GetComponents<LevelCard>()) Object.DestroyImmediate(old);
        var card = level.gameObject.AddComponent<LevelCard>();
        var cso = new SerializedObject(card);
        cso.FindProperty("number").intValue = 2;
        cso.FindProperty("title").stringValue = "THE DUNGEON";
        cso.FindProperty("subtitle").stringValue = "The catacombs beneath Rua 1033";
        cso.FindProperty("autoDelay").floatValue = -1f;
        cso.ApplyModifiedPropertiesWithoutUndo();
        var lso = new SerializedObject(level);
        SetObj(lso, "card", card);
        lso.FindProperty("entryFrom").vector2Value = new Vector2(1.5f, 2.8f);
        lso.ApplyModifiedPropertiesWithoutUndo();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        if (!wasOpen) EditorSceneManager.CloseScene(scene, true);
        return "dungeon: entrance walk + level 2 card\n";
    }

    public static string All() => BuildScene() + LevelCards() + DungeonHooks();
}

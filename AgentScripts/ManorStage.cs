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

// Level 4, played first: the Dark Manor. Felipe wakes on the vampire's canopy bed, fights through the grand hall, the
// gallery and the chapel (the doors slam behind him, open once a room is clear), and leaves down the stair hidden behind
// the chapel bookcase into the club basement.
//   ManorStage.BuildScene()  builds Assets/Scenes/Manor.unity from ManorArt's sprites and Placement table, puts the build
//                            order at Title -> Manor -> Basement -> ... and starts the game from it.
//   ManorStage.Snapshot(dir) renders the built scene through its camera at a few points along the level (editor only).
// Positions below are ManorArt.Placement (AgentScripts/ManorArt.cs), copied because script run compiles one file.
public static class ManorStage
{
    const string ArtDir = "Assets/Sprites/Manor";
    const string ScenePath = "Assets/Scenes/Manor.unity";
    const string TitlePath = "Assets/Scenes/Title.unity";
    const string BasementPath = "Assets/Scenes/Basement.unity";
    const string UnlitGuid = "9dfc825aed78fcd4ba02077103263b40";   // URP Sprite-Unlit-Default

    // ---- Layout (world units), as ManorArt. Level x 0..72, y -6..6. ----
    const float W = 72f, Bottom = -6f, Top = 6f, WallBase = 1.40625f;
    const float FeetToRoot = 0.38f, CharRadius = 0.4f;
    const float BackFeet = 1.35f, FrontFeet = -5.45f;
    static readonly float[] Gates = { 14f, 36f, 54f };
    const float DoorY = -2f;

    // ---- ManorArt.Placement ----
    static readonly (string name, Vector2 pos)[] Placement =
    {
        ("CanopyBed", new(5f, 0.90625f)), ("Fireplace", new(11f, 1.40625f)),
        ("Armchair", new(13f, 0.75f)), ("Candelabra", new(2.5f, 1f)),
        ("WindowGlass", new(17f, 4f)), ("WindowGlass", new(25f, 4f)), ("WindowGlass", new(33f, 4f)),
        ("Gargoyle", new(29.5f, 3.8125f)),
        ("Armchair", new(19.90625f, 1.09375f)), ("Armchair", new(22.09375f, 1.09375f)), ("BistroTable", new(21f, 0.84375f)),
        ("BarTable", new(27f, 0.8125f)), ("BarTable", new(31.90625f, 0.8125f)),
        ("Candelabra", new(15.3125f, 1f)), ("Candelabra", new(35f, 1f)),
        ("Bookcase", new(38.09375f, 1.25f)), ("Bookcase", new(50.40625f, 1.25f)),
        ("SuitOfArmour", new(40.59375f, 1.1875f)), ("SuitOfArmour", new(47.40625f, 1.1875f)),
        ("TVShelf", new(44f, 1.25f)), ("NeonSign_Manor", new(44f, 4.4f)),
        ("Armchair", new(42f, 0.625f)), ("Armchair", new(46f, 0.625f)), ("BistroTable", new(52.59375f, 0.75f)),
        ("PipeOrgan", new(58f, 1.1875f)), ("RoseWindow", new(64f, 4.125f)),
        ("Candelabra", new(55.3125f, 1f)), ("Candelabra", new(61f, 1f)), ("Candelabra", new(66.90625f, 1f)), ("Candelabra", new(71.40625f, 1f)),
        ("SecretBookcase_Closed", new(69f, 1.40625f)),
        ("Chandelier", new(8.40625f, 6f)), ("Chandelier", new(21f, 6f)), ("Chandelier", new(33f, 6f)), ("Chandelier", new(48.5f, 6f)), ("Chandelier", new(61f, 6f)),
        ("ManorDoor_Closed", new(14f, -2f)), ("ManorDoor_Closed", new(36f, -2f)), ("ManorDoor_Closed", new(54f, -2f)),
    };
    // child offsets from the parent's pivot
    static readonly Vector2[] ChandelierFlames =
    {
        new(1.34375f, -0.75f), new(0.96875f, -0.59375f), new(0.21875f, -0.53125f), new(-0.625f, -0.59375f), new(-1.21875f, -0.6875f),
        new(-1.34375f, -0.78125f), new(-0.96875f, -0.9375f), new(-0.21875f, -0.9375f), new(0.625f, -0.96875f), new(1.21875f, -0.875f),
    };
    static readonly Vector2[] CandelabraFlames = { new(-0.21875f, 1.71875f), new(0f, 1.78125f), new(0.21875f, 1.6875f) };
    static readonly Vector2 FireOffset = new(0f, 0.28125f);
    static readonly Vector2[] MantelFlames = { new(-1.1875f, 2.25f), new(1.1875f, 2.25f) };
    static readonly Vector2 TVStaticOffset = new(-0.03125f, 0.96875f);
    // candles painted into the floor art (flame world positions)
    static readonly Vector2 DressingFlame = new(9f, 2.28125f);
    static readonly Vector2[] RackFlames =
    {
        new(62.6875f, 1.90625f), new(62.9375f, 1.90625f), new(63.1875f, 1.9375f), new(63.4375f, 1.90625f), new(63.6875f, 1.9375f), new(63.9375f, 1.96875f),
        new(64.1875f, 1.90625f), new(64.4375f, 1.90625f), new(64.6875f, 1.90625f), new(64.9375f, 1.9375f), new(65.1875f, 1.90625f),
        new(62.875f, 2.1875f), new(63.125f, 2.28125f), new(63.375f, 2.1875f), new(63.625f, 2.1875f), new(63.875f, 2.1875f), new(64.125f, 2.28125f),
        new(64.375f, 2.3125f), new(64.625f, 2.1875f), new(64.875f, 2.28125f), new(65.125f, 2.1875f),
        new(63.03125f, 2.46875f), new(63.28125f, 2.59375f), new(63.53125f, 2.46875f), new(63.78125f, 2.5f), new(64.03125f, 2.5625f),
        new(64.28125f, 2.46875f), new(64.53125f, 2.46875f), new(64.78125f, 2.5f),
    };

    static readonly Color Candle = new(1f, 0.62f, 0.3f), Blood = new(0.95f, 0.16f, 0.28f), Violet = new(0.62f, 0.3f, 1f);
    static readonly System.Text.StringBuilder Log = new();

    // ---------------- Helpers ----------------
    static readonly Dictionary<string, Sprite> cache = new();
    static Material unlit;
    static int[] layers;

    static Sprite Spr(string name)
    {
        if (cache.TryGetValue(name, out var s) && s) return s;
        s = AssetDatabase.LoadAssetAtPath<Sprite>($"{ArtDir}/{name}.png");
        if (!s) throw new Exception($"missing sprite {ArtDir}/{name}.png: run ManorArt.BuildAssets first");
        return cache[name] = s;
    }
    static Sprite[] Frames(string baseName) => new[] { Spr(baseName + "_0"), Spr(baseName + "_1"), Spr(baseName + "_2") };

    // The glass of the dressing-table mirror painted in the floor art (ManorArt.DressingTable: frame x 7.64-8.96,
    // y 2.25-4.75, a 4 px moulding, arched top), as an alpha mask the atmosphere's mirror veil draws through.
    const float MirrorX = 8.3f, MirrorGlassB = 2.375f, MirrorGlassT = 4.625f, MirrorArchR = 0.535f;
    const int MirrorW = 34, MirrorH = 72;
    static readonly Vector2 MirrorCenter = new(MirrorX, (MirrorGlassB + MirrorGlassT) * 0.5f);
    static Sprite MirrorSprite()
    {
        string path = $"{ArtDir}/MirrorGlass.png";
        if (!File.Exists(path))
        {
            var tex = new Texture2D(MirrorW, MirrorH, TextureFormat.RGBA32, false);
            float archC = MirrorGlassT - MirrorArchR;
            for (int j = 0; j < MirrorH; j++)
            for (int i = 0; i < MirrorW; i++)
            {
                float x = MirrorX + (i + 0.5f - MirrorW * 0.5f) / 32f, y = MirrorGlassB + (j + 0.5f) / 32f;
                bool inside = y <= archC || (x - MirrorX) * (x - MirrorX) + (y - archC) * (y - archC) <= MirrorArchR * MirrorArchR;
                tex.SetPixel(i, j, inside ? Color.white : Color.clear);
            }
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path);
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            ti.textureType = TextureImporterType.Sprite;
            ti.spriteImportMode = SpriteImportMode.Single;
            ti.spritePixelsPerUnit = 32f;
            ti.filterMode = FilterMode.Point;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.mipmapEnabled = false;
            ti.alphaIsTransparency = true;
            var st = new TextureImporterSettings(); ti.ReadTextureSettings(st);
            st.spriteAlignment = (int)SpriteAlignment.Center; ti.SetTextureSettings(st);
            ti.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    static SpriteRenderer Sprite(Transform parent, string name, Sprite s, int order, Vector3 pos, bool isUnlit = false)
    {
        var sr = new GameObject(name).AddComponent<SpriteRenderer>();
        sr.transform.SetParent(parent, false);
        sr.transform.position = pos;
        sr.sprite = s; sr.sortingOrder = order;
        if (isUnlit) sr.sharedMaterial = unlit;
        return sr;
    }

    // A y-sorted object whose sprite pivot sits on its ground point (all ManorArt props are pivoted bottom-centre).
    static Transform Standing(Transform parent, string name, Sprite s, Vector2 ground)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = ground + Vector2.up * FeetToRoot;
        go.AddComponent<SortingGroup>(); go.AddComponent<YSort>();
        Sprite(go.transform, "Art", s, 0, ground);
        return go.transform;
    }
    // Feet-level footprint so characters walk around (and behind) the prop.
    static void Footprint(Transform root, Vector2 size, float up = 0f)
    {
        var b = root.gameObject.AddComponent<BoxCollider2D>();
        b.size = size; b.offset = new Vector2(0f, -FeetToRoot + size.y * 0.5f + up);
    }
    static void Round(Transform root, float r)
    {
        var c = root.gameObject.AddComponent<CircleCollider2D>();
        c.radius = r; c.offset = new Vector2(0f, -FeetToRoot + r * 0.5f);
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

    // A flame sprite (unlit) at a world point, flickering; with an optional light that wavers with it.
    static int flameCount;
    static void Flame(Transform parent, string frames, Vector2 at, int order, Light2D light = null, float amount = 0.18f)
    {
        var f = Frames(frames);
        var sr = Sprite(parent, $"Flame_{flameCount}", f[flameCount % 3], order, at, true);
        var fl = sr.gameObject.AddComponent<Flicker>();
        var so = new SerializedObject(fl);
        SetObj(so, "flame", sr);
        SetObj(so, "lightSource", light);
        SetArray(so.FindProperty("frames"), f);
        so.FindProperty("fps").floatValue = 8f + (flameCount % 5);
        so.FindProperty("amount").floatValue = amount;
        so.ApplyModifiedPropertiesWithoutUndo();
        flameCount++;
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

    // ---------------- The scene ----------------
    public static string BuildScene()
    {
        Log.Clear(); cache.Clear(); flameCount = 0;
        unlit = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(UnlitGuid));
        layers = SortingLayer.layers.Select(l => l.id).ToArray();

        var active = SceneManager.GetActiveScene().path;
        if (string.IsNullOrEmpty(active) || active == ScenePath) EditorSceneManager.OpenScene(TitlePath, OpenSceneMode.Single);
        var previous = SceneManager.GetActiveScene();
        var existing = SceneManager.GetSceneByPath(ScenePath);
        if (existing.IsValid()) EditorSceneManager.CloseScene(existing, true);
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        SceneManager.SetActiveScene(scene);

        // Camera; a dim wine-and-violet ambient (the candles, the glass and the neon do the rest).
        var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
        var cam = camGo.AddComponent<Camera>();
        cam.orthographic = true; cam.orthographicSize = 5.5f;
        cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.03f, 0.01f, 0.03f);
        camGo.transform.position = new Vector3(9.8f, 0f, -10f);
        camGo.AddComponent<AudioListener>();
        var follow = camGo.AddComponent<CameraFollow>();
        var global = new GameObject("Global Light 2D").AddComponent<Light2D>();
        global.lightType = Light2D.LightType.Global;
        global.color = new Color(0.86f, 0.56f, 0.8f); global.intensity = 0.5f;

        var arena = new GameObject("Arena").transform;
        var floor = Sprite(arena, "Floor", Spr("ManorFloor"), -1000, new Vector3(0f, Bottom));   // pivot bottom-left

        var walls = new GameObject("Walls").transform; walls.SetParent(arena, false);
        float BackWall(float feet) => feet + FeetToRoot + CharRadius;
        Box(walls, "Wall_Back", new Vector2(-1, BackWall(BackFeet)), new Vector2(W + 1, Top + 1));
        Box(walls, "Wall_Front", new Vector2(-1, Bottom - 1), new Vector2(W + 1, FrontFeet + FeetToRoot - CharRadius));
        Box(walls, "Wall_West", new Vector2(-1, Bottom - 1), new Vector2(0.2f, Top + 1));
        Box(walls, "Wall_East", new Vector2(W - 0.2f, Bottom - 1), new Vector2(W + 1, Top + 1));

        var wall = new GameObject("WallDecor").transform; wall.SetParent(arena, false);
        var props = new GameObject("Props").transform; props.SetParent(arena, false);
        var hanging = new GameObject("Chandeliers").transform; hanging.SetParent(arena, false);
        var lights = new GameObject("Lights").transform; lights.SetParent(arena, false);
        var glass = new List<SpriteRenderer>();
        var chandeliers = new List<Transform>();
        var doors = new Dictionary<float, ManorDoor>();
        SpriteRenderer secret = null; Light2D stairGlow = null;

        foreach (var (name, pos) in Placement)
        {
            switch (name)
            {
                // ---- on the wall: fixed order behind everything that stands on the floor ----
                case "WindowGlass":
                case "RoseWindow":
                    glass.Add(Sprite(wall, name, Spr(name), -960, pos, true));
                    Light(lights, $"{name}_Glow_{pos.x}", pos + Vector2.down * 1.2f, Blood, 0.7f, name == "RoseWindow" ? 3.5f : 4f);
                    break;
                case "Gargoyle":
                    Sprite(wall, name, Spr(name), -950, pos);
                    break;
                case "NeonSign_Manor":
                    Sprite(wall, name, Spr(name), -900, pos, true);
                    Light(lights, "Neon_Light", pos + Vector2.down * 0.6f, Blood, 1.2f, 5f);
                    break;
                case "SecretBookcase_Closed":
                    secret = Sprite(wall, "SecretBookcase", Spr(name), -940, pos);
                    stairGlow = Light(lights, "Stair_Glow", pos + new Vector2(0f, 1.6f), new Color(0.8f, 0.2f, 0.6f), 1.4f, 3.2f);
                    break;

                // ---- hanging from the ceiling: ManorAtmosphere sways them and lights their candle glow and floor pool ----
                case "Chandelier":
                {
                    var root = new GameObject($"Chandelier_{pos.x}").transform;
                    root.SetParent(hanging, false); root.position = pos;
                    Sprite(root, "Art", Spr(name), -880, pos);
                    for (int i = 0; i < ChandelierFlames.Length; i++)
                        Flame(root, "ChandelierFlame", pos + ChandelierFlames[i], -879, null, 0.15f);
                    chandeliers.Add(root);
                    break;
                }

                // ---- room gates across the floor ----
                case "ManorDoor_Closed":
                {
                    var root = Standing(props, $"Door_{pos.x}", Spr(name), pos);
                    var blockGo = new GameObject("Blocker"); blockGo.transform.SetParent(root, false);
                    blockGo.transform.position = new Vector3(pos.x, (Top + Bottom) * 0.5f);
                    var block = blockGo.AddComponent<BoxCollider2D>(); block.size = new Vector2(0.6f, Top - Bottom);
                    var door = root.gameObject.AddComponent<ManorDoor>();
                    var so = new SerializedObject(door);
                    SetObj(so, "art", root.GetComponentInChildren<SpriteRenderer>());
                    SetObj(so, "closedSprite", Spr("ManorDoor_Closed"));
                    SetObj(so, "openSprite", Spr("ManorDoor_Open"));
                    SetObj(so, "blocker", block);
                    so.FindProperty("startClosed").boolValue = pos.x > Gates[0];   // the bedchamber door stands open; the rest are shut
                    so.ApplyModifiedPropertiesWithoutUndo();
                    doors[pos.x] = door;
                    break;
                }

                // ---- standing on the floor, y-sorted ----
                default:
                {
                    var root = Standing(props, name, Spr(name), pos);
                    switch (name)
                    {
                        case "CanopyBed": Footprint(root, new Vector2(3.9f, 0.5f)); break;
                        case "Fireplace":
                        {
                            Footprint(root, new Vector2(3f, 0.12f));
                            var l = Light(root, "Fire_Light", pos + new Vector2(0f, 0.7f), new Color(1f, 0.5f, 0.2f), 1.6f, 6f);
                            Flame(root, "FireplaceFire", pos + FireOffset, 1, l, 0.22f);
                            foreach (var o in MantelFlames) Flame(root, "ChandelierFlame", pos + o, 1);
                            break;
                        }
                        case "Candelabra":
                        {
                            Round(root, 0.2f);
                            var l = Light(root, "Light", pos + new Vector2(0f, 1.9f), Candle, 0.8f, 3.2f);
                            for (int i = 0; i < CandelabraFlames.Length; i++) Flame(root, "CandelabraFlame", pos + CandelabraFlames[i], 1, i == 1 ? l : null);
                            break;
                        }
                        case "TVShelf":
                        {
                            Footprint(root, new Vector2(2.5f, 0.35f));
                            var tv = Sprite(root, "Static", Spr("TVStatic_0"), 1, pos + TVStaticOffset, true);
                            var cyc = tv.gameObject.AddComponent<SpriteCycle>();
                            var so = new SerializedObject(cyc);
                            SetArray(so.FindProperty("frames"), Frames("TVStatic"));
                            so.FindProperty("fps").floatValue = 12f;
                            so.ApplyModifiedPropertiesWithoutUndo();
                            Light(root, "Screen_Light", pos + new Vector2(0f, 1.3f), new Color(0.55f, 0.6f, 1f), 0.9f, 3.2f);
                            break;
                        }
                        case "PipeOrgan": Footprint(root, new Vector2(3.9f, 0.4f)); break;
                        case "Bookcase": Footprint(root, new Vector2(1.9f, 0.3f)); break;
                        case "SuitOfArmour": Round(root, 0.3f); break;
                        case "Armchair": Round(root, 0.42f); break;
                        case "BistroTable": Round(root, 0.32f); break;
                        case "BarTable": Round(root, 0.26f); break;
                    }
                    break;
                }
            }
        }

        // Candles painted into the floor art: the dressing table's and the chapel's votive rack.
        var painted = new GameObject("PaintedCandles").transform; painted.SetParent(arena, false);
        var dl = Light(painted, "DressingTable_Light", DressingFlame + Vector2.up * 0.2f, Candle, 0.7f, 2.4f);
        Flame(painted, "CandelabraFlame", DressingFlame, -990, dl);
        var rl = Light(painted, "VotiveRack_Light", new Vector2(64f, 2.4f), Candle, 1.1f, 3.6f);
        for (int i = 0; i < RackFlames.Length; i++) Flame(painted, "ChandelierFlame", RackFlames[i], -990, i == 0 ? rl : null, 0.12f);

        // The vampire's mirror over the dressing table: an invisible mask of the painted glass, which ManorAtmosphere
        // fills with a smoky shimmer that reflects nobody.
        var mirror = Sprite(arena, "MirrorGlass", MirrorSprite(), -989, MirrorCenter);
        mirror.color = new Color(1f, 1f, 1f, 0f);

        // ---- Atmosphere: storm through the stained glass, chandelier candlelight, ambient, dust, mist, cobwebs, bats ----
        var atmo = new GameObject("Atmosphere").AddComponent<ManorAtmosphere>();
        var aso = new SerializedObject(atmo);
        aso.FindProperty("level").rectValue = new Rect(0, Bottom, W, Top - Bottom);
        aso.FindProperty("wallY").floatValue = WallBase;
        var winProp = aso.FindProperty("windows");
        var wins = Placement.Where(p => p.name is "WindowGlass" or "RoseWindow").ToList();
        winProp.arraySize = wins.Count;
        for (int i = 0; i < wins.Count; i++)
        {
            var e = winProp.GetArrayElementAtIndex(i);
            bool rose = wins[i].name == "RoseWindow";
            var s = Spr(wins[i].name);
            e.FindPropertyRelative("center").vector2Value = wins[i].pos;
            e.FindPropertyRelative("size").vector2Value = new Vector2(s.rect.width, s.rect.height) / s.pixelsPerUnit * (rose ? 0.92f : 0.95f);
            e.FindPropertyRelative("rose").boolValue = rose;
        }
        var chProp = aso.FindProperty("chandeliers");
        chProp.arraySize = chandeliers.Count;
        for (int i = 0; i < chandeliers.Count; i++) chProp.GetArrayElementAtIndex(i).vector2Value = chandeliers[i].position;
        aso.ApplyModifiedPropertiesWithoutUndo();

        // ---- Player, asleep on the bed (ManorLevel lays him down and wakes him) ----
        var player = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Player.prefab"));
        player.transform.position = new Vector3(5.6f, 0.2f + FeetToRoot);
        var fso = new SerializedObject(follow);
        SetObj(fso, "target", player.transform);
        fso.FindProperty("bounds").rectValue = new Rect(0, Bottom, W, Top - Bottom);
        fso.ApplyModifiedPropertiesWithoutUndo();

        // ---- Director ----
        var gm = new GameObject("GameManager");
        var card = gm.AddComponent<LevelCard>();
        var cso = new SerializedObject(card);
        cso.FindProperty("number").intValue = 4;
        cso.FindProperty("title").stringValue = "THE DARK MANOR";
        cso.FindProperty("subtitle").stringValue = "Somebody's house, above the club";
        cso.FindProperty("autoDelay").floatValue = -1f;
        cso.ApplyModifiedPropertiesWithoutUndo();

        var level = gm.AddComponent<ManorLevel>();
        var lso = new SerializedObject(level);
        SetObj(lso, "player", player.GetComponent<Health>());
        SetObj(lso, "cameraFollow", follow);
        SetObj(lso, "card", card);
        lso.FindProperty("levelBounds").rectValue = new Rect(0, Bottom, W, Top - Bottom);
        lso.FindProperty("lieFeet").vector2Value = new Vector2(5.4f, 1.95f);
        lso.FindProperty("lieRootY").floatValue = 1.2f;
        lso.FindProperty("standFeet").vector2Value = new Vector2(5.6f, 0.2f);
        SetArray(lso.FindProperty("stainedGlass"), glass);
        SetObj(lso, "atmosphere", atmo);
        SetArray(lso.FindProperty("chandeliers"), chandeliers);
        SetArray(lso.FindProperty("mirrors"), new[] { mirror });
        SetObj(lso, "secretBookcase", secret);
        SetObj(lso, "secretOpen", Spr("SecretBookcase_Open"));
        SetObj(lso, "stairGlow", stairGlow);
        lso.FindProperty("exitFeet").vector2Value = new Vector2(69f, 1.25f);
        lso.FindProperty("nextScene").stringValue = "Basement";

        var areas = new (string t, string s, float x)[]
        {
            ("THE BEDCHAMBER", "", 0f),   // replaced by the level card
            ("THE GRAND HALL", "Mind the gargoyle", 14.6f),
            ("THE GALLERY", "The family is watching", 36.6f),
            ("THE CHAPEL", "Nobody prays here any more", 54.6f),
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
        // The hooded cultists keep the vampire's house: swift, keep their distance and throw hexes.
        GameObject cultist = Prefab("OsCaras/Cultist");
        if (!cultist) throw new Exception("Assets/Prefabs/OsCaras/Cultist.prefab is missing: run NewEnemies.All first");
        // And the house is haunted: shackled ghosts that phase out of reach, then lunge with a chill swipe.
        GameObject ghost = Prefab("OsCaras/Ghost");
        if (!ghost) throw new Exception("Assets/Prefabs/OsCaras/Ghost.prefab is missing: run NewEnemies.Ghost first");
        var fights = new (string name, float trigger, Rect arena, float[] close, float[] open, string sting, (GameObject p, Vector2 at, int wave)[] spawns)[]
        {
            ("Grand Hall", 16.5f, new Rect(14f, Bottom, 22f, Top - Bottom), new[] { 14f }, new[] { 36f }, "", new[]
            {
                (cap, new Vector2(30f, -1.5f), 0), (afro, new Vector2(32f, -4f), 0), (track, new Vector2(25f, 0.3f), 0),
                (big, new Vector2(33f, -2.6f), 1), (cap, new Vector2(20f, -4.2f), 1), (afro, new Vector2(28f, 0.2f), 1),
                (ghost, new Vector2(34.5f, -0.8f), 1),
            }),
            ("Gallery", 38.5f, new Rect(35f, Bottom, 20f, Top - Bottom), new[] { 36f }, new[] { 54f }, "", new[]
            {
                (track, new Vector2(50f, -1f), 0), (cap, new Vector2(52f, -3.8f), 0), (afro, new Vector2(46f, -4.6f), 0),
                (cultist, new Vector2(53f, -2.8f), 0),
                (big, new Vector2(51f, -2f), 1), (track, new Vector2(41f, -4.8f), 1), (cap, new Vector2(48f, 0f), 1),
                (ghost, new Vector2(44f, -1.8f), 1),
            }),
            ("Chapel", 56.5f, new Rect(52f, Bottom, 20f, Top - Bottom), new[] { 54f }, new float[0], "organ_sting", new[]
            {
                (big, new Vector2(66f, -1.5f), 0), (afro, new Vector2(68f, -4f), 0), (cap, new Vector2(60f, -3.6f), 0),
                (cultist, new Vector2(70.5f, -1.2f), 0),
                (track, new Vector2(70f, -2.5f), 1), (big, new Vector2(63f, -4.6f), 1), (cap, new Vector2(58f, -0.6f), 1), (afro, new Vector2(66f, 0.1f), 1),
                (cultist, new Vector2(56f, -3.8f), 1),
                (ghost, new Vector2(62f, -0.8f), 1),
            }),
        };
        var ep = lso.FindProperty("encounters"); ep.arraySize = fights.Length;
        for (int i = 0; i < fights.Length; i++)
        {
            var f = fights[i]; var e = ep.GetArrayElementAtIndex(i);
            e.FindPropertyRelative("name").stringValue = f.name;
            e.FindPropertyRelative("triggerX").floatValue = f.trigger;
            e.FindPropertyRelative("arena").rectValue = f.arena;
            e.FindPropertyRelative("sting").stringValue = f.sting;
            SetArray(e.FindPropertyRelative("closeOnEnter"), f.close.Select(x => doors[x]).ToList());
            SetArray(e.FindPropertyRelative("openOnClear"), f.open.Select(x => doors[x]).ToList());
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

        // Build order: Title -> Manor -> Basement -> ...
        var list = EditorBuildSettings.scenes.Where(s => s.path != ScenePath).ToList();
        list.Insert(list.FindIndex(s => s.path == TitlePath) + 1, new EditorBuildSettingsScene(ScenePath, true));
        EditorBuildSettings.scenes = list.ToArray();

        var title = SceneManager.GetSceneByPath(TitlePath);
        bool wasOpen = title.IsValid() && title.isLoaded;
        if (!wasOpen) title = EditorSceneManager.OpenScene(TitlePath, OpenSceneMode.Additive);
        foreach (var ts in title.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<TitleScreen>(true)))
        {
            var so = new SerializedObject(ts);
            so.FindProperty("gameScene").stringValue = "Manor";
            so.ApplyModifiedPropertiesWithoutUndo();
        }
        EditorSceneManager.MarkSceneDirty(title);
        EditorSceneManager.SaveScene(title);
        if (!wasOpen) EditorSceneManager.CloseScene(title, true);

        Log.Append($"built {ScenePath}: {Placement.Length} placed sprites, {flameCount} flames, {doors.Count} doors, {fights.Length} fights\n");
        Log.Append("build order: " + string.Join(" -> ", EditorBuildSettings.scenes.Select(s => Path.GetFileNameWithoutExtension(s.path))) + "\n");
        return Log.ToString();
    }

    // ---------------- Snapshot (editor check, writes PNGs to outDir) ----------------
    // Opens the built scene, lays Felipe on the bed as the intro does, and renders the camera at a few x positions.
    public static string Snapshot(string outDir)
    {
        Directory.CreateDirectory(outDir);
        var prev = SceneManager.GetActiveScene().path;
        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        var cam = Camera.main;
        var player = GameObject.FindWithTag("Player").transform;
        var rig = player.Find("Felipe");
        player.position = new Vector3(5.4f, 1.2f);
        rig.position = new Vector3(5.4f, 1.95f); rig.localRotation = Quaternion.Euler(0, 0, 90);
        foreach (var r in player.GetComponentsInChildren<Renderer>()) if (!r.transform.IsChildOf(rig)) r.enabled = false;
        foreach (var ys in Object.FindObjectsByType<YSort>())
            ys.GetComponent<SortingGroup>().sortingOrder = -Mathf.RoundToInt(ys.transform.position.y * 100f);   // what YSort does at runtime
        SortingGroup.UpdateAllSortingGroups();   // edit mode: push the new orders to the renderers before rendering
        var rt = new RenderTexture(1280, 720, 24);
        cam.targetTexture = rt;
        var sb = new System.Text.StringBuilder();
        foreach (float x in new[] { 9.8f, 25f, 44f, 62.2f })
        {
            cam.transform.position = new Vector3(x, 0f, -10f);
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply();
            var path = Path.Combine(outDir, $"manor_x{x:0}.png");
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            sb.Append(path + "\n");
        }
        cam.targetTexture = null; RenderTexture.active = null; Object.DestroyImmediate(rt);
        EditorSceneManager.OpenScene(string.IsNullOrEmpty(prev) ? TitlePath : prev, OpenSceneMode.Single);   // discard the posed copy
        return sb.ToString();
    }
}

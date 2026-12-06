using System.IO;
using Ghastly;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

public static class BuildBrawler
{
    const string SpriteDir = "Assets/Sprites/Placeholder";
    const string PrefabDir = "Assets/Prefabs";
    const string ScenePath = "Assets/Scenes/Brawler.unity";

    static Sprite circle, square;

    public static string All()
    {
        MakeSprites();
        Directory.CreateDirectory(PrefabDir);
        var player = BuildCharacter("Player", new Color(0.25f, 0.6f, 1f), true);
        var enemy = BuildCharacter("Enemy", new Color(0.9f, 0.3f, 0.3f), false);
        BuildScene(player, enemy);
        return "ok";
    }

    // ---------- Sprites ----------
    static void MakeSprites()
    {
        Directory.CreateDirectory(SpriteDir);
        circle = MakeSprite("Circle", (x, y, n) =>
        {
            float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(n / 2f, n / 2f));
            return Mathf.Clamp01(n / 2f - d);   // 1px anti-aliased edge
        });
        square = MakeSprite("Square", (x, y, n) => 1f);
    }

    static Sprite MakeSprite(string name, System.Func<int, int, int, float> alpha)
    {
        const int n = 64;
        string path = $"{SpriteDir}/{name}.png";
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
        for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++)
            tex.SetPixel(x, y, new Color(1, 1, 1, alpha(x, y, n)));
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path);

        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        imp.textureType = TextureImporterType.Sprite;
        imp.spriteImportMode = SpriteImportMode.Single;
        imp.spritePixelsPerUnit = n;   // 1 world unit
        imp.alphaIsTransparency = true;
        imp.mipmapEnabled = false;
        imp.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    static SpriteRenderer AddSprite(Transform parent, string name, Sprite s, Color c, Vector3 pos, Vector3 scale, int order)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localScale = scale;
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = s;
        sr.color = c;
        sr.sortingOrder = order;
        return sr;
    }

    // ---------- Characters ----------
    static GameObject BuildCharacter(string name, Color color, bool isPlayer)
    {
        var root = new GameObject(name);
        if (isPlayer) root.tag = "Player";

        var rb = root.AddComponent<Rigidbody2D>();
        rb.gravityScale = 0;
        rb.freezeRotation = true;
        rb.mass = isPlayer ? 1f : 1.5f;
        rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        var col = root.AddComponent<CircleCollider2D>();
        col.radius = 0.4f;
        col.offset = new Vector2(0, 0.0f);

        root.AddComponent<SortingGroup>();
        root.AddComponent<YSort>();

        // Visuals (placeholder): shadow, body, facing marker, slash, health bar
        AddSprite(root.transform, "Shadow", circle, new Color(0, 0, 0, 0.3f), new Vector3(0, -0.38f), new Vector3(0.8f, 0.3f, 1), -1);
        var body = AddSprite(root.transform, "Body", circle, color, Vector3.zero, Vector3.one * 0.85f, 0);
        var facing = AddSprite(root.transform, "Facing", square, Color.white, new Vector3(0.45f, 0), new Vector3(0.22f, 0.22f, 1), 1);
        facing.transform.localScale = new Vector3(0.25f, 0.15f, 1);
        var slash = AddSprite(root.transform, "Slash", circle, isPlayer ? new Color(1, 1, 1, 0.45f) : new Color(1, 0.6f, 0.2f, 0.5f), Vector3.zero, Vector3.one, 2);
        slash.enabled = false;

        var health = root.AddComponent<Health>();
        var mover = root.AddComponent<TopDownMover>();
        var attacker = root.AddComponent<MeleeAttacker>();
        root.AddComponent<HitFlash>();
        facing.gameObject.AddComponent<FacingIndicator>();
        facing.gameObject.SetActive(false); // placeholder marker; real sprites show facing

        // Health bar: left-pivoted fill by parenting under an anchor at the bar's left edge.
        var barRoot = new GameObject("HealthBar");
        barRoot.transform.SetParent(root.transform, false);
        barRoot.transform.localPosition = new Vector3(0, 0.7f);
        AddSprite(barRoot.transform, "Back", square, new Color(0, 0, 0, 0.7f), Vector3.zero, new Vector3(0.84f, 0.12f, 1), 5);
        var anchor = new GameObject("FillAnchor").transform;
        anchor.SetParent(barRoot.transform, false);
        anchor.localPosition = new Vector3(-0.4f, 0);
        AddSprite(anchor, "Fill", square, isPlayer ? new Color(0.3f, 0.9f, 0.4f) : new Color(1f, 0.35f, 0.3f), new Vector3(0.5f, 0), new Vector3(1f, 0.08f, 1), 6);
        anchor.localScale = new Vector3(0.8f, 1, 1);
        var bar = barRoot.AddComponent<WorldHealthBar>();

        var so = new SerializedObject(bar);
        so.FindProperty("health").objectReferenceValue = health;
        so.FindProperty("fill").objectReferenceValue = anchor;
        so.FindProperty("hideWhenFull").boolValue = !isPlayer;
        so.ApplyModifiedPropertiesWithoutUndo();

        so = new SerializedObject(health);
        so.FindProperty("maxHealth").intValue = isPlayer ? 100 : 40;
        so.FindProperty("team").enumValueIndex = isPlayer ? (int)Team.Player : (int)Team.Enemy;
        so.FindProperty("invulnerableAfterHit").floatValue = isPlayer ? 0.5f : 0f;
        so.ApplyModifiedPropertiesWithoutUndo();

        so = new SerializedObject(mover);
        so.FindProperty("moveSpeed").floatValue = isPlayer ? 6f : 2.8f;
        so.ApplyModifiedPropertiesWithoutUndo();

        so = new SerializedObject(attacker);
        so.FindProperty("slashVisual").objectReferenceValue = slash;
        var combo = so.FindProperty("combo");
        if (isPlayer)
        {
            combo.arraySize = 3;
            SetAttack(combo.GetArrayElementAtIndex(0), "Jab",    8,  2.5f, 0.20f, 0.05f, 0.08f, 0.16f, 0.75f, 0.55f, 3f, 0.04f);
            SetAttack(combo.GetArrayElementAtIndex(1), "Cross",  10, 3f, 0.25f, 0.06f, 0.08f, 0.20f, 0.80f, 0.60f, 4f, 0.05f);
            SetAttack(combo.GetArrayElementAtIndex(2), "Finisher", 18, 12f, 0.45f, 0.12f, 0.10f, 0.35f, 1.0f, 0.85f, 7f, 0.09f);
        }
        else
        {
            combo.arraySize = 1;
            SetAttack(combo.GetArrayElementAtIndex(0), "Swipe", 8, 6f, 0.3f, 0.05f, 0.12f, 0.3f, 0.75f, 0.6f, 4f, 0.06f);
        }
        so.ApplyModifiedPropertiesWithoutUndo();

        if (isPlayer) root.AddComponent<PlayerController>();
        else
        {
            var brain = root.AddComponent<EnemyBrain>();
            so = new SerializedObject(brain);
            so.FindProperty("telegraph").objectReferenceValue = body;
            so.FindProperty("cooldown").floatValue = 1.3f;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        var prefab = PrefabUtility.SaveAsPrefabAsset(root, $"{PrefabDir}/{name}.prefab");
        Object.DestroyImmediate(root);
        return prefab;
    }

    static void SetAttack(SerializedProperty p, string name, int dmg, float kb, float stun,
        float startup, float active, float recovery, float range, float radius, float lunge, float hitStop)
    {
        p.FindPropertyRelative("name").stringValue = name;
        p.FindPropertyRelative("damage").intValue = dmg;
        p.FindPropertyRelative("knockback").floatValue = kb;
        p.FindPropertyRelative("hitStun").floatValue = stun;
        p.FindPropertyRelative("startup").floatValue = startup;
        p.FindPropertyRelative("active").floatValue = active;
        p.FindPropertyRelative("recovery").floatValue = recovery;
        p.FindPropertyRelative("range").floatValue = range;
        p.FindPropertyRelative("radius").floatValue = radius;
        p.FindPropertyRelative("lunge").floatValue = lunge;
        p.FindPropertyRelative("hitStop").floatValue = hitStop;
    }

    // ---------- Scene ----------
    static void BuildScene(GameObject playerPrefab, GameObject enemyPrefab)
    {
        // Additive so the user's currently open scene (and any unsaved edits) is left alone.
        var previous = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        var existing = UnityEngine.SceneManagement.SceneManager.GetSceneByPath(ScenePath);
        if (existing.IsValid()) EditorSceneManager.CloseScene(existing, true);
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        UnityEngine.SceneManagement.SceneManager.SetActiveScene(scene);
        const float w = 20f, h = 12f;

        // Camera
        var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
        var cam = camGo.AddComponent<Camera>();
        cam.orthographic = true;
        cam.orthographicSize = 5.5f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.08f, 0.08f, 0.1f);
        camGo.transform.position = new Vector3(0, 0, -10);
        camGo.AddComponent<AudioListener>();
        var follow = camGo.AddComponent<CameraFollow>();

        // Global 2D light so URP 2D lit sprites are visible
        var lightGo = new GameObject("Global Light 2D");
        var light = lightGo.AddComponent<UnityEngine.Rendering.Universal.Light2D>();
        light.lightType = UnityEngine.Rendering.Universal.Light2D.LightType.Global;
        light.intensity = 1f;

        // Arena floor + checker tiles + walls
        var arena = new GameObject("Arena").transform;
        AddSprite(arena, "Floor", square, new Color(0.2f, 0.22f, 0.26f), Vector3.zero, new Vector3(w, h, 1), -1000);
        var floorTiles = new GameObject("FloorTiles").transform;
        floorTiles.SetParent(arena, false);
        for (int x = 0; x < (int)w; x++)
        for (int y = 0; y < (int)h; y++)
            if ((x + y) % 2 == 0)
                AddSprite(floorTiles, $"Tile_{x}_{y}", square, new Color(0.23f, 0.25f, 0.3f),
                    new Vector3(-w / 2 + x + 0.5f, -h / 2 + y + 0.5f), Vector3.one, -999);

        void Wall(string n, Vector2 pos, Vector2 size)
        {
            var sr = AddSprite(arena, n, square, new Color(0.12f, 0.12f, 0.15f), pos, new Vector3(size.x, size.y, 1), -500);
            sr.gameObject.AddComponent<BoxCollider2D>();
        }
        Wall("Wall_N", new Vector2(0, h / 2 + 0.5f), new Vector2(w + 2, 1));
        Wall("Wall_S", new Vector2(0, -h / 2 - 0.5f), new Vector2(w + 2, 1));
        Wall("Wall_E", new Vector2(w / 2 + 0.5f, 0), new Vector2(1, h));
        Wall("Wall_W", new Vector2(-w / 2 - 0.5f, 0), new Vector2(1, h));

        // A couple of obstacles (y-sorted, so characters walk behind/in front)
        foreach (var p in new[] { new Vector2(-4, 2), new Vector2(5, -2), new Vector2(2, 3.5f) })
        {
            var crate = new GameObject("Crate");
            crate.transform.SetParent(arena, false);
            crate.transform.position = p;
            crate.AddComponent<SortingGroup>();
            crate.AddComponent<YSort>();
            AddSprite(crate.transform, "Shadow", circle, new Color(0, 0, 0, 0.3f), new Vector3(0, -0.45f), new Vector3(1.1f, 0.35f, 1), -1);
            AddSprite(crate.transform, "Body", square, new Color(0.55f, 0.4f, 0.25f), new Vector3(0, 0.1f), new Vector3(1f, 1.2f, 1), 0);
            var bc = crate.AddComponent<BoxCollider2D>();
            bc.size = new Vector2(1f, 0.6f);
            bc.offset = new Vector2(0, -0.2f);
        }

        // Player
        var player = (GameObject)PrefabUtility.InstantiatePrefab(playerPrefab);
        player.transform.position = Vector3.zero;
        var fso = new SerializedObject(follow);
        fso.FindProperty("target").objectReferenceValue = player.transform;
        fso.FindProperty("bounds").rectValue = new Rect(-w / 2 - 1, -h / 2 - 1, w + 2, h + 2);
        fso.ApplyModifiedPropertiesWithoutUndo();

        // Spawn points + game manager
        var gm = new GameObject("GameManager");
        var spawns = new Transform[4];
        Vector2[] sp = { new(-8, 4.5f), new(8, 4.5f), new(-8, -4.5f), new(8, -4.5f) };
        for (int i = 0; i < sp.Length; i++)
        {
            spawns[i] = new GameObject($"Spawn_{i}").transform;
            spawns[i].SetParent(gm.transform, false);
            spawns[i].position = sp[i];
        }
        var waves = gm.AddComponent<WaveManager>();
        var wso = new SerializedObject(waves);
        wso.FindProperty("enemyPrefab").objectReferenceValue = enemyPrefab;
        wso.FindProperty("player").objectReferenceValue = player.GetComponent<Health>();
        var arr = wso.FindProperty("spawnPoints");
        arr.arraySize = spawns.Length;
        for (int i = 0; i < spawns.Length; i++) arr.GetArrayElementAtIndex(i).objectReferenceValue = spawns[i];
        wso.ApplyModifiedPropertiesWithoutUndo();

        var hud = gm.AddComponent<DebugHUD>();
        var hso = new SerializedObject(hud);
        hso.FindProperty("waves").objectReferenceValue = waves;
        hso.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.SaveScene(scene, ScenePath);
        if (previous.IsValid()) UnityEngine.SceneManagement.SceneManager.SetActiveScene(previous);
        EditorSceneManager.CloseScene(scene, true);

        // WaveManager reloads the active scene on restart, which needs it in Build Settings.
        var list = new System.Collections.Generic.List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
        if (!list.Exists(e => e.path == ScenePath)) list.Add(new EditorBuildSettingsScene(ScenePath, true));
        EditorBuildSettings.scenes = list.ToArray();
    }
}

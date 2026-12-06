using System.Collections.Generic;
using System.IO;
using System.Linq;
using Ghastly;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.U2D.Sprites;
using UnityEngine;
using UnityEngine.Rendering;

// The second wave of regular enemies, drawn and animated with SpriteCook (asset ids in
// SpriteBackups/NewEnemies/spritecook-assets.json):
//   Bouncer  (The Basement)  slow, heavy club bouncer. His swing is a grab: he holds Felipe, then throws him (GrabThrow).
//   Raver    (The Basement)  glow-sticked raver who hangs back in the fog, then dashes in across the lane (a long lunge).
//   Cultist  (Dungeon, Manor) hooded cultist, very swift: keeps his distance, sidesteps when rushed (Evade) and throws
//                             hex orbs (Projectile.cs).
// Each enemy has idle, walk, attack, hurt and K.O. animations. The raw SpriteCook spritesheets live in
// SpriteBackups/NewEnemies/<Name>/<Anim>.png; Sheets() trims, scales and packs them into
// Assets/Sprites/NewEnemies/<Name>_Sheet.png, sliced into <Name>_<Anim>_<i> sprites with feet-centred pivots.
// Prefabs are variants of Assets/Prefabs/Enemy.prefab (as the Os Caras are), saved next to them in Assets/Prefabs/OsCaras,
// and driven by EnemyBrain. Run after CarasEnemies.All. Re-runnable:
//   NewEnemies.All()   (= Sheets() + Build())
public static class NewEnemies
{
    const string RawDir = "SpriteBackups/NewEnemies";
    const string SheetDir = "Assets/Sprites/NewEnemies";
    const string AnimDir = "Assets/Animations/NewEnemies";
    const string BasePrefab = "Assets/Prefabs/Enemy.prefab";
    const string PrefabDir = "Assets/Prefabs/OsCaras";
    const string HexPath = PrefabDir + "/Hex.prefab";
    const int Cell = 256;
    static readonly string[] Anims = { "Idle", "Walk", "Attack", "Hurt", "KO" };

    enum Kind { Grab, Dash, Thrower }

    class Spec
    {
        public string Name; public Kind Kind;
        public int Height;          // figure height in px at 100 PPU (an Os Cara is ~145)
        public int Hp; public float Speed, Mass;
        public int Dmg; public float Kb, Stun, Startup, Active, Recovery, Range, Lunge;
        public Vector2 Box;
        public float AttackRange, MinDistance, Cooldown, Retreat, Lane;
        public float[] Fps;         // per anim, Anims order
        public int StrikeFrame;     // attack frame that should land as the hit comes out
    }

    static readonly Spec[] Roster =
    {
        new() { Name = "Bouncer", Kind = Kind.Grab, Height = 178, Hp = 110, Speed = 1.8f, Mass = 4f,
                Dmg = 4, Kb = 0f, Stun = 0.3f, Startup = 0.5f, Active = 0.15f, Recovery = 0.45f,
                Range = 0.7f, Box = new Vector2(0.95f, 0.55f), Lunge = 3f,
                AttackRange = 1.15f, MinDistance = 0.5f, Cooldown = 1.3f, Retreat = 0f, Lane = 0.2f,
                Fps = new[] { 6f, 7f, 10f, 10f, 9f }, StrikeFrame = -1 },
        new() { Name = "Raver", Kind = Kind.Dash, Height = 140, Hp = 30, Speed = 4.2f, Mass = 1f,
                Dmg = 9, Kb = 8f, Stun = 0.3f, Startup = 0.35f, Active = 0.3f, Recovery = 0.45f,
                Range = 0.45f, Box = new Vector2(0.9f, 0.55f), Lunge = 16f,
                AttackRange = 4.2f, MinDistance = 2.2f, Cooldown = 1.3f, Retreat = 3.5f, Lane = 0.25f,
                Fps = new[] { 9f, 14f, 12f, 12f, 10f }, StrikeFrame = -1 },
        new() { Name = "Cultist", Kind = Kind.Thrower, Height = 152, Hp = 80, Speed = 4.6f, Mass = 1.2f,
                Dmg = 10, Kb = 5f, Stun = 0.3f, Startup = 0.4f, Active = 0.08f, Recovery = 0.35f,
                Range = 2f, Box = Vector2.zero, Lunge = 0f,
                AttackRange = 6.5f, MinDistance = 3f, Cooldown = 0.8f, Retreat = 4f, Lane = 0.25f,
                Fps = new[] { 7f, 12f, 12f, 12f, 10f }, StrikeFrame = -1 },
    };

    public static string All() => Sheets() + " | " + Build();

    // ================= Sheets =================

    /// <summary>Raw layout of one SpriteCook spritesheet: a grid of equal cells, frames left-to-right, top-to-bottom.</summary>
    public static (int cols, int rows) Grid(int w, int h, int frames)
    {
        // Pick the grid whose cells come out closest to square.
        (int, int) best = (frames, 1); float bestErr = float.MaxValue;
        for (int rows = 1; rows <= frames; rows++)
        {
            if (frames % rows != 0) continue;
            int cols = frames / rows;
            if (w % cols != 0 || h % rows != 0) continue;
            float err = Mathf.Abs(Mathf.Log((w / (float)cols) / (h / (float)rows)));
            if (err < bestErr) { bestErr = err; best = (cols, rows); }
        }
        return best;
    }

    public static string Sheets()
    {
        Directory.CreateDirectory(SheetDir);
        var report = new List<string>();
        foreach (var s in Roster) report.Add(PackSheet(s));
        return string.Join("; ", report);
    }

    static int FrameCount(string name, string anim)
    {
        string meta = $"{RawDir}/{name}/{anim}.frames";
        return File.Exists(meta) ? int.Parse(File.ReadAllText(meta).Trim()) : 8;
    }

    static string PackSheet(Spec s)
    {
        // 1. Cut every frame out of the raw sheets.
        var frames = new List<(string anim, int i, Color32[] px, int w, int h)>();
        foreach (var anim in Anims)
        {
            string path = $"{RawDir}/{s.Name}/{anim}.png";
            if (!File.Exists(path)) throw new System.Exception($"missing {path}");
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            tex.LoadImage(File.ReadAllBytes(path));
            int n = FrameCount(s.Name, anim);
            var (cols, rows) = Grid(tex.width, tex.height, n);
            int fw = tex.width / cols, fh = tex.height / rows;
            var all = tex.GetPixels32();
            for (int i = 0; i < n; i++)
            {
                int cx = i % cols, cyTop = i / cols;
                int y0 = tex.height - (cyTop + 1) * fh;   // texture rows are bottom-up
                var px = new Color32[fw * fh];
                for (int y = 0; y < fh; y++)
                for (int x = 0; x < fw; x++)
                    px[y * fw + x] = all[(y0 + y) * tex.width + cx * fw + x];
                frames.Add((anim, i, px, fw, fh));
            }
            Object.DestroyImmediate(tex);
        }

        // 2. One scale for the whole character, from the idle frames' figure height, so poses keep their proportions.
        int idleH = frames.Where(f => f.anim == "Idle").Select(f => Opaque(f.px, f.w, f.h).h).DefaultIfEmpty(1).Max();
        float scale = s.Height / (float)Mathf.Max(1, idleH);

        // 3. Pack: one row per animation, one cell per frame, bottom-aligned with feet centred.
        int maxCols = Anims.Max(a => frames.Count(f => f.anim == a));
        int outW = NextPow2(maxCols * Cell), outH = NextPow2(Anims.Length * Cell);
        var outPx = new Color32[outW * outH];
        var rects = new List<SpriteRect>();
        for (int r = 0; r < Anims.Length; r++)
        {
            var row = frames.Where(f => f.anim == Anims[r]).ToList();
            // Feet anchor for the row: the first frame's feet, so motion within an animation (lunges, falls) is kept.
            float rowFeet = -1f; int rowBottom = -1;
            foreach (var f in row)
            {
                var b = Opaque(f.px, f.w, f.h);
                if (b.w <= 0) continue;
                var (crop, cw, ch) = Crop(f.px, f.w, b);
                var (img, iw, ih) = Resize(crop, cw, ch, scale);
                if (rowFeet < 0f)
                {
                    rowFeet = (FeetX(f.px, f.w, f.h, b.y) - b.x) * scale;
                    rowBottom = b.y;
                }
                // Keep this frame's offset relative to the row's first frame in source space.
                var first = Opaque(row[0].px, row[0].w, row[0].h);
                float dx = (b.x - first.x) * scale, dy = (b.y - first.y) * scale;
                int cellX = f.i * Cell, cellY = (Anims.Length - 1 - r) * Cell;
                int ox = Mathf.RoundToInt(Cell / 2f - rowFeet + dx), oy = Mathf.RoundToInt(6 + Mathf.Max(0f, dy));
                ox = Mathf.Clamp(ox, 0, Mathf.Max(0, Cell - iw)); oy = Mathf.Clamp(oy, 0, Mathf.Max(0, Cell - ih));
                for (int y = 0; y < Mathf.Min(ih, Cell); y++)
                for (int x = 0; x < Mathf.Min(iw, Cell); x++)
                    outPx[(cellY + oy + y) * outW + cellX + ox + x] = img[y * iw + x];
                rects.Add(new SpriteRect
                {
                    name = $"{s.Name}_{Anims[r]}_{f.i}",
                    rect = new Rect(cellX, cellY, Cell, Cell),
                    alignment = SpriteAlignment.Custom,
                    pivot = new Vector2(0.5f, 6f / Cell),
                    spriteID = GUID.Generate(),
                });
            }
        }

        string outPath = $"{SheetDir}/{s.Name}_Sheet.png";
        var outTex = new Texture2D(outW, outH, TextureFormat.RGBA32, false);
        outTex.SetPixels32(outPx);
        File.WriteAllBytes(outPath, outTex.EncodeToPNG());
        Object.DestroyImmediate(outTex);
        AssetDatabase.ImportAsset(outPath, ImportAssetOptions.ForceUpdate);

        var imp = (TextureImporter)AssetImporter.GetAtPath(outPath);
        imp.textureType = TextureImporterType.Sprite;
        imp.spriteImportMode = SpriteImportMode.Multiple;
        imp.spritePixelsPerUnit = 100;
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
        return $"{s.Name}: {rects.Count} frames x{scale:0.00}";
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

    // ================= Clips, controllers, prefabs =================

    static Dictionary<string, Sprite> sprites;

    public static string Build()
    {
        Directory.CreateDirectory(AnimDir);
        var hex = BuildHex();
        var made = new List<string>();
        foreach (var s in Roster)
        {
            sprites = AssetDatabase.LoadAllAssetsAtPath($"{SheetDir}/{s.Name}_Sheet.png").OfType<Sprite>().ToDictionary(x => x.name);
            if (sprites.Count == 0) throw new System.Exception($"no sprites in {SheetDir}/{s.Name}_Sheet.png: run Sheets first");
            var clips = MakeClips(s);
            var ctrl = MakeController(s, clips);
            made.Add(AssetDatabase.GetAssetPath(MakePrefab(s, ctrl, hex)));
        }
        AssetDatabase.SaveAssets();
        return string.Join(", ", made);
    }

    static Sprite[] Frames(string name, string anim)
    {
        var list = new List<Sprite>();
        for (int i = 0; sprites.TryGetValue($"{name}_{anim}_{i}", out var sp); i++) list.Add(sp);
        return list.ToArray();
    }

    static Dictionary<string, AnimationClip> MakeClips(Spec s)
    {
        var c = new Dictionary<string, AnimationClip>();
        Sprite[] idle = Frames(s.Name, "Idle"), walk = Frames(s.Name, "Walk"), attack = Frames(s.Name, "Attack"),
                 hurt = Frames(s.Name, "Hurt"), ko = Frames(s.Name, "KO");

        c["Idle"] = Even(s.Name, "Idle", idle, s.Fps[0], true);
        c["Walk"] = Even(s.Name, "Walk", walk, s.Fps[1], true);
        c["Hurt"] = Even(s.Name, "Hurt", hurt, s.Fps[3], false);
        c["KO"] = Even(s.Name, "KO", ko, s.Fps[4], false);

        // Attack: the first half of the frames is the wind-up and fills the startup exactly, so the big pose lands as the hit
        // comes out; the rest plays over active + recovery. CharacterAnimator stretches it to the attack's length anyway.
        float S = s.Startup, T = s.Startup + s.Active + s.Recovery;
        int strike = s.StrikeFrame >= 0 ? s.StrikeFrame : attack.Length / 2;
        var keys = new List<(float, Sprite)>();
        for (int i = 0; i < attack.Length; i++)
        {
            float t = i < strike ? S * i / Mathf.Max(1, strike)
                                 : S + (T - S) * 0.75f * (i - strike) / Mathf.Max(1, attack.Length - strike);
            keys.Add((t, attack[i]));
        }
        c["Attack"] = Clip(s.Name, "Attack", false, T, keys.ToArray());

        if (s.Kind == Kind.Grab)   // the heave: the back half of the attack (arms swinging through), played on Throw
        {
            var back = attack.Skip(strike).ToArray();
            c["Throw"] = Even(s.Name, "Throw", back, 14f, false, 0.25f);
        }
        return c;
    }

    static AnimationClip Even(string who, string state, Sprite[] f, float fps, bool loop, float tailHold = 0f)
    {
        float len = f.Length / fps + tailHold;
        return Clip(who, state, loop, len, f.Select((sp, i) => (i / fps, sp)).ToArray());
    }

    static AnimationClip Clip(string who, string state, bool loop, float length, (float t, Sprite s)[] frames)
    {
        string dir = $"{AnimDir}/{who}";
        Directory.CreateDirectory(dir);
        string path = $"{dir}/{who}_{state}.anim";
        var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
        if (clip == null) { clip = new AnimationClip(); AssetDatabase.CreateAsset(clip, path); }
        clip.ClearCurves();
        foreach (var b in AnimationUtility.GetObjectReferenceCurveBindings(clip)) AnimationUtility.SetObjectReferenceCurve(clip, b, null);
        clip.frameRate = 60;
        var keys = frames.Select(f => new ObjectReferenceKeyframe { time = f.t, value = f.s }).ToList();
        keys.Add(new ObjectReferenceKeyframe { time = length, value = loop ? frames[0].s : frames[^1].s });
        AnimationUtility.SetObjectReferenceCurve(clip, EditorCurveBinding.PPtrCurve("", typeof(SpriteRenderer), "m_Sprite"), keys.ToArray());
        var settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = loop;
        settings.stopTime = length;
        AnimationUtility.SetAnimationClipSettings(clip, settings);
        EditorUtility.SetDirty(clip);
        return clip;
    }

    // Same parameters and graph as the Os Caras controller, so CharacterAnimator drives it. Run reuses Walk, Celebrate
    // reuses Idle (these three don't have their own art), and the bouncer gets a Throw state.
    static AnimatorController MakeController(Spec s, Dictionary<string, AnimationClip> clips)
    {
        string path = $"{AnimDir}/{s.Name}.controller";
        if (AssetDatabase.LoadAssetAtPath<AnimatorController>(path) != null) AssetDatabase.DeleteAsset(path);
        var ctrl = AnimatorController.CreateAnimatorControllerAtPath(path);
        ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
        ctrl.AddParameter(new AnimatorControllerParameter { name = "AttackSpeed", type = AnimatorControllerParameterType.Float, defaultFloat = 1f });
        foreach (var t in new[] { "Attack", "Hurt", "Celebrate" }) ctrl.AddParameter(t, AnimatorControllerParameterType.Trigger);
        ctrl.AddParameter("Dead", AnimatorControllerParameterType.Bool);
        if (clips.ContainsKey("Throw")) ctrl.AddParameter("Throw", AnimatorControllerParameterType.Trigger);

        var sm = ctrl.layers[0].stateMachine;
        AnimatorState Add(string n, AnimationClip m, Vector2 pos) { var st = sm.AddState(n, pos); st.motion = m; st.writeDefaultValues = true; return st; }
        var idle = Add("Idle", clips["Idle"], new Vector2(300, 0));
        var walk = Add("Walk", clips["Walk"], new Vector2(300, 100));
        var run = Add("Run", clips["Walk"], new Vector2(300, 200));
        var attack = Add("Attack", clips["Attack"], new Vector2(600, -100));
        var hurt = Add("Hurt", clips["Hurt"], new Vector2(600, 0));
        var die = Add("Die", clips["KO"], new Vector2(600, 100));
        var celebrate = Add("Celebrate", clips["Idle"], new Vector2(600, 200));
        sm.defaultState = idle;
        attack.speedParameter = "AttackSpeed"; attack.speedParameterActive = true;
        run.speed = 1.35f;

        Go(idle, walk).AddCondition(AnimatorConditionMode.Greater, 0.1f, "Speed");
        Go(walk, idle).AddCondition(AnimatorConditionMode.Less, 0.1f, "Speed");
        Go(walk, run).AddCondition(AnimatorConditionMode.Greater, 4f, "Speed");
        Go(run, walk).AddCondition(AnimatorConditionMode.Less, 4f, "Speed");
        Go(run, idle).AddCondition(AnimatorConditionMode.Less, 0.1f, "Speed");
        Go(attack, idle, 1f);
        Go(hurt, idle, 1f);
        Go(celebrate, idle, 3f);
        Go(celebrate, walk).AddCondition(AnimatorConditionMode.Greater, 0.1f, "Speed");

        var toDie = sm.AddAnyStateTransition(die);
        toDie.hasExitTime = false; toDie.duration = 0; toDie.canTransitionToSelf = false;
        toDie.AddCondition(AnimatorConditionMode.If, 0, "Dead");
        var triggers = new List<(AnimatorState, string, bool)> { (hurt, "Hurt", true), (attack, "Attack", true), (celebrate, "Celebrate", false) };
        if (clips.TryGetValue("Throw", out var throwClip))
        {
            var thr = Add("Throw", throwClip, new Vector2(900, -100));
            Go(thr, idle, 1f);
            triggers.Add((thr, "Throw", false));
        }
        foreach (var (state, trig, self) in triggers)
        {
            var t = sm.AddAnyStateTransition(state);
            t.hasExitTime = false; t.duration = 0; t.canTransitionToSelf = self;
            t.AddCondition(AnimatorConditionMode.If, 0, trig);
            t.AddCondition(AnimatorConditionMode.IfNot, 0, "Dead");
        }
        EditorUtility.SetDirty(ctrl);
        return ctrl;
    }

    static AnimatorStateTransition Go(AnimatorState from, AnimatorState to, float exitTime = -1f)
    {
        var t = from.AddTransition(to);
        t.hasExitTime = exitTime >= 0; t.exitTime = Mathf.Max(0, exitTime);
        t.duration = 0; t.hasFixedDuration = true;
        return t;
    }

    // The cultist's thrown hex: a spinning violet orb with a glow, on the same Projectile as the Os Caras' bullets.
    static Projectile BuildHex()
    {
        var circle = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Sprites/Placeholder/Circle.png");
        var root = new GameObject("Hex");
        root.AddComponent<SortingGroup>();
        root.AddComponent<YSort>();
        Dot(root.transform, "Shadow", circle, new Color(0, 0, 0, 0.35f), new Vector3(0.24f, 0.09f, 1), -1);
        var visual = new GameObject("Visual").transform;
        visual.SetParent(root.transform, false);
        visual.localPosition = new Vector3(0, 0.75f, 0);   // thrown from about shoulder height
        Dot(visual, "Glow", circle, new Color(0.65f, 0.2f, 1f, 0.45f), new Vector3(0.46f, 0.46f, 1), 0);
        Dot(visual, "Core", circle, new Color(0.92f, 0.75f, 1f), new Vector3(0.2f, 0.2f, 1), 1);
        Dot(visual, "Trail", circle, new Color(0.55f, 0.15f, 0.9f, 0.35f), new Vector3(0.5f, 0.16f, 1), -1).transform.localPosition = new Vector3(-0.22f, 0, 0);
        var p = root.AddComponent<Projectile>();
        var so = new SerializedObject(p);
        so.FindProperty("visual").objectReferenceValue = visual;
        so.FindProperty("radius").floatValue = 0.16f;
        so.FindProperty("effectAnchor").objectReferenceValue = visual;
        so.ApplyModifiedPropertiesWithoutUndo();
        var prefab = PrefabUtility.SaveAsPrefabAsset(root, HexPath);
        Object.DestroyImmediate(root);
        return prefab.GetComponent<Projectile>();
    }

    static SpriteRenderer Dot(Transform parent, string name, Sprite s, Color c, Vector3 scale, int order)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localScale = scale;
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = s; sr.color = c; sr.sortingOrder = order;
        return sr;
    }

    static GameObject MakePrefab(Spec s, RuntimeAnimatorController ctrl, Projectile hex)
    {
        var basePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BasePrefab);
        var preview = UnityEditor.SceneManagement.EditorSceneManager.NewPreviewScene();   // keeps the open scene untouched
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(basePrefab, preview);
        try
        {
            inst.name = s.Name;
            var spriteTr = inst.transform.Find("Visual/Sprite");
            var sr = spriteTr.GetComponent<SpriteRenderer>();
            sr.sprite = sprites[$"{s.Name}_Idle_0"];
            var anim = spriteTr.GetComponent<Animator>();
            anim.runtimeAnimatorController = ctrl;
            inst.GetComponent<Rigidbody2D>().mass = s.Mass;
            inst.transform.Find("HealthBar").localPosition = new Vector3(0, s.Height / 100f - 0.38f + 0.25f, 0);
            if (s.Kind == Kind.Grab)   // a wider body and shadow for the big man
            {
                inst.GetComponent<CircleCollider2D>().radius = 0.5f;
                inst.transform.Find("Shadow").localScale = new Vector3(1.15f, 0.36f, 1);
            }

            Set(inst.GetComponent<Health>(), so => so.FindProperty("maxHealth").intValue = s.Hp);
            Set(inst.GetComponent<TopDownMover>(), so =>
            {
                so.FindProperty("moveSpeed").floatValue = s.Speed;
                if (s.Kind == Kind.Grab) so.FindProperty("knockbackDrag").floatValue = 45f;   // shrugs hits off
            });
            Set(inst.GetComponent<EnemyBrain>(), so =>
            {
                so.FindProperty("attackRange").floatValue = s.AttackRange;
                so.FindProperty("windup").floatValue = 0f;
                so.FindProperty("cooldown").floatValue = s.Cooldown;
                so.FindProperty("retreatRange").floatValue = s.Retreat;
                so.FindProperty("horizontalAttacks").boolValue = true;
                so.FindProperty("laneTolerance").floatValue = s.Lane;
                so.FindProperty("minAttackDistance").floatValue = s.MinDistance;
                so.FindProperty("faceTarget").boolValue = s.Kind != Kind.Dash;
                so.FindProperty("steerSmoothing").floatValue = s.Kind == Kind.Grab ? 0.2f : 0.08f;
                so.FindProperty("telegraphColor").colorValue = s.Kind switch
                {
                    Kind.Dash => new Color(0.55f, 1f, 0.55f),      // glow-stick green
                    Kind.Thrower => new Color(0.85f, 0.55f, 1f),   // hex violet
                    _ => new Color(1f, 0.8f, 0.35f),
                };
            });
            var slash = inst.transform.Find("Slash").GetComponent<SpriteRenderer>();
            slash.color = s.Kind == Kind.Dash ? new Color(0.5f, 1f, 0.6f, 0.7f) : new Color(1f, 0.62f, 0.2f, 0.75f);
            Set(inst.GetComponent<MeleeAttacker>(), so =>
            {
                so.FindProperty("moveMultiplierWhileAttacking").floatValue = 0f;
                var a = so.FindProperty("combo");
                a.arraySize = 1;
                var p = a.GetArrayElementAtIndex(0);
                p.FindPropertyRelative("name").stringValue = s.Kind switch { Kind.Grab => "Grab", Kind.Dash => "Dash", _ => "Hex" };
                p.FindPropertyRelative("damage").intValue = s.Dmg;
                p.FindPropertyRelative("knockback").floatValue = s.Kb;
                p.FindPropertyRelative("hitStun").floatValue = s.Stun;
                p.FindPropertyRelative("startup").floatValue = s.Startup;
                p.FindPropertyRelative("active").floatValue = s.Active;
                p.FindPropertyRelative("recovery").floatValue = s.Recovery;
                p.FindPropertyRelative("range").floatValue = s.Range;
                p.FindPropertyRelative("radius").floatValue = 0.6f;
                p.FindPropertyRelative("boxSize").vector2Value = s.Box;
                p.FindPropertyRelative("lunge").floatValue = s.Lunge;
                p.FindPropertyRelative("lungeAtStart").boolValue = false;
                p.FindPropertyRelative("hitStop").floatValue = 0.06f;
                p.FindPropertyRelative("hideSlash").boolValue = s.Kind == Kind.Grab;
                p.FindPropertyRelative("projectile").objectReferenceValue = s.Kind == Kind.Thrower ? hex : null;
                p.FindPropertyRelative("projectileSpeed").floatValue = 10f;
                p.FindPropertyRelative("projectileRange").floatValue = 11f;
                p.FindPropertyRelative("muzzleOffset").vector2Value = new Vector2(0.5f, 0f);
            });

            if (s.Kind == Kind.Grab)
            {
                var g = inst.GetComponent<GrabThrow>(); if (!g) g = inst.AddComponent<GrabThrow>();
                Set(g, so => so.FindProperty("animator").objectReferenceValue = anim);
            }
            if (s.Kind == Kind.Thrower)
            {
                var e = inst.GetComponent<Evade>(); if (!e) e = inst.AddComponent<Evade>();
                Set(e, so =>
                {
                    so.FindProperty("triggerRange").floatValue = 2.4f;
                    so.FindProperty("swingRange").floatValue = 2.8f;
                    so.FindProperty("speed").floatValue = 14f;
                    so.FindProperty("duration").floatValue = 0.2f;
                    so.FindProperty("cooldown").floatValue = 1.2f;
                });
            }
            return PrefabUtility.SaveAsPrefabAsset(inst, $"{PrefabDir}/{s.Name}.prefab");
        }
        finally { Object.DestroyImmediate(inst); UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(preview); }
    }

    static void Set(Object target, System.Action<SerializedObject> edit)
    {
        var so = new SerializedObject(target);
        edit(so);
        so.ApplyModifiedPropertiesWithoutUndo();
    }
}

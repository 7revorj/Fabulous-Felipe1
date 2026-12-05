using System.Collections.Generic;
using System.IO;
using System.Linq;
using Ghastly;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

// Builds Os Caras animation clips, a shared controller + per-character overrides, and enemy prefab
// variants (Assets/Prefabs/OsCaras). Run after CarasSheet.Build, then run CarasGuns.All. Re-runnable.
//
// Attack clips are generated from each character's attack timing (startup / active / recovery), so the
// pose changes and the squash/lunge land exactly when the hit area is live. The sprite sits under a
// "Visual" object that CharacterAnimator flips, so clips can move/lean the sprite in its local space.
public static class CarasEnemies
{
    const string SheetPath = "Assets/Sprites/OsCaras/OsCaras_Sheet.png";
    const string ArcPath = "Assets/Sprites/Placeholder/Arc.png";
    const string AnimDir = "Assets/Animations/OsCaras";
    const string BasePrefab = "Assets/Prefabs/Enemy.prefab";
    const string PrefabDir = "Assets/Prefabs/OsCaras";

    enum Style { Punch, Bat, Gun }

    struct Stats
    {
        public string Name; public Style Style; public int Hp; public float Speed, Mass;
        public int Dmg; public float Kb, Startup, Active, Recovery, Range, Lunge;
        public Vector2 Box;
        public float AttackRange, Cooldown;
        public Color Slash;
        public float Total => Startup + Active + Recovery;
    }

    static readonly Color Orange = new(1f, 0.62f, 0.2f, 0.75f);

    static readonly Stats[] Roster =
    {
        // Heavy brawler: long, readable wind-up, big hit.
        new() { Name = "Big",   Style = Style.Punch, Hp = 70, Speed = 2.2f, Mass = 3f,   Dmg = 12, Kb = 9f,
                Startup = 0.45f, Active = 0.12f, Recovery = 0.5f,  Range = 0.75f, Box = new Vector2(1.1f, 0.5f), Lunge = 5f,
                AttackRange = 1.25f, Cooldown = 0.9f, Slash = Orange },
        // Baseline grunt: quicker jab.
        new() { Name = "Cap",   Style = Style.Punch, Hp = 40, Speed = 3.0f, Mass = 1.5f, Dmg = 8,  Kb = 6f,
                Startup = 0.32f, Active = 0.10f, Recovery = 0.35f, Range = 0.7f,  Box = new Vector2(1.0f, 0.5f), Lunge = 5f,
                AttackRange = 1.15f, Cooldown = 0.8f, Slash = Orange },
        // Pistol (projectile settings come from CarasGuns).
        new() { Name = "Tank",  Style = Style.Gun,   Hp = 35, Speed = 2.6f, Mass = 1.2f, Dmg = 10, Kb = 5f,
                Startup = 0.55f, Active = 0.08f, Recovery = 0.45f, Range = 2.2f,  Box = Vector2.zero, Lunge = 0f,
                AttackRange = 5.5f, Cooldown = 1.1f, Slash = Orange },
        // Bat: longest reach, overhead chop.
        new() { Name = "Afro",  Style = Style.Bat,   Hp = 45, Speed = 2.8f, Mass = 1.5f, Dmg = 11, Kb = 10f,
                Startup = 0.45f, Active = 0.14f, Recovery = 0.5f,  Range = 0.95f, Box = new Vector2(1.4f, 0.55f), Lunge = 3f,
                AttackRange = 1.5f, Cooldown = 1.0f, Slash = Orange },
        // Pistol, quicker on his feet.
        new() { Name = "Track", Style = Style.Gun,   Hp = 35, Speed = 3.2f, Mass = 1.2f, Dmg = 10, Kb = 5f,
                Startup = 0.55f, Active = 0.08f, Recovery = 0.45f, Range = 2.2f,  Box = Vector2.zero, Lunge = 0f,
                AttackRange = 5.5f, Cooldown = 1.1f, Slash = Orange },
    };

    static Dictionary<string, Sprite> sprites;

    public static string All()
    {
        sprites = AssetDatabase.LoadAllAssetsAtPath(SheetPath).OfType<Sprite>().ToDictionary(s => s.name);
        Directory.CreateDirectory(AnimDir);
        Directory.CreateDirectory(PrefabDir);
        var arc = MakeArcSprite();

        var clips = Roster.ToDictionary(r => r.Name, MakeClips);
        var baseCtrl = MakeController(clips["Big"]);
        var controllers = new Dictionary<string, RuntimeAnimatorController> { ["Big"] = baseCtrl };
        foreach (var r in Roster.Skip(1)) controllers[r.Name] = MakeOverride(baseCtrl, clips["Big"], clips[r.Name], r.Name);

        SetupBaseEnemy(baseCtrl, arc);
        var prefabs = Roster.Select(r => MakeVariant(r, controllers[r.Name])).ToArray();
        AssetDatabase.SaveAssets();
        return string.Join(", ", prefabs.Select(AssetDatabase.GetAssetPath));
    }

    // ---------- Slash arc placeholder ----------
    static Sprite MakeArcSprite()
    {
        const int w = 128, h = 64;
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            // Crescent opening towards -x: an ellipse ring centred left of the sprite, cut to its right half.
            float u = (x + 0.5f) / w * 2f - 1f, v = (y + 0.5f) / h * 2f - 1f;
            float px = (u + 0.9f) / 1.8f, d = Mathf.Sqrt(px * px + v * v * 0.95f);
            float ring = Mathf.Clamp01(1f - Mathf.Abs(d - 0.78f) / 0.2f);
            float ends = Mathf.Clamp01((1f - Mathf.Abs(v)) * 2.5f);          // taper the tips
            float lead = Mathf.Clamp01((d - 0.58f) / 0.2f);                  // bright leading edge
            float a = ring * ends * Mathf.Lerp(0.35f, 1f, lead);
            tex.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(a)));
        }
        File.WriteAllBytes(ArcPath, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(ArcPath);
        var imp = (TextureImporter)AssetImporter.GetAtPath(ArcPath);
        imp.textureType = TextureImporterType.Sprite;
        imp.spriteImportMode = SpriteImportMode.Single;
        imp.spritePixelsPerUnit = 128;   // 1 x 0.5 units; scaled to the hit box at runtime
        imp.alphaIsTransparency = true;
        imp.mipmapEnabled = false;
        imp.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Sprite>(ArcPath);
    }

    // ---------- Clips ----------
    static Dictionary<string, AnimationClip> MakeClips(Stats r)
    {
        string who = r.Name;
        Sprite S(string pose) => sprites.TryGetValue($"{who}_{pose}", out var s) ? s : null;
        Sprite idle = S("Idle"), walk = S("Walk"), walkB = S("Walk2") ?? idle, run = S("Run");
        Sprite attack = S("Attack"), hurt = S("Hurt"), die = S("Die"), cheer = S("Celebrate");

        var c = new Dictionary<string, AnimationClip>();

        // Idle: slow breathing.
        c["Idle"] = Clip(who, "Idle", true, 1.6f, Keys((0, idle)), clip =>
        {
            Curve(clip, "m_LocalScale.y", (0, 1), (0.8f, 1.025f), (1.6f, 1));
            Curve(clip, "m_LocalScale.x", (0, 1), (0.8f, 0.99f), (1.6f, 1));
        });

        // Walk: two poses with a bob on each step.
        c["Walk"] = Clip(who, "Walk", true, 0.5f, Keys((0, walk), (0.25f, walkB)), clip =>
            Curve(clip, "m_LocalPosition.y", (0, 0), (0.125f, 0.045f), (0.25f, 0), (0.375f, 0.045f), (0.5f, 0)));

        // Run: faster, bigger bob, slight forward lean.
        c["Run"] = Clip(who, "Run", true, 0.3f, Keys((0, run), (0.15f, walk)), clip =>
        {
            Curve(clip, "m_LocalPosition.y", (0, 0), (0.075f, 0.07f), (0.15f, 0), (0.225f, 0.07f), (0.3f, 0));
            Curve(clip, "localEulerAnglesRaw.z", (0, -4), (0.3f, -4));
        });

        c["Attack"] = AttackClip(r, idle, attack);

        // Hurt: snap back and recover.
        c["Hurt"] = Clip(who, "Hurt", false, 0.35f, Keys((0, hurt)), clip =>
        {
            Curve(clip, "m_LocalPosition.x", (0, 0), (0.05f, -0.14f), (0.35f, 0));
            Curve(clip, "localEulerAnglesRaw.z", (0, 0), (0.05f, 9), (0.35f, 0));
            Curve(clip, "m_LocalScale.x", (0, 1), (0.05f, 0.92f), (0.2f, 1));
            Curve(clip, "m_LocalScale.y", (0, 1), (0.05f, 1.05f), (0.2f, 1));
        });

        // Die: stagger, then drop and slide.
        c["Die"] = Clip(who, "Die", false, 0.6f, Keys((0, hurt), (0.18f, die)), clip =>
        {
            Curve(clip, "m_LocalPosition.x", (0, 0), (0.18f, -0.12f), (0.6f, -0.3f));
            Curve(clip, "m_LocalPosition.y", (0, 0), (0.12f, 0.1f), (0.18f, 0), (0.6f, 0));
        });

        // Celebrate: fist-pump hops.
        c["Celebrate"] = Clip(who, "Celebrate", true, 0.7f, Keys((0, cheer), (0.45f, idle)), clip =>
        {
            Curve(clip, "m_LocalPosition.y", (0, 0), (0.12f, 0.14f), (0.3f, 0), (0.7f, 0));
            Curve(clip, "m_LocalScale.y", (0, 0.95f), (0.12f, 1.05f), (0.3f, 1), (0.7f, 1));
        });
        return c;
    }

    // Wind-up (coil back) → strike (snap forward, stretch) → hold → settle back to stance.
    // Times match the attack data exactly, so AttackSpeed stays at 1.
    static AnimationClip AttackClip(Stats r, Sprite idle, Sprite attack)
    {
        float S = r.Startup, A = r.Active, R = r.Recovery, T = r.Total;
        float hold = S + A + R * 0.55f;   // when the attack pose gives way to the stance

        switch (r.Style)
        {
            case Style.Punch:
                return Clip(r.Name, "Attack", false, T, Keys((0, idle), (S, attack), (hold, idle)), clip =>
                {
                    Curve(clip, "m_LocalPosition.x", (0, 0), (S * 0.75f, -0.09f), (S - 0.01f, -0.11f), (S, 0.1f), (S + A, 0.13f), (hold, 0.03f), (T, 0));
                    Curve(clip, "m_LocalScale.x",    (0, 1), (S * 0.75f, 0.93f), (S - 0.01f, 0.91f), (S, 1.09f), (S + A, 1.05f), (hold, 1), (T, 1));
                    Curve(clip, "m_LocalScale.y",    (0, 1), (S * 0.75f, 1.04f), (S - 0.01f, 1.05f), (S, 0.95f), (S + A, 0.97f), (hold, 1), (T, 1));
                    Curve(clip, "localEulerAnglesRaw.z", (0, 0), (S - 0.01f, 6), (S, -5), (S + A, -4), (hold, 0), (T, 0));
                });

            case Style.Bat:
                // The art's attack pose has the bat cocked overhead: use it for the wind-up, then chop forward.
                return Clip(r.Name, "Attack", false, T, Keys((0, attack), (hold, idle)), clip =>
                {
                    Curve(clip, "m_LocalPosition.x", (0, 0), (S - 0.01f, -0.12f), (S, 0.08f), (S + A, 0.14f), (hold, 0.03f), (T, 0));
                    Curve(clip, "m_LocalPosition.y", (0, 0), (S - 0.01f, 0.05f), (S, 0), (T, 0));
                    Curve(clip, "localEulerAnglesRaw.z", (0, 0), (S * 0.8f, 12), (S - 0.01f, 14), (S + 0.04f, -22), (S + A, -16), (hold, 0), (T, 0));
                    Curve(clip, "m_LocalScale.x", (0, 1), (S - 0.01f, 0.94f), (S, 1.08f), (S + A, 1.04f), (hold, 1), (T, 1));
                    Curve(clip, "m_LocalScale.y", (0, 1), (S - 0.01f, 1.05f), (S, 0.95f), (S + A, 0.97f), (hold, 1), (T, 1));
                });

            default: // Gun: brace, then the gun comes up as it fires (the pose has the muzzle flash) with a recoil kick.
                return Clip(r.Name, "Attack", false, T, Keys((0, idle), (S, attack), (hold, idle)), clip =>
                {
                    Curve(clip, "m_LocalPosition.x", (0, 0), (S - 0.01f, -0.05f), (S, 0.04f), (S + 0.06f, -0.1f), (hold, -0.02f), (T, 0));
                    Curve(clip, "localEulerAnglesRaw.z", (0, 0), (S - 0.01f, 3), (S, 0), (S + 0.06f, 7), (hold, 0), (T, 0));
                    Curve(clip, "m_LocalScale.y", (0, 1), (S - 0.01f, 0.96f), (S, 1.02f), (S + 0.1f, 1), (T, 1));
                });
        }
    }

    static (float, Sprite)[] Keys(params (float, Sprite)[] k) => k;

    static AnimationClip Clip(string who, string state, bool loop, float length, (float t, Sprite s)[] frames,
        System.Action<AnimationClip> curves)
    {
        string dir = $"{AnimDir}/{who}";
        Directory.CreateDirectory(dir);
        string path = $"{dir}/Caras_{who}_{state}.anim";
        var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
        if (clip == null) { clip = new AnimationClip(); AssetDatabase.CreateAsset(clip, path); }
        clip.ClearCurves();
        foreach (var b in AnimationUtility.GetObjectReferenceCurveBindings(clip)) AnimationUtility.SetObjectReferenceCurve(clip, b, null);
        clip.frameRate = 60;

        // Sprite keys, plus a closing key so the clip's length is exact.
        var keys = frames.Select(f => new ObjectReferenceKeyframe { time = f.t, value = f.s }).ToList();
        keys.Add(new ObjectReferenceKeyframe { time = length, value = loop ? frames[0].s : frames[^1].s });
        AnimationUtility.SetObjectReferenceCurve(clip, EditorCurveBinding.PPtrCurve("", typeof(SpriteRenderer), "m_Sprite"), keys.ToArray());

        curves?.Invoke(clip);

        var settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = loop;
        settings.stopTime = length;
        AnimationUtility.SetAnimationClipSettings(clip, settings);
        EditorUtility.SetDirty(clip);
        return clip;
    }

    // Transform curve on the animated sprite. ClampedAuto tangents ease in/out without overshooting,
    // so near-coincident keys (e.g. S-0.01 → S) read as a snap.
    static void Curve(AnimationClip clip, string property, params (float t, float v)[] keys)
    {
        var curve = new AnimationCurve(keys.Select(k => new Keyframe(k.t, k.v)).ToArray());
        for (int i = 0; i < curve.length; i++)
        {
            AnimationUtility.SetKeyLeftTangentMode(curve, i, AnimationUtility.TangentMode.ClampedAuto);
            AnimationUtility.SetKeyRightTangentMode(curve, i, AnimationUtility.TangentMode.ClampedAuto);
        }
        clip.SetCurve("", typeof(Transform), property, curve);
        if (property == "localEulerAnglesRaw.z")   // Euler curves want all three axes
        {
            clip.SetCurve("", typeof(Transform), "localEulerAnglesRaw.x", AnimationCurve.Constant(0, keys[^1].t, 0));
            clip.SetCurve("", typeof(Transform), "localEulerAnglesRaw.y", AnimationCurve.Constant(0, keys[^1].t, 0));
        }
    }

    // ---------- Controllers ----------
    static AnimatorController MakeController(Dictionary<string, AnimationClip> clips)
    {
        string path = $"{AnimDir}/OsCaras.controller";
        if (AssetDatabase.LoadAssetAtPath<AnimatorController>(path) != null) AssetDatabase.DeleteAsset(path);
        var ctrl = AnimatorController.CreateAnimatorControllerAtPath(path);

        ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
        ctrl.AddParameter(new AnimatorControllerParameter { name = "AttackSpeed", type = AnimatorControllerParameterType.Float, defaultFloat = 1f });
        ctrl.AddParameter("Attack", AnimatorControllerParameterType.Trigger);
        ctrl.AddParameter("Hurt", AnimatorControllerParameterType.Trigger);
        ctrl.AddParameter("Celebrate", AnimatorControllerParameterType.Trigger);
        ctrl.AddParameter("Dead", AnimatorControllerParameterType.Bool);

        var sm = ctrl.layers[0].stateMachine;
        // Write Defaults on: a state that doesn't animate a property resets it, so an interrupted attack never leaves the body leaning.
        AnimatorState Add(string n, Vector2 pos) { var s = sm.AddState(n, pos); s.motion = clips[n]; s.writeDefaultValues = true; return s; }
        var idle = Add("Idle", new Vector2(300, 0)); var walk = Add("Walk", new Vector2(300, 100)); var run = Add("Run", new Vector2(300, 200));
        var attack = Add("Attack", new Vector2(600, -100)); var hurt = Add("Hurt", new Vector2(600, 0));
        var die = Add("Die", new Vector2(600, 100)); var celebrate = Add("Celebrate", new Vector2(600, 200));
        sm.defaultState = idle;
        attack.speedParameter = "AttackSpeed"; attack.speedParameterActive = true;

        // Same graph as the Felipe controller, so CharacterAnimator drives both.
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
        foreach (var (state, trig, self) in new[] { (hurt, "Hurt", true), (attack, "Attack", true), (celebrate, "Celebrate", false) })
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

    static AnimatorOverrideController MakeOverride(AnimatorController baseCtrl, Dictionary<string, AnimationClip> baseClips,
        Dictionary<string, AnimationClip> clips, string who)
    {
        string path = $"{AnimDir}/OsCaras_{who}.overrideController";
        var o = AssetDatabase.LoadAssetAtPath<AnimatorOverrideController>(path);
        if (o == null) { o = new AnimatorOverrideController(baseCtrl); AssetDatabase.CreateAsset(o, path); }
        o.runtimeAnimatorController = baseCtrl;
        o.ApplyOverrides(baseClips.Select(kv => new KeyValuePair<AnimationClip, AnimationClip>(kv.Value, clips[kv.Key])).ToList());
        EditorUtility.SetDirty(o);
        return o;
    }

    // ---------- Prefabs ----------
    static void SetupBaseEnemy(RuntimeAnimatorController ctrl, Sprite arc)
    {
        var root = PrefabUtility.LoadPrefabContents(BasePrefab);
        try
        {
            foreach (var n in new[] { "Body", "Sprite", "Visual" })
            {
                var old = root.transform.Find(n);
                if (old) Object.DestroyImmediate(old.gameObject);
            }

            // Visual (flipped left/right by CharacterAnimator) → Sprite (animated).
            var visual = new GameObject("Visual").transform;
            visual.SetParent(root.transform, false);
            visual.localPosition = new Vector3(0, -0.38f, 0);   // feet on the shadow
            var go = new GameObject("Sprite");
            go.transform.SetParent(visual, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprites["Big_Idle"];
            var anim = go.AddComponent<Animator>();
            anim.runtimeAnimatorController = ctrl;

            var shadow = root.transform.Find("Shadow");
            shadow.GetComponent<SpriteRenderer>().sortingOrder = -2;
            shadow.localScale = new Vector3(0.9f, 0.3f, 1);
            root.transform.Find("Facing").GetComponent<SpriteRenderer>().sortingOrder = -1;
            root.transform.Find("HealthBar").localPosition = new Vector3(0, 1.35f, 0);

            var slash = root.transform.Find("Slash").GetComponent<SpriteRenderer>();
            slash.sprite = arc;
            slash.sortingOrder = 2;

            Set(root.GetComponent<HitFlash>(), so =>
            {
                so.FindProperty("target").objectReferenceValue = sr;
                so.FindProperty("flashColor").colorValue = new Color(1f, 0.35f, 0.35f);
            });
            Set(root.GetComponent<EnemyBrain>(), so =>
            {
                so.FindProperty("telegraph").objectReferenceValue = sr;
                so.FindProperty("telegraphColor").colorValue = new Color(1f, 0.8f, 0.35f);
                so.FindProperty("corpseTime").floatValue = 1.5f;
                so.FindProperty("windup").floatValue = 0f;   // the attack's startup is the wind-up
            });
            var ca = root.GetComponent<CharacterAnimator>();
            if (ca == null) ca = root.AddComponent<CharacterAnimator>();
            Set(ca, so =>
            {
                so.FindProperty("animator").objectReferenceValue = anim;
                so.FindProperty("sprite").objectReferenceValue = sr;
                so.FindProperty("flipRoot").objectReferenceValue = visual;
                so.FindProperty("celebrateOnWaveClear").boolValue = false;
                so.FindProperty("celebrateOnPlayerDeath").boolValue = true;
            });
            PrefabUtility.SaveAsPrefabAsset(root, BasePrefab);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    static GameObject MakeVariant(Stats r, RuntimeAnimatorController ctrl)
    {
        var basePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BasePrefab);
        var preview = UnityEditor.SceneManagement.EditorSceneManager.NewPreviewScene();   // keeps the user's scene untouched
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(basePrefab, preview);
        try
        {
            inst.name = $"Caras_{r.Name}";
            var sprite = inst.transform.Find("Visual/Sprite");
            sprite.GetComponent<SpriteRenderer>().sprite = sprites[$"{r.Name}_Idle"];
            sprite.GetComponent<Animator>().runtimeAnimatorController = ctrl;
            inst.GetComponent<Rigidbody2D>().mass = r.Mass;

            bool melee = r.Style != Style.Gun;
            Set(inst.GetComponent<Health>(), so => so.FindProperty("maxHealth").intValue = r.Hp);
            Set(inst.GetComponent<TopDownMover>(), so => so.FindProperty("moveSpeed").floatValue = r.Speed);
            Set(inst.GetComponent<EnemyBrain>(), so =>
            {
                so.FindProperty("attackRange").floatValue = r.AttackRange;
                so.FindProperty("windup").floatValue = 0f;
                so.FindProperty("cooldown").floatValue = r.Cooldown;
                so.FindProperty("horizontalAttacks").boolValue = melee;
                so.FindProperty("laneTolerance").floatValue = 0.2f;
                so.FindProperty("minAttackDistance").floatValue = 0.55f;
            });
            inst.transform.Find("Slash").GetComponent<SpriteRenderer>().color = r.Slash;
            Set(inst.GetComponent<MeleeAttacker>(), so =>
            {
                so.FindProperty("moveMultiplierWhileAttacking").floatValue = 0f;   // plant feet; the lunge supplies the step
                var a = so.FindProperty("combo");
                a.arraySize = 1;
                var p = a.GetArrayElementAtIndex(0);
                p.FindPropertyRelative("name").stringValue = r.Name + " Attack";
                p.FindPropertyRelative("damage").intValue = r.Dmg;
                p.FindPropertyRelative("knockback").floatValue = r.Kb;
                p.FindPropertyRelative("hitStun").floatValue = 0.3f;
                p.FindPropertyRelative("startup").floatValue = r.Startup;
                p.FindPropertyRelative("active").floatValue = r.Active;
                p.FindPropertyRelative("recovery").floatValue = r.Recovery;
                p.FindPropertyRelative("range").floatValue = r.Range;
                p.FindPropertyRelative("radius").floatValue = 0.6f;
                p.FindPropertyRelative("boxSize").vector2Value = r.Box;
                p.FindPropertyRelative("lunge").floatValue = r.Lunge;
                p.FindPropertyRelative("hitStop").floatValue = 0.06f;
            });
            return PrefabUtility.SaveAsPrefabAsset(inst, $"{PrefabDir}/Caras_{r.Name}.prefab");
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

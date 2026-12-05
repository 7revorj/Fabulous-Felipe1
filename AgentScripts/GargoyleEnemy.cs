using System.Collections.Generic;
using System.IO;
using System.Linq;
using Ghastly;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

// Builds the Demon Gargoyle enemy: clips, controller (with a Leap state), and Assets/Prefabs/Gargoyle/Gargoyle.prefab
// as a variant of Enemy.prefab with a LeapAttack. Run after GargoyleSheet.Build (and after CarasEnemies.All if that is re-run).
public static class GargoyleEnemy
{
    const string SheetPath = "Assets/Sprites/Gargoyle/Gargoyle_Sheet.png";
    const string AnimDir = "Assets/Animations/Gargoyle";
    const string BasePrefab = "Assets/Prefabs/Enemy.prefab";
    const string PrefabPath = "Assets/Prefabs/Gargoyle/Gargoyle.prefab";

    // Claw swipe (close range)
    const float S = 0.4f, A = 0.12f, R = 0.45f;
    // Leap (mid range)
    const float LW = 0.55f, LA = 0.5f, LR = 0.6f;

    static Dictionary<string, Sprite> sp;
    static Sprite F(string n) => sp["Gargoyle_" + n];

    public static string All()
    {
        sp = AssetDatabase.LoadAllAssetsAtPath(SheetPath).OfType<Sprite>().ToDictionary(s => s.name);
        Directory.CreateDirectory(AnimDir);
        Directory.CreateDirectory(Path.GetDirectoryName(PrefabPath));
        var clips = MakeClips();
        var ctrl = MakeController(clips);
        var prefab = MakePrefab(ctrl);
        AssetDatabase.SaveAssets();
        return AssetDatabase.GetAssetPath(prefab);
    }

    // ---------- Clips ----------
    static Dictionary<string, AnimationClip> MakeClips()
    {
        var c = new Dictionary<string, AnimationClip>();
        c["Idle"] = Clip("Idle", true, 5 / 6f, Seq(6, "Idle_0", "Idle_1", "Idle_2", "Idle_3", "Idle_4"), null);
        c["Walk"] = Clip("Walk", true, 0.8f, Seq(10, Enumerable.Range(0, 8).Select(i => "Walk_" + i).ToArray()), null);
        c["Run"] = Clip("Run", true, 8 / 12f, Seq(12, Enumerable.Range(0, 8).Select(i => "Run_" + i).ToArray()), null);

        // Claw: rear back over the wind-up, lunge and swipe, recover.
        float T = S + A + R, hold = S + A + R * 0.6f;
        c["Attack"] = Clip("Attack", false, T, K((0, "Attack_0"), (S * 0.25f, "Attack_1"), (S * 0.5f, "Attack_2"), (S * 0.75f, "Attack_3"),
            (S, "Attack_5"), (S + A * 0.5f, "Attack_6"), (S + A, "Attack_7"), (hold, "Idle_0")), clip =>
        {
            Curve(clip, "m_LocalPosition.x", (0, 0), (S - 0.01f, -0.08f), (S, 0.1f), (S + A, 0.14f), (hold, 0.02f), (T, 0));
            Curve(clip, "m_LocalScale.x", (0, 1), (S - 0.01f, 0.95f), (S, 1.07f), (S + A, 1.03f), (hold, 1), (T, 1));
            Curve(clip, "m_LocalScale.y", (0, 1), (S - 0.01f, 1.04f), (S, 0.96f), (S + A, 0.98f), (hold, 1), (T, 1));
        });

        // Leap: crouch with wings rising, spring, fly, slam, recover. Timing matches LeapAttack exactly.
        float LT = LW + LA + LR, land = LW + LA;
        c["Leap"] = Clip("Leap", false, LT, K((0, "Attack_0"), (LW * 0.35f, "Attack_1"), (LW * 0.7f, "Attack_2"),
            (LW, "Attack_4"), (LW + LA * 0.3f, "Attack_5"), (land, "Attack_6"), (land + 0.15f, "Attack_7"), (land + LR * 0.7f, "Idle_0")), clip =>
        {
            Curve(clip, "m_LocalScale.y", (0, 1), (LW - 0.01f, 0.86f), (LW, 1.1f), (LW + 0.12f, 1), (land - 0.01f, 1), (land, 0.84f), (land + 0.15f, 1), (LT, 1));
            Curve(clip, "m_LocalScale.x", (0, 1), (LW - 0.01f, 1.08f), (LW, 0.93f), (LW + 0.12f, 1), (land - 0.01f, 1), (land, 1.12f), (land + 0.15f, 1), (LT, 1));
            Curve(clip, "localEulerAnglesRaw.z", (0, 0), (LW - 0.01f, 4), (LW, -10), (land - 0.01f, -14), (land, 0), (LT, 0));
        });

        c["Hurt"] = Clip("Hurt", false, 0.3f, Seq(10, "Hurt_0", "Hurt_1", "Hurt_2"), clip =>
        {
            Curve(clip, "m_LocalPosition.x", (0, 0), (0.05f, -0.15f), (0.3f, 0));
            Curve(clip, "localEulerAnglesRaw.z", (0, 0), (0.05f, 8), (0.3f, 0));
        });

        // No death row on the sheet: stagger, collapse, fade out.
        c["Die"] = Clip("Die", false, 1.4f, K((0, "Hurt_0"), (0.15f, "Hurt_3"), (0.3f, "Hurt_4")), clip =>
        {
            Curve(clip, "m_LocalPosition.x", (0, 0), (0.3f, -0.2f), (1.4f, -0.25f));
            Curve(clip, "m_LocalScale.y", (0, 1), (0.3f, 0.92f), (1.4f, 0.85f));
            var fade = new AnimationCurve(new Keyframe(0, 1), new Keyframe(0.6f, 1), new Keyframe(1.4f, 0));
            clip.SetCurve("", typeof(SpriteRenderer), "m_Color.a", fade);
        });

        // Roar, wings up.
        c["Celebrate"] = Clip("Celebrate", true, 0.5f, Seq(4, "Attack_1", "Attack_2"), clip =>
            Curve(clip, "m_LocalScale.y", (0, 1), (0.25f, 1.04f), (0.5f, 1)));
        return c;
    }

    static (float, string)[] Seq(float fps, params string[] names) => names.Select((n, i) => (i / fps, n)).ToArray();
    static (float, string)[] K(params (float, string)[] k) => k;

    static AnimationClip Clip(string state, bool loop, float length, (float t, string n)[] frames, System.Action<AnimationClip> curves)
    {
        string path = $"{AnimDir}/Gargoyle_{state}.anim";
        var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
        if (clip == null) { clip = new AnimationClip(); AssetDatabase.CreateAsset(clip, path); }
        clip.ClearCurves();
        foreach (var b in AnimationUtility.GetObjectReferenceCurveBindings(clip)) AnimationUtility.SetObjectReferenceCurve(clip, b, null);
        clip.frameRate = 60;
        var keys = frames.Select(f => new ObjectReferenceKeyframe { time = f.t, value = F(f.n) }).ToList();
        keys.Add(new ObjectReferenceKeyframe { time = length, value = loop ? F(frames[0].n) : F(frames[^1].n) });
        AnimationUtility.SetObjectReferenceCurve(clip, EditorCurveBinding.PPtrCurve("", typeof(SpriteRenderer), "m_Sprite"), keys.ToArray());
        curves?.Invoke(clip);
        var st = AnimationUtility.GetAnimationClipSettings(clip);
        st.loopTime = loop; st.stopTime = length;
        AnimationUtility.SetAnimationClipSettings(clip, st);
        EditorUtility.SetDirty(clip);
        return clip;
    }

    static void Curve(AnimationClip clip, string property, params (float t, float v)[] keys)
    {
        var curve = new AnimationCurve(keys.Select(k => new Keyframe(k.t, k.v)).ToArray());
        for (int i = 0; i < curve.length; i++)
        {
            AnimationUtility.SetKeyLeftTangentMode(curve, i, AnimationUtility.TangentMode.ClampedAuto);
            AnimationUtility.SetKeyRightTangentMode(curve, i, AnimationUtility.TangentMode.ClampedAuto);
        }
        clip.SetCurve("", typeof(Transform), property, curve);
        if (property == "localEulerAnglesRaw.z")
        {
            clip.SetCurve("", typeof(Transform), "localEulerAnglesRaw.x", AnimationCurve.Constant(0, keys[^1].t, 0));
            clip.SetCurve("", typeof(Transform), "localEulerAnglesRaw.y", AnimationCurve.Constant(0, keys[^1].t, 0));
        }
    }

    // ---------- Controller ----------
    static AnimatorController MakeController(Dictionary<string, AnimationClip> clips)
    {
        string path = $"{AnimDir}/Gargoyle.controller";
        if (AssetDatabase.LoadAssetAtPath<AnimatorController>(path) != null) AssetDatabase.DeleteAsset(path);
        var ctrl = AnimatorController.CreateAnimatorControllerAtPath(path);
        ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
        ctrl.AddParameter(new AnimatorControllerParameter { name = "AttackSpeed", type = AnimatorControllerParameterType.Float, defaultFloat = 1f });
        foreach (var trig in new[] { "Attack", "Leap", "Hurt", "Celebrate" }) ctrl.AddParameter(trig, AnimatorControllerParameterType.Trigger);
        ctrl.AddParameter("Dead", AnimatorControllerParameterType.Bool);

        var sm = ctrl.layers[0].stateMachine;
        AnimatorState Add(string n, float x, float y) { var s = sm.AddState(n, new Vector3(x, y, 0)); s.motion = clips[n]; s.writeDefaultValues = true; return s; }
        var idle = Add("Idle", 300, 0); var walk = Add("Walk", 300, 100); var run = Add("Run", 300, 200);
        var attack = Add("Attack", 600, -150); var leap = Add("Leap", 600, -50); var hurt = Add("Hurt", 600, 50);
        var die = Add("Die", 600, 150); var celebrate = Add("Celebrate", 600, 250);
        sm.defaultState = idle;
        attack.speedParameter = "AttackSpeed"; attack.speedParameterActive = true;

        const float runAbove = 2.4f;   // chasing speed is 2.8, so a chase uses the run cycle
        Go(idle, walk).AddCondition(AnimatorConditionMode.Greater, 0.1f, "Speed");
        Go(walk, idle).AddCondition(AnimatorConditionMode.Less, 0.1f, "Speed");
        Go(walk, run).AddCondition(AnimatorConditionMode.Greater, runAbove, "Speed");
        Go(run, walk).AddCondition(AnimatorConditionMode.Less, runAbove, "Speed");
        Go(run, idle).AddCondition(AnimatorConditionMode.Less, 0.1f, "Speed");
        Go(attack, idle, 1f);
        Go(leap, idle, 1f);
        Go(hurt, idle, 1f);
        Go(celebrate, idle, 4f);
        Go(celebrate, walk).AddCondition(AnimatorConditionMode.Greater, 0.1f, "Speed");

        var toDie = sm.AddAnyStateTransition(die);
        toDie.hasExitTime = false; toDie.duration = 0; toDie.canTransitionToSelf = false;
        toDie.AddCondition(AnimatorConditionMode.If, 0, "Dead");
        foreach (var (state, trig, self) in new[] { (hurt, "Hurt", true), (leap, "Leap", false), (attack, "Attack", true), (celebrate, "Celebrate", false) })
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

    // ---------- Prefab ----------
    static GameObject MakePrefab(RuntimeAnimatorController ctrl)
    {
        var basePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BasePrefab);
        var preview = UnityEditor.SceneManagement.EditorSceneManager.NewPreviewScene();
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(basePrefab, preview);
        try
        {
            inst.name = "Gargoyle";
            var visual = inst.transform.Find("Visual");
            var spriteT = visual.Find("Sprite");
            spriteT.GetComponent<SpriteRenderer>().sprite = F("Idle_0");
            spriteT.GetComponent<Animator>().runtimeAnimatorController = ctrl;
            inst.transform.Find("HealthBar").localPosition = new Vector3(0, 1.75f, 0);
            var shadow = inst.transform.Find("Shadow");
            shadow.localScale = new Vector3(1.4f, 0.4f, 1f);
            inst.GetComponent<Rigidbody2D>().mass = 2.5f;
            inst.GetComponent<CircleCollider2D>().radius = 0.5f;

            Set(inst.GetComponent<Health>(), so => so.FindProperty("maxHealth").intValue = 90);
            Set(inst.GetComponent<TopDownMover>(), so => so.FindProperty("moveSpeed").floatValue = 2.8f);
            Set(inst.GetComponent<EnemyBrain>(), so =>
            {
                so.FindProperty("attackRange").floatValue = 1.45f;
                so.FindProperty("windup").floatValue = 0f;
                so.FindProperty("cooldown").floatValue = 0.8f;
                so.FindProperty("horizontalAttacks").boolValue = true;
                so.FindProperty("laneTolerance").floatValue = 0.22f;
                so.FindProperty("minAttackDistance").floatValue = 0.6f;
                so.FindProperty("retreatRange").floatValue = 0f;
                so.FindProperty("corpseTime").floatValue = 1.5f;
            });
            Set(inst.GetComponent<MeleeAttacker>(), so =>
            {
                so.FindProperty("moveMultiplierWhileAttacking").floatValue = 0f;
                var a = so.FindProperty("combo"); a.arraySize = 1;
                var p = a.GetArrayElementAtIndex(0);
                p.FindPropertyRelative("name").stringValue = "Claw";
                p.FindPropertyRelative("damage").intValue = 12;
                p.FindPropertyRelative("knockback").floatValue = 8f;
                p.FindPropertyRelative("hitStun").floatValue = 0.35f;
                p.FindPropertyRelative("startup").floatValue = S;
                p.FindPropertyRelative("active").floatValue = A;
                p.FindPropertyRelative("recovery").floatValue = R;
                p.FindPropertyRelative("range").floatValue = 0.9f;
                p.FindPropertyRelative("radius").floatValue = 0.6f;
                p.FindPropertyRelative("boxSize").vector2Value = new Vector2(1.3f, 0.6f);
                p.FindPropertyRelative("lunge").floatValue = 4f;
                p.FindPropertyRelative("lungeAtStart").boolValue = false;
                p.FindPropertyRelative("hitStop").floatValue = 0.07f;
                p.FindPropertyRelative("projectile").objectReferenceValue = null;
            });
            inst.transform.Find("Slash").GetComponent<SpriteRenderer>().color = new Color(1f, 0.3f, 0.25f, 0.8f);

            // Landing marker (detached to the floor at runtime by LeapAttack).
            var markerGo = new GameObject("LeapMarker");
            markerGo.transform.SetParent(inst.transform, false);
            var marker = markerGo.AddComponent<SpriteRenderer>();
            marker.sprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Sprites/Placeholder/Circle.png");
            marker.color = new Color(1f, 0.15f, 0.1f, 0.4f);
            marker.enabled = false;

            var leap = inst.GetComponent<LeapAttack>();
            if (leap == null) leap = inst.AddComponent<LeapAttack>();
            Set(leap, so =>
            {
                so.FindProperty("minRange").floatValue = 2.5f;
                so.FindProperty("maxRange").floatValue = 6.5f;
                so.FindProperty("cooldown").floatValue = 4f;
                so.FindProperty("windup").floatValue = LW;
                so.FindProperty("airTime").floatValue = LA;
                so.FindProperty("recovery").floatValue = LR;
                so.FindProperty("height").floatValue = 1.6f;
                so.FindProperty("visual").objectReferenceValue = visual;
                so.FindProperty("shadow").objectReferenceValue = shadow;
                so.FindProperty("slamRadius").floatValue = 1.1f;
                so.FindProperty("damage").intValue = 16;
                so.FindProperty("knockback").floatValue = 11f;
                so.FindProperty("hitStun").floatValue = 0.45f;
                so.FindProperty("marker").objectReferenceValue = marker;
            });
            return PrefabUtility.SaveAsPrefabAsset(inst, PrefabPath);
        }
        finally { Object.DestroyImmediate(inst); UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(preview); }
    }

    static void Set(Object t, System.Action<SerializedObject> edit) { var so = new SerializedObject(t); edit(so); so.ApplyModifiedPropertiesWithoutUndo(); }
}

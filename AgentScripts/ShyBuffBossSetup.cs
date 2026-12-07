using System.Linq;
using Ghastly;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

// Builds Shy LeBuff, the dungeon's boss: the Os Caras gunman in the wife-beater (Tank), taken out of the regular
// rotation and made his own boss. Assets/Prefabs/Bosses/ShyBuff.prefab is a variant of Caras_Tank (so it keeps his
// art and pistol) that is bigger and much tougher, can't be stunlocked, jumps out of the dark at Felipe (LeapAttack),
// and goes into a frenzy at half health (ShyBuffBoss). He gets his own controller, the Tank clips plus a Leap.
// Run after CarasEnemies.All + CarasGuns.All (if those are re-run), then DungeonStage.BuildScene. Re-runnable:
//   ShyBuffBossSetup.All()
public static class ShyBuffBossSetup
{
    const string SheetPath = "Assets/Sprites/OsCaras/OsCaras_Sheet.png";
    const string TankClips = "Assets/Animations/OsCaras/Tank";
    const string AnimDir = "Assets/Animations/ShyBuff";
    const string TankPrefab = "Assets/Prefabs/OsCaras/Caras_Tank.prefab";
    const string PrefabDir = "Assets/Prefabs/Bosses";
    const string PrefabPath = PrefabDir + "/ShyBuff.prefab";
    const int HurtboxLayer = 8;

    const float Scale = 1.4f;
    // Leap timing (the clip matches it exactly).
    const float LW = 0.5f, LA = 0.55f, LR = 0.5f;

    public static string All()
    {
        System.IO.Directory.CreateDirectory(AnimDir);
        System.IO.Directory.CreateDirectory(PrefabDir);
        var ctrl = MakeController();
        var prefab = MakePrefab(ctrl);
        AssetDatabase.SaveAssets();
        return AssetDatabase.GetAssetPath(prefab);
    }

    static Sprite S(string name) => AssetDatabase.LoadAllAssetsAtPath(SheetPath).OfType<Sprite>().First(s => s.name == name);

    // Crouch, spring up with his arms flung over his head, come down running.
    static AnimationClip LeapClip()
    {
        string path = $"{AnimDir}/ShyBuff_Leap.anim";
        var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
        if (clip == null) { clip = new AnimationClip(); AssetDatabase.CreateAsset(clip, path); }
        clip.ClearCurves();
        clip.frameRate = 60;
        float T = LW + LA + LR;
        var keys = new[]
        {
            new ObjectReferenceKeyframe { time = 0f, value = S("Tank_Idle") },
            new ObjectReferenceKeyframe { time = LW, value = S("Tank_Celebrate") },
            new ObjectReferenceKeyframe { time = LW + LA, value = S("Tank_Run") },
            new ObjectReferenceKeyframe { time = LW + LA + LR * 0.6f, value = S("Tank_Idle") },
            new ObjectReferenceKeyframe { time = T, value = S("Tank_Idle") },
        };
        AnimationUtility.SetObjectReferenceCurve(clip, EditorCurveBinding.PPtrCurve("", typeof(SpriteRenderer), "m_Sprite"), keys);
        Curve(clip, "m_LocalScale.y", (0, 1), (LW * 0.8f, 0.84f), (LW, 1.1f), (LW + 0.15f, 1f), (LW + LA, 0.86f), (LW + LA + 0.15f, 1f), (T, 1));
        Curve(clip, "m_LocalScale.x", (0, 1), (LW * 0.8f, 1.08f), (LW, 0.94f), (LW + 0.15f, 1f), (LW + LA, 1.1f), (LW + LA + 0.15f, 1f), (T, 1));
        Curve(clip, "localEulerAnglesRaw.z", (0, 0), (LW * 0.8f, 6), (LW, -8), (LW + LA, -4), (LW + LA + 0.2f, 0), (T, 0));
        var settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = false;
        settings.stopTime = T;
        AnimationUtility.SetAnimationClipSettings(clip, settings);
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

    static AnimatorController MakeController()
    {
        AnimationClip Tank(string state) => AssetDatabase.LoadAssetAtPath<AnimationClip>($"{TankClips}/Caras_Tank_{state}.anim");
        var leapClip = LeapClip();

        string path = $"{AnimDir}/ShyBuff.controller";
        if (AssetDatabase.LoadAssetAtPath<AnimatorController>(path) != null) AssetDatabase.DeleteAsset(path);
        var ctrl = AnimatorController.CreateAnimatorControllerAtPath(path);
        ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
        ctrl.AddParameter(new AnimatorControllerParameter { name = "AttackSpeed", type = AnimatorControllerParameterType.Float, defaultFloat = 1f });
        foreach (var trig in new[] { "Attack", "Leap", "Hurt", "Celebrate" }) ctrl.AddParameter(trig, AnimatorControllerParameterType.Trigger);
        ctrl.AddParameter("Dead", AnimatorControllerParameterType.Bool);

        var sm = ctrl.layers[0].stateMachine;
        AnimatorState Add(string n, Motion m, float x, float y) { var s = sm.AddState(n, new Vector3(x, y, 0)); s.motion = m; s.writeDefaultValues = true; return s; }
        var idle = Add("Idle", Tank("Idle"), 300, 0); var walk = Add("Walk", Tank("Walk"), 300, 100); var run = Add("Run", Tank("Run"), 300, 200);
        var attack = Add("Attack", Tank("Attack"), 600, -150); var leap = Add("Leap", leapClip, 600, -50); var hurt = Add("Hurt", Tank("Hurt"), 600, 50);
        var die = Add("Die", Tank("Die"), 600, 150); var celebrate = Add("Celebrate", Tank("Celebrate"), 600, 250);
        sm.defaultState = idle;
        attack.speedParameter = "AttackSpeed"; attack.speedParameterActive = true;

        const float runAbove = 3.4f;
        Go(idle, walk).AddCondition(AnimatorConditionMode.Greater, 0.1f, "Speed");
        Go(walk, idle).AddCondition(AnimatorConditionMode.Less, 0.1f, "Speed");
        Go(walk, run).AddCondition(AnimatorConditionMode.Greater, runAbove, "Speed");
        Go(run, walk).AddCondition(AnimatorConditionMode.Less, runAbove, "Speed");
        Go(run, idle).AddCondition(AnimatorConditionMode.Less, 0.1f, "Speed");
        Go(attack, idle, 1f);
        Go(leap, idle, 1f);
        Go(hurt, idle, 1f);
        Go(celebrate, idle, 3f);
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

    static GameObject MakePrefab(RuntimeAnimatorController ctrl)
    {
        var tank = AssetDatabase.LoadAssetAtPath<GameObject>(TankPrefab);
        var preview = UnityEditor.SceneManagement.EditorSceneManager.NewPreviewScene();
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(tank, preview);
        try
        {
            inst.name = "ShyBuff";
            var visual = inst.transform.Find("Visual");
            visual.localScale = new Vector3(Scale, Scale, 1f);
            var spriteT = visual.Find("Sprite");
            spriteT.GetComponent<Animator>().runtimeAnimatorController = ctrl;
            var shadow = inst.transform.Find("Shadow");
            shadow.localScale = new Vector3(0.9f * Scale, 0.3f * Scale, 1f);
            // His health goes on the boss bar at the bottom of the screen instead.
            inst.transform.Find("HealthBar").gameObject.SetActive(false);
            inst.GetComponent<Rigidbody2D>().mass = 4f;

            Set(inst.GetComponent<Health>(), so =>
            {
                so.FindProperty("maxHealth").intValue = 320;
                so.FindProperty("superArmor").boolValue = true;   // a boss: hits hurt him but don't stagger him
            });
            Set(inst.GetComponent<TopDownMover>(), so => so.FindProperty("moveSpeed").floatValue = 3.0f);
            Set(inst.GetComponent<EnemyBrain>(), so =>
            {
                so.FindProperty("aggroRange").floatValue = 20f;
                so.FindProperty("attackRange").floatValue = 6f;
                so.FindProperty("cooldown").floatValue = 0.8f;
                so.FindProperty("retreatRange").floatValue = 2.5f;
                so.FindProperty("minAttackDistance").floatValue = 2f;
                so.FindProperty("laneTolerance").floatValue = 0.3f;
                so.FindProperty("corpseTime").floatValue = 3f;
            });
            Set(inst.GetComponent<MeleeAttacker>(), so =>
            {
                var a = so.FindProperty("combo").GetArrayElementAtIndex(0);
                a.FindPropertyRelative("name").stringValue = "ShyBuff Shot";
                a.FindPropertyRelative("damage").intValue = 12;
                a.FindPropertyRelative("knockback").floatValue = 6f;
                a.FindPropertyRelative("projectileSpeed").floatValue = 10.5f;
                a.FindPropertyRelative("projectileRange").floatValue = 12f;
                a.FindPropertyRelative("muzzleOffset").vector2Value = new Vector2(0.6f * Scale, 0f);
            });

            // Body-sized hurtbox, so kisses don't fly through his chest (same idea as GargoyleHurtbox).
            var hb = inst.transform.Find("Hurtbox");
            if (hb == null) { hb = new GameObject("Hurtbox").transform; hb.SetParent(inst.transform, false); }
            hb.gameObject.layer = HurtboxLayer;
            hb.localPosition = Vector3.zero;
            var cap = hb.GetComponent<CapsuleCollider2D>();
            if (cap == null) cap = hb.gameObject.AddComponent<CapsuleCollider2D>();
            cap.direction = CapsuleDirection2D.Horizontal;
            cap.isTrigger = false;
            float halfBody = S("Tank_Idle").bounds.extents.x * Scale * 0.8f;
            const float back = 1.0f, front = 0.5f;
            cap.size = new Vector2(Mathf.Max(halfBody * 2f, back + front), back + front);
            cap.offset = new Vector2(0f, (back - front) * 0.5f);

            // Landing marker for the leap (detached to the floor at runtime by LeapAttack).
            var markerT = inst.transform.Find("LeapMarker");
            if (markerT == null) { markerT = new GameObject("LeapMarker").transform; markerT.SetParent(inst.transform, false); }
            var marker = markerT.GetComponent<SpriteRenderer>();
            if (marker == null) marker = markerT.gameObject.AddComponent<SpriteRenderer>();
            marker.sprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Sprites/Placeholder/Circle.png");
            marker.color = new Color(1f, 0.15f, 0.1f, 0.4f);
            marker.enabled = false;

            var leap = inst.GetComponent<LeapAttack>();
            if (leap == null) leap = inst.AddComponent<LeapAttack>();
            Set(leap, so =>
            {
                so.FindProperty("minRange").floatValue = 3f;
                so.FindProperty("maxRange").floatValue = 8f;
                so.FindProperty("cooldown").floatValue = 5f;
                so.FindProperty("firstLeapDelay").floatValue = 2.5f;
                so.FindProperty("windup").floatValue = LW;
                so.FindProperty("airTime").floatValue = LA;
                so.FindProperty("recovery").floatValue = LR;
                so.FindProperty("height").floatValue = 2f;
                so.FindProperty("visual").objectReferenceValue = visual;
                so.FindProperty("shadow").objectReferenceValue = shadow;
                so.FindProperty("slamRadius").floatValue = 1.3f;
                so.FindProperty("damage").intValue = 18;
                so.FindProperty("knockback").floatValue = 11f;
                so.FindProperty("hitStun").floatValue = 0.45f;
                so.FindProperty("marker").objectReferenceValue = marker;
            });

            if (inst.GetComponent<ShyBuffBoss>() == null) inst.AddComponent<ShyBuffBoss>();
            return PrefabUtility.SaveAsPrefabAsset(inst, PrefabPath);
        }
        finally { Object.DestroyImmediate(inst); UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(preview); }
    }

    static void Set(Object t, System.Action<SerializedObject> edit) { var so = new SerializedObject(t); edit(so); so.ApplyModifiedPropertiesWithoutUndo(); }
}

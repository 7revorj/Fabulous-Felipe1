using System.Linq;
using Ghastly;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

// Wires the Felipe animations into Felipe.controller and puts Felipe on the Player prefab.
// Re-runnable. Run again after BuildBrawler.All if you regenerate the prefabs.
public static class HookFelipe
{
    const string ControllerPath = "Assets/Animations/Felipe/Felipe.controller";
    const string SheetPath = "Assets/Sprites/FabulousFelipe_Full.png";
    const string PlayerPath = "Assets/Prefabs/Player.prefab";

    // Controller only (leaves the Player prefab alone).
    public static string Controller()
    {
        SetupController();
        return "ok";
    }

    public static string All()
    {
        var ctrl = SetupController();
        SetupPlayer(ctrl);
        return "ok";
    }

    static AnimatorController SetupController()
    {
        var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);

        void Param(string name, AnimatorControllerParameterType type, float def = 0f)
        {
            if (ctrl.parameters.Any(p => p.name == name)) return;
            ctrl.AddParameter(new AnimatorControllerParameter { name = name, type = type, defaultFloat = def });
        }
        Param("Speed", AnimatorControllerParameterType.Float);
        Param("AttackSpeed", AnimatorControllerParameterType.Float, 1f);
        Param("Attack", AnimatorControllerParameterType.Trigger);
        Param("Hurt", AnimatorControllerParameterType.Trigger);
        Param("Celebrate", AnimatorControllerParameterType.Trigger);
        Param("Kiss", AnimatorControllerParameterType.Trigger);
        Param("Bubble", AnimatorControllerParameterType.Trigger);
        Param("Dead", AnimatorControllerParameterType.Bool);

        var sm = ctrl.layers[0].stateMachine;
        AnimatorState S(string n) => sm.states.First(s => s.state.name == n).state;
        var idle = S("Idle"); var walk = S("Walk"); var run = S("Run");
        var attack = S("Attack"); var hurt = S("Hurt"); var die = S("Die"); var celebrate = S("Celebrate");

        // Stand: hold the first idle frame for a moment before the idle loop starts.
        var stand = sm.states.Select(x => x.state).FirstOrDefault(x => x.name == "Stand")
                    ?? sm.AddState("Stand", new Vector3(250, 150, 0));
        stand.motion = StandClip();

        // Specials, timed to the attacks on the Player prefab (FelipeKiss / FelipeBubble).
        // Kiss: fingers to the lips, then blow (the hearts in the art).
        var kiss = OneShotState(sm, "Kiss", new Vector3(500, -150, 0), KissLength,
            (0f, "Idle_04"), (0.1f, "Attack_04"), (0.17f, "Attack_05"));
        // Bubble: pouting puffs (the gum swells), the pop startles him, then a grin.
        var bubble = OneShotState(sm, "Bubble", new Vector3(500, -250, 0), BubbleLength,
            (0f, "Hurt_00"), (0.08f, "Hurt_01"), (0.16f, "Hurt_00"), (0.24f, "Hurt_01"),
            (0.3f, "Hurt_02"), (0.42f, "Celebrate_05"));

        // Start clean so the script is re-runnable.
        foreach (var s in sm.states.Select(x => x.state))
            foreach (var t in s.transitions.ToArray()) s.RemoveTransition(t);
        foreach (var t in sm.anyStateTransitions.ToArray()) sm.RemoveAnyStateTransition(t);

        sm.defaultState = stand;
        attack.speedParameter = "AttackSpeed";
        attack.speedParameterActive = true;

        const float walkToRun = 4f;
        Go(stand, idle, exitTime: 1f);
        Go(stand, walk).AddCondition(AnimatorConditionMode.Greater, 0.1f, "Speed");
        Go(idle, walk).AddCondition(AnimatorConditionMode.Greater, 0.1f, "Speed");
        Go(walk, stand).AddCondition(AnimatorConditionMode.Less, 0.1f, "Speed");
        Go(walk, run).AddCondition(AnimatorConditionMode.Greater, walkToRun, "Speed");
        Go(run, walk).AddCondition(AnimatorConditionMode.Less, walkToRun, "Speed");
        Go(run, stand).AddCondition(AnimatorConditionMode.Less, 0.1f, "Speed");

        // One-shots return to Idle when finished (locomotion takes over next frame).
        Go(attack, stand, exitTime: 1f);
        Go(kiss, stand, exitTime: 1f);
        Go(bubble, stand, exitTime: 1f);
        Go(hurt, stand, exitTime: 1f);
        Go(celebrate, stand, exitTime: 2f);   // two loops
        Go(celebrate, walk).AddCondition(AnimatorConditionMode.Greater, 0.1f, "Speed");

        // Any State, highest priority first.
        var toDie = Any(sm, die, false);
        toDie.AddCondition(AnimatorConditionMode.If, 0, "Dead");
        foreach (var (state, trigger, self) in new[] { (hurt, "Hurt", true), (attack, "Attack", true), (kiss, "Kiss", true), (bubble, "Bubble", true), (celebrate, "Celebrate", false) })
        {
            var t = Any(sm, state, self);
            t.AddCondition(AnimatorConditionMode.If, 0, trigger);
            t.AddCondition(AnimatorConditionMode.IfNot, 0, "Dead");
        }

        EditorUtility.SetDirty(ctrl);
        AssetDatabase.SaveAssets();
        return ctrl;
    }

    const float StandHold = 1.5f;   // seconds on the first idle frame before the idle loop starts

    static AnimationClip StandClip()
    {
        const string path = "Assets/Animations/Felipe/Felipe_Stand.anim";
        var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
        if (clip == null) { clip = new AnimationClip(); AssetDatabase.CreateAsset(clip, path); }
        clip.frameRate = 6;
        var frame = AssetDatabase.LoadAllAssetsAtPath(SheetPath).OfType<Sprite>().First(s => s.name == "Idle_00");
        AnimationUtility.SetObjectReferenceCurve(clip, EditorCurveBinding.PPtrCurve("", typeof(SpriteRenderer), "m_Sprite"), new[]
        {
            new ObjectReferenceKeyframe { time = 0f, value = frame },
            new ObjectReferenceKeyframe { time = StandHold, value = frame },
        });
        var settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = false;
        settings.stopTime = StandHold;
        AnimationUtility.SetAnimationClipSettings(clip, settings);
        EditorUtility.SetDirty(clip);
        return clip;
    }

    public const float KissLength = 0.5f, BubbleLength = 0.6f;

    // A one-shot state (Felipe_<name>.anim) that plays at the AttackSpeed parameter, like Attack.
    static AnimatorState OneShotState(AnimatorStateMachine sm, string name, Vector3 pos, float length, params (float t, string sprite)[] frames)
    {
        var state = sm.states.Select(x => x.state).FirstOrDefault(x => x.name == name) ?? sm.AddState(name, pos);
        string path = $"Assets/Animations/Felipe/Felipe_{name}.anim";
        var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
        if (clip == null) { clip = new AnimationClip(); AssetDatabase.CreateAsset(clip, path); }
        clip.frameRate = 60;
        var sprites = AssetDatabase.LoadAllAssetsAtPath(SheetPath).OfType<Sprite>().ToDictionary(s => s.name);
        var keys = frames.Select(f => new ObjectReferenceKeyframe { time = f.t, value = sprites[f.sprite] }).ToList();
        keys.Add(new ObjectReferenceKeyframe { time = length, value = sprites[frames[^1].sprite] });
        AnimationUtility.SetObjectReferenceCurve(clip, EditorCurveBinding.PPtrCurve("", typeof(SpriteRenderer), "m_Sprite"), keys.ToArray());
        var settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = false;
        settings.stopTime = length;
        AnimationUtility.SetAnimationClipSettings(clip, settings);
        EditorUtility.SetDirty(clip);
        state.motion = clip;
        state.speedParameter = "AttackSpeed";
        state.speedParameterActive = true;
        return state;
    }

    static AnimatorStateTransition Go(AnimatorState from, AnimatorState to, float exitTime = -1f)
    {
        var t = from.AddTransition(to);
        t.hasExitTime = exitTime >= 0f;
        t.exitTime = Mathf.Max(0f, exitTime);
        t.duration = 0f;
        t.hasFixedDuration = true;
        return t;
    }

    static AnimatorStateTransition Any(AnimatorStateMachine sm, AnimatorState to, bool canSelf)
    {
        var t = sm.AddAnyStateTransition(to);
        t.hasExitTime = false;
        t.duration = 0f;
        t.canTransitionToSelf = canSelf;
        return t;
    }

    static void SetupPlayer(AnimatorController ctrl)
    {
        var root = PrefabUtility.LoadPrefabContents(PlayerPath);
        try
        {
            // Remove the placeholder body circle; keep shadow, facing marker, slash and health bar.
            var oldBody = root.transform.Find("Body");
            if (oldBody) Object.DestroyImmediate(oldBody.gameObject);
            var old = root.transform.Find("Felipe");
            if (old) Object.DestroyImmediate(old.gameObject);

            var go = new GameObject("Felipe");
            go.transform.SetParent(root.transform, false);
            go.transform.localPosition = new Vector3(0f, -0.38f, 0f);   // feet on the shadow
            go.transform.localScale = Vector3.one * 0.75f;              // ~1.5 units tall
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = AssetDatabase.LoadAllAssetsAtPath(SheetPath).OfType<Sprite>().First(s => s.name == "Idle_00");
            var anim = go.AddComponent<Animator>();
            anim.runtimeAnimatorController = ctrl;

            // Shadow under everything, facing marker on the ground just above it.
            root.transform.Find("Shadow").GetComponent<SpriteRenderer>().sortingOrder = -2;
            root.transform.Find("Shadow").localScale = new Vector3(0.9f, 0.3f, 1f);
            root.transform.Find("Facing").GetComponent<SpriteRenderer>().sortingOrder = -1;
            root.transform.Find("HealthBar").localPosition = new Vector3(0f, 1.35f, 0f);

            var flash = new SerializedObject(root.GetComponent<HitFlash>());
            flash.FindProperty("target").objectReferenceValue = sr;
            flash.FindProperty("flashColor").colorValue = new Color(1f, 0.35f, 0.35f);   // tint; white is a no-op on full-colour art
            flash.ApplyModifiedPropertiesWithoutUndo();

            var ca = root.GetComponent<CharacterAnimator>();
            if (ca == null) ca = root.AddComponent<CharacterAnimator>();
            var so = new SerializedObject(ca);
            so.FindProperty("animator").objectReferenceValue = anim;
            so.FindProperty("sprite").objectReferenceValue = sr;
            so.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(root, PlayerPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }
}

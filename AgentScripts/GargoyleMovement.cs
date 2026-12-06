using Ghastly;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

// Calms the gargoyles' chase: eased steering, heavier acceleration, faces the player and turns deliberately, commits to a
// side, smoothed animator speed, and hysteresis on the idle/walk/run thresholds so the clips stop restarting.
// Settings go on the base gargoyle (the boss inherits them). Re-runnable: GargoyleMovement.All()
public static class GargoyleMovement
{
    const string GargoylePath = "Assets/Prefabs/Gargoyle/Gargoyle.prefab";
    const string ControllerPath = "Assets/Animations/Gargoyle/Gargoyle.controller";

    static void Set(Object o, System.Action<SerializedObject> f)
    {
        var so = new SerializedObject(o); f(so); so.ApplyModifiedPropertiesWithoutUndo();
    }

    public static string Prefab()
    {
        var root = PrefabUtility.LoadPrefabContents(GargoylePath);
        try
        {
            Set(root.GetComponent<EnemyBrain>(), so =>
            {
                so.FindProperty("steerSmoothing").floatValue = 0.2f;
                so.FindProperty("faceTarget").boolValue = true;
                so.FindProperty("turnDeadzone").floatValue = 0.5f;
                so.FindProperty("turnDelay").floatValue = 0.45f;
                so.FindProperty("sideCommit").floatValue = 1.2f;
            });
            Set(root.GetComponent<TopDownMover>(), so => so.FindProperty("acceleration").floatValue = 20f);
            Set(root.GetComponent<CharacterAnimator>(), so => so.FindProperty("speedSmoothing").floatValue = 0.12f);
            PrefabUtility.SaveAsPrefabAsset(root, GargoylePath);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
        return "prefab tuned";
    }

    // Different thresholds for speeding up and slowing down, so a speed hovering near a line doesn't flip clips back and forth.
    public static string Controller()
    {
        var ac = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        int n = 0;
        foreach (var cs in ac.layers[0].stateMachine.states)
            foreach (var t in cs.state.transitions)
            {
                var conds = t.conditions;
                for (int i = 0; i < conds.Length; i++)
                {
                    if (conds[i].parameter != "Speed") continue;
                    string from = cs.state.name, to = t.destinationState ? t.destinationState.name : "";
                    float th = conds[i].threshold;
                    if (to == "Walk" && conds[i].mode == AnimatorConditionMode.Greater) th = 0.35f;          // start walking
                    else if (to == "Idle" && conds[i].mode == AnimatorConditionMode.Less) th = 0.12f;        // stop
                    else if (from == "Walk" && to == "Run") th = 2.6f;                                       // break into a run
                    else if (from == "Run" && to == "Walk") th = 1.8f;                                       // drop back to a walk
                    if (th != conds[i].threshold) { conds[i].threshold = th; n++; }
                }
                t.conditions = conds;
            }
        EditorUtility.SetDirty(ac);
        AssetDatabase.SaveAssets();
        return $"controller: {n} thresholds changed";
    }

    public static string All() => Prefab() + " | " + Controller();
}

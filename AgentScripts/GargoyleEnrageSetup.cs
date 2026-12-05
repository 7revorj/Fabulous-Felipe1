using Ghastly;
using UnityEditor;
using UnityEngine;

// Adds the enrage phase (GargoyleEnrage) and the fire breath (FireBreath) to the boss gargoyle prefab and wires them.
// Re-runnable: GargoyleEnrageSetup.All()
public static class GargoyleEnrageSetup
{
    const string BossPath = "Assets/Prefabs/Gargoyle/GargoyleBoss.prefab";
    const string UnlitGuid = "9dfc825aed78fcd4ba02077103263b40";   // the scene's unlit sprite material

    static void Set(Object o, System.Action<SerializedObject> f)
    {
        var so = new SerializedObject(o); f(so); so.ApplyModifiedPropertiesWithoutUndo();
    }

    public static string All()
    {
        var unlit = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(UnlitGuid));
        var root = PrefabUtility.LoadPrefabContents(BossPath);
        try
        {
            var visual = root.transform.Find("Visual");
            var body = visual.Find("Sprite").GetComponent<SpriteRenderer>();

            var breath = root.GetComponent<FireBreath>() ?? root.AddComponent<FireBreath>();
            Set(breath, so =>
            {
                so.FindProperty("unlit").objectReferenceValue = unlit;
                so.FindProperty("visual").objectReferenceValue = visual;
                so.FindProperty("unlocked").boolValue = false;
            });
            var rage = root.GetComponent<GargoyleEnrage>() ?? root.AddComponent<GargoyleEnrage>();
            Set(rage, so =>
            {
                so.FindProperty("body").objectReferenceValue = body;
                so.FindProperty("visual").objectReferenceValue = visual;
                so.FindProperty("unlit").objectReferenceValue = unlit;
            });
            PrefabUtility.SaveAsPrefabAsset(root, BossPath);
            return $"wired: visual={visual.name}, body={body.name}, unlit={(unlit ? unlit.name : "MISSING")}";
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }
}

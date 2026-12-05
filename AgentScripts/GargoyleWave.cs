using System.Linq;
using Ghastly;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Fills Brawler.unity's WaveManager spawn table: the five Os Caras from wave 1.
// The Gargoyle is not a wave enemy: it is the final boss (see GargoyleStatue.cs / BossIntro).
// Saves the scene only if it had no unsaved changes beforehand.
public static class GargoyleWave
{
    const string ScenePath = "Assets/Scenes/Brawler.unity";

    public static string Apply()
    {
        var scene = SceneManager.GetSceneByPath(ScenePath);
        bool opened = false;
        if (!scene.IsValid() || !scene.isLoaded) { scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive); opened = true; }
        bool wasDirty = scene.isDirty;

        var wm = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<WaveManager>(true)).First();
        var so = new SerializedObject(wm);
        var table = so.FindProperty("spawnTable");
        var entries = new (string path, int first, float weight)[]
        {
            ("Assets/Prefabs/OsCaras/Caras_Big.prefab", 1, 1f),
            ("Assets/Prefabs/OsCaras/Caras_Cap.prefab", 1, 1f),
            ("Assets/Prefabs/OsCaras/Caras_Tank.prefab", 1, 1f),
            ("Assets/Prefabs/OsCaras/Caras_Afro.prefab", 1, 1f),
            ("Assets/Prefabs/OsCaras/Caras_Track.prefab", 1, 1f),
        };
        table.arraySize = entries.Length;
        for (int i = 0; i < entries.Length; i++)
        {
            var e = table.GetArrayElementAtIndex(i);
            e.FindPropertyRelative("prefab").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>(entries[i].path);
            e.FindPropertyRelative("firstWave").intValue = entries[i].first;
            e.FindPropertyRelative("weight").floatValue = entries[i].weight;
        }
        so.ApplyModifiedProperties();

        string saved;
        if (!wasDirty) { EditorSceneManager.SaveScene(scene); saved = "saved"; }
        else saved = "NOT saved (scene already had unsaved changes)";
        if (opened) EditorSceneManager.CloseScene(scene, true);
        return $"spawn table set: {entries.Length} entries; scene {saved}";
    }
}

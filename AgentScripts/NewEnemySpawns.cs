using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Puts the new regular enemies (Bouncer, Raver, Cultist, Ghost; see NewEnemies.cs) into the saved Basement, Dungeon and Manor
// scenes without rebuilding them: only the named encounters' spawn lists are replaced, everything else in the scene is
// left as it is. The lists match the fights tables in BasementStage / DungeonStage / ManorStage, so a later rebuild from
// those scripts gives the same spawns. Caras_Tank (ShyBuff) and the gargoyle stay out of regular spawns. Re-runnable:
//   NewEnemySpawns.All()
public static class NewEnemySpawns
{
    const float FeetToRoot = 0.38f;   // as in the stage scripts

    static (string p, float x, float y, int wave) S(string p, float x, float y, int wave) => (p, x, y, wave);
    const string Cap = "OsCaras/Caras_Cap", Afro = "OsCaras/Caras_Afro", Big = "OsCaras/Caras_Big", Track = "OsCaras/Caras_Track",
        Bouncer = "OsCaras/Bouncer", Raver = "OsCaras/Raver", Cultist = "OsCaras/Cultist",
        Ghost = "OsCaras/Ghost";

    public static string All()
    {
        var r = new System.Collections.Generic.List<string>
        {
            Patch("Assets/Scenes/Basement.unity", "Ghastly.BasementLevel", new()
            {
                ["Dance Floor"] = new[]
                {
                    S(Cap, 32f, -1.2f, 0), S(Afro, 33f, -4.0f, 0), S(Track, 27f, 0.7f, 0),
                    S(Raver, 35.2f, -3.2f, 0),
                    S(Bouncer, 34f, -2.6f, 1), S(Cap, 18.5f, -3.6f, 1), S(Afro, 31f, -4.6f, 1), S(Track, 24f, 0.8f, 1),
                    S(Raver, 16.8f, -1.0f, 1), S(Big, 33f, 0.2f, 1),
                },
                ["Back Corridor"] = new[]
                {
                    S(Cap, 57f, -2.0f, 0), S(Track, 59f, -4.2f, 0), S(Bouncer, 55f, 0.5f, 0),
                    S(Raver, 63.2f, -2.8f, 0),
                    S(Big, 58f, -1.5f, 1), S(Bouncer, 46f, -4.4f, 1), S(Track, 57f, -3.6f, 1), S(Cap, 52f, -0.6f, 1),
                    S(Raver, 44.8f, -1.2f, 1), S(Raver, 63.2f, -4.4f, 1), S(Afro, 60f, 0.3f, 1),
                },
            }),
            Patch("Assets/Scenes/Dungeon.unity", "Ghastly.DungeonLevel", new()
            {
                ["Ossuary"] = new[]
                {
                    S(Cap, 36.5f, -1.0f, 0), S(Afro, 35f, -4.2f, 0),
                    S(Ghost, 33.5f, 0.3f, 0),
                    S(Big, 37f, 0.6f, 1), S(Track, 23f, -3.6f, 1), S(Cap, 36.5f, -3.0f, 1),
                    S(Cultist, 38.5f, -2.0f, 1),
                },
                ["Flooded Nave"] = new[]
                {
                    S(Cap, 55f, -2.0f, 0), S(Track, 57f, -4.2f, 0), S(Afro, 52f, -0.4f, 0),
                    S(Cultist, 58.5f, -2.6f, 0),
                    S(Cap, 56.5f, -1.4f, 1), S(Big, 44.5f, -4.4f, 1), S(Track, 56f, -3.8f, 1),
                    S(Cultist, 42f, -1.0f, 1),
                    S(Ghost, 48f, -2.8f, 1),
                },
            }),
            Patch("Assets/Scenes/Manor.unity", "Ghastly.ManorLevel", new()
            {
                ["Grand Hall"] = new[]
                {
                    S(Cap, 30f, -1.5f, 0), S(Afro, 32f, -4f, 0), S(Track, 25f, 0.3f, 0),
                    S(Big, 33f, -2.6f, 1), S(Cap, 20f, -4.2f, 1), S(Afro, 28f, 0.2f, 1),
                    S(Ghost, 34.5f, -0.8f, 1),
                },
                ["Gallery"] = new[]
                {
                    S(Track, 50f, -1f, 0), S(Cap, 52f, -3.8f, 0), S(Afro, 46f, -4.6f, 0),
                    S(Cultist, 53f, -2.8f, 0),
                    S(Big, 51f, -2f, 1), S(Track, 41f, -4.8f, 1), S(Cap, 48f, 0f, 1),
                    S(Ghost, 44f, -1.8f, 1),
                },
                ["Chapel"] = new[]
                {
                    S(Big, 66f, -1.5f, 0), S(Afro, 68f, -4f, 0), S(Cap, 60f, -3.6f, 0),
                    S(Cultist, 70.5f, -1.2f, 0),
                    S(Track, 70f, -2.5f, 1), S(Big, 63f, -4.6f, 1), S(Cap, 58f, -0.6f, 1), S(Afro, 66f, 0.1f, 1),
                    S(Cultist, 56f, -3.8f, 1),
                    S(Ghost, 62f, -0.8f, 1),
                },
            }),
        };
        return string.Join(" | ", r);
    }

    static string Patch(string scenePath, string levelType,
        System.Collections.Generic.Dictionary<string, (string p, float x, float y, int wave)[]> lists)
    {
        var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Additive);
        try
        {
            var type = System.Type.GetType(levelType + ", Assembly-CSharp");
            var level = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren(type, true)).FirstOrDefault();
            if (!level) throw new System.Exception($"{scenePath}: no {levelType}");
            var so = new SerializedObject(level);
            var enc = so.FindProperty("encounters");
            int done = 0;
            for (int i = 0; i < enc.arraySize; i++)
            {
                var e = enc.GetArrayElementAtIndex(i);
                string name = e.FindPropertyRelative("name").stringValue;
                if (!lists.TryGetValue(name, out var spawns)) continue;
                var sp = e.FindPropertyRelative("spawns");
                sp.arraySize = spawns.Length;
                for (int j = 0; j < spawns.Length; j++)
                {
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Prefabs/{spawns[j].p}.prefab");
                    if (!prefab) throw new System.Exception($"missing Assets/Prefabs/{spawns[j].p}.prefab");
                    var s = sp.GetArrayElementAtIndex(j);
                    s.FindPropertyRelative("prefab").objectReferenceValue = prefab;
                    s.FindPropertyRelative("position").vector2Value = new Vector2(spawns[j].x, spawns[j].y + FeetToRoot);
                    s.FindPropertyRelative("wave").intValue = spawns[j].wave;
                    var boss = s.FindPropertyRelative("boss");
                    if (boss != null) boss.boolValue = false;
                }
                done++;
            }
            if (done != lists.Count) throw new System.Exception($"{scenePath}: matched {done} of {lists.Count} encounters");
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.SaveScene(scene);
            return $"{System.IO.Path.GetFileNameWithoutExtension(scenePath)}: {done} encounters";
        }
        finally { EditorSceneManager.CloseScene(scene, true); }
    }
}

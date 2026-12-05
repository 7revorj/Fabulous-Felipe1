using Ghastly;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Builds a Bullet prefab and turns the Tank and Track caras into shooters. Run after CarasEnemies.All
// (attack timing lives in CarasEnemies' roster so it stays in sync with the attack clips). Re-runnable.
public static class CarasGuns
{
    const string BulletPath = "Assets/Prefabs/OsCaras/Bullet.prefab";

    public static string All()
    {
        var bullet = BuildBullet();
        foreach (var who in new[] { "Tank", "Track" }) MakeShooter($"Assets/Prefabs/OsCaras/Caras_{who}.prefab", bullet);
        return "ok";
    }

    static Projectile BuildBullet()
    {
        var circle = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Sprites/Placeholder/Circle.png");
        var square = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Sprites/Placeholder/Square.png");

        var root = new GameObject("Bullet");
        root.AddComponent<SortingGroup>();
        root.AddComponent<YSort>();
        Add(root.transform, "Shadow", circle, new Color(0, 0, 0, 0.35f), Vector3.zero, new Vector3(0.2f, 0.08f, 1), -1);

        // Drawn at gun height above its ground position; collision happens on the ground plane.
        var visual = new GameObject("Visual").transform;
        visual.SetParent(root.transform, false);
        visual.localPosition = new Vector3(0, 0.5f, 0);
        Add(visual, "Glow", circle, new Color(1f, 0.6f, 0.15f, 0.45f), Vector3.zero, new Vector3(0.36f, 0.2f, 1), 0);
        Add(visual, "Core", square, new Color(1f, 0.95f, 0.6f), Vector3.zero, new Vector3(0.26f, 0.07f, 1), 1);

        var p = root.AddComponent<Projectile>();
        var so = new SerializedObject(p);
        so.FindProperty("visual").objectReferenceValue = visual;
        so.FindProperty("radius").floatValue = 0.12f;
        so.ApplyModifiedPropertiesWithoutUndo();

        var prefab = PrefabUtility.SaveAsPrefabAsset(root, BulletPath);
        Object.DestroyImmediate(root);
        return prefab.GetComponent<Projectile>();
    }

    static void Add(Transform parent, string name, Sprite s, Color c, Vector3 pos, Vector3 scale, int order)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localScale = scale;
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = s; sr.color = c; sr.sortingOrder = order;
    }

    static void MakeShooter(string path, Projectile bullet)
    {
        var root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            var so = new SerializedObject(root.GetComponent<MeleeAttacker>());
            var a = so.FindProperty("combo").GetArrayElementAtIndex(0);
            a.FindPropertyRelative("projectile").objectReferenceValue = bullet;
            a.FindPropertyRelative("projectileSpeed").floatValue = 9f;      // dodgeable: dash through it or sidestep
            a.FindPropertyRelative("projectileRange").floatValue = 10f;
            a.FindPropertyRelative("muzzleOffset").vector2Value = new Vector2(0.6f, 0f);
            a.FindPropertyRelative("damage").intValue = 10;
            a.FindPropertyRelative("knockback").floatValue = 5f;
            so.ApplyModifiedPropertiesWithoutUndo();

            so = new SerializedObject(root.GetComponent<EnemyBrain>());
            so.FindProperty("attackRange").floatValue = 5.5f;   // start shooting from here
            so.FindProperty("retreatRange").floatValue = 3f;    // back off between shots if rushed
            // Line up level with the target and fire straight left/right, matching the side-on gun pose.
            so.FindProperty("horizontalAttacks").boolValue = true;
            so.FindProperty("laneTolerance").floatValue = 0.25f;
            so.FindProperty("minAttackDistance").floatValue = 2f; // don't shoot point-blank; step back to range first
            so.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(root, path);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }
}

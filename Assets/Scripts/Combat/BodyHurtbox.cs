using System.Collections.Generic;
using UnityEngine;

namespace Ghastly
{
    /// <summary>
    /// Gives a character a hurtbox that matches its body, built when it wakes (EnemyBrain calls Ensure).
    /// Projectiles fly on the ground plane but are drawn raised (the kiss's heart floats 0.6 above its ground point),
    /// so a kiss that visibly crossed an enemy's shins had its ground point in front of his feet, outside the small
    /// movement circle at his root, and went straight through his legs. The hurtbox is a capsule on the ground plane
    /// reaching far enough in front of the feet line to catch a heart at ankle height and far enough behind to cover
    /// the torso, as wide as the stance. Sized from the body sprite's outline, so scaled enemies get a bigger one.
    /// It sits on the "Hurtbox" layer, which collides with nothing: only hit queries (casts and overlaps) see it.
    /// A character that already has a "Hurtbox" child (the gargoyles, built by AgentScripts/GargoyleHurtbox.cs) keeps it.
    /// </summary>
    public static class BodyHurtbox
    {
        const string Name = "Hurtbox";
        const float ProjectileLift = 0.6f;   // Kiss.prefab: its Heart sits this high above the ground point
        const float AnkleHeight = 0.08f;     // a heart this far up the legs counts as touching them
        const float TorsoShare = 0.72f;      // a heart up to this share of the height (the chest, not the hair) too
        const float WidthShare = 0.7f;       // share of the outline's width that is body rather than arm swing

        static readonly List<Vector2> points = new();

        public static void Ensure(GameObject root)
        {
            if (root.transform.Find(Name)) return;
            int layer = LayerMask.NameToLayer(Name);
            if (layer < 0) return;
            var visual = root.transform.Find("Visual");
            var sr = (visual ? visual : root.transform).GetComponentInChildren<SpriteRenderer>(true);
            if (!sr || !sr.sprite) return;

            // The body's outline in its sprite's units, then in the root's (the visual may be offset and scaled).
            var s = sr.sprite;
            Vector2 min = new(float.MaxValue, float.MaxValue), max = new(float.MinValue, float.MinValue);
            int shapes = s.GetPhysicsShapeCount();
            for (int i = 0; i < shapes; i++)
            {
                points.Clear();
                s.GetPhysicsShape(i, points);
                foreach (var p in points) { min = Vector2.Min(min, p); max = Vector2.Max(max, p); }
            }
            if (shapes == 0) { min = s.bounds.min; max = s.bounds.max; }
            Vector3 lo = root.transform.InverseTransformPoint(sr.transform.TransformPoint(min));
            Vector3 hi = root.transform.InverseTransformPoint(sr.transform.TransformPoint(max));
            float feet = Mathf.Min(lo.y, hi.y), height = Mathf.Abs(hi.y - lo.y), width = Mathf.Abs(hi.x - lo.x);

            // Ground-plane span: a heart at ankle height has its ground point (lift - ankle) in front of the feet line,
            // one at chest height (torso - lift) behind it. Never less than the old circle behind the root.
            float front = feet - (ProjectileLift - AnkleHeight);
            float back = Mathf.Max(feet + height * TorsoShare - ProjectileLift, 0.4f);
            float half = Mathf.Max(width * WidthShare * 0.5f, 0.3f);

            var go = new GameObject(Name) { layer = layer };
            go.transform.SetParent(root.transform, false);
            var cap = go.AddComponent<CapsuleCollider2D>();
            cap.isTrigger = false;   // hit queries skip triggers
            var size = new Vector2(half * 2f, back - front);
            cap.direction = size.x >= size.y ? CapsuleDirection2D.Horizontal : CapsuleDirection2D.Vertical;
            cap.size = size;
            cap.offset = new Vector2(0f, (front + back) * 0.5f);
        }
    }
}

using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Ghastly
{
    /// <summary>
    /// Brings an enemy into a fight the beat-'em-up way: it appears just past the nearer edge of the screen, level with
    /// its spawn point, and walks in on its own legs to that point before it starts fighting.
    /// While it walks in its brain is paused, it can't be hurt, and its solid colliders are off, so it can't get caught
    /// on the arena's walls or gates off-screen. Once it arrives, all of that is switched back on.
    /// </summary>
    public static class EnemyEntrance
    {
        /// <summary>How far past the screen edge an enemy starts.</summary>
        const float Margin = 1.2f;
        /// <summary>Entrances are a little brisker than the enemy's normal walk.</summary>
        const float Hurry = 1.25f;
        /// <summary>Give up walking after this long and just start fighting from wherever it got to.</summary>
        const float MaxTime = 6f;

        /// <summary>The point just off-screen (on the side nearer <paramref name="target"/>), in the target's lane.</summary>
        public static Vector2 OffScreen(Vector2 target)
        {
            var cam = Camera.main;
            if (!cam || !cam.orthographic) return target;
            float halfW = cam.orthographicSize * cam.aspect;
            float cx = cam.transform.position.x;
            float side = target.x >= cx ? 1f : -1f;
            return new Vector2(cx + side * (halfW + Margin), target.y);
        }

        /// <summary>Creates <paramref name="prefab"/> off-screen and starts it walking to <paramref name="target"/>.
        /// <paramref name="host"/> runs the walk; yield the returned coroutine to wait for the enemy to arrive.</summary>
        public static GameObject Spawn(MonoBehaviour host, GameObject prefab, Vector2 target, out Coroutine walk)
        {
            var go = Object.Instantiate(prefab, OffScreen(target), Quaternion.identity);
            walk = host.StartCoroutine(WalkIn(go, target));
            return go;
        }

        /// <summary>Walks an already-spawned enemy to <paramref name="target"/>, then lets it fight.</summary>
        public static IEnumerator WalkIn(GameObject enemy, Vector2 target)
        {
            if (!enemy) yield break;
            var brain = enemy.GetComponent<EnemyBrain>();
            var mover = enemy.GetComponent<TopDownMover>();
            var health = enemy.GetComponent<Health>();
            if (!mover) yield break;

            var solid = new List<Collider2D>();
            foreach (var c in enemy.GetComponentsInChildren<Collider2D>())
                if (c.enabled && !c.isTrigger) { c.enabled = false; solid.Add(c); }
            var evades = enemy.GetComponents<Evade>();   // no dodging out of the way before it's even in the room
            foreach (var e in evades) e.enabled = false;
            if (brain) brain.Paused = true;
            if (health) health.Immune = true;
            float speed = mover.SpeedMultiplier;
            mover.SpeedMultiplier = speed * Hurry;

            // The paused brain stops the mover in its Update; this runs after Update every frame, so the walk wins.
            for (float t = 0f; t < MaxTime && enemy && !(health && health.IsDead); t += Time.deltaTime)
            {
                Vector2 to = target - (Vector2)enemy.transform.position;
                if (to.magnitude < 0.12f) break;
                mover.Move(Vector2.ClampMagnitude(to / 0.4f, 1f));   // eases off over the last few steps
                yield return null;
            }
            if (!enemy) yield break;

            mover.Stop();
            mover.SpeedMultiplier = speed;
            foreach (var c in solid) if (c) c.enabled = true;
            if (health) health.Immune = false;
            foreach (var e in evades) if (e) e.enabled = true;
            if (brain) brain.Paused = false;
        }
    }
}

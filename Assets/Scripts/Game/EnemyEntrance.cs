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
    /// Ghosts (anything with <see cref="GhostPhase"/>) don't walk: they rise out of a puff of dark smoke on the spot,
    /// the way everyone used to appear.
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

        /// <summary>Smoke before it appears, and how long after the puff it shows.</summary>
        const float EmergeDelay = 0.35f;
        static Sprite puff;

        /// <summary>True for enemies that appear on the spot out of smoke instead of walking in (ghosts).</summary>
        public static bool InPlace(GameObject prefab) => prefab && prefab.GetComponent<GhostPhase>();

        /// <summary>Where <paramref name="prefab"/> should be created for an entrance to <paramref name="target"/>.</summary>
        public static Vector2 StartPoint(GameObject prefab, Vector2 target) => InPlace(prefab) ? target : OffScreen(target);

        /// <summary>Runs the entrance that suits <paramref name="enemy"/>: rising out of smoke, or walking in.</summary>
        public static IEnumerator Enter(GameObject enemy, Vector2 target) =>
            enemy && enemy.GetComponent<GhostPhase>() ? Emerge(enemy) : WalkIn(enemy, target);

        /// <summary>Creates <paramref name="prefab"/> for its entrance (off-screen, or on the spot for a ghost) and starts
        /// it. <paramref name="host"/> runs the entrance; yield the returned coroutine to wait for the enemy to arrive.</summary>
        public static GameObject Spawn(MonoBehaviour host, GameObject prefab, Vector2 target, out Coroutine walk)
        {
            var go = Object.Instantiate(prefab, StartPoint(prefab, target), Quaternion.identity);
            walk = host.StartCoroutine(Enter(go, target));
            return go;
        }

        /// <summary>A puff of dark smoke where the enemy stands; it shows a moment later, then fights.
        /// Until then it's hidden, paused, can't be hurt and has no solid colliders.</summary>
        public static IEnumerator Emerge(GameObject enemy)
        {
            if (!enemy) yield break;
            var brain = enemy.GetComponent<EnemyBrain>();
            var health = enemy.GetComponent<Health>();
            var hidden = new List<Renderer>();
            foreach (var r in enemy.GetComponentsInChildren<Renderer>())
                if (r.enabled) { r.enabled = false; hidden.Add(r); }
            var solid = new List<Collider2D>();
            foreach (var c in enemy.GetComponentsInChildren<Collider2D>())
                if (c.enabled && !c.isTrigger) { c.enabled = false; solid.Add(c); }
            if (brain) brain.Paused = true;
            if (health) health.Immune = true;

            Smoke(enemy.transform.position);
            yield return new WaitForSeconds(EmergeDelay);
            if (!enemy) yield break;

            foreach (var r in hidden) if (r) r.enabled = true;
            foreach (var c in solid) if (c) c.enabled = true;
            if (health) health.Immune = false;
            if (brain) brain.Paused = false;
        }

        /// <summary>The old entrance's smoke: nine dark puffs that swell and fade, with a low whisper.</summary>
        public static void Smoke(Vector2 at)
        {
            Sfx.Play("eyes", 0.35f, 0.7f, 0.1f);
            if (!puff) puff = MakePuff();
            for (int i = 0; i < 9; i++)
            {
                var go = new GameObject("Smoke");
                go.transform.position = at + new Vector2(Random.Range(-0.6f, 0.6f), Random.Range(-0.3f, 0.6f));
                go.transform.localScale = Vector3.one * Random.Range(0.35f, 0.7f);
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = puff;
                sr.color = new Color(0.16f, 0.06f, 0.12f, 0.75f);
                sr.sortingOrder = 3000;
                go.AddComponent<FadeOut>();   // after the colour: it fades from whatever it starts with
            }
        }

        // A plain disc, one world unit across (the Placeholder/Circle sprite the levels used to be handed).
        static Sprite MakePuff()
        {
            const int n = 32;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            float c = (n - 1) * 0.5f;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(255 * Mathf.Clamp01(c + 0.5f - d)));
                }
            tex.SetPixels32(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), n);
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

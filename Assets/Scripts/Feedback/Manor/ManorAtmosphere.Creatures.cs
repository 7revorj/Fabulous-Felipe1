using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Ghastly
{
    // Bats and mirrors. Bats are a small pool of SpriteRenderers with a procedural two-frame flap; flocks burst from
    // a dark roost high on the wall (now and then, and often after a thunderclap) and flutter across the top of the
    // screen. Mirrors get a veil sprite in front of their glass that shows only smoke: no reflections in this house.
    public partial class ManorAtmosphere
    {
        const int MaxBats = 28;

        sealed class Bat
        {
            public SpriteRenderer sr;
            public Vector2 p, v;
            public float speed, cruise, rate, phase, life, scale;
            public bool on;
        }
        readonly List<Bat> bats = new();
        Material batMat;
        Sprite[] batFrames;
        float nextBats;

        sealed class Mirror { public SpriteRenderer glass, veil; }
        readonly List<Mirror> mirrors = new();
        Material mirrorMat;

        void BuildBats()
        {
            batFrames = ManorFxKit.Bat();
            batMat = Own(ManorFxKit.Mat(glowShader, "Manor Bats", batFrames[0].texture, false));
        }

        Bat FreeBat()
        {
            foreach (var b in bats) if (!b.on) return b;
            if (bats.Count >= MaxBats) return null;
            var go = new GameObject("Bat");
            go.transform.SetParent(transform, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = batFrames[0];
            ManorFxKit.Setup(sr, batMat, batOrder);
            var bat = new Bat { sr = sr };
            sr.enabled = false;
            bats.Add(bat);
            return bat;
        }

        void SpawnBats(Vector2 from, int count)
        {
            Rect view = View(0f);
            float dir = from.x <= view.center.x ? 1f : -1f;
            for (int i = 0; i < count; i++)
            {
                var b = FreeBat();
                if (b == null) return;
                b.on = true;
                b.p = from + Random.insideUnitCircle * 0.3f;
                b.speed = dir * Random.Range(4.2f, 6.8f);
                b.v = new Vector2(b.speed * Random.Range(0.3f, 0.6f), Random.Range(-1.6f, 0.6f));   // tumble out of the roost
                b.cruise = Mathf.Min(view.yMax, level.yMax + 0.5f) - Random.Range(0.4f, 2.4f);
                b.rate = Random.Range(9f, 14f);
                b.phase = Random.value * 10f;
                b.life = -i * Random.Range(0.04f, 0.12f);   // they pour out one after another
                b.scale = Random.Range(0.8f, 1.15f);
                b.sr.enabled = false;
                b.sr.transform.localScale = Vector3.one * b.scale;
            }
        }

        /// <summary>A flock from the nearest dark roost on screen (or just off it), else from a top corner of the view.</summary>
        void RoostBurst(int count)
        {
            Rect view = View(0f), near = View(4f);
            Vector2? best = null; float bestD = float.MaxValue;
            foreach (var r in batRoosts)
            {
                if (!near.Contains(r)) continue;
                float d = Mathf.Abs(r.x - view.center.x) + Random.Range(0f, 4f);   // some variety between roosts
                if (d < bestD) { bestD = d; best = r; }
            }
            Vector2 from = best ?? new Vector2(Random.value < 0.5f ? view.xMin - 0.5f : view.xMax + 0.5f, Mathf.Min(view.yMax, level.yMax) - 0.6f);
            SpawnBats(from, count);
        }

        void UpdateBats()
        {
            if (now >= nextBats)
            {
                nextBats = now + Random.Range(batInterval.x, batInterval.y);
                if (calm01 < 0.5f) RoostBurst(Random.Range(3, 7));
            }
            Rect kill = View(3f);
            foreach (var b in bats)
            {
                if (!b.on) continue;
                b.life += dt;
                if (b.life < 0f) continue;
                b.sr.enabled = true;
                b.v.x = Mathf.MoveTowards(b.v.x, b.speed, 7f * dt);
                float bob = Mathf.Sin(now * b.rate * 0.45f + b.phase) * 1.3f;
                b.v.y = Mathf.Lerp(b.v.y, (b.cruise - b.p.y) * 1.6f + bob, 3.5f * dt);
                b.p += b.v * dt;
                b.sr.transform.position = b.p;
                b.sr.sprite = batFrames[(int)(now * b.rate + b.phase) & 1];
                bool gone = (b.speed > 0f && b.p.x > kill.xMax) || (b.speed < 0f && b.p.x < kill.xMin) || b.life > 14f;
                if (gone) { b.on = false; b.sr.enabled = false; }
            }
        }

        // ---------------------------------------------------------------- mirrors

        void AddMirror(SpriteRenderer glass)
        {
            if (!glass) return;
            foreach (var m in mirrors) if (m.glass == glass) return;
            if (!mirrorMat)
            {
                mirrorMat = Own(new Material(mirrorShader) { name = "Manor Mirror (runtime)" });
            }
            var go = new GameObject("Mirror Veil");
            go.transform.SetParent(glass.transform, false);
            var veil = go.AddComponent<SpriteRenderer>();
            ManorFxKit.Setup(veil, mirrorMat, glass.sortingOrder + 1);
            mirrors.Add(new Mirror { glass = glass, veil = veil });
            SyncMirror(mirrors[^1]);
        }

        static void SyncMirror(Mirror m)
        {
            var g = m.glass; var v = m.veil;
            if (v.sprite != g.sprite) v.sprite = g.sprite;
            v.drawMode = g.drawMode;
            if (g.drawMode != SpriteDrawMode.Simple) v.size = g.size;
            v.flipX = g.flipX; v.flipY = g.flipY;
            v.sortingLayerID = g.sortingLayerID;
            v.sortingOrder = g.sortingOrder + 1;
            v.enabled = g.enabled && g.gameObject.activeInHierarchy;
        }

        void UpdateMirrors()
        {
            for (int i = mirrors.Count - 1; i >= 0; i--)
            {
                if (!mirrors[i].glass || !mirrors[i].veil) { mirrors.RemoveAt(i); continue; }
                SyncMirror(mirrors[i]);
            }
            Shader.SetGlobalFloat(FlickerId, 1f);   // the mirrors never react to the lightning
        }
    }
}

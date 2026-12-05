using System.Collections.Generic;
using UnityEngine;

namespace Ghastly
{
    /// <summary>
    /// Pooled pixel-art fire: flames that burn white-hot to yellow, orange, red and then curl away as smoke, plus
    /// embers. Sprites are generated once at runtime (chunky, point-filtered blobs). Shared by the gargoyle's fire
    /// breath and his enraged aura.
    /// </summary>
    public class FireFx : MonoBehaviour
    {
        public enum Kind { Flame, Ember, Smoke }

        static FireFx pool;
        static Sprite[] blobs;
        static Sprite ember;
        static Material unlitMat;

        readonly Stack<Particle> free = new();
        readonly List<Particle> live = new();

        class Particle
        {
            public SpriteRenderer r;
            public Kind kind;
            public Vector2 vel;
            public float age, life, size0, size1, spin, drag, rise;
        }

        // Fire gradient over a flame's life.
        static readonly Color[] Heat =
        {
            new(1f, 0.98f, 0.82f), new(1f, 0.86f, 0.3f), new(1f, 0.55f, 0.1f), new(0.92f, 0.22f, 0.05f), new(0.45f, 0.08f, 0.05f),
        };

        /// <summary>The unlit sprite material, so flames glow regardless of the scene's lighting. Set once by whoever spawns fire.</summary>
        public static void UseMaterial(Material m) { if (m) unlitMat = m; }

        static FireFx Pool
        {
            get
            {
                if (pool) return pool;
                pool = new GameObject("FireFx").AddComponent<FireFx>();
                if (blobs == null) MakeSprites();
                return pool;
            }
        }

        static void MakeSprites()
        {
            // Four ragged blobs, 14px, hard edged with a little dither so they read as pixel art.
            var rng = new System.Random(7);
            blobs = new Sprite[4];
            for (int k = 0; k < blobs.Length; k++)
            {
                const int N = 14;
                var tex = new Texture2D(N, N, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                var px = new Color32[N * N];
                float ox = (float)rng.NextDouble() * 10f, oy = (float)rng.NextDouble() * 10f;
                for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float dx = (x + 0.5f - N * 0.5f) / (N * 0.5f), dy = (y + 0.5f - N * 0.5f) / (N * 0.5f);
                    float d = Mathf.Sqrt(dx * dx + dy * dy) + (Mathf.PerlinNoise(ox + x * 0.35f, oy + y * 0.35f) - 0.5f) * 0.55f;
                    byte a = d < 0.62f ? (byte)255 : d < 0.8f && ((x + y) & 1) == 0 ? (byte)255 : (byte)0;
                    byte v = d < 0.35f ? (byte)255 : (byte)225;   // a hotter core
                    px[y * N + x] = new Color32(v, v, v, a);
                }
                tex.SetPixels32(px); tex.Apply();
                blobs[k] = Sprite.Create(tex, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f), 48f);
            }
            var et = new Texture2D(2, 2, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            et.SetPixels32(new[] { new Color32(255, 255, 255, 255), new Color32(255, 255, 255, 255), new Color32(255, 255, 255, 255), new Color32(255, 255, 255, 255) });
            et.Apply();
            ember = Sprite.Create(et, new Rect(0, 0, 2, 2), new Vector2(0.5f, 0.5f), 48f);
        }

        Particle Get()
        {
            Particle p;
            if (free.Count > 0) { p = free.Pop(); p.r.gameObject.SetActive(true); }
            else
            {
                var go = new GameObject("fire");
                go.transform.SetParent(transform, false);
                p = new Particle { r = go.AddComponent<SpriteRenderer>() };
            }
            if (unlitMat) p.r.sharedMaterial = unlitMat;
            live.Add(p);
            return p;
        }

        /// <summary>One flame puff. Size grows from size0 to size1 (world units) over its life.</summary>
        public static void Flame(Vector2 pos, Vector2 vel, float life, float size0, float size1, int sortingOrder = 1000, float rise = 1.2f)
        {
            var p = Pool.Get();
            p.kind = Kind.Flame; p.vel = vel; p.age = 0f; p.life = life; p.size0 = size0; p.size1 = size1;
            p.spin = Random.Range(-360f, 360f); p.drag = 1.6f; p.rise = rise;
            p.r.sprite = blobs[Random.Range(0, blobs.Length)];
            p.r.sortingOrder = sortingOrder;
            p.r.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, 0f, Random.Range(0f, 360f)));
            p.r.transform.localScale = Vector3.one * size0 / 0.29f;
            p.r.color = Heat[0];
        }

        public static void Ember(Vector2 pos, Vector2 vel, float life, int sortingOrder = 1001)
        {
            var p = Pool.Get();
            p.kind = Kind.Ember; p.vel = vel; p.age = 0f; p.life = life; p.size0 = p.size1 = 1f; p.spin = 0f; p.drag = 0.6f; p.rise = 1.5f;
            p.r.sprite = ember;
            p.r.sortingOrder = sortingOrder;
            p.r.transform.SetPositionAndRotation(pos, Quaternion.identity);
            p.r.transform.localScale = Vector3.one * Random.Range(1f, 1.6f);
            p.r.color = Heat[1];
        }

        public static void Smoke(Vector2 pos, Vector2 vel, float life, float size0, float size1, int sortingOrder = 999)
        {
            var p = Pool.Get();
            p.kind = Kind.Smoke; p.vel = vel; p.age = 0f; p.life = life; p.size0 = size0; p.size1 = size1;
            p.spin = Random.Range(-90f, 90f); p.drag = 1.2f; p.rise = 0.8f;
            p.r.sprite = blobs[Random.Range(0, blobs.Length)];
            p.r.sortingOrder = sortingOrder;
            p.r.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, 0f, Random.Range(0f, 360f)));
            p.r.transform.localScale = Vector3.one * size0 / 0.29f;
            p.r.color = new Color(0.18f, 0.13f, 0.13f, 0.5f);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            for (int i = live.Count - 1; i >= 0; i--)
            {
                var p = live[i];
                p.age += dt;
                float u = p.age / p.life;
                if (u >= 1f)
                {
                    p.r.gameObject.SetActive(false);
                    live.RemoveAt(i); free.Push(p);
                    continue;
                }
                p.vel *= Mathf.Max(0f, 1f - p.drag * dt);
                p.vel.y += p.rise * dt;   // heat rises
                var t = p.r.transform;
                t.position += (Vector3)(p.vel * dt);
                if (p.spin != 0f) t.Rotate(0f, 0f, p.spin * dt);
                switch (p.kind)
                {
                    case Kind.Flame:
                    {
                        float size = Mathf.Lerp(p.size0, p.size1, Mathf.Sqrt(u));
                        t.localScale = Vector3.one * size / 0.29f;
                        float h = u * (Heat.Length - 1);
                        int k = Mathf.Min(Heat.Length - 2, (int)h);
                        var c = Color.Lerp(Heat[k], Heat[k + 1], h - k);
                        // the tail end of a flame turns to smoke and fades
                        c.a = u < 0.7f ? 1f : Mathf.Lerp(1f, 0f, (u - 0.7f) / 0.3f);
                        p.r.color = c;
                        break;
                    }
                    case Kind.Ember:
                    {
                        var c = Color.Lerp(Heat[1], Heat[3], u);
                        c.a = u < 0.6f ? (Random.value < 0.85f ? 1f : 0.4f) : 1f - (u - 0.6f) / 0.4f;   // twinkle, then die
                        p.r.color = c;
                        break;
                    }
                    case Kind.Smoke:
                    {
                        t.localScale = Vector3.one * Mathf.Lerp(p.size0, p.size1, u) / 0.29f;
                        var c = p.r.color; c.a = 0.5f * (1f - u); p.r.color = c;
                        break;
                    }
                }
            }
        }

        void OnDestroy() { if (pool == this) pool = null; }
    }
}

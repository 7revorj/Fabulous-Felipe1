using UnityEngine;

namespace Ghastly
{
    /// <summary>
    /// Sparks spraying off Felipe's Heelys wheels while he dashes. Pooled sprite streaks: they shoot out behind and up,
    /// arc down under gravity and cool from white through yellow to orange. Wheel offsets are in the side-view art's
    /// facing space (+x = ahead of him) and flip with the sprite. PlayerController adds this if the prefab doesn't have it.
    /// </summary>
    public class HeelySparks : MonoBehaviour
    {
        [SerializeField] SpriteRenderer body;   // Felipe's sprite: facing and draw order
        [SerializeField] Vector2[] wheels = { new(0.07f, -0.27f), new(-0.2f, -0.27f) };
        [SerializeField] float sparksPerSecond = 220f;
        [SerializeField] Vector2 speed = new(2.5f, 6f);
        [SerializeField] Vector2 lifetime = new(0.15f, 0.35f);
        [SerializeField] float gravity = 14f;
        [SerializeField] float thickness = 0.035f;

        const int PoolSize = 128;

        struct Spark { public Transform t; public SpriteRenderer sr; public Vector2 pos, vel; public float age, life; }

        TopDownMover mover;
        Spark[] sparks;
        Transform pool;
        float owed;
        static Sprite pixel;

        void Awake()
        {
            mover = GetComponent<TopDownMover>();
            if (body == null)
            {
                var felipe = transform.Find("Felipe");
                body = felipe != null ? felipe.GetComponent<SpriteRenderer>() : GetComponentInChildren<SpriteRenderer>();
            }
            if (pixel == null)
            {
                var tex = new Texture2D(1, 1) { filterMode = FilterMode.Point };
                tex.SetPixel(0, 0, Color.white); tex.Apply();
                pixel = Sprite.Create(tex, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f), 1f);
            }
            BuildPool();
        }

        void BuildPool()
        {
            pool = new GameObject("HeelySparks").transform;   // world space: sparks stay where they were thrown
            sparks = new Spark[PoolSize];
            for (int i = 0; i < PoolSize; i++)
            {
                var go = new GameObject("Spark");
                go.transform.SetParent(pool, false);
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = pixel;
                go.SetActive(false);
                sparks[i] = new Spark { t = go.transform, sr = sr };
            }
        }

        void OnDestroy()
        {
            if (pool != null) Destroy(pool.gameObject);
        }

        void Update()
        {
            if (pool == null) return;   // the pool went with the old scene (it lives in world space, not under Felipe)
            if (sparks == null)
            {
                // A script reload in Play mode keeps the pool object but drops the spark array (Spark isn't serializable):
                // start a fresh pool rather than throw every frame.
                Destroy(pool.gameObject);
                BuildPool();
            }
            float dt = Time.deltaTime;
            if (mover != null && mover.IsDashing)
            {
                owed += sparksPerSecond * dt;
                Vector2 dir = mover.Velocity.sqrMagnitude > 0.01f ? mover.Velocity.normalized : mover.Facing;
                float side = body != null && body.flipX ? -1f : 1f;
                while (owed >= 1f)
                {
                    owed -= 1f;
                    var w = wheels[Random.Range(0, wheels.Length)];
                    Emit((Vector2)transform.position + new Vector2(w.x * side, w.y), dir);
                }
            }
            else owed = 0f;

            int layer = body != null ? body.sortingLayerID : 0, order = body != null ? body.sortingOrder + 1 : 0;
            for (int i = 0; i < sparks.Length; i++)
            {
                ref var s = ref sparks[i];
                if (s.t == null || !s.t.gameObject.activeSelf) continue;
                s.age += dt;
                if (s.age >= s.life) { s.t.gameObject.SetActive(false); continue; }
                s.vel.y -= gravity * dt;
                s.vel *= 1f - 2.5f * dt;   // air drag
                s.pos += s.vel * dt;
                float k = s.age / s.life, v = s.vel.magnitude;
                s.t.position = s.pos;
                s.t.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(s.vel.y, s.vel.x) * Mathf.Rad2Deg);
                s.t.localScale = new Vector3(thickness + v * 0.022f, thickness, 1f);   // a streak along its motion
                var hot = new Color(1f, 0.9f, 0.35f);
                var c = k < 0.3f ? Color.Lerp(Color.white, hot, k / 0.3f) : Color.Lerp(hot, new Color(1f, 0.4f, 0.08f), (k - 0.3f) / 0.7f);
                c.a = k < 0.7f ? 1f : 1f - (k - 0.7f) / 0.3f;
                s.sr.color = c;
                s.sr.sortingLayerID = layer; s.sr.sortingOrder = order;
            }
        }

        void Emit(Vector2 at, Vector2 dashDir)
        {
            for (int i = 0; i < sparks.Length; i++)
            {
                ref var s = ref sparks[i];
                if (s.t.gameObject.activeSelf) continue;
                // Thrown back off the wheel and kicked upward, fanned out a little.
                Vector2 back = Quaternion.Euler(0f, 0f, Random.Range(-30f, 30f)) * -dashDir;
                s.vel = back * Random.Range(speed.x, speed.y) + Vector2.up * Random.Range(0.8f, 3f);
                s.pos = at + Random.insideUnitCircle * 0.03f;
                s.age = 0f; s.life = Random.Range(lifetime.x, lifetime.y);
                s.t.gameObject.SetActive(true);
                return;
            }
        }
    }
}

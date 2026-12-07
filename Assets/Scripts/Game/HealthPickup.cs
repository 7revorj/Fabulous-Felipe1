using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Ghastly
{
    /// <summary>
    /// A pickup an enemy drops when it dies: a lipstick (heals, and only taken while Felipe is hurt, so it waits for
    /// him) or, rarer, a disco ball power-up (bosses always drop one): DiscoFever, 8.5 s of invulnerability under a
    /// mirror ball. It pops out of the body, bounces and bobs with a glow, and blinks out after a while if he leaves it.
    /// Art lives in Resources/UI (AgentScripts/UiArt.cs); everything is built in code, so no prefab or scene wiring.
    /// </summary>
    public class HealthPickup : MonoBehaviour
    {
        public enum Kind { Lipstick, DiscoBall }

        // ---- Tuning ----
        const float DropChance = 0.3f;        // a regular enemy's chance to drop anything
        const float LowHealthBonus = 0.25f;   // added while Felipe is below LowHealth
        const float LowHealth = 0.35f;
        const float DiscoShare = 0.25f;       // of the drops, how many are disco balls
        const int LipstickHeal = 20;
        const float Life = 14f, BlinkFor = 3f;
        const float ReachX = 0.6f, ReachY = 0.4f;   // pickup radius around his feet (y is squashed: it's a floor)
        const float FeetToRoot = 0.38f;             // characters' root sits this far above their feet
        const float CollectTime = 0.7f;             // the snatch animation and the "+20" that floats up

        Kind kind;
        Health player;
        Transform body;
        SpriteRenderer sprite, shadow;
        Light2D glow;
        Sprite[] frames;
        float born, popVel, height, collectedAt = -1f;
        bool landed;
        int healed;

        static Sprite lipstick, shadowSprite;
        static Sprite[] disco;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { lipstick = shadowSprite = null; disco = null; }

        /// <summary>Called by a dying enemy: maybe drop something where it fell.</summary>
        public static void TryDrop(Vector3 at, bool boss)
        {
            var player = FindPlayer();
            if (player == null || player.IsDead) return;
            float chance = DropChance + (player.Normalized < LowHealth ? LowHealthBonus : 0f);
            if (!boss && Random.value > chance) return;
            Spawn(boss || Random.value < DiscoShare ? Kind.DiscoBall : Kind.Lipstick, at, player);
        }

        public static HealthPickup Spawn(Kind kind, Vector3 at, Health player = null)
        {
            LoadArt();
            var go = new GameObject(kind == Kind.Lipstick ? "Pickup_Lipstick" : "Pickup_DiscoBall");
            go.transform.position = at;
            go.AddComponent<YSort>();   // adds its SortingGroup
            var p = go.AddComponent<HealthPickup>();
            p.kind = kind;
            p.player = player ? player : FindPlayer();
            p.Build();
            return p;
        }

        static void LoadArt()
        {
            if (lipstick && disco != null && disco.Length > 0 && disco[0]) return;
            lipstick = Resources.Load<Sprite>("UI/Pickup_Lipstick");
            shadowSprite = Resources.Load<Sprite>("UI/Pickup_Shadow");
            var list = new System.Collections.Generic.List<Sprite>();
            for (int i = 0; ; i++) { var s = Resources.Load<Sprite>("UI/Pickup_DiscoBall_" + i); if (!s) break; list.Add(s); }
            disco = list.ToArray();
        }

        static Health FindPlayer()
        {
            var pc = FindAnyObjectByType<PlayerController>();
            return pc ? pc.GetComponent<Health>() : null;
        }

        void Build()
        {
            // The root sits at the dead enemy's root; drop to its feet so it lies on the floor.
            transform.position -= Vector3.up * FeetToRoot;

            var sh = new GameObject("Shadow");
            sh.transform.SetParent(transform, false);
            shadow = sh.AddComponent<SpriteRenderer>();
            shadow.sprite = shadowSprite;
            shadow.sortingOrder = -1;

            body = new GameObject("Body").transform;
            body.SetParent(transform, false);
            sprite = body.gameObject.AddComponent<SpriteRenderer>();
            frames = kind == Kind.Lipstick ? new[] { lipstick } : disco;
            sprite.sprite = frames.Length > 0 ? frames[0] : null;

            // A soft light so it reads in the dark levels (the dungeon's ambient is ~0.25).
            var lg = new GameObject("Glow");
            lg.transform.SetParent(body, false);
            lg.transform.localPosition = new Vector3(0f, 0.3f, 0f);
            glow = lg.AddComponent<Light2D>();
            glow.lightType = Light2D.LightType.Point;
            glow.color = kind == Kind.Lipstick ? new Color(1f, 0.35f, 0.55f) : new Color(0.75f, 0.85f, 1f);
            glow.pointLightOuterRadius = kind == Kind.Lipstick ? 1.1f : 1.5f;
            glow.pointLightInnerRadius = 0.1f;
            glow.intensity = 0.9f;

            born = Time.time;
            popVel = 4.2f;   // it pops up out of the body
            height = 0.2f;
            healed = kind == Kind.Lipstick ? LipstickHeal : 0;
        }

        void Update()
        {
            float t = Time.time - born;

            if (collectedAt >= 0f)
            {
                // Snatched: it swells, rises and fades.
                float u = Mathf.Clamp01((Time.time - collectedAt) / CollectTime);
                float s = Mathf.Clamp01(u * 2.5f);
                body.localScale = Vector3.one * (1f + s * 0.8f);
                body.localPosition = new Vector3(0f, height + s * 0.6f, 0f);
                var c = sprite.color; c.a = 1f - s; sprite.color = c;
                shadow.color = new Color(1f, 1f, 1f, 1f - s);
                glow.intensity = 1.6f * (1f - s);
                if (u >= 1f) Destroy(gameObject);
                return;
            }

            // Pop and bounce, then a gentle bob.
            if (!landed)
            {
                popVel -= 18f * Time.deltaTime;
                height += popVel * Time.deltaTime;
                if (height <= 0f)
                {
                    height = 0f;
                    if (popVel < -2.5f) { popVel = -popVel * 0.35f; Sfx.Play("glass_clink", kind == Kind.DiscoBall ? 0.35f : 0.2f, kind == Kind.DiscoBall ? 0.8f : 1.4f); }
                    else landed = true;
                }
            }
            else height = 0.06f + 0.06f * Mathf.Sin(t * 4f);
            body.localPosition = new Vector3(0f, height, 0f);
            shadow.transform.localScale = Vector3.one * Mathf.Lerp(1f, 0.6f, height / 0.8f);

            if (frames != null && frames.Length > 1) sprite.sprite = frames[(int)(t * 10f) % frames.Length];
            glow.intensity = 0.8f + 0.25f * Mathf.Sin(t * 5f);

            // Time running out: blink, then go.
            if (t > Life - BlinkFor)
            {
                bool on = Mathf.Repeat(t * (t > Life - 1f ? 12f : 6f), 1f) < 0.6f;
                sprite.enabled = shadow.enabled = on;
                if (t > Life) { Destroy(gameObject); return; }
            }

            if (!landed || player == null || player.IsDead) return;
            if (kind == Kind.Lipstick && player.Current >= player.Max) return;   // the power-up is always worth taking
            Vector2 d = (Vector2)(player.transform.position - Vector3.up * FeetToRoot - transform.position);
            if ((d.x / ReachX) * (d.x / ReachX) + (d.y / ReachY) * (d.y / ReachY) > 1f) return;

            collectedAt = Time.time;
            sprite.enabled = shadow.enabled = true;
            if (kind == Kind.Lipstick)
            {
                int before = player.Current;
                player.Heal(healed);
                healed = player.Current - before;
                Sfx.Play("kiss_pop", 0.8f, 1.15f);
            }
            else DiscoFever.Activate(player);
        }

        // "+20" (or "DISCO FEVER!") floats up from where it was picked up.
        GUIStyle style;
        void OnGUI()
        {
            if (PauseMenu.IsOpen) return;   // IMGUI draws over UI Toolkit: keep the pause menu on top
            if (collectedAt < 0f || (kind == Kind.Lipstick && healed <= 0)) return;
            string text = kind == Kind.Lipstick ? "+" + healed : "DISCO FEVER!";
            var cam = Camera.main;
            if (!cam) return;
            float u = Mathf.Clamp01((Time.time - collectedAt) / CollectTime);
            Vector3 sp = cam.WorldToScreenPoint(transform.position + Vector3.up * (1.1f + u * 0.5f));
            style ??= new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            style.fontSize = Mathf.RoundToInt(Screen.height / 30f);
            var r = new Rect(sp.x - 160, Screen.height - sp.y - 20, 320, 40);
            GUI.color = new Color(0f, 0f, 0f, 1f - u);
            GUI.Label(new Rect(r.x + 2, r.y + 2, r.width, r.height), text, style);
            GUI.color = kind == Kind.Lipstick ? new Color(1f, 0.45f, 0.65f, 1f - u) : new Color(0.7f, 0.95f, 1f, 1f - u);
            GUI.Label(r, text, style);
            GUI.color = Color.white;
        }
    }
}

using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Random = UnityEngine.Random;

namespace Ghastly
{
    /// <summary>
    /// Felipe's two extra lives. When he falls with a life left, the world darkens and a shaft of holy light comes
    /// down on him, a choir swells and a voice from above says "Arise, my champion". He rises back up out of the fall
    /// inside the light, fully healed, and a blast of light throws nearby enemies back. With no lives left a death is
    /// final and the level runs its GAME OVER.
    ///
    /// Lives last for one run: they carry from the dungeon into the street (each LevelController sets CarryOver on its way out), and are
    /// full again on a new game or a restart. Level scripts ask <see cref="WillRise"/> before treating a death as the end.
    /// Added to the player by PlayerController. Sounds: arise_voice, holy_choir, holy_rise (AgentScripts/ResurrectionAudio.cs).
    /// </summary>
    [RequireComponent(typeof(Health))]
    public class Resurrection : MonoBehaviour
    {
        public const int MaxLives = 2;
        const string Line = "Arise, my champion.";

        /// <summary>Resurrections left this run.</summary>
        public static int LivesLeft { get; private set; } = MaxLives;
        /// <summary>Set just before moving on to the next level, so the lives carry over instead of refilling.</summary>
        public static bool CarryOver;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { LivesLeft = MaxLives; CarryOver = false; }

        /// <summary>True while a fallen Felipe is being raised (his death isn't the end).</summary>
        public bool Rising { get; private set; }

        /// <summary>Whether this character's death will be undone, so the level shouldn't end.</summary>
        public static bool WillRise(Health h) => h && h.TryGetComponent(out Resurrection r) && r.Rising;

        Health health;
        float subtitleAlpha;
        GUIStyle subtitleStyle;

        void Awake()
        {
            health = GetComponent<Health>();
            if (!CarryOver) LivesLeft = MaxLives;
            CarryOver = false;
            health.Died += OnDied;
        }

        void OnDestroy() { if (health) health.Died -= OnDied; }

        void OnDied()
        {
            if (LivesLeft <= 0 || Rising) return;
            LivesLeft--;
            Rising = true;
            StartCoroutine(Rise());
        }

        // ------------------------------------------------------------------ the sequence

        IEnumerator Rise()
        {
            var cam = Camera.main;
            var follow = cam ? cam.GetComponent<CameraFollow>() : null;
            var anim = GetComponentInChildren<Animator>();
            var mover = GetComponent<TopDownMover>();
            var controller = GetComponent<PlayerController>();
            var group = GetComponent<SortingGroup>();
            var ysort = GetComponent<YSort>();

            // Everyone else holds still while heaven intervenes.
            var paused = new List<EnemyBrain>();
            foreach (var e in FindObjectsByType<EnemyBrain>(FindObjectsInactive.Exclude))
                if (!e.Paused) { e.Paused = true; paused.Add(e); }

            // Let the fall play out.
            yield return new WaitForSeconds(0.9f);

            // Darken the world; Felipe is drawn above the dark so only he is lit.
            var fx = new GameObject("[Resurrection]").transform;
            var dark = Quad(cam ? cam.transform : fx, "Dark", Tex.Square, new Color(0.02f, 0.01f, 0.05f, 0f), 20000);
            if (cam) { float h = cam.orthographicSize * 2.6f; dark.transform.localPosition = new Vector3(0, 0, 10f); dark.transform.localScale = new Vector3(h * cam.aspect * 1.2f, h, 1f); }
            if (ysort) ysort.enabled = false;
            if (group) group.sortingOrder = 20005;
            Sfx.Play("holy_choir", 0.9f, 1f, 0f);

            Vector2 feet = (Vector2)transform.position + Vector2.down * 0.38f;
            float top = cam ? cam.transform.position.y + cam.orthographicSize + 1f : feet.y + 8f;

            var beam = Quad(fx, "Beam", Tex.Beam, new Color(1f, 0.93f, 0.68f, 0f), 20010);
            var pool = Quad(fx, "Pool", Tex.Glow, new Color(1f, 0.85f, 0.5f, 0f), 20003);   // under him, above the dark
            pool.transform.position = feet;
            var halo = Quad(fx, "Halo", Tex.Ring, new Color(1f, 0.9f, 0.55f, 0f), 20004);
            halo.transform.position = feet;
            var light = new GameObject("Light").AddComponent<Light2D>();
            light.transform.SetParent(fx, false);
            light.transform.position = feet + Vector2.up * 0.8f;
            light.lightType = Light2D.LightType.Point;
            light.color = new Color(1f, 0.86f, 0.55f);
            light.pointLightOuterRadius = 3.8f; light.pointLightInnerRadius = 0.4f;
            light.intensity = 0f;

            var motes = new List<(SpriteRenderer sr, Vector2 vel, float born, float life)>();
            float nextMote = 0f;
            void Motes(float strength)
            {
                if (Time.time >= nextMote && strength > 0f)
                {
                    nextMote = Time.time + 0.03f / strength;
                    var m = Quad(fx, "Mote", Tex.Dot, new Color(1f, 0.92f, 0.6f, 1f), 20020);
                    m.transform.position = feet + new Vector2(Random.Range(-0.7f, 0.7f), Random.Range(-0.1f, 1.6f));
                    m.transform.localScale = Vector3.one * Random.Range(0.05f, 0.12f);
                    motes.Add((m, new Vector2(Random.Range(-0.15f, 0.15f), Random.Range(0.8f, 1.8f)), Time.time, Random.Range(0.9f, 1.6f)));
                }
                for (int i = motes.Count - 1; i >= 0; i--)
                {
                    var (sr, vel, born, life) = motes[i];
                    float u = (Time.time - born) / life;
                    if (u >= 1f) { Destroy(sr.gameObject); motes.RemoveAt(i); continue; }
                    sr.transform.position += (Vector3)(vel * Time.deltaTime);
                    var c = sr.color; c.a = Mathf.Sin(u * Mathf.PI); sr.color = c;
                }
            }

            void Beam(float k, float width)
            {
                // From above the top of the view down to his feet, a touch wider at the bottom where it lands.
                float h = top - feet.y;
                beam.transform.position = new Vector3(feet.x, feet.y + h * 0.5f, 0f);
                beam.transform.localScale = new Vector3(width * (0.9f + 0.1f * Mathf.Sin(Time.time * 9f)), h, 1f);
                var c = beam.color; c.a = 0.75f * k; beam.color = c;
                c = pool.color; c.a = 0.7f * k; pool.color = c;
                pool.transform.localScale = new Vector3(2.6f, 1.1f, 1f) * (0.9f + 0.1f * Mathf.Sin(Time.time * 5f));
                c = halo.color; c.a = 0.8f * k; halo.color = c;
                halo.transform.localScale = new Vector3(1.6f, 0.55f, 1f) * (1f + 0.06f * Mathf.Sin(Time.time * 6f));
                light.intensity = 2.6f * k;
            }

            // The dark falls and the light comes down.
            for (float t = 0f; t < 0.9f; t += Time.deltaTime)
            {
                float u = t / 0.9f;
                dark.color = new Color(0.02f, 0.01f, 0.05f, 0.62f * Smooth(u));
                Beam(Smooth(Mathf.InverseLerp(0.2f, 1f, u)), Mathf.Lerp(0.2f, 1.7f, Smooth(Mathf.InverseLerp(0.2f, 1f, u))));
                Motes(u);
                yield return null;
            }

            // The voice from above.
            Sfx.Play("arise_voice", 1f, 1f, 0f);
            float voiceAt = Time.time;
            for (float t = 0f; t < 1.6f; t += Time.deltaTime)
            {
                subtitleAlpha = Mathf.Clamp01(t / 0.4f);
                Beam(1f, 1.7f); Motes(1f);
                yield return null;
            }

            // He rises out of the fall, held in the light: the fall played backwards, lifting off the ground.
            Sfx.Play("holy_rise", 0.9f, 1f, 0f);
            if (anim)
            {
                foreach (var p in anim.parameters) if (p.type == AnimatorControllerParameterType.Trigger) anim.ResetTrigger(p.nameHash);
                anim.SetBool("Dead", false);
                anim.speed = 0f;
            }
            Vector3 ground = transform.position;
            for (float t = 0f; t < 1.05f; t += Time.deltaTime)
            {
                float u = Smooth(t / 1.05f);
                if (anim) anim.Play("Die", 0, 1f - u);
                transform.position = ground + Vector3.up * Mathf.Sin(u * Mathf.PI) * 0.35f;
                if (Time.time - voiceAt > 3.1f) subtitleAlpha = Mathf.MoveTowards(subtitleAlpha, 0f, Time.deltaTime * 2f);
                Beam(1f, 1.7f + u * 0.4f); Motes(1.6f);
                yield return null;
            }
            transform.position = ground;

            // Restored: a flash, a ring of light that throws enemies back, and he's ready.
            health.Revive(2.5f);
            if (anim) { anim.speed = 1f; anim.Play("Idle", 0, 0f); }
            Sfx.Play("slam", 0.5f, 1.4f, 0f);
            if (follow) follow.Shake(0.25f, 0.35f);
            var flash = Quad(cam ? cam.transform : fx, "Flash", Tex.Square, new Color(1f, 0.97f, 0.85f, 0.85f), 20030);
            flash.transform.localPosition = dark.transform.localPosition; flash.transform.localScale = dark.transform.localScale;
            var wave = Quad(fx, "Wave", Tex.Ring, new Color(1f, 0.9f, 0.6f, 1f), 20021);
            wave.transform.position = feet;
            Blast(feet, 4.5f);
            foreach (var e in paused) if (e) e.Paused = false;
            if (controller) controller.enabled = true;
            if (mover) mover.Stop();
            if (ysort) ysort.enabled = true;
            Rising = false;

            // Let the light lift away while he's still shielded.
            for (float t = 0f; t < 1.4f; t += Time.deltaTime)
            {
                float u = t / 1.4f;
                flash.color = new Color(1f, 0.97f, 0.85f, 0.85f * (1f - Smooth(u * 2.5f)));
                wave.transform.localScale = new Vector3(1f, 0.4f, 1f) * Mathf.Lerp(1f, 11f, Smooth(u * 1.4f));
                wave.color = new Color(1f, 0.9f, 0.6f, 1f - Smooth(u * 1.4f));
                dark.color = new Color(0.02f, 0.01f, 0.05f, 0.62f * (1f - Smooth(u)));
                feet = (Vector2)transform.position + Vector2.down * 0.38f;
                pool.transform.position = feet; halo.transform.position = feet; light.transform.position = feet + Vector2.up * 0.8f;
                beam.transform.position = new Vector3(feet.x, beam.transform.position.y, 0f);
                Beam(1f - Smooth(u), 2.1f * (1f - u * 0.7f));
                subtitleAlpha = Mathf.MoveTowards(subtitleAlpha, 0f, Time.deltaTime * 2f);
                Motes(1f - u);
                yield return null;
            }
            foreach (var m in motes) if (m.sr) Destroy(m.sr.gameObject);
            Destroy(fx.gameObject); Destroy(dark.gameObject); Destroy(flash.gameObject);
            subtitleAlpha = 0f;
        }

        // Knocks enemies near him back and stuns them for a moment (no damage: it's a blessing, not an attack).
        void Blast(Vector2 at, float radius)
        {
            foreach (var e in FindObjectsByType<EnemyBrain>(FindObjectsInactive.Exclude))
            {
                Vector2 d = (Vector2)e.transform.position - at;
                if (d.sqrMagnitude > radius * radius || !e.TryGetComponent(out TopDownMover m)) continue;
                if (e.TryGetComponent(out Health h) && (h.IsDead || h.HasSuperArmor)) continue;
                float k = 1f - d.magnitude / radius;
                m.ApplyKnockback((d.sqrMagnitude > 0.0001f ? d.normalized : Vector2.right) * Mathf.Lerp(5f, 12f, k), Mathf.Lerp(0.4f, 1f, k));
            }
        }

        static float Smooth(float u) { u = Mathf.Clamp01(u); return u * u * (3f - 2f * u); }

        static SpriteRenderer Quad(Transform parent, string name, Sprite sprite, Color color, int order)
        {
            var sr = new GameObject(name).AddComponent<SpriteRenderer>();
            sr.transform.SetParent(parent, false);
            sr.sprite = sprite; sr.color = color; sr.sortingOrder = order;
            sr.sharedMaterial = Tex.Unlit;
            return sr;
        }

        void OnGUI()
        {
            if (PauseMenu.IsOpen) return;   // IMGUI draws over UI Toolkit: keep the pause menu on top
            if (subtitleAlpha <= 0f) return;
            subtitleStyle ??= new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.RoundToInt(Screen.height / 16f), fontStyle = FontStyle.BoldAndItalic, alignment = TextAnchor.MiddleCenter,
            };
            subtitleStyle.fontSize = Mathf.RoundToInt(Screen.height / 16f);
            var r = new Rect(0, Screen.height * 0.12f, Screen.width, Screen.height * 0.12f);
            GUI.color = new Color(0.25f, 0.12f, 0f, subtitleAlpha * 0.8f);
            GUI.Label(new Rect(r.x + 3, r.y + 3, r.width, r.height), Line, subtitleStyle);
            GUI.color = new Color(1f, 0.9f, 0.55f, subtitleAlpha);
            GUI.Label(r, Line, subtitleStyle);
            GUI.color = Color.white;
        }

        /// <summary>Draws the remaining lives as golden halos (spent ones dim), for the HUDs.</summary>
        public static void DrawLives(float x, float y, float size = 34f)
        {
            for (int i = 0; i < MaxLives; i++)
            {
                bool left = i < LivesLeft;
                var r = new Rect(x + i * (size + 8f), y, size, size * 0.6f);
                if (left)
                {   // a soft glow behind a bright halo
                    GUI.color = new Color(1f, 0.8f, 0.3f, 0.45f);
                    GUI.DrawTexture(new Rect(r.x - 6f, r.y - 4f, r.width + 12f, r.height + 8f), Tex.Glow.texture);
                }
                GUI.color = left ? new Color(1f, 0.88f, 0.4f) : new Color(1f, 1f, 1f, 0.2f);
                GUI.DrawTexture(r, Tex.Ring.texture);
                if (left) GUI.DrawTexture(new Rect(r.x + 1f, r.y + 1f, r.width - 2f, r.height - 2f), Tex.Ring.texture);   // thicker
            }
            GUI.color = Color.white;
        }

        // Generated once: soft square, beam, glow, ring, dot.
        static class Tex
        {
            static Sprite square, beam, glow, ring, dot;
            static Material unlit;

            public static Material Unlit => unlit ? unlit : unlit = new Material(
                Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default") ?? Shader.Find("Sprites/Default"));
            public static Sprite Square => square ? square : square = Make(4, (u, v) => 1f);
            // A vertical shaft: soft across, brightest at the core, with faint streaks running down it.
            public static Sprite Beam => beam ? beam : beam = Make(64, (u, v) =>
            {
                float x = Mathf.Abs(u - 0.5f) * 2f;
                float core = Mathf.Exp(-x * x * 5f), edge = Mathf.Clamp01(1f - x);
                float streak = 0.85f + 0.15f * Mathf.Sin(u * 40f) * Mathf.Sin(u * 17f + 1.3f);
                float fadeTop = Mathf.Clamp01((1f - v) * 1.4f + 0.3f);
                return core * edge * streak * fadeTop;
            });
            public static Sprite Glow => glow ? glow : glow = Make(64, (u, v) =>
            {
                float d = Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f)) * 2f;
                return Mathf.Clamp01(1f - d) * Mathf.Clamp01(1f - d);
            });
            public static Sprite Ring => ring ? ring : ring = Make(64, (u, v) =>
            {
                float d = Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f)) * 2f;
                return Mathf.Clamp01(1f - Mathf.Abs(d - 0.82f) / 0.14f);
            });
            public static Sprite Dot => dot ? dot : dot = Make(8, (u, v) =>
                Mathf.Clamp01(1f - Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f)) * 2f));

            // A square sprite one world unit across; callers scale it to size.
            static Sprite Make(int w, Func<float, float, float> alpha)
            {
                int h = w;
                var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
                var px = new Color32[w * h];
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                        px[y * w + x] = new Color32(255, 255, 255, (byte)(255 * Mathf.Clamp01(alpha((x + 0.5f) / w, (y + 0.5f) / h))));
                t.SetPixels32(px); t.Apply();
                return Sprite.Create(t, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), w);
            }
        }
    }
}

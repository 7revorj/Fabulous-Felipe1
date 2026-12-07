using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace Ghastly
{
    /// <summary>
    /// Title screen. Intro: FABULOUS drops in letter by letter, FELIPE zooms in with an RGB split, the swoosh brushes in,
    /// the crown slams down (flash, shake, the sunburst bursts on), the portrait slides in. Then the logo waves,
    /// hearts drift up and PRESS START blinks; pressing it opens the <see cref="TitleMenu"/> (continue, new game, level
    /// select, options, quit), and picking a level flashes and loads it. Any input skips the intro.
    /// Built by AgentScripts/TitleScreenBuilder.cs, which places every part at its final position.
    /// </summary>
    public class TitleScreen : MonoBehaviour
    {
        [System.Serializable]
        public class Part
        {
            public Transform root;            // final position = where the builder placed it
            public SpriteRenderer art, flash; // flash: white silhouette, same shape
            public SpriteRenderer ghostA, ghostB;   // RGB-split copies (FELIPE)
        }

        [SerializeField] string gameScene = "Brawler";
        [Header("Logo")]
        [SerializeField] Part[] fabulous;
        [SerializeField] Part[] felipe;
        [SerializeField] Part swoosh;
        [SerializeField] Part crown;
        [SerializeField] Transform logo;
        [SerializeField] Part subtitle;                 // "Escape from Madame Satan", gothic
        [SerializeField] SpriteRenderer subtitleGlow;
        [Header("Scene")]
        [SerializeField] Transform portrait;
        [SerializeField] SpriteRenderer portraitFlash;
        [SerializeField] Transform sunburst;
        [SerializeField] SpriteRenderer[] sunburstRenderers;
        [SerializeField] SpriteRenderer pressStart, pressStartFlash;
        [SerializeField] SpriteRenderer screenFlash;   // full-screen white quad, on top
        [SerializeField] SpriteRenderer fade;           // full-screen black quad, on top
        [Header("Particles")]
        [SerializeField] Sprite[] floaters;             // hearts and sparkles drifting up
        [SerializeField] Sprite[] sparkles;             // bursts and twinkles on the logo
        [SerializeField] Material unlit;

        Camera cam;
        Vector3 camHome;
        float shakeAmp, shakeUntil, shakeDur;
        bool introDone, starting, skip;
        TitleMenu menu;

        /// <summary>The first level (NEW GAME).</summary>
        public string GameScene => gameScene;
        readonly List<(Transform t, SpriteRenderer r, Vector2 v, float spin, float age, float life, float sway)> bits = new();
        readonly Dictionary<Transform, Vector3> home = new();

        void Awake()
        {
            cam = Camera.main;
            camHome = cam.transform.position;
            foreach (var p in AllParts()) home[p.root] = p.root.localPosition;
            home[portrait] = portrait.localPosition;
            home[logo] = logo.localPosition;
            home[subtitle.root] = subtitle.root.localPosition;
        }

        IEnumerable<Part> AllParts()
        {
            foreach (var p in fabulous) yield return p;
            foreach (var p in felipe) yield return p;
            yield return swoosh;
            yield return crown;
        }

        void Start()
        {
            // Everything starts hidden.
            foreach (var p in AllParts()) { Show(p, false); SetA(p.flash, 0f); }
            Show(subtitle, false); SetA(subtitle.flash, 0f); SetA(subtitleGlow, 0f);
            portrait.gameObject.SetActive(false);
            SetA(portraitFlash, 0f);
            foreach (var r in sunburstRenderers) SetA(r, 0f);
            pressStart.enabled = false; SetA(pressStartFlash, 0f);
            SetA(screenFlash, 0f); SetA(fade, 1f);
            StartCoroutine(Intro());
        }

        // ---------------- Intro ----------------
        IEnumerator Intro()
        {
            yield return Tween(0.35f, u => SetA(fade, 1f - u));
            yield return Pause(0.15f);

            // FABULOUS: each letter drops from above, squashes on landing, flashes.
            for (int i = 0; i < fabulous.Length; i++)
            {
                StartCoroutine(Drop(fabulous[i], 0.22f, Scale(i)));
                yield return Pause(0.075f);
            }
            yield return Pause(0.3f);

            // FELIPE: each letter zooms in from huge with an RGB split that snaps together.
            for (int i = 0; i < felipe.Length; i++)
            {
                StartCoroutine(Zoom(felipe[i], 0.24f, Scale(i + 2)));
                yield return Pause(0.07f);
            }
            yield return Pause(0.32f);

            // Swoosh brushes in left to right (its pivot is at its left end).
            Show(swoosh, true);
            if (!skip) Sfx.Play("title_swish", 0.8f);
            var sw = swoosh.root; var full = sw.localScale;
            yield return Tween(skip ? 0f : 0.22f, u => sw.localScale = new Vector3(full.x * Ease(u), full.y * (0.6f + 0.4f * u), 1f));
            Flash(swoosh, 0.15f);
            yield return Pause(0.15f);

            // Crown: spins down and slams onto the F. The big moment.
            yield return CrownSlam();

            // Subtitle pops in a beat after the flash clears.
            yield return Pause(0.5f);
            yield return SubtitlePop();
            yield return Pause(0.2f);

            // Portrait slides in from the left.
            portrait.gameObject.SetActive(true);
            if (!skip) Sfx.Play("title_whoosh", 0.7f);
            Vector3 ph = home[portrait];
            yield return Tween(skip ? 0f : 0.35f, u =>
            {
                float o = 1f - Back(u);
                portrait.localPosition = ph + new Vector3(-7f * o, 0f, 0f);
                portrait.localRotation = Quaternion.Euler(0f, 0f, 12f * o);
            });
            portrait.localPosition = ph; portrait.localRotation = Quaternion.identity;
            SetA(portraitFlash, 0.9f);
            StartCoroutine(FadeOut(portraitFlash, 0.25f));
            Shake(0.08f, 0.2f);

            yield return Pause(0.35f);
            introDone = true;
            StartCoroutine(Blink());
        }

        // Major-scale pitch steps, so the letters play a rising run.
        static float Scale(int i) { int[] st = { 0, 2, 4, 5, 7, 9, 11, 12 }; return Mathf.Pow(2f, (st[i % 8] + 12 * (i / 8)) / 12f); }

        IEnumerator Drop(Part p, float time, float pitch)
        {
            Show(p, true);
            Vector3 h = home[p.root];
            yield return Tween(skip ? 0f : time, u =>
            {
                p.root.localPosition = h + Vector3.up * (5f * (1f - u * u));
                p.root.localScale = new Vector3(0.85f, 1.2f, 1f);
            });
            p.root.localPosition = h;
            if (!skip) Sfx.Play("title_drop", 0.7f, pitch, 0f);
            Flash(p, 0.12f);
            Shake(0.05f, 0.12f);
            Burst(p.root.position + Vector3.down * 0.25f, 3, 1.5f);
            yield return Tween(skip ? 0f : 0.16f, u =>
            {
                float s = Mathf.Sin(u * Mathf.PI) * (1f - u);
                p.root.localScale = new Vector3(1f + 0.35f * s, 1f - 0.3f * s, 1f);
            });
            p.root.localScale = Vector3.one;
        }

        IEnumerator Zoom(Part p, float time, float pitch)
        {
            Show(p, true);
            if (!skip) Sfx.Play("title_zoom", 0.55f, pitch, 0f);
            if (p.ghostA) p.ghostA.enabled = true;
            if (p.ghostB) p.ghostB.enabled = true;
            yield return Tween(skip ? 0f : time, u =>
            {
                float e = Ease(u);
                p.root.localScale = Vector3.one * Mathf.Lerp(3.2f, 1f, e);
                SetA(p.art, Mathf.Clamp01(u * 2f));
                float split = 0.35f * (1f - e);
                if (p.ghostA) { p.ghostA.transform.localPosition = new Vector3(-split, split * 0.4f, 0f); SetA(p.ghostA, 0.75f * (1f - u * 0.5f)); }
                if (p.ghostB) { p.ghostB.transform.localPosition = new Vector3(split, -split * 0.4f, 0f); SetA(p.ghostB, 0.75f * (1f - u * 0.5f)); }
            });
            p.root.localScale = Vector3.one;
            SetA(p.art, 1f);
            if (p.ghostA) p.ghostA.enabled = false;
            if (p.ghostB) p.ghostB.enabled = false;
            Flash(p, 0.12f);
            Shake(0.06f, 0.1f);
        }

        IEnumerator CrownSlam()
        {
            Show(crown, true);
            if (!skip) Sfx.Play("title_whistle", 0.6f, 1f, 0f);
            Vector3 h = home[crown.root];
            yield return Tween(skip ? 0f : 0.42f, u =>
            {
                crown.root.localPosition = h + Vector3.up * (6f * (1f - u * u)) + Vector3.left * (1.2f * (1f - u));
                crown.root.localRotation = Quaternion.Euler(0f, 0f, 720f * (1f - u));
                crown.root.localScale = Vector3.one * Mathf.Lerp(1.8f, 1f, u);
            });
            crown.root.localPosition = h; crown.root.localRotation = Quaternion.identity; crown.root.localScale = Vector3.one;

            // Impact.
            Sfx.Play("title_slam", 1f, 1f, 0f);
            Music.Play("music_stage", 0f);   // the theme kicks in on the slam
            SetA(screenFlash, 1f);
            StartCoroutine(FadeOut(screenFlash, 0.45f));
            Shake(0.35f, 0.5f);
            foreach (var p in AllParts()) Flash(p, 0.2f);
            Burst(crown.root.position, 14, 4f);
            Burst(logo.position, 18, 5.5f);
            foreach (var r in sunburstRenderers) StartCoroutine(FadeIn(r, 0.3f));
            // Logo punch.
            yield return Tween(skip ? 0f : 0.3f, u =>
            {
                float s = Mathf.Sin(u * Mathf.PI) * (1f - u);
                logo.localScale = Vector3.one * (1f + 0.12f * s);
            });
            logo.localScale = Vector3.one;
        }

        IEnumerator SubtitlePop()
        {
            Show(subtitle, true);
            Sfx.Play("title_toll", 0.9f, 1f, 0f);
            var t = subtitle.root;
            SetA(subtitle.flash, 1f);
            yield return Tween(skip ? 0f : 0.28f, u =>
            {
                float s = Back(u);
                t.localScale = new Vector3(s, Mathf.Lerp(0.2f, 1f, Ease(u)) * Mathf.Max(s, 0.01f), 1f);
                SetA(subtitleGlow, u);
            });
            t.localScale = Vector3.one;
            StartCoroutine(FadeOut(subtitle.flash, 0.3f));
            Shake(0.12f, 0.2f);
            Burst(t.position + Vector3.left * 2.2f, 5, 2f);
            Burst(t.position + Vector3.right * 2.2f, 5, 2f);
        }

        IEnumerator Blink()
        {
            while (!starting)
            {
                pressStart.enabled = !(menu && menu.Busy);
                yield return new WaitForSeconds(0.65f);
                if (starting) break;
                pressStart.enabled = false;
                yield return new WaitForSeconds(0.3f);
            }
        }

        /// <summary>Called by the menu when it closes back to PRESS START.</summary>
        public void MenuClosed() { }

        /// <summary>Called by the menu: flash and load `scene`.</summary>
        public void Begin(string scene)
        {
            if (starting) return;
            StartCoroutine(StartGame(scene));
        }

        IEnumerator StartGame(string scene)
        {
            starting = true;
            pressStart.enabled = false;
            Sfx.Play("title_start", 0.9f, 1f, 0f);
            Burst(pressStart.transform.position, 16, 4f);
            Shake(0.12f, 0.25f);
            yield return new WaitForSeconds(0.45f);
            yield return Tween(0.25f, u => SetA(screenFlash, u));
            yield return Tween(0.3f, u => SetA(fade, u));
            SceneManager.LoadScene(scene);
        }

        // ---------------- Per frame ----------------
        void Update()
        {
            bool pressed = AnyPressed();
            if (pressed && !introDone) skip = true;
            else if (pressed && introDone && !starting && !(menu && menu.Busy)) OpenMenu();

            float t = Time.time;
            if (sunburst) sunburst.localRotation = Quaternion.Euler(0f, 0f, -t * 8f);

            if (introDone)
            {
                // Letters wave; the crown rides its letter; the portrait breathes.
                for (int i = 0; i < fabulous.Length; i++) Bob(fabulous[i].root, t * 4f - i * 0.5f, 0.06f);
                for (int i = 0; i < felipe.Length; i++) Bob(felipe[i].root, t * 4f - i * 0.6f - 1.5f, 0.07f);
                Bob(crown.root, t * 4f + 0.3f, 0.07f);
                crown.root.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(t * 2.2f) * 4f);
                portrait.localPosition = home[portrait] + Vector3.up * (Mathf.Sin(t * 1.6f) * 0.04f);
                // The subtitle's glow flickers like candlelight.
                SetA(subtitleGlow, 0.65f + 0.25f * Mathf.PerlinNoise(t * 3f, 0.5f) + (Random.value < Time.deltaTime * 0.6f ? -0.4f : 0f));

                // Drifting hearts and sparkles; twinkles on the logo.
                if (Random.value < Time.deltaTime * 5f) Floater();
                if (Random.value < Time.deltaTime * 3f)
                {
                    var p = Random.value < 0.5f ? fabulous[Random.Range(0, fabulous.Length)] : felipe[Random.Range(0, felipe.Length)];
                    Twinkle(p.root.position + (Vector3)(Random.insideUnitCircle * 0.25f));
                }
                if (Random.value < Time.deltaTime * 0.5f) Flash(crown, 0.1f);   // crown glint
            }

            // Screen shake.
            Vector3 shake = Vector3.zero;
            if (Time.time < shakeUntil)
            {
                float a = shakeAmp * (shakeUntil - Time.time) / shakeDur;
                shake = (Vector3)(Random.insideUnitCircle * a);
            }
            cam.transform.position = camHome + shake;

            UpdateBits(Time.deltaTime);
        }

        void OpenMenu()
        {
            if (!menu) { menu = gameObject.AddComponent<TitleMenu>(); menu.Init(this); }
            Sfx.Play("title_swish", 0.5f, 1f, 0f);
            Shake(0.06f, 0.15f);
            menu.Open();
        }

        void Bob(Transform tr, float phase, float amp) => tr.localPosition = home[tr] + Vector3.up * (Mathf.Sin(phase) * amp);

        static bool AnyPressed()
        {
            var k = Keyboard.current; var m = Mouse.current; var g = Gamepad.current;
            return (k != null && k.anyKey.wasPressedThisFrame)
                || (m != null && (m.leftButton.wasPressedThisFrame || m.rightButton.wasPressedThisFrame))
                || (g != null && (g.startButton.wasPressedThisFrame || g.buttonSouth.wasPressedThisFrame));
        }

        // ---------------- Helpers ----------------
        IEnumerator Tween(float duration, System.Action<float> step)
        {
            for (float t = 0f; t < duration; t += Time.deltaTime)
            {
                if (skip && !introDone) break;   // skipping the intro: jump to the end state
                step(t / duration);
                yield return null;
            }
            step(1f);
        }

        IEnumerator Pause(float s)
        {
            for (float t = 0f; t < s; t += Time.deltaTime)
            {
                if (skip && !introDone) yield break;
                yield return null;
            }
        }

        static float Ease(float u) => 1f - (1f - u) * (1f - u) * (1f - u);
        static float Back(float u) { const float c = 1.7f; u -= 1f; return 1f + (c + 1f) * u * u * u + c * u * u; }

        void Shake(float amp, float dur)
        {
            float remaining = Time.time < shakeUntil ? shakeAmp * (shakeUntil - Time.time) / shakeDur : 0f;
            amp *= GameSettings.ShakeScale;
            if (amp <= 0f || amp < remaining) return;
            shakeAmp = amp; shakeDur = dur; shakeUntil = Time.time + dur;
        }

        static void SetA(SpriteRenderer r, float a)
        {
            if (!r) return;
            var c = r.color; c.a = a; r.color = c;
        }

        static void Show(Part p, bool on)
        {
            p.root.gameObject.SetActive(on);
            if (p.ghostA) p.ghostA.enabled = false;
            if (p.ghostB) p.ghostB.enabled = false;
        }

        void Flash(Part p, float time)
        {
            if (!p.flash) return;
            SetA(p.flash, 1f);
            StartCoroutine(FadeOut(p.flash, time));
        }

        IEnumerator FadeOut(SpriteRenderer r, float time)
        {
            for (float t = 0f; t < time; t += Time.deltaTime) { SetA(r, 1f - t / time); yield return null; }
            SetA(r, 0f);
        }

        IEnumerator FadeIn(SpriteRenderer r, float time)
        {
            for (float t = 0f; t < time; t += Time.deltaTime) { SetA(r, t / time); yield return null; }
            SetA(r, 1f);
        }

        SpriteRenderer Spawn(Sprite s, Vector3 at, int order, float scale)
        {
            var go = new GameObject("FX");
            go.transform.position = at;
            go.transform.localScale = Vector3.one * scale;
            var r = go.AddComponent<SpriteRenderer>();
            r.sprite = s; r.sortingOrder = order;
            if (unlit) r.sharedMaterial = unlit;
            return r;
        }

        void Burst(Vector3 at, int count, float speed)
        {
            if (sparkles == null || sparkles.Length == 0) return;
            for (int i = 0; i < count; i++)
            {
                var r = Spawn(sparkles[Random.Range(0, sparkles.Length)], at, 60, Random.Range(0.25f, 0.55f));
                Vector2 v = Random.insideUnitCircle.normalized * Random.Range(speed * 0.4f, speed);
                bits.Add((r.transform, r, v, Random.Range(-360f, 360f), 0f, Random.Range(0.35f, 0.7f), 0f));
            }
        }

        void Twinkle(Vector3 at)
        {
            var r = Spawn(sparkles[Random.Range(0, sparkles.Length)], at, 55, 0.01f);
            bits.Add((r.transform, r, Vector2.zero, 0f, 0f, 0.5f, -1f));   // sway -1 marks a twinkle (grow then shrink)
        }

        void Floater()
        {
            if (floaters == null || floaters.Length == 0) return;
            float hw = cam.orthographicSize * cam.aspect;
            var at = new Vector3(Random.Range(-hw, hw), -cam.orthographicSize - 0.3f, 0f);
            var r = Spawn(floaters[Random.Range(0, floaters.Length)], at, 2, Random.Range(0.3f, 0.6f));
            SetA(r, 0f);
            bits.Add((r.transform, r, new Vector2(0f, Random.Range(0.5f, 1.1f)), 0f, 0f, Random.Range(5f, 8f), Random.Range(0.3f, 0.8f)));
        }

        void UpdateBits(float dt)
        {
            for (int i = bits.Count - 1; i >= 0; i--)
            {
                var b = bits[i];
                b.age += dt;
                if (!b.t) { bits.RemoveAt(i); continue; }
                float u = b.age / b.life;
                if (b.sway < 0f)
                {   // twinkle
                    b.t.localScale = Vector3.one * (0.5f * Mathf.Sin(Mathf.Clamp01(u) * Mathf.PI));
                    b.t.Rotate(0f, 0f, 180f * dt);
                }
                else if (b.sway > 0f)
                {   // floater: drift up, sway, fade in and out
                    b.t.position += new Vector3(Mathf.Sin(b.age * 2f) * b.sway * dt, b.v.y * dt, 0f);
                    SetA(b.r, 0.55f * Mathf.Clamp01(Mathf.Min(u * 6f, (1f - u) * 4f)));
                }
                else
                {   // burst spark: fly out, slow, spin, fade
                    b.v *= 1f - 3f * dt;
                    b.t.position += (Vector3)(b.v * dt);
                    b.t.Rotate(0f, 0f, b.spin * dt);
                    SetA(b.r, 1f - u);
                }
                bits[i] = b;
                if (u >= 1f) { Destroy(b.t.gameObject); bits.RemoveAt(i); }
            }
        }
    }
}

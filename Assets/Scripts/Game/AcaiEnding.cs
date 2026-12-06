using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace Ghastly
{
    /// <summary>
    /// The last scene: "MAIS TARDE..." on black, then the pixel-art still of Felipe, Trevor and Marina in the açaí shop
    /// fades in with a slow push and a few twinkles while the bossa plays; it fades to black and the credits roll
    /// (pixel font, on black). Holding a key speeds them up. After the last card, any key goes back to the title.
    /// Credits lines: "" is a gap, "# TEXT" a heading, "! TEXT" a big title line. Built by AgentScripts/EndingSetup.cs.
    /// </summary>
    public class AcaiEnding : MonoBehaviour
    {
        [SerializeField] SpriteRenderer still;
        [SerializeField] Sprite twinkle;
        [SerializeField] string titleScene = "Title";
        [SerializeField] float stillHold = 11f;
        [SerializeField] float creditsSpeed = 15f;   // virtual pixels per second
        [TextArea(3, 40)]
        [SerializeField] string[] credits =
        {
            "! FABULOUS FELIPE", "ESCAPE FROM MADAME SATAN", "", "", "",
            "# STARRING", "FELIPE", "", "# WITH", "TREVOR", "MARINA", "", "",
            "# THE BOSSES", "SHIA LABEOUF", "DJ BLACKOUT", "THE DEMON GARGOYLE", "", "",
            "# AND", "OS CARAS", "THE BOUNCER", "THE RAVER", "THE HOODED CULTIST", "", "",
            "# THE LEVELS", "THE DARK MANOR", "THE BASEMENT", "THE DUNGEON", "RUA 1033", "", "",
            "# ART", "PIXEL ART WITH SPRITECOOK", "", "# MADE WITH", "UNITY", "", "", "",
            "# A GAME BY", "TREVOR", "", "", "", "", "",
            "! OBRIGADO POR JOGAR!", "THANKS FOR PLAYING ♥",
        };

        const float VH = 180f;
        float fade = 1f, captionAlpha;
        Texture2D caption, prompt;
        readonly List<(Texture2D tex, float y)> rolled = new();
        float rollY, rollEnd;
        bool rolling, done;
        Camera cam;
        Vector3 stillScale;

        static readonly Color Cream = new(1f, 0.96f, 0.86f), Ink = new(0.07f, 0.02f, 0.09f);
        static readonly Color Pink = new(1f, 0.42f, 0.72f), Gold = new(1f, 0.82f, 0.3f), Acai = new(0.62f, 0.3f, 0.85f);

        void Start()
        {
            cam = Camera.main;
            Time.timeScale = 1f;
            if (still)
            {
                var b = still.sprite.bounds.size;
                float viewH = cam.orthographicSize * 2f, viewW = viewH * cam.aspect;
                float k = Mathf.Max(viewH / b.y, viewW / b.x) * 1.02f;
                stillScale = new Vector3(k, k, 1f);
                still.transform.localScale = stillScale;
                still.color = Color.white;
            }
            Music.Play("music_acai", 1.5f);   // already playing if we came from the street
            caption = PixelFont.Render(new[] { "MAIS TARDE..." }, 1, v => Color.Lerp(Gold, Pink, v), Ink);
            prompt = PixelFont.Render(new[] { "PRESS ANY KEY" }, 1, _ => Cream, Ink);
            StartCoroutine(Run());
        }

        void OnDestroy()
        {
            if (caption) Destroy(caption);
            if (prompt) Destroy(prompt);
            foreach (var (t, _) in rolled) if (t) Destroy(t);
        }

        IEnumerator Run()
        {
            // "Later..." on black.
            yield return new WaitForSeconds(0.6f);
            yield return Tween(0.6f, u => captionAlpha = u);
            yield return new WaitForSeconds(1.6f);
            yield return Tween(0.6f, u => captionAlpha = 1f - u);

            // The açaí shop.
            StartCoroutine(Twinkles());
            float t0 = Time.time;
            yield return Tween(2.2f, u => fade = 1f - u);
            while (Time.time - t0 < stillHold && !(Time.time - t0 > 4f && AnyPressed())) yield return null;
            yield return Tween(2.2f, u => fade = u);
            if (still) still.enabled = false;
            yield return new WaitForSeconds(0.8f);

            // Credits.
            BuildCredits();
            rolling = true;
            while (rollY < rollEnd)
            {
                bool fast = Keyboard.current != null && Keyboard.current.anyKey.isPressed
                         || Gamepad.current != null && Gamepad.current.buttonSouth.isPressed;
                rollY = Mathf.Min(rollEnd, rollY + creditsSpeed * (fast ? 5f : 1f) * Time.deltaTime);
                yield return null;
            }
            done = true;
            yield return new WaitForSeconds(1f);
            yield return new WaitUntil(AnyPressed);
            Sfx.Play("title_start", 0.6f, 1f, 0f);
            Music.Stop(1.2f);
            rolling = false;
            yield return new WaitForSeconds(1.2f);
            SceneManager.LoadScene(titleScene);
        }

        void Update()
        {
            if (still && still.enabled)   // a slow push in on the three of them
            {
                float s = 1f + 0.05f * Mathf.Clamp01(Time.timeSinceLevelLoad / 18f);
                still.transform.localScale = stillScale * s;
            }
        }

        void BuildCredits()
        {
            float y = 0f;
            foreach (var raw in credits)
            {
                if (string.IsNullOrWhiteSpace(raw)) { y += 8f; continue; }
                Texture2D t;
                if (raw.StartsWith("!")) t = PixelFont.Render(new[] { raw.Substring(1).Trim() }, 2, v => Color.Lerp(Gold, Pink, v), Ink);
                else if (raw.StartsWith("#")) t = PixelFont.Render(new[] { raw.Substring(1).Trim() }, 1, v => Color.Lerp(Pink, Acai, v), Ink);
                else t = PixelFont.Render(new[] { raw }, 1, v => Color.Lerp(Cream, new Color(0.86f, 0.8f, 0.95f), v), Ink);
                // Textures are in texels; headings/lines are 1 texel per virtual pixel, titles 2.
                rolled.Add((t, y));
                y += t.height + 2f;
            }
            // Roll until the last two lines sit in the middle of the screen.
            float lastH = rolled.Count > 1 ? (rolled[^1].y + rolled[^1].tex.height - rolled[^2].y) : 20f;
            rollEnd = (rolled.Count > 1 ? rolled[^2].y : y) + VH / 2f + lastH / 2f;
        }

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return;
            float u = Screen.height / VH, vw = Screen.width / u;
            var old = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(u, u, 1f));

            if (fade > 0f)
            {
                GUI.color = new Color(0f, 0f, 0f, fade);
                GUI.DrawTexture(new Rect(0, 0, vw, VH), Texture2D.whiteTexture);
            }
            if (captionAlpha > 0f && caption)
            {
                GUI.color = new Color(1f, 1f, 1f, captionAlpha);
                GUI.DrawTexture(new Rect(Mathf.Round((vw - caption.width) / 2f), Mathf.Round((VH - caption.height) / 2f), caption.width, caption.height), caption);
            }
            if (rolling)
            {
                GUI.color = Color.white;
                foreach (var (t, y) in rolled)
                {
                    float sy = Mathf.Round(VH + y - rollY);
                    if (sy > VH || sy + t.height < 0f) continue;
                    GUI.DrawTexture(new Rect(Mathf.Round((vw - t.width) / 2f), sy, t.width, t.height), t);
                }
                if (done && prompt && Mathf.Repeat(Time.time, 1f) < 0.6f)
                    GUI.DrawTexture(new Rect(Mathf.Round((vw - prompt.width) / 2f), VH - 22f, prompt.width, prompt.height), prompt);
            }
            GUI.color = Color.white;
            GUI.matrix = old;
        }

        // Little four-point stars that wink on and off over the shop's neon and glasses.
        IEnumerator Twinkles()
        {
            if (!twinkle || !still) yield break;
            var b = still.bounds;
            while (still && still.enabled)
            {
                var go = new GameObject("Twinkle");
                var r = go.AddComponent<SpriteRenderer>();
                r.sprite = twinkle; r.sortingOrder = still.sortingOrder + 1;
                go.transform.position = new Vector3(Random.Range(b.min.x, b.max.x) * 0.9f, Random.Range(b.min.y * 0.2f, b.max.y) * 0.9f, 0f);
                StartCoroutine(Wink(go, r));
                yield return new WaitForSeconds(Random.Range(0.25f, 0.6f));
            }
        }

        IEnumerator Wink(GameObject go, SpriteRenderer r)
        {
            float life = Random.Range(0.6f, 1.1f), size = Random.Range(0.6f, 1.2f);
            for (float t = 0f; t < life && go; t += Time.deltaTime)
            {
                float a = Mathf.Sin(t / life * Mathf.PI);
                r.color = new Color(1f, 0.95f, 0.85f, a);
                go.transform.localScale = Vector3.one * size * (0.6f + 0.4f * a);
                yield return null;
            }
            if (go) Destroy(go);
        }

        static IEnumerator Tween(float d, System.Action<float> step)
        {
            for (float t = 0f; t < d; t += Time.deltaTime) { step(Mathf.SmoothStep(0f, 1f, t / d)); yield return null; }
            step(1f);
        }

        static bool AnyPressed() =>
            (Keyboard.current != null && Keyboard.current.anyKey.wasPressedThisFrame) ||
            (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame) ||
            (Gamepad.current != null && (Gamepad.current.buttonSouth.wasPressedThisFrame || Gamepad.current.startButton.wasPressedThisFrame));
    }
}

using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Ghastly
{
    /// <summary>
    /// Retro dialogue box for cutscenes, drawn on a virtual 320x180 pixel canvas so every edge stays crisp:
    /// a dark panel with a pink-and-gold pixel frame, framed portraits on the left, a name tab and pixel-font text that
    /// types out with a little voice blip per letter. Any key finishes the line, then moves on (or it moves on by
    /// itself). Also draws cinema letterbox bars and a full-screen fade, so a cutscene needs only this one overlay.
    /// The template for everything said on screen: use Felipe() for Felipe's lines and Narrate() for narration
    /// (no portrait or name tab, gold text), so they look and sound the same everywhere.
    /// </summary>
    public class DialogueBox : MonoBehaviour
    {
        public struct Face { public Sprite sprite; public Rect region; }   // region: 0..1 of the sprite's rect

        const float VH = 180f;                                // virtual canvas height in "pixels"
        public float Bars { get; set; }                       // letterbox, 0..1
        public float Fade { get; set; }                       // black, 0..1
        public bool Showing => showing;
        /// <summary>Whether a key press finishes / dismisses the line. Off for lines said mid-fight, where the same keys attack.</summary>
        public bool Skippable { get; set; } = true;

        bool showing;
        string speaker, text;
        int shown;
        Color nameColor;
        bool narrating;
        readonly List<Face> faces = new();
        Texture2D textTex, nameTex, frameTex, tabTex, portraitFrameTex, arrowTex;
        int textTexChars = -1;
        float boxIn, arrowBlink;
        AudioSource voice;
        AudioClip blip;
        float voicePitch = 1f;

        static readonly Color Cream = new(1f, 0.96f, 0.86f), CreamLow = new(0.98f, 0.78f, 0.62f), Ink = new(0.07f, 0.02f, 0.09f);
        static readonly Color Gold = new(1f, 0.82f, 0.3f), Pink = new(1f, 0.37f, 0.66f);

        /// <summary>Felipe's name colour and voice pitch, shared by every scene he talks in.</summary>
        public static readonly Color FelipePink = new(1f, 0.45f, 0.8f);
        public const float FelipePitch = 0.85f;

        /// <summary>Gets the dialogue box on `host`, adding one if it has none.</summary>
        public static DialogueBox On(GameObject host) => host.TryGetComponent(out DialogueBox b) ? b : host.AddComponent<DialogueBox>();

        /// <summary>A line of Felipe's, with his portrait.</summary>
        public IEnumerator Felipe(string line, Sprite portrait) =>
            Say("Felipe", FelipePink, line, FelipePitch, new Face { sprite = portrait });

        /// <summary>Narration: no portrait, no name tab, gold text.</summary>
        public IEnumerator Narrate(string line) => Say(null, Gold, line, 1.15f);

        void Awake()
        {
            frameTex = Frame(16, new Color(0.11f, 0.05f, 0.16f, 0.94f), new Color(1f, 0.37f, 0.66f), new Color(1f, 0.82f, 0.3f));
            tabTex = Frame(8, new Color(0.2f, 0.07f, 0.24f, 0.98f), new Color(1f, 0.82f, 0.3f), new Color(1f, 0.82f, 0.3f));
            portraitFrameTex = Frame(8, new Color(0.3f, 0.1f, 0.36f, 1f), new Color(1f, 0.82f, 0.3f), new Color(1f, 0.37f, 0.66f));
            arrowTex = PixelFont.Render(new[] { "*" }, 1, _ => new Color(1f, 0.82f, 0.3f), Ink);
            voice = gameObject.AddComponent<AudioSource>();
            voice.playOnAwake = false; voice.spatialBlend = 0f;
            blip = MakeBlip();
        }

        void OnDestroy()
        {
            foreach (var t in new[] { textTex, nameTex, frameTex, tabTex, portraitFrameTex, arrowTex }) if (t) Destroy(t);
        }

        /// <summary>Show one line and wait until it has been read. `pitch` sets the speaker's voice blip.</summary>
        public IEnumerator Say(string who, Color whoColor, string line, float pitch, params Face[] portraits)
        {
            narrating = string.IsNullOrEmpty(who);
            speaker = narrating ? null : who.ToUpperInvariant(); text = line.ToUpperInvariant(); nameColor = whoColor; voicePitch = pitch;
            faces.Clear(); faces.AddRange(portraits);
            if (nameTex) Destroy(nameTex);
            nameTex = narrating ? null : PixelFont.Render(new[] { speaker }, 1, v => Color.Lerp(Color.white, whoColor, 0.35f + 0.65f * v), Ink);
            shown = 0; textTexChars = -1; showing = true;

            for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / 0.18f) { boxIn = t; yield return null; }
            boxIn = 1f;

            const float cps = 34f;
            float acc = 0f;
            yield return null;
            while (shown < text.Length)
            {
                if (Skippable && Pressed()) { shown = text.Length; break; }
                acc += Time.unscaledDeltaTime * cps;
                while (acc >= 1f && shown < text.Length)
                {
                    acc -= 1f;
                    char c = text[shown++];
                    if (c != ' ' && shown % 2 == 1) { voice.pitch = voicePitch * Random.Range(0.94f, 1.06f); voice.PlayOneShot(blip, 0.28f * Sfx.Volume); }
                    if (c is '.' or '!' or '?' or ',') acc -= c == ',' ? 3f : 6f;   // a beat on punctuation
                }
                yield return null;
            }
            float hold = 1.6f + text.Length * 0.035f;
            yield return null;
            for (float t = 0f; t < hold; t += Time.unscaledDeltaTime)
            {
                if (Skippable && Pressed()) break;
                yield return null;
            }
            Sfx.Play("title_swish", 0.25f, 1.6f, 0.05f);
            for (float t = 1f; t > 0f; t -= Time.unscaledDeltaTime / 0.14f) { boxIn = t; yield return null; }
            showing = false; boxIn = 0f;
        }

        /// <summary>Takes the box straight down (e.g. the speaker was knocked out mid-line); stop the Say coroutine too.</summary>
        public void Hide() { showing = false; boxIn = 0f; }

        static bool Pressed() => !PauseMenu.Blocking && (
            (Keyboard.current != null && (Keyboard.current.spaceKey.wasPressedThisFrame || Keyboard.current.enterKey.wasPressedThisFrame
                                          || Keyboard.current.jKey.wasPressedThisFrame || Keyboard.current.zKey.wasPressedThisFrame)) ||
            (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame) ||
            (Gamepad.current != null && (Gamepad.current.buttonSouth.wasPressedThisFrame || Gamepad.current.startButton.wasPressedThisFrame)));

        void OnGUI()
        {
            if (PauseMenu.IsOpen) return;   // IMGUI draws over UI Toolkit: keep the pause menu on top
            if (Event.current.type != EventType.Repaint) return;
            float u = Screen.height / VH, vw = Screen.width / u;
            var old = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(u, u, 1f));

            if (Bars > 0f)
            {
                float h = 18f * Bars;
                GUI.color = Color.black;
                GUI.DrawTexture(new Rect(0, 0, vw, h), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(0, VH - h, vw, h), Texture2D.whiteTexture);
            }

            if (showing && boxIn > 0f)
            {
                float k = Mathf.SmoothStep(0f, 1f, boxIn);
                float bw = Mathf.Min(300f, vw - 16f), bh = 50f;
                float bx = Mathf.Round((vw - bw) / 2f), by = Mathf.Round(VH - bh - 8f + (1f - k) * 12f);
                GUI.color = new Color(1f, 1f, 1f, k);
                Slice(frameTex, new Rect(bx, by, bw, bh), 4);

                // Portraits, side by side, in little gold frames.
                float px = bx + 6f;
                foreach (var f in faces)
                {
                    if (!f.sprite) continue;
                    var pr = new Rect(px, by + 6f, 38f, 38f);
                    Slice(portraitFrameTex, pr, 2);
                    var tr = f.sprite.rect;   // the full cell: textureRect is trimmed to the opaque pixels
                    var tex = f.sprite.texture;
                    var reg = f.region.width > 0f ? f.region : new Rect(0, 0, 1, 1);
                    var uv = new Rect((tr.x + reg.x * tr.width) / tex.width, (tr.y + reg.y * tr.height) / tex.height,
                                      reg.width * tr.width / tex.width, reg.height * tr.height / tex.height);
                    GUI.DrawTextureWithTexCoords(new Rect(pr.x + 2f, pr.y + 2f, 34f, 34f), tex, uv, true);
                    px += 41f;
                }

                // Name tab over the top edge.
                if (nameTex)
                {
                    float tw = nameTex.width + 8f;
                    var tab = new Rect(Mathf.Max(bx + 6f, px - 2f), by - 9f, tw, 14f);
                    Slice(tabTex, tab, 2);
                    GUI.DrawTexture(new Rect(tab.x + 4f, tab.y + 2f, nameTex.width, nameTex.height), nameTex);
                }

                // Text, typed out.
                float textX = px + 2f, textW = bx + bw - textX - 8f;
                if (textTexChars != shown)
                {
                    if (textTex) Destroy(textTex);
                    var lines = PixelFont.Wrap(text, Mathf.FloorToInt(textW) - 3);
                    // Wrap the whole line once, then cut the typed prefix out of it, so words never jump lines while typing.
                    var cut = new List<string>(); int left = shown;
                    foreach (var l in lines) { if (left <= 0) break; cut.Add(l.Substring(0, Mathf.Min(l.Length, left))); left -= l.Length + 1; }
                    if (cut.Count == 0) cut.Add(" ");
                    textTex = narrating
                        ? PixelFont.Render(cut.ToArray(), 1, v => Color.Lerp(Gold, Pink, v), Ink, centre: false, lineGap: 1)
                        : PixelFont.Render(cut.ToArray(), 1, v => Color.Lerp(Cream, CreamLow, v), Ink, centre: false, lineGap: 1);
                    textTexChars = shown;
                }
                if (textTex) GUI.DrawTexture(new Rect(textX, by + 7f, textTex.width, textTex.height), textTex);

                if (shown >= (text?.Length ?? 0))
                {
                    arrowBlink += Time.unscaledDeltaTime;
                    if (Mathf.Repeat(arrowBlink, 0.8f) < 0.5f)
                        GUI.DrawTexture(new Rect(bx + bw - 14f, by + bh - 13f + Mathf.Round(Mathf.Sin(arrowBlink * 6f)), arrowTex.width, arrowTex.height), arrowTex);
                }
            }

            if (Fade > 0f)
            {
                GUI.color = new Color(0f, 0f, 0f, Fade);
                GUI.DrawTexture(new Rect(0, 0, vw, VH), Texture2D.whiteTexture);
            }
            GUI.color = Color.white;
            GUI.matrix = old;
        }

        // Draws a 9-sliced pixel frame: corners fixed at `b` virtual pixels, edges and middle stretched.
        static void Slice(Texture2D t, Rect r, int b)
        {
            float n = t.width, c = b / n;
            float[] xs = { r.x, r.x + b, r.xMax - b, r.xMax }, ys = { r.y, r.y + b, r.yMax - b, r.yMax };
            float[] us = { 0f, c, 1f - c, 1f };
            for (int j = 0; j < 3; j++)
            for (int i = 0; i < 3; i++)
            {
                var dst = new Rect(xs[i], ys[j], xs[i + 1] - xs[i], ys[j + 1] - ys[j]);
                if (dst.width <= 0f || dst.height <= 0f) continue;
                var uv = new Rect(us[i], 1f - us[j + 1], us[i + 1] - us[i], us[j + 1] - us[j]);
                GUI.DrawTextureWithTexCoords(dst, t, uv, true);
            }
        }

        // A pixel frame texture: ink outline, a bright border, then (on the big frame) an ink line and a gold inner
        // highlight; notched corners. Every detail sits within the outer n/4 texels, which Slice keeps unstretched;
        // the middle is plain fill, so stretching it stays clean.
        static Texture2D Frame(int n, Color fill, Color border, Color highlight)
        {
            int b = n / 4;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            var px = new Color[n * n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                int ex = Mathf.Min(x, n - 1 - x), ey = Mathf.Min(y, n - 1 - y), e = Mathf.Min(ex, ey);
                Color c;
                if (ex == 0 && ey == 0) c = Color.clear;                     // notched corner
                else if (e == 0) c = Ink;
                else if (e == 1) c = border;
                else if (e == 2 && b > 3) c = Ink;
                else if (e == b - 1 && b > 3) c = Color.Lerp(fill, highlight, 0.3f);
                else c = fill;
                px[y * n + x] = c;
            }
            t.SetPixels(px); t.Apply(false);
            return t;
        }

        // A short square-wave blip with a fast decay: the "voice" of typed dialogue.
        static AudioClip MakeBlip()
        {
            const int sr = 44100; int n = sr / 22;
            var d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float sq = Mathf.Sin(2f * Mathf.PI * 660f * t) > 0f ? 1f : -1f;
                float tri = Mathf.PingPong(t * 1320f * 2f, 2f) - 1f;
                d[i] = (sq * 0.35f + tri * 0.65f) * Mathf.Exp(-t * 55f) * 0.5f;
            }
            var clip = AudioClip.Create("dialogue_blip", n, 1, sr, false);
            clip.SetData(d, 0);
            return clip;
        }
    }
}

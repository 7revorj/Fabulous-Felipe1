using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Ghastly
{
    /// <summary>
    /// Old-school fighting-game finishes, drawn in chunky generated pixel letters over the game.
    ///   KO(loser)        - Felipe wins: freeze-frame on the killing blow, slow motion as the camera pushes in on the beaten
    ///                      boss, the world sinks into a red vignette, a sunburst bursts and K . O . slam in one by one
    ///                      (white flash, squash, boom, shake). Then it clears away and the camera returns to Felipe.
    ///   GameOver(victim) - Felipe dies: freeze, slow motion on his fall as the world goes cold and dark, steel-blue
    ///                      GAME / OVER drop in letter by letter with a thud, a doom sting, PRESS ANY KEY; then fade to black.
    /// WaveManager yields on these. Everything runs on real time, so slow motion and hit-stop don't stretch it.
    /// Built by AgentScripts/FinishSetup.cs.
    /// </summary>
    public class FinishSequence : MonoBehaviour
    {
        [SerializeField] Material unlit;
        [SerializeField] int sortingOrder = 30000;
        [Header("K.O. (victory)")]
        [SerializeField] float koFreeze = 0.32f;
        [SerializeField] float koSlowScale = 0.22f;
        [SerializeField] float koZoomTo = 4.2f;
        [Tooltip("From the last letter landing until the K.O. clears.")]
        [SerializeField] float koHold = 2.2f;
        [Header("Game over (death)")]
        [SerializeField] float goFreeze = 0.22f;
        [SerializeField] float goSlowScale = 0.3f;
        [SerializeField] float goZoomTo = 3.4f;
        [Tooltip("Restart on its own after this long if nobody presses anything.")]
        [SerializeField] float goAutoContinue = 10f;

        public bool Playing { get; private set; }

        // ---------------------------------------------------------------- 11x13 chunky glyphs, rows top to bottom
        const int GlyphH = 13;
        static readonly Dictionary<char, string[]> Font = new()
        {
            ['K'] = new[] { "####...####", "####..####.", "####.####..", "########...", "#######....", "######.....", "######.....",
                            "#######....", "########...", "####.####..", "####..####.", "####...####", "####...####" },
            ['O'] = new[] { "..#######..", ".#########.", "####...####", "####...####", "####...####", "####...####", "####...####",
                            "####...####", "####...####", "####...####", "####...####", ".#########.", "..#######.." },
            ['G'] = new[] { "..#######..", ".#########.", "####...####", "####.......", "####.......", "####.......", "####..#####",
                            "####..#####", "####...####", "####...####", "####...####", ".#########.", "..#######.." },
            ['A'] = new[] { "..#######..", ".#########.", "####...####", "####...####", "####...####", "####...####", "###########",
                            "###########", "####...####", "####...####", "####...####", "####...####", "####...####" },
            ['M'] = new[] { "###.....###", "####...####", "#####.#####", "###########", "####.#.####", "####...####", "####...####",
                            "####...####", "####...####", "####...####", "####...####", "####...####", "####...####" },
            ['E'] = new[] { "###########", "###########", "####.......", "####.......", "####.......", "#########..", "#########..",
                            "####.......", "####.......", "####.......", "####.......", "###########", "###########" },
            ['V'] = new[] { "####...####", "####...####", "####...####", "####...####", "####...####", "####...####", "####...####",
                            ".####.####.", ".####.####.", "..#######..", "..#######..", "...#####...", "....###...." },
            ['R'] = new[] { "##########.", "###########", "####...####", "####...####", "####...####", "##########.", "#########..",
                            "####.####..", "####..####.", "####..####.", "####...####", "####...####", "####...####" },
            ['.'] = new[] { "....", "....", "....", "....", "....", "....", "....", "....", "....", "####", "####", "####", "####" },
        };

        // Five-step vertical ramps, top to bottom, plus outline.
        static readonly Color[] Fire = { new(1f, 0.98f, 0.78f), new(1f, 0.86f, 0.22f), new(1f, 0.55f, 0.08f), new(0.92f, 0.24f, 0.05f), new(0.66f, 0.07f, 0.04f) };
        static readonly Color FireOutline = new(0.13f, 0.01f, 0.02f, 1f), FireShade = new(0.35f, 0f, 0.02f);
        static readonly Color[] Steel = { new(0.96f, 0.98f, 1f), new(0.7f, 0.82f, 0.96f), new(0.45f, 0.55f, 0.82f), new(0.32f, 0.3f, 0.62f), new(0.22f, 0.14f, 0.42f) };
        static readonly Color SteelOutline = new(0.03f, 0.03f, 0.08f, 1f), SteelShade = new(0.05f, 0.03f, 0.15f);

        class Letter
        {
            public string[] rows; public int w; public bool dot;
            public Texture2D tex; public SpriteRenderer r, shadow;
            public float x, y;         // centre, in texels from the word's centre
            public float landAt;       // real seconds after the start
            public bool landed;
            public float flash;
        }

        Camera cam;
        CameraFollow follow;
        Transform word;
        readonly List<Letter> letters = new();
        readonly List<Object> made = new();
        SpriteRenderer tint, vignette, burst, flash, fade;
        float shake;
        Color[] ramp; Color outline, shade;
        bool slam;                 // letters zoom in (K.O.) or drop from above (GAME OVER)
        float letterHeight;
        string prompt;             // blinking line under GAME OVER
        float promptAlpha;

        void OnDestroy()
        {
            if (Playing) Time.timeScale = 1f;   // the scene reloaded mid-sequence (R): don't carry slow motion over
            foreach (var o in made) if (o) Destroy(o);
        }

        // ============================================================================================ K.O. (victory)

        /// <summary>Felipe beat the boss. Returns with the screen clear, normal speed and the camera back on Felipe.</summary>
        public IEnumerator KO(Transform loser)
        {
            Begin(loser, Fire, FireOutline, FireShade, slamIn: true, height: 0.27f);
            Layout(new[] { "K.O." }, new[] { koFreeze + 0.28f }, new[] { 0.18f, 0.2f, 0.12f });
            var returnTo = follow ? follow.Target : null;
            float startSize = cam.orthographicSize;
            float lastLand = Last.landAt, clearAt = lastLand + koHold, endAt = clearAt + 0.7f;
            Sfx.Play("ko_hit", 1f, 1f, 0f);
            Flash(0.9f);
            if (follow) { if (loser) follow.SetTarget(loser); follow.Shake(0.35f, 0.4f); }   // stays clamped: the push-in never shows past the stage
            var winner = StrikeVictoryPose();
            float slowEnd = koFreeze + 1.4f;

            for (float t = 0f; t < endAt; t += Time.unscaledDeltaTime)
            {
                Time.timeScale = t < koFreeze ? 0f : t < slowEnd ? koSlowScale : Mathf.Lerp(koSlowScale, 1f, Smooth((t - slowEnd) / 0.5f));
                if (winner && t >= slowEnd + 0.5f) { ReleaseWinner(winner); winner = null; }   // back to full speed: his hands again
                float out_ = Smooth((t - clearAt) / 0.6f);   // 0 -> 1 as it clears away
                cam.orthographicSize = Mathf.Lerp(Mathf.Lerp(startSize, koZoomTo, EaseOut((t - koFreeze) / 1.3f)), startSize, out_);
                if (out_ > 0f && follow && follow.Target != returnTo) follow.SetTarget(returnTo);

                Landings(t, dot => Sfx.Play(dot ? "title_drop" : "ko_slam", dot ? 0.8f : 1f, dot ? 0.7f : 1f, 0.03f), 1.6f, 0.45f);
                float dim = Smooth((t - koFreeze * 0.5f) / 0.9f) * (1f - out_);
                DrawLayers(t, new Color(0.32f, 0f, 0.03f, 0.32f * dim), 0.75f * dim, burstAt: letters[0].landAt - 0.04f,
                           burstColor: new Color(1f, 0.42f, 0.08f, 0.42f * (1f - out_)), fadeA: 0f);
                DrawWord(t, 0.2f, shineFrom: lastLand + 0.25f, exit: out_);
                yield return null;
            }
            if (winner) ReleaseWinner(winner);
            if (follow) follow.Clamped = true;
            Finish();
        }

        // Felipe throws his arms up for the K.O. and holds the pose through the slow motion (his controls wait).
        // Returns his controller if it was paused, for ReleaseWinner.
        static PlayerController StrikeVictoryPose()
        {
            var player = GameObject.FindWithTag("Player");
            if (!player || (player.TryGetComponent(out Health h) && h.IsDead)) return null;
            if (player.TryGetComponent(out TopDownMover mover)) mover.Stop();
            if (player.TryGetComponent(out CharacterAnimator anim)) anim.Victory();
            if (!player.TryGetComponent(out PlayerController pc) || !pc.enabled) return null;
            pc.enabled = false;
            return pc;
        }

        static void ReleaseWinner(PlayerController pc)
        {
            if (pc && !(pc.TryGetComponent(out Health h) && h.IsDead)) pc.enabled = true;
        }

        // ============================================================================================ GAME OVER (death)

        /// <summary>Felipe went down. Returns on a black screen when it's time to restart.</summary>
        public IEnumerator GameOver(Transform victim)
        {
            Begin(victim, Steel, SteelOutline, SteelShade, slamIn: false, height: 0.17f);
            float first = goFreeze + 0.85f;
            Layout(new[] { "GAME", "OVER" }, new[] { first, first + 0.75f }, new[] { 0.13f });
            float startSize = cam.orthographicSize;
            float lastLand = Last.landAt, promptAt = lastLand + 1f;
            float fadeAt = float.MaxValue, endAt = float.MaxValue;
            bool stung = false;
            Sfx.Play("ko_hit", 0.9f, 0.85f, 0f);
            Flash(0.6f);
            if (follow) { if (victim) follow.SetTarget(victim); follow.Shake(0.25f, 0.3f); }   // stays clamped: the push-in never shows past the stage
            prompt = "PRESS ANY KEY";

            for (float t = 0f; t < endAt; t += Time.unscaledDeltaTime)
            {
                float slowEnd = goFreeze + 1.8f;
                Time.timeScale = t < goFreeze ? 0f : t < slowEnd ? goSlowScale : Mathf.Lerp(goSlowScale, 1f, Smooth((t - slowEnd) / 0.8f));
                cam.orthographicSize = Mathf.Lerp(startSize, goZoomTo, EaseOut((t - goFreeze) / 2.2f));

                Landings(t, dot => Sfx.Play("ko_slam", 0.55f, 0.62f, 0.05f), 0.9f, 0f);
                if (!stung && t >= lastLand + 0.1f) { stung = true; Sfx.Play("gameover_sting", 1f, 1f, 0f); }

                if (fadeAt == float.MaxValue && t > promptAt && (AnyPressed() || t > promptAt + goAutoContinue))
                {
                    fadeAt = t; endAt = t + 0.9f;
                    Sfx.Play("title_start", 0.6f, 0.8f, 0f);
                }
                promptAlpha = t < promptAt ? 0f : (Mathf.Repeat(t - promptAt, 1f) < 0.62f ? 1f : 0.15f) * (1f - Smooth((t - fadeAt) / 0.3f));

                float dim = Smooth((t - goFreeze * 0.5f) / 1.4f);
                DrawLayers(t, new Color(0.02f, 0.03f, 0.1f, 0.6f * dim), 0.92f * dim, burstAt: float.MaxValue, burstColor: Color.clear,
                           fadeA: Smooth((t - fadeAt) / 0.8f));
                DrawWord(t, 0.2f, shineFrom: lastLand + 0.6f, exit: 0f);
                yield return null;
            }
            Time.timeScale = 1f;
            Finish();
        }

        void OnGUI()
        {
            if (!Playing || prompt == null || promptAlpha <= 0f) return;
            var st = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(Screen.height / 20f), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            var r = new Rect(0, Screen.height * 0.73f, Screen.width, Screen.height * 0.1f);
            GUI.color = new Color(0f, 0f, 0f, promptAlpha * 0.8f);
            GUI.Label(new Rect(r.x + 3, r.y + 3, r.width, r.height), prompt, st);
            GUI.color = new Color(0.85f, 0.9f, 1f, promptAlpha);
            GUI.Label(r, prompt, st);
            GUI.color = Color.white;
        }

        // ============================================================================================ shared

        Letter Last => letters[letters.Count - 1];

        void Begin(Transform focus, Color[] r, Color o, Color s, bool slamIn, float height)
        {
            Playing = true;
            cam = Camera.main;
            follow = cam ? cam.GetComponent<CameraFollow>() : null;
            ramp = r; outline = o; shade = s; slam = slamIn; letterHeight = height;
            prompt = null; promptAlpha = 0f; shake = 0f;
            Clear();
            var camT = cam.transform;
            tint = Quad("Finish Tint", camT, Square(), 0);
            vignette = Quad("Finish Vignette", camT, Vignette(), 1);
            burst = Quad("Finish Burst", camT, Sunburst(), 2);
            flash = Quad("Finish Flash", camT, Square(), 8);
            fade = Quad("Finish Fade", camT, Square(), 9);
            tint.color = vignette.color = burst.color = flash.color = fade.color = Color.clear;
            word = new GameObject("Finish Word").transform;
            word.SetParent(camT, false);
            made.Add(word.gameObject);
        }

        void Finish()
        {
            Clear();
            prompt = null;
            Playing = false;
        }

        void Clear()
        {
            foreach (var o in made) if (o) Destroy(o);
            made.Clear();
            letters.Clear();
        }

        // Lines of text, centred, one under another. Each line starts at its time; letters follow every `gaps[i]` seconds
        // (the last gap repeats).
        void Layout(string[] lines, float[] starts, float[] gaps)
        {
            const int lineGap = 3;
            float top = (lines.Length * (GlyphH + lineGap) - lineGap) / 2f;
            for (int li = 0; li < lines.Length; li++)
            {
                string line = lines[li];
                int total = -1; foreach (char c in line) total += Font[c][0].Length + 1;
                float cursor = -total / 2f, y = top - GlyphH / 2f - li * (GlyphH + lineGap), at = starts[li];
                for (int i = 0; i < line.Length; i++)
                {
                    var rows = Font[line[i]];
                    var l = new Letter { rows = rows, w = rows[0].Length, dot = line[i] == '.', landAt = at, y = y };
                    l.x = cursor + l.w / 2f;
                    cursor += l.w + 1;
                    at += gaps[Mathf.Min(i, gaps.Length - 1)];
                    l.tex = new Texture2D(l.w + 2, GlyphH + 2, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                    made.Add(l.tex);
                    var sprite = Sprite.Create(l.tex, new Rect(0, 0, l.w + 2, GlyphH + 2), new Vector2(0.5f, 0.5f), 1f);
                    made.Add(sprite);
                    l.r = Quad("Letter " + line[i], word, sprite, 5);
                    l.shadow = Quad("Shadow " + line[i], word, Silhouette(l), 4);
                    l.r.enabled = l.shadow.enabled = false;
                    letters.Add(l);
                }
            }
        }

        void Landings(float t, System.Action<bool> sound, float bigShake, float bigFlash)
        {
            foreach (var l in letters)
            {
                if (l.landed || t < l.landAt) continue;
                l.landed = true; l.flash = 1f;
                shake = Mathf.Max(shake, l.dot ? bigShake * 0.4f : bigShake);
                sound(l.dot);
                if (!l.dot && bigFlash > 0f) { Flash(l == letters[0] ? bigFlash : bigFlash * 0.65f); if (follow) follow.Shake(0.22f, 0.3f * Time.timeScale); }
            }
        }

        void DrawLayers(float t, Color tintColor, float vignetteA, float burstAt, Color burstColor, float fadeA)
        {
            float viewH = cam.orthographicSize * 2f, viewW = viewH * cam.aspect;
            Fit(tint, viewW, viewH); Fit(vignette, viewW, viewH); Fit(flash, viewW, viewH); Fit(fade, viewW, viewH);
            tint.color = tintColor;
            vignette.color = new Color(0f, 0f, 0f, vignetteA);
            flash.color = new Color(1f, 1f, 1f, Mathf.MoveTowards(flash.color.a, 0f, Time.unscaledDeltaTime * 4.5f));
            fade.color = new Color(0f, 0f, 0f, fadeA);

            float bu = (t - burstAt) / 0.35f;
            float bs = bu <= 0f ? 0f : bu < 1f ? Overshoot(bu) : 1f + 0.03f * Mathf.Sin(t * 3f);
            burst.transform.localScale = Vector3.one * (viewH * 1.5f * bs);
            burst.transform.localRotation = Quaternion.Euler(0f, 0f, -t * 14f);
            burst.transform.localPosition = new Vector3(0f, viewH * 0.08f, 10f);
            burstColor.a *= Mathf.Clamp01(bu * 3f);
            burst.color = burstColor;
        }

        void DrawWord(float t, float raise, float shineFrom, float exit)
        {
            float viewH = cam.orthographicSize * 2f;
            float dt = Time.unscaledDeltaTime;
            float unit = viewH * letterHeight / GlyphH;
            shake = Mathf.MoveTowards(shake, 0f, dt * 5f);
            word.localPosition = new Vector3(Random.Range(-1f, 1f) * shake * unit, viewH * raise + Random.Range(-1f, 1f) * shake * unit, 10f);
            word.localScale = Vector3.one * unit * (1f + exit * 0.6f);   // clearing away: swell and fade

            float shinePos = ((t - shineFrom) % 1.6f) / 1.6f * 70f - 20f;   // sweeps across the whole word, repeats
            foreach (var l in letters)
            {
                float fly = slam ? 0.13f : 0.26f;
                float u = (t - (l.landAt - fly)) / fly;
                if (u < 0f) { l.r.enabled = l.shadow.enabled = false; continue; }
                l.r.enabled = l.shadow.enabled = true;
                float a = t - l.landAt, yOff = 0f;
                Vector2 scale;
                if (u < 1f)
                {
                    if (slam) { float s = Mathf.Lerp(3.4f, 1f, u * u); scale = new Vector2(s, s); }
                    else { yOff = (1f - u * u) * 45f; scale = new Vector2(0.85f, 1.2f); }   // falling, stretched
                }
                else
                {
                    float sq = (slam ? 0.28f : 0.34f) * Mathf.Exp(-a * 9f) * Mathf.Cos(a * 30f);   // land with a squash, wobble back
                    scale = new Vector2(1f + sq, 1f - sq);
                    if (!slam) yOff = Mathf.Abs(Mathf.Sin(a * 14f)) * 2.2f * Mathf.Exp(-a * 7f);   // a little bounce
                    if (a > 0.6f) scale *= 1f + 0.02f * Mathf.Sin((t + l.x * 0.1f) * 5f);   // idle throb
                }
                float alpha = (slam ? Mathf.Clamp01(u * 1.5f) : 1f) * (1f - exit);
                float bob = u >= 1f && a > 0.6f ? Mathf.Sin(t * 4f + l.x * 0.35f) * 0.25f : 0f;
                l.r.transform.localPosition = new Vector3(l.x, l.y + yOff + bob, 0f);
                l.r.transform.localScale = new Vector3(scale.x, scale.y, 1f);
                l.shadow.transform.localPosition = new Vector3(l.x + 0.9f, l.y + yOff + bob - 0.9f, 0.01f);
                l.shadow.transform.localScale = l.r.transform.localScale;
                l.r.color = l.shadow.color = new Color(1f, 1f, 1f, alpha);
                l.flash = Mathf.MoveTowards(l.flash, 0f, dt * 6f);
                Paint(l, t > shineFrom ? shinePos - (l.x + 25f) - (l.y * 0.7f) : -99f);
            }
        }

        // Repaint a letter: stepped gradient, bevel, dark outline, a diagonal shine band and a white impact flash.
        void Paint(Letter l, float shine)
        {
            int tw = l.w + 2, th = GlyphH + 2;
            var px = new Color32[tw * th];
            for (int y = 0; y < th; y++)
            for (int x = 0; x < tw; x++)
            {
                int gx = x - 1, gy = GlyphH - y;   // glyph coords, rows from the top
                Color c;
                if (In(l, gx, gy))
                {
                    float v = gy / (float)(GlyphH - 1);
                    c = ramp[v < 0.16f ? 0 : v < 0.42f ? 1 : v < 0.66f ? 2 : v < 0.86f ? 3 : 4];
                    if (!In(l, gx, gy - 1) || !In(l, gx - 1, gy)) c = Color.Lerp(c, Color.white, 0.45f);   // lit edge
                    else if (!In(l, gx, gy + 1) || !In(l, gx + 1, gy)) c = Color.Lerp(c, shade, 0.45f);   // shaded edge
                    float d = gx + gy * 0.7f - shine;
                    if (d > -1.3f && d < 1.3f) c = Color.Lerp(c, Color.white, 0.75f);
                    c = Color.Lerp(c, Color.white, l.flash);
                }
                else if (Near(l, gx, gy)) c = Color.Lerp(outline, Color.white, l.flash * 0.8f);
                else c = Color.clear;
                px[y * tw + x] = c;
            }
            l.tex.SetPixels32(px);
            l.tex.Apply(false);
        }

        static bool In(Letter l, int gx, int gy) => gx >= 0 && gy >= 0 && gx < l.w && gy < GlyphH && l.rows[gy][gx] == '#';
        static bool Near(Letter l, int gx, int gy)
        {
            for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
                if (In(l, gx + dx, gy + dy)) return true;
            return false;
        }

        SpriteRenderer Quad(string name, Transform parent, Sprite s, int order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, 0f, 10f);
            var r = go.AddComponent<SpriteRenderer>();
            r.sprite = s;
            r.sortingOrder = sortingOrder + order;
            if (unlit) r.sharedMaterial = unlit;
            made.Add(go);
            return r;
        }

        static void Fit(SpriteRenderer r, float w, float h) => r.transform.localScale = new Vector3(w * 1.1f, h * 1.1f, 1f);

        void Flash(float a) { if (flash) flash.color = new Color(1f, 1f, 1f, Mathf.Max(flash.color.a, a)); }

        Sprite Square()
        {
            var t = new Texture2D(4, 4) { filterMode = FilterMode.Point };
            var px = new Color32[16]; for (int i = 0; i < 16; i++) px[i] = Color.white;
            t.SetPixels32(px); t.Apply();
            return Keep(t, Sprite.Create(t, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 4f));
        }

        Sprite Vignette()
        {
            const int n = 96;
            var t = new Texture2D(n, n) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color[n * n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                px[y * n + x] = new Color(1f, 1f, 1f, Smooth((Mathf.Sqrt(dx * dx + dy * dy) - 0.45f) / 0.75f));
            }
            t.SetPixels(px); t.Apply();
            return Keep(t, Sprite.Create(t, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), n));
        }

        Sprite Sunburst()
        {
            const int n = 256, rays = 18;
            var t = new Texture2D(n, n) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color[n * n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float a = (Mathf.Atan2(dy, dx) / (Mathf.PI * 2f) + 1f) * rays;
                float ray = Mathf.Clamp01((0.5f - Mathf.Abs(a - Mathf.Floor(a) - 0.5f)) * 6f - 0.9f);   // soft-edged wedges
                px[y * n + x] = new Color(1f, 1f, 1f, ray * Mathf.Clamp01(1f - r) * Mathf.Clamp01(r * 4f));
            }
            t.SetPixels(px); t.Apply();
            return Keep(t, Sprite.Create(t, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), n));
        }

        // The letter's whole shape (fill + outline) in a dark drop-shadow colour.
        Sprite Silhouette(Letter l)
        {
            int tw = l.w + 2, th = GlyphH + 2;
            var t = new Texture2D(tw, th, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[tw * th];
            Color sc = outline; sc.a = 0.85f;
            for (int y = 0; y < th; y++)
            for (int x = 0; x < tw; x++)
                px[y * tw + x] = Near(l, x - 1, GlyphH - y) ? sc : Color.clear;
            t.SetPixels32(px); t.Apply();
            return Keep(t, Sprite.Create(t, new Rect(0, 0, tw, th), new Vector2(0.5f, 0.5f), 1f));
        }

        Sprite Keep(Texture2D t, Sprite s) { made.Add(t); made.Add(s); return s; }

        static bool AnyPressed() =>
            (Keyboard.current != null && Keyboard.current.anyKey.wasPressedThisFrame) ||
            (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame) ||
            (Gamepad.current != null && (Gamepad.current.buttonSouth.wasPressedThisFrame || Gamepad.current.startButton.wasPressedThisFrame));

        static float Smooth(float u) { u = Mathf.Clamp01(u); return u * u * (3f - 2f * u); }
        static float EaseOut(float u) { u = Mathf.Clamp01(u); return 1f - (1f - u) * (1f - u) * (1f - u); }
        static float Overshoot(float u) { u = Mathf.Clamp01(u); const float s = 2.2f; u -= 1f; return u * u * ((s + 1f) * u + s) + 1f; }
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Ghastly
{
    /// <summary>
    /// The disco ball power-up: Felipe can't be hurt for 8.5 seconds. A mirror ball lowers in at the top of the
    /// screen and swings coloured beams down over the floor (lighting it where they land) while its reflections drift
    /// across the room, and Felipe shines: a rainbow glow, sparkles and a shimmering tint. A timer bar sits under
    /// his HP, and a disco song (music_fever) plays over the level music until it's over. Picking up another ball
    /// restarts the clock. Built entirely in code; added to the player by
    /// HealthPickup and removes itself when the time is up.
    /// </summary>
    public class DiscoFever : MonoBehaviour
    {
        public const float Duration = 8.5f;
        const float DropIn = 0.6f, RiseOut = 0.6f, Bpm = 124f;
        const int Order = 15000;   // above the world (characters y-sort around ±1000), under the HUD

        static readonly Color[] Palette =
        {
            new(1f, 0.3f, 0.75f), new(0.3f, 0.9f, 1f), new(1f, 0.86f, 0.3f), new(0.65f, 0.4f, 1f), new(0.4f, 1f, 0.55f),
        };

        public static void Activate(Health player)
        {
            if (!player || player.IsDead) return;
            player.Shield(Duration);
            if (!player.TryGetComponent(out DiscoFever f)) f = player.gameObject.AddComponent<DiscoFever>();
            f.Begin();
        }

        class Beam { public SpriteRenderer cone; public Light2D spot; public float phase, speed, swing, baseAngle; public Color color; }
        class Mote { public SpriteRenderer sr; public Vector2 at; public float speed, phase; }
        class Sparkle { public SpriteRenderer sr; public float born, life, size; }

        Health health;
        Camera cam;
        Transform rig;
        SpriteRenderer ball, line, halo, bodyRenderer;
        HitFlash flash;
        Color bodyBase = Color.white;
        Light2D bodyLight;
        Sprite[] frames;
        readonly List<Beam> beams = new();
        readonly List<Mote> motes = new();
        readonly List<Sparkle> sparkles = new();
        float started, endedAt, nextSparkle, nextBeat;
        bool ending;
        GUIStyle label;

        void Begin()
        {
            health = GetComponent<Health>();
            if (!rig || ending) started = Time.time;   // a second ball while it's up just restarts the clock
            ending = false;
            nextBeat = Time.time;
            if (!rig) Build();
            Music.Overlay("music_fever", 0.25f);   // the level music dips underneath; a second ball keeps the song going
            Sfx.Play("title_drop", 0.6f, 1.1f, 0f);
            Sfx.Play("glass_clink", 0.8f, 1.3f);
        }

        // ------------------------------------------------------------------ build

        void Build()
        {
            cam = Camera.main;
            frames = LoadFrames();

            rig = new GameObject("DiscoFever").transform;
            if (cam) { rig.SetParent(cam.transform, false); rig.localPosition = new Vector3(0f, 0f, -cam.transform.position.z); }

            halo = Quad(rig, "Halo", Tex.Glow, new Color(1f, 1f, 1f, 0.35f), Order);
            halo.transform.localScale = Vector3.one * 4.5f;
            line = Quad(rig, "Line", Tex.Square, new Color(0.75f, 0.75f, 0.8f, 1f), Order + 1);
            ball = Quad(rig, "Ball", frames.Length > 0 ? frames[0] : null, Color.white, Order + 2);
            ball.transform.localScale = Vector3.one * 3f;

            for (int i = 0; i < 6; i++)
            {
                var b = new Beam
                {
                    color = Palette[i % Palette.Length],
                    baseAngle = Mathf.Lerp(-55f, 55f, i / 5f),
                    swing = UnityEngine.Random.Range(18f, 30f),
                    speed = UnityEngine.Random.Range(0.8f, 1.4f) * (i % 2 == 0 ? 1f : -1f),
                    phase = UnityEngine.Random.value * 6.28f,
                };
                b.cone = Quad(rig, "Beam", Tex.Cone, b.color, Order - 1);
                var lg = new GameObject("FloorLight");
                lg.transform.SetParent(rig, false);
                b.spot = lg.AddComponent<Light2D>();
                b.spot.lightType = Light2D.LightType.Point;
                b.spot.color = b.color;
                b.spot.pointLightOuterRadius = 1.8f;
                b.spot.pointLightInnerRadius = 0.2f;
                b.spot.intensity = 0f;
                beams.Add(b);
            }

            for (int i = 0; i < 26; i++)
            {
                var m = new Mote
                {
                    at = new Vector2(UnityEngine.Random.value, UnityEngine.Random.value),
                    speed = UnityEngine.Random.Range(0.05f, 0.12f),
                    phase = UnityEngine.Random.value * 6.28f,
                };
                m.sr = Quad(rig, "Reflection", Tex.Dot, Palette[i % Palette.Length], Order - 2);
                m.sr.transform.localScale = Vector3.one * UnityEngine.Random.Range(0.12f, 0.22f);
                motes.Add(m);
            }

            // Felipe's own shine.
            var bl = new GameObject("DiscoGlow");
            bl.transform.SetParent(transform, false);
            bl.transform.localPosition = new Vector3(0f, 0.5f, 0f);
            bodyLight = bl.AddComponent<Light2D>();
            bodyLight.lightType = Light2D.LightType.Point;
            bodyLight.pointLightOuterRadius = 2.2f;
            bodyLight.pointLightInnerRadius = 0.3f;
            bodyLight.intensity = 1.3f;

            flash = GetComponent<HitFlash>();
            if (flash) bodyBase = flash.BaseColor;
            else if ((bodyRenderer = GetComponentInChildren<SpriteRenderer>())) bodyBase = bodyRenderer.color;
        }

        static Sprite[] LoadFrames()
        {
            var list = new List<Sprite>();
            for (int i = 0; ; i++) { var s = Resources.Load<Sprite>("UI/Pickup_DiscoBall_" + i); if (!s) break; list.Add(s); }
            return list.ToArray();
        }

        static SpriteRenderer Quad(Transform parent, string name, Sprite sprite, Color color, int order)
        {
            var sr = new GameObject(name).AddComponent<SpriteRenderer>();
            sr.transform.SetParent(parent, false);
            sr.sprite = sprite; sr.color = color; sr.sortingOrder = order;
            sr.sharedMaterial = Tex.Unlit;   // the lights shine whatever the room's ambient
            return sr;
        }

        // ------------------------------------------------------------------ run

        void Update()
        {
            float t = Time.time - started, left = health ? health.ShieldLeft : 0f;
            if (!health || health.IsDead) left = 0f;
            if (left <= 0f && !ending) { ending = true; endedAt = Time.time; Sfx.Play("title_whoosh", 0.4f, 1.2f, 0f); Music.EndOverlay(1f); }

            // The ball lowers in, hangs and turns; when the time is up it's pulled back up and everything goes.
            float half = cam ? cam.orthographicSize : 5f, halfW = half * (cam ? cam.aspect : 16f / 9f);
            float inT = Mathf.Clamp01(t / DropIn), outT = ending ? Mathf.Clamp01((Time.time - endedAt) / RiseOut) : 0f;
            float hang = half - 2.9f, hidden = half + 1f;
            float y = Mathf.Lerp(hidden, hang, EaseOut(inT)) + Mathf.Lerp(0f, hidden - hang, outT * outT) + Mathf.Sin(t * 1.7f) * 0.05f;
            float fade = inT * (1f - outT);
            ball.transform.localPosition = new Vector3(0f, y, 0f);
            if (frames.Length > 0) ball.sprite = frames[(int)(t * 10f) % frames.Length];
            Vector3 centre = new(0f, y + 1f, 0f);   // the ball's middle (sprite pivot is its bottom)
            halo.transform.localPosition = centre;
            halo.color = new Color(1f, 1f, 1f, 0.3f * fade * (0.85f + 0.15f * Mathf.Sin(t * 13f)));
            float lineBottom = y + 2.2f;
            line.transform.localPosition = new Vector3(0f, (lineBottom + half + 0.5f) * 0.5f, 0f);
            line.transform.localScale = new Vector3(0.05f, Mathf.Max(0f, half + 0.5f - lineBottom), 1f);

            // Running out: the lights stutter for the last two seconds.
            float warn = left < 2f && !ending ? (Mathf.Repeat(Time.time * 6f, 1f) < 0.7f ? 1f : 0.35f) : 1f;

            float floorY = -half + 1.2f;
            foreach (var b in beams)
            {
                float ang = b.baseAngle + Mathf.Sin(t * b.speed + b.phase) * b.swing;
                float len = (centre.y - floorY) / Mathf.Cos(ang * Mathf.Deg2Rad);
                b.cone.transform.localPosition = centre;
                b.cone.transform.localRotation = Quaternion.Euler(0f, 0f, ang);
                b.cone.transform.localScale = new Vector3(len * 0.28f, len, 1f);
                var c = b.color; c.a = 0.2f * fade * warn * (0.8f + 0.2f * Mathf.Sin(t * 9f + b.phase)); b.cone.color = c;
                var end = centre + Quaternion.Euler(0f, 0f, ang) * Vector3.down * len;
                b.spot.transform.localPosition = new Vector3(end.x, end.y, 0f);
                b.spot.intensity = 1.5f * fade * warn;
            }

            foreach (var m in motes)
            {
                m.at.x = Mathf.Repeat(m.at.x + m.speed * Time.deltaTime * 0.5f, 1f);   // the reflections sweep round the room as it turns
                m.sr.transform.localPosition = new Vector3((m.at.x * 2f - 1f) * halfW * 1.05f, Mathf.Lerp(-half, hang + 0.5f, m.at.y), 0f);
                var c = m.sr.color; c.a = fade * warn * Mathf.Clamp01(0.45f + 0.55f * Mathf.Sin(t * 5f + m.phase)); m.sr.color = c;
            }

            // Felipe shines: a rainbow glow, a shimmering tint and sparkles popping around him.
            var hue = Color.HSVToRGB(Mathf.Repeat(t * 0.6f, 1f), 0.6f, 1f);
            if (bodyLight) { bodyLight.color = hue; bodyLight.intensity = 1.3f * fade * warn; }
            var tint = Color.Lerp(bodyBase, hue, 0.35f * fade * (0.6f + 0.4f * Mathf.Sin(t * 14f)));
            if (flash) flash.BaseColor = tint;
            else if (bodyRenderer) bodyRenderer.color = tint;

            if (!ending && Time.time >= nextSparkle)
            {
                nextSparkle = Time.time + 0.05f;
                var s = new Sparkle { born = Time.time, life = UnityEngine.Random.Range(0.3f, 0.55f), size = UnityEngine.Random.Range(0.25f, 0.45f) };
                s.sr = Quad(transform, "Sparkle", Tex.Star, UnityEngine.Random.value < 0.5f ? Color.white : Palette[UnityEngine.Random.Range(0, Palette.Length)], 200);
                s.sr.transform.localPosition = new Vector3(UnityEngine.Random.Range(-0.55f, 0.55f), UnityEngine.Random.Range(-0.3f, 1.4f), 0f);
                sparkles.Add(s);
            }
            for (int i = sparkles.Count - 1; i >= 0; i--)
            {
                var s = sparkles[i];
                float u = (Time.time - s.born) / s.life;
                if (u >= 1f || !s.sr) { if (s.sr) Destroy(s.sr.gameObject); sparkles.RemoveAt(i); continue; }
                float k = Mathf.Sin(u * Mathf.PI);
                s.sr.transform.localScale = Vector3.one * s.size * k;
                s.sr.transform.localRotation = Quaternion.Euler(0f, 0f, u * 90f);
            }

            // The song carries the beat; in the last two seconds a tick on it warns that the fever is running out.
            if (!ending && Time.time >= nextBeat) { nextBeat += 60f / Bpm; if (left < 2f) Sfx.Play("strobe_tick", 0.35f, 1.2f, 0.02f); }

            if (ending && outT >= 1f) Finish();
        }

        static float EaseOut(float x) => 1f - (1f - x) * (1f - x) * (1f - x);

        void Finish()
        {
            if (flash) flash.BaseColor = bodyBase;
            else if (bodyRenderer) bodyRenderer.color = bodyBase;
            Destroy(this);
        }

        void OnDestroy()
        {
            Music.EndOverlay(0.5f);   // already fading if it ran out; this covers Felipe or the scene going first
            if (rig) Destroy(rig.gameObject);
            if (bodyLight) Destroy(bodyLight.gameObject);
            foreach (var s in sparkles) if (s.sr) Destroy(s.sr.gameObject);
        }

        // A draining rainbow bar under the HP readout.
        void OnGUI()
        {
            if (PauseMenu.IsOpen) return;   // IMGUI draws over UI Toolkit: keep the pause menu on top
            if (!health || ending) return;
            float left = health.ShieldLeft, frac = left / Duration;
            label ??= new GUIStyle(GUI.skin.label) { fontSize = 14, fontStyle = FontStyle.Bold };
            float x = 16f, y = 68f, w = 260f;
            bool blink = left < 2f && Mathf.Repeat(Time.time * 6f, 1f) > 0.7f;
            GUI.color = new Color(0f, 0f, 0f, 0.6f);
            GUI.DrawTexture(new Rect(x, y, w, 10f), Texture2D.whiteTexture);
            GUI.color = blink ? Color.white : Color.HSVToRGB(Mathf.Repeat(Time.time * 0.6f, 1f), 0.55f, 1f);
            GUI.DrawTexture(new Rect(x + 2f, y + 2f, (w - 4f) * frac, 6f), Texture2D.whiteTexture);
            GUI.Label(new Rect(x, y + 10f, 300f, 22f), $"DISCO FEVER  {left:0.0}s", label);
            GUI.color = Color.white;
        }

        // ------------------------------------------------------------------ sprites, made once

        static class Tex
        {
            static Sprite square, cone, glow, dot, star;
            static Material unlit;

            [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
            static void Reset() { square = cone = glow = dot = star = null; unlit = null; }

            public static Material Unlit => unlit ? unlit : unlit = new Material(
                Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default") ?? Shader.Find("Sprites/Default"));
            public static Sprite Square => square ? square : square = Make(4, 4, new Vector2(0.5f, 0.5f), (u, v) => 1f);
            // A light cone hanging from its tip (pivot top-centre), 1 unit wide at the bottom and 1 unit long.
            public static Sprite Cone => cone ? cone : cone = Make(64, 64, new Vector2(0.5f, 1f), (u, v) =>
            {
                float spread = Mathf.Lerp(0.04f, 1f, 1f - v);        // narrow at the ball, wide at the floor
                float x = Mathf.Abs(u - 0.5f) * 2f / spread;
                if (x >= 1f) return 0f;
                float core = Mathf.Exp(-x * x * 3f) * (1f - x);
                return core * Mathf.Lerp(0.55f, 1f, v);               // brightest near the ball
            });
            public static Sprite Glow => glow ? glow : glow = Make(64, 64, new Vector2(0.5f, 0.5f), (u, v) =>
            {
                float d = Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f)) * 2f;
                return Mathf.Clamp01(1f - d) * Mathf.Clamp01(1f - d);
            });
            public static Sprite Dot => dot ? dot : dot = Make(8, 8, new Vector2(0.5f, 0.5f), (u, v) =>
                Mathf.Clamp01(1f - Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f)) * 2f));
            // A four-pointed twinkle.
            public static Sprite Star => star ? star : star = Make(32, 32, new Vector2(0.5f, 0.5f), (u, v) =>
            {
                float x = Mathf.Abs(u - 0.5f) * 2f, y = Mathf.Abs(v - 0.5f) * 2f;
                float arms = Mathf.Max(Mathf.Clamp01(1f - x * 6f - y), Mathf.Clamp01(1f - y * 6f - x));
                float core = Mathf.Clamp01(1f - Mathf.Sqrt(x * x + y * y) * 3f);
                return Mathf.Max(arms, core);
            });

            static Sprite Make(int w, int h, Vector2 pivot, Func<float, float, float> alpha)
            {
                var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
                var px = new Color32[w * h];
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                        px[y * w + x] = new Color32(255, 255, 255, (byte)(255 * Mathf.Clamp01(alpha((x + 0.5f) / w, (y + 0.5f) / h))));
                t.SetPixels32(px); t.Apply();
                return Sprite.Create(t, new Rect(0, 0, w, h), pivot, w);
            }
        }
    }
}

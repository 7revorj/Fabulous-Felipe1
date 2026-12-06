using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Random = UnityEngine.Random;

namespace Ghastly
{
    // The thunderstorm: lightning strikes on a random timer (or on cue), each a main flash plus one or two quick
    // re-flickers, every one of them passed through a hard limiter (no more than 3 flashes in any one second, and
    // never closer than 1/3 s apart). The windows flare white-violet and throw long slanted window-shaped shafts
    // across the floor (translucent unlit quads + a freeform Light2D each); the global light spikes, then the room
    // sinks a little darker than before. The Thunder event follows 0.3-1.5 s later.
    public partial class ManorAtmosphere
    {
        const float MinFlashGap = 1f / MaxFlashesPerSecond + 0.01f;
        const float Attack = 0.03f;

        struct Pulse { public float at, strength, decay; public bool started; }
        readonly List<Pulse> pulses = new();
        readonly Queue<float> flashTimes = new();
        readonly List<Vector2> thunderDue = new();   // x = when, y = delay
        float lastFlash = -10f, nextStrike, afterDark, flickerNext, flicker = 1f;
        bool strikeQueued;

        sealed class Pane
        {
            public Window w;
            public Vector2[] patch;       // 4 corners on the floor: near-left, near-right, far-left, far-right
            public Light2D shaft, wallLight;
        }
        readonly List<Pane> panes = new();
        ManorBatch glowBatch, shaftBatch, beamBatch, veilBatch;
        const int ShaftRows = 6;

        /// <summary>Gust strength (0..~1.5), kicked up by each thunderclap: sways chandeliers, stirs cobwebs and dust.</summary>
        float gust;

        void BuildStorm()
        {
            var winMat = Own(ManorFxKit.Mat(glowShader, "Manor Windows", ManorFxKit.Windows(), true));
            var whiteAdd = Own(ManorFxKit.Mat(glowShader, "Manor Beams", Texture2D.whiteTexture, true));
            var whiteAlpha = Own(ManorFxKit.Mat(glowShader, "Manor Veil", Texture2D.whiteTexture, false));
            glowBatch = Batch("Window Glow", winMat, windowOrder);
            shaftBatch = Batch("Window Shafts", winMat, shaftOrder);
            beamBatch = Batch("Window Beams", whiteAdd, beamOrder);
            veilBatch = Batch("Lightning Veil", whiteAlpha, veilOrder);

            foreach (var w in windows)
            {
                var p = new Pane { w = w, patch = ShaftPatch(w) };
                p.shaft = NewLight("Shaft Light", Light2D.LightType.Freeform, lightningColor);
                Vector2 o = (p.patch[0] + p.patch[1] + p.patch[2] + p.patch[3]) * 0.25f;
                p.shaft.transform.position = o;
                p.shaft.SetShapePath(new Vector3[] { p.patch[0] - o, p.patch[2] - o, p.patch[3] - o, p.patch[1] - o });
                p.shaft.shapeLightFalloffSize = 0.7f;
                p.shaft.falloffIntensity = 0.5f;
                p.wallLight = NewLight("Window Light", Light2D.LightType.Point, lightningColor);
                p.wallLight.transform.position = w.center;
                p.wallLight.pointLightInnerRadius = Mathf.Max(w.size.x, w.size.y) * 0.4f;
                p.wallLight.pointLightOuterRadius = Mathf.Max(w.size.x, w.size.y) * 1.9f;
                p.wallLight.falloffIntensity = 0.6f;
                panes.Add(p);
            }
        }

        /// <summary>The floor patch a window throws: from the wall line under it, out across the floor, leaning
        /// sideways and spreading. Higher windows throw longer patches.</summary>
        Vector2[] ShaftPatch(Window w)
        {
            float len = shaftLength * Mathf.Clamp((w.center.y - wallY) / 2.6f, 0.6f, 1.6f);
            len = Mathf.Min(len, wallY - level.yMin - 0.2f);
            float nearW = w.size.x * 1.05f, farW = w.size.x * (w.rose ? 1.8f : 1.55f);
            float y0 = wallY - 0.1f, y1 = y0 - len, x1 = w.center.x + shaftSlant * len;
            return new[]
            {
                new Vector2(w.center.x - nearW * 0.5f, y0), new Vector2(w.center.x + nearW * 0.5f, y0),
                new Vector2(x1 - farW * 0.5f, y1), new Vector2(x1 + farW * 0.5f, y1),
            };
        }

        bool CanFlash()
        {
            while (flashTimes.Count > 0 && now - flashTimes.Peek() >= 1f) flashTimes.Dequeue();
            return now - lastFlash >= MinFlashGap && flashTimes.Count < MaxFlashesPerSecond;
        }

        void MarkFlash() { flashTimes.Enqueue(now); lastFlash = now; }

        void BeginStrike()
        {
            strikeQueued = false;
            float delay = Random.Range(thunderDelay.x, thunderDelay.y);
            float near = 1f - Mathf.InverseLerp(thunderDelay.x, thunderDelay.y, delay);
            float s = Mathf.Lerp(0.6f, 1f, near);
            MarkFlash();
            pulses.Add(new Pulse { at = now, strength = s, decay = 0.2f, started = true });
            // One or two quick re-flickers, each at least a limiter gap after the last.
            int extra = Random.Range(1, 3);
            float t = now;
            for (int i = 0; i < extra; i++)
            {
                t += Random.Range(MinFlashGap + 0.02f, 0.6f);
                pulses.Add(new Pulse { at = t, strength = s * Random.Range(0.4f, 0.75f), decay = 0.11f });
            }
            thunderDue.Add(new Vector2(now + delay, delay));
            afterDark = 1f;
        }

        void UpdateStorm()
        {
            float calmK = Mathf.Lerp(1f, 0.35f, calm01);
            if (now >= nextStrike)
            {
                strikeQueued = true;
                nextStrike = now + Random.Range(strikeInterval.x, strikeInterval.y) * Mathf.Lerp(1f, 1.8f, calm01);
            }
            if (strikeQueued && CanFlash()) BeginStrike();

            // Envelope: the brightest live pulse. A re-flicker only fires if the limiter allows it, otherwise it's dropped.
            float level = 0f;
            for (int i = pulses.Count - 1; i >= 0; i--)
            {
                var p = pulses[i];
                if (!p.started)
                {
                    if (now < p.at) continue;
                    if (!CanFlash()) { pulses.RemoveAt(i); continue; }
                    MarkFlash();
                    p.started = true;
                    p.at = now;
                    pulses[i] = p;
                }
                float t = now - p.at;
                float v = t < Attack ? t / Attack : Mathf.Exp(-(t - Attack) / p.decay);
                if (t > Attack && v < 0.004f) { pulses.RemoveAt(i); continue; }
                level = Mathf.Max(level, v * p.strength);
            }
            LightningLevel = level * Mathf.Clamp01(LightningIntensity) * calmK;
            afterDark = Mathf.MoveTowards(afterDark, 0f, dt / 2.2f);

            // Thunder: the audio cue (always sent, even with flashes turned off), a gust, and maybe bats.
            for (int i = thunderDue.Count - 1; i >= 0; i--)
            {
                if (now < thunderDue[i].x) continue;
                float delay = thunderDue[i].y;
                thunderDue.RemoveAt(i);
                float near = 1f - Mathf.InverseLerp(thunderDelay.x, thunderDelay.y, delay);
                gust = Mathf.Max(gust, Mathf.Lerp(0.6f, 1.4f, near) * calmK);
                foreach (var c in candles) c.vel += Random.Range(-1f, 1f) * 14f * near * calmK;
                Thunder?.Invoke(delay);
                if (calm01 < 0.5f && Random.value < batChanceOnThunder) RoostBurst(Random.Range(5, 10));
            }
            gust = Mathf.MoveTowards(gust, 0f, dt * 0.35f);

            // The mirrors stutter while the lightning is up: a few steps, gentle depth (not a flash of its own).
            if (now >= flickerNext) { flickerNext = now + Random.Range(0.06f, 0.11f); flicker = Random.Range(0.55f, 1f); }

            DrawWindows();
        }

        void DrawWindows()
        {
            glowBatch.Clear(); shaftBatch.Clear(); beamBatch.Clear(); veilBatch.Clear();
            Rect view = View(4f);
            float moon = moonlight * Mathf.Lerp(1f, 0.6f, calm01);
            float L = LightningLevel;
            Color flash = lightningColor, cold = moonColor;
            foreach (var p in panes)
            {
                var w = p.w;
                Rect area = Rect.MinMaxRect(Mathf.Min(w.center.x - w.size.x, p.patch[2].x) - 1f, p.patch[2].y - 1f,
                    Mathf.Max(w.center.x + w.size.x, p.patch[3].x) + 1f, w.center.y + w.size.y);
                bool vis = view.Overlaps(area);
                p.shaft.enabled = vis && (moon > 0.001f || L > 0.001f);
                p.wallLight.enabled = p.shaft.enabled;
                if (!vis) continue;
                Rect uv = w.rose ? ManorFxKit.RoseUV : ManorFxKit.LancetUV;

                // The glass itself: a cold glow between strikes, flaring white-violet.
                Color g = cold * (0.06f + moon * 0.8f) + flash * (L * 1.6f);
                g.a = 1f;
                Vector2 h = w.size * 0.5f;
                glowBatch.Quad(w.center + new Vector2(-h.x, -h.y), w.center + new Vector2(h.x, -h.y), w.center + new Vector2(-h.x, h.y), w.center + new Vector2(h.x, h.y),
                    new(uv.xMin, uv.yMin), new(uv.xMax, uv.yMin), new(uv.xMin, uv.yMax), new(uv.xMax, uv.yMax), g, g, g, g);
                // A soft bloom around the frame when lit.
                if (L > 0.01f)
                {
                    Color b = flash * (L * 0.35f); b.a = 1f;
                    Vector2 bh = h * 1.35f;
                    glowBatch.Quad(w.center + new Vector2(-bh.x, -bh.y), w.center + new Vector2(bh.x, -bh.y), w.center + new Vector2(-bh.x, bh.y), w.center + new Vector2(bh.x, bh.y),
                        new(uv.xMin, uv.yMin), new(uv.xMax, uv.yMin), new(uv.xMin, uv.yMax), new(uv.xMax, uv.yMax), b, b, b, b);
                }

                // The shaft on the floor: the window's own pattern, stretched and leaning; brightest near the wall.
                float k = moon * 0.3f + L * 1.25f;
                if (k > 0.002f)
                {
                    for (int r = 0; r < ShaftRows; r++)
                    {
                        float f0 = r / (float)ShaftRows, f1 = (r + 1) / (float)ShaftRows;
                        Vector2 l0 = Vector2.Lerp(p.patch[0], p.patch[2], f0), r0 = Vector2.Lerp(p.patch[1], p.patch[3], f0);
                        Vector2 l1 = Vector2.Lerp(p.patch[0], p.patch[2], f1), r1 = Vector2.Lerp(p.patch[1], p.patch[3], f1);
                        Color baseC = cold * (moon * 0.3f) + flash * (L * 1.25f);
                        Color c0 = baseC * (1f - f0 * 0.55f), c1 = baseC * (1f - f1 * 0.55f);
                        c0.a = c1.a = 1f;
                        float v0 = Mathf.Lerp(uv.yMin, uv.yMax, f0), v1 = Mathf.Lerp(uv.yMin, uv.yMax, f1);
                        shaftBatch.Quad(l0, r0, l1, r1, new(uv.xMin, v0), new(uv.xMax, v0), new(uv.xMin, v1), new(uv.xMax, v1), c0, c0, c1, c1);
                    }
                    // The beam in the air between the glass and its patch.
                    Color top = (cold * moon * 0.06f + flash * L * 0.3f); top.a = 1f;
                    Color bot = top * 0.1f; bot.a = 1f;
                    beamBatch.Quad(p.patch[2], p.patch[3], w.center + new Vector2(-h.x * 0.9f, h.y * 0.4f), w.center + new Vector2(h.x * 0.9f, h.y * 0.4f),
                        Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero, bot, bot, top, top);
                }

                p.shaft.intensity = moon * 0.25f + L * 2.2f;
                p.shaft.color = Color.Lerp(cold, flash, Mathf.Clamp01(L * 3f));
                p.wallLight.intensity = moon * 0.4f + L * 1.8f;
                p.wallLight.color = p.shaft.color;
            }

            // A faint white-violet veil over the whole view at the peak of a strike (low alpha, never red).
            if (L > 0.003f)
            {
                Rect v = View(1f);
                Color c = lightningColor; c.a = L * 0.16f;
                veilBatch.Quad(new(v.xMin, v.yMin), new(v.xMax, v.yMin), new(v.xMin, v.yMax), new(v.xMax, v.yMax),
                    Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero, c, c, c, c);
            }
            glowBatch.Apply(); shaftBatch.Apply(); beamBatch.Apply(); veilBatch.Apply();
        }

        /// <summary>How strongly a point sits inside a window's shaft or beam (0..1), for the dust motes.</summary>
        float ShaftAt(Vector2 q)
        {
            float best = 0f;
            foreach (var p in panes)
            {
                if (InQuad(q, p.patch[0], p.patch[1], p.patch[3], p.patch[2])) best = Mathf.Max(best, 1f);
                else
                {
                    var w = p.w; Vector2 h = w.size * 0.5f;
                    Vector2 tl = w.center + new Vector2(-h.x * 0.9f, h.y * 0.4f), tr = w.center + new Vector2(h.x * 0.9f, h.y * 0.4f);
                    if (InQuad(q, p.patch[2], p.patch[3], tr, tl))
                        best = Mathf.Max(best, 0.55f * Mathf.InverseLerp(p.patch[2].y, tl.y, q.y));
                }
            }
            return best;
        }

        static bool InQuad(Vector2 q, Vector2 a, Vector2 b, Vector2 c, Vector2 d)
        {
            static float Cross(Vector2 o, Vector2 e, Vector2 p) => (e.x - o.x) * (p.y - o.y) - (e.y - o.y) * (p.x - o.x);
            float s1 = Cross(a, b, q), s2 = Cross(b, c, q), s3 = Cross(c, d, q), s4 = Cross(d, a, q);
            bool neg = s1 < 0 || s2 < 0 || s3 < 0 || s4 < 0, pos = s1 > 0 || s2 > 0 || s3 > 0 || s4 > 0;
            return !(neg && pos);
        }
    }
}

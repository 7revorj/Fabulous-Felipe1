using UnityEngine;
using Random = UnityEngine.Random;

namespace Ghastly
{
    // The air in the house: dust motes (one batched mesh of soft dots, pooled around the camera, visible only where
    // the candles or the window shafts catch them), soft halos round the candle rings, a thin creeping ground mist
    // (behind every character, plus a faint lick along the bottom edge that always clears around the player), and
    // cobwebs in the high corners whose loose strands stir in the draft and swing after each thunderclap.
    public partial class ManorAtmosphere
    {
        struct Mote { public Vector2 p, v; public float size, seed; }
        Mote[] motes;
        bool motesPlaced;
        ManorBatch moteBatch, webBatch;
        MeshRenderer mistBack, mistFront;
        Material mistBackMat, mistFrontMat;
        Mesh unitQuad;
        readonly Vector4[] zoneData = new Vector4[8];

        static readonly int ZonesId = Shader.PropertyToID("_Zones"), ZoneCountId = Shader.PropertyToID("_ZoneCount"),
            ClearId = Shader.PropertyToID("_Clear"), BandId = Shader.PropertyToID("_Band"), AlphaId = Shader.PropertyToID("_Alpha"),
            ColorId = Shader.PropertyToID("_Color"), ScaleId = Shader.PropertyToID("_Scale"), WispId = Shader.PropertyToID("_Wisp");

        void BuildAir()
        {
            motes = new Mote[moteCount];
            moteBatch = Batch("Dust Motes", Own(ManorFxKit.Mat(glowShader, "Manor Motes", ManorFxKit.Dot(), true)), moteOrder);
            webBatch = Batch("Cobwebs", Own(ManorFxKit.Mat(glowShader, "Manor Cobwebs", Texture2D.whiteTexture, false)), cobwebOrder);

            unitQuad = new Mesh { name = "ManorQuad" };
            unitQuad.SetVertices(new[] { new Vector3(0, 0), new Vector3(1, 0), new Vector3(0, 1), new Vector3(1, 1) });
            unitQuad.SetTriangles(new[] { 0, 2, 1, 2, 3, 1 }, 0);
            unitQuad.bounds = new Bounds(new Vector3(0.5f, 0.5f), Vector3.one);

            // Behind everyone: wisps lying over the floor, thinning toward the wall.
            mistBack = MistLayer("Ground Mist", mistBackOrder, out mistBackMat,
                new Vector4(level.yMin - 1f, wallY + 0.4f, 0.4f, 2.4f), 0.22f, new Vector4(0.075f, 0.2f, 0.035f, 0.0025f), new Vector2(0.42f, 0.9f));
            // In front: only a thin lick along the very bottom of the floor, always cleared round the player.
            mistFront = MistLayer("Ground Mist Front", mistFrontOrder, out mistFrontMat,
                new Vector4(level.yMin - 1f, level.yMin + 1.2f, 0.2f, 1.1f), 0.12f, new Vector4(0.06f, 0.24f, -0.045f, 0.003f), new Vector2(0.45f, 0.92f));
            mistFrontMat.SetVector(ClearId, new Vector4(0, 0, 0, 1f));
        }

        MeshRenderer MistLayer(string name, int order, out Material m, Vector4 band, float alpha, Vector4 scale, Vector2 wisp)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = unitQuad;
            var r = go.AddComponent<MeshRenderer>();
            m = Own(new Material(mistShader) { name = name + " (runtime)" });
            m.SetTexture("_NoiseTex", ManorFxKit.Noise());
            m.SetVector(BandId, band);
            m.SetFloat(AlphaId, alpha);
            m.SetVector(ScaleId, scale);
            m.SetVector(WispId, wisp);
            m.SetColor(ColorId, mistColor);
            ManorFxKit.Setup(r, m, order);
            return r;
        }

        void UpdateAir()
        {
            UpdateMist();
            UpdateMotes();
            UpdateCobwebs();
        }

        // ---------------------------------------------------------------- mist

        void UpdateMist()
        {
            Rect v = View(1f);
            int zn = Mathf.Min(mistZones.Count, zoneData.Length);
            for (int i = 0; i < zn; i++) zoneData[i] = new Vector4(Mathf.Min(mistZones[i].x, mistZones[i].y), Mathf.Max(mistZones[i].x, mistZones[i].y), 1.6f, 0f);
            float live = Mathf.Lerp(1f, 0.7f, calm01) * mistDensity;
            Place(mistBack, mistBackMat, v, level.yMin - 1f, wallY + 0.4f, zn, 0.22f * live);
            Place(mistFront, mistFrontMat, v, level.yMin - 1f, level.yMin + 1.2f, zn, 0.12f * live);

            if (player)
            {
                Vector2 pc = player.position; float r = 1.4f;
                var sr = player.GetComponentInChildren<SpriteRenderer>();
                if (sr) { var b = sr.bounds; pc = b.center; r = Mathf.Max(1.2f, b.extents.y * 1.6f); }
                mistFrontMat.SetVector(ClearId, new Vector4(pc.x, pc.y, r, 1f));
            }
            else mistFrontMat.SetVector(ClearId, new Vector4(0, 0, 0, 1f));
        }

        void Place(MeshRenderer r, Material m, Rect view, float y0, float y1, int zones, float alpha)
        {
            float lo = Mathf.Max(view.yMin, y0), hi = Mathf.Min(view.yMax, y1);
            r.enabled = hi > lo && zones > 0 && alpha > 0.001f;
            if (!r.enabled) return;
            r.transform.position = new Vector3(view.xMin, lo, 0f);
            r.transform.localScale = new Vector3(view.width, hi - lo, 1f);
            m.SetVectorArray(ZonesId, zoneData);
            m.SetFloat(ZoneCountId, zones);
            m.SetFloat(AlphaId, alpha);
            m.SetColor(ColorId, mistColor);
        }

        // ---------------------------------------------------------------- dust motes and candle halos

        void UpdateMotes()
        {
            Rect v = View(0.5f);
            if (!motesPlaced && cam)
            {
                motesPlaced = true;
                for (int i = 0; i < motes.Length; i++)
                    motes[i] = new Mote
                    {
                        p = new Vector2(Random.Range(v.xMin, v.xMax), Random.Range(v.yMin, v.yMax)),
                        v = Random.insideUnitCircle * 0.08f,
                        size = Random.Range(0.035f, 0.085f),
                        seed = Random.value * 100f,
                    };
            }
            moteBatch.Clear();
            float live = Mathf.Lerp(1f, 0.55f, calm01);
            float moon = moonlight * Mathf.Lerp(1f, 0.6f, calm01);
            Vector2 draft = new(0.06f + gust * 0.45f + (Mathf.PerlinNoise(now * 0.15f, 3.3f) - 0.5f) * 0.12f, -0.015f);

            // Soft halos round each candle ring (the art carries the candles themselves).
            foreach (var c in candles)
            {
                if (!c.glow.enabled) continue;
                Color h = candleColor * (0.2f * c.k); h.a = 1f;
                moteBatch.Sprite(c.ringNow, 2.6f, h);
                Color core = Color.Lerp(candleColor, Color.white, 0.35f) * (0.22f * c.k); core.a = 1f;
                moteBatch.Sprite(c.ringNow, 0.9f, core);
            }

            if (motesPlaced)
            {
                float cr = candleRadius * 0.85f, pr = poolRadius;
                for (int i = 0; i < motes.Length; i++)
                {
                    ref var m = ref motes[i];
                    float nx = Mathf.PerlinNoise(m.seed, now * 0.3f) - 0.5f, ny = Mathf.PerlinNoise(now * 0.3f, m.seed) - 0.5f;
                    m.v += new Vector2(nx, ny) * (0.5f * dt);
                    m.v *= 1f - 0.5f * dt;
                    m.p += (m.v + draft * (0.6f + (m.seed % 1f) * 0.8f)) * dt;
                    if (m.p.x < v.xMin) m.p.x += v.width; else if (m.p.x > v.xMax) m.p.x -= v.width;
                    if (m.p.y < v.yMin) m.p.y += v.height; else if (m.p.y > v.yMax) m.p.y -= v.height;

                    float kc = 0f;
                    foreach (var c in candles)
                    {
                        if (!c.glow.enabled) continue;
                        float d = Mathf.Clamp01(1f - (m.p - c.ringNow).magnitude / cr);
                        Vector2 dp = m.p - c.poolNow; dp.y /= 0.7f;
                        float e = Mathf.Clamp01(1f - dp.magnitude / pr);
                        kc += (d * d + e * e * 0.5f) * c.k;
                    }
                    float ks = ShaftAt(m.p) * (moon * 2f + LightningLevel * 3f);
                    float tw = 0.55f + 0.45f * Mathf.Sin(now * (1.3f + m.seed % 1.7f) + m.seed * 10f);
                    Color col = (candleColor * (kc * 0.95f) + lightningColor * ks) * (tw * live);
                    if (col.maxColorComponent < 0.015f) continue;
                    col.a = 1f;
                    moteBatch.Sprite(m.p, m.size, col);
                }
            }
            moteBatch.Apply();
        }

        // ---------------------------------------------------------------- cobwebs

        static readonly float[] RingAt = { 0.3f, 0.55f, 0.82f };
        readonly Vector2[] webPts = new Vector2[5], webEnds = new Vector2[5];

        void UpdateCobwebs()
        {
            webBatch.Clear();
            Rect view = View(1f);
            float live = Mathf.Lerp(1f, 0.65f, calm01);
            Color col = new(0.78f, 0.73f, 0.88f, 0.3f * live);
            col = Color.Lerp(col, new Color(0.95f, 0.93f, 1f, 0.7f), LightningLevel * 0.6f);
            float stirAmp = (0.035f + gust * 0.12f) * Mathf.Lerp(1f, 0.4f, calm01);
            const int Radials = 5;
            var pts = webPts; var ends = webEnds;
            for (int w = 0; w < cobwebs.Count; w++)
            {
                var web = cobwebs[w];
                float s = web.spreadRight ? 1f : -1f, size = web.size;
                Rect area = new(web.corner.x - size - 1f, web.corner.y - size * 2f, size * 2f + 2f, size * 2f + 1f);
                if (!view.Overlaps(area)) continue;
                float seed = w * 7.31f;
                // The whole web breathes a little in the draft.
                float stir = (Mathf.PerlinNoise(now * 0.6f + seed, seed) - 0.5f) * 2f * stirAmp;
                for (int i = 0; i < Radials; i++)
                {
                    float th = Mathf.Lerp(5f, 85f, i / (Radials - 1f)) * Mathf.Deg2Rad;
                    float len = size * (0.85f + 0.15f * Mathf.Sin(seed + i * 2.1f));
                    Vector2 dir = new(s * Mathf.Cos(th), -Mathf.Sin(th));
                    ends[i] = web.corner + dir * len + new Vector2(stir * s, -Mathf.Abs(stir) * 0.5f) * (i / (float)Radials);
                    webBatch.Line(web.corner, ends[i], 0.022f, col);
                }
                // Sagging threads between the spokes.
                foreach (float r in RingAt)
                {
                    for (int i = 0; i < Radials; i++) pts[i] = Vector2.Lerp(web.corner, ends[i], r);
                    for (int i = 0; i < Radials - 1; i++)
                    {
                        Vector2 mid = (pts[i] + pts[i + 1]) * 0.5f;
                        mid = Vector2.Lerp(mid, web.corner, 0.07f) + Vector2.down * (0.035f * size * r);
                        webBatch.Line(pts[i], mid, 0.016f, col);
                        webBatch.Line(mid, pts[i + 1], 0.016f, col);
                    }
                }
                // Two loose strands hanging from the outer ring: these are what really stir.
                for (int d = 0; d < 2; d++)
                {
                    int spoke = d == 0 ? 1 : 3;
                    Vector2 top = Vector2.Lerp(web.corner, ends[spoke], RingAt[2] - d * 0.2f);
                    float len = size * (0.55f + 0.3f * d);
                    const int Segs = 7;
                    Vector2 prev = top;
                    for (int k = 1; k <= Segs; k++)
                    {
                        float f = k / (float)Segs;
                        float sw = Mathf.Sin(now * (1.4f + d * 0.35f) + seed + k * 0.45f) * (stirAmp * 2.2f + 0.02f)
                                 + Mathf.Sin(now * 3.1f + seed * 1.7f) * gust * 0.05f;
                        Vector2 pt = top + new Vector2(sw * Mathf.Pow(f, 1.5f) + s * gust * 0.18f * f * f, -len * f);
                        webBatch.Line(prev, pt, 0.014f, col);
                        prev = pt;
                    }
                }
            }
            webBatch.Apply();
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

// Audio for "The Dark Manor": a vampire's mansion in a thunderstorm, escaped down a secret stair into a nightclub.
// Everything is synthesised here, 44.1 kHz 16-bit mono.
//
// Music (Assets/Resources/Music):
//  music_manor:      C harmonic minor, EXACTLY 110 BPM, 4/4, 40 bars, a seamless loop. One 16th = 44100*60/110/4 =
//                    6013.636 samples (double precision); every hit lands on round(step * 6013.636), the loop is
//                    round(640 steps) = 3,848,727 samples (87.27 s). Pipe organ (additive ranks: 16', 8', 4', 2 2/3',
//                    2', 1 3/5', 1 1/3', 1' and a reed, with chiff and wind), a Karplus-Strong harpsichord (two 8'
//                    choirs and a 4'), a low string section, a darkwave bass synth, four-on-the-floor kick and a
//                    gated-reverb snare, all in a cold stone hall.
//                    Bars 1-8   build-up: harpsichord, sustained low strings, a flute-stop pedal; the beat creeps in at 5.
//                    Bars 9-16  full groove: organ chord stabs, bass, spiccato strings, drums.
//                    Bars 17-24 the theme on a reed/principal lead.
//                    Bars 25-28 breakdown: full organ, string tremolo, bell toll, a snare roll and riser.
//                    Bars 29-36 peak: the theme on full organ in octaves, 16th gallop bass, ride.
//                    Bars 37-40 outro, thinning back into bar 1.
//  music_manor_calm: the theme on a music box over a slow flute-stop organ drone. 60 BPM, 10 bars = exactly 40 s.
// Sfx (Assets/Resources/Sfx): rain_window (10 s loop), clock_toll,
//                    floor_creak_0/1/2, door_heavy_open, door_heavy_slam, bookcase_slide, bats_flutter, candle_snuff,
//                    organ_sting, bed_creak, stair_down_bass (the tail of music_club_muffled, 124 BPM, rising out of a
//                    stairwell and ending exactly on its loop point, so music_club_muffled started at 0 carries on).
// Every loop is rendered with wrap-around (tails flow into the start; filters run twice round the loop), so seams are
// continuous. Everything peaks at -1.2 dBFS or lower.
// Re-runnable: ManorAudio.All()  (or ManorAudio.MusicOnly() / ManorAudio.SfxOnly())
public static class ManorAudio
{
    const int SR = 44100;
    const string MusicDir = "Assets/Resources/Music", SfxDir = "Assets/Resources/Sfx";
    const float Ceiling = 0.87f;   // -1.21 dBFS
    public const double BPM = 110.0;

    static System.Random rng = new(110);
    static float Rand() => (float)rng.NextDouble();
    static float Noise() => Rand() * 2f - 1f;
    static float Mtof(float m) => 440f * Mathf.Pow(2f, (m - 69f) / 12f);
    static float Exp(float t, float d) => Mathf.Exp(-t / d);
    static float ExpSweep(float a, float b, float u) => a * Mathf.Pow(b / a, Mathf.Clamp01(u));
    static float Smooth(float u) => u <= 0f ? 0f : u >= 1f ? 1f : u * u * (3f - 2f * u);
    static float Sine(float p) => Mathf.Sin(p * Mathf.PI * 2f);
    static float Frac(float x) => x - Mathf.Floor(x);
    static float Sq(float ph) => Frac(ph) < 0.5f ? 1f : -1f;
    static float Perlin(float x, float y) => Mathf.PerlinNoise(x, y);

    static int N;
    static void Put(float[] b, int i, float v) { int n = b.Length; i %= n; if (i < 0) i += n; b[i] += v; }
    static void PutAll(float[] bus, int at, float[] src, float g) { for (int i = 0; i < src.Length; i++) Put(bus, at + i, src[i] * g); }

    // ---------------- oscillators and filters ----------------
    static float Blep(float t, float dt)
    {
        if (t < dt) { t /= dt; return t + t - t * t - 1f; }
        if (t > 1f - dt) { t = (t - 1f) / dt; return t * t + t + t + 1f; }
        return 0f;
    }
    static float Saw(float ph, float dt) => 2f * ph - 1f - Blep(ph, dt);
    static float Pulse(float ph, float dt, float pw)
    {
        float p2 = ph + (1f - pw); p2 -= Mathf.Floor(p2);
        return Saw(ph, dt) - Saw(p2, dt);
    }

    // Topology-preserving (trapezoidal) state-variable filter: stable at any cutoff and resonance.
    struct Svf
    {
        float ic1, ic2;
        void Run(float x, float fc, float q, out float lp, out float bp, out float hp)
        {
            float g = Mathf.Tan(Mathf.PI * Mathf.Clamp(fc, 10f, SR * 0.47f) / SR), k = 1f / q;
            float a1 = 1f / (1f + g * (g + k)), a2 = g * a1, a3 = g * a2;
            float v3 = x - ic2, v1 = a1 * ic1 + a2 * v3, v2 = ic2 + a2 * ic1 + a3 * v3;
            ic1 = 2f * v1 - ic1; ic2 = 2f * v2 - ic2;
            lp = v2; bp = v1; hp = x - k * v1 - v2;
        }
        public float Lp(float x, float fc, float q) { Run(x, fc, q, out var l, out _, out _); return l; }
        public float Bp(float x, float fc, float q) { Run(x, fc, q, out _, out var b, out _); return b; }
        public float Hp(float x, float fc, float q) { Run(x, fc, q, out _, out _, out var h); return h; }
    }

    // ---------------- loop processing (wrap-around) ----------------
    static float[] Wrap(float[] x, Func<float, float> process)
    {
        int n = x.Length; var o = new float[n];
        for (int pass = 0; pass < 2; pass++)
            for (int i = 0; i < n; i++) { float y = process(x[i]); if (pass == 1) o[i] = y; }
        return o;
    }

    // Freeverb-style hall: four damped combs and two allpasses, run twice round the loop.
    static float[] Reverb(float[] bus, float size = 1.6f, float fb = 0.8f, float damp = 0.45f)
    {
        var combs = new (float[] buf, int i, float damp)[6];
        float[] ms = { 29.7f, 33.1f, 37.7f, 41.3f, 44.9f, 47.9f };
        for (int k = 0; k < combs.Length; k++) combs[k] = (new float[(int)(ms[k] * 0.001f * SR * size)], 0, 0f);
        var aps = new (float[] buf, int i)[] { (new float[(int)(0.0051f * SR)], 0), (new float[(int)(0.0017f * SR)], 0) };
        return Wrap(bus, x =>
        {
            float sum = 0f;
            for (int k = 0; k < combs.Length; k++)
            {
                var c = combs[k];
                float y = c.buf[c.i];
                c.damp += (y - c.damp) * (1f - damp);
                c.buf[c.i] = x + c.damp * fb;
                c.i = (c.i + 1) % c.buf.Length;
                combs[k] = c; sum += y;
            }
            sum *= 1f / combs.Length;
            for (int k = 0; k < 2; k++)
            {
                var ap = aps[k];
                float bv = ap.buf[ap.i], y = -0.7f * sum + bv;
                ap.buf[ap.i] = sum + 0.7f * y; ap.i = (ap.i + 1) % ap.buf.Length;
                aps[k] = ap; sum = y;
            }
            return sum;
        });
    }

    static float[] Delay(float[] bus, int samples, float feedback)
    {
        var buf = new float[samples]; int bi = 0; float lp = 0f, hp = 0f;
        return Wrap(bus, x =>
        {
            float y = buf[bi];
            lp += (y - lp) * 0.4f;
            hp += (lp - hp) * 0.015f;
            buf[bi] = x + (lp - hp) * feedback;
            bi = (bi + 1) % buf.Length;
            return y;
        });
    }

    // Circular look-ahead peak limiter (offline, so it can see the peak coming): ~2.5 ms in, ~60 ms release.
    static void Limit(float[] x, float ceiling)
    {
        int n = x.Length, R = 110;
        var need = new float[n];
        for (int i = 0; i < n; i++) { float a = Mathf.Abs(x[i]); need[i] = a > ceiling ? ceiling / a : 1f; }
        // running minimum over a window of 2R+1 (monotonic deque, circular)
        var m = new float[n]; var dq = new int[n + 2 * R + 2]; int head = 0, tail = 0;
        for (int j = -R; j < n + R; j++)
        {
            int k = ((j % n) + n) % n; float v = need[k];
            while (tail > head && need[((dq[tail - 1] % n) + n) % n] >= v) tail--;
            dq[tail++] = j;
            int c = j - R;
            if (c >= 0)
            {
                while (dq[head] < c - R) head++;
                m[c] = need[((dq[head] % n) + n) % n];
            }
        }
        var s = new float[n]; double acc = 0; int W = 2 * R + 1;
        for (int j = -R; j <= R; j++) acc += m[(j + n) % n];
        for (int i = 0; i < n; i++)
        {
            s[i] = (float)(acc / W);
            acc += m[(i + R + 1) % n] - m[(i - R + n) % n];
        }
        float rel = 1f - Mathf.Exp(-1f / (0.06f * SR)), gcur = 1f;
        for (int pass = 0; pass < 2; pass++)
            for (int i = 0; i < n; i++)
            {
                gcur = Mathf.Min(s[i], gcur + (1f - gcur) * rel);
                if (pass == 1) x[i] *= gcur;
            }
    }

    static float Peak(float[] x) { float p = 1e-9f; foreach (var v in x) p = Mathf.Max(p, Mathf.Abs(v)); return p; }
    static float Rms(float[] x) { double s = 0; foreach (var v in x) s += v * v; return (float)Math.Sqrt(s / x.Length); }

    // Loud master: set the level, warm soft-knee saturation above 0.7, limit to the ceiling, normalise to a peak.
    static void Master(float[] x, float rmsTarget, float peak = Ceiling)
    {
        float g = rmsTarget / Rms(x);
        for (int i = 0; i < x.Length; i++)
        {
            float y = x[i] * g, a = Mathf.Abs(y);
            if (a > 0.7f) y = Mathf.Sign(y) * (0.7f + 0.3f * (float)Math.Tanh((a - 0.7f) / 0.3f));
            x[i] = y;
        }
        Limit(x, Ceiling);
        float k = Mathf.Min(peak, Ceiling) / Peak(x);
        for (int i = 0; i < x.Length; i++) x[i] *= k;
    }

    static void WriteWav(string path, float[] x)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        using var ms = new MemoryStream(); using var w = new BinaryWriter(ms);
        int bytes = x.Length * 2;
        w.Write("RIFF".ToCharArray()); w.Write(36 + bytes); w.Write("WAVE".ToCharArray());
        w.Write("fmt ".ToCharArray()); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(SR); w.Write(SR * 2); w.Write((short)2); w.Write((short)16);
        w.Write("data".ToCharArray()); w.Write(bytes);
        foreach (var v in x) w.Write((short)Mathf.Clamp(Mathf.Round(v * 32767f), -32767f, 32767f));
        File.WriteAllBytes(path, ms.ToArray());
    }

    static float[] ReadWavMono16(string path)
    {
        var d = File.ReadAllBytes(path);
        int p = 12, ch = 1, bits = 16;
        while (p + 8 <= d.Length)
        {
            string id = System.Text.Encoding.ASCII.GetString(d, p, 4); int len = BitConverter.ToInt32(d, p + 4);
            if (id == "fmt ") { ch = BitConverter.ToInt16(d, p + 10); bits = BitConverter.ToInt16(d, p + 22); }
            if (id == "data")
            {
                if (ch != 1 || bits != 16) throw new Exception($"{path}: expected mono 16-bit, got {ch} ch {bits} bit");
                var x = new float[len / 2];
                for (int i = 0; i < x.Length; i++) x[i] = BitConverter.ToInt16(d, p + 8 + i * 2) / 32767f;
                return x;
            }
            p += 8 + len + (len & 1);
        }
        throw new Exception($"{path}: no data chunk");
    }

    // =====================================================================================================
    //                                           INSTRUMENTS
    // =====================================================================================================
    // ---- pipe organ: additive ranks. Each rank is a pipe row at a harmonic of the key (16' = 0.5 ... 1' = 8),
    // voiced as a principal (fundamental with a little 2nd and 3rd). Lower ranks speak more slowly; every note opens
    // with a breathy chiff; the wind wavers; a reed adds a band-limited, filtered saw.
    class Reg
    {
        public float[] g = new float[8];
        public float reed, chiff = 0.15f, wind = 0.012f;
        public Reg(float r16, float r8, float r4, float r223, float r2, float r135, float r113, float r1, float reed = 0f, float chiff = 0.15f)
        { g = new[] { r16, r8, r4, r223, r2, r135, r113, r1 }; this.reed = reed; this.chiff = chiff; }
    }
    static readonly float[] RankH = { 0.5f, 1f, 2f, 3f, 4f, 5f, 6f, 8f };
    static readonly float[] RankCents = { -1.4f, 0f, 1.1f, -0.9f, 1.8f, -1.6f, 1.3f, -2.1f };
    static readonly float[] RankAtk = { 0.09f, 0.04f, 0.028f, 0.02f, 0.018f, 0.015f, 0.013f, 0.012f };
    static readonly Reg Flute = new(0.35f, 1f, 0.3f, 0f, 0.05f, 0f, 0f, 0f, 0f, 0.3f);
    static readonly Reg Principal = new(0f, 1f, 0.6f, 0.25f, 0.35f, 0.08f, 0.15f, 0.1f, 0.12f, 0.15f);
    static readonly Reg Lead = new(0f, 1f, 0.55f, 0.2f, 0.35f, 0.1f, 0.1f, 0.06f, 0.55f, 0.12f);
    static readonly Reg Plenum = new(0.55f, 1f, 0.8f, 0.45f, 0.55f, 0.22f, 0.3f, 0.25f, 0.45f, 0.12f);
    static readonly Reg Pedal = new(1f, 0.8f, 0.3f, 0.05f, 0.1f, 0f, 0f, 0f, 0.25f, 0.1f);
    static readonly Reg PedalSoft = new(1f, 0.7f, 0.12f, 0f, 0f, 0f, 0f, 0f, 0f, 0.2f);

    static float[] Organ(float lenSec, float midi, float vel, Reg r, float swell = 0f, float rel = 0.25f)
    {
        float f = Mtof(midi);
        int tot = (int)((lenSec + rel + 0.02f) * SR);
        var y = new float[tot];
        var ph = new float[8]; var inc = new float[8]; var gk = new float[8];
        for (int k = 0; k < 8; k++)
        {
            float fk = f * RankH[k] * Mathf.Pow(2f, RankCents[k] / 1200f);
            ph[k] = Rand(); inc[k] = fk / SR;
            gk[k] = r.g[k] * Smooth((11000f - fk) / 4000f) * (k >= 3 ? Smooth((fk - 30f) / 30f) : 1f);
        }
        float rph = Rand(), rdt = f / SR;
        var rf = new Svf(); var rf2 = new Svf(); var cf = new Svf(); var wf = new Svf();
        float wobble = Rand() * 10f;
        for (int i = 0; i < tot; i++)
        {
            float t = i / (float)SR;
            float wv = 1f + 0.0012f * (Perlin(t * 3.1f + wobble, 0.5f) - 0.5f);   // the wind supply wavers
            float x = 0f;
            for (int k = 0; k < 8; k++)
            {
                if (gk[k] <= 0f) continue;
                ph[k] += inc[k] * wv; ph[k] -= Mathf.Floor(ph[k]);
                float p = ph[k] * Mathf.PI * 2f, s = Mathf.Sin(p), c = Mathf.Cos(p);
                float tone = s + 0.18f * 2f * s * c + 0.06f * s * (3f - 4f * s * s);
                x += tone * gk[k] * Smooth(t / RankAtk[k]);
            }
            if (r.reed > 0f)
            {
                rph += rdt * wv; rph -= Mathf.Floor(rph);
                float saw = Saw(rph, rdt);
                float fc = Mathf.Min(f * 9f, 7000f);
                x += rf2.Lp(rf.Lp(saw, fc, 1.2f), fc * 1.2f, 0.7f) * r.reed * Smooth(t / 0.03f) * 0.8f;
            }
            float n = Noise();
            x += cf.Bp(n, Mathf.Min(f * 3f, 9000f), 3f) * r.chiff * Exp(t, 0.022f) * 3f;     // chiff as the pipe speaks
            x += wf.Bp(n, Mathf.Min(f * 2f, 5000f), 1.5f) * r.wind;                           // wind in the pipe
            float env = (t < lenSec ? 1f : Smooth(1f - (t - lenSec) / rel));
            if (swell > 0f) env *= Smooth(t / swell);
            y[i] = (float)Math.Tanh(x * 0.5f) * 2f * env * vel;
        }
        return y;
    }

    // ---- harpsichord: Karplus-Strong strings. A quill-bright noise burst comb-filtered at the plucking point,
    // a delay line with an allpass for the fractional length and a gentle loss filter; the damper falls on release.
    static void KsString(float[] y, float f, float amp, float holdSec, float bright, float pluckPos, float t60, float offset = 0f)
    {
        const float S = 0.12f;
        float D = SR / f - S;
        int Li = (int)Mathf.Floor(D); float d = D - Li;
        if (d < 0.2f) { Li -= 1; d += 1f; }
        float a = (1f - d) / (1f + d);
        var buf = new float[Li];
        float lp = 0f, mean = 0f;
        for (int i = 0; i < Li; i++) { lp += (Noise() - lp) * bright; buf[i] = lp; mean += lp; }
        mean /= Li; for (int i = 0; i < Li; i++) buf[i] -= mean;
        int pp = Mathf.Clamp((int)(pluckPos * Li), 1, Li - 1);
        for (int i = Li - 1; i >= pp; i--) buf[i] -= buf[i - pp];
        float rhoHold = Mathf.Pow(10f, -3f / (f * t60)), rhoDamp = Mathf.Pow(10f, -3f / (f * 0.07f));
        int hold = (int)(holdSec * SR), ramp = (int)(0.02f * SR), off = (int)(offset * SR);
        float x1 = 0f, y1 = 0f, prev = 0f; int w = 0;
        for (int i = off; i < y.Length; i++)
        {
            float x = buf[w];
            float ap = a * x + x1 - a * y1; x1 = x; y1 = ap;
            float v = (1f - S) * ap + S * prev; prev = ap;
            float u = Mathf.Clamp01((i - off - hold) / (float)ramp);
            buf[w] = v * (rhoHold + (rhoDamp - rhoHold) * u);
            w++; if (w >= Li) w = 0;
            y[i] += x * amp;
        }
    }
    static float[] Harpsi(float holdSec, float midi, float vel, bool fourFoot = true)
    {
        float f = Mtof(midi);
        var y = new float[(int)((holdSec + 0.3f) * SR)];
        float t60 = Mathf.Lerp(5f, 1.6f, Mathf.InverseLerp(40f, 90f, midi));
        KsString(y, f, 0.55f, holdSec, 0.85f, 0.13f, t60);
        KsString(y, f * 1.0016f, 0.4f, holdSec, 0.8f, 0.17f, t60, 0.0012f);          // second 8' choir, plucked a hair later
        if (fourFoot && f * 2f < 4000f) KsString(y, f * 2f, 0.22f, holdSec, 0.9f, 0.1f, t60 * 0.7f, 0.0006f);
        var h = new Svf();
        for (int i = 0; i < (int)(0.004f * SR); i++) y[i] += h.Hp(Noise(), 3500f, 0.7f) * Exp(i / (float)SR, 0.0008f) * 0.25f;   // quill snap
        int r = (int)(holdSec * SR); var k = new Svf();
        for (int i = 0; i < (int)(0.03f * SR) && r + i < y.Length; i++) y[r + i] += k.Bp(Noise(), 900f, 2f) * Exp(i / (float)SR, 0.006f) * 0.04f;   // damper
        // soundboard: a touch of low body
        var sb = new Svf(); var sb2 = new Svf();
        for (int i = 0; i < y.Length; i++) y[i] = (y[i] + sb.Bp(y[i], 210f, 2f) * 0.35f + sb2.Bp(y[i], 1100f, 1.5f) * 0.2f) * vel;
        return y;
    }

    // ---- low strings: five detuned saws per note with their own slow vibrato, bow noise, two body resonances.
    static float[] Strings(float lenSec, float midi, float vel, float atk, float rel, float bright, bool spiccato, bool tremolo)
    {
        float f = Mtof(midi);
        int tot = (int)((lenSec + rel + 0.02f) * SR);
        var y = new float[tot];
        float[] det = { -0.0045f, -0.002f, 0f, 0.0022f, 0.004f };
        var ph = new float[5]; var vr = new float[5]; var vp = new float[5];
        for (int k = 0; k < 5; k++) { ph[k] = Rand(); vr[k] = 5.0f + Rand() * 1.2f; vp[k] = Rand() * 6.28f; }
        var a = new Svf(); var b = new Svf(); var r1 = new Svf(); var r2 = new Svf(); var bw = new Svf();
        for (int i = 0; i < tot; i++)
        {
            float t = i / (float)SR;
            float x = 0f;
            for (int k = 0; k < 5; k++)
            {
                float vib = 1f + 0.0028f * Mathf.Sin(t * vr[k] * 6.283f + vp[k]) * Smooth((t - 0.15f) / 0.4f);
                float dt = f * (1f + det[k]) * vib / SR;
                ph[k] += dt; ph[k] -= Mathf.Floor(ph[k]); x += Saw(ph[k], dt);
            }
            x *= 0.2f;
            x += bw.Bp(Noise(), Mathf.Min(f * 6f, 6000f), 1.2f) * 0.12f;
            float env;
            if (spiccato) env = Mathf.Clamp01(t / 0.006f) * (0.3f + 0.7f * Exp(t, 0.07f)) * (t < lenSec ? 1f : Smooth(1f - (t - lenSec) / rel));
            else env = Smooth(t / atk) * (t < lenSec ? 1f : Smooth(1f - (t - lenSec) / rel));
            if (tremolo) env *= 0.6f + 0.4f * Mathf.Abs(Mathf.Sin(t * Mathf.PI * (float)(BPM / 60.0 * 4.0)));
            float fc = (500f + 1500f * bright) * (spiccato ? 1f + 1.2f * Exp(t, 0.05f) : 1f);
            float v = b.Lp(a.Lp(x, fc, 0.9f), fc * 1.4f, 0.7f);
            v += r1.Bp(v, 280f, 2.5f) * 0.6f + r2.Bp(v, 1150f, 2f) * 0.35f;
            y[i] = v * env * vel;
        }
        return y;
    }

    // ---- darkwave bass: a sine sub with two detuned saws through an enveloped 4-pole low-pass.
    static float[] BassSynth(float lenSec, float midi, float vel, float bright)
    {
        float f = Mtof(midi), ph0 = 0f, ph1 = 0.31f, ph2 = 0.77f;
        var a = new Svf(); var b = new Svf();
        int tot = (int)((lenSec + 0.03f) * SR);
        var y = new float[tot];
        for (int i = 0; i < tot; i++)
        {
            float t = i / (float)SR;
            float env = Mathf.Clamp01(t / 0.004f) * (t < lenSec ? 1f : Mathf.Clamp01(1f - (t - lenSec) / 0.03f)) * (0.75f + 0.25f * Exp(t, 0.06f));
            ph0 += f / SR; ph1 += f * 1.005f / SR; ph2 += f * 0.995f / SR;
            ph1 -= Mathf.Floor(ph1); ph2 -= Mathf.Floor(ph2);
            float sub = Mathf.Sin(ph0 * Mathf.PI * 2f);
            float saw = (Saw(ph1, f * 1.005f / SR) + Pulse(ph2, f * 0.995f / SR, 0.35f)) * 0.5f;
            float cut = 120f + 220f * bright + 1300f * bright * Exp(t, 0.045f);
            float v = sub * 0.85f + b.Lp(a.Lp(saw, cut, 1.8f), cut * 1.3f, 0.7f) * 0.75f;
            y[i] = (float)Math.Tanh(v * 1.4f) * env * vel;
        }
        return y;
    }

    // ---- a church bell: hum, prime, minor-third tierce, quint, nominal and upper partials, each its own decay.
    static float[] Bell(float midi, float vel, float len = 6f)
    {
        float f = Mtof(midi);
        (float r, float d, float g)[] P = { (0.5f, 4.5f, 0.55f), (1f, 3.2f, 1f), (1.19f, 2.6f, 0.6f), (1.5f, 2f, 0.3f), (2f, 1.7f, 0.55f), (2.51f, 1.1f, 0.3f), (2.99f, 0.9f, 0.22f), (4.15f, 0.55f, 0.16f), (5.4f, 0.3f, 0.1f) };
        var y = new float[(int)(len * SR)];
        foreach (var (r, d, g) in P)
            for (int s = -1; s <= 1; s += 2)
            {
                float fk = f * r * (1f + s * 0.0011f), ph = Rand();
                for (int i = 0; i < y.Length; i++)
                {
                    float t = i / (float)SR; ph += fk / SR;
                    y[i] += Sine(ph) * g * 0.5f * Exp(t, d) * Mathf.Clamp01(t * 3000f) * Smooth((len - t) / 0.5f);
                }
            }
        var h = new Svf();
        for (int i = 0; i < (int)(0.02f * SR); i++) y[i] += h.Bp(Noise(), 2500f, 1f) * Exp(i / (float)SR, 0.003f) * 0.5f;
        for (int i = 0; i < y.Length; i++) y[i] *= vel;
        return y;
    }

    // ---- music box: a plucked steel tine. Fundamental with a slow beat, a cantilever overtone (x6.27), a hint of
    // 2nd harmonic, and the pin's click.
    static float[] MusicBox(float midi, float vel)
    {
        float f = Mtof(midi) * Mathf.Pow(2f, (Rand() - 0.5f) * 10f / 1200f);   // a few cents out, as they are
        float len = 3.6f, dec = 1.9f * Mathf.Sqrt(523f / f);
        var y = new float[(int)(len * SR)];
        (float r, float d, float g)[] P = { (1f, dec, 1f), (1.0018f, dec * 0.8f, 0.3f), (2f, dec * 0.3f, 0.07f), (6.27f, 0.18f, 0.12f), (17.55f, 0.035f, 0.05f) };
        foreach (var (r, d, g) in P)
        {
            float fk = f * r; if (fk > 18000f) continue;
            float ph = Rand();
            for (int i = 0; i < y.Length; i++)
            {
                float t = i / (float)SR; ph += fk / SR;
                y[i] += Sine(ph) * g * Exp(t, d) * Mathf.Clamp01(t * 6000f) * Smooth((len - t) / 0.3f);
            }
        }
        var h = new Svf();
        for (int i = 0; i < (int)(0.004f * SR); i++) y[i] += h.Hp(Noise(), 5000f, 0.7f) * Exp(i / (float)SR, 0.0006f) * 0.3f;
        for (int i = 0; i < y.Length; i++) y[i] *= vel;
        return y;
    }

    // =====================================================================================================
    //                                              MUSIC
    // =====================================================================================================
    const int Bars = 40;
    static double stepLen;
    static float[] kickB, drumB, bassB, musB, fxB, verbB, echoB, gateB;
    static readonly List<int> kicks = new(), snares = new();

    static int At(int bar, double step) => (int)Math.Round((bar * 16 + step) * stepLen);

    static void Kick(int at, float vel, float body = 1f)
    {
        float ph = 0f; var bp = new Svf();
        int len = (int)(0.42f * SR);
        kicks.Add(((at % N) + N) % N);
        for (int i = 0; i < len; i++)
        {
            float t = i / (float)SR;
            ph += (t < 0.06f ? ExpSweep(180f, 52f, t / 0.06f) : ExpSweep(52f, 46f, (t - 0.06f) / 0.3f)) / SR;
            float amp = (t < 0.04f ? 1f : Exp(t - 0.04f, 0.17f)) * Smooth((0.42f - t) / 0.12f);
            float sine = Mathf.Sin(ph * Mathf.PI * 2f) * amp * body;
            float click = bp.Bp(Noise(), 3200f, 0.8f) * Mathf.Clamp01(t / 0.0003f) * Exp(t, 0.002f) * 0.8f;
            float knock = Mathf.Sin(ph * Mathf.PI * 4f) * Exp(t, 0.016f) * 0.3f;
            float v = (float)Math.Tanh((sine + knock) * 1.6f) / (float)Math.Tanh(1.6f) + click;
            Put(kickB, at + i, v * vel);
        }
    }
    // The darkwave snare: a tight crack whose big room is gated shut a beat later (see gateB / the gate envelope).
    static void Snare(int at, float vel, float tone = 1f, float gated = 1f)
    {
        var f = new Svf(); var h = new Svf(); float ph = 0f;
        if (gated > 0f) snares.Add(((at % N) + N) % N);
        for (int i = 0; i < SR * 0.25f; i++)
        {
            float t = i / (float)SR;
            ph += ExpSweep(230f, 175f, t / 0.04f) / SR;
            float n = Noise();
            float v = Mathf.Sin(ph * Mathf.PI * 2f) * Exp(t, 0.05f) * 0.8f + f.Bp(n, 2400f * tone, 0.7f) * Exp(t, 0.08f) * 1.6f + h.Hp(n, 6000f, 0.7f) * Exp(t, 0.03f) * 0.4f;
            v = (float)Math.Tanh(v * 1.4f) * vel * Mathf.Clamp01(t / 0.0004f);
            Put(drumB, at + i, v); Put(gateB, at + i, v * gated); Put(verbB, at + i, v * 0.1f);
        }
    }
    static readonly float[] Metal = { 205.3f, 304.4f, 369.6f, 522.7f, 540f, 800f };
    static void Hat(int at, float vel, float decay, float hpHz = 7500f, float verbAmt = 0.05f)
    {
        var f = new Svf(); var g = new Svf(); var f2 = new Svf();
        var ph = new float[6]; for (int k = 0; k < 6; k++) ph[k] = Rand();
        int len = (int)(Mathf.Min(decay * 7f, 0.9f) * SR);
        for (int i = 0; i < len; i++)
        {
            float t = i / (float)SR, m = 0f;
            for (int k = 0; k < 6; k++) { ph[k] += Metal[k] * 1.7f / SR; m += Sq(ph[k]); }
            float metal = f2.Hp(f.Hp(m * 0.18f, hpHz, 0.8f), hpHz, 0.6f);
            float air = g.Hp(Noise(), hpHz + 1500f, 0.7f) * 0.55f;
            float env = Mathf.Clamp01(t / 0.0004f) * Exp(t, decay) * Smooth((len - i) / (0.01f * SR));
            float v = (metal + air) * env * vel;
            Put(drumB, at + i, v); Put(verbB, at + i, v * verbAmt);
        }
    }
    static void Ride(int at, float vel)
    {
        var f = new Svf(); var ph = new float[6]; for (int k = 0; k < 6; k++) ph[k] = Rand(); float b1 = 0f, b2 = 0f;
        for (int i = 0; i < SR * 0.7f; i++)
        {
            float t = i / (float)SR, m = 0f;
            for (int k = 0; k < 6; k++) { ph[k] += Metal[k] * 2.6f / SR; m += Sq(ph[k]); }
            b1 += 3150f / SR; b2 += 4720f / SR;
            float bell = (Sine(b1) * 0.6f + Sine(b2) * 0.4f) * Exp(t, 0.18f) * 0.12f;
            float v = (f.Hp(m * 0.15f, 5200f, 0.7f) * Exp(t, 0.32f) + bell) * Mathf.Clamp01(t / 0.0005f) * Smooth((0.7f - t) / 0.1f) * vel;
            Put(drumB, at + i, v); Put(verbB, at + i, v * 0.12f);
        }
    }
    // A tambourine: jingles (high resonant bands rattling) on a short shake.
    static void Tambourine(int at, float vel)
    {
        var f = new Svf(); var g = new Svf(); var h = new Svf();
        for (int i = 0; i < SR * 0.22f; i++)
        {
            float t = i / (float)SR, n = Noise();
            float env = Mathf.Clamp01(t / 0.002f) * (Exp(t, 0.05f) + 0.3f * Exp(Mathf.Max(0f, t - 0.025f), 0.04f) * (t > 0.025f ? 1f : 0f));
            float v = (f.Bp(n, 7400f, 6f) * 1.2f + g.Bp(n, 9800f, 7f) + h.Hp(n, 6000f, 0.7f) * 0.3f) * env * vel;
            Put(drumB, at + i, v); Put(verbB, at + i, v * 0.15f);
        }
    }
    static void Tom(int at, float vel, float freq)
    {
        float ph = 0f; var f = new Svf();
        for (int i = 0; i < SR * 0.5f; i++)
        {
            float t = i / (float)SR;
            ph += ExpSweep(freq * 1.5f, freq, t / 0.05f) / SR;
            float v = (Sine(ph) * Exp(t, 0.18f) + f.Bp(Noise(), 1800f, 0.9f) * Exp(t, 0.02f) * 0.5f) * vel * Mathf.Clamp01(t / 0.0005f);
            v = (float)Math.Tanh(v * 1.3f);
            Put(drumB, at + i, v); Put(gateB, at + i, v * 0.4f); Put(verbB, at + i, v * 0.2f);
        }
    }
    static void Crash(int at, float vel)
    {
        var f = new Svf(); var ph = new float[6]; for (int k = 0; k < 6; k++) ph[k] = Rand();
        for (int i = 0; i < SR * 2.4f; i++)
        {
            float t = i / (float)SR, m = 0f;
            for (int k = 0; k < 6; k++) { ph[k] += Metal[k] * 3.3f / SR; m += Sq(ph[k]); }
            float v = f.Hp(m * 0.1f + Noise() * 0.6f, 3800f, 0.7f) * Exp(t, 0.6f) * Mathf.Clamp01(t / 0.0005f) * Smooth((2.4f - t) / 0.4f) * vel;
            Put(fxB, at + i, v); Put(verbB, at + i, v * 0.4f);
        }
    }
    static void RevCymbal(int endAt, float len, float vel)
    {
        var f = new Svf(); int n = (int)(len * SR);
        for (int i = 0; i < n; i++)
        {
            float tl = (n - i) / (float)SR;
            float v = f.Hp(Noise(), 4200f, 0.7f) * Exp(tl, len * 0.3f) * Mathf.Clamp01(tl / 0.004f) * vel;
            Put(fxB, endAt - n + i, v); Put(verbB, endAt - n + i, v * 0.3f);
        }
    }
    static void Riser(int startAt, int endAt, float vel)
    {
        var f = new Svf(); var g = new Svf(); int n = endAt - startAt;
        for (int i = 0; i < n; i++)
        {
            float u = i / (float)n;
            float fc = ExpSweep(300f, 6000f, u);
            float v = (f.Bp(Noise(), fc, 1.6f) + g.Hp(Noise(), fc * 1.4f, 0.7f) * 0.3f) * u * u * vel * Mathf.Clamp01((n - i) / (0.006f * SR));
            Put(fxB, startAt + i, v); Put(verbB, startAt + i, v * 0.5f);
        }
    }
    static void Impact(int at, float vel)
    {
        float ph = 0f; var f = new Svf();
        for (int i = 0; i < SR * 2.0f; i++)
        {
            float t = i / (float)SR;
            ph += ExpSweep(80f, 28f, t / 1.2f) / SR;
            float v = Sine(ph) * Exp(t, 0.6f) * Smooth((2f - t) / 0.4f) + f.Lp(Noise(), ExpSweep(5000f, 300f, t / 0.8f), 0.7f) * Exp(t, 0.35f) * 0.5f;
            v *= vel * Mathf.Clamp01(t / 0.002f);
            Put(fxB, at + i, v); Put(verbB, at + i, v * 0.35f);
        }
    }
    static void SubDrone(int at, float lenSec, float midi, float vel)
    {
        float f = Mtof(midi), ph = 0f; int tot = (int)(lenSec * SR);
        for (int i = 0; i < tot; i++)
        {
            float t = i / (float)SR; ph += f / SR;
            float env = Smooth(t / 0.4f) * Smooth((lenSec - t) / 0.3f);
            Put(bassB, at + i, (Mathf.Sin(ph * Mathf.PI * 2f) + 0.15f * Mathf.Sin(ph * Mathf.PI * 4f)) * env * vel);
        }
    }

    static float Keys(float pos, (float p, float v)[] k)
    {
        for (int i = 0; i < k.Length - 1; i++)
            if (pos >= k[i].p && pos < k[i + 1].p)
                return k[i].v * Mathf.Pow(k[i + 1].v / k[i].v, (pos - k[i].p) / (k[i + 1].p - k[i].p));
        return k[k.Length - 1].v;
    }

    static float[] Duck(float depth, float relSec)
    {
        var d = new float[N]; for (int i = 0; i < N; i++) d[i] = 1f;
        int atk = (int)(0.003f * SR), rel = (int)(relSec * SR);
        foreach (int k in kicks)
            for (int j = 0; j < rel; j++)
            {
                float g = j < atk ? 1f - depth * j / atk : 1f - depth * (1f - Smooth((j - atk) / (float)(rel - atk)));
                int i = (k + j) % N; if (g < d[i]) d[i] = g;
            }
        return d;
    }
    // The gate on the snare room: open for ~ a dotted 8th after each hit, then slammed shut over 25 ms.
    static float[] Gate(float openSec)
    {
        var d = new float[N]; int open = (int)(openSec * SR), close = (int)(0.025f * SR);
        foreach (int k in snares)
            for (int j = 0; j < open + close; j++)
            {
                float g = j < open ? 1f : 1f - Smooth((j - open) / (float)close);
                int i = (k + j) % N; if (g > d[i]) d[i] = g;
            }
        return d;
    }

    // ---- the harmony and the theme ----
    // C harmonic minor, an eight-bar cycle: Cm | Ab | Fm | G | Cm | Bb | Ab | G7
    static readonly int[] Root = { 36, 32, 29, 31, 36, 34, 32, 31 };
    static readonly int[][] Chord =
    {
        new[] { 55, 60, 63, 67 }, new[] { 56, 60, 63, 68 }, new[] { 56, 60, 65, 68 }, new[] { 55, 59, 62, 67 },
        new[] { 55, 60, 63, 67 }, new[] { 58, 62, 65, 70 }, new[] { 56, 60, 63, 68 }, new[] { 55, 59, 62, 65 },
    };
    static readonly int[][] Triad =
    {
        new[] { 60, 63, 67 }, new[] { 60, 63, 68 }, new[] { 60, 65, 68 }, new[] { 59, 62, 67 },
        new[] { 60, 63, 67 }, new[] { 58, 62, 65 }, new[] { 60, 63, 68 }, new[] { 59, 62, 65 },
    };
    // the harpsichord's broken chord: index p -> Triad[p % 3] + 12 * (p / 3)
    static readonly int[] Arp = { 0, 4, 3, 4, 2, 4, 3, 4, 1, 4, 3, 4, 5, 4, 3, 2 };
    // the theme: (bar of the 8-bar cycle, 16th step, length in 16ths, midi)
    static readonly (int b, int s, int l, int n)[] Theme =
    {
        (0,0,4,67),(0,4,2,72),(0,6,2,74),(0,8,6,75),(0,14,2,74),
        (1,0,4,72),(1,4,4,75),(1,8,4,80),(1,12,4,79),
        (2,0,6,77),(2,6,2,75),(2,8,4,74),(2,12,2,72),(2,14,2,74),
        (3,0,8,71),(3,8,2,74),(3,10,2,77),(3,12,4,79),
        (4,0,6,79),(4,6,2,80),(4,8,4,79),(4,12,2,75),(4,14,2,72),
        (5,0,4,74),(5,4,2,77),(5,6,2,74),(5,8,8,70),
        (6,0,4,72),(6,4,4,68),(6,8,4,72),(6,12,4,75),
        (7,0,4,77),(7,4,4,74),(7,8,4,71),(7,12,4,74),
    };

    static float[] manor, calm;

    static void ComposeManor()
    {
        rng = new System.Random(1100);
        stepLen = SR * 60.0 / BPM / 4.0;
        N = (int)Math.Round(Bars * 16 * stepLen);
        kickB = new float[N]; drumB = new float[N]; bassB = new float[N]; musB = new float[N];
        fxB = new float[N]; verbB = new float[N]; echoB = new float[N]; gateB = new float[N];
        kicks.Clear(); snares.Clear();
        float step = (float)(stepLen / SR), barSec = 16f * step;

        (float, float)[] bassBright = { (4, 0.25f), (8, 0.7f), (16, 0.9f), (24, 0.9f), (28, 1.15f), (36, 1f), (40, 0.6f) };

        for (int bar = 0; bar < Bars; bar++)
        {
            bool A = bar < 8, B = bar >= 8 && bar < 16, C = bar >= 16 && bar < 24, D = bar >= 24 && bar < 28, E = bar >= 28 && bar < 36, F = bar >= 36;
            int c = bar < 24 ? bar % 8 : bar < 28 ? bar - 24 : bar < 36 ? bar - 28 : bar - 36;
            int root = Root[c];
            bool creep = bar >= 4 && bar < 8;                  // the beat creeping into the build-up
            bool full = B || C || E || F;

            // ---------------- drums ----------------
            if (creep || full)
                for (int beat = 0; beat < 4; beat++)
                {
                    if (bar == 39 && beat == 3) continue;     // a breath before the loop folds back
                    Kick(At(bar, beat * 4), creep ? 0.45f + 0.12f * (bar - 4) : 1f, creep ? 0.85f : 1f);
                }
            if (full)
            {
                Snare(At(bar, 4), 0.95f); Snare(At(bar, 12), 1f);
                if ((C || E) && bar % 2 == 1) Snare(At(bar, 14), 0.18f, 1.2f, 0f);
                if (C || E) { Tambourine(At(bar, 4), 0.35f); Tambourine(At(bar, 12), 0.4f); }
            }
            if (creep)
                foreach (int st in new[] { 2, 6, 10, 14 }) Hat(At(bar, st), 0.5f + 0.1f * (bar - 4), 0.04f);
            if (B || F)
                for (int st = 0; st < 16; st += 2) Hat(At(bar, st), st % 4 == 2 ? 1.0f : 0.45f, st % 4 == 2 ? 0.05f : 0.03f);
            if (C || E)
                for (int st = 0; st < 16; st++)
                {
                    bool open = st == 14 && bar % 2 == 1;
                    Hat(At(bar, st), open ? 0.8f : st % 4 == 2 ? 1.0f : st % 2 == 0 ? 0.5f : 0.3f, open ? 0.15f : st % 4 == 2 ? 0.045f : 0.018f, open ? 5800f : 7500f);
                }
            if (E) for (int st = 0; st < 16; st += 4) Ride(At(bar, st + 2), 0.45f);
            if (bar == 15) { Tom(At(bar, 12), 0.6f, 160f); Tom(At(bar, 13), 0.6f, 135f); Tom(At(bar, 14), 0.65f, 110f); Tom(At(bar, 15), 0.7f, 88f); }
            if (bar == 23) for (int st = 8; st < 16; st++) Tom(At(bar, st), 0.5f + 0.03f * (st - 8), 190f * Mathf.Pow(0.88f, st - 8));
            if (bar == 35) { Tom(At(bar, 12), 0.6f, 150f); Tom(At(bar, 13.5), 0.6f, 120f); Tom(At(bar, 15), 0.7f, 90f); }
            if (bar == 7)
                for (float st = 8; st < 16; st += st < 12 ? 1f : 0.5f) Snare(At(bar, st), 0.15f + 0.25f * (st - 8) / 8f, 1f, 0f);
            if (bar == 26 || bar == 27)
            {   // the roll into the peak: eighths, sixteenths, thirty-seconds
                int k = bar - 26;
                for (float st = 0; st < 16; st += k == 0 ? (st < 8 ? 2f : 1f) : (st < 8 ? 1f : 0.5f))
                {
                    float u = (k * 16 + st) / 32f;
                    Snare(At(bar, st), 0.2f + 0.55f * u, 0.85f + 0.5f * u, 0f);
                }
            }

            // ---------------- bass ----------------
            float bright = Keys(bar, bassBright);
            if (creep)
                for (int st = 0; st < 16; st += 2)
                    PutAll(bassB, At(bar, st + 1), BassSynth(step * 1.6f, root, 0.32f + 0.05f * (bar - 4), Keys(bar + st / 16f, bassBright)), 1f);
            if (B || F)
                for (int st = 0; st < 16; st += 2)
                {
                    int n = st % 4 == 2 ? root + 12 : root;
                    if (c == 3 && st == 14) n = root + 4;   // a leading note under the G
                    PutAll(bassB, At(bar, st), BassSynth(step * 1.7f, n, st % 4 == 0 ? 0.36f : 0.42f, bright), 1f);
                }
            if (C || E)
                for (int st = 0; st < 16; st++)
                {
                    if (st % 4 == 1) continue;   // the gallop: 1 . 3 4
                    int n = st % 4 == 2 ? root + 12 : root;
                    if (E && st == 15 && bar % 2 == 1) n = root + 7;
                    PutAll(bassB, At(bar, st), BassSynth(step * 0.85f, n, st % 4 == 0 ? 0.36f : st % 4 == 2 ? 0.42f : 0.3f, bright), 1f);
                }
            if (D) SubDrone(At(bar, 0), barSec, root, 0.28f);

            // ---------------- organ ----------------
            float hold = barSec * 0.97f;
            if (A)
            {
                PutAll(musB, At(bar, 0), Organ(hold, root + 12, 0.16f, PedalSoft, 0.4f), 1f);
                if (creep) foreach (int n in Chord[c]) { var o = Organ(hold, n, 0.035f + 0.008f * (bar - 4), Flute, 0.3f); PutAll(musB, At(bar, 0), o, 1f); PutAll(verbB, At(bar, 0), o, 0.6f); }
            }
            if (B)
            {   // chord stabs on a dotted pulse: 0 . . 3 . . 6 . . . 10 . 12 . . .
                foreach (var (st, len) in new[] { (0, 2.5f), (3, 2.5f), (6, 3.5f), (10, 1.5f), (12, 3.5f) })
                    foreach (int n in Chord[c]) { var o = Organ(len * step, n, 0.05f, Principal, 0f, 0.12f); PutAll(musB, At(bar, st), o, 1f); PutAll(verbB, At(bar, st), o, 0.55f); }
                PutAll(musB, At(bar, 0), Organ(hold, root + 12, 0.08f, Pedal), 1f);
            }
            if (C || F)
                foreach (int n in Chord[c]) { var o = Organ(hold, n, C ? 0.033f : 0.045f, C ? Flute : Principal); PutAll(musB, At(bar, 0), o, 1f); PutAll(verbB, At(bar, 0), o, 0.7f); }
            if (C || F) PutAll(musB, At(bar, 0), Organ(hold, root + 12, 0.08f, Pedal), 1f);
            if (D || E)
            {
                foreach (int n in Chord[c]) { var o = Organ(hold, n, D ? 0.055f : 0.04f, Plenum); PutAll(musB, At(bar, 0), o, 1f); PutAll(verbB, At(bar, 0), o, 0.7f); }
                var p = Organ(hold, root, D ? 0.12f : 0.09f, Pedal); PutAll(musB, At(bar, 0), p, 1f); PutAll(verbB, At(bar, 0), p, 0.4f);
            }

            // ---------------- harpsichord ----------------
            float hv = A ? 0.18f + 0.006f * bar : C ? 0.1f : 0.13f;
            int stride = bar < 2 ? 2 : 1;
            for (int st = 0; st < 16; st += stride)
            {
                int p = Arp[st];
                int n = Triad[c][p % 3] + 12 * (p / 3) + (D || E ? 12 : 0);
                if (D && st >= 12) n += 12 - 12 * ((st - 12) % 2);   // a little flourish at the end of each bar
                float v = hv * (st % 4 == 0 ? 1f : 0.8f);
                var h = Harpsi(step * stride * 0.9f, n, v);
                PutAll(musB, At(bar, st), h, 1f); PutAll(verbB, At(bar, st), h, 0.35f); PutAll(echoB, At(bar, st), h, A || D ? 0.3f : 0.12f);
            }

            // ---------------- strings ----------------
            if (A || F)
                foreach (var (n, v) in new[] { (root, 0.09f), (root + 12, 0.11f), (root + 19, 0.07f) })
                {
                    var s = Strings(barSec, n, v * (A ? 1.25f + 0.02f * bar : 1f), 0.5f, 0.5f, 0.35f, false, false);
                    PutAll(musB, At(bar, 0), s, 1f); PutAll(verbB, At(bar, 0), s, 0.5f);
                }
            if (B || C || E)
                for (int st = 0; st < 16; st += 2)
                    foreach (var (n, v) in new[] { (root + 12, 0.14f), (root + 24, 0.08f) })
                    {
                        var s = Strings(step * 1.4f, n, v * (st % 4 == 0 ? 1f : 0.7f), 0.005f, 0.08f, 0.6f, true, false);
                        PutAll(musB, At(bar, st), s, 1f); PutAll(verbB, At(bar, st), s, 0.35f);
                    }
            if (D)
                foreach (var (n, v) in new[] { (root + 12, 0.12f), (root + 19, 0.09f), (root + 24, 0.07f) })
                {
                    var s = Strings(barSec, n, v, 0.08f, 0.3f, 0.7f, false, true);
                    PutAll(musB, At(bar, 0), s, 1f); PutAll(verbB, At(bar, 0), s, 0.5f);
                }

            // ---------------- fx ----------------
            if (bar == 8) Crash(At(8, 0), 0.55f);
            if (bar == 16) Crash(At(16, 0), 0.5f);
            if (bar == 24) { Crash(At(24, 0), 0.5f); Impact(At(24, 0), 0.5f); }
            if (bar == 28) { Crash(At(28, 0), 0.65f); Impact(At(28, 0), 0.45f); }
            if (bar == 36) Crash(At(36, 0), 0.35f);
            if (bar == 0 || bar == 24 || bar == 26)
            {
                var bl = Bell(bar == 26 ? 55 : 48, bar == 0 ? 0.22f : 0.3f);
                PutAll(fxB, At(bar, 0), bl, 1f); PutAll(verbB, At(bar, 0), bl, 0.8f);
            }
        }

        // ---------------- the theme ----------------
        foreach (var (b, s, l, n) in Theme)
        {
            float len = l * step * 0.92f;
            // bars 17-24: the reed lead, with a quiet octave below
            { var o = Organ(len, n, 0.13f, Lead, 0f, 0.15f); PutAll(musB, At(16 + b, s), o, 1f); PutAll(verbB, At(16 + b, s), o, 0.6f); PutAll(echoB, At(16 + b, s), o, 0.15f); }
            { var o = Organ(len, n - 12, 0.05f, Principal, 0f, 0.15f); PutAll(musB, At(16 + b, s), o, 1f); PutAll(verbB, At(16 + b, s), o, 0.5f); }
            // bars 29-36: full organ in octaves
            { var o = Organ(len, n, 0.12f, Plenum, 0f, 0.18f); PutAll(musB, At(28 + b, s), o, 1f); PutAll(verbB, At(28 + b, s), o, 0.7f); PutAll(echoB, At(28 + b, s), o, 0.15f); }
            { var o = Organ(len, n - 12, 0.07f, Lead, 0f, 0.18f); PutAll(musB, At(28 + b, s), o, 1f); PutAll(verbB, At(28 + b, s), o, 0.5f); }
            // bars 25-28: the first half, high and soft on a flute stop, in the breakdown
            if (b < 4) { var o = Organ(len, n + 12, 0.06f, Flute, 0.05f, 0.3f); PutAll(musB, At(24 + b, s), o, 1f); PutAll(verbB, At(24 + b, s), o, 0.9f); PutAll(echoB, At(24 + b, s), o, 0.3f); }
        }
        Riser(At(26, 0), At(27, 15.5), 0.3f);
        RevCymbal(At(28, 0), 1.8f, 0.45f);
        RevCymbal(At(8, 0), 1.2f, 0.3f);
    }

    static void MixManor()
    {
        var duckBass = Duck(0.65f, 0.16f);
        var duckMus = Duck(0.28f, 0.22f);
        var rv = Reverb(verbB, 2.4f, 0.86f, 0.4f);
        var gv = Reverb(gateB, 1.3f, 0.88f, 0.3f);
        var gate = Gate((float)(3 * stepLen / SR));
        var dl = Delay(echoB, (int)Math.Round(3 * stepLen), 0.4f);
        manor = new float[N];
        for (int i = 0; i < N; i++)
        {
            float wet = (rv[i] * 0.6f + dl[i] * 0.4f) * (0.5f + 0.5f * duckMus[i]);
            manor[i] = kickB[i] + bassB[i] * duckBass[i] + drumB[i] + musB[i] * duckMus[i] + fxB[i] + wet + gv[i] * gate[i] * 1.4f;
        }
        var hp = new Svf();
        manor = Wrap(manor, x => hp.Hp(x, 28f, 0.7f));   // nothing useful below the kick's fundamental
        Master(manor, 0.3f);
    }

    // ---------------- the calm bed: 60 BPM, 10 bars, exactly 40 s ----------------
    static void ComposeCalm()
    {
        rng = new System.Random(4040);
        const double cBpm = 60.0; const int cBars = 10;
        double cStep = SR * 60.0 / cBpm / 4.0;
        int n = (int)Math.Round(cBars * 16 * cStep);
        int CAt(int bar, double st) => (int)Math.Round((bar * 16 + st) * cStep);
        var dry = new float[n]; var send = new float[n]; var ech = new float[n];
        float step = (float)(cStep / SR), barSec = 16f * step;
        int[] prog = { 0, 1, 2, 3, 4, 5, 6, 7, 1, 3 };   // the theme's chords, then Ab and G to lead back to Cm

        for (int bar = 0; bar < cBars; bar++)
        {
            int c = prog[bar], root = Root[c];
            // the drone: overlapping soft flute-stop swells, so the chords melt into one another
            var p = Organ(barSec + 0.6f, root + 12, 0.16f, PedalSoft, 1.6f, 1.8f);
            PutAll(dry, CAt(bar, 0), p, 1f); PutAll(send, CAt(bar, 0), p, 0.6f);
            foreach (int k in Chord[c])
            {
                var o = Organ(barSec + 0.6f, k - 12, 0.045f, Flute, 2.2f, 2f);
                PutAll(dry, CAt(bar, 0), o, 1f); PutAll(send, CAt(bar, 0), o, 0.9f);
            }
            // a soft music-box bass on the one and the five
            var mb = MusicBox(Triad[c][0] - 12, 0.14f); PutAll(dry, CAt(bar, 0), mb, 1f); PutAll(send, CAt(bar, 0), mb, 0.5f);
            var mb2 = MusicBox(Triad[c][2] - 12, 0.08f); PutAll(dry, CAt(bar, 8), mb2, 1f); PutAll(send, CAt(bar, 8), mb2, 0.5f);
        }
        // the music box plays the theme an octave up, a little unsteady, as if winding down
        foreach (var (b, s, l, m) in Theme)
        {
            int at = CAt(b, s) + (int)((Rand() - 0.5f) * 0.03f * SR);
            var x = MusicBox(m + 12, 0.3f * (s == 0 ? 1f : 0.85f));
            PutAll(dry, at, x, 1f); PutAll(send, at, x, 0.7f); PutAll(ech, at, x, 0.35f);
        }
        foreach (var (b, s, m) in new[] { (8, 0, 79), (8, 4, 75), (8, 8, 74), (9, 0, 71), (9, 8, 74) })
        {
            var x = MusicBox(m + 12, 0.2f);
            int at = CAt(b, s) + (int)((Rand() - 0.5f) * 0.03f * SR);
            PutAll(dry, at, x, 1f); PutAll(send, at, x, 0.8f); PutAll(ech, at, x, 0.45f);
        }
        var rv = Reverb(send, 2.6f, 0.88f, 0.45f);
        var dl = Delay(ech, (int)Math.Round(6 * cStep), 0.45f);
        calm = new float[n];
        for (int i = 0; i < n; i++) calm[i] = dry[i] + rv[i] * 0.8f + dl[i] * 0.4f;
        var hp = new Svf();
        calm = Wrap(calm, x => hp.Hp(x, 30f, 0.7f));
        Master(calm, 0.12f, 0.708f);   // -3 dBFS: it's a bed
    }

    // =====================================================================================================
    //                                         SFX helpers
    // =====================================================================================================
    class Buf
    {
        public float[] s;
        public Buf(float seconds) { s = new float[(int)(seconds * SR)]; }
        public int N => s.Length;
        public void Osc(Func<float, float> wave, Func<float, float> freq, Func<float, float> amp, float start = 0f, float len = -1f)
        {
            int a = (int)(start * SR), b = len < 0 ? N : Mathf.Min(N, a + (int)(len * SR));
            float ph = 0f;
            for (int i = Mathf.Max(0, a); i < b; i++) { float t = (i - a) / (float)SR; ph += freq(t) / SR; s[i] += wave(ph) * amp(t); }
        }
        public void Noise(Func<float, float> cutoff, Func<float, float> amp, float start = 0f, float len = -1f)
        {
            int a = (int)(start * SR), b = len < 0 ? N : Mathf.Min(N, a + (int)(len * SR));
            float y = 0f;
            for (int i = Mathf.Max(0, a); i < b; i++)
            {
                float t = (i - a) / (float)SR;
                float k = 1f - Mathf.Exp(-2f * Mathf.PI * Mathf.Min(cutoff(t), SR * 0.45f) / SR);
                y += (ManorAudio.Noise() - y) * k;
                s[i] += y * amp(t) * 1.6f;
            }
        }
        // Deep noise: a 24 dB/oct low-pass, level-compensated so a low cutoff isn't automatically quiet.
        public void Rumble(Func<float, float> cutoff, Func<float, float> amp, float start = 0f, float len = -1f)
        {
            int a = (int)(start * SR), b = len < 0 ? N : Mathf.Min(N, a + (int)(len * SR));
            var f1 = new Svf(); var f2 = new Svf();
            for (int i = Mathf.Max(0, a); i < b; i++)
            {
                float t = (i - a) / (float)SR, fc = cutoff(t);
                s[i] += f2.Lp(f1.Lp(ManorAudio.Noise(), fc, 0.54f), fc, 1.31f) * amp(t) * Mathf.Sqrt(5000f / fc) * 0.9f;
            }
        }
        public void Band(Func<float, float> centre, float q, Func<float, float> amp, float start = 0f, float len = -1f)
        {
            int a = (int)(start * SR), b = len < 0 ? N : Mathf.Min(N, a + (int)(len * SR));
            var f = new Svf();
            for (int i = Mathf.Max(0, a); i < b; i++) { float t = (i - a) / (float)SR; s[i] += f.Bp(ManorAudio.Noise(), centre(t), q) * amp(t); }
        }
        public void HiNoise(Func<float, float> hp, Func<float, float> amp, float start = 0f, float len = -1f)
        {
            int a = (int)(start * SR), b = len < 0 ? N : Mathf.Min(N, a + (int)(len * SR));
            var f = new Svf();
            for (int i = Mathf.Max(0, a); i < b; i++) { float t = (i - a) / (float)SR; s[i] += f.Hp(ManorAudio.Noise(), hp(t), 0.7f) * amp(t); }
        }
        public void Add(float[] x, float start, float g)
        {
            int a = (int)(start * SR);
            for (int i = 0; i < x.Length && a + i < N; i++) if (a + i >= 0) s[a + i] += x[i] * g;
        }
        public void Filter(Func<float, float> f) { for (int i = 0; i < N; i++) s[i] = f(s[i]); }
    }
    static float Hann(float u) => u < 0f || u > 1f ? 0f : 0.5f - 0.5f * Mathf.Cos(u * Mathf.PI * 2f);
    static void Saturate(Buf b, float drive) { for (int i = 0; i < b.N; i++) b.s[i] = (float)Math.Tanh(b.s[i] * drive); }

    static void Grains(Buf b, int count, float from, float to, float lenMin, float lenMax, float fMin, float fMax, float ampMax, float bias, float q = 2.5f)
    {
        for (int k = 0; k < count; k++)
        {
            float u = Mathf.Pow(Rand(), bias);
            float at = Mathf.Lerp(from, to, u), len = Mathf.Lerp(lenMin, lenMax, Rand());
            float fc = ExpSweep(fMin, fMax, Rand()), amp = ampMax * Mathf.Lerp(0.3f, 1f, Rand());
            b.Band(t => fc, q, t => amp * Hann(t / len) * 2f, at, len);
        }
    }

    static void Room(Buf b, float size, float fb, float wet, float damp = 0.45f, float predelay = 0.012f)
    {
        float[] ms = { 29.7f, 37.1f, 41.1f, 43.7f };
        var wetBus = new float[b.N]; int pre = (int)(predelay * SR);
        for (int k = 0; k < ms.Length; k++)
        {
            var buf = new float[Mathf.Max(1, (int)(ms[k] * 0.001f * SR * size))]; int bi = 0; float lp = 0f;
            for (int i = 0; i < b.N; i++)
            {
                float x = i >= pre ? b.s[i - pre] : 0f, y = buf[bi];
                lp += (y - lp) * (1f - damp);
                buf[bi] = x + lp * fb; bi = (bi + 1) % buf.Length;
                wetBus[i] += y * 0.25f;
            }
        }
        foreach (float apMs in new[] { 5.0f, 1.7f })
        {
            var buf = new float[(int)(apMs * 0.001f * SR)]; int bi = 0;
            for (int i = 0; i < b.N; i++)
            {
                float bv = buf[bi], y = -0.7f * wetBus[i] + bv;
                buf[bi] = wetBus[i] + 0.7f * y; bi = (bi + 1) % buf.Length; wetBus[i] = y;
            }
        }
        for (int i = 0; i < b.N; i++) b.s[i] += wetBus[i] * wet;
    }

    // Rings an excitation through a bank of resonant band-passes (wood / metal / glass modes).
    static void Resonate(Buf b, float[] exc, (float f, float q, float g)[] modes)
    {
        foreach (var (f, q, g) in modes)
        {
            float w = 2f * Mathf.PI * f / SR, alpha = Mathf.Sin(w) / (2f * q), cw = Mathf.Cos(w), a0 = 1f + alpha;
            float x1 = 0, x2 = 0, y1 = 0, y2 = 0;
            for (int i = 0; i < b.N; i++)
            {
                float x = exc[i];
                float y = (alpha * x - alpha * x2 + 2f * cw * y1 - (1f - alpha) * y2) / a0;
                x2 = x1; x1 = x; y2 = y1; y1 = y;
                b.s[i] += y * g;
            }
        }
    }

    // One strike on iron (a latch, a ring handle, a mechanism): inharmonic modes, a contact click, a thump.
    static void IronStrike(Buf b, float at, float amp, float ratio, float bright, float ring)
    {
        float[] f = { 212f, 487f, 803f, 1176f, 1590f, 2290f, 3120f, 4370f };
        float[] d = { 0.75f, 0.55f, 0.42f, 0.32f, 0.24f, 0.16f, 0.1f, 0.06f };
        float[] g = { 0.7f, 1f, 0.8f, 0.65f, 0.5f, 0.38f, 0.28f, 0.18f };
        for (int k = 0; k < f.Length; k++)
        {
            float fk = f[k] * ratio, dk = d[k] * ring, gk = amp * g[k] * Mathf.Lerp(1f, 0.35f + 1.3f * bright, k / (f.Length - 1f)) * 0.35f;
            if (fk > 16000f) continue;
            b.Osc(Sine, t => fk * (1f + 0.004f * Exp(t, 0.05f)), t => gk * Exp(t, dk) * Mathf.Clamp01(t * 4000f), at, dk * 6f);
        }
        b.Noise(t => 9000f, t => amp * 0.9f * Exp(t, 0.0018f), at, 0.03f);
        b.Osc(Sine, t => ExpSweep(110f * Mathf.Min(1f, ratio * 1.5f), 50f, t / 0.08f), t => amp * 0.6f * Exp(t, 0.06f), at, 0.4f);
    }

    // A knock on heavy carved wood: an impulse rung through low, fairly damped wood modes, plus the contact.
    static readonly (float f, float q, float g)[] OakModes = { (72f, 9f, 1.2f), (118f, 11f, 1f), (186f, 12f, 0.85f), (263f, 13f, 0.7f), (397f, 14f, 0.5f), (588f, 15f, 0.35f), (870f, 14f, 0.22f), (1310f, 12f, 0.12f) };
    static void WoodHit(Buf b, float at, float amp, float scale, float soft = 0.002f, float q = 1f)
    {
        var exc = new float[b.N]; int a = (int)(at * SR);
        var lp = new Svf();
        for (int i = 0; i < (int)(0.03f * SR) && a + i < b.N; i++)
        {
            float t = i / (float)SR;
            exc[a + i] = lp.Lp(Noise(), 2500f / (soft * 500f), 0.7f) * Exp(t, soft) * amp * 6f;
        }
        var modes = new (float, float, float)[OakModes.Length];
        for (int k = 0; k < modes.Length; k++) modes[k] = (OakModes[k].f * scale, OakModes[k].q * q, OakModes[k].g);
        Resonate(b, exc, modes);
        b.Noise(t => 3000f, t => amp * 0.35f * Exp(t, 0.004f), at, 0.05f);
    }

    // A stick-slip creak: a pulse train whose rate follows `rate(t)` (Hz), jittered, exciting `modes`.
    static void Creak(Buf b, float at, float len, Func<float, float> rate, Func<float, float> amp, (float f, float q, float g)[] modes, float jitter = 0.15f, float gain = 1f)
    {
        var exc = new float[b.N]; float next = 0f;
        int a = (int)(at * SR), e = Mathf.Min(b.N, a + (int)(len * SR));
        for (int i = a; i < e; i++)
        {
            float t = (i - a) / (float)SR;
            if (t >= next)
            {
                exc[i] += (0.6f + 0.4f * Rand()) * amp(t) * gain;
                next = t + 1f / Mathf.Max(5f, rate(t)) * (1f - jitter + 2f * jitter * Rand());
            }
            exc[i] += Noise() * 0.03f * amp(t) * gain;
        }
        Resonate(b, exc, modes);
    }

    static readonly List<string> made = new();
    static void Save(string name, Buf b, float peak = Ceiling, float fadeOut = 0.01f)
    {
        peak = Mathf.Min(peak, Ceiling);
        float g = peak / Peak(b.s);
        int fi = 16, fo = Mathf.Min(b.N, (int)(fadeOut * SR));
        for (int i = 0; i < fi; i++) b.s[i] *= i / (float)fi;
        for (int i = 0; i < fo; i++) b.s[b.N - 1 - i] *= Smooth(i / (float)fo);
        for (int i = 0; i < b.N; i++) b.s[i] *= g;
        WriteWav($"{SfxDir}/{name}.wav", b.s);
        made.Add(name);
    }

    // =====================================================================================================
    //                                              SFX
    // =====================================================================================================
    // (Not rendered at present; see RenderSfx.) Thunder, built the way the real thing is made (the tortuous-channel model of thunder acoustics, after Few and
    // Ribner & Roy): a jagged 3D lightning channel is walked out metre by metre (the stroke from cloud to ground with
    // its branches, and the long horizontal channel inside the cloud). Every metre of it, when the stroke heats it,
    // sends out a short N-shaped pressure pulse that grows longer with distance; each reaches the listener at its true
    // travel time. Stretches of channel that lie square to the listener arrive all at once and add up into the claps;
    // stretches pointing at him smear out and cancel into the rumble; the nearest part gives the ripping crack. A few
    // return strokes re-light the main channel tens of ms apart. The air soaks up the highs the further each pulse
    // travels; hills and houses throw back echoes; then it's heard from inside the house: the walls muffle it, the
    // room rings, and the window panes rattle when the pressure peaks.
    //   near: a ground strike 200-320 m away.  far: a strike 4-5.5 km away, or (cloud only) lightning inside the cloud.
    static void Thunder(string name, bool near, int seed, float L, float peak, bool cloudOnly = false)
    {
        rng = new System.Random(seed);
        const float C = 343f;
        int n = (int)(L * SR);

        // ---- the channel: 1 m segments (midpoint, energy). Listener at the origin, 1.5 m up; z is up. ----
        var segs = new List<(Vector3 p, float e, bool main)>();
        float az = Rand() * Mathf.PI * 2f;
        Vector3 Hdir(float a) => new(Mathf.Cos(a), Mathf.Sin(a), 0f);
        float D = near ? 200f + 120f * Rand() : 4000f + 1500f * Rand();
        float H = near ? 2300f + 500f * Rand() : 2800f + 600f * Rand();   // cloud base
        Vector3 ground = Hdir(az) * D;
        Vector3 RandDir() { Vector3 v; do v = new Vector3(Noise(), Noise(), Noise()); while (v.sqrMagnitude > 1f || v.sqrMagnitude < 1e-4f); return v.normalized; }

        // A tortuous walk: straight runs (mean runMean m) between kinks, each kink a random nudge plus a steady bias.
        List<Vector3> Walk(Vector3 from, Vector3 dir, float length, Func<Vector3, Vector3> bias, float wander, float runMean, Func<Vector3, bool> stop)
        {
            var pts = new List<Vector3> { from }; Vector3 p = from, d = dir.normalized; float run = 0f;
            for (float s = 0f; s < length; s += 1f)
            {
                if (run <= 0f) { d = (d + RandDir() * wander + bias(p)).normalized; run = -runMean * Mathf.Log(1e-4f + Rand()); }
                run -= 1f; p += d;
                if (p.z < 0f) { p.z = -p.z; d.z = Mathf.Abs(d.z); }
                pts.Add(p);
                if (stop != null && stop(p)) break;
            }
            return pts;
        }
        void AddSegs(List<Vector3> pts, Func<float, float> energy, bool main)
        {
            for (int i = 1; i < pts.Count; i++) segs.Add(((pts[i - 1] + pts[i]) * 0.5f, energy(i / (float)pts.Count), main));
        }

        Vector3 top;
        if (!cloudOnly)
        {
            // the stroke, walked from where it hit the ground up into the cloud
            var stroke = Walk(ground, Vector3.up, H * 2f, p => Vector3.up * 0.4f, 0.65f, 14f, p => p.z >= H);
            AddSegs(stroke, u => 1f, true);
            top = stroke[stroke.Count - 1];
            // branches, forking off downward and out from the upper part of the stroke
            int nb = 4 + rng.Next(4);
            for (int k = 0; k < nb; k++)
            {
                var from = stroke[(int)(stroke.Count * (0.3f + 0.65f * Rand()))];
                Vector3 h = Hdir(Rand() * Mathf.PI * 2f);
                float len = 80f + 450f * Rand(), e0 = 0.25f + 0.2f * Rand();
                var br = Walk(from, h + Vector3.down * 0.7f, len, p => h * 0.15f + Vector3.down * 0.2f, 0.7f, 10f, p => p.z < 30f);
                AddSegs(br, u => e0 * (1f - 0.8f * u), false);
            }
        }
        else top = Hdir(az) * D + Vector3.up * H;
        // the channel inside the cloud: long, roughly level, weaker
        {
            Vector3 h = Hdir(az + (Rand() - 0.5f) * 2.4f + (cloudOnly ? 0f : Mathf.PI * 0.5f));
            float len = cloudOnly ? 3500f + 1500f * Rand() : near ? 1500f + 800f * Rand() : 2500f + 1000f * Rand();
            float zc = top.z, e0 = cloudOnly ? 0.7f : 0.5f;
            var ic = Walk(top, h, len, p => h * 0.3f + Vector3.up * Mathf.Clamp((zc - p.z) * 0.002f, -0.3f, 0.3f), 0.6f, 18f, null);
            AddSegs(ic, u => e0 * (0.6f + 0.4f * Perlin(u * 6f, seed * 0.01f)), cloudOnly);
            if (cloudOnly)
            {   // a second in-cloud channel branching off the first
                var from = ic[ic.Count / 3]; Vector3 h2 = Hdir(az + Mathf.PI * (0.3f + Rand()));
                AddSegs(Walk(from, h2, 1500f + 1000f * Rand(), p => h2 * 0.3f, 0.6f, 18f, null), u => 0.45f, false);
            }
        }

        // ---- the pulses ----
        Vector3 ear = new(0f, 0f, 1.5f);
        float rMin = float.MaxValue; foreach (var s in segs) rMin = Mathf.Min(rMin, (s.p - ear).magnitude);
        const int Bins = 14; const float BinStep = 1.22f;
        var bins = new float[Bins][]; for (int k = 0; k < Bins; k++) bins[k] = new float[n];
        // return strokes: the main channel lights up again tens of ms later, a bit weaker each time
        var strokes = new List<(float at, float e)> { (0f, 1f) };
        if (!cloudOnly) { float at = 0f; int extra = 2 + rng.Next(2); for (int k = 0; k < extra; k++) { at += 0.04f + 0.08f * Rand(); strokes.Add((at, 0.65f * Mathf.Pow(0.8f, k))); } }
        float onset = 0.025f;
        foreach (var s in segs)
        {
            float r = (s.p - ear).magnitude;
            int bin = Mathf.Clamp((int)(Mathf.Log(r / rMin) / Mathf.Log(BinStep)), 0, Bins - 1);
            var dst = bins[bin];
            float rr = r / 100f;
            foreach (var (sAt, sE) in strokes)
            {
                if (sAt > 0f && !s.main) continue;
                float e = s.e * sE;
                float T = 0.0024f * Mathf.Sqrt(e) * Mathf.Pow(rr, 0.25f) * (0.85f + 0.3f * Rand());   // half-length of the N-wave
                float A = e / Mathf.Pow(rr, 1.1f);
                float t0 = onset + sAt + (r - rMin) / C;
                int i0 = (int)(t0 * SR), len = Mathf.Max(2, (int)(2f * T * SR));
                if (i0 >= n) continue;
                for (int i = 0; i < len && i0 + i < n; i++) dst[i0 + i] += A * (1f - 2f * i / (float)len);   // + to -: the N
            }
        }
        // the air: each distance band low-passed for how far it travelled
        var mix = new float[n];
        for (int k = 0; k < Bins; k++)
        {
            float r = rMin * Mathf.Pow(BinStep, k + 0.5f);
            float fc = Mathf.Clamp(14000f * Mathf.Pow(r / 100f, -0.75f), 250f, 16000f);
            var f1 = new Svf(); var f2 = new Svf(); var x = bins[k];
            for (int i = 0; i < n; i++) mix[i] += f2.Lp(f1.Lp(x[i], fc, 0.6f), fc * 1.4f, 0.6f);
        }
        { var hp = new Svf(); for (int i = 0; i < n; i++) mix[i] = hp.Hp(mix[i], 22f, 0.7f); }

        // ---- the land: echoes back off hills, trees and houses, dull and scattered over a few seconds ----
        {
            var dull = new float[n]; var l1 = new Svf(); var l2 = new Svf();
            for (int i = 0; i < n; i++) dull[i] = l2.Lp(l1.Lp(mix[i], 900f, 0.6f), 900f, 0.6f);
            var echo = new float[n];
            for (int k = 0; k < 48; k++)
            {
                float d = 0.12f + 4f * Mathf.Pow(Rand(), 1.4f), g = (near ? 0.5f : 0.4f) * Mathf.Exp(-d / 1.6f) * (0.3f + 0.7f * Rand()) * (Rand() < 0.5f ? -1f : 1f);
                int di = (int)(d * SR);
                for (int i = di; i < n; i++) echo[i] += dull[i - di] * g;
            }
            for (int i = 0; i < n; i++) mix[i] += echo[i];
        }

        // ---- inside the house: the walls and glass take the top off; the panes rattle on the peaks ----
        var b = new Buf(L);
        {
            var l1 = new Svf(); var l2 = new Svf();
            float fc = near ? 5000f : 2200f;   // through the glass, a near crack keeps its edge
            for (int i = 0; i < n; i++) b.s[i] = l2.Lp(l1.Lp(mix[i], fc, 0.6f), fc * 1.6f, 0.6f);
        }
        float pk = Peak(b.s); for (int i = 0; i < n; i++) b.s[i] /= pk;
        Saturate(b, near ? 2.2f : cloudOnly ? 3.5f : 1.8f);   // ears and walls flatten the loudest claps a little
        {
            var env = new float[n]; float e = 0f;
            for (int i = 0; i < n; i++) { float a = Mathf.Abs(b.s[i]); e += (a - e) * (a > e ? 0.01f : 0.0004f); env[i] = e; }
            float emax = 0f; foreach (var v in env) emax = Mathf.Max(emax, v);
            const float Th = 0.3f;
            for (int i = 0; i < n; i += 64)
            {
                float u = env[i] / emax;
                if (u <= Th || Rand() > (u - Th) * 0.35f) continue;
                float at = i / (float)SR, len = 0.002f + 0.006f * Rand(), fcR = ExpSweep(1400f, 4200f, Rand()), amp = (near ? 0.12f : 0.05f) * u * (0.4f + 0.6f * Rand());
                b.Band(t => fcR, 3f, t => amp * Hann(t / len) * 2f, at, len);   // a pane buzzing in its frame
            }
        }
        Room(b, 2.4f, 0.8f, near ? 0.18f : 0.25f, 0.55f, 0.01f);
        Save(name, b, peak, 1.4f);
    }

    // Heavy rain on old glass, a 10 s seamless loop: the wash of the downpour outside, thousands of small drops
    // ticking on the pane, heavier drops thudding the glass (which buzzes in its lead cames), water running down it,
    // a gutter spilling, gusts. Everything is written circularly and filtered twice round the loop.
    static void RainWindow()
    {
        rng = new System.Random(707);
        const float L = 10f; int n = (int)(L * SR);
        var mix = new float[n]; var send = new float[n];
        float U(int i) => i / (float)n * Mathf.PI * 2f;   // whole cycles over the loop
        float Gust(int i) { float u = U(i); return 0.78f + 0.13f * Mathf.Sin(u * 2f + 0.4f) + 0.09f * Mathf.Sin(u * 5f + 1.9f); }

        // the wash
        {
            var src = new float[n]; for (int i = 0; i < n; i++) src[i] = Noise();
            var h = new Svf(); var l = new Svf(); var l2 = new Svf(); var bd = new Svf(); int idx = 0;
            var y = Wrap(src, x =>
            {
                int i = idx++ % n; float g = Gust(i);
                float wash = l2.Lp(l.Lp(h.Hp(x, 350f, 0.7f), 5200f + 1500f * (g - 0.78f) * 3f, 0.7f), 6500f, 0.7f);
                float body = bd.Bp(x, 900f, 0.6f);
                return (wash * 0.6f + body * 0.35f) * g;
            });
            for (int i = 0; i < n; i++) { mix[i] += y[i] * 0.5f; send[i] += y[i] * 0.3f; }
        }
        // small drops on the pane: short bright ticks
        for (int k = 0; k < 4200; k++)
        {
            int at = rng.Next(n); float g = Gust(at);
            float fc = ExpSweep(2200f, 7500f, Rand()), amp = 0.25f * Mathf.Pow(Rand(), 2.5f) * g, dec = 0.0015f + 0.004f * Rand();
            var f = new Svf(); int len = (int)(dec * 7f * SR);
            for (int i = 0; i < len; i++) { float t = i / (float)SR; float v = f.Bp(Noise(), fc, 3f) * Exp(t, dec) * Mathf.Clamp01(t * 8000f) * amp; Put(mix, at + i, v); Put(send, at + i, v * 0.3f); }
        }
        // fat drops: a dull tap on the glass and a tiny splash
        for (int k = 0; k < 260; k++)
        {
            int at = rng.Next(n); float amp = 0.3f * (0.3f + 0.7f * Rand()) * Gust(at);
            float f0 = 380f + 520f * Rand();
            var sp = new Svf(); float ph = Rand();
            for (int i = 0; i < (int)(0.06f * SR); i++)
            {
                float t = i / (float)SR; ph += f0 * (1f + 0.3f * Exp(t, 0.004f)) / SR;
                float v = (Sine(ph) * Exp(t, 0.01f) * 0.5f + sp.Bp(Noise(), 3400f, 1.5f) * Exp(t, 0.006f)) * amp * Mathf.Clamp01(t * 5000f);
                Put(mix, at + i, v); Put(send, at + i, v * 0.4f);
            }
        }
        // the pane buzzing in its leading when gusts throw the rain at it
        for (int k = 0; k < 70; k++)
        {
            int at = rng.Next(n); float amp = 0.035f * Gust(at) * Gust(at);
            var f = new Svf(); float fr = 1300f + 900f * Rand();
            for (int i = 0; i < (int)(0.05f * SR); i++) { float t = i / (float)SR; Put(mix, at + i, f.Bp(Noise(), fr, 12f) * Exp(t, 0.012f) * amp * 4f); }
        }
        // rivulets running down the glass: bubbly little rising blips
        for (int k = 0; k < 340; k++)
        {
            int at = rng.Next(n); float amp = 0.05f * (0.3f + 0.7f * Rand()), f0 = 500f + 900f * Rand(), len = 0.012f + 0.02f * Rand();
            float ph = 0f;
            for (int i = 0; i < (int)(len * SR); i++)
            {
                float t = i / (float)SR; ph += f0 * (1f + 0.8f * t / len) / SR;
                float v = Sine(ph) * Hann(t / len) * amp; Put(mix, at + i, v); Put(send, at + i, v * 0.5f);
            }
        }
        // the gutter overflowing somewhere above: a steady splatter, low and wet
        {
            var src = new float[n]; for (int i = 0; i < n; i++) src[i] = Noise();
            var f = new Svf(); var g = new Svf(); int idx = 0;
            var y = Wrap(src, x =>
            {
                int i = idx++ % n; float u = U(i);
                float m = 0.6f + 0.4f * Mathf.Sin(u * 37f) * Mathf.Sin(u * 11f + 0.7f);
                return g.Lp(f.Bp(x, 520f + 120f * Mathf.Sin(u * 23f), 1.4f), 1500f, 0.7f) * m;
            });
            for (int i = 0; i < n; i++) { mix[i] += y[i] * 0.12f; send[i] += y[i] * 0.2f; }
        }
        var rv = Reverb(send, 1.2f, 0.78f, 0.55f);
        for (int i = 0; i < n; i++) mix[i] += rv[i] * 0.45f;
        // through the old glass and into a stone room: lose some top end
        var tl = new Svf(); var th = new Svf();
        mix = Wrap(mix, x => th.Hp(tl.Lp(x, 7500f, 0.7f), 60f, 0.7f));
        Master(mix, 0.16f, 0.8f);
        WriteWav($"{SfxDir}/rain_window.wav", mix);
        made.Add("rain_window");
    }

    // A grandfather clock's gong rod: the hammer lifts with a click, falls, and the coiled rod rings with
    // inharmonic, slowly beating partials; the long case booms under it.
    static void ClockToll()
    {
        rng = new System.Random(1212);
        var b = new Buf(7.5f);
        const float hit = 0.14f;
        IronStrike(b, 0f, 0.05f, 3.2f, 0.9f, 0.1f);    // the hammer's lever clicks
        b.Noise(t => 2000f, t => 0.05f * Hann(t / 0.1f), 0.02f, 0.1f);   // the hammer arm swinging up and over
        float f = 98f;
        (float r, float d, float g)[] P = { (1f, 5.5f, 1f), (2.02f, 3.6f, 0.75f), (2.76f, 2.6f, 0.5f), (3.98f, 1.9f, 0.32f), (5.41f, 1.2f, 0.24f), (7.18f, 0.7f, 0.16f), (9.7f, 0.4f, 0.1f), (12.6f, 0.2f, 0.06f) };
        foreach (var (r, d, g) in P)
            for (int s = -1; s <= 1; s += 2)
            {
                float fk = f * r * (1f + s * 0.0013f * r), gk = g * (s < 0 ? 0.55f : 0.45f), dk = d;
                b.Osc(Sine, t => fk, t => gk * Exp(t, dk) * Mathf.Clamp01(t * 2500f) * (1f + 0.2f * Exp(t, 0.05f)), hit, dk * 7f);
            }
        // the leather-faced hammer: a soft thump
        b.Noise(t => 1400f, t => 0.5f * Exp(t, 0.006f), hit, 0.05f);
        // the case: the strike booms through the wooden column
        WoodHit(b, hit, 0.35f, 1.15f, 0.004f, 1.4f);
        b.Osc(Sine, t => 98f, t => 0.25f * Exp(t, 0.6f) * Mathf.Clamp01(t * 500f), hit, 3f);
        Room(b, 2.2f, 0.82f, 0.25f, 0.5f, 0.02f);
        Save("clock_toll", b, Ceiling, 0.8f);
    }

    static readonly (float f, float q, float g)[] BoardModes = { (310f, 9f, 1f), (520f, 11f, 0.9f), (830f, 13f, 0.7f), (1240f, 14f, 0.5f), (1790f, 15f, 0.3f), (2600f, 14f, 0.15f) };
    static (float, float, float)[] Scale((float f, float q, float g)[] m, float s) { var o = new (float, float, float)[m.Length]; for (int k = 0; k < m.Length; k++) o[k] = (m[k].f * s, m[k].q, m[k].g); return o; }

    // An old floorboard under a step: the heel's thud on the joist, then the board creaking as it takes the weight.
    static void FloorCreak(string name, int seed, float creakAt, float len, float r0, float r1, float modeScale, float amp, bool twice)
    {
        rng = new System.Random(seed);
        var b = new Buf(1.4f);
        b.Osc(Sine, t => ExpSweep(95f, 60f, t / 0.05f), t => 0.25f * Exp(t, 0.04f) * Mathf.Clamp01(t * 2000f), 0f, 0.3f);
        WoodHit(b, 0f, 0.05f, 1.3f, 0.003f);
        float k0 = Rand() * 20f;
        Creak(b, creakAt, len, t => Mathf.Lerp(r0, r1, Smooth(t / len)) * (1f + 0.25f * (Perlin(t * 9f, k0) - 0.5f)),
              t => amp * Smooth(t / 0.05f) * Smooth((len - t) / 0.08f) * (0.6f + 0.6f * Perlin(t * 14f, k0 + 3f)), Scale(BoardModes, modeScale), 0.15f, 6f);
        if (twice) Creak(b, creakAt + len + 0.06f, len * 0.5f, t => r1 * 1.2f, t => amp * 0.6f * Hann(t / (len * 0.5f)), Scale(BoardModes, modeScale * 1.1f), 0.15f, 6f);
        Room(b, 1.3f, 0.75f, 0.22f, 0.5f, 0.01f);
        Save(name, b, 0.75f, 0.08f);
    }

    static readonly (float f, float q, float g)[] HingeModes = { (640f, 18f, 0.6f), (1130f, 22f, 0.5f), (1870f, 25f, 0.35f), (2950f, 25f, 0.2f) };

    // Carved oak double doors: the iron ring handle turned, the latch lifts, then both leaves swing open on old
    // hinges, one after the other, groaning, and settle against their stops.
    static void DoorHeavyOpen()
    {
        rng = new System.Random(5150);
        var b = new Buf(4.6f);
        IronStrike(b, 0.0f, 0.14f, 1.4f, 0.5f, 0.35f);          // the ring handle drops against its plate
        IronStrike(b, 0.16f, 0.1f, 2.3f, 0.8f, 0.25f);         // the latch bar lifts out of its keeper
        WoodHit(b, 0.17f, 0.25f, 1.1f);
        foreach (var (at, len, f0, scale, gain) in new[] { (0.35f, 2.3f, 70f, 1f, 1f), (0.62f, 2.1f, 95f, 1.18f, 0.8f) })
        {
            float k0 = at * 13f;
            Func<float, float> push = t => Smooth(t / 0.3f) * Smooth((len - t) / 0.5f) * (0.55f + 0.45f * Mathf.Sin(t / len * Mathf.PI));
            Creak(b, at, len, t => f0 * (1f + 0.7f * Perlin(t * 1.3f, k0)) + 20f * Mathf.Sin(t * 4f),
                  t => gain * push(t) * (0.5f + 0.7f * Perlin(t * 8f, k0 + 2f)), Scale(HingeModes, scale), 0.08f, 5f);
            Creak(b, at, len, t => 30f + 25f * Perlin(t * 2f, k0 + 7f), t => gain * 0.6f * push(t), Scale(OakModes, scale), 0.3f, 3f);   // the leaf's weight working the frame
            b.Rumble(t => 300f, t => 0.08f * gain * push(t), at, len);
        }
        b.Band(t => 400f + 300f * Smooth(t / 2f), 0.7f, t => 0.18f * Mathf.Sin(Mathf.Clamp01(t / 2.6f) * Mathf.PI), 0.4f, 2.6f);   // the draught of the hall beyond
        WoodHit(b, 2.95f, 0.35f, 0.95f, 0.004f);   // the leaves settle against their stops
        WoodHit(b, 3.08f, 0.25f, 1.05f, 0.004f);
        Saturate(b, 1.2f);
        Room(b, 2.6f, 0.84f, 0.4f, 0.45f, 0.025f);
        Save("door_heavy_open", b, 0.85f, 0.4f);
    }

    static void DoorHeavySlam()
    {
        rng = new System.Random(5151);
        const float hit = 0.28f;
        var b = new Buf(3.8f);
        b.Band(t => ExpSweep(200f, 600f, t / hit), 0.8f, t => 0.35f * Smooth(t / hit), 0f, hit);   // air shoved ahead of the leaves
        WoodHit(b, hit, 1.3f, 0.85f, 0.0025f);
        WoodHit(b, hit + 0.022f, 1.0f, 0.95f, 0.0025f);      // the second leaf a hair behind
        b.Osc(Sine, t => ExpSweep(70f, 36f, t / 0.5f), t => 1.2f * Exp(t, 0.35f) * Mathf.Clamp01(t * 2000f), hit, 2f);
        b.Rumble(t => ExpSweep(2500f, 200f, t / 0.3f), t => 0.35f * Exp(t, 0.08f), hit, 0.6f);
        IronStrike(b, hit + 0.04f, 0.4f, 2.2f, 0.8f, 0.3f);  // the latch drops home
        IronStrike(b, hit + 0.09f, 0.25f, 1.4f, 0.6f, 0.4f); // the ring handles swing and knock
        IronStrike(b, hit + 0.27f, 0.12f, 1.45f, 0.6f, 0.4f);
        float at = hit + 0.06f, amp = 0.3f;
        for (int k = 0; k < 6; k++) { WoodHit(b, at, amp, 1.6f + 0.1f * k, 0.002f, 1.5f); at += 0.035f * (1f + 0.4f * Rand()); amp *= 0.65f; }   // rattling in the frame
        Saturate(b, 1.5f);
        Room(b, 3f, 0.87f, 0.55f, 0.42f, 0.03f);
        Save("door_heavy_slam", b, Ceiling, 0.4f);
    }

    // A bookcase on a hidden track: the mechanism trips (a click, a latch, a counterweight thunk), then the whole
    // case grinds aside, iron wheels on a stone channel, books shuffling on the shelves, and stops with a thud.
    static void BookcaseSlide()
    {
        rng = new System.Random(8080);
        const float s0 = 0.55f, s1 = 3.9f;
        var b = new Buf(5.4f);
        IronStrike(b, 0.0f, 0.3f, 3.4f, 1f, 0.15f);          // click
        IronStrike(b, 0.1f, 0.4f, 1.6f, 0.6f, 0.3f);         // the latch drops
        b.Osc(Sine, t => ExpSweep(120f, 70f, t / 0.1f), t => 0.35f * Exp(t, 0.08f), 0.24f, 0.4f);   // a counterweight thunks inside the wall
        WoodHit(b, 0.24f, 0.4f, 0.8f, 0.004f);
        float Push(float t)
        {
            if (t < s0 || t > s1) return 0f;
            float u = t - s0;
            float heave = u < 0.5f ? Smooth(u / 0.5f) * 0.6f : 0.75f + 0.25f * Perlin(u * 2.5f, 4.4f);
            return heave * Smooth((s1 - t) / 0.25f);
        }
        // iron wheels and stone: stick-slip rung through heavy modes; the oak carcass groans with it
        Creak(b, 0f, s1 + 0.1f, t => 22f + 40f * Perlin(t * 1.7f, 2.2f), t => Push(t) * 1.1f,
              new[] { (88f, 10f, 1f), (143f, 12f, 0.9f), (231f, 14f, 0.7f), (366f, 15f, 0.5f), (590f, 15f, 0.3f), (940f, 14f, 0.2f) }, 0.35f);
        Creak(b, 0f, s1, t => 80f + 90f * Perlin(t * 0.9f, 6.1f), t => Push(t) * 0.35f * Perlin(t * 3f, 1.3f), Scale(BoardModes, 0.75f), 0.12f);
        b.Rumble(t => 160f + 120f * Perlin(t * 3f, 7.7f), t => 0.35f * Push(t) * (0.6f + 0.5f * Perlin(t * 11f, 3.3f)));
        b.Band(t => 1700f + 600f * Perlin(t * 2f, 8.8f), 1.5f, t => 0.06f * Push(t));
        Grains(b, 160, s0, s1, 0.003f, 0.012f, 1200f, 5000f, 0.14f, 1f);       // grit crunching in the track
        // books: dull little knocks of leather and paper, clustered on the jerks
        for (int k = 0; k < 45; k++)
        {
            float at = Mathf.Lerp(s0, s1, Rand());
            if (Push(at) < 0.3f) continue;
            WoodHit(b, at, 0.05f + 0.07f * Rand(), 2.6f + 1.2f * Rand(), 0.0015f, 0.6f);
        }
        // it stops dead: a heavy thud and the books settle
        WoodHit(b, s1 + 0.02f, 1f, 0.8f, 0.003f);
        b.Osc(Sine, t => ExpSweep(80f, 45f, t / 0.3f), t => 0.6f * Exp(t, 0.25f) * Mathf.Clamp01(t * 2000f), s1 + 0.02f, 1.2f);
        for (int k = 0; k < 5; k++) WoodHit(b, s1 + 0.06f + 0.05f * k + 0.03f * Rand(), 0.1f * Mathf.Pow(0.7f, k), 2.8f + Rand(), 0.0015f, 0.6f);
        Saturate(b, 1.3f);
        Room(b, 2.2f, 0.82f, 0.35f, 0.5f, 0.02f);
        Save("bookcase_slide", b, 0.85f, 0.4f);
    }

    // A flock bursting out: thirty bats' leathery wingbeats at 10-16 Hz, high chirps, the rush of air, all of
    // it streaming away into the dark.
    static void BatsFlutter()
    {
        rng = new System.Random(2626);
        var b = new Buf(1.7f);
        float Away(float t) => Smooth(t / 0.06f) * Exp(Mathf.Max(0f, t - 0.25f), 0.45f);
        for (int k = 0; k < 30; k++)
        {
            float st = 0.01f + 0.3f * Mathf.Pow(Rand(), 1.6f), dur = 0.5f + 0.8f * Rand(), rate = 10f + 6f * Rand();
            float fc = 1300f + 2200f * Rand(), amp = 0.1f + 0.12f * Rand();
            for (float t = 0f; t < dur; t += 1f / rate * (0.9f + 0.2f * Rand()))
            {
                float at = st + t, a = amp * Away(at) * Smooth(t / 0.05f);
                if (at > 1.6f) break;
                float fcc = fc * (1f - 0.35f * at);
                b.Band(x => fcc, 1.1f, x => a * Exp(x, 0.012f) * Mathf.Clamp01(x * 800f), at, 0.06f);       // the downstroke snap
                b.Noise(x => 900f, x => a * 0.4f * Hann(x / 0.03f), at + 0.02f, 0.03f);                    // the upstroke
            }
        }
        for (int k = 0; k < 34; k++)
        {
            float at = 0.03f + 1.1f * Mathf.Pow(Rand(), 1.5f), len = 0.008f + 0.02f * Rand();
            float f0 = 7500f + 3500f * Rand(), f1 = f0 * (0.6f + 0.2f * Rand()), amp = 0.06f * Away(at) * (0.4f + 0.6f * Rand());
            b.Osc(Sine, t => ExpSweep(f0, f1, t / len), t => amp * Hann(t / len), at, len);
        }
        b.Band(t => ExpSweep(1500f, 700f, t / 1.5f), 0.6f, t => 0.35f * Away(t));   // the rush of the flock
        var lp = new Svf(); int i0 = 0;
        b.Filter(x => { float t = i0++ / (float)SR; return lp.Lp(x, ExpSweep(12000f, 3000f, t / 1.5f), 0.7f); });   // flying off
        Room(b, 1.6f, 0.78f, 0.25f, 0.5f, 0.015f);
        Save("bats_flutter", b, 0.8f, 0.15f);
    }

    // Blowing out a candle: a short breath, the flame fluttering and tearing, the wick's sizzle and a wisp.
    static void CandleSnuff()
    {
        rng = new System.Random(3434);
        var b = new Buf(1.1f);
        b.Noise(t => 1600f, t => 0.6f * Smooth(t / 0.015f) * Exp(t, 0.07f), 0f, 0.4f);                     // "ff"
        b.Band(t => 700f, 0.8f, t => 0.4f * Smooth(t / 0.01f) * Exp(t, 0.06f), 0f, 0.35f);
        b.Rumble(t => 180f, t => 0.4f * Hann(t / 0.14f) * (0.5f + 0.5f * Mathf.Sin(t * Mathf.PI * 2f * 28f)), 0.02f, 0.14f);   // the flame fluttering
        Grains(b, 14, 0.06f, 0.4f, 0.002f, 0.006f, 2500f, 6000f, 0.12f, 2f);                                 // wick crackle
        b.HiNoise(t => 3500f, t => 0.05f * Smooth(t / 0.04f) * Exp(t, 0.25f), 0.08f, 0.9f);                   // smoke curling off
        Room(b, 1.0f, 0.7f, 0.15f, 0.5f, 0.008f);
        Save("candle_snuff", b, 0.6f, 0.2f);
    }

    // A dramatic organ chord for a fight starting: a short diminished stab, then full organ C minor held over a
    // pedal, with a timpani boom, dying into the stone.
    static void OrganSting()
    {
        rng = new System.Random(6660);
        var b = new Buf(4.2f);
        foreach (int n in new[] { 47, 50, 53, 56, 59 }) b.Add(Organ(0.17f, n, 0.12f, Plenum, 0f, 0.06f), 0f, 1f);   // B dim7
        b.Add(Organ(0.17f, 35, 0.18f, Pedal, 0f, 0.06f), 0f, 1f);
        const float hit = 0.24f;
        foreach (int n in new[] { 48, 55, 60, 63, 67, 72 }) b.Add(Organ(1.35f, n, 0.12f, Plenum, 0f, 0.35f), hit, 1f);
        b.Add(Organ(1.35f, 36, 0.22f, Pedal, 0f, 0.4f), hit, 1f);
        b.Add(Organ(1.35f, 24, 0.14f, PedalSoft, 0f, 0.4f), hit, 1f);
        // timpani on C
        b.Osc(Sine, t => ExpSweep(72f, 65.4f, t / 0.08f), t => 0.6f * Exp(t, 0.7f) * Mathf.Clamp01(t * 2000f), hit, 3f);
        b.Osc(Sine, t => 65.4f * 1.5f, t => 0.25f * Exp(t, 0.4f) * Mathf.Clamp01(t * 2000f), hit, 2f);
        b.Rumble(t => 600f, t => 0.2f * Exp(t, 0.03f), hit, 0.2f);
        Saturate(b, 1.1f);
        Room(b, 3.2f, 0.88f, 0.6f, 0.4f, 0.03f);
        Save("organ_sting", b, Ceiling, 0.8f);
    }

    // An old bed as someone sits up: the sheets, the frame creaking as the weight shifts, the springs squeaking
    // and twanging, and a last settle.
    static void BedCreak()
    {
        rng = new System.Random(9191);
        var b = new Buf(2.8f);
        (float, float, float)[] spring = { (1650f, 30f, 0.6f), (2480f, 35f, 0.5f), (3700f, 35f, 0.3f), (5200f, 30f, 0.15f) };
        b.Band(t => 2600f + 1500f * Perlin(t * 4f, 1f), 0.8f, t => 0.07f * Smooth(t / 0.2f) * Smooth((2.1f - t) / 0.4f) * Perlin(t * 9f, 2f));   // sheets
        Creak(b, 0.08f, 0.35f, t => 45f + 60f * t / 0.35f, t => 0.8f * Hann(t / 0.35f), Scale(BoardModes, 0.9f), 0.15f, 5f);                   // the frame starts
        Creak(b, 0.35f, 0.3f, t => 140f + 90f * Mathf.Sin(t * 20f), t => 0.5f * Hann(t / 0.3f), spring, 0.06f, 4f);                      // springs squeak
        Creak(b, 0.7f, 0.75f, t => 110f - 70f * Smooth(t / 0.75f) + 15f * Perlin(t * 8f, 4f), t => 1f * Smooth(t / 0.1f) * Smooth((0.75f - t) / 0.15f), Scale(BoardModes, 0.8f), 0.15f, 5f);   // the long groan as they sit up
        Creak(b, 0.9f, 0.4f, t => 180f + 120f * t, t => 0.35f * Hann(t / 0.4f), spring, 0.05f, 4f);
        // a coil spring twanging free
        b.Osc(Sine, t => 310f * (1f + 0.02f * Exp(t, 0.05f)), t => 0.05f * Exp(t, 0.35f) * Mathf.Clamp01(t * 3000f), 1.32f, 1.3f);
        b.Osc(Sine, t => 1240f, t => 0.025f * Exp(t, 0.18f) * Mathf.Clamp01(t * 3000f), 1.32f, 0.9f);
        Creak(b, 1.7f, 0.25f, t => 60f, t => 0.4f * Hann(t / 0.25f), Scale(BoardModes, 1.05f), 0.15f, 5f);                                      // settles
        Room(b, 1.2f, 0.74f, 0.2f, 0.5f, 0.01f);
        Save("bed_creak", b, 0.75f, 0.2f);
    }

    // The club below, heard up a stone stairwell: the last 10 beats (124 BPM) of music_club_muffled, rising from
    // silence, darker and more cavernous at first, opening up into exactly music_club_muffled by the last sample.
    // It ends on that loop's seam, so music_club_muffled started from sample 0 picks up the very next kick.
    static string StairDownBass()
    {
        var src = ReadWavMono16($"{MusicDir}/music_club_muffled.wav");
        int len = (int)Math.Round(10 * SR * 60.0 / 124.0);   // 10 beats = 4.839 s, starting on a kick
        var x = new float[len];
        for (int i = 0; i < len; i++) x[i] = src[src.Length - len + i];
        var wet = new float[len];
        // the stairwell: a tall stone shaft
        var b = new Buf(0f); b.s = (float[])x.Clone();
        var dryCopy = (float[])x.Clone();
        Room(b, 2.4f, 0.8f, 1f, 0.6f, 0.02f);
        for (int i = 0; i < len; i++) wet[i] = b.s[i] - dryCopy[i];
        var l1 = new Svf(); var l2 = new Svf();
        var y = new float[len];
        for (int i = 0; i < len; i++)
        {
            float u = i / (float)(len - 1);
            float fc = ExpSweep(55f, 180f, u);
            float dark = l2.Lp(l1.Lp(x[i] + wet[i] * 0.5f, fc, 0.7f), fc, 0.7f);
            float open = Smooth(Mathf.Clamp01((u - 0.35f) / 0.65f));
            float v = Mathf.Lerp(dark * 1.4f, x[i] + wet[i] * (1f - u) * 0.6f, open);
            y[i] = v * Mathf.Pow(u, 1.6f);
        }
        int fi = 16, fo = (int)(0.012f * SR);
        for (int i = 0; i < fi; i++) y[i] *= i / (float)fi;
        for (int i = 0; i < fo; i++) y[len - 1 - i] *= Smooth(i / (float)fo);
        float pk = Peak(y); if (pk > Ceiling) for (int i = 0; i < len; i++) y[i] *= Ceiling / pk;
        WriteWav($"{SfxDir}/stair_down_bass.wav", y);
        made.Add("stair_down_bass");
        return $"stair_down_bass: {len} samples from the tail of music_club_muffled ({src.Length} samples)";
    }

    static string RenderSfx()
    {
        Directory.CreateDirectory(SfxDir);
        // Thunder() isn't rendered: the Manor plays recorded thunder (thunder_1..5, from SfxSource/Thunder.mp4). To bring the
        // synthesized claps back: Thunder("thunder_near_0", true, 101, 8.5f, Ceiling); ("thunder_near_1", true, 202, 9.5f,
        // Ceiling); ("thunder_far_0", false, 303, 9f, 0.55f); ("thunder_far_1", false, 404, 10.5f, 0.5f, cloudOnly: true).
        RainWindow();
        ClockToll();
        FloorCreak("floor_creak_0", 11, 0.03f, 0.45f, 55f, 140f, 1f, 0.9f, false);
        FloorCreak("floor_creak_1", 22, 0.05f, 0.28f, 120f, 90f, 1.15f, 0.8f, true);
        FloorCreak("floor_creak_2", 33, 0.06f, 0.75f, 90f, 35f, 0.85f, 1f, false);
        DoorHeavyOpen();
        DoorHeavySlam();
        BookcaseSlide();
        BatsFlutter();
        CandleSnuff();
        OrganSting();
        BedCreak();
        return StairDownBass();
    }

    // ---------------- import ----------------
    static void ImportMusic(string n)
    {
        var imp = (AudioImporter)AssetImporter.GetAtPath($"{MusicDir}/{n}.wav");
        var s = imp.defaultSampleSettings;
        s.loadType = AudioClipLoadType.CompressedInMemory; s.compressionFormat = AudioCompressionFormat.Vorbis; s.quality = 0.7f;
        imp.defaultSampleSettings = s; imp.forceToMono = true; imp.SaveAndReimport();
    }
    static void ImportSfx(string n)
    {
        var imp = (AudioImporter)AssetImporter.GetAtPath($"{SfxDir}/{n}.wav");
        var s = imp.defaultSampleSettings;
        bool longOne = n.StartsWith("rain") || n.StartsWith("thunder");
        s.loadType = longOne ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.DecompressOnLoad;
        s.compressionFormat = longOne ? AudioCompressionFormat.Vorbis : AudioCompressionFormat.ADPCM;
        if (longOne) s.quality = 0.7f;
        imp.defaultSampleSettings = s; imp.forceToMono = true; imp.SaveAndReimport();
    }

    static string RenderMusic()
    {
        ComposeManor(); MixManor();
        WriteWav($"{MusicDir}/music_manor.wav", manor);
        int nm = manor.Length;
        ComposeCalm();
        WriteWav($"{MusicDir}/music_manor_calm.wav", calm);
        return $"music_manor: {nm} samples ({nm / (double)SR:0.000} s), {BPM} BPM, 16th = {stepLen:0.000} samples, {kicks.Count} kicks; music_manor_calm: {calm.Length} samples ({calm.Length / (double)SR:0.000} s)";
    }

    public static string MusicOnly()
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        string r = RenderMusic();
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        ImportMusic("music_manor"); ImportMusic("music_manor_calm");
        return $"{r} in {sw.ElapsedMilliseconds} ms";
    }

    public static string SfxOnly()
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        made.Clear();
        string r = RenderSfx();
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        foreach (var n in made) ImportSfx(n);
        return $"{made.Count} sounds: {string.Join(", ", made)}; {r}; {sw.ElapsedMilliseconds} ms";
    }

    public static string All()
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        string r = RenderMusic();
        made.Clear();
        string s = RenderSfx();
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        ImportMusic("music_manor"); ImportMusic("music_manor_calm");
        foreach (var n in made) ImportSfx(n);
        return $"{r}; {made.Count} sounds: {string.Join(", ", made)}; {s}; {sw.ElapsedMilliseconds} ms";
    }
}

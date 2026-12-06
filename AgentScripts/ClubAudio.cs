using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

// Audio for "The Basement": a foggy, strobing underground nightclub. Everything is synthesised here, 44.1 kHz.
//
// Music (Assets/Resources/Music):
//  music_club:         A minor (Phrygian Bb turn), EXACTLY 124 BPM, 4/4, 32 bars, a seamless loop. The grid is computed
//                      in double precision: one 16th = 44100*60/124/4 = 5334.677 samples, every hit lands on
//                      round(step * 5334.677), beat 1 of bar 1 is sample 0 and the loop is round(512 steps) = 2,731,355
//                      samples (61.9355 s). Four-on-the-floor kick, rolling sub bass, offbeat hats, claps, a filtered
//                      dub-chord stab on a dotted (3/16) pattern, a 16th arp, a haze pad; sidechain pumping.
//                      Bars 1-8 groove, 9-16 lift (arp, shakers, percs), 17-20 breakdown (no kick), 21-24 build
//                      (snare roll, riser), 25-32 peak, closing its filters back down into bar 1.
//  music_club_muffled: the same render heard through the ceiling: kick and bass (plus a whisper of the rest) through a
//                      steep ZERO-PHASE low-pass (forward + backward around the loop, so it stays sample-aligned with
//                      music_club) and a little room. Same length, crossfade-ready.
// Sfx (Assets/Resources/Sfx): club_crowd (12 s loop), stairs_step_0/1/2, glass_clink, bottle_slide, smoke_hiss,
//                      strobe_tick, door_iron_grind, door_iron_slam, stone_wind.
// Every loop is rendered with wrap-around (tails of the end flow into the start; filters run twice around the loop on
// pre-generated noise), so the seams are continuous. Everything is normalised to a -1.2 dBFS peak or lower.
// Re-runnable: ClubAudio.All()  (or ClubAudio.MusicOnly() / ClubAudio.SfxOnly())
public static class ClubAudio
{
    const int SR = 44100;
    const string MusicDir = "Assets/Resources/Music", SfxDir = "Assets/Resources/Sfx";
    const float Ceiling = 0.87f;   // -1.21 dBFS
    public const double BPM = 124.0;

    static System.Random rng = new(124);
    static float Rand() => (float)rng.NextDouble();
    static float Noise() => Rand() * 2f - 1f;
    static float Mtof(float m) => 440f * Mathf.Pow(2f, (m - 69f) / 12f);
    static float Exp(float t, float d) => Mathf.Exp(-t / d);
    static float ExpSweep(float a, float b, float u) => a * Mathf.Pow(b / a, Mathf.Clamp01(u));
    static float Smooth(float u) => u <= 0f ? 0f : u >= 1f ? 1f : u * u * (3f - 2f * u);
    static float Sine(float p) => Mathf.Sin(p * Mathf.PI * 2f);
    static float Frac(float x) => x - Mathf.Floor(x);
    static float Sq(float ph) => Frac(ph) < 0.5f ? 1f : -1f;

    static void Put(float[] b, int i, float v) { i %= b.Length; if (i < 0) i += b.Length; b[i] += v; }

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

    // RBJ biquad (fixed coefficients) for the steep zero-phase filters.
    class Biquad
    {
        float b0, b1, b2, a1, a2, x1, x2, y1, y2;
        public static Biquad LowPass(float fc, float q)
        {
            float w = 2f * Mathf.PI * fc / SR, al = Mathf.Sin(w) / (2f * q), c = Mathf.Cos(w), a0 = 1f + al;
            return new Biquad { b0 = (1f - c) / 2f / a0, b1 = (1f - c) / a0, b2 = (1f - c) / 2f / a0, a1 = -2f * c / a0, a2 = (1f - al) / a0 };
        }
        public static Biquad HighPass(float fc, float q)
        {
            float w = 2f * Mathf.PI * fc / SR, al = Mathf.Sin(w) / (2f * q), c = Mathf.Cos(w), a0 = 1f + al;
            return new Biquad { b0 = (1f + c) / 2f / a0, b1 = -(1f + c) / a0, b2 = (1f + c) / 2f / a0, a1 = -2f * c / a0, a2 = (1f - al) / a0 };
        }
        public float Run(float x)
        {
            float y = b0 * x + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2;
            x2 = x1; x1 = x; y2 = y1; y1 = y; return y;
        }
    }

    // ---------------- loop processing (wrap-around) ----------------
    // Processes a buffer twice around the loop and keeps the second pass, so the state at the seam is continuous.
    static float[] Wrap(float[] x, Func<float, float> process)
    {
        int n = x.Length; var o = new float[n];
        for (int pass = 0; pass < 2; pass++)
            for (int i = 0; i < n; i++) { float y = process(x[i]); if (pass == 1) o[i] = y; }
        return o;
    }
    static float[] WrapBackward(float[] x, Func<float, float> process)
    {
        int n = x.Length; var o = new float[n];
        for (int pass = 0; pass < 2; pass++)
            for (int i = n - 1; i >= 0; i--) { float y = process(x[i]); if (pass == 1) o[i] = y; }
        return o;
    }
    // Zero-phase low-pass around a loop: a Butterworth pair forward, then backward. No delay, so it stays aligned.
    static float[] ZeroPhaseLowPass(float[] x, float fc)
    {
        var f1 = Biquad.LowPass(fc, 0.5412f); var f2 = Biquad.LowPass(fc, 1.3066f);
        var y = Wrap(x, v => f2.Run(f1.Run(v)));
        var g1 = Biquad.LowPass(fc, 0.5412f); var g2 = Biquad.LowPass(fc, 1.3066f);
        return WrapBackward(y, v => g2.Run(g1.Run(v)));
    }

    static float[] Reverb(float[] bus, float size = 1.6f, float fb = 0.8f, float damp = 0.45f)
    {
        var combs = new (float[] buf, int i, float damp)[4];
        float[] ms = { 31.1f, 37.7f, 41.3f, 47.9f };
        for (int k = 0; k < 4; k++) combs[k] = (new float[(int)(ms[k] * 0.001f * SR * size)], 0, 0f);
        var aps = new (float[] buf, int i)[] { (new float[(int)(0.0051f * SR)], 0), (new float[(int)(0.0017f * SR)], 0) };
        return Wrap(bus, x =>
        {
            float sum = 0f;
            for (int k = 0; k < 4; k++)
            {
                var c = combs[k];
                float y = c.buf[c.i];
                c.damp += (y - c.damp) * (1f - damp);
                c.buf[c.i] = x + c.damp * fb;
                c.i = (c.i + 1) % c.buf.Length;
                combs[k] = c; sum += y;
            }
            sum *= 0.25f;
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
            lp += (y - lp) * 0.45f;            // each repeat darker
            hp += (lp - hp) * 0.012f;          // and thinner, so the echoes don't muddy the bass
            buf[bi] = x + (lp - hp) * feedback;
            bi = (bi + 1) % buf.Length;
            return y;
        });
    }

    // Circular look-ahead peak limiter: gain never exceeds what keeps |x| <= ceiling, ramps in over ~2.5 ms
    // before each peak (min filter + box blur), releases over ~60 ms. No delay: an offline limiter can look ahead.
    static void Limit(float[] x, float ceiling)
    {
        int n = x.Length, R = 110;
        var need = new float[n];
        for (int i = 0; i < n; i++) { float a = Mathf.Abs(x[i]); need[i] = a > ceiling ? ceiling / a : 1f; }
        var m = new float[n];
        for (int i = 0; i < n; i++)
        {
            float g = 1f;
            for (int j = -R; j <= R; j++) { int k = i + j; if (k < 0) k += n; else if (k >= n) k -= n; if (need[k] < g) g = need[k]; }
            m[i] = g;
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

    // Loud master: set the level, warm soft-knee saturation above 0.7, limit to the ceiling, normalise to it.
    static void Master(float[] x, float rmsTarget)
    {
        float g = rmsTarget / Rms(x);
        for (int i = 0; i < x.Length; i++)
        {
            float y = x[i] * g, a = Mathf.Abs(y);
            if (a > 0.7f) y = Mathf.Sign(y) * (0.7f + 0.3f * (float)Math.Tanh((a - 0.7f) / 0.3f));
            x[i] = y;
        }
        Limit(x, Ceiling);
        float k = Ceiling / Peak(x);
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

    // =====================================================================================================
    //                                              MUSIC
    // =====================================================================================================
    const int Bars = 32;
    static int N;
    static double stepLen;
    static float[] kickB, drumB, bassB, musB, fxB, verbB, echoB;
    static readonly List<int> kicks = new();

    static int At(int bar, double step) => (int)Math.Round((bar * 16 + step) * stepLen);

    // ---------------- drums ----------------
    static void Kick(int at, float vel, float body = 1f)
    {
        float ph = 0f; var bp = new Svf();
        int len = (int)(0.44f * SR);
        kicks.Add(((at % N) + N) % N);
        for (int i = 0; i < len; i++)
        {
            float t = i / (float)SR;
            ph += (t < 0.07f ? ExpSweep(200f, 50f, t / 0.07f) : ExpSweep(50f, 45f, (t - 0.07f) / 0.3f)) / SR;
            float amp = (t < 0.05f ? 1f : Exp(t - 0.05f, 0.2f)) * Smooth((0.44f - t) / 0.12f);
            float sine = Mathf.Sin(ph * Mathf.PI * 2f) * amp * body;
            float click = bp.Bp(Noise(), 3600f, 0.8f) * Mathf.Clamp01(t / 0.0003f) * Exp(t, 0.0022f) * 0.9f;
            float knock = Mathf.Sin(ph * Mathf.PI * 4f) * Exp(t, 0.018f) * 0.25f;   // the beater's mid knock
            float v = (float)Math.Tanh((sine + knock) * 1.5f) / (float)Math.Tanh(1.5f) + click;
            Put(kickB, at + i, v * vel);
        }
    }
    static void Clap(int at, float vel, float verbAmt = 0.35f)
    {
        var f = new Svf(); var h = new Svf();
        for (int i = 0; i < SR * 0.35f; i++)
        {
            float t = i / (float)SR;
            float env = Mathf.Max(Exp(t, 0.0035f), Mathf.Max(t > 0.010f ? Exp(t - 0.010f, 0.0035f) : 0f,
                        Mathf.Max(t > 0.019f ? Exp(t - 0.019f, 0.0035f) : 0f, t > 0.027f ? Exp(t - 0.027f, 0.09f) : 0f)));
            env *= Mathf.Clamp01(t / 0.0004f);
            float n = Noise();
            float v = (f.Bp(n, 1250f, 1.3f) * 2.2f + h.Hp(n, 5000f, 0.7f) * 0.35f) * env * vel;
            Put(drumB, at + i, v); Put(verbB, at + i, v * verbAmt);
        }
    }
    static void Snare(int at, float vel, float tone = 1f)
    {
        var f = new Svf(); float ph = 0f;
        for (int i = 0; i < SR * 0.25f; i++)
        {
            float t = i / (float)SR;
            ph += ExpSweep(240f, 180f, t / 0.04f) / SR;
            float v = Mathf.Sin(ph * Mathf.PI * 2f) * Exp(t, 0.045f) * 0.7f + f.Bp(Noise(), 2800f * tone, 0.8f) * Exp(t, 0.09f) * 1.7f;
            v = (float)Math.Tanh(v * 1.3f) * vel * Mathf.Clamp01(t / 0.0004f);
            Put(drumB, at + i, v); Put(verbB, at + i, v * 0.35f);
        }
    }
    static readonly float[] Metal = { 205.3f, 304.4f, 369.6f, 522.7f, 540f, 800f };
    // 808-style metal: six detuned squares through a high-pass, with a little noise for air.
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
    static void Shaker(int at, float vel)
    {
        var f = new Svf();
        for (int i = 0; i < SR * 0.08f; i++)
        {
            float t = i / (float)SR;
            float env = Mathf.Clamp01(t / 0.004f) * Exp(t, 0.018f);
            Put(drumB, at + i, f.Bp(Noise(), 7200f, 1.1f) * env * vel);
        }
    }
    // A woody "tok" percussion: a short pitched knock plus a rim of noise.
    static void Tok(int at, float vel, float freq)
    {
        float ph = 0f; var f = new Svf();
        for (int i = 0; i < SR * 0.12f; i++)
        {
            float t = i / (float)SR;
            ph += ExpSweep(freq * 1.25f, freq, t / 0.01f) / SR;
            float v = (Sine(ph) * Exp(t, 0.03f) + f.Bp(Noise(), 3200f, 1.5f) * Exp(t, 0.005f) * 0.7f) * vel;
            Put(drumB, at + i, v); Put(verbB, at + i, v * 0.25f); Put(echoB, at + i, v * 0.3f);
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
    // A reversed cymbal swelling up to exactly endAt, where it stops dead (with a 4 ms fade).
    static void RevCymbal(int endAt, float len, float vel)
    {
        var f = new Svf(); int n = (int)(len * SR);
        for (int i = 0; i < n; i++)
        {
            float tl = (n - i) / (float)SR;   // time left
            float v = f.Hp(Noise(), 4200f, 0.7f) * Exp(tl, len * 0.3f) * Mathf.Clamp01(tl / 0.004f) * vel;
            Put(fxB, endAt - n + i, v); Put(verbB, endAt - n + i, v * 0.3f);
        }
    }
    // A noise riser: a band sweeping up as it swells, ending at endAt.
    static void Riser(int startAt, int endAt, float vel)
    {
        var f = new Svf(); var g = new Svf(); int n = endAt - startAt;
        for (int i = 0; i < n; i++)
        {
            float u = i / (float)n;
            float fc = ExpSweep(350f, 7000f, u);
            float v = (f.Bp(Noise(), fc, 1.6f) + g.Hp(Noise(), fc * 1.4f, 0.7f) * 0.3f) * u * u * vel * Mathf.Clamp01((n - i) / (0.006f * SR));
            Put(fxB, startAt + i, v); Put(verbB, startAt + i, v * 0.5f);
        }
    }
    // Downlifter impact into the breakdown: a falling sub boom and a burst of noise.
    static void Impact(int at, float vel)
    {
        float ph = 0f; var f = new Svf();
        for (int i = 0; i < SR * 2.0f; i++)
        {
            float t = i / (float)SR;
            ph += ExpSweep(90f, 28f, t / 1.2f) / SR;
            float v = Sine(ph) * Exp(t, 0.6f) * Smooth((2f - t) / 0.4f) + f.Lp(Noise(), ExpSweep(6000f, 300f, t / 0.8f), 0.7f) * Exp(t, 0.35f) * 0.5f;
            v *= vel * Mathf.Clamp01(t / 0.002f);
            Put(fxB, at + i, v); Put(verbB, at + i, v * 0.35f);
        }
    }

    // ---------------- synths ----------------
    // Rolling sub bass: a sine sub with a pair of detuned saws through an enveloped 4-pole low-pass.
    static void Bass(int at, float lenSec, float midi, float vel, float bright)
    {
        float f = Mtof(midi), ph0 = 0f, ph1 = 0.31f, ph2 = 0.77f;
        var a = new Svf(); var b = new Svf();
        int tot = (int)((lenSec + 0.03f) * SR);
        for (int i = 0; i < tot; i++)
        {
            float t = i / (float)SR;
            float env = Mathf.Clamp01(t / 0.004f) * (t < lenSec ? 1f : Mathf.Clamp01(1f - (t - lenSec) / 0.03f)) * (0.78f + 0.22f * Exp(t, 0.05f));
            ph0 += f / SR; ph1 += f * 1.004f / SR; ph2 += f * 0.996f / SR;
            ph1 -= Mathf.Floor(ph1); ph2 -= Mathf.Floor(ph2);
            float sub = Mathf.Sin(ph0 * Mathf.PI * 2f);
            float saw = (Saw(ph1, f * 1.004f / SR) + Saw(ph2, f * 0.996f / SR)) * 0.5f;
            float cut = 110f + 170f * bright + 900f * bright * Exp(t, 0.035f);
            float y = sub * 0.95f + b.Lp(a.Lp(saw, cut, 1.6f), cut * 1.3f, 0.7f) * 0.6f;
            y = (float)Math.Tanh(y * 1.3f);
            Put(bassB, at + i, y * env * vel);
        }
    }
    // A long sub swell for the breakdown.
    static void SubDrone(int at, float lenSec, float midi, float vel)
    {
        float f = Mtof(midi), ph = 0f; int tot = (int)(lenSec * SR);
        for (int i = 0; i < tot; i++)
        {
            float t = i / (float)SR;
            ph += f / SR;
            float env = Smooth(t / (lenSec * 0.5f)) * Smooth((lenSec - t) / 0.3f);
            Put(bassB, at + i, (Mathf.Sin(ph * Mathf.PI * 2f) + 0.15f * Mathf.Sin(ph * Mathf.PI * 4f)) * env * vel);
        }
    }
    static readonly int[] Dub = { 0, 3, 7, 10, 14 };   // minor 9 "dub chord", moved in parallel
    static void Stab(int at, int root, float vel, float cut, float res, float lenSec = 0.13f, float echoAmt = 0.35f)
    {
        int tot = (int)((lenSec + 0.08f) * SR);
        var y = new float[tot];
        foreach (int iv in Dub)
        {
            float f = Mtof(root + iv);
            for (int d = 0; d < 2; d++)
            {
                float fd = f * (d == 0 ? 0.997f : 1.003f), ph = Rand(), dt = fd / SR;
                for (int i = 0; i < tot; i++) { ph += dt; ph -= Mathf.Floor(ph); y[i] += Saw(ph, dt) * 0.1f; }
            }
        }
        var a = new Svf(); var b = new Svf();
        for (int i = 0; i < tot; i++)
        {
            float t = i / (float)SR;
            float env = Mathf.Clamp01(t / 0.0015f) * Exp(t, 0.12f) * (t < lenSec ? 1f : Mathf.Clamp01(1f - (t - lenSec) / 0.08f));
            float fc = cut * (0.4f + 2.2f * Exp(t, 0.04f));
            float v = b.Lp(a.Lp(y[i], fc, res), fc * 1.2f, 0.8f) * env * vel;
            Put(musB, at + i, v); Put(verbB, at + i, v * 0.3f); Put(echoB, at + i, v * echoAmt);
        }
    }
    static void Pluck(int at, float midi, float vel, float cut, float echoAmt)
    {
        float f = Mtof(midi), ph0 = Rand(), ph1 = Rand(), dt0 = f / SR, dt1 = f * 1.006f / SR;
        var a = new Svf(); int tot = (int)(0.32f * SR);
        for (int i = 0; i < tot; i++)
        {
            float t = i / (float)SR;
            ph0 += dt0; ph0 -= Mathf.Floor(ph0); ph1 += dt1; ph1 -= Mathf.Floor(ph1);
            float x = Pulse(ph0, dt0, 0.3f) * 0.6f + Saw(ph1, dt1) * 0.4f;
            float env = Mathf.Clamp01(t / 0.001f) * Exp(t, 0.085f) * Smooth((0.32f - t) / 0.05f);
            float v = a.Lp(x, cut * (0.45f + 1.6f * Exp(t, 0.03f)), 2.4f) * env * vel;
            Put(musB, at + i, v); Put(verbB, at + i, v * 0.25f); Put(echoB, at + i, v * echoAmt);
        }
    }
    // The haze pad: slow, wide, detuned saws through a breathing low-pass, mostly reverb.
    static void Pad(int at, float lenSec, float midi, float vel)
    {
        float f = Mtof(midi); const float atk = 0.9f, rel = 1.6f;
        float[] det = { -0.008f, -0.003f, 0.003f, 0.008f };
        var ph = new float[4]; for (int k = 0; k < 4; k++) ph[k] = Rand();
        var a = new Svf(); var b = new Svf();
        int tot = (int)((lenSec + rel) * SR);
        for (int i = 0; i < tot; i++)
        {
            float t = i / (float)SR;
            float env = Smooth(t / atk) * (t < lenSec ? 1f : Smooth(1f - (t - lenSec) / rel));
            float x = 0f;
            for (int k = 0; k < 4; k++)
            {
                float dt = f * (1f + det[k] + 0.0015f * Mathf.Sin(t * (0.7f + k * 0.23f))) / SR;
                ph[k] += dt; ph[k] -= Mathf.Floor(ph[k]); x += Saw(ph[k], dt);
            }
            float fc = 650f + 350f * Mathf.Sin(t * 0.9f + midi);
            float v = b.Lp(a.Lp(x * 0.25f, fc, 1.1f), fc * 1.5f, 0.7f) * env * vel;
            Put(musB, at + i, v * 0.5f); Put(verbB, at + i, v * 1.2f);
        }
    }
    // Haze: breathy filtered noise drifting under everything. LFOs make whole cycles over the loop; noise pre-made.
    static void Haze(float vel)
    {
        var src = new float[N]; for (int i = 0; i < N; i++) src[i] = Noise();
        var f = new Svf(); var g = new Svf(); int idx = 0;
        var y = Wrap(src, x =>
        {
            float u = (idx++ % N) / (float)N * Mathf.PI * 2f;
            float fc = 900f + 500f * Mathf.Sin(u * 8f) + 250f * Mathf.Sin(u * 13f + 1f);
            return g.Lp(f.Bp(x, fc, 2.2f), 3000f, 0.7f) * (0.7f + 0.3f * Mathf.Sin(u * 16f));
        });
        for (int i = 0; i < N; i++) { musB[i] += y[i] * vel * 0.3f; verbB[i] += y[i] * vel; }
    }

    // Exponential interpolation through (bar position, value) keyframes. A repeated position is a jump.
    static float Keys(float pos, (float p, float v)[] k)
    {
        for (int i = 0; i < k.Length - 1; i++)
            if (pos >= k[i].p && pos < k[i + 1].p)
                return k[i].v * Mathf.Pow(k[i + 1].v / k[i].v, (pos - k[i].p) / (k[i + 1].p - k[i].p));
        return k[k.Length - 1].v;
    }
    static readonly (float, float)[] StabCut = { (0, 420), (8, 1300), (16, 2100), (16, 1000), (20, 650), (24, 3600), (30, 3600), (32, 420) };
    static readonly (float, float)[] ArpCut = { (0, 500), (8, 600), (16, 1900), (16, 1500), (20, 700), (24, 4200), (30, 3800), (32, 900) };
    static readonly (float, float)[] BassBright = { (0, 0.6f), (8, 1f), (16, 1.1f), (16, 0.8f), (20, 0.55f), (24, 1.3f), (30, 1.25f), (32, 0.6f) };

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

    static float[] full, muffled;

    static void ComposeClub()
    {
        rng = new System.Random(1240);
        stepLen = SR * 60.0 / BPM / 4.0;
        N = (int)Math.Round(Bars * 16 * stepLen);
        kickB = new float[N]; drumB = new float[N]; bassB = new float[N]; musB = new float[N];
        fxB = new float[N]; verbB = new float[N]; echoB = new float[N];
        kicks.Clear();

        int[] stabRoot = { 57, 57, 58, 55 };   // A  A  Bb  G   (per bar of each 4-bar cycle)
        int[] bassRoot = { 33, 33, 34, 31 };
        int[] arpShape = { 0, 12, 7, 0, 15, 12, 7, 10, 0, 12, 7, 3, 19, 15, 12, 7 };
        float step = (float)(stepLen / SR);

        for (int bar = 0; bar < Bars; bar++)
        {
            int c = bar % 4;
            bool brk = bar >= 16 && bar < 20, build = bar >= 20 && bar < 24, peak = bar >= 24, lift = bar >= 8 && bar < 16;
            bool preDrop(int beat) => bar == 23 && beat == 3;

            // ---- kick: four on the floor (out in the breakdown and on the beat before the drop)
            if (!brk)
                for (int beat = 0; beat < 4; beat++)
                    if (!preDrop(beat)) Kick(At(bar, beat * 4), 1f, build ? 0.8f : 1f);

            // ---- claps on 2 and 4, fills at phrase ends
            if (!brk && !build) { Clap(At(bar, 4), 1.1f); Clap(At(bar, 12), 1.15f); }
            if (bar == 7 || bar == 15) Clap(At(bar, 15), 0.3f);
            if (bar == 31) { Snare(At(bar, 13), 0.35f); Snare(At(bar, 14), 0.45f); Snare(At(bar, 15), 0.55f); }
            if (build)
            {   // the roll: quarters, eighths, sixteenths, then thirty-seconds into the drop
                int k = bar - 20; float inc = k == 0 ? 4f : k == 1 ? 2f : 1f;
                for (float st = 0; st < 16; st += (k == 3 && st >= 12 ? 0.5f : inc))
                {
                    float u = (k * 16 + st) / 64f;
                    Snare(At(bar, st), 0.18f + 0.42f * u, 0.8f + 0.7f * u);
                }
                if (bar == 20) Clap(At(bar, 4), 0.3f);
            }

            // ---- hats: crisp offbeats, open in the peak; 16th ticks in the lift, build and peak
            if (!brk)
                foreach (int st in new[] { 2, 6, 10, 14 })
                {
                    bool open = (peak && bar < 30) || (st == 14 && (bar % 8 == 7));
                    Hat(At(bar, st), open ? 0.95f : 1.2f, open ? 0.16f : 0.045f, open ? 5500f : 6000f, open ? 0.12f : 0.05f);
                }
            if (lift || build || peak)
                for (int st = 0; st < 16; st++)
                    if (st % 4 != 2) Hat(At(bar, st), (st % 2 == 1 ? 0.4f : 0.25f) * (build ? 0.6f + 0.4f * (bar - 20) / 3f : 1f), 0.013f, 9000f, 0f);
            if (brk && bar >= 18)
                for (int st = 2; st < 16; st += 4) Shaker(At(bar, st), 0.08f + 0.06f * (bar - 18));
            if ((bar >= 4 && bar < 16) || peak)
                for (int st = 0; st < 16; st++) Shaker(At(bar, st), st % 4 == 2 ? 0.45f : st % 2 == 1 ? 0.3f : 0.18f);
            if (peak && bar < 30) for (int st = 0; st < 16; st += 4) Ride(At(bar, st + 2), 0.55f);

            // ---- percussion: a syncopated tok and a lower answer
            if ((bar >= 4 && bar < 16) || peak)
            {
                Tok(At(bar, 3), 0.22f, 760f); Tok(At(bar, 11), 0.18f, 760f);
                if (bar % 2 == 1) Tok(At(bar, 14), 0.2f, 520f);
                if (lift || peak) Tok(At(bar, 7), 0.12f, 1020f);
            }

            // ---- rolling sub bass: three 16ths after every kick
            int r = bassRoot[c];
            if (!brk)
                for (int beat = 0; beat < 4; beat++)
                {
                    if (preDrop(beat)) continue;
                    for (int s = 1; s <= 3; s++)
                    {
                        float st = beat * 4 + s;
                        int n = r;
                        if (s == 3 && (beat == 1 || beat == 3)) n = r + 12;
                        if (c == 3 && beat == 3 && s == 3) n = r + 2;   // G walks up to A
                        if (c == 2 && beat == 3 && s == 3) n = r + 7;
                        float vel = s == 1 ? 0.55f : s == 2 ? 1f : 0.8f;
                        float bright = Keys(bar + st / 16f, BassBright);
                        Bass(At(bar, st), step * 0.82f, n, vel * 0.42f, bright);
                    }
                }
            if (bar == 16) SubDrone(At(16, 0), 4f * 16f * step, 33, 0.35f);

            // ---- the dub stab, on a dotted 3/16 pattern that restarts every two bars
            int sr = stabRoot[c];
            if (brk)
            {
                foreach (int st in new[] { 2, 10 })
                    Stab(At(bar, st), sr, 1.4f, Keys(bar + st / 16f, StabCut), 2.6f, 0.2f, 0.7f);
            }
            else
            {
                int baseStep = (bar % 2) * 16;
                for (int p = 2; p < 32; p += 3)
                {
                    int st = p - baseStep; if (st < 0 || st >= 16) continue;
                    if (preDrop(st / 4)) continue;
                    float pos = bar + st / 16f;
                    float cut = Keys(pos, StabCut);
                    if (peak) cut *= 1f + 0.35f * Mathf.Sin((pos % 2f) / 2f * Mathf.PI * 2f);
                    Stab(At(bar, st), sr, (p % 2 == 0 ? 1.3f : 1.05f) * (build ? 0.85f : 1f), cut, 2.4f);
                }
            }

            // ---- the arp: 16ths over the chord, in from the lift
            if (bar >= 8)
                for (int st = 0; st < 16; st++)
                {
                    if (preDrop(st / 4) && st > 12) continue;
                    float pos = bar + st / 16f;
                    float vel = (st % 4 == 0 ? 0.38f : 0.27f) * (bar < 10 ? 0.6f + 0.2f * (bar - 8) + 0.2f * st / 16f : 1f);
                    Pluck(At(bar, st), sr + 12 + arpShape[st], vel, Keys(pos, ArpCut), brk ? 0.55f : 0.25f);
                    if (peak && st % 2 == 0) Pluck(At(bar, st), sr + 24 + arpShape[st], vel * 0.35f, Keys(pos, ArpCut) * 1.3f, 0.3f);
                }

            // ---- fx
            if (bar == 0) Crash(At(0, 0), 0.5f);
            if (bar == 8) Crash(At(8, 0), 0.35f);
            if (bar == 16) { Crash(At(16, 0), 0.45f); Impact(At(16, 0), 0.7f); }
            if (bar == 24) { Crash(At(24, 0), 0.6f); Impact(At(24, 0), 0.45f); }
        }
        // the pad: one swell per chord change (A for two bars, then Bb, then G)
        for (int cyc = 0; cyc < Bars; cyc += 4)
        {
            bool brk = cyc == 16 || cyc == 20;
            float vel = brk ? 0.11f : cyc >= 24 ? 0.075f : 0.06f;
            foreach (var (b0, bars, root) in new[] { (0, 2, 57), (2, 1, 58), (3, 1, 55) })
            {
                foreach (int iv in new[] { 0, 3, 7, 14 }) Pad(At(cyc + b0, 0), bars * 16 * step, root + iv - 12, vel);
                if (brk) Pad(At(cyc + b0, 0), bars * 16 * step, root + 19, vel * 0.5f);
            }
        }
        Haze(0.05f);
        RevCymbal(At(24, 0), 2.2f, 0.5f);
        RevCymbal(At(32, 0), 1.6f, 0.4f);   // wraps into bar 1, beat 1
        RevCymbal(At(16, 0), 1.2f, 0.3f);
        Riser(At(20, 0), At(23, 15.5), 0.35f);
        Riser(At(30, 0), At(31, 15.5), 0.18f);
    }

    static void MixClub()
    {
        var duckBass = Duck(0.7f, 0.14f);   // bass notes start a 16th after the kick; this just clears the overlap
        var duckMus = Duck(0.55f, 0.26f);
        var rv = Reverb(verbB, 1.7f, 0.82f);
        var dl = Delay(echoB, (int)Math.Round(3 * stepLen), 0.5f);   // dotted 8th
        full = new float[N];
        var mixForMuffle = new float[N];
        for (int i = 0; i < N; i++)
        {
            float wet = (rv[i] * 0.55f + dl[i] * 0.45f) * (0.35f + 0.65f * duckMus[i]);
            float bass = bassB[i] * duckBass[i];
            float rest = drumB[i] + musB[i] * duckMus[i] + fxB[i] + wet;
            full[i] = kickB[i] * 1.0f + bass + rest;
            mixForMuffle[i] = kickB[i] + bass * 1.1f + rest * 0.12f;
        }
        Master(full, 0.33f);

        // Through the ceiling: everything above ~140 Hz is gone (24 dB/oct twice over, zero phase, so aligned).
        var lp = ZeroPhaseLowPass(mixForMuffle, 140f);
        var room = Reverb(lp, 1.1f, 0.72f, 0.6f);
        var roomLp = ZeroPhaseLowPass(room, 400f);
        muffled = new float[N];
        for (int i = 0; i < N; i++) muffled[i] = lp[i] + roomLp[i] * 0.35f;
        Master(muffled, 0.24f);
    }

    // =====================================================================================================
    //                                         SFX helpers (44.1 kHz)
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
            for (int i = a; i < b; i++) { float t = (i - a) / (float)SR; ph += freq(t) / SR; s[i] += wave(ph) * amp(t); }
        }
        // One-pole low-passed noise.
        public void Noise(Func<float, float> cutoff, Func<float, float> amp, float start = 0f, float len = -1f)
        {
            int a = (int)(start * SR), b = len < 0 ? N : Mathf.Min(N, a + (int)(len * SR));
            float y = 0f;
            for (int i = a; i < b; i++)
            {
                float t = (i - a) / (float)SR;
                float k = 1f - Mathf.Exp(-2f * Mathf.PI * Mathf.Min(cutoff(t), SR * 0.45f) / SR);
                y += (ClubAudio.Noise() - y) * k;
                s[i] += y * amp(t) * 1.6f;
            }
        }
        public void Band(Func<float, float> centre, float q, Func<float, float> amp, float start = 0f, float len = -1f)
        {
            int a = (int)(start * SR), b = len < 0 ? N : Mathf.Min(N, a + (int)(len * SR));
            var f = new Svf();
            for (int i = a; i < b; i++) { float t = (i - a) / (float)SR; s[i] += f.Bp(ClubAudio.Noise(), centre(t), q) * amp(t); }
        }
        public void HiNoise(Func<float, float> hp, Func<float, float> amp, float start = 0f, float len = -1f)
        {
            int a = (int)(start * SR), b = len < 0 ? N : Mathf.Min(N, a + (int)(len * SR));
            var f = new Svf();
            for (int i = a; i < b; i++) { float t = (i - a) / (float)SR; s[i] += f.Hp(ClubAudio.Noise(), hp(t), 0.7f) * amp(t); }
        }
    }
    static float Hann(float u) => u < 0f || u > 1f ? 0f : 0.5f - 0.5f * Mathf.Cos(u * Mathf.PI * 2f);
    static void Saturate(Buf b, float drive) { for (int i = 0; i < b.N; i++) b.s[i] = (float)Math.Tanh(b.s[i] * drive); }

    static void Grains(Buf b, int count, float from, float to, float lenMin, float lenMax, float fMin, float fMax, float ampMax, float bias)
    {
        for (int k = 0; k < count; k++)
        {
            float u = Mathf.Pow(Rand(), bias);
            float at = Mathf.Lerp(from, to, u), len = Mathf.Lerp(lenMin, lenMax, Rand());
            float fc = ExpSweep(fMin, fMax, Rand()), amp = ampMax * Mathf.Lerp(0.3f, 1f, Rand());
            b.Band(t => fc, 2.5f, t => amp * Hann(t / len) * 2f, at, len);
        }
    }

    // A stone/concrete space: four damped combs and two allpasses on top of the dry sound.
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

    // Rings an excitation through a bank of resonant band-passes (metal / glass / wood modes).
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

    // One strike on heavy iron plate: inharmonic modes, a contact click and the thump of the mass.
    static void IronStrike(Buf b, float at, float amp, float ratio, float bright, float ring)
    {
        float[] f = { 212f, 487f, 803f, 1176f, 1590f, 2290f, 3120f, 4370f };
        float[] d = { 0.75f, 0.55f, 0.42f, 0.32f, 0.24f, 0.16f, 0.1f, 0.06f };
        float[] g = { 0.7f, 1f, 0.8f, 0.65f, 0.5f, 0.38f, 0.28f, 0.18f };
        for (int k = 0; k < f.Length; k++)
        {
            float fk = f[k] * ratio, dk = d[k] * ring, gk = amp * g[k] * Mathf.Lerp(1f, 0.35f + 1.3f * bright, k / (f.Length - 1f)) * 0.35f;
            b.Osc(Sine, t => fk * (1f + 0.004f * Exp(t, 0.05f)), t => gk * Exp(t, dk) * Mathf.Clamp01(t * 4000f), at, dk * 6f);
        }
        b.Noise(t => 9000f, t => amp * 0.9f * Exp(t, 0.0018f), at, 0.03f);
        b.Osc(Sine, t => ExpSweep(110f * Mathf.Min(1f, ratio * 1.5f), 50f, t / 0.08f), t => amp * 0.8f * Exp(t, 0.07f), at, 0.4f);
        b.Noise(t => 700f, t => amp * 0.5f * Exp(t, 0.02f), at, 0.15f);
    }

    static readonly List<string> made = new();
    // Normalise to a peak, short fade-in (0.4 ms) and fade-out (10 ms) so nothing clicks; never above the ceiling.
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
    //                                         the crowd (12 s loop)
    // =====================================================================================================
    // A source-filter voice: a glottal pulse (jitter, shimmer) plus breath, through three moving formants, with
    // fricative noise bursts, distance low-pass, written circularly into the loop.
    class VoiceCtl
    {
        public float[] f0, amp, F1, F2, F3, fric, fricFc;
        public float breath = 0.25f;
        public VoiceCtl(int n) { f0 = new float[n]; amp = new float[n]; F1 = new float[n]; F2 = new float[n]; F3 = new float[n]; fric = new float[n]; fricFc = new float[n]; }
        public int N => f0.Length;
    }
    static readonly float[,] Vowel = { { 800, 1250, 2600 }, { 560, 1800, 2550 }, { 340, 2200, 2900 }, { 560, 900, 2500 }, { 390, 950, 2400 }, { 700, 1650, 2500 }, { 520, 1350, 2500 } };

    static void RenderVoice(float[] bus, float[] send, int at, VoiceCtl v, float gain, float lpHz, float sendAmt, int seed)
    {
        var r = new System.Random(seed);
        float R() => (float)r.NextDouble() * 2f - 1f;
        int n = v.N;
        var src = new float[n];
        float ph = 0f, prev = 0f, jit = 1f, shim = 1f;
        for (int i = 0; i < n; i++)
        {
            float f0 = v.f0[i];
            ph += f0 * jit / SR;
            if (ph >= 1f) { ph -= 1f; jit = 1f + 0.025f * R(); shim = 1f + 0.12f * R(); }
            const float open = 0.6f;
            float g = ph < open ? 0.5f * (1f - Mathf.Cos(Mathf.PI * ph / open)) : Mathf.Cos(Mathf.PI * 0.5f * (ph - open) / (1f - open));
            float dg = (g - prev) * SR / (f0 * 5f); prev = g;
            src[i] = (dg * shim + R() * v.breath * (0.3f + 0.7f * g)) * v.amp[i];
        }
        var outp = new float[n];
        float[] q = { 5f, 8f, 10f }, gains = { 1f, 0.6f, 0.3f };
        for (int k = 0; k < 3; k++)
        {
            float[] F = k == 0 ? v.F1 : k == 1 ? v.F2 : v.F3;
            float x1 = 0, x2 = 0, y1 = 0, y2 = 0, alpha = 0, cw = 0;
            for (int i = 0; i < n; i++)
            {
                if ((i & 31) == 0) { float w = 2f * Mathf.PI * F[i] / SR; alpha = Mathf.Sin(w) / (2f * q[k]); cw = Mathf.Cos(w); }
                float x = src[i];
                float y = (alpha * x - alpha * x2 + 2f * cw * y1 - (1f - alpha) * y2) / (1f + alpha);
                x2 = x1; x1 = x; y2 = y1; y1 = y;
                outp[i] += y * gains[k];
            }
        }
        var fz = new Svf(); float lp = 0f, kLp = 1f - Mathf.Exp(-2f * Mathf.PI * lpHz / SR);
        for (int i = 0; i < n; i++)
        {
            float o = outp[i] * 3f;
            if (v.fric[i] > 0f) o += fz.Bp(R(), v.fricFc[i], 2f) * v.fric[i] * 0.6f;
            lp += (o - lp) * kLp;
            Put(bus, at + i, lp * gain); Put(send, at + i, lp * gain * sendAmt);
        }
    }

    static void SmoothArr(float[] a, float sec)
    {
        float k = 1f - Mathf.Exp(-1f / (sec * SR)), y = a[0];
        for (int i = 0; i < a.Length; i++) { y += (a[i] - y) * k; a[i] = y; }
    }

    // Raised-voice speech over loud music: words of one to three syllables, consonant bursts, falling intonation.
    static VoiceCtl Speech(System.Random r, float dur, float f0Base, float fScale)
    {
        float R01() => (float)r.NextDouble();
        var v = new VoiceCtl((int)((dur + 0.2f) * SR));
        int vow = r.Next(7);
        for (int i = 0; i < v.N; i++) { v.F1[i] = Vowel[vow, 0] * fScale; v.F2[i] = Vowel[vow, 1] * fScale; v.F3[i] = Vowel[vow, 2] * fScale; v.f0[i] = f0Base; }
        float t = 0.02f;
        while (t < dur)
        {
            int syl = 1 + r.Next(3);
            for (int s = 0; s < syl && t < dur; s++)
            {
                float len = 0.09f + 0.13f * R01(), stress = s == 0 ? 1f : 0.5f * R01();
                vow = r.Next(7);
                float f0 = f0Base * (1f + 0.14f * stress + 0.07f * (R01() * 2f - 1f)) * (1f - 0.12f * t / dur);
                int a = (int)(t * SR), b = Mathf.Min(v.N, (int)((t + len) * SR));
                bool cons = R01() < 0.6f;
                float cLen = cons ? 0.03f + 0.04f * R01() : 0f, cFc = new[] { 2600f, 4200f, 6200f, 3300f }[r.Next(4)];
                for (int i = a; i < b; i++)
                {
                    float u = (i - a) / (float)(b - a), tt = (i - a) / (float)SR;
                    float rise = Smooth((tt - cLen * 0.6f) / 0.03f), fall = Smooth((1f - u) / 0.35f);
                    v.amp[i] = rise * fall * (0.65f + 0.35f * stress);
                    v.F1[i] = Vowel[vow, 0] * fScale; v.F2[i] = Vowel[vow, 1] * fScale; v.F3[i] = Vowel[vow, 2] * fScale;
                    v.f0[i] = f0;
                    if (tt < cLen) { v.fric[i] = Hann(tt / cLen) * (0.5f + 0.5f * R01()); v.fricFc[i] = cFc; }
                }
                t += len;
            }
            t += R01() < 0.2f ? 0.25f + 0.4f * R01() : 0.02f + 0.1f * R01();
        }
        SmoothArr(v.f0, 0.03f); SmoothArr(v.F1, 0.02f); SmoothArr(v.F2, 0.02f); SmoothArr(v.F3, 0.02f); SmoothArr(v.amp, 0.008f);
        return v;
    }

    // "Wooo!": a pitch that leaps up, holds with a wobble and falls away, on an "oo" opening to "oh".
    static VoiceCtl Whoop(float lo, float hi, float len, float fScale, bool yeah)
    {
        var v = new VoiceCtl((int)((len + 0.1f) * SR)); v.breath = 0.45f;
        for (int i = 0; i < v.N; i++)
        {
            float t = i / (float)SR, u = Mathf.Clamp01(t / len);
            float f = u < 0.25f ? ExpSweep(lo, hi, u / 0.25f) : u < 0.6f ? hi : ExpSweep(hi, lo * 1.1f, (u - 0.6f) / 0.4f);
            v.f0[i] = f * (1f + 0.025f * Mathf.Sin(t * 2f * Mathf.PI * 6f) * Smooth((u - 0.2f) * 4f));
            v.amp[i] = Smooth(u / 0.12f) * Smooth((1f - u) / 0.4f);
            int a = yeah ? (u < 0.15f ? 2 : u < 0.4f ? 1 : 0) : (u < 0.5f ? 4 : 3);
            v.F1[i] = Vowel[a, 0] * fScale; v.F2[i] = Vowel[a, 1] * fScale; v.F3[i] = Vowel[a, 2] * fScale;
            // F1 rises with pitch when shouting (the jaw drops)
            v.F1[i] = Mathf.Max(v.F1[i], v.f0[i] * 1.2f);
        }
        SmoothArr(v.F1, 0.04f); SmoothArr(v.F2, 0.04f); SmoothArr(v.F3, 0.04f);
        return v;
    }

    static float[] crowd, crowdSend;
    static void Crowd()
    {
        rng = new System.Random(4545);
        const float L = 12f; int n = (int)(L * SR);
        crowd = new float[n]; crowdSend = new float[n];
        var r = new System.Random(77);
        float R01() => (float)r.NextDouble();

        // babble: thirty-odd people talking over the music at various distances
        for (int k = 0; k < 34; k++)
        {
            bool female = k % 2 == 0;
            float f0 = female ? 195f + 60f * R01() : 110f + 40f * R01();
            float fScale = female ? 1.15f : 1f;
            float dist = R01();   // 0 near, 1 far
            float gain = Mathf.Lerp(0.5f, 0.12f, dist);
            float lpHz = Mathf.Lerp(5500f, 1600f, dist);
            int phrases = 2 + r.Next(3);
            for (int p = 0; p < phrases; p++)
            {
                float start = R01() * L, dur = 1f + 2.2f * R01();
                var v = Speech(r, dur, f0 * (1f + 0.15f * dist), fScale);
                RenderVoice(crowd, crowdSend, (int)(start * SR), v, gain, lpHz, Mathf.Lerp(0.25f, 0.8f, dist), 100 * k + p);
            }
        }
        // whoops and "yeah!"s
        (float at, float lo, float hi, float len, float fs, bool yeah, float gain)[] shouts =
        {
            (1.3f, 330f, 720f, 0.8f, 1.15f, false, 0.55f),
            (4.1f, 170f, 290f, 0.6f, 1f, true, 0.5f),
            (4.35f, 300f, 640f, 0.9f, 1.15f, false, 0.35f),
            (7.6f, 260f, 560f, 0.7f, 1f, false, 0.4f),
            (9.9f, 190f, 330f, 0.55f, 1f, true, 0.38f),
            (10.4f, 360f, 780f, 0.75f, 1.15f, false, 0.3f),
        };
        int sd = 9000;
        foreach (var s in shouts)
            RenderVoice(crowd, crowdSend, (int)(s.at * SR), Whoop(s.lo, s.hi, s.len, s.fs, s.yeah), s.gain, 4500f, 0.5f, sd++);
        // two cheer swells: a dozen voices at once on "aah"/"yeah", a roar of breath under them
        foreach (var (at, len, size) in new[] { (3.6f, 2.4f, 1f), (9.3f, 1.8f, 0.6f) })
        {
            for (int k = 0; k < 14; k++)
            {
                float st = at + 0.35f * R01(), ln = len * (0.6f + 0.4f * R01());
                float f0 = (k % 2 == 0 ? 220f : 140f) * (1f + 0.4f * R01());
                var v = Whoop(f0, f0 * (1.2f + 0.4f * R01()), ln, k % 2 == 0 ? 1.15f : 1f, k % 3 == 0);
                RenderVoice(crowd, crowdSend, (int)(st * SR), v, 0.16f * size, 3500f, 0.7f, sd++);
            }
            var f = new Svf(); int a = (int)(at * SR), m = (int)((len + 0.6f) * SR);
            for (int i = 0; i < m; i++)
            {
                float u = i / (float)m;
                float v = f.Bp(Noise(), 1100f, 0.6f) * Smooth(u / 0.2f) * Smooth((1f - u) / 0.6f) * 0.22f * size;
                Put(crowd, a + i, v); Put(crowdSend, a + i, v * 0.8f);
            }
            for (int k = 0; k < 10; k++)   // scattered hand claps
            {
                int c0 = (int)((at + 0.2f + R01() * len) * SR); var g = new Svf();
                for (int i = 0; i < SR * 0.05f; i++)
                {
                    float t = i / (float)SR, v = g.Bp(Noise(), 1400f + 600f * R01(), 1.4f) * Exp(t, 0.008f) * 0.25f * size;
                    Put(crowd, c0 + i, v); Put(crowdSend, c0 + i, v);
                }
            }
        }
        // room tone: a low murmur bed, pre-made noise wrapped through the filter so it loops
        {
            var src = new float[n]; for (int i = 0; i < n; i++) src[i] = Noise();
            var f = new Svf(); var g = new Svf(); int idx = 0;
            var bed = Wrap(src, x =>
            {
                float u = (idx++ % n) / (float)n * Mathf.PI * 2f;
                return (f.Bp(x, 520f, 0.9f) * 0.6f + g.Lp(x, 220f, 0.7f) * 0.5f) * (0.8f + 0.2f * Mathf.Sin(u * 3f));
            });
            for (int i = 0; i < n; i++) { crowd[i] += bed[i] * 0.06f; crowdSend[i] += bed[i] * 0.06f; }
        }
        var rv = Reverb(crowdSend, 1.5f, 0.8f, 0.5f);
        var mix = new float[n];
        for (int i = 0; i < n; i++) mix[i] = crowd[i] + rv[i] * 0.5f;
        var tone = new Svf();
        mix = Wrap(mix, x => tone.Lp(x, 6500f, 0.7f));
        // gentle glue, then the ceiling
        Master(mix, 0.12f);
        float k2 = 0.85f / Peak(mix); for (int i = 0; i < n; i++) mix[i] *= k2;
        WriteWav($"{SfxDir}/club_crowd.wav", mix);
        made.Add("club_crowd");
    }

    // =====================================================================================================
    //                                            one-shot sfx
    // =====================================================================================================
    // A footstep on concrete stairs with a steel nosing: heel thud, grit, the steel edge ringing briefly, toe slap.
    static void Step(string name, float toeAt, float metal, float ratio, float grit, float weight, bool metalOnToe)
    {
        var b = new Buf(0.75f);
        b.Osc(Sine, t => ExpSweep(110f, 55f, t / 0.05f), t => weight * Exp(t, 0.035f) * Mathf.Clamp01(t * 3000f));
        b.Noise(t => 700f, t => 0.7f * weight * Exp(t, 0.022f));
        b.Noise(t => 9000f, t => 0.35f * Exp(t, 0.0012f));
        Grains(b, 16, 0f, 0.1f, 0.003f, 0.01f, 1500f, 6500f, 0.3f * grit, 1.6f);
        float mAt = metalOnToe ? toeAt : 0.002f;
        (float f, float d, float g)[] modes = { (1380f, 0.13f, 1f), (2490f, 0.1f, 0.8f), (3710f, 0.075f, 0.6f), (5150f, 0.05f, 0.45f), (6800f, 0.03f, 0.3f), (8900f, 0.02f, 0.2f) };
        foreach (var (f, d, g) in modes)
        {
            float fk = f * ratio, gk = g * metal * 0.22f;
            b.Osc(Sine, t => fk, t => gk * Exp(t, d) * Mathf.Clamp01(t * 6000f), mAt, d * 6f);
        }
        b.Noise(t => 12000f, t => metal * 0.4f * Exp(t, 0.0009f), mAt, 0.01f);
        // toe slap
        b.Osc(Sine, t => ExpSweep(150f, 80f, t / 0.03f), t => 0.5f * weight * Exp(t, 0.02f) * Mathf.Clamp01(t * 3000f), toeAt, 0.15f);
        b.Noise(t => 1800f, t => 0.45f * Exp(t, 0.012f), toeAt, 0.08f);
        b.Band(t => 3200f, 0.8f, t => 0.14f * grit * Hann(t / 0.06f), toeAt + 0.008f, 0.06f);   // a scuff
        Saturate(b, 1.3f);
        Room(b, 1.05f, 0.74f, 0.3f, 0.5f, 0.008f);
        Save(name, b, 0.8f);
    }

    static void Glass()
    {
        var b = new Buf(1.8f);
        // two tumblers touching: each rings its rim modes (ratios ~1 : 2.8 : 5.4), split slightly so they beat
        foreach (var (f0, amp, at) in new[] { (1870f, 1f, 0f), (2290f, 0.8f, 0f), (1870f, 0.25f, 0.045f), (2290f, 0.2f, 0.047f) })
        {
            float[] ratio = { 1f, 2.79f, 5.38f, 8.9f }, dec = { 0.9f, 0.38f, 0.16f, 0.06f }, g = { 1f, 0.45f, 0.22f, 0.1f };
            for (int k = 0; k < 4; k++)
                for (int s = -1; s <= 1; s += 2)
                {
                    float fk = f0 * ratio[k] * (1f + s * 0.0009f), gk = amp * g[k] * 0.25f, dk = dec[k];
                    b.Osc(Sine, t => fk, t => gk * Exp(t, dk) * Mathf.Clamp01(t * 8000f), at, dk * 7f);
                }
            b.Noise(t => 14000f, t => amp * 0.35f * Exp(t, 0.0006f), at, 0.01f);
        }
        Room(b, 0.9f, 0.7f, 0.15f, 0.4f, 0.006f);
        Save("glass_clink", b, 0.75f);
    }

    static void BottleSlide()
    {
        const float T = 1.3f;
        var b = new Buf(2.0f);
        float V(float t) => t < 0.06f ? Smooth(t / 0.06f) : t > T ? 0f : Mathf.Pow(1f - (t - 0.06f) / (T - 0.06f), 0.7f);
        var exc = new float[b.N]; float next = 0f;
        for (int i = 0; i < b.N; i++)
        {
            float t = i / (float)SR, v = V(t);
            if (v <= 0f) continue;
            exc[i] += Noise() * 0.06f * v;
            if (t >= next) { exc[i] += (0.3f + 0.7f * Rand()) * 0.5f * v; next = t + 1f / (70f + 300f * v) * (0.7f + 0.6f * Rand()); }
        }
        Resonate(b, exc, new[] { (1150f, 45f, 0.5f), (2480f, 60f, 0.35f), (3720f, 70f, 0.22f), (5200f, 80f, 0.14f) });   // the glass bottle
        Resonate(b, exc, new[] { (185f, 5f, 0.9f), (410f, 7f, 0.6f), (760f, 8f, 0.4f) });                            // the hollow wooden bar
        b.Band(t => 1800f + 900f * V(t), 0.9f, t => 0.35f * V(t));                                                     // the hiss of glass on varnish
        b.Band(t => 380f + 90f * Mathf.Sin(t * 2f * Mathf.PI * 4.5f), 4f, t => 0.1f * V(t));                          // liquid sloshing
        // it stops: a wooden knock, the glass rings once, the drink rocks
        b.Osc(Sine, t => ExpSweep(230f, 160f, t / 0.02f), t => 0.3f * Exp(t, 0.025f) * Mathf.Clamp01(t * 4000f), T, 0.2f);
        b.Noise(t => 3500f, t => 0.15f * Exp(t, 0.004f), T, 0.03f);
        b.Osc(Sine, t => 1150f, t => 0.1f * Exp(t, 0.25f), T, 1f);
        b.Osc(Sine, t => 2480f, t => 0.05f * Exp(t, 0.12f), T, 0.6f);
        b.Band(t => 330f + 60f * Mathf.Sin(t * 2f * Mathf.PI * 3f), 5f, t => 0.06f * Exp(t, 0.15f) * Mathf.Clamp01(t * 50f), T + 0.02f, 0.5f);
        Room(b, 1.2f, 0.7f, 0.18f);
        Save("bottle_slide", b, 0.8f, 0.05f);
    }

    static void SmokeHiss()
    {
        const float on = 0.04f, off = 1.6f;
        var b = new Buf(2.6f);
        float Env(float t) => t < on ? 0f : t < off ? Smooth((t - on) / 0.06f) * (1f - 0.15f * (t - on) / (off - on)) : Exp(t - off, 0.22f);
        float Turb(float t) => 1f + 0.35f * (Mathf.PerlinNoise(t * 38f, 2.2f) - 0.5f) + 0.2f * (Mathf.PerlinNoise(t * 9f, 7.7f) - 0.5f);
        float Sputter(float t) => t < on + 0.22f ? 0.55f + 0.45f * Mathf.PerlinNoise(t * 60f, 1.1f) : 1f;
        // solenoid valve opens: a tick and a small knock
        b.Noise(t => 7000f, t => 0.5f * Exp(t, 0.001f), 0f, 0.02f);
        b.Osc(Sine, t => ExpSweep(190f, 90f, t / 0.02f), t => 0.35f * Exp(t, 0.015f) * Mathf.Clamp01(t * 3000f), 0f, 0.1f);
        // the pressurised hiss: bright noise bands, turbulence, a faint nozzle whistle
        b.HiNoise(t => 1600f, t => 0.55f * Env(t) * Turb(t) * Sputter(t));
        b.Band(t => 3400f + 300f * Mathf.PerlinNoise(t * 3f, 4f), 1.2f, t => 0.5f * Env(t) * Turb(t) * Sputter(t));
        b.Band(t => 7000f, 1.5f, t => 0.35f * Env(t) * Turb(t));
        b.Osc(Sine, t => 5300f + 120f * Mathf.PerlinNoise(t * 4f, 9f), t => 0.02f * Env(t));
        // the cloud billowing out: a soft low whoomph of air
        b.Noise(t => 320f, t => 0.35f * Env(t) * Exp(Mathf.Max(0f, t - on), 0.5f));
        // valve shuts
        b.Noise(t => 6000f, t => 0.25f * Exp(t, 0.001f), off, 0.02f);
        Room(b, 1.4f, 0.74f, 0.22f);
        Save("smoke_hiss", b, 0.75f, 0.1f);
    }

    static void StrobeTick()
    {
        var b = new Buf(0.12f);
        b.HiNoise(t => 3000f, t => 1f * Exp(t, 0.0005f), 0f, 0.01f);                               // the trigger snap
        b.Band(t => 6500f, 3f, t => 0.6f * Exp(t, 0.004f), 0f, 0.05f);                              // xenon zap
        b.Osc(Sine, t => 9400f, t => 0.05f * Exp(t, 0.02f) * Mathf.Clamp01(t * 8000f), 0f, 0.1f);   // capacitor whine
        b.Osc(p => Sq(p) * 0.5f, t => 120f, t => 0.04f * Exp(t, 0.012f), 0f, 0.08f);                // mains buzz
        Room(b, 0.5f, 0.6f, 0.12f);
        Save("strobe_tick", b, 0.13f, 0.02f);   // quiet: about -18 dBFS peak
    }

    // A heavy rusted iron door dragged open over stone: a bolt thrown back, three heaving pushes of rust stick-slip
    // ringing through the plate, the hinge groaning, the bottom edge grinding grit, then it swings free and booms
    // into the wall.
    static void DoorGrind()
    {
        const float dragEnd = 3.3f, hit = 3.72f, L = 6.2f;
        var b = new Buf(L);
        IronStrike(b, 0.0f, 0.5f, 1.6f, 0.6f, 0.5f);      // the bolt
        IronStrike(b, 0.08f, 0.22f, 1.75f, 0.8f, 0.3f);
        float Push(float t)
        {
            if (t < 0.3f || t > dragEnd) return 0f;
            float heave = 0.55f + 0.45f * Mathf.Sin((t - 0.3f) / 1.0f * Mathf.PI * 2f - Mathf.PI * 0.5f) * -1f;
            return Smooth((t - 0.3f) / 0.25f) * Smooth((dragEnd - t) / 0.2f) * heave;
        }
        var exc = new float[b.N]; var creak = new float[b.N];
        float next = 0f, nextC = 0f;
        for (int i = 0; i < b.N; i++)
        {
            float t = i / (float)SR, p = Push(t);
            if (p <= 0f) continue;
            if (t >= next)
            {   // a rust slip: the plate lurches and rings
                exc[i] += (0.4f + 0.6f * Rand()) * p;
                float rate = 7f + 26f * Mathf.PerlinNoise(t * 1.4f, 3.3f) * p;
                next = t + 1f / rate * (0.8f + 0.4f * Rand());
            }
            exc[i] += Noise() * 0.04f * p;
            // hinge groan: a fast, pitched stick-slip (~60-140 Hz) that wanders
            if (t >= nextC)
            {
                creak[i] += (0.7f + 0.3f * Rand()) * p;
                float f = 62f + 70f * Mathf.PerlinNoise(t * 1.1f, 8.8f) + 15f * Mathf.Sin(t * 5f);
                nextC = t + 1f / f * (0.94f + 0.12f * Rand());
            }
        }
        Resonate(b, exc, new[] { (88f, 12f, 1.0f), (141f, 15f, 1.1f), (233f, 20f, 1f), (317f, 25f, 0.8f), (452f, 30f, 0.7f), (611f, 35f, 0.55f), (868f, 40f, 0.4f), (1240f, 50f, 0.3f), (1790f, 55f, 0.2f) });
        Resonate(b, creak, new[] { (430f, 7f, 0.5f), (790f, 9f, 0.4f), (1380f, 11f, 0.25f), (2150f, 12f, 0.12f) });
        // the bottom edge grinding over stone, grit crunching
        b.Noise(t => 300f + 250f * Mathf.PerlinNoise(t * 4f, 2.2f), t => 0.5f * Push(t) * (0.6f + 0.4f * Mathf.PerlinNoise(t * 13f, 5.5f)));
        b.Band(t => 1500f + 700f * Mathf.PerlinNoise(t * 3f, 9.9f), 2f, t => 0.22f * Push(t));
        Grains(b, 140, 0.35f, dragEnd, 0.003f, 0.014f, 900f, 5200f, 0.35f, 1f);
        // free swing: a rush of air from the dark
        b.Band(t => ExpSweep(500f, 220f, t / (hit - dragEnd)), 0.9f, t => 0.25f * Mathf.Sin(Mathf.Clamp01(t / (hit - dragEnd + 0.15f)) * Mathf.PI), dragEnd - 0.1f, hit - dragEnd + 0.25f);
        // BOOM: it slams into the wall
        b.Osc(Sine, t => ExpSweep(68f, 34f, t / 0.5f), t => 1.3f * Exp(t, 0.5f) * Mathf.Clamp01(t * 3000f), hit, 2f);
        b.Noise(t => ExpSweep(2500f, 200f, t / 0.3f), t => 0.9f * Exp(t, 0.09f), hit, 0.8f);
        IronStrike(b, hit, 1f, 0.42f, 0.5f, 1.8f);
        IronStrike(b, hit + 0.11f, 0.3f, 0.45f, 0.6f, 1f);   // it bounces back once
        IronStrike(b, hit + 0.19f, 0.15f, 1.9f, 0.9f, 0.4f);  // the bolt rattles
        Saturate(b, 1.4f);
        Room(b, 2.8f, 0.86f, 0.5f, 0.4f, 0.03f);
        Save("door_iron_grind", b, Ceiling, 0.3f);
    }

    static void DoorSlam()
    {
        const float hit = 0.3f;
        var b = new Buf(3.6f);
        b.Band(t => ExpSweep(250f, 700f, t / hit), 0.8f, t => 0.5f * Smooth(t / hit), 0f, hit);   // air pushed ahead of the door
        b.Noise(t => 12000f, t => 1.1f * Exp(t, 0.002f), hit, 0.03f);
        b.Osc(Sine, t => ExpSweep(80f, 32f, t / 0.4f), t => 1.6f * Exp(t, 0.42f) * Mathf.Clamp01(t * 3000f), hit, 2.5f);
        b.Noise(t => ExpSweep(3000f, 250f, t / 0.25f), t => 1.1f * Exp(t, 0.08f), hit, 0.6f);
        IronStrike(b, hit, 1f, 0.5f, 0.5f, 1.5f);
        IronStrike(b, hit + 0.05f, 0.45f, 1.9f, 0.9f, 0.35f);   // the latch catches
        float at = hit + 0.12f, amp = 0.2f;
        for (int k = 0; k < 6; k++) { IronStrike(b, at, amp, 1.7f + 0.08f * k, 0.9f, 0.25f); at += 0.045f * (1f + 0.3f * Rand()); amp *= 0.7f; }   // rattle
        Saturate(b, 1.6f);
        Room(b, 2.8f, 0.86f, 0.55f, 0.4f, 0.03f);
        Save("door_iron_slam", b, Ceiling, 0.3f);
    }

    static void StoneWind()
    {
        const float L = 4.2f, body = 3.8f;
        var b = new Buf(L);
        float Env(float t) => Smooth(t / 1.3f) * Smooth((body - t) / 1.6f);
        float Gust(float t) => 0.65f + 0.35f * Mathf.PerlinNoise(t * 1.6f, 4.4f);
        float Whistle(float t) => 700f + 180f * Mathf.PerlinNoise(t * 0.7f, 1.9f) + 50f * Mathf.Sin(t * 2.1f);
        b.Band(Whistle, 14f, t => 0.7f * Env(t) * Gust(t));
        b.Band(t => Whistle(t) * 1.51f, 18f, t => 0.22f * Env(t) * Gust(t) * Gust(t));
        b.Band(t => 230f + 50f * Mathf.PerlinNoise(t * 0.9f, 6.6f), 1.4f, t => 0.5f * Env(t) * Gust(t));   // the low howl up the shaft
        b.HiNoise(t => 2500f, t => 0.06f * Env(t) * Gust(t));                                               // breath of air
        Room(b, 2.6f, 0.84f, 0.5f, 0.45f, 0.03f);
        Save("stone_wind", b, 0.8f, 0.35f);
    }

    static void RenderSfx()
    {
        Directory.CreateDirectory(SfxDir);
        Crowd();
        rng = new System.Random(3131);
        Step("stairs_step_0", 0.085f, 1f, 1f, 1f, 1f, false);
        Step("stairs_step_1", 0.07f, 0.6f, 1.08f, 0.7f, 0.85f, true);
        Step("stairs_step_2", 0.1f, 0.8f, 0.93f, 1.3f, 1.1f, false);
        Glass();
        BottleSlide();
        SmokeHiss();
        StrobeTick();
        DoorGrind();
        DoorSlam();
        StoneWind();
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
        s.loadType = AudioClipLoadType.DecompressOnLoad; s.compressionFormat = AudioCompressionFormat.ADPCM;
        imp.defaultSampleSettings = s; imp.forceToMono = true; imp.SaveAndReimport();
    }

    static string RenderMusic()
    {
        ComposeClub();
        MixClub();
        WriteWav($"{MusicDir}/music_club.wav", full);
        WriteWav($"{MusicDir}/music_club_muffled.wav", muffled);
        return $"music_club + music_club_muffled: {N} samples ({N / (double)SR:0.00000} s), {BPM} BPM, 16th = {stepLen:0.000} samples, {kicks.Count} kicks";
    }

    public static string MusicOnly()
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        string r = RenderMusic();
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        ImportMusic("music_club"); ImportMusic("music_club_muffled");
        return $"{r} in {sw.ElapsedMilliseconds} ms";
    }

    public static string SfxOnly()
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        made.Clear();
        RenderSfx();
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        foreach (var n in made) ImportSfx(n);
        return $"{made.Count} sounds: {string.Join(", ", made)} in {sw.ElapsedMilliseconds} ms";
    }

    public static string All()
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        string r = RenderMusic();
        made.Clear();
        RenderSfx();
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        ImportMusic("music_club"); ImportMusic("music_club_muffled");
        foreach (var n in made) ImportSfx(n);
        return $"{r}; {made.Count} sounds: {string.Join(", ", made)}; {sw.ElapsedMilliseconds} ms";
    }
}

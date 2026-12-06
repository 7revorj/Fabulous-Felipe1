using System;
using System.Collections.Generic;
using System.IO;
#if UNITY_EDITOR
using UnityEditor;
#endif
using UnityEngine;

// DJ Blackout's fight music (the Basement boss, DJBoss.cs). Synthesised here at 44.1 kHz, mono, with the same
// instruments as ClubAudio.cs (copied, so this file runs on its own) plus an acid line, a rave stab and an air horn.
//
//  music_djboss:      A minor, EXACTLY 124 BPM (the club's tempo, so the takeover is seamless), 4/4, 16 bars, a
//                     seamless loop. Beat 1 of bar 1 is sample 0 and every hit lands on round(step * 16th length), so
//                     ClubBeat can lock his attacks to it. Bars 1-8: the drop (crash, impact, air horn) into a heavy
//                     four-on-the-floor groove with a squelching acid line whose filter climbs; bars 9-12: dub stabs,
//                     ride and the horn again; bars 13-16: a snare roll and riser, the kick drops out for the last bar,
//                     the acid screams up and a reversed cymbal sucks into the drop on bar 1.
//  music_djboss_fast: the same score at EXACTLY 140 BPM for his frenzy (DROP THE BASS!), harder: open hats on every
//                     offbeat, 16th shakers, a supersaw rave stab, the acid wide open, doubled claps.
// i - VI - VII - i over four bars (A A F G). Loops render with wrap-around, so the seams are continuous; masters are
// limited to a -1.2 dBFS peak.
// Re-runnable in Unity: DJBossAudio.All(). Also builds outside Unity with a Mathf stand-in (DJBossAudio.Render(dir)).
public static class DJBossAudio
{
    const int SR = 44100;
    const string MusicDir = "Assets/Resources/Music";
    const float Ceiling = 0.87f;   // -1.21 dBFS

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
    const int Bars = 16;
    static int N;
    static double stepLen;
    static float[] kickB, drumB, bassB, musB, fxB, verbB, echoB, acidB;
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


    // ---------------- new voices ----------------

    // The acid line: one continuous 303-style voice over the whole loop (so slides glide), a saw through a screaming
    // resonant low-pass with an accent-driven envelope, then driven hard. steps: (midi, accent, slide, gate) per 16th.
    static void Acid((int midi, bool acc, bool slide, bool gate)[] steps, Func<float, float> cutAt, float res, float vel)
    {
        int stepN = steps.Length;
        var f = new Svf(); var g = new Svf();
        float ph = 0f, freq = Mtof(steps[0].midi), env = 0f, amp = 0f, accEnv = 0f;
        int cur = -1;
        double sl = stepLen;
        for (int pass = 0; pass < 2; pass++)   // twice round the loop so the filter state at the seam is continuous
        {
            for (int i = 0; i < N; i++)
            {
                int s = (int)(i / sl); if (s >= stepN) s = stepN - 1;
                float inStep = (float)((i - s * sl) / sl);
                var st = steps[s];
                if (s != cur)
                {
                    cur = s;
                    var prev = steps[(s - 1 + stepN) % stepN];
                    bool glide = prev.slide && prev.gate && st.gate;
                    if (st.gate && !glide) { env = 1f; if (st.acc) accEnv = 1f; }
                }
                float target = Mtof(st.midi);
                bool glidingIn = steps[(s - 1 + stepN) % stepN].slide;
                freq += (target - freq) * (glidingIn ? 0.0016f : 1f);
                bool held = st.gate && (inStep < 0.62f || st.slide);
                amp += ((held ? (st.acc ? 1.25f : 1f) : 0f) - amp) * (held ? 0.02f : 0.004f);
                env *= 0.99965f; accEnv *= 0.99975f;
                float dt = freq / SR;
                ph += dt; ph -= Mathf.Floor(ph);
                float x = Saw(ph, dt);
                float pos = i / (float)N;
                float fc = cutAt(pos) * (0.35f + 2.4f * env + 3.2f * accEnv);
                float y = g.Lp(f.Lp(x, fc, res), fc * 1.6f, 0.9f);
                y = (float)Math.Tanh(y * 2.6f) * amp * vel;
                if (pass == 1) { acidB[i] += y; echoB[i] += y * 0.22f; verbB[i] += y * 0.08f; }
            }
        }
    }

    // A rave stab: a wide supersaw chord (seven saws per note), bright, short, into the reverb and echo.
    static void Rave(int at, int root, float vel, float lenSec = 0.22f)
    {
        int tot = (int)((lenSec + 0.15f) * SR);
        var y = new float[tot];
        float[] det = { -0.019f, -0.011f, -0.004f, 0f, 0.004f, 0.011f, 0.019f };
        foreach (int iv in new[] { 0, 7, 12, 15, 19 })
        {
            float f = Mtof(root + iv);
            foreach (float d in det)
            {
                float fd = f * (1f + d), ph = Rand(), dt = fd / SR;
                for (int i = 0; i < tot; i++) { ph += dt; ph -= Mathf.Floor(ph); y[i] += Saw(ph, dt) * 0.028f; }
            }
        }
        var a = new Svf(); var h = new Svf();
        for (int i = 0; i < tot; i++)
        {
            float t = i / (float)SR;
            float env = Mathf.Clamp01(t / 0.002f) * Exp(t, 0.16f) * (t < lenSec ? 1f : Mathf.Clamp01(1f - (t - lenSec) / 0.15f));
            float v = h.Hp(a.Lp(y[i], 2400f + 5200f * Exp(t, 0.06f), 1.2f), 180f, 0.7f) * env * vel;
            Put(musB, at + i, v); Put(verbB, at + i, v * 0.45f); Put(echoB, at + i, v * 0.3f);
        }
    }

    // An air horn blast: brassy detuned saws and a square with a little pitch scoop, a slap of reverb.
    static void Horn(int at, float lenSec, float vel)
    {
        int tot = (int)((lenSec + 0.06f) * SR);
        float[] fr = { 466f, 469f, 463.5f, 233f };
        var ph = new float[4]; for (int k = 0; k < 4; k++) ph[k] = Rand();
        var a = new Svf(); var b = new Svf();
        for (int i = 0; i < tot; i++)
        {
            float t = i / (float)SR;
            float scoop = 1f - 0.06f * Exp(t, 0.025f);
            float x = 0f;
            for (int k = 0; k < 4; k++)
            {
                float dt = fr[k] * scoop / SR; ph[k] += dt; ph[k] -= Mathf.Floor(ph[k]);
                x += k < 3 ? Saw(ph[k], dt) * 0.3f : Pulse(ph[k], dt, 0.5f) * 0.25f;
            }
            float env = Mathf.Clamp01(t / 0.006f) * (t < lenSec ? 1f : Mathf.Clamp01(1f - (t - lenSec) / 0.06f));
            float v = b.Bp(a.Lp(x, 3400f, 0.9f), 1300f, 0.5f) * 1.6f + a.Lp(x, 3400f, 0.9f) * 0.5f;
            v = (float)Math.Tanh(v * 1.8f) * env * vel;
            Put(fxB, at + i, v); Put(verbB, at + i, v * 0.4f); Put(echoB, at + i, v * 0.25f);
        }
    }
    // The classic call: BAP . BAP BAP | BAAAAAP (on 16ths from `step`).
    static void HornCall(int bar, int step, float vel)
    {
        Horn(At(bar, step), 0.1f, vel);
        Horn(At(bar, step + 2), 0.1f, vel);
        Horn(At(bar, step + 3), 0.1f, vel);
        Horn(At(bar, step + 4), (float)(6 * stepLen / SR), vel * 1.1f);
    }

    // ---------------- the score ----------------
    static readonly int[] Roots = { 33, 33, 29, 31 };   // A A F G (per bar of each four)
    // One bar of acid over the root (A): (semitones, accent, slide, gate) per 16th.
    static readonly (int n, bool acc, bool slide, bool gate)[] AcidBar =
    {
        (12, true, false, true), (0, false, false, true), (12, false, true, true), (15, false, false, true),
        (0, true, false, true), (0, false, false, false), (10, false, true, true), (12, true, false, true),
        (0, false, false, true), (24, true, false, true), (0, false, false, true), (0, false, false, false),
        (12, true, true, true), (15, false, false, true), (7, false, true, true), (10, true, false, true),
    };

    static void Compose(bool fast)
    {
        rng = new System.Random(fast ? 1400 : 1241);
        double bpm = fast ? 140.0 : 124.0;
        stepLen = SR * 60.0 / bpm / 4.0;
        N = (int)Math.Round(Bars * 16 * stepLen);
        kickB = new float[N]; drumB = new float[N]; bassB = new float[N]; musB = new float[N];
        fxB = new float[N]; verbB = new float[N]; echoB = new float[N]; acidB = new float[N];
        kicks.Clear();
        float step = (float)(stepLen / SR);

        for (int bar = 0; bar < Bars; bar++)
        {
            int c = bar % 4, root = Roots[c];
            bool groove = bar < 8, lift = bar >= 8 && bar < 12, build = bar >= 12, last = bar == 15;
            bool rest(int st) => last && st >= 12;   // the beat of silence before the drop

            // ---- kick: four on the floor, out for the last bar of the build
            if (!last)
                for (int beat = 0; beat < 4; beat++) Kick(At(bar, beat * 4), 1.05f, 1.1f);
            if (bar == 14) Kick(At(bar, 14), 0.6f, 0.9f);   // a skip into the empty bar

            // ---- claps and snare on 2 and 4 (doubled in the frenzy), ghost claps
            if (!build)
                foreach (int st in new[] { 4, 12 })
                {
                    Clap(At(bar, st), 1.15f); Snare(At(bar, st), 0.35f, 1.2f);
                    if (fast) Clap(At(bar, st + 0.5), 0.45f, 0.2f);
                }
            if (!build && bar % 2 == 1) Clap(At(bar, 15), 0.35f);
            if (build)
            {   // the roll: eighths, sixteenths, then thirty-seconds, rising
                int k = bar - 12; float inc = k == 0 ? 2f : k < 3 ? 1f : 0.5f;
                for (float st = 0; st < 16; st += inc)
                {
                    if (rest((int)st)) break;
                    float u = (k * 16 + st) / 60f;
                    Snare(At(bar, st), 0.2f + 0.5f * u, 0.9f + 0.8f * u);
                }
            }

            // ---- hats: offbeat open-ish hats, 16th ticks; the frenzy opens them all
            for (int st = 0; st < 16; st++)
            {
                if (rest(st)) break;
                if (st % 4 == 2)
                {
                    bool open = fast || lift || (st == 14 && bar % 4 == 3);
                    Hat(At(bar, st), open ? 1.0f : 1.25f, open ? 0.15f : 0.05f, open ? 5200f : 6200f, open ? 0.12f : 0.05f);
                }
                else Hat(At(bar, st), (st % 2 == 1 ? 0.45f : 0.28f) * (build ? 0.7f + 0.3f * (bar - 12) / 3f : 1f), 0.012f, 9200f, 0f);
            }
            if (fast || lift) for (int st = 0; st < 16; st++) if (!rest(st)) Shaker(At(bar, st), st % 4 == 2 ? 0.5f : st % 2 == 1 ? 0.32f : 0.2f);
            if (lift || (fast && !build)) for (int st = 0; st < 16; st += 4) Ride(At(bar, st + 2), 0.5f);
            if (!build) { Tok(At(bar, 3), 0.2f, 700f); Tok(At(bar, 11), 0.16f, 700f); if (bar % 2 == 1) Tok(At(bar, 14), 0.18f, 480f); }

            // ---- the bump: sub bass on the offbeats, and a rolling 16th answer in the lift
            if (!last)
                for (int beat = 0; beat < 4; beat++)
                {
                    Bass(At(bar, beat * 4 + 2), step * 1.7f, root, 0.5f, groove ? 0.7f : 1.1f);
                    if (lift || fast) Bass(At(bar, beat * 4 + 3), step * 0.8f, beat == 3 ? root + 12 : root, 0.32f, 1f);
                }

            // ---- dub stabs on a 3/16 skank in the lift, and in the frenzy throughout
            if (lift || (fast && !build))
            {
                int baseStep = (bar % 2) * 16;
                for (int p = 2; p < 32; p += 3)
                {
                    int st = p - baseStep; if (st < 0 || st >= 16) continue;
                    Stab(At(bar, st), root + 24, 1.1f, lift ? 2400f : 3000f, 2.2f, 0.12f, 0.35f);
                }
            }
            // ---- the rave stab: on the one of every bar in the frenzy, and the drop of both
            if (fast && !last) { Rave(At(bar, 0), root + 24, 0.8f); if (bar % 2 == 1) Rave(At(bar, 10), root + 24, 0.5f, 0.12f); }

            // ---- fx
            if (bar == 0) { Crash(At(0, 0), 0.7f); Impact(At(0, 0), 0.8f); HornCall(0, 0, 0.7f); Rave(At(0, 0), 57, 1f, 0.4f); }
            if (bar == 8) { Crash(At(8, 0), 0.55f); HornCall(8, 0, 0.6f); }
            if (fast && bar == 4) HornCall(4, 8, 0.45f);
        }

        // ---- the acid line, transposed with the chords, its filter climbing through the loop and screaming in the build
        var seq = new (int, bool, bool, bool)[Bars * 16];
        for (int bar = 0; bar < Bars; bar++)
            for (int st = 0; st < 16; st++)
            {
                var a = AcidBar[st];
                bool gate = a.gate && !(bar == 15 && st >= 12);
                seq[bar * 16 + st] = (Roots[bar % 4] + 12 + a.n, a.acc, a.slide, gate);
            }
        Acid(seq, pos =>
        {
            float bars = pos * Bars;
            float baseCut = bars < 8 ? 260f + 90f * bars : bars < 12 ? 1000f + 80f * Mathf.Sin(bars * 3.1f) : 900f * Mathf.Pow(4f, (bars - 12f) / 4f);
            return fast ? baseCut * 1.5f + 300f : baseCut;
        }, fast ? 7f : 6f, fast ? 0.42f : 0.36f);

        // ---- pads under the lift and the build; risers into the drop
        foreach (int cyc in new[] { 8, 12 })
            foreach (var (b0, bars, r) in new[] { (0, 2, 57), (2, 1, 53), (3, 1, 55) })
                foreach (int iv in new[] { 0, 3, 7 }) Pad(At(cyc + b0, 0), bars * 16 * step, r + iv - 12, cyc == 12 ? 0.07f : 0.05f);
        Riser(At(12, 0), At(15, 11.5), 0.4f);
        RevCymbal(At(16, 0), 1.4f, 0.5f);   // wraps into bar 1, beat 1
        RevCymbal(At(8, 0), 0.9f, 0.3f);
    }

    static float[] Mix(float rms)
    {
        var duckBass = Duck(0.85f, 0.12f);
        var duckMus = Duck(0.5f, 0.22f);
        var rv = Reverb(verbB, 1.5f, 0.8f);
        var dl = Delay(echoB, (int)Math.Round(3 * stepLen), 0.45f);   // dotted 8th
        var o = new float[N];
        for (int i = 0; i < N; i++)
        {
            float wet = (rv[i] * 0.5f + dl[i] * 0.5f) * (0.35f + 0.65f * duckMus[i]);
            o[i] = kickB[i] + bassB[i] * duckBass[i] + acidB[i] * (0.55f + 0.45f * duckMus[i])
                 + drumB[i] + musB[i] * duckMus[i] + fxB[i] + wet;
        }
        Master(o, rms);
        return o;
    }

    /// <summary>Renders both loops into dir. Returns a summary.</summary>
    public static string Render(string dir)
    {
        var r = new List<string>();
        foreach (bool fast in new[] { false, true })
        {
            Compose(fast);
            var mix = Mix(fast ? 0.36f : 0.34f);
            string name = fast ? "music_djboss_fast" : "music_djboss";
            WriteWav(Path.Combine(dir, name + ".wav"), mix);
            r.Add($"{name}: {N} samples ({N / (double)SR:0.000} s), {(fast ? 140 : 124)} BPM, 16th = {stepLen:0.000} samples, {kicks.Count} kicks");
        }
        return string.Join("; ", r);
    }

#if UNITY_EDITOR
    public static string All()
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        string r = Render(MusicDir);
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        foreach (var n in new[] { "music_djboss", "music_djboss_fast" })
        {
            var imp = (AudioImporter)AssetImporter.GetAtPath($"{MusicDir}/{n}.wav");
            var s = imp.defaultSampleSettings;
            s.loadType = AudioClipLoadType.CompressedInMemory; s.compressionFormat = AudioCompressionFormat.Vorbis; s.quality = 0.7f;
            imp.defaultSampleSettings = s; imp.forceToMono = true; imp.SaveAndReimport();
        }
        return $"{r} in {sw.ElapsedMilliseconds} ms";
    }
#endif
}

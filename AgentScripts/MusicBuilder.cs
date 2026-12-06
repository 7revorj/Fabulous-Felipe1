using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

// Composes and renders the game's backing tracks as seamless loops (Assets/Resources/Music):
//  music_stage: the main theme. Title screen and street fight. A minor, 118 BPM Brazilian disco-funk:
//               four-on-the-floor kick, samba surdo and tamborim, syncopated synth bass, funky stabs, a lead hook.
//  music_boss:  the boss fight. D minor, 140 BPM: church organ, distorted lead riff, driving bass and drums.
//  music_acai:  the ending, in the açaí shop and under the credits. D major, 128 BPM bossa nova.
//  music_dungeon: below the streets. D minor, 66 BPM, slow and cold: a sub drone, a dark pad with a Phrygian
//               Eb turn, glassy bells echoing off the walls, a ghostly whistle melody, a far-off heartbeat drum,
//               water dripping somewhere in the dark and a draught moaning through the tunnels. A cavernous reverb.
//  music_fever: the Disco Fever power-up, played over the level music while it lasts. F minor, 124 BPM (the club's
//               tempo): four-on-the-floor, open hats on the off-beat, an octave-jumping bass, strings, syndrum fills
//               and a hook from the very first beat, since the power-up only lasts about four bars.
// A small subtractive synth (band-limited saws and pulses, resonant filter, envelopes) and a sequencer with
// wrap-around rendering so every tail (notes, delay, reverb) loops back into the start. Re-runnable: MusicBuilder.All()
public static class MusicBuilder
{
    const int SR = 44100;
    const string Dir = "Assets/Resources/Music";
    static string outDir = Dir;      // where Master writes (FeverOnly can point it at another checkout)
    static System.Random rng;
    static int N;                    // loop length in samples
    static float stepLen, swing;     // samples per 16th; swing pushes odd 16ths late
    static float[] dry, verb, echo;  // buses

    static float Rand() => (float)rng.NextDouble();
    static float Noise() => Rand() * 2f - 1f;
    static float Mtof(float m) => 440f * Mathf.Pow(2f, (m - 69f) / 12f);
    static float Exp(float t, float d) => Mathf.Exp(-t / d);
    static float ExpSweep(float a, float b, float u) => a * Mathf.Pow(b / a, Mathf.Clamp01(u));

    static void Setup(int bars, float bpm, float sw)
    {
        stepLen = SR * 60f / bpm / 4f; swing = sw;
        N = Mathf.RoundToInt(stepLen * 16 * bars);
        dry = new float[N]; verb = new float[N]; echo = new float[N];
    }
    static int At(int bar, float step)
    {
        float s = bar * 16 + step;
        if (Mathf.Approximately(step % 2f, 1f)) s += swing;
        return Mathf.RoundToInt(s * stepLen);
    }
    static void Put(float[] bus, int i, float v) { i %= N; if (i < 0) i += N; bus[i] += v; }

    // ---------------- oscillators and filter ----------------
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

    struct Svf
    {
        float low, band;
        public float Lp(float x, float fc, float q)
        {
            float f = 2f * Mathf.Sin(Mathf.PI * Mathf.Clamp(fc, 20f, 7500f) / SR);
            low += f * band;
            float high = x - low - band / q;
            band += f * high;
            return low;
        }
        public float Bp(float x, float fc, float q)
        {
            float f = 2f * Mathf.Sin(Mathf.PI * Mathf.Clamp(fc, 20f, 7500f) / SR);
            low += f * band;
            float high = x - low - band / q;
            band += f * high;
            return band;
        }
    }

    // ---------------- instruments ----------------
    enum Kind { Bass, Stab, Pad, Lead, Pluck, Organ, DistLead, BossBass, Drone, Bell, Whistle }

    static void Note(Kind k, int at, float len, float midi, float vel, float send = 0.15f, float echoSend = 0f)
    {
        float f = Mtof(midi);
        float a, d, s, r;
        switch (k)
        {
            case Kind.Bass: a = 0.003f; d = 0.25f; s = 0.6f; r = 0.05f; break;
            case Kind.BossBass: a = 0.002f; d = 0.15f; s = 0.7f; r = 0.04f; break;
            case Kind.Stab: a = 0.002f; d = 0.15f; s = 0.25f; r = 0.08f; break;
            case Kind.Pad: a = 0.35f; d = 0.3f; s = 0.9f; r = 0.5f; break;
            case Kind.Lead: a = 0.008f; d = 0.2f; s = 0.75f; r = 0.12f; break;
            case Kind.Pluck: a = 0.001f; d = 0.2f; s = 0f; r = 0.05f; break;
            case Kind.Organ: a = 0.02f; d = 0.1f; s = 1f; r = 0.12f; break;
            case Kind.Drone: a = 1.6f; d = 0.5f; s = 1f; r = 2.2f; break;
            case Kind.Bell: a = 0.001f; d = 0.01f; s = 1f; r = 0.4f; break;
            case Kind.Whistle: a = 0.22f; d = 0.3f; s = 0.85f; r = 0.7f; break;
            default: a = 0.005f; d = 0.2f; s = 0.85f; r = 0.1f; break;   // DistLead
        }
        int total = Mathf.RoundToInt((len + r) * SR);
        float dt = f / SR;
        float[] ph = new float[4];
        float[] det = k switch
        {
            Kind.Bass => new[] { -0.004f, 0.004f },
            Kind.Stab => new[] { -0.006f, 0f, 0.006f },
            Kind.Pad => new[] { -0.007f, 0.007f, 0f },
            Kind.Lead => new[] { 0f, 0.003f },
            Kind.DistLead => new[] { -0.005f, 0.005f, 0f },
            Kind.BossBass => new[] { 0f, 0.003f },
            Kind.Drone => new[] { -0.005f, 0.004f, 0f },
            _ => new[] { 0f, 0.002f },
        };
        for (int j = 0; j < 4; j++) ph[j] = Rand();
        float subPh = 0f;
        var filt = new Svf(); var filt2 = new Svf();
        for (int i = 0; i < total; i++)
        {
            float t = i / (float)SR;
            float env = t < a ? t / a : t < a + d ? Mathf.Lerp(1f, s, (t - a) / d) : s;
            if (t > len) env *= Mathf.Clamp01(1f - (t - len) / r);
            if (env <= 0f && t > len) break;

            float vib = 1f;
            if (k == Kind.Lead || k == Kind.DistLead) vib += 0.006f * Mathf.Sin(t * 2f * Mathf.PI * 5.5f) * Mathf.Clamp01((t - 0.18f) * 4f);
            if (k == Kind.Organ) vib += 0.003f * Mathf.Sin(t * 2f * Mathf.PI * 6.2f);
            if (k == Kind.Pad) vib += 0.002f * Mathf.Sin(t * 2f * Mathf.PI * 0.8f);
            if (k == Kind.Whistle) vib += 0.009f * Mathf.Sin(t * 2f * Mathf.PI * 4.6f) * Mathf.Clamp01((t - 0.3f) * 2f);

            float x = 0f;
            if (k == Kind.Organ)
            {   // drawbar organ: additive sines
                ph[0] += f * vib / SR; ph[0] -= Mathf.Floor(ph[0]);
                float p = ph[0] * Mathf.PI * 2f;
                x = Mathf.Sin(p) + 0.65f * Mathf.Sin(2f * p) + 0.4f * Mathf.Sin(3f * p) + 0.3f * Mathf.Sin(4f * p)
                  + 0.14f * Mathf.Sin(6f * p) + 0.12f * Mathf.Sin(8f * p) + 0.5f * Mathf.Sin(0.5f * p);
                x *= 0.35f;
                x = (float)Math.Tanh(x * 1.4f);
            }
            else if (k == Kind.Bell)
            {   // glassy struck bell: inharmonic sine partials, the high ones dying first
                ph[0] += f / SR; ph[0] -= Mathf.Floor(ph[0]);
                float p = ph[0] * Mathf.PI * 2f;
                x = Mathf.Sin(p) * Exp(t, 1.8f) + 0.45f * Mathf.Sin(2.01f * p) * Exp(t, 0.9f)
                  + 0.3f * Mathf.Sin(2.76f * p) * Exp(t, 0.55f) + 0.16f * Mathf.Sin(5.4f * p) * Exp(t, 0.22f)
                  + 0.08f * Mathf.Sin(8.93f * p) * Exp(t, 0.09f);
                x *= Mathf.Clamp01(t * 2000f) * 0.6f;
            }
            else if (k == Kind.Whistle)
            {   // a ghostly breathy whistle: sine with a hint of octave and a breath of noise
                ph[0] += f * vib / SR; ph[0] -= Mathf.Floor(ph[0]);
                float p = ph[0] * Mathf.PI * 2f;
                x = Mathf.Sin(p) + 0.12f * Mathf.Sin(2f * p) + Noise() * 0.12f;
            }
            else
            {
                for (int j = 0; j < det.Length; j++)
                {
                    float fj = f * (1f + det[j]) * vib, dtj = fj / SR;
                    ph[j] += dtj; ph[j] -= Mathf.Floor(ph[j]);
                    bool pulse = (k == Kind.Lead && j == 0) || (k == Kind.Pluck && j == 1) || (k == Kind.BossBass && j == 1) || (k == Kind.Pad && j == 2);
                    x += pulse ? Pulse(ph[j], dtj, k == Kind.Lead ? 0.35f + 0.1f * Mathf.Sin(t * 3f) : 0.3f) * 0.7f : Saw(ph[j], dtj);
                }
                x /= det.Length;
            }
            if (k == Kind.Bass || k == Kind.BossBass || k == Kind.Drone)
            {   // sub sine
                subPh += f / SR; x += Mathf.Sin(subPh * Mathf.PI * 2f) * (k == Kind.Bass ? 0.7f : k == Kind.Drone ? 0.9f : 0.5f);
            }
            if (k == Kind.DistLead || k == Kind.BossBass) x = (float)Math.Tanh(x * (k == Kind.DistLead ? 3.5f : 2.2f)) * 0.7f;

            float cut, q;
            switch (k)
            {
                case Kind.Bass: cut = 280f + 1700f * Exp(t, 0.12f); q = 1.6f; break;
                case Kind.BossBass: cut = 450f + 1600f * Exp(t, 0.09f); q = 1.8f; break;
                case Kind.Stab: cut = 900f + 2800f * Exp(t, 0.08f); q = 1.3f; break;
                case Kind.Pad: cut = 1300f + 300f * Mathf.Sin(t * 1.3f); q = 0.8f; break;
                case Kind.Lead: cut = 3000f + 1800f * Exp(t, 0.2f); q = 1.4f; break;
                case Kind.Pluck: cut = 600f + 4200f * Exp(t, 0.05f); q = 1.2f; break;
                case Kind.DistLead: cut = 2600f + 1200f * Exp(t, 0.15f); q = 1.1f; break;
                case Kind.Drone: cut = 190f + 110f * (0.5f + 0.5f * Mathf.Sin(t * 0.55f)); q = 2.2f; break;
                case Kind.Whistle: cut = 2400f; q = 0.7f; break;
                default: cut = 6000f; q = 0.7f; break;
            }
            float y = k == Kind.Organ || k == Kind.Bell ? x : filt2.Lp(filt.Lp(x, cut, q), cut * 1.5f, 0.7f);
            y *= env * vel;
            Put(dry, at + i, y);
            if (send > 0f) Put(verb, at + i, y * send);
            if (echoSend > 0f) Put(echo, at + i, y * echoSend);
        }
    }

    static void Kick(int at, float vel)
    {
        float ph = 0f;
        for (int i = 0; i < SR * 0.4f; i++)
        {
            float t = i / (float)SR;
            ph += ExpSweep(165f, 46f, t / 0.07f) / SR;
            float v = Mathf.Sin(ph * Mathf.PI * 2f) * Exp(t, 0.2f) + Noise() * 0.35f * Exp(t, 0.0025f);
            Put(dry, at + i, (float)Math.Tanh(v * 1.5f) * vel);
        }
    }
    static void Clap(int at, float vel)
    {
        var f = new Svf();
        for (int i = 0; i < SR * 0.3f; i++)
        {
            float t = i / (float)SR;
            float env = Mathf.Max(Exp(t, 0.004f), Mathf.Max(t > 0.011f ? Exp(t - 0.011f, 0.004f) : 0f, t > 0.022f ? Exp(t - 0.022f, 0.11f) : 0f));
            float v = f.Bp(Noise(), 1300f, 1.4f) * env * 2.2f * vel;
            Put(dry, at + i, v); Put(verb, at + i, v * 0.35f);
        }
    }
    static void Snare(int at, float vel)
    {
        var f = new Svf(); float ph = 0f;
        for (int i = 0; i < SR * 0.3f; i++)
        {
            float t = i / (float)SR;
            ph += ExpSweep(210f, 160f, t / 0.05f) / SR;
            float v = Mathf.Sin(ph * Mathf.PI * 2f) * Exp(t, 0.06f) * 0.8f + f.Bp(Noise(), 2600f, 0.9f) * Exp(t, 0.13f) * 1.6f;
            v = (float)Math.Tanh(v * 1.3f) * vel;
            Put(dry, at + i, v); Put(verb, at + i, v * 0.3f);
        }
    }
    static void Hat(int at, float vel, bool open)
    {
        var f = new Svf(); float d = open ? 0.13f : 0.022f;
        for (int i = 0; i < SR * (open ? 0.35f : 0.08f); i++)
        {
            float t = i / (float)SR, n = Noise();
            float hp = n - f.Lp(n, 6500f, 0.7f);
            Put(dry, at + i, hp * Exp(t, d) * vel * 0.9f);
        }
    }
    static void Crash(int at, float vel)
    {
        var f = new Svf();
        for (int i = 0; i < SR * 1.8f; i++)
        {
            float t = i / (float)SR, n = Noise();
            float v = (n - f.Lp(n, 4000f, 0.7f)) * Exp(t, 0.55f) * vel * 0.6f;
            Put(dry, at + i, v); Put(verb, at + i, v * 0.4f);
        }
    }
    static void Surdo(int at, float vel, float pitch = 1f)
    {
        float ph = 0f; var f = new Svf();
        for (int i = 0; i < SR * 0.6f; i++)
        {
            float t = i / (float)SR;
            ph += ExpSweep(82f * pitch, 58f * pitch, t / 0.06f) / SR;
            float v = Mathf.Sin(ph * Mathf.PI * 2f) * Exp(t, 0.32f) + f.Lp(Noise(), 600f, 0.8f) * Exp(t, 0.015f) * 0.8f;
            Put(dry, at + i, v * vel); Put(verb, at + i, v * vel * 0.15f);
        }
    }
    static void Tamborim(int at, float vel)
    {
        var f = new Svf(); float ph = 0f;
        for (int i = 0; i < SR * 0.07f; i++)
        {
            float t = i / (float)SR;
            ph += 1250f / SR;
            float v = Mathf.Sin(ph * Mathf.PI * 2f) * Exp(t, 0.018f) * 0.6f + f.Bp(Noise(), 4200f, 1.5f) * Exp(t, 0.012f) * 1.4f;
            Put(dry, at + i, v * vel); Put(verb, at + i, v * vel * 0.2f);
        }
    }
    static void Tom(int at, float vel, float freq)
    {
        float ph = 0f;
        for (int i = 0; i < SR * 0.45f; i++)
        {
            float t = i / (float)SR;
            ph += ExpSweep(freq * 1.5f, freq, t / 0.05f) / SR;
            float v = Mathf.Sin(ph * Mathf.PI * 2f) * Exp(t, 0.22f) + Noise() * Exp(t, 0.01f) * 0.3f;
            Put(dry, at + i, v * vel); Put(verb, at + i, v * vel * 0.25f);
        }
    }

    // The disco syndrum: a sine "pew" that dives a couple of octaves.
    static void Syndrum(int at, float vel, float freq)
    {
        float ph = 0f;
        for (int i = 0; i < SR * 0.5f; i++)
        {
            float t = i / (float)SR;
            ph += ExpSweep(freq * 2f, freq * 0.45f, t / 0.3f) / SR;
            float v = Mathf.Sin(ph * Mathf.PI * 2f) * Exp(t, 0.18f) * Mathf.Clamp01(t * 2000f);
            Put(dry, at + i, v * vel); Put(verb, at + i, v * vel * 0.35f); Put(echo, at + i, v * vel * 0.25f);
        }
    }

    // A water drop in a far cavern: a tiny tick, then a bubble "plink" whose pitch rises as it rings.
    static void Plink(int at, float vel, float freq)
    {
        float ph = 0f;
        for (int i = 0; i < SR * 0.12f; i++)
        {
            float t = i / (float)SR;
            ph += ExpSweep(freq * 0.55f, freq, t / 0.025f) / SR;
            float v = Mathf.Sin(ph * Mathf.PI * 2f) * Exp(t, 0.03f) * Mathf.Clamp01(t * 3000f) + Noise() * 0.2f * Exp(t, 0.0008f);
            Put(dry, at + i, v * vel * 0.4f); Put(verb, at + i, v * vel); Put(echo, at + i, v * vel * 0.5f);
        }
    }
    // A cold draught moaning through the tunnels: band-passed noise whose centre and level drift slowly.
    // Every LFO makes a whole number of cycles over the loop, so the bed is seamless.
    static void Wind(float vel)
    {
        var f = new Svf(); var g = new Svf();
        for (int pass = 0; pass < 2; pass++)
            for (int i = 0; i < N; i++)
            {
                float u = i / (float)N * Mathf.PI * 2f;
                float centre = 330f + 140f * Mathf.Sin(u * 3f) + 70f * Mathf.Sin(u * 7f + 1.3f);
                float amp = 0.55f + 0.3f * Mathf.Sin(u * 2f + 0.4f) + 0.15f * Mathf.Sin(u * 5f);
                float n = Noise();
                float v = (f.Bp(n, centre, 5f) * 0.8f + g.Bp(n, centre * 2.03f, 7f) * 0.35f) * amp * vel;
                if (pass == 1) { dry[i] += v; verb[i] += v * 0.5f; }
            }
    }

    // ---------------- mixdown ----------------
    // Processes a bus twice around the loop so its tail wraps seamlessly into the start.
    static float[] Wrap(float[] bus, Func<float, float> process)
    {
        var o = new float[N];
        for (int pass = 0; pass < 2; pass++)
            for (int i = 0; i < N; i++) { float y = process(bus[i]); if (pass == 1) o[i] = y; }
        return o;
    }

    static float[] Reverb(float[] bus, float size = 1.6f, float fb = 0.8f)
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
                c.damp += (y - c.damp) * 0.45f;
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

    static float[] Delay(float[] bus, float seconds, float feedback)
    {
        var buf = new float[Mathf.RoundToInt(seconds * SR)]; int bi = 0; float lp = 0f;
        return Wrap(bus, x =>
        {
            float y = buf[bi];
            lp += (y - lp) * 0.5f;   // each repeat a little darker
            buf[bi] = x + lp * feedback;
            bi = (bi + 1) % buf.Length;
            return y;
        });
    }

    static void Master(string name, float verbMix, float echoMix, float verbSize = 1.6f, float verbFb = 0.8f, float echoFb = 0.38f, float glue = 1.6f)
    {
        var rv = Reverb(verb, verbSize, verbFb); var dl = Delay(echo, stepLen * 3f / SR, echoFb);   // dotted-8th echo
        var o = new float[N];
        float peak = 1e-4f;
        for (int i = 0; i < N; i++) { o[i] = dry[i] + rv[i] * verbMix + dl[i] * echoMix; peak = Mathf.Max(peak, Mathf.Abs(o[i])); }
        // gentle glue: normalise, soft-clip, normalise again
        for (int i = 0; i < N; i++) o[i] = (float)Math.Tanh(o[i] / peak * glue);
        peak = 1e-4f; foreach (var v in o) peak = Mathf.Max(peak, Mathf.Abs(v));
        Directory.CreateDirectory(outDir);
        using var ms = new MemoryStream(); using var w = new BinaryWriter(ms);
        int bytes = N * 2;
        w.Write("RIFF".ToCharArray()); w.Write(36 + bytes); w.Write("WAVE".ToCharArray());
        w.Write("fmt ".ToCharArray()); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(SR); w.Write(SR * 2); w.Write((short)2); w.Write((short)16);
        w.Write("data".ToCharArray()); w.Write(bytes);
        foreach (var v in o) w.Write((short)Mathf.Clamp(v / peak * 0.9f * 32767f, -32768f, 32767f));
        File.WriteAllBytes($"{outDir}/{name}.wav", ms.ToArray());
    }

    // ---------------- songs ----------------
    static void Stage()
    {
        rng = new System.Random(118);
        Setup(16, 118f, 0.12f);
        int[][] chords =
        {
            new[] { 55, 57, 60, 64 },   // Am7
            new[] { 54, 57, 60, 64 },   // D9
            new[] { 54, 59, 62, 67 },   // Gmaj7
            new[] { 55, 59, 60, 64 },   // Cmaj7
            new[] { 57, 60, 64, 65 },   // Fmaj7
            new[] { 57, 59, 62, 65 },   // Bm7b5
            new[] { 56, 59, 62, 64 },   // E7
            new[] { 56, 59, 62, 65 },   // E7b9
        };
        int[] roots = { 33, 38, 31, 36, 29, 35, 28, 28 };
        // The hook: (bar, step, length in steps, midi)
        var hook = new List<(int, float, float, int)>
        {
            (0,0,2,69),(0,2,2,72),(0,4,3,76),(0,7,3,79),(0,10,2,76),(0,12,4,74),
            (1,0,3,78),(1,3,3,76),(1,6,2,74),(1,8,2,72),(1,10,6,69),
            (2,0,2,71),(2,2,2,74),(2,4,3,78),(2,7,3,81),(2,10,2,79),(2,12,4,78),
            (3,0,6,76),(3,6,2,79),(3,8,2,76),(3,10,2,72),(3,12,4,71),
            (4,0,3,81),(4,3,3,79),(4,6,2,77),(4,8,2,76),(4,10,2,72),(4,12,4,69),
            (5,0,3,74),(5,3,3,77),(5,6,2,81),(5,8,2,79),(5,10,2,77),(5,12,4,74),
            (6,0,4,80),(6,4,4,83),(6,8,2,80),(6,10,2,76),(6,12,4,74),
            (7,0,2,71),(7,2,2,74),(7,4,2,76),(7,6,2,77),(7,8,8,80),
        };

        for (int bar = 0; bar < 16; bar++)
        {
            int c = bar % 8; bool B = bar >= 8;
            // drums
            for (int st = 0; st < 16; st += 4) Kick(At(bar, st), 0.95f);
            if (c == 7) { Kick(At(bar, 14), 0.6f); Kick(At(bar, 15), 0.5f); }
            Clap(At(bar, 4), 0.7f); Clap(At(bar, 12), 0.75f);
            for (int st = 0; st < 16; st++) Hat(At(bar, st), st % 4 == 2 ? 0.45f : st % 2 == 1 ? 0.18f : 0.26f, st % 4 == 2 && st == 14);
            Surdo(At(bar, 4), 0.55f); Surdo(At(bar, 12), 0.65f); Surdo(At(bar, 15), 0.22f, 1.15f);
            foreach (int st in new[] { 0, 2, 4, 5, 7, 9, 11, 12, 14 }) Tamborim(At(bar, st), (st % 4 == 0 ? 0.32f : 0.2f) * (B ? 1f : 0.8f));
            if (c == 0) Crash(At(bar, 0), 0.45f);

            // bass
            int r = roots[c];
            var bassLine = new (float st, float len, int iv)[] { (0, 2, 0), (3, 1, 12), (6, 2, 7), (8, 2, 0), (10, 1, 12), (11, 2, 0), (14, 2, 7) };
            foreach (var (st, len, iv) in bassLine)
            {
                int n = r + iv;
                if (c == 7 && st == 14) n = r + 5;   // walk back up to A
                Note(Kind.Bass, At(bar, st), len * stepLen / SR * 0.9f, n, 0.55f, 0.02f);
            }

            // harmony
            foreach (int n in chords[c]) Note(Kind.Pad, At(bar, 0), 16 * stepLen / SR, n, 0.07f, 0.35f);
            foreach (var (st, len) in new[] { (2f, 1f), (5f, 1f), (10f, 1f), (13f, 2f) })
                foreach (int n in chords[c]) Note(Kind.Stab, At(bar, st), len * stepLen / SR, n + 12, 0.075f, 0.2f);

            // arpeggio in the B section
            if (B)
            {
                var tones = chords[c];
                for (int st = 0; st < 16; st++)
                {
                    int n = tones[st % 4] + 24 + (st / 8) * 0;
                    Note(Kind.Pluck, At(bar, st), stepLen / SR, n, 0.05f, 0.2f, 0.25f);
                }
            }
        }
        // lead hook, both halves; doubled an octave up in the B section
        foreach (var (bar, st, len, n) in hook)
        {
            Note(Kind.Lead, At(bar, st), len * stepLen / SR * 0.92f, n, 0.2f, 0.25f, 0.3f);
            Note(Kind.Lead, At(bar + 8, st), len * stepLen / SR * 0.92f, n, 0.2f, 0.25f, 0.3f);
            Note(Kind.Lead, At(bar + 8, st), len * stepLen / SR * 0.92f, n + 12, 0.07f, 0.3f, 0.3f);
        }
        Master("music_stage", 0.35f, 0.3f);
    }

    static void Boss()
    {
        rng = new System.Random(666);
        Setup(16, 140f, 0f);
        int[][] chords =
        {
            new[] { 62, 65, 69 }, new[] { 62, 65, 69 }, new[] { 58, 62, 65 }, new[] { 57, 61, 64 },
            new[] { 62, 65, 69 }, new[] { 55, 58, 62 }, new[] { 58, 62, 65 }, new[] { 55, 57, 61, 64 },
        };
        int[] roots = { 38, 38, 34, 33, 38, 31, 34, 33 };
        var riff = new List<(int, float, float, int)>
        {
            (0,0,2,74),(0,2,2,69),(0,4,2,74),(0,6,2,76),(0,8,4,77),(0,12,2,76),(0,14,2,73),
            (1,0,6,74),(1,6,2,69),(1,8,2,65),(1,10,2,67),(1,12,4,69),
            (2,0,2,70),(2,2,2,74),(2,4,2,77),(2,6,2,82),(2,8,4,81),(2,12,4,77),
            (3,0,2,76),(3,2,2,73),(3,4,2,76),(3,6,2,79),(3,8,8,81),
            (4,0,2,74),(4,2,2,69),(4,4,2,74),(4,6,2,76),(4,8,4,77),(4,12,2,76),(4,14,2,73),
            (5,0,2,79),(5,2,2,82),(5,4,2,81),(5,6,2,79),(5,8,4,77),(5,12,4,74),
            (6,0,4,77),(6,4,4,79),(6,8,4,82),(6,12,4,84),
            (7,0,4,85),(7,4,4,81),(7,8,4,76),(7,12,4,73),
        };
        for (int bar = 0; bar < 16; bar++)
        {
            int c = bar % 8; bool B = bar >= 8;
            for (int st = 0; st < 16; st += 4) Kick(At(bar, st), 1f);
            if (c % 2 == 1) Kick(At(bar, 10), 0.7f);
            Kick(At(bar, 14), 0.55f);
            Snare(At(bar, 4), 0.8f); Snare(At(bar, 12), 0.85f);
            for (int st = 0; st < 16; st += 2) Hat(At(bar, st), st % 4 == 2 ? 0.4f : 0.25f, st % 4 == 2);
            if (B) for (int st = 1; st < 16; st += 2) Hat(At(bar, st), 0.12f, false);
            Surdo(At(bar, 0), 0.7f, 0.8f);   // a low war drum on the one
            if (c == 7) { Tom(At(bar, 8), 0.7f, 180f); Tom(At(bar, 10), 0.7f, 140f); Tom(At(bar, 12), 0.75f, 110f); Tom(At(bar, 14), 0.8f, 85f); }
            if (c == 0) Crash(At(bar, 0), 0.55f);

            int r = roots[c];
            for (int st = 0; st < 16; st += 2)
            {
                int n = r + (st == 6 || st == 14 ? 12 : 0);
                Note(Kind.BossBass, At(bar, st), 2 * stepLen / SR * 0.8f, n, 0.42f, 0.02f);
            }
            foreach (int n in chords[c]) Note(Kind.Organ, At(bar, 0), 16 * stepLen / SR * 0.98f, n, 0.11f, 0.45f);
            Note(Kind.Organ, At(bar, 0), 16 * stepLen / SR * 0.98f, r + 12, 0.08f, 0.4f);   // pedal
        }
        foreach (var (bar, st, len, n) in riff)
        {
            Note(Kind.DistLead, At(bar, st), len * stepLen / SR * 0.9f, n - 12, 0.13f, 0.2f, 0.15f);
            Note(Kind.DistLead, At(bar + 8, st), len * stepLen / SR * 0.9f, n, 0.15f, 0.25f, 0.25f);
            Note(Kind.Organ, At(bar + 8, st), len * stepLen / SR * 0.9f, n - 12, 0.06f, 0.3f);
        }
        Master("music_boss", 0.4f, 0.22f);
    }

    static void Dungeon()
    {
        rng = new System.Random(1313);
        Setup(16, 66f, 0f);
        int[][] chords =
        {
            new[] { 53, 57, 62, 64 },   // Dm(add9)
            new[] { 53, 57, 58, 62 },   // Bbmaj7
            new[] { 52, 55, 58, 62 },   // Gm6
            new[] { 52, 55, 57, 61 },   // A
            new[] { 53, 57, 60, 62 },   // Dm7
            new[] { 53, 57, 60, 64 },   // F/C
            new[] { 51, 55, 58, 62 },   // Ebmaj7: the Phrygian turn, cold air from below
            new[] { 52, 55, 58, 61 },   // A7b9
        };
        int[] roots = { 38, 34, 31, 33, 38, 36, 39, 33 };
        // The whistle melody, second half only: (bar, step, length in steps, midi)
        var tune = new List<(int, float, float, int)>
        {
            (0,0,6,69),(0,6,2,70),(0,8,8,74),
            (1,0,4,72),(1,4,4,70),(1,8,8,69),
            (2,0,6,67),(2,6,2,69),(2,8,4,70),(2,12,4,74),
            (3,0,12,73),(3,12,4,76),
            (4,0,6,77),(4,6,2,76),(4,8,8,74),
            (5,0,4,72),(5,4,4,69),(5,8,8,72),
            (6,0,6,70),(6,6,2,74),(6,8,8,75),
            (7,0,4,73),(7,4,4,70),(7,8,8,69),
        };
        float bar = 16 * stepLen / SR;

        Wind(0.05f);
        // the drone: D and A in the deep, re-struck every four bars so it breathes
        for (int b = 0; b < 16; b += 4)
        {
            Note(Kind.Drone, At(b, 0), 4 * bar, 26, 0.3f, 0.25f);
            Note(Kind.Drone, At(b, 0), 4 * bar, 33, 0.14f, 0.3f);
        }
        for (int b = 0; b < 16; b++)
        {
            int c = b % 8; bool B = b >= 8;
            // a far-off heartbeat on a low drum, and a deeper tom to close each phrase
            Surdo(At(b, 0), 0.42f, 0.7f); Surdo(At(b, 2), 0.24f, 0.66f);
            if (B) Surdo(At(b, 8), 0.2f, 0.7f);
            if (c == 7) { Tom(At(b, 10), 0.35f, 70f); Tom(At(b, 13), 0.4f, 55f); }
            // bass: the root held under the bar
            Note(Kind.Bass, At(b, 0), bar * 0.95f, roots[c], 0.3f, 0.1f);
            // the dark pad, doubled an octave down in the second half
            foreach (int n in chords[c]) Note(Kind.Pad, At(b, 0), bar, n, 0.06f, 0.6f);
            if (B) foreach (int n in chords[c]) Note(Kind.Pad, At(b, 0), bar, n - 12, 0.04f, 0.6f);
            // glassy bells: a slow broken chord ringing off the stone
            var tones = chords[c];
            foreach (var (st, j) in new[] { (0f, 2), (3f, 3), (6f, 1), (10f, 2), (13f, B ? 0 : 3) })
                Note(Kind.Bell, At(b, st), 2.2f, tones[j] + 12, 0.11f, 0.45f, 0.35f);
            // drips, somewhere in the dark, never on the grid
            int drips = 1 + rng.Next(2);
            for (int k = 0; k < drips; k++) Plink(At(b, 0) + (int)(Rand() * 16f * stepLen), 0.25f + 0.25f * Rand(), 1300f + 1500f * Rand());
        }
        foreach (var (b, st, len, n) in tune)
            Note(Kind.Whistle, At(b + 8, st), len * stepLen / SR * 0.95f, n, 0.15f, 0.55f, 0.3f);
        Master("music_dungeon", 0.75f, 0.35f, 2.6f, 0.86f, 0.45f, 1.2f);
    }

    static void Fever()
    {
        rng = new System.Random(1977);
        Setup(8, 124f, 0f);
        int[][] chords =
        {
            new[] { 56, 60, 63, 65 },   // Fm7
            new[] { 58, 61, 65, 68 },   // Bbm7
            new[] { 55, 58, 61, 63 },   // Eb7
            new[] { 56, 60, 63, 67 },   // Abmaj7
            new[] { 56, 60, 61, 65 },   // Dbmaj7
            new[] { 58, 61, 65, 68 },   // Bbm7
            new[] { 58, 60, 65, 67 },   // C7sus4
            new[] { 58, 60, 64, 67 },   // C7
        };
        int[] roots = { 29, 34, 39, 32, 37, 34, 36, 36 };
        // The hook, from the very first beat: (bar, step, length in steps, midi)
        var hook = new List<(int, float, float, int)>
        {
            (0,0,2,72),(0,2,2,75),(0,4,2,77),(0,6,2,75),(0,8,3,72),(0,11,1,70),(0,12,4,68),
            (1,0,2,70),(1,2,2,72),(1,4,4,73),(1,8,2,72),(1,10,2,70),(1,12,4,68),
            (2,0,2,67),(2,2,2,70),(2,4,2,75),(2,6,2,79),(2,8,4,77),(2,12,4,75),
            (3,0,6,72),(3,6,2,75),(3,8,8,79),
            (4,0,2,77),(4,2,2,80),(4,4,4,84),(4,8,2,80),(4,10,2,77),(4,12,4,72),
            (5,0,2,73),(5,2,2,77),(5,4,4,80),(5,8,4,77),(5,12,4,73),
            (6,0,4,72),(6,4,2,77),(6,6,2,79),(6,8,8,77),
            (7,0,4,76),(7,4,2,79),(7,6,2,82),(7,8,8,84),
        };
        float bar = 16 * stepLen / SR;

        for (int b = 0; b < 8; b++)
        {
            // drums: four on the floor, claps on 2 and 4, the "tss" of an open hat on every off-beat
            for (int st = 0; st < 16; st += 4) Kick(At(b, st), 1f);
            Clap(At(b, 4), 0.75f); Clap(At(b, 12), 0.8f);
            for (int st = 0; st < 16; st++)
                if (st % 4 == 2) Hat(At(b, st), 0.5f, true);
                else Hat(At(b, st), st % 2 == 1 ? 0.16f : 0.24f, false);
            if (b == 0 || b == 4) Crash(At(b, 0), 0.5f);
            if (b == 3 || b == 7) { Syndrum(At(b, 12), 0.45f, 330f); Syndrum(At(b, 14), 0.5f, 250f); }

            // the octave bass: root, octave, root, octave on the eighths, with a sixteenth pickup into the next chord
            int r = roots[b];
            for (int st = 0; st < 16; st += 2)
                Note(Kind.Bass, At(b, st), stepLen / SR * 0.85f, r + (st % 4 == 2 ? 12 : 0), st % 4 == 2 ? 0.45f : 0.55f, 0.02f);
            Note(Kind.Bass, At(b, 15), stepLen / SR * 0.7f, roots[(b + 1) % 8] + 12, 0.35f, 0.02f);

            // strings: a lush held chord, doubled an octave up, and stabs on the "and"s of 2 and 4
            foreach (int n in chords[b]) { Note(Kind.Pad, At(b, 0), bar, n, 0.06f, 0.45f); Note(Kind.Pad, At(b, 0), bar, n + 12, 0.035f, 0.5f); }
            foreach (int st in new[] { 6, 14 })
                foreach (int n in chords[b]) Note(Kind.Stab, At(b, st), 1.5f * stepLen / SR, n + 12, 0.07f, 0.25f);

            // the funky guitar: muted sixteenth scratches between the beats
            var tones = chords[b];
            for (int st = 1; st < 16; st += 2) Note(Kind.Pluck, At(b, st), stepLen / SR * 0.5f, tones[(st / 2) % 4] + 12, 0.04f, 0.1f, 0.15f);
        }
        // a string run sweeping up into the loop point
        for (int k = 0; k < 4; k++) Note(Kind.Stab, At(7, 12 + k), stepLen / SR, 72 + k * 4, 0.06f, 0.3f, 0.2f);
        foreach (var (b, st, len, n) in hook)
        {
            Note(Kind.Lead, At(b, st), len * stepLen / SR * 0.9f, n, 0.2f, 0.25f, 0.28f);
            Note(Kind.Lead, At(b, st), len * stepLen / SR * 0.9f, n + 12, 0.06f, 0.3f, 0.3f);
        }
        Master("music_fever", 0.32f, 0.26f);
    }

    // The ending: Felipe, Trevor and Marina in the açaí shop, then the credits. D major, 128 BPM bossa nova:
    // nylon-ish plucked chords strummed on the bossa pattern, a soft bass on one and three with its fifth on the
    // "and", rim clicks on the clave, a shaker, a light kick, a warm pad and a breathy flute melody with an echo.
    static void Acai()
    {
        rng = new System.Random(2026);
        Setup(16, 128f, 0.05f);
        int[][] chords =
        {
            new[] { 54, 57, 61, 64 }, new[] { 54, 57, 61, 64 },   // Dmaj9
            new[] { 56, 62, 66, 68 }, new[] { 56, 62, 66, 68 },   // E9
            new[] { 55, 59, 62, 66 }, new[] { 55, 61, 64, 66 },   // Em9, A13
            new[] { 54, 57, 61, 64 }, new[] { 55, 58, 61, 64 },   // Dmaj9, A7b9
            new[] { 55, 59, 62, 66 }, new[] { 55, 58, 62, 64 },   // Gmaj7, Gm6
            new[] { 54, 57, 61, 64 }, new[] { 54, 57, 59, 63 },   // F#m7, B7
            new[] { 55, 59, 62, 66 }, new[] { 55, 61, 64, 66 },   // Em9, A13
            new[] { 54, 57, 61, 64 }, new[] { 54, 57, 61, 64 },   // Dmaj9
        };
        int[] roots = { 38, 38, 40, 40, 40, 33, 38, 33, 43, 43, 42, 35, 40, 33, 38, 38 };
        var tune = new List<(int, float, float, int)>
        {
            (0,0,6,78),(0,6,2,76),(0,8,6,74),(0,14,2,73), (1,0,12,76),(1,12,4,69),
            (2,0,6,80),(2,6,2,78),(2,8,6,74),(2,14,2,71), (3,0,12,78),(3,12,4,76),
            (4,0,4,79),(4,4,4,78),(4,8,4,76),(4,12,4,74), (5,0,6,73),(5,6,2,74),(5,8,8,76),
            (6,0,6,81),(6,6,2,78),(6,8,8,74),             (7,0,4,73),(7,4,4,76),(7,8,4,79),(7,12,4,82),
            (8,0,8,83),(8,8,4,81),(8,12,4,79),            (9,0,8,82),(9,8,8,76),
            (10,0,6,81),(10,6,2,80),(10,8,8,76),          (11,0,6,78),(11,6,2,75),(11,8,8,81),
            (12,0,6,79),(12,6,2,78),(12,8,8,74),          (13,0,4,76),(13,4,4,73),(13,8,8,69),
            (14,0,16,74),                                 (15,4,2,69),(15,6,2,71),(15,8,2,73),(15,10,6,76),
        };
        float strum = 0.007f * SR;
        for (int bar = 0; bar < 16; bar++)
        {
            int r = roots[bar];
            // bass: root on one (long), fifth on the "and" of two, root on three, fifth leading on.
            foreach (var (st, len, iv) in new (float, float, int)[] { (0, 5, 0), (6, 2, 7), (8, 5, 0), (14, 2, 7) })
                Note(Kind.Bass, At(bar, st), len * stepLen / SR * 0.85f, r + iv, 0.42f, 0.05f);
            // guitar: the bossa comping pattern, alternating between two bars, each chord strummed low to high
            var hits = bar % 2 == 0 ? new[] { 0f, 3f, 6f, 10f, 12f } : new[] { 2f, 4f, 7f, 10f, 13f };
            foreach (float st in hits)
                for (int k = 0; k < 4; k++)
                    Note(Kind.Pluck, At(bar, st) + Mathf.RoundToInt(k * strum), 1.4f * stepLen / SR, chords[bar][k], 0.085f, 0.28f);
            foreach (int n in chords[bar]) Note(Kind.Pad, At(bar, 0), 16 * stepLen / SR, n - 12, 0.035f, 0.4f);
            // percussion
            Kick(At(bar, 0), 0.32f); Kick(At(bar, 6), 0.18f); Kick(At(bar, 8), 0.28f); Kick(At(bar, 14), 0.18f);
            foreach (float st in bar % 2 == 0 ? new[] { 0f, 3f, 6f, 10f, 13f } : new[] { 2f, 6f, 10f })
                Tamborim(At(bar, st), 0.12f);
            for (int st = 0; st < 16; st++) Hat(At(bar, st), st % 4 == 2 ? 0.16f : 0.08f, false);
            if (bar == 0 || bar == 8) Crash(At(bar, 0), 0.12f);
        }
        foreach (var (b, st, len, n) in tune)
            Note(Kind.Whistle, At(b, st), len * stepLen / SR * 0.93f, n, 0.15f, 0.35f, 0.22f);
        Master("music_acai", 0.4f, 0.25f, 1.4f, 0.78f, 0.3f, 1.3f);
    }

    static void Import(string n)
    {
        var imp = (AudioImporter)AssetImporter.GetAtPath($"{Dir}/{n}.wav");
        var s = imp.defaultSampleSettings;
        s.loadType = AudioClipLoadType.CompressedInMemory; s.compressionFormat = AudioCompressionFormat.Vorbis; s.quality = 0.7f;
        imp.defaultSampleSettings = s; imp.forceToMono = true; imp.SaveAndReimport();
    }

    public static string All()
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        Stage(); Boss(); Dungeon();
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        foreach (var n in new[] { "music_stage", "music_boss", "music_dungeon" }) Import(n);
        return $"rendered music_stage + music_boss + music_dungeon in {sw.ElapsedMilliseconds} ms";
    }

    // Renders only the Disco Fever track. Given a project path it writes into that checkout and leaves the import to
    // it (the .meta is checked in); without one it renders into this project and imports it.
    public static string FeverOnly(string projectPath = null)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        outDir = string.IsNullOrEmpty(projectPath) ? Dir : Path.Combine(projectPath, Dir);
        try { Fever(); } finally { outDir = Dir; }
        if (string.IsNullOrEmpty(projectPath)) { AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport); Import("music_fever"); }
        return $"rendered music_fever ({N / (float)SR:0.0} s loop) in {sw.ElapsedMilliseconds} ms";
    }

    // Renders only the dungeon track, leaving the other tracks untouched.
    public static string DungeonOnly()
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        Dungeon();
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        Import("music_dungeon");
        return $"rendered music_dungeon ({N / (float)SR:0.0} s loop) in {sw.ElapsedMilliseconds} ms";
    }

    // Renders only the ending's bossa, leaving the other tracks untouched.
    public static string AcaiOnly()
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        Acai();
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        Import("music_acai");
        return $"rendered music_acai ({N / (float)SR:0.0} s loop) in {sw.ElapsedMilliseconds} ms";
    }
}

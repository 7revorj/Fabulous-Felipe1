using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

// Synthesises the game's retro sound effects (square / triangle / noise chip voices, pitch sweeps, envelopes,
// a touch of bitcrush) and writes them as 16-bit mono WAVs to Assets/Resources/Sfx, where Ghastly.Sfx loads them.
// Re-runnable: SfxBuilder.All()
public static class SfxBuilder
{
    static int SR = 22050;
    const string Dir = "Assets/Resources/Sfx";
    static System.Random rng = new(1033);

    // ---------- voices ----------
    static float Sq(float ph, float duty = 0.5f) => Frac(ph) < duty ? 1f : -1f;
    static float Tri(float ph) { float f = Frac(ph); return f < 0.5f ? 4f * f - 1f : 3f - 4f * f; }
    static float Saw(float ph) => 2f * Frac(ph) - 1f;
    static float Frac(float x) => x - Mathf.Floor(x);
    static float Noise() => (float)rng.NextDouble() * 2f - 1f;
    static float Exp(float t, float decay) => Mathf.Exp(-t / decay);
    static float Lerp(float a, float b, float u) => a + (b - a) * Mathf.Clamp01(u);
    static float ExpSweep(float a, float b, float u) => a * Mathf.Pow(b / a, Mathf.Clamp01(u));
    static float Note(int semisFromA4) => 440f * Mathf.Pow(2f, semisFromA4 / 12f);
    // C5 = +3, E5 = +7, G5 = +10, C6 = +15 ...

    // A buffer plus a phase-accumulating oscillator helper.
    class Buf
    {
        public float[] s;
        public Buf(float seconds) { s = new float[(int)(seconds * SR)]; }
        public int N => s.Length;
        public float T(int i) => i / (float)SR;
        public float Dur => N / (float)SR;
        // Adds an oscillator whose frequency and amplitude are functions of time.
        public void Osc(Func<float, float> wave, Func<float, float> freq, Func<float, float> amp, float start = 0f, float len = -1f)
        {
            int a = (int)(start * SR), b = len < 0 ? N : Mathf.Min(N, a + (int)(len * SR));
            float ph = 0f;
            for (int i = a; i < b; i++)
            {
                float t = (i - a) / (float)SR;
                ph += freq(t) / SR;
                s[i] += wave(ph) * amp(t);
            }
        }
        // Noise with a one-pole low-pass whose cutoff (Hz) can move; optional sample-and-hold rate for crunch.
        public void Noise(Func<float, float> cutoff, Func<float, float> amp, float start = 0f, float len = -1f, float hold = 0f)
        {
            int a = (int)(start * SR), b = len < 0 ? N : Mathf.Min(N, a + (int)(len * SR));
            float y = 0f, held = 0f, holdPh = 1f;
            for (int i = a; i < b; i++)
            {
                float t = (i - a) / (float)SR;
                if (hold <= 0f) held = SfxBuilder.Noise();
                else { holdPh += hold / SR; if (holdPh >= 1f) { holdPh -= 1f; held = SfxBuilder.Noise(); } }
                float k = 1f - Mathf.Exp(-2f * Mathf.PI * Mathf.Min(cutoff(t), SR * 0.45f) / SR);
                y += (held - y) * k;
                s[i] += y * amp(t) * 1.6f;
            }
        }
        // Band-passed noise (state-variable filter) with a moving centre: vocal-ish formants.
        public void Band(Func<float, float> centre, float q, Func<float, float> amp, float start = 0f, float len = -1f)
        {
            int a = (int)(start * SR), b = len < 0 ? N : Mathf.Min(N, a + (int)(len * SR));
            float low = 0f, band = 0f;
            for (int i = a; i < b; i++)
            {
                float t = (i - a) / (float)SR;
                float f = 2f * Mathf.Sin(Mathf.PI * Mathf.Min(centre(t), SR * 0.2f) / SR);
                float high = SfxBuilder.Noise() - low - band / q;
                band += f * high; low += f * band;
                s[i] += band * amp(t);
            }
        }
        public void Crush(int levels) { for (int i = 0; i < N; i++) s[i] = Mathf.Round(s[i] * levels) / levels; }
        public void Drive(float g) { for (int i = 0; i < N; i++) s[i] = (float)Math.Tanh(s[i] * g); }
    }

    static void Save(string name, Buf b, float peak = 0.85f)
    {
        float max = 1e-4f; foreach (var v in b.s) max = Mathf.Max(max, Mathf.Abs(v));
        float g = peak / max;
        // short fade-out so nothing clicks at the end
        int fade = Mathf.Min(b.N, SR / 200);
        for (int i = 0; i < fade; i++) b.s[b.N - 1 - i] *= i / (float)fade;
        using var ms = new MemoryStream(); using var w = new BinaryWriter(ms);
        int bytes = b.N * 2;
        w.Write("RIFF".ToCharArray()); w.Write(36 + bytes); w.Write("WAVE".ToCharArray());
        w.Write("fmt ".ToCharArray()); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(SR); w.Write(SR * 2); w.Write((short)2); w.Write((short)16);
        w.Write("data".ToCharArray()); w.Write(bytes);
        foreach (var v in b.s) w.Write((short)Mathf.Clamp(v * g * 32767f, -32768f, 32767f));
        File.WriteAllBytes($"{Dir}/{name}.wav", ms.ToArray());
        made.Add(name);
    }
    static readonly List<string> made = new();

    // Arpeggio / melody helper: notes as (semitones from A4, start, length), square lead with a soft decay.
    static void Melody(Buf b, (int n, float at, float len)[] notes, float duty = 0.5f, float decay = 0.25f, float amp = 0.5f, float vib = 0f)
    {
        foreach (var (n, at, len) in notes)
            b.Osc(p => Sq(p, duty), t => Note(n) * (1f + vib * Mathf.Sin(t * 38f) * Mathf.Clamp01(t * 4f)),
                  t => amp * Exp(t, decay) * Mathf.Clamp01(t * 400f) * Mathf.Clamp01((len - t) * 200f), at, len);
    }

    static void Boom(Buf b, float amp, float len, float start = 0f)
    {
        b.Osc(Tri, t => ExpSweep(120f, 32f, t / (len * 0.6f)), t => amp * Exp(t, len * 0.35f), start, len);
        b.Osc(p => Sq(p, 0.5f), t => ExpSweep(90f, 30f, t / (len * 0.5f)), t => amp * 0.35f * Exp(t, len * 0.2f), start, len);
        b.Noise(t => ExpSweep(4000f, 120f, t / len), t => amp * 0.9f * Exp(t, len * 0.22f), start, len);
    }

    // ---------- lion roar (not chip) ----------
    // Source-filter voice like a big cat: a chaotic glottal pulse (jitter, shimmer, period-doubling and -tripling),
    // pulsed breath, low wide-open formants, a sub-octave body and chest rumble, hard saturation and a big reverb.
    // Shape: a rising moan swells into a long full-throated bellow, then trails off in three heavy grunts.
    static void BigRoar()
    {
        int keep = SR; SR = 44100;
        const float L = 3.6f, Tail = 1.2f;
        var rnd = new System.Random(1999);
        float R() => (float)rnd.NextDouble() * 2f - 1f;
        int N = (int)((L + Tail) * SR);
        float Wander(float t, float rate, float seed) => Mathf.PerlinNoise(t * rate, seed) * 2f - 1f;
        float Smooth(float u) => u <= 0f ? 0f : u >= 1f ? 1f : u * u * (3f - 2f * u);

        // Voice segments: (start, length, pitch from -> peak -> end, loudness, attack share)
        (float at, float len, float p0, float p1, float p2, float amp, float atk)[] segs =
        {
            (0.00f, 2.05f, 70f, 132f, 78f, 1.00f, 0.22f),   // the bellow
            (2.20f, 0.34f, 92f,  96f, 62f, 0.62f, 0.25f),   // grunt
            (2.66f, 0.30f, 86f,  88f, 58f, 0.48f, 0.25f),   // grunt
            (3.06f, 0.30f, 80f,  82f, 52f, 0.34f, 0.25f),   // grunt
        };
        float SegU(int k, float t) => (t - segs[k].at) / segs[k].len;
        float Env(float t)
        {
            float e = 0f;
            for (int k = 0; k < segs.Length; k++)
            {
                float u = SegU(k, t); if (u < 0f || u > 1f) continue;
                var sg = segs[k];
                float rise = Smooth(u / sg.atk), fall = Smooth((1f - u) / (k == 0 ? 0.35f : 0.55f));
                float swell = k == 0 ? Lerp(0.55f, 1f, Smooth(u / 0.45f)) : 1f;   // the bellow keeps building
                e = Mathf.Max(e, sg.amp * rise * fall * swell);
            }
            return e;
        }
        float F0(float t)
        {
            int k = 0; for (int j = 0; j < segs.Length; j++) if (t >= segs[j].at) k = j;
            var sg = segs[k]; float u = Mathf.Clamp01(SegU(k, t));
            float c = u < 0.3f ? ExpSweep(sg.p0, sg.p1, u / 0.3f) : ExpSweep(sg.p1, sg.p2, (u - 0.3f) / 0.7f);
            return c * (1f + 0.12f * Wander(t, 6f, 3.1f) + 0.05f * Wander(t, 29f, 8.4f));
        }
        float Open(float t) => Smooth(Env(t) * 1.3f);   // jaws open with the loudness

        // Glottal source: chaotic cycle by cycle.
        var src = new float[N]; var breath = new float[N];
        float ph = 0f, prevG = 0f, cycAmp = 1f, cycJit = 1f; int cycle = 0;
        for (int i = 0; i < N; i++)
        {
            float t = i / (float)SR;
            float e = Env(t);
            if (e <= 0f) { prevG = 0f; continue; }
            ph += F0(t) * cycJit / SR;
            if (ph >= 1f)
            {
                ph -= 1f; cycle++;
                cycJit = 1f + 0.08f * R();
                float chaos = Mathf.Clamp01(e * 1.2f);                      // louder = rougher
                float sub2 = (cycle % 2 == 0 ? 1f : 1f - 0.7f * chaos);     // period doubling
                float sub3 = (cycle % 3 == 0 ? 1f + 0.5f * chaos : 1f);     // and tripling: the rattle
                cycAmp = Mathf.Max(0.1f, 1f + 0.45f * R() * chaos) * sub2 * sub3;
            }
            const float open = 0.58f;
            float g = ph < open ? 0.5f * (1f - Mathf.Cos(Mathf.PI * ph / open)) : Mathf.Cos(Mathf.PI * 0.5f * (ph - open) / (1f - open));
            float dg = (g - prevG) * SR / 350f; prevG = g;
            src[i] = dg * cycAmp * e;
            breath[i] = R() * e * (0.3f + 0.7f * g);
        }

        // Vocal tract: low, wide-open big-cat formants.
        var outp = new float[N];
        (float fa, float fb, float q, float gain)[] formants = { (240f, 520f, 3.5f, 1.2f), (620f, 980f, 5f, 0.75f), (1500f, 1950f, 7f, 0.35f), (2500f, 2800f, 8f, 0.16f) };
        foreach (var (fa, fb, q, gain) in formants)
        {
            float x1 = 0, x2 = 0, y1 = 0, y2 = 0;
            for (int i = 0; i < N; i++)
            {
                float t = i / (float)SR;
                float fc = Mathf.Lerp(fa, fb, Open(t)) * (1f + 0.05f * Wander(t, 2.5f, fa));
                float w = 2f * Mathf.PI * fc / SR, alpha = Mathf.Sin(w) / (2f * q), cw = Mathf.Cos(w);
                float x = src[i] * 0.85f + breath[i] * 0.5f;
                float y = (alpha * x - alpha * x2 + 2f * cw * y1 - (1f - alpha) * y2) / (1f + alpha);
                x2 = x1; x1 = x; y2 = y1; y1 = y;
                outp[i] += y * gain;
            }
        }
        // Body: a sub-octave following the voice, the low-passed source, and a breathy chest rumble.
        {
            float subPh = 0f, lp = 0f, lp2 = 0f;
            float k1 = 1f - Mathf.Exp(-2f * Mathf.PI * 260f / SR), k2 = 1f - Mathf.Exp(-2f * Mathf.PI * 110f / SR);
            for (int i = 0; i < N; i++)
            {
                float t = i / (float)SR, e = Env(t);
                subPh += F0(t) * 0.5f / SR;
                lp += (src[i] - lp) * k1;
                lp2 += (R() * e - lp2) * k2;
                outp[i] += Mathf.Sin(subPh * Mathf.PI * 2f) * e * 0.22f + lp * 1.1f + lp2 * 2.2f;
            }
        }
        // Ferocity: rough flutter, then hard (but warm) saturation, like a throat at full force.
        float peak = 1e-4f; foreach (var v in outp) peak = Mathf.Max(peak, Mathf.Abs(v));
        for (int i = 0; i < N; i++)
        {
            float t = i / (float)SR;
            float rough = 1f + 0.4f * Wander(t, 45f, 9.9f);
            outp[i] = (float)Math.Tanh(outp[i] / peak * 4f * rough) * 0.8f;
        }
        // Big space: longer combs, more feedback.
        var wet = new float[N];
        foreach (float ms in new[] { 41.3f, 49.7f, 57.1f, 63.7f })
        {
            int d = (int)(ms * 0.001f * SR); var buf = new float[d]; int bi = 0; float damp = 0f;
            for (int i = 0; i < N; i++)
            {
                float y = buf[bi];
                damp += (y - damp) * 0.35f;
                buf[bi] = outp[i] + damp * 0.84f;
                bi = (bi + 1) % d;
                wet[i] += y * 0.25f;
            }
        }
        foreach (float ms in new[] { 6.3f, 2.1f })
        {
            int d = (int)(ms * 0.001f * SR); var buf = new float[d]; int bi = 0;
            for (int i = 0; i < N; i++)
            {
                float bv = buf[bi], x = wet[i], y = -0.7f * x + bv;
                buf[bi] = x + 0.7f * y; bi = (bi + 1) % d; wet[i] = y;
            }
        }
        var b = new Buf(L + Tail);
        for (int i = 0; i < N && i < b.N; i++) b.s[i] = outp[i] + wet[i] * 0.5f;
        for (int i = 0; i < b.N; i++) { float t = i / (float)SR; if (t > L) b.s[i] *= Mathf.Clamp01(1f - (t - L) / Tail); }
        Save("big_roar", b, 0.98f);
        SR = keep;
    }

    // ---------- boss jump: physical, punchy, crunchy (not chip) ----------
    static float Sine(float p) => Mathf.Sin(p * Mathf.PI * 2f);
    static float Hann(float u) => u < 0f || u > 1f ? 0f : 0.5f - 0.5f * Mathf.Cos(u * Mathf.PI * 2f);

    // A scatter of short band-passed noise grains: cracking stone, gravel, debris.
    static void Grains(Buf b, int count, float from, float to, float lenMin, float lenMax, float fMin, float fMax, float ampMax, float densityBias, System.Random r)
    {
        for (int k = 0; k < count; k++)
        {
            float u = Mathf.Pow((float)r.NextDouble(), densityBias);   // >1 crowds grains toward the start
            float at = Mathf.Lerp(from, to, u), len = Mathf.Lerp(lenMin, lenMax, (float)r.NextDouble());
            float fc = ExpSweep(fMin, fMax, (float)r.NextDouble());
            float amp = ampMax * Mathf.Lerp(0.3f, 1f, (float)r.NextDouble()) * Mathf.Lerp(1f, 0.25f, u);
            b.Band(t => fc, 2.5f, t => amp * Hann(t / len) * Exp(t, len * 0.4f) * 2f, at, len);
        }
    }

    static void Saturate(Buf b, float drive) { for (int i = 0; i < b.N; i++) b.s[i] = (float)Math.Tanh(b.s[i] * drive); }

    static void BossJump()
    {
        int keep = SR; SR = 44100;
        var r = new System.Random(4242);

        { // take-off: stone feet push off the asphalt, grit crunches, the wings beat once, hard
            var b = new Buf(0.8f);
            b.Noise(t => 9000f, t => 0.9f * Exp(t, 0.003f));                                    // contact click
            b.Osc(Sine, t => ExpSweep(130f, 42f, t / 0.09f), t => 1.3f * Exp(t, 0.09f));          // push-off thump
            b.Noise(t => 400f, t => 0.9f * Exp(t, 0.05f));                                        // body thud
            Grains(b, 7, 0f, 0.03f, 0.008f, 0.02f, 900f, 2600f, 1.1f, 1f, r);                     // concrete cracks
            Grains(b, 45, 0f, 0.28f, 0.004f, 0.014f, 1200f, 5000f, 0.7f, 1.8f, r);                // gravel crunch
            // Wing beat: a deep "FWOOMP" of moving air.
            b.Band(t => ExpSweep(220f, 700f, t / 0.18f) * (t < 0.18f ? 1f : ExpSweep(1f, 0.45f, (t - 0.18f) / 0.3f)), 1.3f,
                   t => 1.1f * Mathf.Sin(Mathf.Clamp01(t / 0.5f) * Mathf.PI) * Mathf.Sin(Mathf.Clamp01(t / 0.5f) * Mathf.PI), 0.1f, 0.5f);
            b.Osc(Sine, t => 55f, t => 0.5f * Mathf.Sin(Mathf.Clamp01(t / 0.35f) * Mathf.PI), 0.14f, 0.35f);   // air push
            Saturate(b, 2.2f);
            Save("boss_leap", b, 0.95f);
        }
        { // landing: a crack, a gut punch, then the street breaks and the rubble rains down
            var b = new Buf(1.6f);
            b.Noise(t => 12000f, t => 1.2f * Exp(t, 0.0025f));                                   // impact crack
            b.Osc(Sine, t => ExpSweep(100f, 30f, t / 0.28f), t => 1.6f * Exp(t, 0.32f) * Mathf.Clamp01(t * 2000f));   // sub punch
            b.Osc(Sine, t => ExpSweep(190f, 60f, t / 0.12f), t => 0.8f * Exp(t, 0.08f));          // chest of the hit
            b.Noise(t => ExpSweep(1800f, 200f, t / 0.25f), t => 1.3f * Exp(t, 0.11f));            // body thud
            Grains(b, 14, 0f, 0.06f, 0.01f, 0.035f, 500f, 2200f, 1.4f, 1.2f, r);                  // slabs cracking
            Grains(b, 140, 0.005f, 0.7f, 0.003f, 0.016f, 900f, 6500f, 0.8f, 2.2f, r);             // concrete crunch
            Grains(b, 40, 0.18f, 1.3f, 0.002f, 0.008f, 2500f, 7500f, 0.35f, 1.4f, r);             // debris patter
            b.Noise(t => 160f, t => 0.7f * Exp(t, 0.5f) * Mathf.Clamp01(t * 30f));                // dust rumble
            Saturate(b, 2.6f);
            // short slap-back off the buildings
            int d = (int)(0.085f * SR); for (int i = b.N - 1; i >= d; i--) b.s[i] += b.s[i - d] * 0.28f;
            Save("boss_slam", b, 0.98f);
        }
        SR = keep;
    }

    // ---------- "oof": a short human grunt on a punch (not chip) ----------
    // A gruff glottal pulse through "oo"/"uh" formants that close into a breathy "f", over an impact thump.
    static void Oof(string name, float f0a, float f0b, float len, (float a, float b)[] formantGlide, int seed)
    {
        int keep = SR; SR = 44100;
        var r = new System.Random(seed);
        float R() => (float)r.NextDouble() * 2f - 1f;
        var b = new Buf(len + 0.12f);
        int n = b.N;
        var src = new float[n]; var breath = new float[n];
        float Env(float t) => Mathf.Clamp01(t / 0.008f) * Mathf.Clamp01((len - t) / (len * 0.45f));
        float ph = 0f, prev = 0f, amp = 1f, jit = 1f; int cyc = 0;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SR; if (t > len) break;
            float u = t / len;
            ph += ExpSweep(f0a, f0b, u) * jit / SR;
            if (ph >= 1f) { ph -= 1f; cyc++; jit = 1f + 0.04f * R(); amp = (1f + 0.25f * R()) * (cyc % 2 == 0 ? 1f : 0.7f); }   // a little gravel
            const float open = 0.6f;
            float g = ph < open ? 0.5f * (1f - Mathf.Cos(Mathf.PI * ph / open)) : Mathf.Cos(Mathf.PI * 0.5f * (ph - open) / (1f - open));
            float dg = (g - prev) * SR / 300f; prev = g;
            float e = Env(t);
            src[i] = dg * amp * e;
            breath[i] = R() * e * (0.3f + 0.7f * g) * (0.4f + 0.6f * u);   // breathier as it trails off
        }
        float[] q = { 5f, 7f, 9f }, gain = { 1f, 0.55f, 0.25f };
        for (int k = 0; k < formantGlide.Length; k++)
        {
            float x1 = 0, x2 = 0, y1 = 0, y2 = 0;
            var (fa, fb) = formantGlide[k];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SR;
                float fc = Mathf.Lerp(fa, fb, Mathf.Clamp01(t / len));
                float w = 2f * Mathf.PI * fc / SR, alpha = Mathf.Sin(w) / (2f * q[k]), cw = Mathf.Cos(w);
                float x = src[i] + breath[i] * 0.4f;
                float y = (alpha * x - alpha * x2 + 2f * cw * y1 - (1f - alpha) * y2) / (1f + alpha);
                x2 = x1; x1 = x; y2 = y1; y1 = y;
                b.s[i] += y * gain[k] * 1.6f;
            }
        }
        // the "f": a soft fricative as the lips close
        b.Band(t => 4200f, 1.2f, t => 0.22f * Mathf.Sin(Mathf.Clamp01(t / 0.09f) * Mathf.PI), len * 0.7f, 0.09f);
        // the punch landing: a click and a body thump under the voice
        b.Noise(t => 7000f, t => 0.7f * Exp(t, 0.003f));
        b.Osc(Sine, t => ExpSweep(120f, 55f, t / 0.06f), t => 0.9f * Exp(t, 0.05f));
        b.Noise(t => 500f, t => 0.8f * Exp(t, 0.03f));
        Saturate(b, 1.6f);
        Save(name, b, 0.9f);
        SR = keep;
    }

    // The kiss lands: a round, wet "pop" (a cork / lips pop), not a chime.
    static void KissPop()
    {
        int keep = SR; SR = 44100;
        var b = new Buf(0.16f);
        b.Noise(t => 6000f, t => 0.6f * Exp(t, 0.0015f));                                                   // the click
        b.Osc(Sine, t => ExpSweep(1150f, 300f, t / 0.022f), t => 1f * Exp(t, 0.028f) * Mathf.Clamp01(t * 3000f));   // "pk"
        b.Osc(Sine, t => ExpSweep(640f, 470f, t / 0.05f), t => 0.45f * Exp(t, 0.045f), 0.006f);              // wet bloop
        b.Band(t => 2600f, 1.5f, t => 0.25f * Exp(t, 0.018f));                                             // puff of air
        Saturate(b, 1.4f);
        Save("kiss_pop", b, 0.8f);
        SR = keep;
    }

    public static string All()
    {
        Directory.CreateDirectory(Dir);
        made.Clear(); rng = new System.Random(1033);

        // ================= Title screen =================
        { // letter lands: a short falling blip with a tick. Played with rising pitch per letter.
            var b = new Buf(0.12f);
            b.Osc(p => Sq(p, 0.25f), t => ExpSweep(1100f, 320f, t / 0.07f), t => 0.6f * Exp(t, 0.04f));
            b.Noise(t => 6000f, t => 0.4f * Exp(t, 0.012f));
            Save("title_drop", b);
        }
        { // FELIPE letter zooms in: a rising zap
            var b = new Buf(0.2f);
            b.Osc(p => Sq(p, 0.5f), t => ExpSweep(180f, 1300f, t / 0.18f), t => 0.45f * Mathf.Clamp01(t * 40f) * Exp(t, 0.12f));
            b.Osc(p => Sq(p, 0.125f), t => ExpSweep(187f, 1350f, t / 0.18f), t => 0.3f * Exp(t, 0.12f));
            b.Noise(t => ExpSweep(800f, 7000f, t / 0.18f), t => 0.25f * Exp(t, 0.08f));
            b.Crush(10);
            Save("title_zoom", b);
        }
        { // swoosh brushes on
            var b = new Buf(0.3f);
            b.Noise(t => ExpSweep(500f, 6000f, t / 0.22f), t => 0.8f * Mathf.Sin(Mathf.Clamp01(t / 0.26f) * Mathf.PI));
            Save("title_swish", b, 0.6f);
        }
        { // crown falls (spinning whistle)
            var b = new Buf(0.45f);
            b.Osc(Tri, t => ExpSweep(1600f, 500f, t / 0.42f) * (1f + 0.06f * Sq(t * 18f)), t => 0.5f * Mathf.Clamp01(t * 20f));
            Save("title_whistle", b, 0.5f);
        }
        { // crown slam: big boom + sparkly major arpeggio
            var b = new Buf(1.3f);
            Boom(b, 1f, 0.9f);
            Melody(b, new[] { (15, 0.02f, 0.5f), (19, 0.07f, 0.5f), (22, 0.12f, 0.5f), (27, 0.17f, 0.9f), (31, 0.22f, 0.9f) }, 0.25f, 0.25f, 0.28f);
            Save("title_slam", b);
        }
        { // subtitle: a gothic church bell toll with a low organ minor chord under it
            var b = new Buf(2.6f);
            float f0 = 98f;   // G2
            float[] partials = { 0.5f, 1f, 1.19f, 1.5f, 2f, 2.74f, 3.76f, 5.4f };
            float[] amps = { 0.5f, 0.8f, 0.45f, 0.35f, 0.4f, 0.25f, 0.18f, 0.1f };
            for (int k = 0; k < partials.Length; k++)
            {
                float fk = f0 * partials[k], ak = amps[k], dk = 1.6f / (1f + k * 0.35f);
                b.Osc(p => Mathf.Sin(p * Mathf.PI * 2f), t => fk, t => ak * Exp(t, dk) * Mathf.Clamp01(t * 300f));
            }
            b.Noise(t => 3000f, t => 0.25f * Exp(t, 0.02f));   // clapper strike
            foreach (int n in new[] { -26, -23, -19 })        // G2 Bb2 D3, a soft organ swell
                b.Osc(p => Sq(p, 0.3f), t => Note(n), t => 0.07f * Mathf.Clamp01(t * 3f) * Exp(t, 1.4f));
            b.Crush(24);
            Save("title_toll", b);
        }
        { // portrait slides in
            var b = new Buf(0.3f);
            b.Noise(t => ExpSweep(300f, 2500f, t / 0.25f), t => 0.7f * Mathf.Sin(Mathf.Clamp01(t / 0.28f) * Mathf.PI));
            b.Osc(Tri, t => ExpSweep(200f, 600f, t / 0.25f), t => 0.2f * Exp(t, 0.1f));
            Save("title_whoosh", b, 0.5f);
        }
        { // PRESS START: a bright confirm jingle
            var b = new Buf(0.9f);
            Melody(b, new[] { (3, 0f, 0.08f), (7, 0.07f, 0.08f), (10, 0.14f, 0.08f), (15, 0.21f, 0.65f) }, 0.5f, 0.35f, 0.45f, 0.012f);
            Melody(b, new[] { (-9, 0f, 0.08f), (-5, 0.07f, 0.08f), (-2, 0.14f, 0.08f), (3, 0.21f, 0.65f) }, 0.25f, 0.3f, 0.25f);
            Save("title_start", b);
        }

        // ================= Felipe =================
        { // melee swing
            var b = new Buf(0.14f);
            b.Noise(t => ExpSweep(900f, 4500f, t / 0.1f), t => 0.8f * Mathf.Sin(Mathf.Clamp01(t / 0.12f) * Mathf.PI));
            Save("swing", b, 0.55f);
        }
        { // blow a kiss: "mwah" — a lip smack and a rising sweet chirp
            var b = new Buf(0.32f);
            b.Noise(t => 2500f, t => 0.5f * Exp(t, 0.01f));
            b.Osc(Tri, t => t < 0.09f ? ExpSweep(500f, 900f, t / 0.09f) : ExpSweep(900f, 1700f, (t - 0.09f) / 0.12f),
                  t => 0.6f * Mathf.Clamp01(t * 60f) * Exp(t, 0.13f));
            b.Osc(p => Sq(p, 0.125f), t => ExpSweep(1000f, 1800f, t / 0.2f), t => 0.15f * Exp(t, 0.1f));
            Save("kiss", b, 0.6f);
        }
        KissPop();
        { // bubble gum blown: wobbly rising puffs
            var b = new Buf(0.32f);
            b.Osc(Tri, t => ExpSweep(160f, 620f, t / 0.3f), t => 0.55f * (0.55f + 0.45f * Mathf.Sin(t * 2f * Mathf.PI * 22f)) * Mathf.Clamp01(t * 30f));
            b.Noise(t => 700f, t => 0.15f * (0.5f + 0.5f * Mathf.Sin(t * 2f * Mathf.PI * 22f)));
            Save("bubble_blow", b, 0.55f);
        }
        { // bubble pops: a wet snap
            var b = new Buf(0.2f);
            b.Noise(t => ExpSweep(9000f, 1500f, t / 0.05f), t => 1f * Exp(t, 0.018f));
            b.Osc(p => Sq(p, 0.5f), t => ExpSweep(1800f, 300f, t / 0.06f), t => 0.45f * Exp(t, 0.035f));
            Save("bubble_pop", b, 0.8f);
        }
        { // dash
            var b = new Buf(0.18f);
            b.Noise(t => ExpSweep(1200f, 7000f, t / 0.12f), t => 0.8f * Exp(t, 0.06f) * Mathf.Clamp01(t * 200f));
            b.Osc(p => Sq(p, 0.25f), t => ExpSweep(300f, 900f, t / 0.12f), t => 0.15f * Exp(t, 0.05f));
            Save("dash", b, 0.5f);
        }
        { // hit lands on an enemy: punchy thud + crunch
            var b = new Buf(0.16f);
            b.Osc(p => Sq(p, 0.5f), t => ExpSweep(260f, 70f, t / 0.1f), t => 0.7f * Exp(t, 0.05f));
            b.Noise(t => ExpSweep(5000f, 800f, t / 0.08f), t => 0.8f * Exp(t, 0.025f), 0f, -1f, 9000f);
            b.Crush(12);
            Save("hit", b);
        }
        { // Felipe gets hurt
            var b = new Buf(0.28f);
            b.Osc(p => Sq(p, 0.25f), t => ExpSweep(700f, 220f, t / 0.25f) * (1f + 0.08f * Mathf.Sin(t * 120f)), t => 0.6f * Exp(t, 0.12f));
            b.Noise(t => 3000f, t => 0.4f * Exp(t, 0.03f));
            b.Crush(10);
            Save("hurt", b);
        }
        { // Felipe goes down: a sad falling tune
            var b = new Buf(1.2f);
            Melody(b, new[] { (10, 0f, 0.18f), (6, 0.18f, 0.18f), (3, 0.36f, 0.18f), (-2, 0.54f, 0.6f) }, 0.5f, 0.4f, 0.45f, 0.02f);
            Save("player_die", b);
        }
        { // celebrate after a wave
            var b = new Buf(0.7f);
            Melody(b, new[] { (10, 0f, 0.09f), (15, 0.09f, 0.09f), (19, 0.18f, 0.09f), (22, 0.27f, 0.4f) }, 0.25f, 0.25f, 0.4f);
            Save("wave_clear", b);
        }

        // ================= Enemies =================
        { // an enemy goes down: crunchy falling burst
            var b = new Buf(0.42f);
            b.Osc(p => Sq(p, 0.5f), t => ExpSweep(500f, 50f, t / 0.35f), t => 0.55f * Exp(t, 0.15f));
            b.Noise(t => ExpSweep(6000f, 300f, t / 0.35f), t => 0.7f * Exp(t, 0.12f), 0f, -1f, 6000f);
            b.Crush(8);
            Save("enemy_die", b);
        }
        { // enemy swing: lower, heavier whoosh
            var b = new Buf(0.18f);
            b.Noise(t => ExpSweep(500f, 2500f, t / 0.14f), t => 0.8f * Mathf.Sin(Mathf.Clamp01(t / 0.16f) * Mathf.PI));
            Save("enemy_swing", b, 0.5f);
        }
        { // enemy fires a shot: a classic pew
            var b = new Buf(0.16f);
            b.Osc(p => Sq(p, 0.25f), t => ExpSweep(1400f, 250f, t / 0.14f), t => 0.6f * Exp(t, 0.06f));
            b.Noise(t => 4000f, t => 0.3f * Exp(t, 0.015f));
            Save("shoot", b, 0.55f);
        }
        { // leap take-off
            var b = new Buf(0.3f);
            b.Osc(p => Sq(p, 0.25f), t => ExpSweep(140f, 520f, t / 0.25f), t => 0.45f * Exp(t, 0.15f));
            b.Noise(t => ExpSweep(500f, 3000f, t / 0.2f), t => 0.4f * Exp(t, 0.1f));
            Save("leap", b, 0.6f);
        }
        { // heavy landing slam
            var b = new Buf(0.7f);
            Boom(b, 1f, 0.6f);
            b.Drive(1.8f);
            Save("slam", b);
        }

        // ================= Boss intro =================
        { // stone rumble (2.2 s), growing
            var b = new Buf(2.3f);
            b.Noise(t => 160f + 120f * t, t => Mathf.Clamp01(t / 2.1f) * (0.7f + 0.3f * Mathf.Sin(t * 37f)) * Mathf.Clamp01((2.3f - t) * 8f), 0f, -1f, 1500f);
            b.Osc(Tri, t => 42f + 6f * Mathf.Sin(t * 9f), t => 0.5f * Mathf.Clamp01(t / 2f));
            for (int k = 0; k < 14; k++)
            {   // grinding cracks, denser toward the end
                float at = 2.1f * Mathf.Sqrt((float)rng.NextDouble());
                b.Noise(t => 5000f, t => 0.5f * Exp(t, 0.015f), at, 0.06f, 7000f);
            }
            Save("rumble", b, 0.75f);
        }
        { // eyes ignite: eerie rising whine
            var b = new Buf(0.9f);
            b.Osc(p => Mathf.Sin(p * Mathf.PI * 2f), t => ExpSweep(220f, 880f, t / 0.7f) * (1f + 0.03f * Mathf.Sin(t * 40f)), t => 0.5f * Mathf.Clamp01(t * 6f) * Exp(t, 0.5f));
            b.Osc(p => Sq(p, 0.125f), t => ExpSweep(233f, 932f, t / 0.7f), t => 0.12f * Mathf.Clamp01(t * 6f) * Exp(t, 0.5f));
            Save("eyes", b, 0.5f);
        }
        { // the stone shell bursts
            var b = new Buf(1.1f);
            Boom(b, 1f, 0.9f);
            for (int k = 0; k < 10; k++) b.Noise(t => 6000f, t => 0.6f * Exp(t, 0.02f), 0.05f + (float)rng.NextDouble() * 0.5f, 0.08f, 8000f);
            b.Drive(2f);
            Save("burst", b);
        }
        { // demonic roar: detuned saws with a growl, dropping in pitch
            var b = new Buf(1.6f);
            for (int k = 0; k < 3; k++)
            {
                float det = 1f + k * 0.013f;
                b.Osc(Saw, t => det * (t < 0.25f ? ExpSweep(70f, 130f, t / 0.25f) : ExpSweep(130f, 55f, (t - 0.25f) / 1.2f)) * (1f + 0.05f * Mathf.Sin(t * 70f)),
                      t => 0.35f * Mathf.Clamp01(t * 8f) * Mathf.Clamp01((1.55f - t) * 3f));
            }
            b.Noise(t => 900f, t => 0.6f * (0.6f + 0.4f * Mathf.Sin(t * 2f * Mathf.PI * 31f)) * Mathf.Clamp01(t * 8f) * Mathf.Clamp01((1.55f - t) * 3f), 0f, -1f, 2200f);
            b.Drive(3f); b.Crush(14);
            Save("roar", b, 0.8f);
        }
        BigRoar();
        BossJump();
        Oof("oof_0", 155f, 100f, 0.2f, new[] { (430f, 330f), (1000f, 780f), (2450f, 2300f) }, 11);   // "oof"
        Oof("oof_1", 132f, 88f, 0.22f, new[] { (620f, 460f), (1180f, 950f), (2500f, 2350f) }, 22);   // "uff"
        Oof("oof_2", 172f, 112f, 0.17f, new[] { (520f, 380f), (920f, 740f), (2400f, 2250f) }, 33);   // "ugh"
        { // boss title card: an ominous diminished stab
            var b = new Buf(1.6f);
            foreach (int n in new[] { -33, -30, -27, -24 })   // C2 Eb2 Gb2 A2
            {
                b.Osc(Saw, t => Note(n), t => 0.22f * Exp(t, 0.7f) * Mathf.Clamp01(t * 200f));
                b.Osc(p => Sq(p, 0.5f), t => Note(n + 12) * 1.003f, t => 0.12f * Exp(t, 0.5f));
            }
            Boom(b, 0.6f, 0.6f);
            b.Drive(1.5f);
            Save("stinger", b);
        }
        { // the boss falls
            var b = new Buf(2f);
            Boom(b, 1f, 1.4f);
            b.Osc(Saw, t => ExpSweep(160f, 30f, t / 1.6f), t => 0.4f * Exp(t, 0.6f));
            for (int k = 0; k < 8; k++) Boom(b, 0.5f, 0.4f, 0.15f + k * 0.17f);
            b.Drive(1.6f); b.Crush(10);
            Save("boss_die", b);
        }
        { // victory fanfare
            var b = new Buf(2.2f);
            Melody(b, new[] { (3, 0f, 0.12f), (3, 0.14f, 0.12f), (3, 0.28f, 0.12f), (7, 0.42f, 0.36f), (5, 0.8f, 0.18f), (10, 0.98f, 0.18f), (15, 1.16f, 0.9f) }, 0.5f, 0.6f, 0.45f, 0.015f);
            Melody(b, new[] { (-9, 0f, 0.4f), (-5, 0.42f, 0.36f), (-7, 0.8f, 0.36f), (-2, 1.16f, 0.9f) }, 0.25f, 0.6f, 0.25f);
            Melody(b, new[] { (-21, 0f, 0.4f), (-17, 0.42f, 0.36f), (-19, 0.8f, 0.36f), (-14, 1.16f, 0.9f) }, 0.5f, 0.6f, 0.2f);
            Save("victory", b);
        }

        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        foreach (var n in made)
        {
            var imp = (AudioImporter)AssetImporter.GetAtPath($"{Dir}/{n}.wav");
            var s = imp.defaultSampleSettings;
            s.loadType = AudioClipLoadType.DecompressOnLoad; s.compressionFormat = AudioCompressionFormat.ADPCM;
            imp.defaultSampleSettings = s; imp.forceToMono = true; imp.SaveAndReimport();
        }
        return $"{made.Count} sounds: {string.Join(", ", made)}";
    }
}

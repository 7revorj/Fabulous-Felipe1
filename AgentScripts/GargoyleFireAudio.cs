using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

// The enraged gargoyle's fire sounds, synthesised into Assets/Resources/Sfx (Ghastly.Sfx plays them by name).
//   fire_inhale   a rising, sucking rush with a throaty rumble and crackles: the wind-up
//   fire_breath   a roaring jet of flame: turbulent low-passed noise, a hiss on top, crackle and a deep rumble
// Re-runnable: GargoyleFireAudio.All()
public static class GargoyleFireAudio
{
    const int SR = 44100;
    const string Dir = "Assets/Resources/Sfx";
    static System.Random rng = new(451);
    static float Noise() => (float)rng.NextDouble() * 2f - 1f;
    static float ExpSweep(float a, float b, float u) => a * Mathf.Pow(b / a, Mathf.Clamp01(u));
    static float Smooth(float u) { u = Mathf.Clamp01(u); return u * u * (3f - 2f * u); }

    struct Svf
    {
        float low, band;
        public float Lp(float x, float fc, float q) { Step(x, fc, q); return low; }
        public float Bp(float x, float fc, float q) { Step(x, fc, q); return band; }
        void Step(float x, float fc, float q)
        {
            float f = 2f * Mathf.Sin(Mathf.PI * Mathf.Clamp(fc, 20f, SR * 0.2f) / SR);
            low += f * band; float high = x - low - band / q; band += f * high;
        }
    }

    // Slowly wandering value in [0,1]: the turbulence of a flame.
    sealed class Wander
    {
        float v = 0.5f, target = 0.5f; int left;
        readonly int period;
        public Wander(float hz) => period = Mathf.Max(1, (int)(SR / hz));
        public float Next()
        {
            if (--left <= 0) { left = period; target = (float)rng.NextDouble(); }
            v += (target - v) * (8f / period);
            return v;
        }
    }

    static void Crackle(float[] o, float from, float to, System.Func<float, float> rate, float gain)
    {
        var f = new Svf();
        for (int i = (int)(from * SR); i < Mathf.Min(o.Length, (int)(to * SR)); i++)
        {
            float t = i / (float)SR;
            float x = rng.NextDouble() < rate(t) / SR ? Noise() * 4f : 0f;
            o[i] += f.Bp(x, 3000f + 1500f * (float)rng.NextDouble(), 2f) * gain;
        }
    }

    static float[] Breath(float dur)
    {
        var o = new float[(int)(dur * SR)];
        Svf body = new(), body2 = new(), hiss = new(), rum = new();
        var turb = new Wander(14f); var turb2 = new Wander(5f);
        float ph = 0f;
        for (int i = 0; i < o.Length; i++)
        {
            float t = i / (float)SR;
            float env = Smooth(t / 0.06f) * Mathf.Clamp01((dur - t) / 0.35f);
            float tu = turb.Next(), tu2 = turb2.Next();
            float n = Noise();
            // the roar: noise through a low resonant band that the turbulence pushes around
            float roar = body2.Lp(body.Lp(n, 380f + 650f * tu, 1.8f), 1400f, 0.7f) * (0.8f + 0.6f * tu2);
            float hs = hiss.Bp(n, 3800f + 1200f * tu2, 0.9f) * 0.22f;
            ph += (42f + 10f * tu) / SR;
            float rumble = rum.Lp(Mathf.Sin(ph * Mathf.PI * 2f) + n * 0.6f, 160f, 1f) * 0.9f;
            float onset = Mathf.Exp(-t / 0.07f) * Noise() * 0.6f;   // the whoomph as it ignites
            o[i] = (roar * 1.6f + hs + rumble + onset) * env;
        }
        Crackle(o, 0f, dur, t => 90f, 0.35f);
        return o;
    }

    static float[] Inhale(float dur)
    {
        var o = new float[(int)(dur * SR)];
        Svf air = new(), throat = new();
        var turb = new Wander(9f);
        float ph = 0f;
        for (int i = 0; i < o.Length; i++)
        {
            float t = i / (float)SR, u = t / dur;
            float env = Smooth(u * 1.3f) * Mathf.Clamp01((dur - t) / 0.04f);
            float n = Noise();
            float a = air.Bp(n, ExpSweep(500f, 2600f, u), 1.4f) * (0.7f + 0.5f * turb.Next());
            ph += ExpSweep(55f, 85f, u) / SR;
            float growl = throat.Lp((ph % 1f) * 2f - 1f, 300f + 400f * u, 1.5f) * 0.45f;
            o[i] = (a + growl) * env;
        }
        Crackle(o, 0.2f, dur, t => 40f + 160f * t, 0.25f);
        return o;
    }

    static float[] Reverb(float[] x, float mix)
    {
        float[] ms = { 29.7f, 37.1f, 41.1f, 43.7f };
        var o = new float[x.Length + SR / 2];
        var wet = new float[o.Length];
        foreach (var m in ms)
        {
            int len = (int)(m * 0.001f * SR); var buf = new float[len]; int bi = 0; float lp = 0f;
            for (int i = 0; i < o.Length; i++)
            {
                float y = buf[bi]; lp += (y - lp) * 0.4f;
                buf[bi] = (i < x.Length ? x[i] : 0f) + lp * 0.75f;
                bi = (bi + 1) % len; wet[i] += y / ms.Length;
            }
        }
        for (int i = 0; i < o.Length; i++) o[i] = (i < x.Length ? x[i] : 0f) + wet[i] * mix;
        return o;
    }

    static readonly List<string> made = new();
    static void Save(string name, float[] x, float peak)
    {
        for (int i = 0; i < x.Length; i++) x[i] = (float)System.Math.Tanh(x[i] * 1.4f);
        float max = 1e-4f; foreach (var v in x) max = Mathf.Max(max, Mathf.Abs(v));
        int fade = Mathf.Min(x.Length, SR / 50);
        for (int i = 0; i < fade; i++) x[x.Length - 1 - i] *= i / (float)fade;
        using var ms = new MemoryStream(); using var w = new BinaryWriter(ms);
        int bytes = x.Length * 2;
        w.Write("RIFF".ToCharArray()); w.Write(36 + bytes); w.Write("WAVE".ToCharArray());
        w.Write("fmt ".ToCharArray()); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(SR); w.Write(SR * 2); w.Write((short)2); w.Write((short)16);
        w.Write("data".ToCharArray()); w.Write(bytes);
        foreach (var v in x) w.Write((short)Mathf.Clamp(v / max * peak * 32767f, -32768f, 32767f));
        File.WriteAllBytes($"{Dir}/{name}.wav", ms.ToArray());
        made.Add(name);
    }

    public static string All()
    {
        made.Clear(); rng = new System.Random(451);
        Save("fire_inhale", Reverb(Inhale(0.8f), 0.25f), 0.7f);
        Save("fire_breath", Reverb(Breath(1.9f), 0.3f), 0.85f);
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

using System;
using System.IO;
using UnityEditor;
using UnityEngine;

// Sounds for Felipe's resurrection (Resources/Sfx), synthesised and processed here:
//   arise_voice  "Arise... my champion." The dry line is macOS text-to-speech (Daniel, en_GB), rendered with
//                `say -v Daniel -r 112 -o arise.aiff "Arise. [[slnc 220]] My champion."` and converted to
//                AgentScripts/VoiceSource/arise_dry.wav (afconvert -f WAVE -d LEI16@44100 -c 1). Here it is pitched
//                down, doubled, and put in a big stone-cathedral reverb so it sounds like it comes from above.
//   holy_choir   a choir "ahh" swelling on a D major chord with glassy bells, under the beam of light.
//   holy_rise    a rising shimmer that lands on a bright chime as Felipe stands back up.
// Run: unity command script run --file AgentScripts/ResurrectionAudio.cs --entry ResurrectionAudio.All
public static class ResurrectionAudio
{
    const int Rate = 44100;
    const string Dir = "Assets/Resources/Sfx";
    const string VoiceSrc = "AgentScripts/VoiceSource/arise_dry.wav";

    public static string All()
    {
        var log = Voice() + "\n" + Choir() + "\n" + Rise();
        AssetDatabase.Refresh();
        return log;
    }

    // ---------------- Voice ----------------
    static string Voice()
    {
        float[] dry = ReadWav(VoiceSrc);
        // Down ~3 semitones (also a touch slower, more solemn), with a second voice a little lower and later.
        float[] a = Resample(dry, 0.84f);
        float[] b = Resample(dry, 0.80f);
        int pre = (int)(0.025f * Rate);
        var mix = new float[Mathf.Max(a.Length, b.Length + pre) + Rate * 4];
        for (int i = 0; i < a.Length; i++) mix[i] += a[i];
        for (int i = 0; i < b.Length; i++) mix[i + pre] += b[i] * 0.45f;
        // Warm it: gentle low-pass takes the synthetic edge off.
        LowPass(mix, 5200f);
        var wet = Reverb(mix, room: 0.9f, damp: 0.35f, preDelay: 0.05f);
        var outp = new float[mix.Length];
        for (int i = 0; i < mix.Length; i++) outp[i] = mix[i] * 0.85f + wet[i] * 0.6f;
        Write("arise_voice", Trim(outp), 0.95f);
        return $"arise_voice from {dry.Length / (float)Rate:0.00}s dry";
    }

    // ---------------- Choir ----------------
    static string Choir()
    {
        float len = 6f;
        int n = (int)(len * Rate);
        var s = new float[n];
        var rng = new System.Random(77);
        // D major, spread over three octaves, each note sung by three slightly detuned voices.
        float[] notes = { Note(-19), Note(-15), Note(-12), Note(-7), Note(-3), Note(0), Note(5) };   // D3 F#3 A3 D4 F#4 A4 D5
        foreach (float f in notes)
            for (int v = 0; v < 3; v++)
            {
                float det = 1f + (float)(rng.NextDouble() - 0.5) * 0.008f;
                float vibRate = 4.5f + (float)rng.NextDouble() * 1.5f, vibPhase = (float)rng.NextDouble() * 6.28f;
                double ph = rng.NextDouble();
                for (int i = 0; i < n; i++)
                {
                    float t = i / (float)Rate;
                    float vib = 1f + 0.004f * Mathf.Sin(t * vibRate * 6.283f + vibPhase);
                    ph += f * det * vib / Rate;
                    float p = (float)(ph - Math.Floor(ph));
                    // A soft sawtooth: plenty of harmonics for the vowel filters to shape.
                    float saw = 2f * p - 1f;
                    float env = Mathf.Clamp01(t / 1.4f) * Mathf.Clamp01((len - t) / 1.6f);
                    s[i] += saw * env * 0.05f / (1f + f / 600f);
                }
            }
        // "Ahh": two formant bands (~750 Hz, ~1150 Hz) over a low-passed body.
        var body = (float[])s.Clone(); LowPass(body, 1400f);
        var f1 = BandPass(s, 750f, 3.5f); var f2 = BandPass(s, 1150f, 4f);
        for (int i = 0; i < n; i++) s[i] = body[i] * 0.6f + f1[i] * 1.2f + f2[i] * 0.8f;
        // Glassy bells drifting through it.
        for (int k = 0; k < 9; k++)
        {
            float at = 0.6f + k * 0.55f + (float)rng.NextDouble() * 0.2f;
            float f = notes[3 + rng.Next(4)] * 4f;
            Bell(s, at, f, 0.07f, 1.8f);
        }
        var wet = Reverb(s, room: 0.92f, damp: 0.3f, preDelay: 0.03f);
        for (int i = 0; i < n; i++) s[i] = s[i] * 0.7f + wet[i] * 0.7f;
        Write("holy_choir", s, 0.8f);
        return "holy_choir";
    }

    // ---------------- Rise ----------------
    static string Rise()
    {
        float len = 2.6f;
        int n = (int)(len * Rate);
        var s = new float[n];
        var rng = new System.Random(9);
        // A shimmering sweep upward: a cloud of sine partials gliding up an octave and a half.
        for (int k = 0; k < 14; k++)
        {
            float f0 = 300f + (float)rng.NextDouble() * 500f;
            double ph = rng.NextDouble();
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate, u = Mathf.Clamp01(t / 1.1f);
                ph += f0 * Mathf.Pow(2.8f, u) / Rate;
                float env = Mathf.Sin(Mathf.Clamp01(t / 1.2f) * Mathf.PI) * 0.035f;
                s[i] += Mathf.Sin((float)(ph * 6.2831853)) * env;
            }
        }
        // ...landing on a bright chime chord.
        foreach (float f in new[] { Note(12), Note(16), Note(19), Note(24) }) Bell(s, 1.05f, f, 0.12f, 1.4f);
        var wet = Reverb(s, room: 0.85f, damp: 0.3f, preDelay: 0.02f);
        for (int i = 0; i < n; i++) s[i] = s[i] * 0.8f + wet[i] * 0.5f;
        Write("holy_rise", s, 0.85f);
        return "holy_rise";
    }

    // ---------------- DSP ----------------
    static float Note(int semisFromA4) => 440f * Mathf.Pow(2f, semisFromA4 / 12f);

    static void Bell(float[] s, float at, float f, float amp, float decay)
    {
        int start = (int)(at * Rate);
        float[] ratios = { 1f, 2.76f, 5.4f }, gains = { 1f, 0.4f, 0.15f };
        for (int i = start; i < s.Length; i++)
        {
            float t = (i - start) / (float)Rate;
            float e = Mathf.Exp(-t * 3f / decay) * Mathf.Clamp01(t / 0.004f);
            if (e < 0.0005f) break;
            float v = 0f;
            for (int h = 0; h < 3; h++) v += Mathf.Sin(t * f * ratios[h] * 6.2831853f) * gains[h];
            s[i] += v * e * amp;
        }
    }

    static float[] Resample(float[] src, float rate)
    {
        int n = (int)(src.Length / rate);
        var o = new float[n];
        for (int i = 0; i < n; i++)
        {
            float x = i * rate; int j = (int)x; float fr = x - j;
            float a = j < src.Length ? src[j] : 0f, b = j + 1 < src.Length ? src[j + 1] : 0f;
            o[i] = a + (b - a) * fr;
        }
        return o;
    }

    static void LowPass(float[] s, float cutoff)
    {
        float rc = 1f / (cutoff * 6.2831853f), dt = 1f / Rate, k = dt / (rc + dt);
        float y = 0f;
        for (int pass = 0; pass < 2; pass++)
            for (int i = 0; i < s.Length; i++) { y += k * (s[i] - y); s[i] = y; }
    }

    // RBJ band-pass (constant peak gain).
    static float[] BandPass(float[] s, float f, float q)
    {
        float w = 6.2831853f * f / Rate, alpha = Mathf.Sin(w) / (2f * q), cos = Mathf.Cos(w);
        float b0 = alpha, b2 = -alpha, a0 = 1f + alpha, a1 = -2f * cos, a2 = 1f - alpha;
        var o = new float[s.Length];
        float x1 = 0, x2 = 0, y1 = 0, y2 = 0;
        for (int i = 0; i < s.Length; i++)
        {
            float x = s[i];
            float y = (b0 * x + b2 * x2 - a1 * y1 - a2 * y2) / a0;
            x2 = x1; x1 = x; y2 = y1; y1 = y;
            o[i] = y;
        }
        return o;
    }

    // Freeverb-style: 8 damped combs in parallel into 4 all-passes.
    static float[] Reverb(float[] s, float room, float damp, float preDelay)
    {
        int[] combs = { 1557, 1617, 1491, 1422, 1277, 1356, 1188, 1116 };
        int[] aps = { 225, 556, 441, 341 };
        float scale = Rate / 44100f * 1.35f;   // a bigger hall than the stock tunings
        int pd = (int)(preDelay * Rate);
        var input = new float[s.Length];
        for (int i = pd; i < s.Length; i++) input[i] = s[i - pd] * 0.015f;
        var o = new float[s.Length];
        foreach (int c in combs)
        {
            int len = (int)(c * scale); var buf = new float[len]; int idx = 0; float store = 0f;
            for (int i = 0; i < s.Length; i++)
            {
                float y = buf[idx];
                store = y * (1f - damp) + store * damp;
                buf[idx] = input[i] + store * room;
                if (++idx >= len) idx = 0;
                o[i] += y;
            }
        }
        foreach (int a in aps)
        {
            int len = (int)(a * scale); var buf = new float[len]; int idx = 0;
            for (int i = 0; i < s.Length; i++)
            {
                float b = buf[idx];
                float y = -o[i] + b;
                buf[idx] = o[i] + b * 0.5f;
                if (++idx >= len) idx = 0;
                o[i] = y;
            }
        }
        return o;
    }

    static float[] Trim(float[] s)
    {
        int end = s.Length - 1;
        while (end > 0 && Mathf.Abs(s[end]) < 0.0004f) end--;
        var o = new float[Mathf.Min(s.Length, end + Rate / 10)];
        Array.Copy(s, o, o.Length);
        return o;
    }

    // ---------------- WAV I/O ----------------
    static float[] ReadWav(string path)
    {
        var bytes = File.ReadAllBytes(path);
        int pos = 12, channels = 1, bits = 16, dataStart = -1, dataLen = 0;
        while (pos + 8 <= bytes.Length)
        {
            string id = System.Text.Encoding.ASCII.GetString(bytes, pos, 4);
            int size = BitConverter.ToInt32(bytes, pos + 4);
            if (id == "fmt ") { channels = BitConverter.ToInt16(bytes, pos + 10); bits = BitConverter.ToInt16(bytes, pos + 22); }
            else if (id == "data") { dataStart = pos + 8; dataLen = Mathf.Min(size, bytes.Length - dataStart); break; }
            pos += 8 + size + (size & 1);
        }
        if (dataStart < 0 || bits != 16) throw new Exception($"{path}: expected 16-bit PCM WAV");
        int frames = dataLen / (2 * channels);
        var o = new float[frames];
        for (int i = 0; i < frames; i++) o[i] = BitConverter.ToInt16(bytes, dataStart + i * 2 * channels) / 32768f;
        return o;
    }

    static void Write(string name, float[] s, float peak)
    {
        float max = 1e-6f;
        foreach (float v in s) max = Mathf.Max(max, Mathf.Abs(v));
        float g = peak / max;
        int fade = Mathf.Min(s.Length, Rate / 50);
        for (int i = 0; i < fade; i++) s[s.Length - 1 - i] *= i / (float)fade;
        string path = $"{Dir}/{name}.wav";
        using (var w = new BinaryWriter(File.Create(path)))
        {
            int data = s.Length * 2;
            w.Write(System.Text.Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + data);
            w.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt ")); w.Write(16); w.Write((short)1); w.Write((short)1);
            w.Write(Rate); w.Write(Rate * 2); w.Write((short)2); w.Write((short)16);
            w.Write(System.Text.Encoding.ASCII.GetBytes("data")); w.Write(data);
            foreach (float v in s) w.Write((short)Mathf.Clamp(Mathf.RoundToInt(v * g * 32767f), -32768, 32767));
        }
        AssetDatabase.ImportAsset(path);
    }
}

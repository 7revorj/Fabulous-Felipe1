using System;
using System.IO;
using Ghastly;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// The finishes (K.O. on victory, GAME OVER on death): synthesises their sounds into Assets/Resources/Sfx and puts a
// FinishSequence in the Brawler scene.
//   ko_hit    the killing blow under the freeze-frame: a crunchy, clipped impact with a sub drop
//   ko_slam   each big letter landing: a deep boom with a metallic clang and a long tail
//   gameover_sting  after GAME OVER lands: a descending minor chiptune fanfare over a low drone, ending in a bell
// Re-runnable: FinishSetup.All()
public static class FinishSetup
{
    const int SR = 44100;
    const string Dir = "Assets/Resources/Sfx";
    const string Scene = "Assets/Scenes/Brawler.unity";
    const string UnlitGuid = "9dfc825aed78fcd4ba02077103263b40";
    static System.Random rng = new(1984);

    static float Noise() => (float)rng.NextDouble() * 2f - 1f;
    static float Frac(float x) => x - Mathf.Floor(x);
    static float Sq(float p, float duty = 0.5f) => Frac(p) < duty ? 1f : -1f;
    static float Tri(float p) { float f = Frac(p); return f < 0.5f ? 4f * f - 1f : 3f - 4f * f; }
    static float Sine(float p) => Mathf.Sin(p * Mathf.PI * 2f);
    static float ExpSweep(float a, float b, float u) => a * Mathf.Pow(b / a, Mathf.Clamp01(u));
    static float Note(int semisFromA4) => 440f * Mathf.Pow(2f, semisFromA4 / 12f);

    static void Osc(float[] s, Func<float, float> wave, Func<float, float> freq, Func<float, float> amp, float start = 0f, float len = -1f)
    {
        int a = (int)(start * SR), b = len < 0 ? s.Length : Mathf.Min(s.Length, a + (int)(len * SR));
        float ph = 0f;
        for (int i = a; i < b; i++) { float t = (i - a) / (float)SR; ph += freq(t) / SR; s[i] += wave(ph) * amp(t); }
    }

    static void LpNoise(float[] s, Func<float, float> cutoff, Func<float, float> amp, float start = 0f, float len = -1f)
    {
        int a = (int)(start * SR), b = len < 0 ? s.Length : Mathf.Min(s.Length, a + (int)(len * SR));
        float y = 0f;
        for (int i = a; i < b; i++)
        {
            float t = (i - a) / (float)SR;
            float k = 1f - Mathf.Exp(-2f * Mathf.PI * Mathf.Min(cutoff(t), SR * 0.45f) / SR);
            y += (Noise() - y) * k;
            s[i] += y * amp(t) * 1.6f;
        }
    }

    // Cheap reverb: a few feedback combs into an all-pass, mixed in.
    static float[] Reverb(float[] x, float mix, float decay = 0.82f)
    {
        int[] combs = { 1557, 1617, 1491, 1422 };
        var y = new float[x.Length];
        foreach (int d in combs)
        {
            var buf = new float[d]; int k = 0;
            for (int i = 0; i < x.Length; i++) { float o = buf[k]; buf[k] = x[i] + o * decay; k = (k + 1) % d; y[i] += o * 0.25f; }
        }
        var ap = new float[556]; int j = 0;
        for (int i = 0; i < y.Length; i++) { float o = ap[j]; float v = y[i] + o * 0.5f; ap[j] = v; j = (j + 1) % ap.Length; y[i] = o - v * 0.5f; }
        for (int i = 0; i < x.Length; i++) y[i] = x[i] * (1f - mix) + y[i] * mix;
        return y;
    }

    static void Drive(float[] s, float g) { for (int i = 0; i < s.Length; i++) s[i] = (float)Math.Tanh(s[i] * g); }
    static void Crush(float[] s, int levels) { for (int i = 0; i < s.Length; i++) s[i] = Mathf.Round(s[i] * levels) / levels; }

    static float[] Hit()
    {
        var s = new float[(int)(SR * 1.1f)];
        Osc(s, Sine, t => ExpSweep(160f, 38f, t / 0.35f), t => 1.1f * Mathf.Exp(-t / 0.28f));            // sub drop
        Osc(s, p => Sq(p), t => ExpSweep(240f, 45f, t / 0.25f), t => 0.45f * Mathf.Exp(-t / 0.1f));      // body
        LpNoise(s, t => ExpSweep(9000f, 400f, t / 0.3f), t => 0.9f * Mathf.Exp(-t / 0.07f));              // crack
        LpNoise(s, t => 1800f, t => 0.35f * Mathf.Exp(-t / 0.25f), 0.02f);                                // crunch
        Drive(s, 2.4f);
        return Reverb(s, 0.28f, 0.8f);
    }

    static float[] Slam()
    {
        var s = new float[(int)(SR * 1.6f)];
        Osc(s, Tri, t => ExpSweep(110f, 30f, t / 0.6f), t => 1f * Mathf.Exp(-t / 0.4f));
        Osc(s, p => Sq(p), t => ExpSweep(85f, 28f, t / 0.5f), t => 0.4f * Mathf.Exp(-t / 0.2f));
        LpNoise(s, t => ExpSweep(5000f, 150f, t / 0.5f), t => 0.8f * Mathf.Exp(-t / 0.12f));
        // metallic clang: inharmonic partials
        float[] parts = { 1f, 2.76f, 5.4f, 8.93f };
        for (int k = 0; k < parts.Length; k++)
        {
            float f = 310f * parts[k], a = 0.22f / (1f + k * 0.6f), d = 0.5f / (1f + k * 0.5f);
            Osc(s, Sine, t => f, t => a * Mathf.Exp(-t / d) * Mathf.Clamp01(t * 600f));
        }
        Drive(s, 1.8f);
        return Reverb(s, 0.35f, 0.84f);
    }

    static float[] Sting()
    {
        var s = new float[(int)(SR * 3.2f)];
        // low drone (A1 + E2) swelling under everything
        Osc(s, Tri, t => Note(-36), t => 0.35f * Mathf.Clamp01(t * 3f) * Mathf.Exp(-t / 1.6f));
        Osc(s, p => Sq(p, 0.25f), t => Note(-29), t => 0.12f * Mathf.Clamp01(t * 3f) * Mathf.Exp(-t / 1.4f));
        // descending A-minor fanfare, then a final low held chord
        (int n, float at, float len)[] mel = { (3, 0f, 0.16f), (0, 0.16f, 0.16f), (-4, 0.32f, 0.16f), (-5, 0.48f, 0.16f), (-9, 0.66f, 1.4f) };
        foreach (var (n, at, len) in mel)
        {
            float f = Note(n);
            Osc(s, p => Sq(p, 0.5f), t => f * (1f + 0.012f * Mathf.Sin(t * 34f) * Mathf.Clamp01(t * 3f)),
                t => 0.38f * Mathf.Exp(-t / (len > 1f ? 0.9f : 0.3f)) * Mathf.Clamp01(t * 500f) * Mathf.Clamp01((len - t) * 60f), at, len);
            Osc(s, p => Sq(p, 0.125f), t => f * 0.5f * 1.003f, t => 0.18f * Mathf.Exp(-t / 0.5f) * Mathf.Clamp01((len - t) * 60f), at, len);
        }
        foreach (int n in new[] { -21, -18, -14 })   // A3 C4 E4 under the last note
        {
            float f = Note(n);
            Osc(s, p => Sq(p, 0.5f), t => f, t => 0.13f * Mathf.Exp(-t / 0.9f) * Mathf.Clamp01((1.4f - t) * 30f), 0.66f, 1.4f);
        }
        // bell on the last note
        float[] parts = { 0.5f, 1f, 1.19f, 1.5f, 2f, 2.74f };
        for (int k = 0; k < parts.Length; k++)
        {
            float f = 110f * parts[k], a = 0.3f / (1f + k * 0.4f), d = 1.4f / (1f + k * 0.4f);
            Osc(s, Sine, t => f, t => a * Mathf.Exp(-t / d) * Mathf.Clamp01(t * 300f), 0.66f);
        }
        Crush(s, 48);
        return Reverb(s, 0.3f, 0.86f);
    }

    static void Save(string name, float[] x, float peak)
    {
        float max = 1e-4f; foreach (var v in x) max = Mathf.Max(max, Mathf.Abs(v));
        float g = peak / max;
        int fade = Mathf.Min(x.Length, SR / 50);
        for (int i = 0; i < fade; i++) x[x.Length - 1 - i] *= i / (float)fade;
        using var ms = new MemoryStream(); using var w = new BinaryWriter(ms);
        int bytes = x.Length * 2;
        w.Write("RIFF".ToCharArray()); w.Write(36 + bytes); w.Write("WAVE".ToCharArray());
        w.Write("fmt ".ToCharArray()); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(SR); w.Write(SR * 2); w.Write((short)2); w.Write((short)16);
        w.Write("data".ToCharArray()); w.Write(bytes);
        foreach (var v in x) w.Write((short)Mathf.Clamp(v * g * 32767f, -32768f, 32767f));
        File.WriteAllBytes($"{Dir}/{name}.wav", ms.ToArray());
    }

    public static string Audio()
    {
        rng = new System.Random(1984);
        Save("ko_hit", Hit(), 0.95f);
        Save("ko_slam", Slam(), 0.9f);
        Save("gameover_sting", Sting(), 0.75f);
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        foreach (var n in new[] { "ko_hit", "ko_slam", "gameover_sting" })
        {
            var imp = (AudioImporter)AssetImporter.GetAtPath($"{Dir}/{n}.wav");
            var st = imp.defaultSampleSettings; st.loadType = AudioClipLoadType.DecompressOnLoad;
            imp.defaultSampleSettings = st; imp.forceToMono = true; imp.SaveAndReimport();
        }
        return "audio: ko_hit ko_slam gameover_sting";
    }

    public static string SceneObject()
    {
        var scene = EditorSceneManager.OpenScene(Scene, OpenSceneMode.Single);
        var ko = UnityEngine.Object.FindAnyObjectByType<FinishSequence>();
        if (!ko) ko = new GameObject("Finish").AddComponent<FinishSequence>();
        var so = new SerializedObject(ko);
        so.FindProperty("unlit").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(UnlitGuid));
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        return "scene: Finish object ready (unlit=" + (so.FindProperty("unlit").objectReferenceValue ? "ok" : "MISSING") + ")";
    }

    public static string All() => Audio() + " | " + SceneObject();
}

using System.Collections.Generic;
using UnityEngine;

namespace Ghastly
{
    /// <summary>
    /// Fire-and-forget sound effects. Clips live in Resources/Sfx (made by AgentScripts/SfxBuilder.cs).
    /// Sfx.Play("hit") picks a free voice from a small pool, with a little random pitch so repeats don't drone,
    /// and skips a sound already started this instant so a crowd of hits doesn't stack into one loud blast.
    /// </summary>
    public static class Sfx
    {
        const int Voices = 16;
        static AudioSource[] pool;
        static int next;
        static readonly Dictionary<string, AudioClip> clips = new();
        static readonly Dictionary<string, float> lastPlayed = new();
        public static float Volume = 0.8f;

        // The editor can keep statics between Play sessions; start each one clean.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { pool = null; next = 0; clips.Clear(); lastPlayed.Clear(); }

        static void Init()
        {
            if (pool != null && pool[0]) return;
            var go = new GameObject("Sfx");
            Object.DontDestroyOnLoad(go);
            pool = new AudioSource[Voices];
            for (int i = 0; i < Voices; i++)
            {
                pool[i] = go.AddComponent<AudioSource>();
                pool[i].playOnAwake = false;
                pool[i].spatialBlend = 0f;
            }
        }

        /// <summary>Whether Resources/Sfx has a clip by this name (for optional sounds, e.g. a voice line).</summary>
        public static bool Has(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            if (!clips.TryGetValue(name, out var clip)) clips[name] = clip = Resources.Load<AudioClip>("Sfx/" + name);
            return clip;
        }

        public static void Play(string name, float volume = 1f, float pitch = 1f, float pitchJitter = 0.04f, float delay = 0f)
        {
            if (string.IsNullOrEmpty(name)) return;
            if (lastPlayed.TryGetValue(name, out float t) && Time.unscaledTime - t is >= 0f and < 0.035f) return;
            if (!clips.TryGetValue(name, out var clip)) clips[name] = clip = Resources.Load<AudioClip>("Sfx/" + name);
            if (!clip) return;
            Init();
            lastPlayed[name] = Time.unscaledTime;

            // Prefer an idle voice; otherwise steal the oldest.
            AudioSource src = null;
            for (int i = 0; i < Voices && src == null; i++)
            {
                var s = pool[(next + i) % Voices];
                if (!s.isPlaying) src = s;
            }
            if (src == null) src = pool[next];
            next = (next + 1) % Voices;

            src.clip = clip;
            src.volume = volume * Volume;
            src.pitch = pitch * (1f + Random.Range(-pitchJitter, pitchJitter));
            if (delay > 0f) src.PlayDelayed(delay); else src.Play();
        }

        public static void StopAll()
        {
            if (pool == null) return;
            foreach (var s in pool) if (s) s.Stop();
        }
    }
}

using UnityEngine;

namespace Ghastly
{
    /// <summary>
    /// Looping backing tracks from Resources/Music (made by AgentScripts/MusicBuilder.cs), crossfaded on two
    /// sources that survive scene loads. Music.Play of the track already playing does nothing, so the main theme
    /// carries on from the title screen into the game without restarting.
    /// </summary>
    public class Music : MonoBehaviour
    {
        public static float Volume = 0.55f;
        static Music instance;
        AudioSource[] src = new AudioSource[2];
        int cur;
        string playing;
        float[] target = new float[2], speed = new float[2];

        /// <summary>Seconds into the currently playing track (0 when none), so visuals can lock to the beat.</summary>
        public static float PlaybackTime
        {
            get
            {
                if (!instance || instance.playing == null) return 0f;
                var s = instance.src[instance.cur];
                return s.isPlaying && s.clip ? (float)s.timeSamples / s.clip.frequency : 0f;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => instance = null;

        static Music Get()
        {
            if (instance) return instance;
            var go = new GameObject("Music");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<Music>();
            for (int i = 0; i < 2; i++)
            {
                var s = instance.src[i] = go.AddComponent<AudioSource>();
                s.loop = true; s.playOnAwake = false; s.volume = 0f; s.spatialBlend = 0f;
            }
            return instance;
        }

        /// <summary>Crossfade to a track (fade in seconds; 0 = cut straight in). With keepTime the new track picks up
        /// where the current one is, for alternate mixes of the same loop (e.g. the club heard through a wall, then in the room).</summary>
        public static void Play(string name, float fade = 1f, bool keepTime = false)
        {
            var m = Get();
            if (m.playing == name && m.src[m.cur].isPlaying && m.target[m.cur] > 0f) return;
            var clip = Resources.Load<AudioClip>("Music/" + name);
            if (!clip) return;
            var old = m.src[m.cur];
            float at = keepTime && old.isPlaying && old.clip ? old.time % clip.length : 0f;
            m.Fade(m.cur, 0f, fade);
            m.cur ^= 1;
            var s = m.src[m.cur];
            s.clip = clip; s.time = at; s.Play();
            s.volume = fade <= 0f ? Volume : 0f;
            m.Fade(m.cur, Volume, fade);
            m.playing = name;
        }

        /// <summary>Fade the music out.</summary>
        public static void Stop(float fade = 1f)
        {
            if (!instance) return;
            instance.Fade(0, 0f, fade); instance.Fade(1, 0f, fade);
            instance.playing = null;
        }

        void Fade(int i, float to, float time)
        {
            target[i] = to;
            speed[i] = time <= 0f ? float.MaxValue : Mathf.Max(0.01f, Mathf.Abs(to - src[i].volume) / time);
            if (time <= 0f) { src[i].volume = to; if (to <= 0f) src[i].Stop(); }
        }

        void Update()
        {
            for (int i = 0; i < 2; i++)
            {
                var s = src[i];
                if (!s.isPlaying) continue;
                s.volume = Mathf.MoveTowards(s.volume, target[i], speed[i] * Time.unscaledDeltaTime);
                if (s.volume <= 0f && target[i] <= 0f) s.Stop();
            }
        }
    }
}

using UnityEngine;

namespace Ghastly
{
    /// <summary>
    /// Looping backing tracks from Resources/Music (made by AgentScripts/MusicBuilder.cs), crossfaded on two
    /// sources that survive scene loads. Music.Play of the track already playing does nothing, so the main theme
    /// carries on from the title screen into the game without restarting.
    /// An overlay (Music.Overlay, e.g. the Disco Fever song) plays over the top on a third source: the level music
    /// dips almost to silence but keeps running underneath, so it carries on in time (and beat-synced visuals stay
    /// locked) when the overlay ends.
    /// </summary>
    public class Music : MonoBehaviour
    {
        public static float Volume = 0.55f;
        /// <summary>The player's music volume option (0..1), applied on top of the mix.</summary>
        public static float UserVolume = 1f;
        // How far the level music dips under an overlay. Kept above zero: Dancer only follows a club track it can hear.
        const float DuckFloor = 0.06f;
        static Music instance;
        AudioSource[] src = new AudioSource[2];
        AudioSource over;
        int cur;
        string playing, overName;
        float[] level = new float[2], target = new float[2], speed = new float[2];
        float overMix, overTarget, overSpeed;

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
            for (int i = 0; i < 3; i++)   // made together, so anything caching GetComponents<AudioSource>() sees all three
            {
                var s = go.AddComponent<AudioSource>();
                s.loop = true; s.playOnAwake = false; s.volume = 0f; s.spatialBlend = 0f;
                s.ignoreListenerPause = true;   // keeps playing under the pause menu, so the music volume option can be heard
                if (i < 2) instance.src[i] = s; else instance.over = s;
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
            m.level[m.cur] = fade <= 0f ? Volume : 0f;
            m.Fade(m.cur, Volume, fade);
            m.playing = name;
            m.Apply();
        }

        /// <summary>Fade the music out.</summary>
        public static void Stop(float fade = 1f)
        {
            if (!instance) return;
            instance.Fade(0, 0f, fade); instance.Fade(1, 0f, fade);
            instance.playing = null;
        }

        /// <summary>Play a track over the level music, which dips underneath until EndOverlay. Calling it again for
        /// the overlay already playing keeps it going (and brings it back if it was fading out).</summary>
        public static void Overlay(string name, float fade = 0.3f)
        {
            var m = Get();
            if (m.overName != name || !m.over.isPlaying)
            {
                var clip = Resources.Load<AudioClip>("Music/" + name);
                if (!clip) return;
                m.over.clip = clip; m.over.time = 0f; m.over.Play();
                m.overName = name;
            }
            m.FadeOverlay(1f, fade);
        }

        /// <summary>Fade the overlay out and bring the level music back up.</summary>
        public static void EndOverlay(float fade = 1f)
        {
            if (!instance || instance.overName == null) return;
            instance.FadeOverlay(0f, fade);
        }

        void Fade(int i, float to, float time)
        {
            target[i] = to;
            speed[i] = time <= 0f ? float.MaxValue : Mathf.Max(0.01f, Mathf.Abs(to - level[i]) / time);
            if (time <= 0f) { level[i] = to; if (to <= 0f) src[i].Stop(); Apply(); }
        }

        void FadeOverlay(float to, float time)
        {
            overTarget = to;
            overSpeed = time <= 0f ? float.MaxValue : 1f / time;
            if (time <= 0f) overMix = to;
            Apply();
        }

        void Apply()
        {
            float duck = Mathf.Lerp(1f, DuckFloor, overMix);
            for (int i = 0; i < 2; i++) src[i].volume = level[i] * duck * UserVolume;
            over.volume = Volume * overMix * UserVolume;
            if (overMix <= 0f && overTarget <= 0f && overName != null) { over.Stop(); overName = null; }
        }

        void Update()
        {
            for (int i = 0; i < 2; i++)
            {
                if (!src[i].isPlaying) continue;
                level[i] = Mathf.MoveTowards(level[i], target[i], speed[i] * Time.unscaledDeltaTime);
                if (level[i] <= 0f && target[i] <= 0f) src[i].Stop();
            }
            overMix = Mathf.MoveTowards(overMix, overTarget, overSpeed * Time.unscaledDeltaTime);
            Apply();
        }
    }
}

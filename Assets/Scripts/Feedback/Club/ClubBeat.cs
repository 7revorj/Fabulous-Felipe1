using System;
using UnityEngine;

namespace Ghastly
{
    /// <summary>
    /// The Basement's beat clock: 124 BPM, 4/4. While the track "music_club" is the one Music is playing, the clock
    /// follows Music.PlaybackTime (beat 1 = sample 0, the loop is 32 bars); otherwise it free-runs on real time.
    /// Beat only ever counts up, across loops and across switches between the two clocks.
    /// </summary>
    public static class ClubBeat
    {
        public const float BPM = 124f;
        public const int BeatsPerBar = 4;
        public const int LoopBars = 32;
        public const string Track = "music_club";
        public const float SecondsPerBeat = 60f / BPM;

        /// <summary>Fires once per beat with the new Beat number (from Update, so at most a frame late).</summary>
        public static event Action<int> OnBeat
        {
            add { Ensure(); onBeat += value; }
            remove => onBeat -= value;
        }

        /// <summary>Beats since the clock started (counts up forever).</summary>
        public static int Beat { get { Tick(); return beat; } }
        /// <summary>0..1 through the current beat.</summary>
        public static float Phase { get { Tick(); return phase; } }
        /// <summary>0..1 through the current bar.</summary>
        public static float BarPhase { get { Tick(); return ((beat % BeatsPerBar + BeatsPerBar) % BeatsPerBar + phase) / BeatsPerBar; } }
        /// <summary>Bars since the clock started.</summary>
        public static int Bar => Mathf.FloorToInt(Beat / (float)BeatsPerBar);
        /// <summary>0..3, which beat of the bar this is.</summary>
        public static int BeatInBar => ((Beat % BeatsPerBar) + BeatsPerBar) % BeatsPerBar;
        /// <summary>True while locked to music_club rather than free-running.</summary>
        public static bool Synced { get { Tick(); return synced; } }

        static event Action<int> onBeat;
        static int beat, frame = -1, firedBeat = int.MinValue;
        static float phase;
        static bool synced;
        static double offset;          // added to the active clock's beat count so Beat stays continuous
        static double lastSrcBeats;    // last raw beat count of the active clock
        static int loops;              // music loops seen while synced
        static float lastTrackTime;
        static Music music;
        static AudioSource[] sources;
        static Runner runner;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            onBeat = null; beat = 0; phase = 0f; frame = -1; firedBeat = int.MinValue; synced = false;
            offset = 0; lastSrcBeats = 0; loops = 0; lastTrackTime = 0f; music = null; sources = null; runner = null;
        }

        static void Ensure()
        {
            if (runner || !Application.isPlaying) return;
            var go = new GameObject("ClubBeat") { hideFlags = HideFlags.HideInHierarchy };
            UnityEngine.Object.DontDestroyOnLoad(go);
            runner = go.AddComponent<Runner>();
        }

        /// <summary>Raw seconds into music_club if it is the track Music is playing, else -1.</summary>
        static float ClubTrackTime()
        {
            if (!music) { music = UnityEngine.Object.FindAnyObjectByType<Music>(); sources = null; }
            if (!music) return -1f;
            sources ??= music.GetComponents<AudioSource>();
            float now = Music.PlaybackTime;
            foreach (var s in sources)
            {
                if (!s || !s.isPlaying || !s.clip || s.clip.name != Track) continue;
                // Music's current source is the one PlaybackTime reports (same computation; the audio thread may
                // advance a few samples between the two reads, hence the tolerance).
                if (Mathf.Abs((float)s.timeSamples / s.clip.frequency - now) < 0.05f) return now;
            }
            return -1f;
        }

        static void Tick()
        {
            if (frame == Time.frameCount) return;
            frame = Time.frameCount;

            float t = ClubTrackTime();
            bool nowSynced = t >= 0f;
            double src;
            if (nowSynced)
            {
                if (!synced) { loops = 0; lastTrackTime = t; }
                if (t < lastTrackTime - 1f) loops++;   // the track looped
                lastTrackTime = t;
                // Inside one loop the beat must come from the track's own position, so a loop can't drift.
                src = loops * (double)(LoopBars * BeatsPerBar) + Math.Min(t / SecondsPerBeat, LoopBars * BeatsPerBar - 1e-4);
            }
            else src = Time.realtimeSinceStartupAsDouble / SecondsPerBeat;

            if (nowSynced != synced)
            {
                // Switching clocks: land the next downbeat of the new clock on the beat after the current one.
                double next = Math.Floor(offset + lastSrcBeats) + 1;
                offset = next - Math.Ceiling(src);
                if (nowSynced) offset = Math.Ceiling(offset / BeatsPerBar) * BeatsPerBar; // keep bars aligned to the track
                synced = nowSynced;
            }
            lastSrcBeats = src;
            double b = offset + src;
            int nb = (int)Math.Floor(b);
            beat = Math.Max(nb, beat);   // never runs backwards
            phase = nb < beat ? 0f : (float)(b - nb);
        }

        static void Fire()
        {
            int b = Beat;
            if (firedBeat == int.MinValue) { firedBeat = b; return; }
            // Catch up at most a couple of beats (after a hitch); never flood listeners.
            if (b - firedBeat > 2) firedBeat = b - 1;
            while (firedBeat < b) { firedBeat++; onBeat?.Invoke(firedBeat); }
        }

        class Runner : MonoBehaviour
        {
            void Update() => Fire();
        }
    }
}

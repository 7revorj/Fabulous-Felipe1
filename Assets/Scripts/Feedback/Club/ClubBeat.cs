using System;
using UnityEngine;

namespace Ghastly
{
    /// <summary>
    /// The Basement's beat clock, 4/4. While Music is playing one of the club's tracks (Tracks: the club loop at 124 BPM,
    /// DJ Blackout's fight loop at 124 and his frenzy loop at 140) the clock follows Music.PlaybackTime at that track's
    /// tempo (beat 1 = sample 0); otherwise it free-runs on real time at the last tempo it had. Beat only ever counts up,
    /// across loops and across switches between clocks, and a switch lands bars on bars.
    /// </summary>
    public static class ClubBeat
    {
        public const int BeatsPerBar = 4;

        /// <summary>The tracks the clock locks to: Resources/Music name, tempo, loop length in bars.</summary>
        static readonly (string name, float bpm, int bars)[] Tracks =
        {
            ("music_club", 124f, 32),
            ("music_djboss", 124f, 16),
            ("music_djboss_fast", 140f, 16),
        };
        const float StartBPM = 124f;

        /// <summary>Fires once per beat with the new Beat number (from Update, so at most a frame late).</summary>
        public static event Action<int> OnBeat
        {
            add { Ensure(); onBeat += value; }
            remove => onBeat -= value;
        }

        /// <summary>Tempo right now: the locked track's, or the last one while free-running.</summary>
        public static float BPM { get { Tick(); return bpm; } }
        /// <summary>Length of a beat right now, in seconds.</summary>
        public static float SecondsPerBeat => 60f / BPM;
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
        /// <summary>True while locked to one of the club's tracks rather than free-running.</summary>
        public static bool Synced { get { Tick(); return track >= 0; } }
        /// <summary>The track the clock is locked to, or null while free-running.</summary>
        public static string Track { get { Tick(); return track >= 0 ? Tracks[track].name : null; } }

        static event Action<int> onBeat;
        static int beat, frame = -1, firedBeat = int.MinValue, track = -1;
        static float phase, bpm = StartBPM;
        static double offset;          // added to the active clock's beat count so Beat stays continuous
        static double lastSrcBeats;    // last raw beat count of the active clock
        static double freeBeats, freeLast = -1;   // the free-running clock, integrated so a tempo change can't jump it
        static int loops;              // loops of the locked track seen
        static float lastTrackTime;
        static Music music;
        static AudioSource[] sources;
        static Runner runner;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            onBeat = null; beat = 0; phase = 0f; frame = -1; firedBeat = int.MinValue; track = -1; bpm = StartBPM;
            offset = 0; lastSrcBeats = 0; freeBeats = 0; freeLast = -1; loops = 0; lastTrackTime = 0f;
            music = null; sources = null; runner = null;
        }

        static void Ensure()
        {
            if (runner || !Application.isPlaying) return;
            var go = new GameObject("ClubBeat") { hideFlags = HideFlags.HideInHierarchy };
            UnityEngine.Object.DontDestroyOnLoad(go);
            runner = go.AddComponent<Runner>();
        }

        /// <summary>Raw seconds into the club track Music is playing, and which one it is (-1 if none).</summary>
        static float ClubTrackTime(out int which)
        {
            which = -1;
            if (!music) { music = UnityEngine.Object.FindAnyObjectByType<Music>(); sources = null; }
            if (!music) return -1f;
            sources ??= music.GetComponents<AudioSource>();
            float now = Music.PlaybackTime;
            foreach (var s in sources)
            {
                if (!s || !s.isPlaying || !s.clip) continue;
                int k = Array.FindIndex(Tracks, t => t.name == s.clip.name);
                if (k < 0) continue;
                // Music's current source is the one PlaybackTime reports (same computation; the audio thread may
                // advance a few samples between the two reads, hence the tolerance). A track fading out doesn't match.
                if (Mathf.Abs((float)s.timeSamples / s.clip.frequency - now) < 0.05f) { which = k; return now; }
            }
            return -1f;
        }

        static void Tick()
        {
            if (frame == Time.frameCount) return;
            frame = Time.frameCount;

            float t = ClubTrackTime(out int now);
            double real = Time.realtimeSinceStartupAsDouble, src;
            if (freeLast < 0) freeLast = real;
            if (now >= 0)
            {
                var tr = Tracks[now];
                if (now != track) { loops = 0; lastTrackTime = t; }
                if (t < lastTrackTime - 1f) loops++;   // the track looped
                lastTrackTime = t;
                int loopBeats = tr.bars * BeatsPerBar;
                // Inside one loop the beat must come from the track's own position, so a loop can't drift.
                src = loops * (double)loopBeats + Math.Min(t / (60.0 / tr.bpm), loopBeats - 1e-4);
                bpm = tr.bpm;
                freeLast = real;
            }
            else
            {
                freeBeats += (real - freeLast) * bpm / 60.0;
                freeLast = real;
                src = freeBeats;
            }

            if (now != track)
            {
                // Switching clocks: the beat the new clock is in continues the beat we were in (no skip, no repeat).
                offset = Math.Floor(offset + lastSrcBeats) - Math.Floor(src);
                // Locked to a track, its beat 0 must be a downbeat: round up to the next bar line if need be.
                if (now >= 0) offset = Math.Ceiling(offset / BeatsPerBar) * BeatsPerBar;
                track = now;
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

using UnityEngine;

namespace Ghastly
{
    /// <summary>
    /// The club's tempo: 124 BPM, read off the club track while it plays (so the crowd and lights land on the kick),
    /// otherwise a free-running clock.
    /// </summary>
    public static class BasementTempo
    {
        public const float Bpm = 124f;
        static AudioSource[] sources;

        /// <summary>Beats since the track (or the clock) started; the fraction is the phase within the beat.</summary>
        public static float Beats
        {
            get
            {
                if (sources == null || sources.Length == 0 || !sources[0])
                {
                    var m = GameObject.Find("Music");
                    sources = m ? m.GetComponents<AudioSource>() : null;
                }
                if (sources != null)
                    foreach (var s in sources)
                        if (s && s.isPlaying && s.volume > 0.01f && s.clip && s.clip.name.StartsWith("music_club"))
                            return s.time * Bpm / 60f;
                return Time.time * Bpm / 60f;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => sources = null;
    }

    /// <summary>
    /// A silhouette in the crowd, dancing on the beat: two frames swapped on the kick, a bob, a little sway.
    /// Can be told to walk somewhere (CrowdWall shuffles dancers in and out) and keeps dancing on the way.
    /// </summary>
    public class Dancer : MonoBehaviour
    {
        [SerializeField] SpriteRenderer art;
        [SerializeField] Sprite[] frames;
        [Tooltip("Beat offset, so the crowd isn't all in lock-step.")]
        [SerializeField] float offset;
        [Tooltip("1 = a move every beat, 2 = every other beat.")]
        [SerializeField] int beatsPerMove = 1;
        [SerializeField] float bob = 0.06f;
        [Tooltip("Side-to-side sway (0 for something that stands stiff, like a suit of armour).")]
        [SerializeField] float sway = 0.03f;

        Vector3 artHome;
        Vector2 walkTo; bool walking; float walkSpeed;

        public bool Walking => walking;

        void Awake()
        {
            if (!art) art = GetComponentInChildren<SpriteRenderer>();
            artHome = art.transform.localPosition;
            if (offset == 0f) offset = Random.Range(0, 4) * 0.5f + Random.Range(-0.08f, 0.08f);
        }

        public void Setup(SpriteRenderer sr, Sprite[] f, float beatOffset, int every, float bobAmount = 0.06f, float swayAmount = 0.03f)
        {
            art = sr; frames = f; offset = beatOffset; beatsPerMove = Mathf.Max(1, every); bob = bobAmount; sway = swayAmount;
        }

        /// <summary>Walk (dancing) to a point; the root's position is the feet + FeetToRoot like any character.</summary>
        public void WalkTo(Vector2 rootPos, float speed) { walkTo = rootPos; walkSpeed = speed; walking = true; }

        void Update()
        {
            float b = (BasementTempo.Beats + offset) / beatsPerMove;
            int frame = Mathf.FloorToInt(b);
            float phase = b - frame;
            if (frames != null && frames.Length > 0) art.sprite = frames[((frame % frames.Length) + frames.Length) % frames.Length];
            // Drop on the beat, rise after it.
            float y = -bob * Mathf.Exp(-phase * 6f) + bob * 0.3f * Mathf.Sin(phase * Mathf.PI);
            float x = Mathf.Sin((BasementTempo.Beats + offset) * Mathf.PI * 0.5f) * sway;
            art.transform.localPosition = artHome + new Vector3(x, y, 0f);

            if (walking)
            {
                Vector2 p = transform.position;
                p = Vector2.MoveTowards(p, walkTo, walkSpeed * Time.deltaTime);
                if (Mathf.Abs(walkTo.x - p.x) > 0.02f) art.flipX = walkTo.x < p.x;
                transform.position = p;
                if ((p - walkTo).sqrMagnitude < 0.0001f) walking = false;
            }
        }
    }
}

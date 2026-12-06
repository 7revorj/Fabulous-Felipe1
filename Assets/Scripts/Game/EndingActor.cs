using System.Collections;
using UnityEngine;

namespace Ghastly
{
    /// <summary>
    /// A cutscene-only character (Trevor, Marina): plays idle / walk / wave / cheer frames from their SpriteCook pose
    /// sheets, faces left or right (the art faces right) and walks to points. No physics, no AI.
    /// Built by AgentScripts/EndingSetup.cs. Sits on a root with a SortingGroup + YSort, like every other character.
    /// </summary>
    public class EndingActor : MonoBehaviour
    {
        public enum Pose { Idle, Walk, Wave, Cheer }

        [SerializeField] SpriteRenderer body;
        [SerializeField] Sprite[] idle, walk, wave, cheer;
        [SerializeField] float idleFps = 2.5f, walkFps = 8f, waveFps = 5f, cheerFps = 5f;
        [SerializeField] float walkSpeed = 2.1f;
        [Tooltip("The head, for the dialogue box portrait: a square of the first idle frame (0..1 of its rect).")]
        [SerializeField] Rect portraitRegion = new(0.3f, 0.4f, 0.4f, 0.4f);

        public Pose Current { get; private set; } = Pose.Idle;
        public SpriteRenderer Body => body;
        float clock;

        public void Play(Pose p) { if (p != Current) { Current = p; clock = 0f; } }

        public void Face(float dx)
        {
            if (Mathf.Abs(dx) > 0.01f) body.flipX = dx < 0f;
        }

        /// <summary>The portrait shown in the dialogue box: this character's first idle frame, head only.</summary>
        public Sprite PortraitSprite => idle != null && idle.Length > 0 ? idle[0] : null;
        public Rect PortraitRegion => portraitRegion;

        public IEnumerator WalkTo(Vector2 target, float speedScale = 1f)
        {
            Play(Pose.Walk);
            while (true)
            {
                Vector2 p = transform.position, d = target - p;
                float step = walkSpeed * speedScale * Time.deltaTime;
                if (d.magnitude <= step) { transform.position = new Vector3(target.x, target.y, transform.position.z); break; }
                Face(d.x);
                transform.position += (Vector3)(d.normalized * step);
                yield return null;
            }
            Play(Pose.Idle);
        }

        void Update()
        {
            clock += Time.deltaTime;
            var (frames, fps) = Current switch
            {
                Pose.Walk => (walk, walkFps),
                Pose.Wave => (wave, waveFps),
                Pose.Cheer => (cheer, cheerFps),
                _ => (idle, idleFps),
            };
            if (frames == null || frames.Length == 0) frames = idle;
            if (frames == null || frames.Length == 0 || !body) return;
            body.sprite = frames[(int)(clock * fps) % frames.Length];
        }
    }
}

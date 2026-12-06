using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Ghastly
{
    /// <summary>
    /// The ending, after the gargoyle's K.O. on Rua 1033. Felipe celebrates; then the front door of the red and black
    /// building (there all along) opens from inside and Trevor and Marina step out:
    ///     TREVOR & MARINA: "Oi manu! A gente te procurando por toda parte!"
    ///     FELIPE:          "Wait, the front door was open the whole time?"
    /// and the three of them walk off down the street together to get some açaí. Fade to black, then the
    /// Ending scene (the açaí shop, then the credits). Run by WaveManager; built by AgentScripts/EndingSetup.cs.
    /// </summary>
    public class EndingCutscene : MonoBehaviour
    {
        [SerializeField] EndingDoor door;
        [SerializeField] EndingActor trevor, marina;
        [SerializeField] CameraFollow cameraFollow;
        [SerializeField] Sprite felipePortrait;
        [SerializeField] string nextScene = "Ending";

        [Header("Staging (world positions)")]
        [Tooltip("Where Felipe waits, looking up at the door.")]
        [SerializeField] Vector2 felipeMark = new(5.2f, -0.9f);
        [SerializeField] Vector2 marinaMark = new(6.75f, -0.55f);
        [SerializeField] Vector2 trevorMark = new(7.7f, -0.25f);
        [Tooltip("Off the right edge of the street: where they all walk off to.")]
        [SerializeField] Vector2 exitPoint = new(13.5f, -2.2f);
        [SerializeField] float celebrateFor = 2.6f;
        [SerializeField] float zoom = 3.4f;

        public bool Playing { get; private set; }
        DialogueBox box;

        static readonly Color FelipePink = new(1f, 0.45f, 0.8f), DuoTeal = new(0.45f, 0.95f, 0.85f);

        void Awake()
        {
            if (trevor) trevor.gameObject.SetActive(false);
            if (marina) marina.gameObject.SetActive(false);
        }

        public IEnumerator Play(Health player)
        {
            Playing = true;
            box = gameObject.AddComponent<DialogueBox>();
            var pc = player.GetComponent<PlayerController>();
            var pm = player.GetComponent<TopDownMover>();
            var pa = player.GetComponent<MeleeAttacker>();
            yield return new WaitForSeconds(celebrateFor);   // the victory pose and jingle
            if (pc) pc.enabled = false;
            if (pa) pa.Cancel();
            pm.ClearAim(); pm.Stop();
            // Nothing should hurt him now; and the walk-off leaves the arena, so let him through its walls.
            foreach (var c in player.GetComponentsInChildren<Collider2D>()) c.enabled = false;
            foreach (var bar in player.GetComponentsInChildren<WorldHealthBar>(true))   // no HUD in the ending: renderers off,
                foreach (var r in bar.GetComponentsInChildren<Renderer>(true)) r.enabled = false;   // since Refresh re-activates the bar

            Camera cam = cameraFollow ? cameraFollow.GetComponent<Camera>() : Camera.main;
            float baseSize = cam.orthographicSize;
            float baseSmooth = cameraFollow ? cameraFollow.SmoothTime : 0.15f;
            var focus = new GameObject("[EndingFocus]").transform;
            focus.position = player.transform.position;
            if (cameraFollow) { cameraFollow.SmoothTime = 0.7f; cameraFollow.SetTarget(focus); }

            // 1. Letterbox in; Felipe walks over to the building, the camera settles between him and the door.
            Vector2 doorAt = door.Threshold;
            StartCoroutine(Tween(1.2f, u =>
            {
                box.Bars = u;
                cam.orthographicSize = Mathf.Lerp(baseSize, zoom, u);
            }));
            focus.position = (Vector3)((felipeMark + doorAt) * 0.5f + Vector2.up * 0.35f);
            yield return WalkPlayer(pm, felipeMark, 6f);
            pm.FaceTowards(Vector2.right);
            yield return new WaitForSeconds(0.5f);

            // 2. Click. The door opens from inside, red light spills out onto the pavement.
            yield return door.Open();
            Music.Play("music_acai", 2.5f);
            yield return new WaitForSeconds(0.35f);

            // 3. Marina steps out first, then Trevor; they spot Felipe and wave.
            yield return StepOut(marina, marinaMark);
            StartCoroutine(StepOut(trevor, trevorMark));
            yield return new WaitForSeconds(0.9f);
            marina.Face(-1f); marina.Play(EndingActor.Pose.Wave);
            yield return new WaitUntil(() => trevor.Current != EndingActor.Pose.Walk);
            trevor.Face(-1f); trevor.Play(EndingActor.Pose.Wave);
            pm.FaceTowards(Vector2.right);
            yield return new WaitForSeconds(0.4f);

            // 4. The reunion.
            yield return box.Say("Trevor & Marina", DuoTeal, "Oi manu! A gente te procurando por toda parte!", 1.15f,
                                 Head(marina), Head(trevor));
            marina.Play(EndingActor.Pose.Idle); trevor.Play(EndingActor.Pose.Idle);

            // Felipe looks at the door. At them. At the door.
            focus.position = (Vector3)(felipeMark + Vector2.up * 0.6f);
            yield return Tween(0.5f, u => cam.orthographicSize = Mathf.Lerp(zoom, zoom * 0.8f, u));
            pm.FaceTowards(Vector2.left); yield return new WaitForSeconds(0.45f);
            pm.FaceTowards(Vector2.right); yield return new WaitForSeconds(0.35f);
            if (cameraFollow) cameraFollow.Shake(0.05f, 0.2f);
            Sfx.Play("title_drop", 0.5f, 1.5f, 0f);
            yield return box.Say("Felipe", FelipePink, "Wait, the front door was open the whole time?", 0.85f,
                                 new DialogueBox.Face { sprite = felipePortrait });

            // They crack up; Trevor shrugs it off with a cheer, and off they go.
            focus.position = (Vector3)((felipeMark + trevorMark) * 0.5f + Vector2.up * 0.4f);
            StartCoroutine(Tween(0.6f, u => cam.orthographicSize = Mathf.Lerp(zoom * 0.8f, zoom, u)));
            marina.Play(EndingActor.Pose.Cheer); trevor.Play(EndingActor.Pose.Cheer);
            yield return new WaitForSeconds(1.4f);
            yield return box.Say("Marina", DuoTeal, "Bora tomar um açaí!", 1.3f, Head(marina));

            // 5. Together, down the street. The camera stays put and watches them go, then fades out.
            if (cameraFollow) cameraFollow.SmoothTime = 2.5f;
            focus.position = (Vector3)(exitPoint * 0.4f + felipeMark * 0.6f);
            StartCoroutine(WalkPlayer(pm, exitPoint + new Vector2(-0.9f, 0.05f), 30f, 0.36f));   // ~2 units/s: in step with them
            StartCoroutine(marina.WalkTo(exitPoint + new Vector2(0f, 0.25f), 0.95f));
            StartCoroutine(trevor.WalkTo(exitPoint + new Vector2(0.9f, 0.5f), 0.95f));
            yield return new WaitForSeconds(2.6f);
            yield return Tween(2f, u => box.Fade = u);   // the music plays on into the açaí shop
            yield return new WaitForSeconds(0.4f);

            if (cameraFollow) cameraFollow.SmoothTime = baseSmooth;
            SceneManager.LoadScene(nextScene);
        }

        DialogueBox.Face Head(EndingActor a) => new() { sprite = a.PortraitSprite, region = a.PortraitRegion };

        IEnumerator StepOut(EndingActor a, Vector2 mark)
        {
            a.transform.position = door.Threshold;
            a.gameObject.SetActive(true);
            var r = a.Body;
            // Out of the glare of the hallway: a silhouette that warms into colour as they step into the street.
            for (float t = 0f; t < 1f; t += Time.deltaTime / 0.35f)
            {
                r.color = Color.Lerp(new Color(0.15f, 0.05f, 0.08f, 0f), new Color(0.35f, 0.15f, 0.18f, 1f), t);
                yield return null;
            }
            StartCoroutine(Tween(0.8f, u => r.color = Color.Lerp(new Color(0.35f, 0.15f, 0.18f, 1f), Color.white, u)));
            yield return a.WalkTo(mark);
        }

        // Walks Felipe with his own mover (so his walk animation plays) until he's there, or time runs out.
        static IEnumerator WalkPlayer(TopDownMover pm, Vector2 to, float maxTime, float speed = 1f)
        {
            for (float t = 0f; t < maxTime; t += Time.deltaTime)
            {
                Vector2 d = to - (Vector2)pm.transform.position;
                if (d.magnitude < 0.08f) break;
                pm.Move(Vector2.ClampMagnitude(d * 2.5f, speed));
                yield return null;
            }
            pm.Stop();
        }

        static IEnumerator Tween(float duration, System.Action<float> step)
        {
            for (float t = 0f; t < duration; t += Time.deltaTime) { step(Mathf.SmoothStep(0f, 1f, t / duration)); yield return null; }
            step(1f);
        }
    }
}

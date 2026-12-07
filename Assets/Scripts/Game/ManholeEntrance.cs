using System.Collections;
using UnityEngine;

namespace Ghastly
{
    /// <summary>
    /// Opening of the street scene, picking up where the dungeon level ends: out of the black, the manhole cover in
    /// the junction rattles, bangs, and is shoved aside, and Felipe climbs up out of the hole, hops onto the street and
    /// does a little celebration dance (until MotoAmbush's engine, roaring up the street, cuts it short).
    /// While he is in the hole a SpriteMask (in his sorting group) shows only what is above its front lip.
    /// StreetLevel starts the boss intro as soon as this is done. Built by AgentScripts/DungeonStage.cs (ManholeSetup).
    /// </summary>
    public class ManholeEntrance : MonoBehaviour
    {
        [SerializeField] Health player;
        [SerializeField] CameraFollow cameraFollow;
        [Tooltip("The loose cover, sitting exactly over the one painted into the street.")]
        [SerializeField] Transform cover;
        [Tooltip("The open hole under it (shown once the cover moves).")]
        [SerializeField] SpriteRenderer hole;
        [Tooltip("Shape of the hole's opening and everything above it.")]
        [SerializeField] Sprite maskSprite;
        [SerializeField] Sprite circle;
        [SerializeField] Vector2 holeCenter = new(-1.0f, -3.35f);
        [Tooltip("Where the cover comes to rest beside the hole.")]
        [SerializeField] Vector2 coverRest = new(0.05f, -3.62f);
        [Tooltip("Where Felipe's feet land on the street.")]
        [SerializeField] Vector2 landing = new(-1.65f, -2.55f);
        [Tooltip("How long Felipe dances after landing before he gets control (the moto's engine interrupts the dance).")]
        [SerializeField] float danceTime = 1.4f;

        const float FeetToRoot = 0.38f;

        /// <summary>True until Felipe has climbed out and has control.</summary>
        public static bool Busy { get; private set; }

        float fade = 1f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Busy = false;

        void Awake()
        {
            Busy = true;
            if (hole) hole.enabled = false;
        }

        void OnDisable() => Busy = false;

        void Start() => StartCoroutine(Play());

        IEnumerator Play()
        {
            var t = player.transform;
            var pc = player.GetComponent<PlayerController>();
            var pm = player.GetComponent<TopDownMover>();
            var body = player.GetComponent<Rigidbody2D>();
            var anim = t.GetComponentInChildren<Animator>();
            if (pc) pc.enabled = false;
            pm.Stop();
            pm.FaceTowards(Vector2.left);
            player.Immune = true;
            body.simulated = false;

            // Hide him inside the hole: only what's above the lip shows; no shadow or health bar yet.
            var renderers = t.GetComponentsInChildren<SpriteRenderer>(true);
            var hidden = new System.Collections.Generic.List<SpriteRenderer>();
            var masked = new System.Collections.Generic.List<SpriteRenderer>();
            foreach (var r in renderers)
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                bool ui = r.name == "Shadow" || r.GetComponentInParent<WorldHealthBar>();
                if (ui) { r.enabled = false; hidden.Add(r); }
                else { r.maskInteraction = SpriteMaskInteraction.VisibleInsideMask; masked.Add(r); }
            }
            var maskGo = new GameObject("[HoleMask]");
            maskGo.transform.SetParent(t, false);
            var mask = maskGo.AddComponent<SpriteMask>();
            mask.sprite = maskSprite;
            void PinMask() { if (maskGo) maskGo.transform.position = holeCenter; }

            Vector3 Root(Vector2 feet) => new(feet.x, feet.y + FeetToRoot, 0f);
            t.position = Root(holeCenter + Vector2.down * 1.75f);
            PinMask();
            if (cameraFollow)
            {
                cameraFollow.transform.position = new Vector3(holeCenter.x, holeCenter.y + 1.5f, cameraFollow.transform.position.z);
            }

            // Out of the black.
            yield return new WaitForSeconds(0.35f);
            for (float u = 0; u < 1f; u += Time.deltaTime / 0.9f) { fade = 1f - u; yield return null; }
            fade = 0f;
            yield return new WaitForSeconds(0.35f);

            // Knock, knock: the cover jumps in its seat, coughing up grit.
            Vector3 seat = cover.position;
            for (int k = 0; k < 2; k++)
            {
                Sfx.Play("hit", 0.55f, 0.6f + k * 0.08f);
                Dust(holeCenter, 4, 0.5f);
                if (cameraFollow) cameraFollow.Shake(0.05f, 0.15f);
                for (float u = 0; u < 1f; u += Time.deltaTime / 0.16f)
                {
                    cover.position = seat + new Vector3(Random.Range(-0.02f, 0.02f), Mathf.Sin(u * Mathf.PI) * 0.08f, 0f);
                    yield return null;
                }
                cover.position = seat;
                yield return new WaitForSeconds(k == 0 ? 0.45f : 0.3f);
            }

            // Shoved up and aside: it flips onto the asphalt with a clang.
            if (hole) hole.enabled = true;
            Sfx.Play("slam", 0.6f, 1.5f);
            Dust(holeCenter, 7, 0.7f);
            for (float u = 0; u < 1f; u += Time.deltaTime / 0.38f)
            {
                Vector3 p = Vector3.Lerp(seat, coverRest, u) + Vector3.up * Mathf.Sin(u * Mathf.PI) * 0.55f;
                cover.position = p;
                cover.localScale = new Vector3(1f, Mathf.Lerp(1f, 0.82f, u) * (0.75f + 0.25f * Mathf.Abs(Mathf.Cos(u * Mathf.PI))), 1f);
                cover.rotation = Quaternion.Euler(0, 0, -u * 25f);
                yield return null;
            }
            cover.position = coverRest;
            cover.rotation = Quaternion.Euler(0, 0, -8f);
            Sfx.Play("manhole_clank", 0.8f, 1f, 0.03f);   // the lid drops and rattles flat
            Dust(coverRest, 6, 0.6f);
            if (cameraFollow) cameraFollow.Shake(0.08f, 0.2f);
            yield return new WaitForSeconds(0.35f);

            // Climb up: three pulls, head, shoulders, waist.
            float[] steps = { -1.2f, -0.75f, -0.35f };
            foreach (float s in steps)
            {
                Vector3 a = t.position, b = Root(holeCenter + Vector2.up * s);
                Sfx.Play("swing", 0.25f, 0.6f, 0.1f);
                for (float u = 0; u < 1f; u += Time.deltaTime / 0.22f)
                {
                    float e = u * u * (3f - 2f * u);
                    t.position = Vector3.Lerp(a, b, e);
                    PinMask();
                    yield return null;
                }
                t.position = b; PinMask();
                yield return new WaitForSeconds(0.16f);
            }
            yield return new WaitForSeconds(0.15f);

            // Hop out onto the street.
            if (anim) anim.Play("Jump", 0, 0f);
            Sfx.Play("leap", 0.5f, 1.2f);
            Vector3 from = t.position, to = Root(landing);
            bool unmasked = false;
            for (float u = 0; u < 1f; u += Time.deltaTime / 0.42f)
            {
                t.position = Vector3.Lerp(from, to, u) + Vector3.up * Mathf.Sin(u * Mathf.PI) * 0.9f;
                PinMask();
                if (!unmasked && u > 0.3f)
                {
                    unmasked = true;
                    foreach (var r in masked) if (r) r.maskInteraction = SpriteMaskInteraction.None;
                    Destroy(maskGo);
                }
                yield return null;
            }
            t.position = to;
            if (!unmasked) { foreach (var r in masked) if (r) r.maskInteraction = SpriteMaskInteraction.None; Destroy(maskGo); }
            foreach (var r in hidden) r.enabled = true;
            Sfx.Play("slam", 0.3f, 1.3f);
            Dust(landing, 5, 0.5f);

            body.simulated = true;
            player.Immune = false;

            // Free at last: a little celebration dance. It keeps looping until the moto's engine cuts it short (or he moves).
            if (anim) anim.Play("Celebrate", 0, 0f);
            yield return new WaitForSeconds(danceTime);
            if (pc) pc.enabled = true;
            Busy = false;
        }

        void Dust(Vector2 at, int n, float spread)
        {
            if (!circle) return;
            for (int i = 0; i < n; i++)
            {
                var go = new GameObject("Grit");
                go.transform.position = at + new Vector2(Random.Range(-spread, spread), Random.Range(-0.15f, 0.35f));
                go.transform.localScale = Vector3.one * Random.Range(0.18f, 0.4f);
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = circle;
                sr.color = new Color(0.35f, 0.3f, 0.32f, 0.7f);
                sr.sortingOrder = 3000;
                go.AddComponent<FadeOut>();
            }
        }

        void OnGUI()
        {
            if (PauseMenu.IsOpen) return;   // IMGUI draws over UI Toolkit: keep the pause menu on top
            if (fade <= 0f) return;
            GUI.color = new Color(0, 0, 0, fade);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = Color.white;
        }
    }
}

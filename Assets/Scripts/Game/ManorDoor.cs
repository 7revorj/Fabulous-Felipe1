using System.Collections;
using UnityEngine;

namespace Ghastly
{
    /// <summary>
    /// A pair of heavy carved doors standing across the manor floor between two rooms. Closed, the blocker seals the
    /// way from the back wall to the front edge; opening, the leaves swing back against the posts with a creak.
    /// Built by AgentScripts/ManorStage.cs.
    /// </summary>
    public class ManorDoor : MonoBehaviour
    {
        [SerializeField] SpriteRenderer art;
        [SerializeField] Sprite closedSprite;
        [SerializeField] Sprite openSprite;
        [SerializeField] Collider2D blocker;
        [SerializeField] bool startClosed;

        public bool Closed { get; private set; }

        void Awake() => Set(startClosed, instant: true);

        public void Close() { if (!Closed) Set(true, false); }
        public void Open() { if (Closed) Set(false, false); }

        void Set(bool closed, bool instant)
        {
            Closed = closed;
            if (blocker) blocker.enabled = closed;
            StopAllCoroutines();
            if (instant) { if (art) art.sprite = closed ? closedSprite : openSprite; return; }
            StartCoroutine(Swing(closed));
        }

        // A quick squash on the swap, so the change reads as the leaves swinging rather than a cut.
        IEnumerator Swing(bool closing)
        {
            if (closing) Sfx.Play("door_iron_slam", 0.6f, 0.8f);
            else Sfx.Play("gate_scrape", 0.6f, 0.7f);
            var t = art ? art.transform : null;
            Vector3 s0 = t ? t.localScale : Vector3.one;
            float dur = closing ? 0.12f : 0.45f;
            for (float u = 0f; u < 1f; u += Time.deltaTime / dur)
            {
                if (t) t.localScale = new Vector3(s0.x * (1f - Mathf.Sin(u * Mathf.PI) * 0.6f), s0.y, s0.z);
                if (u > 0.5f && art) art.sprite = closing ? closedSprite : openSprite;
                yield return null;
            }
            if (t) t.localScale = s0;
            if (art) art.sprite = closing ? closedSprite : openSprite;
            if (closing)
            {
                var cam = Camera.main ? Camera.main.GetComponent<CameraFollow>() : null;
                if (cam) cam.Shake(0.1f, 0.2f);
            }
        }
    }
}

using System.Collections;
using UnityEngine;

namespace Ghastly
{
    /// <summary>
    /// A line of iron bars across the dungeon floor, from the back wall to the front edge. Open, the bars are sunk
    /// in slots in the flagstones; closing, they shoot up out of the floor one after another and slam home, and the
    /// blocker collider seals the way. Each bar is a y-sorted sprite drawn Sliced, so its spear tip keeps its shape
    /// while the shaft grows. Built by AgentScripts/DungeonStage.cs.
    /// </summary>
    public class DungeonGate : MonoBehaviour
    {
        [SerializeField] SpriteRenderer[] bars;
        [SerializeField] Collider2D blocker;
        [SerializeField] float barHeight = 2.5f;
        [SerializeField] bool startClosed;
        [SerializeField] float closeTime = 0.18f;
        [SerializeField] float openTime = 0.9f;
        [Tooltip("Delay between neighbouring bars, so the gate ripples shut from back to front.")]
        [SerializeField] float stagger = 0.025f;

        public bool Closed { get; private set; }
        float[] amount;   // 0 sunk, 1 fully up, per bar
        float baseWidth;

        void Awake()
        {
            amount = new float[bars.Length];
            if (bars.Length > 0) baseWidth = bars[0].size.x;
            Set(startClosed, instant: true);
        }

        public void Close() { if (!Closed) Set(true, false); }
        public void Open() { if (Closed) Set(false, false); }

        void Set(bool closed, bool instant)
        {
            Closed = closed;
            if (blocker) blocker.enabled = closed;
            StopAllCoroutines();
            if (instant)
            {
                for (int i = 0; i < bars.Length; i++) { amount[i] = closed ? 1f : 0f; Apply(i); }
                return;
            }
            StartCoroutine(Animate(closed));
        }

        IEnumerator Animate(bool closing)
        {
            if (closing) Sfx.Play("slam", 0.55f, 1.35f);
            else Sfx.Play("gate_scrape", 0.75f);
            float dur = closing ? closeTime : openTime;
            float start = Time.time;
            bool slammed = false;
            while (true)
            {
                bool done = true;
                for (int i = 0; i < bars.Length; i++)
                {
                    float u = Mathf.Clamp01((Time.time - start - i * stagger) / dur);
                    if (u < 1f) done = false;
                    // Closing overshoots and settles (they slam); opening eases down into the slots.
                    float k = closing ? Overshoot(u) : 1f - u * u;
                    amount[i] = k;
                    Apply(i);
                }
                if (closing && !slammed && Time.time - start > dur * 0.8f)
                {
                    slammed = true;
                    Sfx.Play("hit", 0.6f, 0.55f);
                    var cam = Camera.main ? Camera.main.GetComponent<CameraFollow>() : null;
                    if (cam) cam.Shake(0.12f, 0.25f);
                }
                if (done) break;
                yield return null;
            }
        }

        static float Overshoot(float u)
        {
            if (u >= 1f) return 1f;
            const float s = 1.7f;
            float t = u - 1f;
            return 1f + t * t * ((s + 1f) * t + s);
        }

        void Apply(int i)
        {
            var b = bars[i];
            float h = barHeight * Mathf.Max(0f, amount[i]);
            b.enabled = h > 0.04f;
            b.size = new Vector2(baseWidth, Mathf.Max(0.05f, h));
        }
    }
}

using System.Collections;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Ghastly
{
    /// <summary>
    /// The front door of the red and black building on Rua 1033 (it was there the whole time). The ending opens it
    /// from inside: the latch rattles, the leaf swings in on its hinge (squashing towards the hinge and darkening as
    /// it turns away), and the red-lit hallway behind it glows out onto the pavement.
    /// Built by AgentScripts/EndingSetup.cs as a child of the Building, so it depth-sorts with the facade.
    /// </summary>
    public class EndingDoor : MonoBehaviour
    {
        [Tooltip("The door leaf; pivot on its hinge (left) edge.")]
        [SerializeField] Transform leaf;
        [SerializeField] SpriteRenderer leafArt;
        [Tooltip("The lit hallway seen through the doorway (unlit material).")]
        [SerializeField] SpriteRenderer inside;
        [Tooltip("Light pooling on the pavement in front of the door (unlit, additive-looking).")]
        [SerializeField] SpriteRenderer spill;
        [SerializeField] Light2D glow;
        [SerializeField] float glowIntensity = 1.6f;
        [Tooltip("Where someone stepping out of the door stands, in world space (their root).")]
        [SerializeField] Transform threshold;

        public Vector3 Threshold => threshold ? threshold.position : transform.position;
        public bool IsOpen { get; private set; }

        void Awake() => SetOpen(0f);

        void SetOpen(float u)
        {
            float k = Mathf.Lerp(1f, 0.16f, u);     // leaf width as it turns into the hall
            if (leaf) leaf.localScale = new Vector3(k, 1f, 1f);
            if (leafArt) leafArt.color = Color.Lerp(Color.white, new Color(0.45f, 0.36f, 0.38f), u);
            float g = Mathf.Clamp01(u * 1.4f);
            if (inside) inside.color = new Color(1f, 1f, 1f, g);
            if (spill) spill.color = new Color(1f, 0.55f, 0.38f, 0.55f * g);
            if (glow) { glow.intensity = glowIntensity * g; glow.enabled = g > 0f; }
        }

        public IEnumerator Open()
        {
            // The latch rattles twice, then the door swings in.
            Vector3 home = leaf ? leaf.localPosition : Vector3.zero;
            Sfx.Play("door_iron_grind", 0.35f, 1.6f, 0.05f);
            for (float t = 0f; t < 0.45f; t += Time.deltaTime)
            {
                if (leaf) leaf.localPosition = home + new Vector3(Mathf.Sin(t * 90f) * 0.012f, 0f, 0f);
                yield return null;
            }
            if (leaf) leaf.localPosition = home;
            yield return new WaitForSeconds(0.25f);
            Sfx.Play("door_heavy_open", 0.75f, 1.15f, 0f);
            for (float t = 0f; t < 1f; t += Time.deltaTime / 0.9f)
            {
                float u = 1f - Mathf.Pow(1f - Mathf.Clamp01(t), 3f);
                SetOpen(u);
                yield return null;
            }
            SetOpen(1f);
            IsOpen = true;
        }

        void Update()
        {
            if (!IsOpen) return;   // a little flicker in the hallway light, like the neon inside
            float f = 1f + 0.06f * Mathf.Sin(Time.time * 7.3f) + 0.04f * Mathf.Sin(Time.time * 17.1f);
            if (glow) glow.intensity = glowIntensity * f;
        }
    }
}

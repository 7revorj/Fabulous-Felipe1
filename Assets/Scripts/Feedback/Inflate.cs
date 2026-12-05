using UnityEngine;

namespace Ghastly
{
    /// <summary>
    /// A bubble being blown: grows from nothing to full size over its duration with little puffs, its back edge
    /// staying on the spot it was placed (the lips), and quivers as it nears bursting. Used as an attack's windup effect.
    /// </summary>
    [RequireComponent(typeof(SpriteRenderer))]
    public class Inflate : MonoBehaviour
    {
        [Tooltip("Seconds to reach full size; match the attack's startup.")]
        [SerializeField] float duration = 0.3f;
        [SerializeField] float startScale = 0.15f;
        [Tooltip("How many quick puffs it grows in.")]
        [SerializeField] int puffs = 3;
        [Tooltip("Quiver amplitude (fraction of size) over the last part of the blow.")]
        [SerializeField] float quiver = 0.06f;

        Vector3 lips, fullScale;
        float born, radius, outward;

        // Start, not Awake: the spawner places us after instantiation, and that spot is the lips.
        void Start()
        {
            lips = transform.localPosition;
            fullScale = transform.localScale;
            outward = lips.x < 0f ? -1f : 1f;   // grow away from the face
            radius = GetComponent<SpriteRenderer>().sprite.bounds.extents.x;
            born = Time.time;
            Apply(0f);
        }

        void Update() => Apply(Mathf.Clamp01((Time.time - born) / duration));

        void Apply(float u)
        {
            // Stepped growth: each puff eases in quickly, so it reads as rapid blowing rather than a smooth swell.
            float p = u * puffs, step = Mathf.Floor(p), f = p - step;
            float eased = (step + (1f - (1f - f) * (1f - f) * (1f - f))) / puffs;
            float s = Mathf.Lerp(startScale, 1f, Mathf.Clamp01(eased));
            float shake = u > 0.7f ? Mathf.Sin(Time.time * 70f) * quiver * (u - 0.7f) / 0.3f : 0f;
            transform.localScale = new Vector3(fullScale.x * s * (1f + shake), fullScale.y * s * (1f - shake), fullScale.z);
            float r = radius * fullScale.x * s;   // keep the back edge at the lips
            transform.localPosition = lips + new Vector3(outward * r, r * 0.15f, 0f);
        }
    }
}

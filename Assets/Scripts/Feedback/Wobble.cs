using UnityEngine;

namespace Ghastly
{
    /// <summary>Floaty bob and heartbeat pulse for a visual child (e.g. a blown kiss).</summary>
    public class Wobble : MonoBehaviour
    {
        [SerializeField] float bobHeight = 0.06f;
        [SerializeField] float bobSpeed = 9f;
        [SerializeField] float pulse = 0.15f;
        [SerializeField] float pulseSpeed = 14f;
        [Tooltip("Scale up from this on spawn.")]
        [SerializeField] float spawnScale = 0.4f;
        [SerializeField] float spawnTime = 0.1f;

        Vector3 basePos, baseScale;
        float born, phase;

        void Awake()
        {
            basePos = transform.localPosition;
            baseScale = transform.localScale;
            born = Time.time;
            phase = Random.value * Mathf.PI * 2f;
        }

        void Update()
        {
            float age = Time.time - born;
            float grow = spawnTime > 0f ? Mathf.Lerp(spawnScale, 1f, Mathf.Clamp01(age / spawnTime)) : 1f;
            float beat = 1f + pulse * Mathf.Max(0f, Mathf.Sin(age * pulseSpeed));
            transform.localScale = baseScale * grow * beat;
            transform.localPosition = basePos + Vector3.up * (Mathf.Sin(age * bobSpeed + phase) * bobHeight);
        }
    }
}

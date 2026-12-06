using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Ghastly
{
    /// <summary>
    /// A torch or candle flame: cycles the flame sprite's frames, jitters its size, and makes its light
    /// waver with layered noise so neighbouring torches never pulse in step.
    /// </summary>
    public class Flicker : MonoBehaviour
    {
        [SerializeField] Light2D lightSource;
        [SerializeField] SpriteRenderer flame;
        [SerializeField] Sprite[] frames;
        [SerializeField] float fps = 9f;
        [SerializeField] float amount = 0.25f;
        [SerializeField] float speed = 7f;

        float baseIntensity, seed;
        Vector3 flameScale;

        void Awake()
        {
            seed = Random.value * 100f;
            if (lightSource) baseIntensity = lightSource.intensity;
            if (flame) flameScale = flame.transform.localScale;
        }

        void Update()
        {
            float t = Time.time * speed + seed;
            float n = Mathf.PerlinNoise(t, seed) * 0.7f + Mathf.PerlinNoise(t * 2.7f, seed + 7f) * 0.3f;   // 0..1
            float k = 1f + (n - 0.5f) * 2f * amount;
            if (lightSource) lightSource.intensity = baseIntensity * k;
            if (flame)
            {
                flame.transform.localScale = new Vector3(flameScale.x * (2f - k) * 0.5f + flameScale.x * 0.5f, flameScale.y * k, flameScale.z);
                if (frames != null && frames.Length > 0)
                    flame.sprite = frames[(int)(Time.time * fps + seed) % frames.Length];
            }
        }
    }
}

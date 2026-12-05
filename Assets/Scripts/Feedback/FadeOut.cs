using UnityEngine;

namespace Ghastly
{
    /// <summary>One-shot effect: grows and fades its sprites, then destroys itself.</summary>
    public class FadeOut : MonoBehaviour
    {
        [SerializeField] float lifetime = 0.3f;
        [SerializeField] float growTo = 1.8f;

        SpriteRenderer[] sprites;
        Color[] baseColors;
        Vector3 baseScale;
        float born;

        void Awake()
        {
            sprites = GetComponentsInChildren<SpriteRenderer>();
            baseColors = System.Array.ConvertAll(sprites, s => s.color);
            baseScale = transform.localScale;
            born = Time.time;
        }

        void Update()
        {
            float u = Mathf.Clamp01((Time.time - born) / lifetime);
            transform.localScale = baseScale * Mathf.Lerp(1f, growTo, 1f - (1f - u) * (1f - u));
            for (int i = 0; i < sprites.Length; i++) { var c = baseColors[i]; c.a *= 1f - u; sprites[i].color = c; }
            if (u >= 1f) Destroy(gameObject);
        }
    }
}

using UnityEngine;

namespace Ghastly
{
    /// <summary>Loops a sprite through a few frames (flowing water, dripping slime).</summary>
    [RequireComponent(typeof(SpriteRenderer))]
    public class SpriteCycle : MonoBehaviour
    {
        [SerializeField] Sprite[] frames;
        [SerializeField] float fps = 5f;

        SpriteRenderer sr;

        void Awake() => sr = GetComponent<SpriteRenderer>();

        void Update()
        {
            if (frames != null && frames.Length > 0) sr.sprite = frames[(int)(Time.time * fps) % frames.Length];
        }
    }
}

using System.Collections;
using UnityEngine;

namespace Ghastly
{
    /// <summary>Flashes the body sprite when damaged and blinks while invulnerable.</summary>
    public class HitFlash : MonoBehaviour
    {
        [SerializeField] SpriteRenderer target;
        [SerializeField] Color flashColor = Color.white;
        [SerializeField] float flashTime = 0.08f;

        Health health;
        Color baseColor;

        /// <summary>The colour the sprite returns to after a flash (e.g. an enraged tint).</summary>
        public Color BaseColor
        {
            get => baseColor;
            set { baseColor = value; var c = value; c.a = target.color.a; target.color = c; }
        }

        void Awake()
        {
            health = GetComponent<Health>();
            if (target == null) target = GetComponentInChildren<SpriteRenderer>();
            baseColor = target.color;
            health.Damaged += _ => { StopAllCoroutines(); StartCoroutine(Flash()); };
        }

        IEnumerator Flash()
        {
            target.color = flashColor;
            yield return new WaitForSecondsRealtime(flashTime);   // real time, so it shows during hit-stop
            target.color = baseColor;
        }

        void Update()
        {
            if (health.IsDead) return;
            // Blink while invulnerable (e.g. during a dash).
            bool hidden = health.IsInvulnerable && !health.Immune && !health.Shielded && Mathf.Repeat(Time.time * 20f, 1f) > 0.5f;
            var c = target.color;
            c.a = hidden ? 0.35f : 1f;
            target.color = c;
        }
    }
}

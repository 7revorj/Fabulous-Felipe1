using UnityEngine;

namespace Ghastly
{
    /// <summary>Scales a left-pivoted fill sprite to the owner's health. Hidden at full health if desired.</summary>
    public class WorldHealthBar : MonoBehaviour
    {
        [SerializeField] Health health;
        [SerializeField] Transform fill;
        [SerializeField] bool hideWhenFull = true;

        Vector3 fullScale;

        void Awake()
        {
            if (health == null) health = GetComponentInParent<Health>();
            fullScale = fill.localScale;
            health.Changed += (_, _) => Refresh();
        }

        void Start() => Refresh();

        void Refresh()
        {
            float t = health.Normalized;
            fill.localScale = new Vector3(fullScale.x * t, fullScale.y, fullScale.z);
            gameObject.SetActive(!(hideWhenFull && t >= 1f) && t > 0f);
        }
    }
}

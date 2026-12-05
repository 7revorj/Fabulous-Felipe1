using UnityEngine;

namespace Ghastly
{
    /// <summary>Placeholder art helper: orbits a marker around the body to show facing direction.</summary>
    public class FacingIndicator : MonoBehaviour
    {
        [SerializeField] TopDownMover mover;
        [SerializeField] float distance = 0.45f;

        void Awake()
        {
            if (mover == null) mover = GetComponentInParent<TopDownMover>();
        }

        void LateUpdate()
        {
            Vector2 f = mover.Facing;
            transform.localPosition = f * distance;
            transform.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(f.y, f.x) * Mathf.Rad2Deg);
        }
    }
}

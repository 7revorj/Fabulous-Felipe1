using UnityEngine;

namespace Ghastly
{
    /// <summary>Spins a thrown vinyl record. Goes on the disc sprite under the Projectile's visual.</summary>
    public class RecordSpin : MonoBehaviour
    {
        [SerializeField] float degreesPerSecond = 900f;

        void Update() => transform.Rotate(0f, 0f, -degreesPerSecond * Time.deltaTime);
    }
}

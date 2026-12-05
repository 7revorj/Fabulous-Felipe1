using UnityEngine;
using UnityEngine.Rendering;

namespace Ghastly
{
    /// <summary>Objects lower on screen draw in front. Put on the root with a SortingGroup.</summary>
    [RequireComponent(typeof(SortingGroup))]
    public class YSort : MonoBehaviour
    {
        [SerializeField] int offset;
        SortingGroup group;

        void Awake() => group = GetComponent<SortingGroup>();

        void LateUpdate() => group.sortingOrder = offset - Mathf.RoundToInt(transform.position.y * 100f);
    }
}

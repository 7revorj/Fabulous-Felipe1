using System.Collections;
using UnityEngine;

namespace Ghastly
{
    /// <summary>
    /// The nightclub's version of a locked gate: a line of dancers across the floor. Closed, they're packed shoulder
    /// to shoulder and the blocker stops Felipe; open, they've drifted back to the edges of the floor (along the
    /// back wall and the front) and left a gap. Built by AgentScripts/BasementStage.cs.
    /// </summary>
    public class CrowdWall : MonoBehaviour
    {
        [SerializeField] Dancer[] dancers;
        [Tooltip("Root positions when the wall is closed (one per dancer).")]
        [SerializeField] Vector2[] closedAt;
        [Tooltip("Root positions when it's open.")]
        [SerializeField] Vector2[] openAt;
        [SerializeField] Collider2D blocker;
        [SerializeField] bool startClosed;

        public bool Closed { get; private set; }

        void Awake()
        {
            Closed = startClosed;
            if (blocker) blocker.enabled = Closed;
            for (int i = 0; i < dancers.Length; i++) dancers[i].transform.position = Closed ? closedAt[i] : openAt[i];
        }

        public void Close() { if (!Closed) StartCoroutine(Shuffle(true)); }
        public void Open() { if (Closed) StartCoroutine(Shuffle(false)); }

        IEnumerator Shuffle(bool close)
        {
            Closed = close;
            if (blocker && close) blocker.enabled = true;   // shut at once, so Felipe can't slip through as they gather
            for (int i = 0; i < dancers.Length; i++)
            {
                dancers[i].WalkTo(close ? closedAt[i] : openAt[i], Random.Range(2.6f, 3.6f));
                yield return new WaitForSeconds(0.03f);
            }
            if (!close && blocker) blocker.enabled = false;
        }
    }
}

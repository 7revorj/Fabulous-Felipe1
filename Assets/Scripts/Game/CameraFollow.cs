using UnityEngine;

namespace Ghastly
{
    /// <summary>Smoothly follows a target, optionally clamped to arena bounds.</summary>
    public class CameraFollow : MonoBehaviour
    {
        [SerializeField] Transform target;
        [SerializeField] float smoothTime = 0.15f;
        [SerializeField] bool clampToBounds = true;
        [SerializeField] Rect bounds = new(-10, -6, 20, 12);

        Vector3 velocity;
        float shakeAmp, shakeUntil, shakeDuration;
        Vector3 calm;   // position without shake
        bool hasCalm;

        public Transform Target => target;
        public float SmoothTime { get => smoothTime; set => smoothTime = value; }
        /// <summary>Keep the view inside the arena bounds (cutscenes may lift this).</summary>
        public bool Clamped { get => clampToBounds; set => clampToBounds = value; }
        public void SetTarget(Transform t) => target = t;
        /// <summary>The rect the view is kept inside (e.g. narrowed to one room while its fight is on).</summary>
        public Rect Bounds { get => bounds; set => bounds = value; }

        /// <summary>Screen shake that decays over its duration. A stronger shake overrides a weaker one.</summary>
        public void Shake(float amplitude, float duration)
        {
            amplitude *= GameSettings.ShakeScale;   // the player's screen shake option
            if (amplitude <= 0f) return;
            float remaining = Time.time < shakeUntil ? shakeAmp * (shakeUntil - Time.time) / shakeDuration : 0f;
            if (amplitude < remaining) return;
            shakeAmp = amplitude; shakeDuration = Mathf.Max(0.01f, duration); shakeUntil = Time.time + duration;
        }

        void LateUpdate()
        {
            if (target == null) return;
            Vector3 goal = new(target.position.x, target.position.y, transform.position.z);
            // Clamp the goal rather than the result, so re-enabling the clamp eases back into bounds.
            if (clampToBounds && TryGetComponent(out Camera cam) && cam.orthographic)
            {
                float halfH = cam.orthographicSize, halfW = halfH * cam.aspect;
                goal.x = bounds.width > halfW * 2 ? Mathf.Clamp(goal.x, bounds.xMin + halfW, bounds.xMax - halfW) : bounds.center.x;
                goal.y = bounds.height > halfH * 2 ? Mathf.Clamp(goal.y, bounds.yMin + halfH, bounds.yMax - halfH) : bounds.center.y;
            }
            if (!hasCalm) { calm = transform.position; hasCalm = true; }
            Vector3 pos = Vector3.SmoothDamp(calm, goal, ref velocity, smoothTime);
            calm = pos;
            transform.position = pos;
            if (Time.time < shakeUntil)
            {
                float a = shakeAmp * (shakeUntil - Time.time) / shakeDuration;
                transform.position += (Vector3)(Random.insideUnitCircle * a);
            }
        }
    }
}

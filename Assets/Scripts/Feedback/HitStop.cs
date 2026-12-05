using System.Collections;
using UnityEngine;

namespace Ghastly
{
    /// <summary>Brief global freeze-frame on impact. Call HitStop.Freeze(seconds) from anywhere.</summary>
    public class HitStop : MonoBehaviour
    {
        static HitStop instance;
        float resumeAt;
        bool running;

        public static void Freeze(float seconds)
        {
            if (seconds <= 0f) return;
            if (instance == null)
            {
                instance = new GameObject("[HitStop]").AddComponent<HitStop>();
                DontDestroyOnLoad(instance.gameObject);
            }
            instance.resumeAt = Mathf.Max(instance.resumeAt, Time.unscaledTime + seconds);
            if (!instance.running) instance.StartCoroutine(instance.Run());
        }

        IEnumerator Run()
        {
            running = true;
            Time.timeScale = 0f;
            while (Time.unscaledTime < resumeAt) yield return null;
            Time.timeScale = 1f;
            running = false;
        }

        void OnDisable()
        {
            if (running) Time.timeScale = 1f;
            running = false;
        }
    }
}

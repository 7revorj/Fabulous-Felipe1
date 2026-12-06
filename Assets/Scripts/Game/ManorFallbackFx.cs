using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Random = UnityEngine.Random;

namespace Ghastly
{
    /// <summary>
    /// A simple stand-in for the manor's atmosphere until ManorAtmosphere is in the scene: a thunderstorm (every
    /// 7-14 s the stained glass flares, the room lights up, a re-flicker, then thunder after a delay) and flickering
    /// candlelight under the chandeliers. Turns itself off when a ManorAtmosphere is present.
    ///
    /// Photosensitivity: at most two flashes per strike, never more than 3 in a second (WCAG 2.3.1), and each is a
    /// cool white rise of the ambient light, not a saturated full-screen flash.
    /// </summary>
    public class ManorFallbackFx : MonoBehaviour
    {
        /// <summary>0 = no lightning flashes (thunder still rolls), 1 = full.</summary>
        public static float Lightning = 0.8f;

        [SerializeField] Light2D global;
        [SerializeField] float ambient = 0.45f;
        [SerializeField] SpriteRenderer[] windows;
        [SerializeField] Light2D[] candles;

        public bool Calm { get; set; }
        public event Action<float> Thunder;   // seconds until the thunder (distance)

        float flash, nextStrike;
        float[] candleBase;
        Color[] windowBase;
        readonly float[] recent = new float[3];   // times of the last 3 flashes, for the safety cap

        void Start()
        {
            if (FindAnyObjectByType<ManorLevel>()?.GetComponent("ManorAtmosphere"))
            {
                enabled = false;
                return;
            }
            candleBase = Array.ConvertAll(candles, c => c ? c.intensity : 0f);
            windowBase = Array.ConvertAll(windows, w => w ? w.color : Color.white);
            nextStrike = Time.time + Random.Range(3f, 6f);
        }

        /// <summary>Lightning now (for cutscenes).</summary>
        public void Strike() => StartCoroutine(StrikeRoutine());

        bool MayFlash() => Time.time - recent[0] >= 1f;   // the 3rd-last flash was over a second ago

        void Flash(float amount)
        {
            if (!MayFlash()) return;
            recent[0] = recent[1]; recent[1] = recent[2]; recent[2] = Time.time;
            flash = Mathf.Max(flash, amount);
        }

        IEnumerator StrikeRoutine()
        {
            Flash(1f);
            yield return new WaitForSeconds(Random.Range(0.12f, 0.22f));
            Flash(0.6f);
            float delay = Random.Range(0.3f, 1.5f);
            Thunder?.Invoke(delay);
            Sfx.Play(delay < 0.8f ? "thunder_near_" + Random.Range(0, 2) : "thunder_far_" + Random.Range(0, 2), delay < 0.8f ? 0.9f : 0.65f, 1f, 0.05f, delay);
        }

        void Update()
        {
            if (Time.time >= nextStrike)
            {
                nextStrike = Time.time + Random.Range(7f, 14f);
                StartCoroutine(StrikeRoutine());
            }
            flash = Mathf.MoveTowards(flash, 0f, Time.deltaTime / 0.18f);
            float k = flash * flash * Lightning * (Calm ? 0.6f : 1f);
            if (global) global.intensity = ambient + 1.1f * k;
            for (int i = 0; i < windows.Length; i++)
                if (windows[i]) windows[i].color = Color.Lerp(windowBase[i], new Color(0.95f, 0.92f, 1f, 1f), k);
            for (int i = 0; i < candles.Length; i++)
                if (candles[i]) candles[i].intensity = candleBase[i] * (0.85f + 0.3f * Mathf.PerlinNoise(Time.time * 3.1f, i * 7.3f));
        }
    }
}

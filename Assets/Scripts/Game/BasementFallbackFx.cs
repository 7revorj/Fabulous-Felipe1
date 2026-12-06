using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Ghastly
{
    /// <summary>
    /// A simple stand-in for the club's atmosphere until ClubAtmosphere (fog, moving-head beams, strobe) is in the
    /// scene: spotlights swaying from the truss and fog layers drifting across. Turns itself off when a
    /// ClubAtmosphere is present. No strobe here: the strobe only ever lights subjects (ClubAtmosphere), never the
    /// whole screen through the global light.
    /// </summary>
    public class BasementFallbackFx : MonoBehaviour
    {
        [SerializeField] Light2D global;
        [SerializeField] float ambient = 0.42f;
        [SerializeField] Transform[] spots;      // each: a beam quad hanging from the truss + a floor light (children)
        [SerializeField] SpriteRenderer[] fog;
        [SerializeField] float[] fogSpeed;

        /// <summary>Dims and slows everything (cutscenes).</summary>
        public bool Calm { get; set; }

        float calm;
        Vector3[] fogHome;

        void Start()
        {
            if (GetComponent("ClubAtmosphere") || FindAnyObjectByType<BasementLevel>()?.GetComponent("ClubAtmosphere"))
            {
                foreach (var s in spots) if (s) s.gameObject.SetActive(false);
                foreach (var f in fog) if (f) f.gameObject.SetActive(false);
                enabled = false;
                return;
            }
            fogHome = new Vector3[fog.Length];
            for (int i = 0; i < fog.Length; i++) fogHome[i] = fog[i].transform.position;
        }

        void Update()
        {
            calm = Mathf.MoveTowards(calm, Calm ? 1f : 0f, Time.deltaTime * 1.5f);
            float beats = BasementTempo.Beats;
            if (global) global.intensity = ambient * Mathf.Lerp(1f, 0.85f, calm);

            for (int i = 0; i < spots.Length; i++)
            {
                var s = spots[i]; if (!s) continue;
                // Swing, re-aiming every bar (4 beats), the neighbours in opposite directions.
                float bar = beats / 4f;
                float swing = Mathf.Sin(bar * Mathf.PI * 0.5f + i * 1.3f) * (i % 2 == 0 ? 1f : -1f);
                s.localRotation = Quaternion.Euler(0, 0, swing * Mathf.Lerp(24f, 8f, calm));
            }

            for (int i = 0; i < fog.Length; i++)
            {
                var f = fog[i]; if (!f) continue;
                float sp = i < fogSpeed.Length ? fogSpeed[i] : 0.2f;
                f.transform.position = fogHome[i] + new Vector3(Mathf.Sin(Time.time * sp * 0.3f + i) * 2.2f, Mathf.Sin(Time.time * sp * 0.21f + i * 2f) * 0.25f, 0f);
            }
        }
    }
}

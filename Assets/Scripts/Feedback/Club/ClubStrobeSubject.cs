using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Ghastly
{
    /// <summary>
    /// Lets the Basement's strobe land on one subject (Felipe, an enemy, the DJ, a dancer) and nothing else: every
    /// sprite under it gets a child copy drawn additively with Ghastly/ClubFlash one sorting step above, mirroring its
    /// sprite, flip, size and alpha each frame. The copies only draw while a flash is showing. Sprites already drawn
    /// as club silhouettes are skipped: Ghastly/SilhouetteSprite takes the strobe on its own outline.
    /// Added by ClubAtmosphere.
    /// </summary>
    [DisallowMultipleComponent]
    public class ClubStrobeSubject : MonoBehaviour
    {
        /// <summary>The flash material, set by ClubAtmosphere.</summary>
        public static Material Material;

        struct Pair { public SpriteRenderer src, copy; }
        readonly List<Pair> pairs = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Material = null;

        /// <summary>Make root a strobe subject. Safe to call more than once.</summary>
        public static ClubStrobeSubject Apply(GameObject root)
        {
            if (!root || !Material) return null;
            var s = root.GetComponent<ClubStrobeSubject>();
            if (!s) s = root.AddComponent<ClubStrobeSubject>();
            return s;
        }

        void Start() => Collect();

        void Collect()
        {
            foreach (var r in GetComponentsInChildren<SpriteRenderer>(true))
            {
                if (r.sharedMaterial == Material || r.GetComponentInParent<WorldHealthBar>(true)) continue;
                bool known = false;
                foreach (var p in pairs) if (p.src == r) { known = true; break; }
                if (known) continue;

                var go = new GameObject("Strobe");
                go.transform.SetParent(r.transform, false);
                var c = go.AddComponent<SpriteRenderer>();
                c.sharedMaterial = Material;
                c.shadowCastingMode = ShadowCastingMode.Off;
                c.receiveShadows = false;
                c.enabled = false;
                pairs.Add(new Pair { src = r, copy = c });
            }
        }

        void LateUpdate()
        {
            var atmo = ClubAtmosphere.Instance;
            bool on = atmo && atmo.StrobeLevel > 0.002f;
            var silhouette = ClubSilhouette.Material;
            for (int i = 0; i < pairs.Count; i++)
            {
                var p = pairs[i];
                if (!p.copy) continue;
                var s = p.src;
                bool show = on && s && s.enabled && s.gameObject.activeInHierarchy && s.sprite
                            && (!silhouette || s.sharedMaterial != silhouette);
                p.copy.enabled = show;
                if (!show) continue;
                var c = p.copy;
                c.sprite = s.sprite;
                c.flipX = s.flipX; c.flipY = s.flipY;
                c.drawMode = s.drawMode;
                if (s.drawMode != SpriteDrawMode.Simple) c.size = s.size;
                c.color = new Color(1f, 1f, 1f, s.color.a);
                c.sortingLayerID = s.sortingLayerID;
                c.sortingOrder = s.sortingOrder + 1;
            }
        }

        void OnDestroy()
        {
            foreach (var p in pairs) if (p.copy) Destroy(p.copy.gameObject);
        }
    }
}

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Ghastly
{
    /// <summary>
    /// Lets the Basement's strobe land on something in the room: each sprite gets a child copy drawn additively with
    /// Ghastly/ClubFlash one sorting step above, mirroring its sprite, flip, size and alpha each frame. The copies
    /// only draw while a flash is showing. A Subject (Felipe, an enemy, the DJ, a dancer) covers every sprite under
    /// it and takes the full flash, so it's briefly seen in colour; a Prop covers its own sprite only and takes a
    /// softer flash; the Floor kind is for the floor sprite, which also carries the back wall: only the wall lights.
    /// Sprites already drawn as club silhouettes are skipped: Ghastly/SilhouetteSprite takes the strobe itself.
    /// Added by ClubAtmosphere.
    /// </summary>
    [DisallowMultipleComponent]
    public class ClubStrobeSubject : MonoBehaviour
    {
        public enum Kind { Subject, Prop, Floor }

        /// <summary>The flash material for subjects, set by ClubAtmosphere.</summary>
        public static Material Material;
        /// <summary>The softer flash for props, and the floor's (lit above the wall line only). Set by ClubAtmosphere.</summary>
        public static Material PropMaterial, FloorMaterial;

        struct Pair { public SpriteRenderer src, copy; }
        readonly List<Pair> pairs = new();
        Kind kind;
        public Kind KindOf => kind;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Material = PropMaterial = FloorMaterial = null;

        /// <summary>True for the flash materials themselves (the copies), which must never get copies of their own.</summary>
        public static bool IsFlash(Material m) => m && (m == Material || m == PropMaterial || m == FloorMaterial);

        static Material For(Kind k) => k switch { Kind.Prop => PropMaterial, Kind.Floor => FloorMaterial, _ => Material };

        /// <summary>Make root a strobe subject (or prop, or the floor). Safe to call more than once.</summary>
        public static ClubStrobeSubject Apply(GameObject root, Kind kind = Kind.Subject)
        {
            if (!root || !For(kind)) return null;
            var s = root.GetComponent<ClubStrobeSubject>();
            if (!s) { s = root.AddComponent<ClubStrobeSubject>(); s.kind = kind; }
            return s;
        }

        void Start() => Collect();

        void Collect()
        {
            var mat = For(kind);
            var found = kind == Kind.Subject ? GetComponentsInChildren<SpriteRenderer>(true) : GetComponents<SpriteRenderer>();
            foreach (var r in found)
            {
                if (IsFlash(r.sharedMaterial) || r.GetComponentInParent<WorldHealthBar>(true)) continue;
                bool known = false;
                foreach (var p in pairs) if (p.src == r) { known = true; break; }
                if (known) continue;

                var go = new GameObject("Strobe");
                go.transform.SetParent(r.transform, false);
                var c = go.AddComponent<SpriteRenderer>();
                c.sharedMaterial = mat;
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

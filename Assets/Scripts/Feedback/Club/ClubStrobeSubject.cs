using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Ghastly
{
    /// <summary>
    /// Lets the Basement's strobe land on something in the room: each sprite gets a child copy drawn additively with
    /// Ghastly/ClubFlash one sorting step above, mirroring its sprite, flip, size and alpha each frame. The copies
    /// only draw while a flash is showing. A Subject (Felipe, an enemy, the DJ, a dancer) covers every sprite under
    /// it; a Prop covers its own sprite only; both take the same flash. The Floor kind is for the floor sprite, which
    /// also carries the back wall: only the wall lights.
    /// Sprites already drawn as club silhouettes are skipped by the flash copy: Ghastly/SilhouetteSprite takes the
    /// strobe itself.
    ///
    /// Subjects also smear under the strobe, the way people do under a real one: while a flash is showing, each of
    /// their sprites leaves frozen afterimages where it was, every few hundredths of a second, which fade out over a
    /// third of a second. Someone moving leaves a short blurred trail; someone standing still stays crisp (an
    /// afterimage is only left once the sprite has moved or changed frame). Afterimages draw one step behind the
    /// live sprite, inside the subject's own sorting group, so they never cover anyone in front.
    /// Added by ClubAtmosphere.
    /// </summary>
    [DisallowMultipleComponent]
    public class ClubStrobeSubject : MonoBehaviour
    {
        public enum Kind { Subject, Prop, Floor }

        /// <summary>The flash material for subjects, set by ClubAtmosphere.</summary>
        public static Material Material;
        /// <summary>The flash for props, and the floor's (lit above the wall line only). Set by ClubAtmosphere.</summary>
        public static Material PropMaterial, FloorMaterial;

        // Afterimages: how often one is left during a flash, how long it lasts, how solid it starts, and how far the
        // sprite must have moved (world units) since the last one for a new one to be left.
        const float GhostEvery = 0.04f, GhostLife = 0.35f, GhostAlpha = 0.5f, GhostMinMove = 0.03f;
        const float GhostAbove = 0.08f;   // the strobe level above which afterimages are left
        const int MaxGhosts = 12;          // per subject

        class Pair
        {
            public SpriteRenderer src, copy;
            public Vector3 lastGhostAt; public Sprite lastGhostSprite; public bool lastGhostFlip;
        }
        class Ghost
        {
            public SpriteRenderer r;
            public Vector3 pos, scale; public Quaternion rot;
            public float born, alpha;
            public bool live;
        }

        readonly List<Pair> pairs = new();
        readonly List<Ghost> ghosts = new();
        Kind kind;
        float nextGhost;
        bool wasFlashing;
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
            float level = atmo ? atmo.StrobeLevel : 0f;
            bool on = level > 0.002f;
            var silhouette = ClubSilhouette.Material;
            for (int i = 0; i < pairs.Count; i++)
            {
                var p = pairs[i];
                if (!p.copy) continue;
                var s = p.src;
                bool show = on && Visible(s) && (!silhouette || s.sharedMaterial != silhouette);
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
            if (kind == Kind.Subject) UpdateGhosts(level);
        }

        static bool Visible(SpriteRenderer s) => s && s.enabled && s.gameObject.activeInHierarchy && s.sprite && s.color.a > 0.01f;

        // ---------------------------------------------------------------- afterimages

        void UpdateGhosts(float level)
        {
            float now = Time.unscaledTime;
            bool flashing = level > GhostAbove;
            if (flashing && !wasFlashing)
            {
                // A new flash: its first afterimage is left wherever everyone is now.
                foreach (var p in pairs) p.lastGhostSprite = null;
                nextGhost = now;
            }
            wasFlashing = flashing;

            if (flashing && now >= nextGhost)
            {
                nextGhost = now + GhostEvery;
                foreach (var p in pairs)
                {
                    var s = p.src;
                    if (!Visible(s)) continue;
                    Vector3 at = s.transform.position;
                    bool moved = p.lastGhostSprite == null || s.sprite != p.lastGhostSprite || s.flipX != p.lastGhostFlip
                                 || (at - p.lastGhostAt).sqrMagnitude > GhostMinMove * GhostMinMove;
                    if (!moved) continue;
                    // Left right under the live sprite (so it can't be seen yet); it shows once the sprite moves on.
                    LeaveGhost(p);
                    p.lastGhostAt = at; p.lastGhostSprite = s.sprite; p.lastGhostFlip = s.flipX;
                }
            }

            // Hold every afterimage where it was left, and fade it out.
            Vector3 rootScale = transform.lossyScale;
            foreach (var g in ghosts)
            {
                if (!g.live) continue;
                float t = (now - g.born) / GhostLife;
                if (t >= 1f || !g.r) { g.live = false; if (g.r) g.r.enabled = false; continue; }
                var tr = g.r.transform;
                tr.SetPositionAndRotation(g.pos, g.rot);
                tr.localScale = new Vector3(Div(g.scale.x, rootScale.x), Div(g.scale.y, rootScale.y), 1f);
                var col = g.r.color;
                col.a = g.alpha * (1f - t) * (1f - t);
                g.r.color = col;
            }
        }

        static float Div(float a, float b) => Mathf.Abs(b) > 1e-5f ? a / b : a;

        void LeaveGhost(Pair p)
        {
            var s = p.src;
            Ghost g = null;
            foreach (var x in ghosts) if (!x.live) { g = x; break; }
            if (g == null)
            {
                if (ghosts.Count >= MaxGhosts)
                {
                    // Reuse the oldest.
                    g = ghosts[0];
                    foreach (var x in ghosts) if (x.born < g.born) g = x;
                }
                else
                {
                    var go = new GameObject("Afterimage");
                    go.transform.SetParent(transform, false);   // inside the subject's sorting group
                    var r = go.AddComponent<SpriteRenderer>();
                    r.shadowCastingMode = ShadowCastingMode.Off;
                    r.receiveShadows = false;
                    g = new Ghost { r = r };
                    ghosts.Add(g);
                }
            }
            var gr = g.r;
            if (!gr) return;
            gr.sharedMaterial = s.sharedMaterial;
            gr.sprite = s.sprite;
            gr.flipX = s.flipX; gr.flipY = s.flipY;
            gr.drawMode = s.drawMode;
            if (s.drawMode != SpriteDrawMode.Simple) gr.size = s.size;
            gr.sortingLayerID = s.sortingLayerID;
            gr.sortingOrder = s.sortingOrder - 1;
            gr.color = s.color;
            gr.enabled = true;
            g.pos = s.transform.position;
            g.rot = s.transform.rotation;
            g.scale = s.transform.lossyScale;
            g.born = Time.unscaledTime;
            g.alpha = s.color.a * GhostAlpha;
            g.live = true;
        }

        void OnDisable()
        {
            foreach (var g in ghosts) { g.live = false; if (g.r) g.r.enabled = false; }
        }

        void OnDestroy()
        {
            foreach (var p in pairs) if (p.copy) Destroy(p.copy.gameObject);
            foreach (var g in ghosts) if (g.r) Destroy(g.r.gameObject);
        }
    }
}

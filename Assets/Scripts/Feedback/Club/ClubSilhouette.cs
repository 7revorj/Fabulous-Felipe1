using System.Collections.Generic;
using UnityEngine;

namespace Ghastly
{
    /// <summary>
    /// Renders an enemy as a black silhouette with a beam-coloured rim (Ghastly/SilhouetteSprite). Apply() swaps
    /// every SpriteRenderer under the root except its WorldHealthBar, and drives the shader's _Flash from
    /// Health.Damaged so a hit still blazes white (HitFlash's colour flash can't show on a black body, but its
    /// alpha blink while invulnerable does, through vertex alpha). Remove() puts the original materials back.
    /// </summary>
    [DisallowMultipleComponent]
    public class ClubSilhouette : MonoBehaviour
    {
        /// <summary>The silhouette material. Set by ClubAtmosphere; falls back to a runtime material from the shader.</summary>
        public static Material Material
        {
            get
            {
                if (material) return material;
                var sh = Shader.Find("Ghastly/SilhouetteSprite");
                if (sh) material = new Material(sh) { name = "Silhouette (runtime)" };
                return material;
            }
            set => material = value;
        }
        static Material material;

        const float FlashTime = 0.08f;   // matches HitFlash's default
        static readonly int FlashId = Shader.PropertyToID("_Flash");

        readonly List<SpriteRenderer> renderers = new();
        readonly List<Material> originals = new();
        MaterialPropertyBlock block;
        Health health;
        bool flashing;
        float flashUntil;
        int flashFrame;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => material = null;

        /// <summary>Make root (an enemy) a silhouette. Safe to call more than once. Never use it on the player.</summary>
        public static ClubSilhouette Apply(GameObject root)
        {
            if (!root || !Material) return null;
            if (root.TryGetComponent(out PlayerController _)) return null;   // Felipe stays in full colour
            var s = root.GetComponent<ClubSilhouette>();
            if (!s) s = root.AddComponent<ClubSilhouette>();
            s.Swap();
            return s;
        }

        /// <summary>Restore root's original sprite materials.</summary>
        public static void Remove(GameObject root)
        {
            if (root && root.TryGetComponent(out ClubSilhouette s)) Destroy(s);
        }

        void Swap()
        {
            foreach (var r in GetComponentsInChildren<SpriteRenderer>(true))
            {
                if (renderers.Contains(r) || r.GetComponentInParent<WorldHealthBar>(true)) continue;
                renderers.Add(r);
                originals.Add(r.sharedMaterial);
                r.sharedMaterial = Material;
            }
            if (!health && TryGetComponent(out health)) health.Damaged += OnDamaged;
        }

        void OnDamaged(DamageInfo _)
        {
            // Real time, so it shows through hit-stop like HitFlash's does; and always for at least one drawn frame.
            flashUntil = Time.realtimeSinceStartup + FlashTime;
            flashFrame = Time.frameCount + 1;
            flashing = true;
            Push(true);
        }

        void LateUpdate()
        {
            if (!flashing || Time.realtimeSinceStartup < flashUntil || Time.frameCount <= flashFrame) return;
            flashing = false;
            Push(false);
        }

        void Push(bool on)
        {
            block ??= new MaterialPropertyBlock();
            float v = on ? 1f : 0f;
            foreach (var r in renderers)
            {
                if (!r) continue;
                r.GetPropertyBlock(block);
                block.SetFloat(FlashId, v);
                r.SetPropertyBlock(block);
            }
        }

        void OnDestroy()
        {
            if (health) health.Damaged -= OnDamaged;
            for (int i = 0; i < renderers.Count; i++)
            {
                var r = renderers[i];
                if (!r) continue;
                if (r.sharedMaterial == Material) r.sharedMaterial = originals[i];
                r.GetPropertyBlock(block ??= new MaterialPropertyBlock());
                block.SetFloat(FlashId, 0f);
                r.SetPropertyBlock(block);
            }
        }
    }
}

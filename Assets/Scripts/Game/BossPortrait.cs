using UnityEngine;

namespace Ghastly
{
    /// <summary>
    /// The framed boss portrait that sits at the left end of a boss health bar (IMGUI). Portraits live in
    /// Resources/UI/Portrait_&lt;Key&gt; (AgentScripts/UiArt.cs). The key comes from the boss's own components, with the
    /// object's name as a fallback, so a new boss only needs a Portrait_&lt;PrefabName&gt; image.
    /// </summary>
    public static class BossPortrait
    {
        static readonly System.Collections.Generic.Dictionary<string, Texture2D> cache = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { cache.Clear(); lastHp = 0; hitAt = -1f; lastBoss = null; }

        static Health lastBoss;
        static int lastHp;
        static float hitAt = -1f;

        public static Texture2D For(Health boss)
        {
            if (!boss) return null;
            string key = boss.GetComponent<ShyBuffBoss>() ? "ShyBuff"
                       : boss.GetComponent<GargoyleEnrage>() ? "Gargoyle"
                       : boss.GetComponent<DJBoss>() ? "DJBlackout"
                       : boss.name.Replace("(Clone)", "").Trim();
            if (!cache.TryGetValue(key, out var tex)) cache[key] = tex = Resources.Load<Texture2D>("UI/Portrait_" + key);
            return tex;
        }

        static float Size => Mathf.Round(Mathf.Clamp(Screen.height * 0.085f, 56f, 104f));

        /// <summary>Room the portrait takes left of the bar (0 if this boss has none): centre the bar with it.</summary>
        public static float Width(Health boss) => For(boss) ? Size + 8f : 0f;

        /// <summary>
        /// Draws the portrait so its bottom edge sits on the bar's bottom and its right edge just left of the bar.
        /// Flashes white when the boss is hurt, glows with `rage` (e.g. a frenzy). Returns how much room it took.
        /// </summary>
        public static float Draw(Health boss, Rect bar, Color rage = default)
        {
            var tex = For(boss);
            if (!tex) return 0f;
            float size = Size;
            var r = new Rect(bar.x - size - 8f, bar.yMax - size + 3f, size, size);
            if (rage.a > 0f)
            {
                GUI.color = rage;
                GUI.DrawTexture(new Rect(r.x - 3, r.y - 3, r.width + 6, r.height + 6), Texture2D.whiteTexture);
            }
            GUI.color = Color.white;
            GUI.DrawTexture(r, tex, ScaleMode.StretchToFill, true);
            // Flash white for a moment when his health drops.
            if (boss != lastBoss) { lastBoss = boss; lastHp = boss.Current; }
            if (boss.Current < lastHp) hitAt = Time.unscaledTime;
            lastHp = boss.Current;
            float flash = 1f - (Time.unscaledTime - hitAt) / 0.15f;
            if (flash > 0f)
            {
                GUI.color = new Color(1f, 1f, 1f, 0.5f * flash);
                GUI.DrawTexture(r, Texture2D.whiteTexture);
            }
            GUI.color = Color.white;
            return size + 8f;
        }
    }
}

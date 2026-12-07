using UnityEngine;

namespace Ghastly
{
    /// <summary>Shared bits of the IMGUI HUD every level draws: text with a drop shadow so it reads over bright
    /// art (neon, beams, cobwebs), and the controls line along the bottom, laid out across the full screen width.</summary>
    public static class Hud
    {
        public const string Controls =
            "WASD move · Mouse aims · Left Click blow a kiss · Right Click bubble gum · J combo (3 hits) · Space dash · Esc pause";

        /// <summary>A label with a 2 px dark drop shadow, in the current GUI.color.</summary>
        public static void Text(Rect r, string text, GUIStyle style)
        {
            var c = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, c.a * 0.85f);
            GUI.Label(new Rect(r.x + 2f, r.y + 2f, r.width, r.height), text, style);
            GUI.color = c;
            GUI.Label(r, text, style);
        }

        /// <summary>The controls line at the bottom of the screen, never clipped.</summary>
        public static void ControlsHint(GUIStyle style)
        {
            var c = GUI.color;
            GUI.color = new Color(c.r, c.g, c.b, c.a * 0.9f);
            Text(new Rect(16f, Screen.height - 34f, Screen.width - 32f, 26f), Controls, style);
            GUI.color = c;
        }

        /// <summary>The boss health bar along the bottom, with his portrait. Bosses that go into a second phase
        /// (the DJ's frenzy, ShyBuff's frenzy, the gargoyle's rage) pulse in their own colours and say so by the name.</summary>
        public static void BossBar(Health boss, string name, GUIStyle style)
        {
            if (!boss) return;
            float pw = BossPortrait.Width(boss);
            float w = Mathf.Min(720f, Screen.width - 80f - pw), x = (Screen.width - w + pw) * 0.5f, y = Screen.height - 86f;
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 6f);

            Color fill = new(0.85f, 0.12f, 0.1f), hot = default, nameColor = Color.white;
            string phase = null;
            if (boss.TryGetComponent(out DJBoss dj))
            {
                fill = new Color(1f, 0.2f, 0.55f);
                if (dj.Frenzied)
                {
                    phase = "FRENZY"; hot = new Color(0.3f, 0.85f, 1f, 0.4f + 0.5f * pulse);
                    fill = Color.Lerp(new Color(1f, 0.15f, 0.6f), new Color(0.3f, 0.85f, 1f), pulse); nameColor = new Color(0.6f, 0.95f, 1f);
                }
            }
            else if ((boss.TryGetComponent(out ShyBuffBoss shyBuff) && shyBuff.Frenzied && (phase = "FRENZY") != null)
                  || (boss.TryGetComponent(out GargoyleEnrage rage) && rage.Enraged && (phase = "ENRAGED") != null))
            {
                hot = new Color(1f, 0.45f, 0.1f, 0.4f + 0.5f * pulse);
                fill = Color.Lerp(new Color(0.95f, 0.3f, 0.05f), new Color(1f, 0.65f, 0.15f), pulse); nameColor = new Color(1f, 0.7f, 0.35f);
            }

            var old = GUI.color;
            BossPortrait.Draw(boss, new Rect(x, y, w, 18), hot);
            GUI.color = new Color(0, 0, 0, 0.7f);
            GUI.DrawTexture(new Rect(x - 3, y - 3, w + 6, 24), Texture2D.whiteTexture);
            GUI.color = fill;
            GUI.DrawTexture(new Rect(x, y, w * boss.Normalized, 18), Texture2D.whiteTexture);
            GUI.color = nameColor;
            Text(new Rect(x, y - 28, w, 26), phase != null ? name + "  -  " + phase : name, style);
            GUI.color = old;
        }
    }
}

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
    }
}

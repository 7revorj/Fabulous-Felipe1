using UnityEngine;

namespace Ghastly
{
    /// <summary>
    /// The blinking "GO" prompt after a room is cleared, pointed at where the player actually has to go: at the screen
    /// edge on the objective's side when it's off screen ("GO ▶" or "◀ GO", at its height), or bobbing over the spot
    /// itself ("GO ▼") when it's in view, like a door or a stair. Hidden once the player is there. Draw from OnGUI.
    /// </summary>
    public static class GoSign
    {
        static GUIStyle style;

        /// <param name="alpha">The level's fading GO value (blinks while above 0).</param>
        /// <param name="feet">The player's feet in world space.</param>
        /// <param name="target">Where to go: the next fight's trigger point or the exit.</param>
        /// <param name="tint">The level's GO colour (gold by default).</param>
        public static void Draw(float alpha, Vector2 feet, Vector2 target, Color? tint = null, float arrived = 1.5f)
        {
            if (alpha <= 0f) return;
            var cam = Camera.main;
            if (!cam || Vector2.Distance(feet, target) < arrived) return;
            float blink = Mathf.Repeat(Time.time * 2.5f, 1f) < 0.6f ? 1f : 0f;
            if (blink <= 0f) return;

            style ??= new GUIStyle(GUI.skin.label) { fontSize = 40, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            var col = tint ?? new Color(1f, 0.85f, 0.3f);
            col.a = Mathf.Clamp01(alpha);
            var shadow = new Color(0f, 0f, 0f, col.a * 0.7f);

            Vector3 vp = cam.WorldToViewportPoint(target);
            bool onScreen = vp.x > 0.06f && vp.x < 0.94f && vp.y > 0.08f && vp.y < 0.92f;
            float sh = Screen.height;
            Rect r; string text;
            if (onScreen)
            {
                // Over the spot itself, bobbing.
                Vector2 sp = cam.WorldToScreenPoint(target + Vector2.up * 2.2f);
                float bob = Mathf.Abs(Mathf.Sin(Time.time * 5f)) * 10f;
                r = new Rect(sp.x - 110f, sh - sp.y - 40f - bob, 220f, 60f);
                text = "GO\n▼";
                r.height = 100f;
            }
            else
            {
                // At the screen edge on the objective's side, at its height (kept on screen).
                bool right = target.x > feet.x;
                float y = Mathf.Clamp((1f - vp.y) * sh, sh * 0.25f, sh * 0.7f);
                r = right ? new Rect(Screen.width - 260f, y - 30f, 220f, 60f) : new Rect(40f, y - 30f, 220f, 60f);
                text = right ? "GO  ▶" : "◀  GO";
            }
            var old = GUI.color;
            GUI.color = shadow; GUI.Label(new Rect(r.x + 3f, r.y + 3f, r.width, r.height), text, style);
            GUI.color = col; GUI.Label(r, text, style);
            GUI.color = old;
        }
    }
}

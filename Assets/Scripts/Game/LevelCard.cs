using UnityEngine;

namespace Ghastly
{
    /// <summary>
    /// The "LEVEL 3 / THE BASEMENT" card. Levels count down to the finale: 3 the basement, 2 the dungeon,
    /// 1 the street. Shows by itself after a delay, or when a level script calls Show (after its intro).
    /// A framed pixel-art scene of the level sits above the title: Resources/UI/LevelCard_&lt;number&gt;
    /// (AgentScripts/UiArt.cs) unless the art field names another.
    /// </summary>
    public class LevelCard : MonoBehaviour
    {
        [SerializeField] int number = 3;
        [SerializeField] string title = "THE BASEMENT";
        [SerializeField] string subtitle = "";
        [Tooltip("Show by itself this long after the scene starts; below 0, wait for Show().")]
        [SerializeField] float autoDelay = -1f;
        [SerializeField] float hold = 2.6f;
        [Tooltip("The scene above the title; empty loads Resources/UI/LevelCard_<number>.")]
        [SerializeField] Texture2D art;

        float shownAt = -99f;
        GUIStyle numStyle, titleStyle, subStyle;

        public float Duration => hold + 1.4f;

        void Start()
        {
            if (!art) art = Resources.Load<Texture2D>("UI/LevelCard_" + number);
            if (autoDelay >= 0f) Invoke(nameof(Show), autoDelay);
        }

        public void Show() { shownAt = Time.time; Sfx.Play("title_toll", 0.4f, 1.1f, 0f); }

        void OnGUI()
        {
            float t = Time.time - shownAt;
            if (t < 0f || t > hold + 1.4f) return;
            float a = Mathf.Clamp01(t / 0.5f) * Mathf.Clamp01((hold + 1.4f - t) / 0.9f);
            numStyle ??= new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            titleStyle ??= new GUIStyle(numStyle);
            subStyle ??= new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Italic, alignment = TextAnchor.MiddleCenter };
            numStyle.fontSize = Mathf.RoundToInt(Screen.height / 26f);
            titleStyle.fontSize = Mathf.RoundToInt(Screen.height / 11f);
            subStyle.fontSize = Mathf.RoundToInt(Screen.height / 34f);

            float y = Screen.height * 0.3f;
            if (art)
            {
                // The scene drops in above the band as the card fades up.
                float ph = Mathf.Round(Screen.height * 0.2f), pw = Mathf.Round(ph * art.width / art.height);
                float drop = Mathf.Lerp(-Screen.height * 0.03f, 0f, 1f - Mathf.Pow(1f - Mathf.Clamp01(t / 0.6f), 3f));
                var pr = new Rect(Mathf.Round((Screen.width - pw) * 0.5f), Mathf.Round(y - Screen.height * 0.06f - ph + drop), pw, ph);
                GUI.color = new Color(0f, 0f, 0f, 0.6f * a);
                GUI.DrawTexture(new Rect(pr.x + 6, pr.y + 6, pr.width, pr.height), Texture2D.whiteTexture);
                GUI.color = new Color(1f, 1f, 1f, a);
                GUI.DrawTexture(pr, art, ScaleMode.StretchToFill, true);
            }
            // A dark band behind the text so it reads over fog and strobe.
            GUI.color = new Color(0f, 0f, 0f, 0.55f * a);
            GUI.DrawTexture(new Rect(0, y - Screen.height * 0.05f, Screen.width, Screen.height * 0.27f), Texture2D.whiteTexture);
            // The title tracks in a little as it appears.
            float spread = Mathf.Lerp(30f, 0f, Mathf.Clamp01(t / 0.8f));
            Label(new Rect(0, y, Screen.width, Screen.height * 0.05f), $"LEVEL {number}", numStyle, new Color(1f, 0.82f, 0.35f, a), 0f);
            Label(new Rect(-spread, y + Screen.height * 0.05f, Screen.width + spread * 2f, Screen.height * 0.11f), title, titleStyle, new Color(0.95f, 0.93f, 1f, a), 4f);
            if (!string.IsNullOrEmpty(subtitle))
                Label(new Rect(0, y + Screen.height * 0.165f, Screen.width, Screen.height * 0.04f), subtitle, subStyle, new Color(0.85f, 0.6f, 0.9f, a), 0f);
            GUI.color = Color.white;
        }

        static void Label(Rect r, string text, GUIStyle style, Color c, float shadow)
        {
            if (shadow > 0f)
            {
                GUI.color = new Color(0f, 0f, 0f, c.a * 0.85f);
                GUI.Label(new Rect(r.x + shadow, r.y + shadow, r.width, r.height), text, style);
            }
            GUI.color = c;
            GUI.Label(r, text, style);
        }
    }
}

using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace Ghastly
{
    /// <summary>The street's IMGUI HUD: player HP, boss bar and controls, and the ending card once the gargoyle is
    /// beaten (VICTORY, then a prompt back to the title screen).</summary>
    public class DebugHUD : MonoBehaviour
    {
        [SerializeField] WaveManager waves;
        [Tooltip("Scene the ending's 'press any button' goes back to.")]
        [SerializeField] string titleScene = "Title";
        [Tooltip("Seconds after the victory before the prompt appears (and input is accepted).")]
        [SerializeField] float promptDelay = 4f;

        GUIStyle label, big, endTitle, endSub, endPrompt;
        float victoryAt = -1f;
        bool leaving;

        void Update()
        {
            // The street's EndingCutscene owns the screen and the scene change; this card is only the fallback without one.
            if (waves == null || !waves.Victory || waves.InEnding || leaving) return;
            if (victoryAt < 0f) victoryAt = Time.time;
            if (Time.time - victoryAt < promptDelay || !AnyPressed()) return;
            leaving = true;
            Music.Stop(1f);
            SceneManager.LoadScene(titleScene);
        }

        static bool AnyPressed()
        {
            var k = Keyboard.current; var m = Mouse.current; var g = Gamepad.current;
            return (k != null && k.anyKey.wasPressedThisFrame && !k.rKey.wasPressedThisFrame)
                || (m != null && (m.leftButton.wasPressedThisFrame || m.rightButton.wasPressedThisFrame))
                || (g != null && (g.startButton.wasPressedThisFrame || g.buttonSouth.wasPressedThisFrame));
        }

        void OnGUI()
        {
            if (PauseMenu.IsOpen) return;   // IMGUI draws over UI Toolkit: keep the pause menu on top
            if (waves == null || waves.Player == null || waves.InEnding) return;
            label ??= new GUIStyle(GUI.skin.label) { fontSize = 18, normal = { textColor = Color.white } };
            big ??= new GUIStyle(label) { fontSize = 40, alignment = TextAnchor.MiddleCenter };

            Health p = waves.Player;
            // HP bar
            GUI.color = new Color(0, 0, 0, 0.6f);
            GUI.DrawTexture(new Rect(16, 16, 260, 22), Texture2D.whiteTexture);
            GUI.color = Color.Lerp(new Color(0.9f, 0.2f, 0.2f), new Color(0.3f, 0.9f, 0.4f), p.Normalized);
            GUI.DrawTexture(new Rect(18, 18, 256 * p.Normalized, 18), Texture2D.whiteTexture);
            GUI.color = Color.white;
            Hud.Text(new Rect(16, 40, 400, 26), $"HP {p.Current}/{p.Max}", label);
            Resurrection.DrawLives(286, 16);
            if (!waves.Victory) Hud.ControlsHint(label);

            Health boss = waves.Boss;
            if (boss != null && !boss.IsDead && !waves.InCutscene)
            {
                float pw = BossPortrait.Width(boss);
                float w = Mathf.Min(720f, Screen.width - 80f - pw), x = (Screen.width - w + pw) * 0.5f, y = Screen.height - 86f;
                bool enraged = boss.TryGetComponent(out GargoyleEnrage rage) && rage.Enraged;
                float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 6f);
                BossPortrait.Draw(boss, new Rect(x, y, w, 18), enraged ? new Color(1f, 0.45f, 0.1f, 0.4f + 0.5f * pulse) : default);
                GUI.color = new Color(0, 0, 0, 0.7f);
                GUI.DrawTexture(new Rect(x - 3, y - 3, w + 6, 24), Texture2D.whiteTexture);
                GUI.color = enraged ? Color.Lerp(new Color(0.95f, 0.3f, 0.05f), new Color(1f, 0.65f, 0.15f), pulse) : new Color(0.85f, 0.12f, 0.1f);
                GUI.DrawTexture(new Rect(x, y, w * boss.Normalized, 18), Texture2D.whiteTexture);
                GUI.color = enraged ? new Color(1f, 0.7f, 0.35f) : Color.white;
                string name = boss.GetComponent<MotoBoss>() ? MotoBoss.Title : "DEMON GARGOYLE";
                Hud.Text(new Rect(x, y - 28, w, 26), enraged ? name + "  -  ENRAGED" : name, label);
                GUI.color = Color.white;
            }

            if (!p.IsDead && waves.Victory) EndCard();   // (when he's down for good, FinishSequence shows GAME OVER)
        }

        // The ending: a gold VICTORY over a dark band like the level cards, the escape line, then the way back.
        void EndCard()
        {
            float t = victoryAt < 0f ? 0f : Time.time - victoryAt;
            float a = Mathf.Clamp01(t / 0.6f);
            endTitle ??= new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            endSub ??= new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Italic, alignment = TextAnchor.MiddleCenter };
            endPrompt ??= new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            endTitle.fontSize = Mathf.RoundToInt(Screen.height / 9f);
            endSub.fontSize = Mathf.RoundToInt(Screen.height / 30f);
            endPrompt.fontSize = Mathf.RoundToInt(Screen.height / 40f);

            float y = Screen.height * 0.22f, h = Screen.height;
            GUI.color = new Color(0f, 0f, 0f, 0.55f * a);
            GUI.DrawTexture(new Rect(0, y - h * 0.03f, Screen.width, h * 0.25f), Texture2D.whiteTexture);
            float spread = Mathf.Lerp(40f, 0f, Mathf.Clamp01(t / 0.8f));
            GUI.color = new Color(1f, 0.82f, 0.35f, a);
            Hud.Text(new Rect(-spread, y, Screen.width + spread * 2f, h * 0.12f), "VICTORY!", endTitle);
            GUI.color = new Color(0.95f, 0.7f, 0.95f, a);
            Hud.Text(new Rect(0, y + h * 0.13f, Screen.width, h * 0.05f), "Felipe escaped Madame Satan", endSub);
            if (t >= promptDelay && Mathf.Repeat(Time.time * 1.6f, 1f) < 0.7f)
            {
                GUI.color = new Color(1f, 1f, 1f, 0.9f);
                Hud.Text(new Rect(0, h * 0.8f, Screen.width, h * 0.05f), "Press any button to return to the title", endPrompt);
            }
            GUI.color = Color.white;
        }
    }
}

using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace Ghastly
{
    /// <summary>The street's ending card once the gargoyle is beaten (VICTORY, then a prompt back to the title screen),
    /// the fallback when the scene has no EndingCutscene.</summary>
    public class DebugHUD : MonoBehaviour
    {
        [SerializeField] StreetLevel waves;
        [Tooltip("Scene the ending's 'press any button' goes back to.")]
        [SerializeField] string titleScene = "Title";
        [Tooltip("Seconds after the victory before the prompt appears (and input is accepted).")]
        [SerializeField] float promptDelay = 4f;

        GUIStyle endTitle, endSub, endPrompt;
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
            // HP, lives, controls and the boss bar are the level's (LevelController); this only adds the end card.
            if (waves == null || waves.Player == null || waves.InEnding) return;
            if (!waves.Player.IsDead && waves.Victory) EndCard();   // (when he's down for good, FinishSequence shows GAME OVER)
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

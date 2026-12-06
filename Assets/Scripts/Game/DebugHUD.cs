using UnityEngine;

namespace Ghastly
{
    /// <summary>Placeholder HUD drawn with IMGUI: player HP, wave, and controls. Replace with real UI later.</summary>
    public class DebugHUD : MonoBehaviour
    {
        [SerializeField] WaveManager waves;

        GUIStyle label, big;

        void OnGUI()
        {
            if (waves == null || waves.Player == null) return;
            label ??= new GUIStyle(GUI.skin.label) { fontSize = 18, normal = { textColor = Color.white } };
            big ??= new GUIStyle(label) { fontSize = 40, alignment = TextAnchor.MiddleCenter };

            Health p = waves.Player;
            // HP bar
            GUI.color = new Color(0, 0, 0, 0.6f);
            GUI.DrawTexture(new Rect(16, 16, 260, 22), Texture2D.whiteTexture);
            GUI.color = Color.Lerp(new Color(0.9f, 0.2f, 0.2f), new Color(0.3f, 0.9f, 0.4f), p.Normalized);
            GUI.DrawTexture(new Rect(18, 18, 256 * p.Normalized, 18), Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(new Rect(16, 40, 400, 26), $"HP {p.Current}/{p.Max}    Wave {waves.Wave}    Enemies {waves.EnemiesAlive}", label);
            GUI.Label(new Rect(16, Screen.height - 34, 900, 26),
                "WASD move · Left Click blow a kiss · Right Click bubble gum · J combo (3 hits) · Space dash · R restart", label);

            Health boss = waves.Boss;
            if (boss != null && !boss.IsDead && !waves.InCutscene)
            {
                float w = Mathf.Min(720f, Screen.width - 80f), x = (Screen.width - w) * 0.5f, y = Screen.height - 86f;
                GUI.color = new Color(0, 0, 0, 0.7f);
                GUI.DrawTexture(new Rect(x - 3, y - 3, w + 6, 24), Texture2D.whiteTexture);
                bool enraged = boss.TryGetComponent(out GargoyleEnrage rage) && rage.Enraged;
                float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 6f);
                GUI.color = enraged ? Color.Lerp(new Color(0.95f, 0.3f, 0.05f), new Color(1f, 0.65f, 0.15f), pulse) : new Color(0.85f, 0.12f, 0.1f);
                GUI.DrawTexture(new Rect(x, y, w * boss.Normalized, 18), Texture2D.whiteTexture);
                GUI.color = enraged ? new Color(1f, 0.7f, 0.35f) : Color.white;
                GUI.Label(new Rect(x, y - 28, w, 26), enraged ? "DEMON GARGOYLE  -  ENRAGED" : "DEMON GARGOYLE", label);
                GUI.color = Color.white;
            }

            if (p.IsDead)
                GUI.Label(new Rect(0, 0, Screen.width, Screen.height), "K.O.", big);
            else if (waves.Victory)
                GUI.Label(new Rect(0, Screen.height * 0.25f, Screen.width, 60), "VICTORY!", big);
            else if (waves.BetweenWaves && !waves.InCutscene && waves.Boss == null && !ManholeEntrance.Busy)
            {
                bool final = waves.BossAfterWave > 0 && waves.Wave + 1 == waves.BossAfterWave;
                GUI.Label(new Rect(0, Screen.height * 0.25f, Screen.width, 60), final ? $"Wave {waves.Wave + 1} - Final Wave" : $"Wave {waves.Wave + 1}", big);
            }
        }
    }
}

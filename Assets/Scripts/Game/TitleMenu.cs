using UnityEngine;

namespace Ghastly
{
    /// <summary>
    /// The title screen's menu, opened by PRESS START: CONTINUE (the last level played), NEW GAME, LEVEL SELECT (levels
    /// reached so far, see <see cref="Progress"/>), OPTIONS and QUIT. Sits low on the screen under the logo. Esc / B on
    /// the first page closes it back to PRESS START. Added by <see cref="TitleScreen"/>; drawn by <see cref="Menu"/>.
    /// </summary>
    public class TitleMenu : MonoBehaviour
    {
        TitleScreen title;
        Menu menu;
        int closedFrame = -10;

        public bool IsOpen => menu != null && menu.Page != null;
        /// <summary>Open, or closed this frame (so the Esc that closed it doesn't count as PRESS START).</summary>
        public bool Busy => IsOpen || closedFrame == Time.frameCount;
        public Menu Menu => menu;

        public void Init(TitleScreen owner)
        {
            title = owner;
            menu = new Menu(transform, "TitleMenuPanel") { LowOnScreen = true, NoBackdrop = true };
        }

        public void Open() => menu.Reset(MainPage());

        public void Close()
        {
            menu.Close();
            closedFrame = Time.frameCount;
        }

        void Update() => menu?.Tick();

        MenuPage MainPage()
        {
            var p = new MenuPage(null);
            int last = Progress.Last;
            if (last >= 0 && last < Progress.Levels.Length)
                p.Add("CONTINUE", () => Begin(Progress.Levels[last].scene));
            p.Add("NEW GAME", () => Begin(title.GameScene));
            if (Progress.Reached >= 1) p.Add("LEVEL SELECT", () => menu.Open(LevelPage()));
            p.Add("OPTIONS", () => menu.Open(OptionsPage.Build(menu.Pop)));
            if (Application.platform != RuntimePlatform.WebGLPlayer) p.Add("QUIT", Quit);
            p.Back = () => { Close(); title.MenuClosed(); };
            return p;
        }

        MenuPage LevelPage()
        {
            var p = new MenuPage("LEVEL SELECT");
            for (int i = 0; i <= Mathf.Min(Progress.Reached, Progress.Levels.Length - 1); i++)
            {
                var level = Progress.Levels[i];
                p.Add($"{i + 1}. {level.title}", () => Begin(level.scene));
            }
            p.Add("BACK", menu.Pop);
            return p;
        }

        void Begin(string scene)
        {
            Close();
            title.Begin(scene);
        }

        static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}

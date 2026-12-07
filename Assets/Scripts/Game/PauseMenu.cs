using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace Ghastly
{
    /// <summary>
    /// The pause menu: Esc or the gamepad's Start in any level (Progress.Levels) freezes the game (time, and every sound
    /// but the music and the menu's own) under
    /// RESUME / RESTART LEVEL / OPTIONS / QUIT TO TITLE. It also pauses when the game window loses focus. Not during
    /// the K.O. or GAME OVER finishes. Made at startup by GameSettings and kept across scenes; drawn by <see cref="Menu"/>.
    /// Gameplay input that would leak through (Felipe's attacks, dialogue advancing) checks <see cref="Blocking"/>.
    /// </summary>
    public class PauseMenu : MonoBehaviour
    {
        static PauseMenu instance;

        Menu menu;
        bool open;
        int closedFrame = -10;
        float resumeScale = 1f;
        FinishSequence finish;
        bool finishLooked;

        public static bool IsOpen => instance && instance.open;
        /// <summary>The menu is up, or closed this frame or the last (so the press that closed it doesn't also attack).</summary>
        public static bool Blocking => instance && (instance.open || Time.frameCount - instance.closedFrame <= 1);
        /// <summary>The live menu, for checks from tests or eval.</summary>
        public static Menu Current => instance ? instance.menu : null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => instance = null;

        public static void Ensure()
        {
            if (instance) return;
            var go = new GameObject("[PauseMenu]");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<PauseMenu>();
        }

        void Awake()
        {
            menu = new Menu(transform, "PauseMenuPanel");
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        void OnDestroy() => SceneManager.sceneLoaded -= OnSceneLoaded;

        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (open) Close();
            finish = null; finishLooked = false;
        }

        bool CanPause()
        {
            if (!Progress.IsLevel(SceneManager.GetActiveScene().name)) return false;
            if (!finishLooked) { finish = FindAnyObjectByType<FinishSequence>(); finishLooked = true; }
            return !(finish && finish.Playing);
        }

        static bool TogglePressed()
        {
            var k = Keyboard.current; var g = Gamepad.current;
            return (k != null && k.escapeKey.wasPressedThisFrame) || (g != null && g.startButton.wasPressedThisFrame);
        }

        void Update()
        {
            if (!open)
            {
                if (TogglePressed() && CanPause()) Open();
                return;
            }
            var g = Gamepad.current;
            if (g != null && g.startButton.wasPressedThisFrame) { Close(); return; }
            menu.Tick();   // Esc / B is Back, which on the first page resumes
        }

        void LateUpdate()
        {
            // Hit-stop or slow motion may set the time scale while the menu is up: keep it frozen, and resume to theirs.
            if (open && Time.timeScale != 0f) { resumeScale = Time.timeScale; Time.timeScale = 0f; }
        }

        void OnApplicationFocus(bool focused)
        {
            if (!focused && !open && !Application.isEditor && CanPause()) Open();
        }

        public void Open()
        {
            open = true;
            resumeScale = Time.timeScale;
            Time.timeScale = 0f;
            AudioListener.pause = true;
            menu.Reset(MainPage());
            Sfx.Play("title_swish", 0.35f, 1f, 0f);
        }

        public void Close()
        {
            if (!open) return;
            open = false;
            closedFrame = Time.frameCount;
            Time.timeScale = resumeScale;
            AudioListener.pause = false;
            menu.Close();
        }

        MenuPage MainPage()
        {
            var p = new MenuPage("PAUSED");
            p.Add("RESUME", Close);
            p.Add("RESTART LEVEL", () => menu.Open(Confirm("RESTART LEVEL?", Restart)));
            p.Add("OPTIONS", () => menu.Open(OptionsPage.Build(menu.Pop)));
            p.Add("QUIT TO TITLE", () => menu.Open(Confirm("QUIT TO TITLE?", QuitToTitle)));
            p.Back = Close;
            return p;
        }

        MenuPage Confirm(string question, System.Action yes)
        {
            var p = new MenuPage(question);
            p.Add("NO", menu.Pop);
            p.Add("YES", yes);
            return p;
        }

        void Leave()
        {
            open = false;
            closedFrame = Time.frameCount;
            menu.Close();
            Time.timeScale = 1f;
            AudioListener.pause = false;
            Sfx.StopAll();
        }

        void Restart()
        {
            Leave();
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }

        void QuitToTitle()
        {
            Leave();
            Music.Stop(0.4f);
            SceneManager.LoadScene("Title");
        }
    }
}

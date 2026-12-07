using UnityEngine;
using UnityEngine.SceneManagement;

namespace Ghastly
{
    /// <summary>
    /// Saved progress, in PlayerPrefs: the furthest level Felipe has reached (unlocked in the title's LEVEL SELECT),
    /// the last level he was in (CONTINUE) and whether the game has been finished. A level counts as reached as soon
    /// as its scene loads. Continuing or picking a level starts it fresh, with full lives.
    /// </summary>
    public static class Progress
    {
        public struct Level
        {
            public string scene, title;
            public Level(string scene, string title) { this.scene = scene; this.title = title; }
        }

        /// <summary>The levels in play order (scene names as in the build settings).</summary>
        public static readonly Level[] Levels =
        {
            new("Manor", "THE DARK MANOR"),
            new("Basement", "THE BASEMENT"),
            new("Dungeon", "THE DUNGEON"),
            new("Brawler", "THE STREET"),
        };

        const string ReachedKey = "progress.reached", LastKey = "progress.last", FinishedKey = "progress.finished";
        static bool hooked;

        /// <summary>Index of the furthest level reached, or -1 for none.</summary>
        public static int Reached => PlayerPrefs.GetInt(ReachedKey, -1);
        /// <summary>Index of the level the player was last in, or -1 for none.</summary>
        public static int Last => PlayerPrefs.GetInt(LastKey, -1);
        public static bool Finished => PlayerPrefs.GetInt(FinishedKey, 0) == 1;

        public static int IndexOf(string scene)
        {
            for (int i = 0; i < Levels.Length; i++) if (Levels[i].scene == scene) return i;
            return -1;
        }

        /// <summary>Whether the scene is one of the playable levels (the pause menu only works in these).</summary>
        public static bool IsLevel(string scene) => IndexOf(scene) >= 0;

        public static void Hook()
        {
            if (hooked) return;
            hooked = true;
            SceneManager.sceneLoaded += (scene, _) => Record(scene.name);
        }

        static void Record(string scene)
        {
            int i = IndexOf(scene);
            if (i >= 0)
            {
                if (i > Reached) PlayerPrefs.SetInt(ReachedKey, i);
                PlayerPrefs.SetInt(LastKey, i);
                PlayerPrefs.Save();
            }
            else if (scene == "Ending")
            {
                PlayerPrefs.SetInt(FinishedKey, 1);
                PlayerPrefs.SetInt(ReachedKey, Levels.Length - 1);
                PlayerPrefs.Save();
            }
        }

        /// <summary>Forget everything (for testing).</summary>
        public static void Clear()
        {
            PlayerPrefs.DeleteKey(ReachedKey); PlayerPrefs.DeleteKey(LastKey); PlayerPrefs.DeleteKey(FinishedKey);
            PlayerPrefs.Save();
        }
    }
}

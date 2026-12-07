using UnityEditor;

namespace Ghastly.EditorTools
{
    /// <summary>
    /// Holds script reloads until Play mode ends, so saving a script (or a merge landing in the project) mid-session
    /// never hot-reloads the running game. A hot reload drops every field Unity can't serialize (dictionaries, queues,
    /// arrays of plain structs), which left HeelySparks, ManorAtmosphere and others throwing every frame. Same effect as
    /// Preferences > General > Script Changes While Playing = Recompile After Finished Playing, but for this project
    /// only and for everyone who opens it. Editor only; nothing ships.
    /// </summary>
    [InitializeOnLoad]
    static class PlayModeReloadGuard
    {
        static bool locked;

        static PlayModeReloadGuard()
        {
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            if (EditorApplication.isPlayingOrWillChangePlaymode) Lock();
        }

        static void OnPlayModeChanged(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.ExitingEditMode || change == PlayModeStateChange.EnteredPlayMode) Lock();
            else if (change == PlayModeStateChange.EnteredEditMode) Unlock();
        }

        static void Lock()
        {
            if (locked) return;
            locked = true;
            EditorApplication.LockReloadAssemblies();
        }

        static void Unlock()
        {
            if (!locked) return;
            locked = false;
            EditorApplication.UnlockReloadAssemblies();   // anything held back now compiles and reloads
        }
    }
}

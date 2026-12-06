using Ghastly; using UnityEngine; using System.Reflection;
// args via env-less trick: the target text is read from a file next to this one
string want = System.IO.File.ReadAllText("AgentScripts/_dialogueTest/want.txt").Trim();
T F<T>(object o, string n) => (T)typeof(DialogueBox).GetField(n, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(o);
float t0 = Time.realtimeSinceStartup; DialogueBox hit = null;
await Wait.Until(() => {
    foreach (var b in Object.FindObjectsByType<DialogueBox>(FindObjectsSortMode.None))
    {
        string tx = F<string>(b, "text");
        if (b.Showing && tx == want && F<int>(b, "shown") >= tx.Length) { hit = b; return true; }
    }
    return Time.realtimeSinceStartup - t0 > 75f;
}, 80000, 16);
if (!hit) return $"TIMEOUT waiting for '{want}' after {Time.realtimeSinceStartup - t0:F1}s";
return $"'{want}' fully typed after {Time.realtimeSinceStartup - t0:F1}s on {hit.gameObject.name}; speaker '{F<string>(hit, "speaker")}', narrating {F<bool>(hit, "narrating")}, faces {F<System.Collections.IList>(hit, "faces").Count}";

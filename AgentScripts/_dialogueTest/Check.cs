using Ghastly; using UnityEngine; using UnityEditor; using System.Reflection;
var s = UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene();
var a = Object.FindAnyObjectByType<MotoAmbush>();
var e = Object.FindAnyObjectByType<EndingCutscene>();
Sprite F(object o, string n) => o == null ? null : (Sprite)o.GetType().GetField(n, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(o);
return $"scene {s.path} dirty {s.isDirty}; ambush {(a ? "yes" : "no")} portrait {F(a, "felipePortrait")}; ending {(e ? "yes" : "no")} portrait {F(e, "felipePortrait")}";

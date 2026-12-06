using Ghastly; using UnityEngine; using System.Reflection;
var a = Object.FindAnyObjectByType<MotoAmbush>();
T F<T>(string n) => (T)typeof(MotoAmbush).GetField(n, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(a);
float t0 = Time.realtimeSinceStartup;
await Wait.Until(() => { var moto = Object.FindAnyObjectByType<MotoBoss>(); var intro = Object.FindAnyObjectByType<BossIntro>(); return (moto && moto.Active && Mathf.Abs(moto.transform.position.x - GameObject.FindWithTag("Player").transform.position.x) < 2.5f && F<float>("titleAlpha") <= 0f) || Time.realtimeSinceStartup - t0 > 40f; }, 45000, 16);
var m = Object.FindAnyObjectByType<MotoBoss>();
var p = GameObject.FindWithTag("Player");
return $"Pass after {Time.realtimeSinceStartup - t0:F1}s; moto {(m ? m.transform.position.ToString() : "gone")} phone {(m && m.HasPhone)}; felipe {p.transform.position} hp {p.GetComponent<Health>().Current}";

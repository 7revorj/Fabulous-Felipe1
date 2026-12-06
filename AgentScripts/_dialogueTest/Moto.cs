var m = Object.FindAnyObjectByType<Ghastly.MotoBoss>(); var p = GameObject.FindWithTag("Player");
var f = typeof(Ghastly.MotoBoss).GetField("passes", System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance);
return $"t {Time.time:F1} moto {(m ? m.transform.position.ToString() : "none")} active {(m && m.Active)} passes {(m ? f.GetValue(m) : "-")} phone {(m && m.HasPhone)} felipe {p.transform.position}";

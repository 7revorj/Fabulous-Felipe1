using System.Linq;
using System.Threading.Tasks;
using Ghastly;
using UnityEditor;
using UnityEngine;

// Play-mode check for the new enemies (run in Play Mode on a level scene): spawns one beside Felipe, lets it fight for a
// few seconds and reports what it did. Leaves no objects behind.
//   NewEnemiesProbe.Run("Bouncer")
public static class NewEnemiesProbe
{
    public static string Open(string scene)
    {
        UnityEditor.SceneManagement.EditorSceneManager.OpenScene($"Assets/Scenes/{scene}.unity");
        return UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene().name;
    }

    public static async Task<string> Ready()
    {
        float until = Time.realtimeSinceStartup + 60f;
        while (Time.realtimeSinceStartup < until && !(EditorApplication.isPlaying && GameObject.FindWithTag("Player")))
            await Task.Delay(200);
        await Task.Delay(4000);   // let the opening settle
        return $"playing={EditorApplication.isPlaying} t={Time.time:0.0}";
    }

    public static async Task<string> Run(string who)
    {
        if (!Application.isPlaying) return "not in play mode";
        var player = GameObject.FindWithTag("Player");
        if (!player) return "no player";
        var ph = player.GetComponent<Health>();
        if (ph.IsDead) ph.Revive(); else ph.Heal(9999);
        ph.Immune = false;
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Prefabs/OsCaras/{who}.prefab");
        Vector2 at = (Vector2)player.transform.position + new Vector2(who == "Bouncer" ? 1.6f : 4.5f, 0.1f);
        var e = Object.Instantiate(prefab, at, Quaternion.identity);
        var anim = e.GetComponentInChildren<Animator>();
        var mover = e.GetComponent<TopDownMover>();
        var attacker = e.GetComponent<MeleeAttacker>();
        var grab = e.GetComponent<GrabThrow>();
        int attacks = 0, hits = 0, held = 0, evades = 0, hexes = 0, startHp = ph.Current;
        float maxSpeed = 0f, minDist = 99f, maxDist = 0f;
        attacker.AttackStarted += _ => attacks++;
        attacker.Hit += _ => hits++;
        var states = new System.Collections.Generic.HashSet<string>();
        bool wasDashing = false;
        float t0 = Time.time;
        while (Time.time - t0 < 7f && e)
        {
            await Task.Yield();
            if (!e) break;
            // Rush the cultist halfway through, to see him evade.
            if (who == "Cultist" && Time.time - t0 > 3.5f && Time.time - t0 < 3.6f)
                player.GetComponent<Rigidbody2D>().position = (Vector2)e.transform.position + new Vector2(-1.2f, 0f);
            var st = anim.GetCurrentAnimatorStateInfo(0);
            foreach (var n in new[] { "Idle", "Walk", "Run", "Attack", "Hurt", "Die", "Hold", "Throw", "Celebrate" })
                if (st.IsName(n)) states.Add(n);
            if (grab && grab.IsHolding) held++;
            if (mover.IsDashing && !wasDashing) evades++;
            wasDashing = mover.IsDashing;
            maxSpeed = Mathf.Max(maxSpeed, mover.Velocity.magnitude);
            float d = Vector2.Distance(e.transform.position, player.transform.position);
            minDist = Mathf.Min(minDist, d); maxDist = Mathf.Max(maxDist, d);
            hexes = Mathf.Max(hexes, Object.FindObjectsByType<Projectile>().Count(p => p.name.StartsWith("Hex")));
        }
        int damage = startHp - ph.Current;
        // Then knock it out to see the K.O.
        var eh = e ? e.GetComponent<Health>() : null;
        if (eh) eh.TakeDamage(new DamageInfo { Amount = 9999, Knockback = Vector2.right * 3f, HitStun = 0.3f, Source = player });
        await Task.Delay(300);
        if (e) { var st = anim.GetCurrentAnimatorStateInfo(0); if (st.IsName("Die")) states.Add("Die"); }
        if (e) Object.Destroy(e);
        ph.Heal(9999);
        return $"{who}: attacks={attacks} hits={hits} heldFrames={held} evades={evades} hexesInAir={hexes} dmgToFelipe={damage} " +
               $"maxSpeed={maxSpeed:0.0} dist={minDist:0.0}..{maxDist:0.0} states=[{string.Join(",", states)}]";
    }
}

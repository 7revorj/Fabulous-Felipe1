using System;
using UnityEngine;

namespace Ghastly
{
    public enum Team { Player, Enemy, Neutral }

    /// <summary>Everything a hit carries: how much it hurts and how it moves the target.</summary>
    public struct DamageInfo
    {
        public int Amount;
        public Vector2 Knockback;   // velocity applied to the target
        public float HitStun;       // seconds the target loses control
        public GameObject Source;
    }

    /// <summary>Hit points, team, invulnerability and death for any combatant.</summary>
    public class Health : MonoBehaviour
    {
        [SerializeField] int maxHealth = 100;
        [SerializeField] Team team = Team.Neutral;
        [Tooltip("Invulnerability granted after every hit taken.")]
        [SerializeField] float invulnerableAfterHit = 0f;
        [Tooltip("Bosses: hits still hurt but don't interrupt attacks, stagger or knock back far.")]
        [SerializeField] bool superArmor;

        public int Max => maxHealth;
        public int Current { get; private set; }
        public Team Team => team;
        public bool IsDead => Current <= 0;
        public bool HasSuperArmor => superArmor;
        public bool IsInvulnerable => Immune || Shielded || Time.time < invulnerableUntil;
        /// <summary>Can't be hurt, without the invulnerability blink (e.g. a boss mid phase-change).</summary>
        public bool Immune { get; set; }
        /// <summary>
        /// Can't be hurt for a while thanks to a power-up (Disco Fever). Kept apart from Immune, which cutscenes
        /// switch on and off, so neither cancels the other. No blink: the power-up has its own look.
        /// </summary>
        public bool Shielded => Time.time < shieldedUntil;
        public float ShieldLeft => Mathf.Max(0f, shieldedUntil - Time.time);
        /// <summary>Shield for this many seconds from now (a second pickup restarts the clock).</summary>
        public void Shield(float seconds) => shieldedUntil = Time.time + seconds;
        public float Normalized => maxHealth > 0 ? (float)Current / maxHealth : 0f;

        public event Action<DamageInfo> Damaged;
        public event Action<int, int> Changed;   // current, max
        public event Action Died;

        float invulnerableUntil, shieldedUntil = -1f;

        void Awake() => Current = maxHealth;

        public bool CanBeHitBy(Team attacker) =>
            !IsDead && !IsInvulnerable && (attacker == Team.Neutral || attacker != team);

        public bool TakeDamage(DamageInfo info)
        {
            if (IsDead || IsInvulnerable) return false;

            Current = Mathf.Max(0, Current - info.Amount);
            if (invulnerableAfterHit > 0f) SetInvulnerable(invulnerableAfterHit);

            Damaged?.Invoke(info);
            Changed?.Invoke(Current, maxHealth);
            if (Current == 0)
            {
                Sfx.Play(team == Team.Player ? "player_die" : superArmor ? "boss_die" : "enemy_die");
                if (team != Team.Player) Sfx.Play("oof_" + UnityEngine.Random.Range(0, 3), 1f, superArmor ? 0.6f : 0.85f, 0.05f);
            }
            else if (team == Team.Player) Sfx.Play("hurt", 0.9f);
            else Sfx.Play("oof_" + UnityEngine.Random.Range(0, 3), 0.9f, superArmor ? 0.6f : 1f, 0.08f);   // a grunt; the boss's is deeper
            if (Current == 0) Died?.Invoke();
            return true;
        }

        public void Heal(int amount)
        {
            if (IsDead) return;
            Current = Mathf.Min(maxHealth, Current + amount);
            Changed?.Invoke(Current, maxHealth);
        }

        /// <summary>Bring a dead character back at full health (e.g. Felipe's resurrection), untouchable for a moment.</summary>
        public void Revive(float graceSeconds = 0f)
        {
            Current = maxHealth;
            if (graceSeconds > 0f) SetInvulnerable(graceSeconds);
            Changed?.Invoke(Current, maxHealth);
        }

        public void SetInvulnerable(float seconds) =>
            invulnerableUntil = Mathf.Max(invulnerableUntil, Time.time + seconds);
    }
}

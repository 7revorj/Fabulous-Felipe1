using UnityEngine;

namespace Ghastly
{
    /// <summary>
    /// The ghost's tricks, alongside EnemyBrain:
    /// - always a little see-through, and hovers with a slow bob;
    /// - every few seconds it phases out: fades almost invisible, can't be hurt (Health.Immune) and drifts in faster;
    /// - it snaps back solid the moment it starts an attack, so the lunge is always seen coming (and can be punished);
    /// - on death it dissolves instead of leaving a body.
    /// Alpha is applied in LateUpdate, after HitFlash resets it each Update.
    /// </summary>
    [RequireComponent(typeof(Health), typeof(TopDownMover))]
    public class GhostPhase : MonoBehaviour
    {
        [SerializeField] SpriteRenderer body;
        [SerializeField] Transform bobber;
        [Header("Look")]
        [SerializeField, Range(0f, 1f)] float baseAlpha = 0.8f;
        [SerializeField, Range(0f, 1f)] float phasedAlpha = 0.12f;
        [SerializeField] float bobHeight = 0.07f;
        [SerializeField] float bobSpeed = 3f;
        [Header("Phasing")]
        [SerializeField] Vector2 phaseEvery = new(3.5f, 6f);
        [SerializeField] float phaseDuration = 1.6f;
        [SerializeField] float fadeTime = 0.25f;
        [SerializeField] float phasedSpeed = 1.5f;
        [Header("Death")]
        [SerializeField] float dissolveDelay = 0.35f;
        [SerializeField] float dissolveTime = 0.5f;

        Health health;
        TopDownMover mover;
        MeleeAttacker attacker;
        EnemyBrain brain;
        Vector3 bobBase;
        float bobPhase, alpha, nextPhaseAt, phasedUntil = -1f, diedAt = -1f;
        bool phased;

        public bool IsPhased => phased;

        void Awake()
        {
            health = GetComponent<Health>();
            mover = GetComponent<TopDownMover>();
            attacker = GetComponent<MeleeAttacker>();
            brain = GetComponent<EnemyBrain>();
            if (!body) body = GetComponentInChildren<SpriteRenderer>();
            if (!bobber && body) bobber = body.transform;
            if (bobber) bobBase = bobber.localPosition;
            bobPhase = Random.value * Mathf.PI * 2f;
            alpha = baseAlpha;
            nextPhaseAt = Time.time + Random.Range(phaseEvery.x, phaseEvery.y) * 0.6f;
            if (attacker) attacker.AttackStarted += _ => Materialize();
            health.Damaged += _ => nextPhaseAt = Mathf.Max(nextPhaseAt, Time.time + 1f);   // a hit knocks it out of rhythm
            health.Died += () => { Materialize(); diedAt = Time.time; };
        }

        void OnDisable() => Materialize(false);

        void Update()
        {
            if (diedAt >= 0f) return;
            if (!phased && Time.time >= nextPhaseAt) TryPhase();
            else if (phased && Time.time >= phasedUntil) Materialize();
        }

        void TryPhase()
        {
            // Not while paused (walking in from off-screen, grabbed, cutscenes): whoever paused it owns Immune and speed.
            if (health.IsDead || (brain && brain.Paused) || mover.IsStunned || mover.IsDashing || (attacker && attacker.IsAttacking))
            {
                nextPhaseAt = Time.time + 0.5f;
                return;
            }
            phased = true;
            phasedUntil = Time.time + phaseDuration;
            health.Immune = true;
            mover.SpeedMultiplier = phasedSpeed;
            Sfx.Play("candle_snuff", 0.5f, 0.6f);
        }

        void Materialize(bool sound = true)
        {
            if (!phased) return;
            phased = false;
            health.Immune = false;
            if (mover) mover.SpeedMultiplier = 1f;
            nextPhaseAt = Time.time + Random.Range(phaseEvery.x, phaseEvery.y);
            if (sound) Sfx.Play("dash", 0.35f, 0.6f);
        }

        void LateUpdate()
        {
            if (!body) return;
            float want = phased ? phasedAlpha : baseAlpha;
            if (diedAt >= 0f)
                want = baseAlpha * (1f - Mathf.Clamp01((Time.time - diedAt - dissolveDelay) / dissolveTime));
            alpha = Mathf.MoveTowards(alpha, want, Time.deltaTime / Mathf.Max(0.01f, fadeTime));
            if (diedAt >= 0f) alpha = Mathf.Min(alpha, want);
            var c = body.color;
            c.a = Mathf.Min(c.a, alpha);   // keeps HitFlash's invulnerability blink
            body.color = c;

            // Hover; settles to the floor once it's down.
            if (bobber)
            {
                float h = diedAt >= 0f ? 0f : (Mathf.Sin(Time.time * bobSpeed + bobPhase) * 0.5f + 0.5f) * bobHeight;
                bobber.localPosition = bobBase + Vector3.up * h;
            }
        }
    }
}

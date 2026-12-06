using UnityEngine;

namespace Ghastly
{
    /// <summary>
    /// A swift skirmisher's sidestep: when the player closes in (or starts a swing nearby), dart away on a diagonal,
    /// off the player's lane, so the enemy keeps its distance. Works alongside EnemyBrain; skipped while attacking,
    /// stunned or dead, and only once per cooldown.
    /// </summary>
    [RequireComponent(typeof(TopDownMover))]
    public class Evade : MonoBehaviour
    {
        [Tooltip("Evade when the player is closer than this.")]
        [SerializeField] float triggerRange = 2.4f;
        [Tooltip("Also evade a player swing that starts within this distance.")]
        [SerializeField] float swingRange = 3f;
        [SerializeField] float speed = 13f;
        [SerializeField] float duration = 0.2f;
        [SerializeField] float cooldown = 1.4f;
        [Tooltip("Optional puff left behind where the dodge started.")]
        [SerializeField] GameObject puff;

        TopDownMover mover;
        MeleeAttacker attacker;
        Health health;
        Transform player;
        MeleeAttacker playerAttacker;
        float readyAt;

        void Awake()
        {
            mover = GetComponent<TopDownMover>();
            attacker = GetComponent<MeleeAttacker>();
            health = GetComponent<Health>();
        }

        void Start()
        {
            var p = GameObject.FindWithTag("Player");
            if (!p) return;
            player = p.transform;
            if (p.TryGetComponent(out playerAttacker)) playerAttacker.AttackStarted += OnPlayerSwing;
            readyAt = Time.time + cooldown * 0.5f;
        }

        void OnDestroy()
        {
            if (playerAttacker) playerAttacker.AttackStarted -= OnPlayerSwing;
        }

        void OnPlayerSwing(AttackData _)
        {
            if (player && ((Vector2)(transform.position - player.position)).magnitude < swingRange) TryEvade();
        }

        void Update()
        {
            if (player && ((Vector2)(transform.position - player.position)).magnitude < triggerRange) TryEvade();
        }

        void TryEvade()
        {
            if (!player || Time.time < readyAt || !enabled) return;
            if (health && health.IsDead) return;
            if (mover.IsStunned || mover.IsDashing || (attacker && attacker.IsAttacking)) return;

            Vector2 away = transform.position - player.position;
            if (away.sqrMagnitude < 0.0001f) away = Random.value < 0.5f ? Vector2.left : Vector2.right;
            away.Normalize();
            // Break the lane: angle up or down, whichever has more room on screen (biased away from the player's row).
            float vertical = Mathf.Abs(away.y) > 0.2f ? Mathf.Sign(away.y) : (Random.value < 0.5f ? -1f : 1f);
            Vector2 dir = new Vector2(Mathf.Sign(away.x == 0f ? 1f : away.x), vertical * 0.75f).normalized;

            if (puff) Instantiate(puff, transform.position, Quaternion.identity);
            mover.Dash(dir, speed, duration);
            mover.FaceTowards(new Vector2(-dir.x, 0f));   // keep eyes on the player while backing off
            Sfx.Play("dash", 0.45f, 1.25f);
            readyAt = Time.time + cooldown;
        }
    }
}

using System.Collections;
using UnityEngine;

namespace Ghastly
{
    /// <summary>
    /// Shy LeBuff, boss of the dungeon. The fighting is done by the usual parts (EnemyBrain, a pistol on MeleeAttacker,
    /// a LeapAttack for jumping out of the dark); this adds his voice and his second phase. When his health drops to the
    /// threshold he finishes what he's doing, plants his feet and screams (shoving Felipe back), and comes back in a
    /// frenzy: red in the face, faster on his feet, shooting and leaping far more often.
    /// Built by AgentScripts/ShyBuffBossSetup.cs.
    /// </summary>
    [RequireComponent(typeof(Health), typeof(EnemyBrain))]
    public class ShyBuffBoss : MonoBehaviour
    {
        [SerializeField, Range(0f, 1f)] float threshold = 0.5f;
        [SerializeField] string frenzyShout = "JUST DO IT!!";
        [Tooltip("Voice clip in Resources/Sfx for the frenzy shout. If it is there it plays over a quieter roar; if not, just the roar.")]
        [SerializeField] string frenzyVoice = "shybuff_just_do_it";
        [SerializeField] float shoutTime = 1.5f;
        [SerializeField] Color frenzyTint = new(1f, 0.68f, 0.62f);
        [SerializeField] float frenzySpeed = 1.35f;
        [Tooltip("Multiplies the rest between shots and between leaps once in a frenzy.")]
        [SerializeField] float frenzyCooldown = 0.55f;
        [SerializeField] float shoveRadius = 3.5f;
        [SerializeField] float shoveSpeed = 11f;
        [Tooltip("Where speech is drawn, above his root.")]
        [SerializeField] float speechHeight = 2.5f;

        public bool Frenzied { get; private set; }
        public bool Transforming { get; private set; }

        Health health;
        EnemyBrain brain;
        TopDownMover mover;
        MeleeAttacker attacker;
        LeapAttack leap;
        HitFlash flash;
        CharacterAnimator anim;
        CameraFollow cam;

        string speech;
        float speechUntil, speechStart;
        GUIStyle speechStyle;

        void Awake()
        {
            health = GetComponent<Health>();
            brain = GetComponent<EnemyBrain>();
            mover = GetComponent<TopDownMover>();
            attacker = GetComponent<MeleeAttacker>();
            leap = GetComponent<LeapAttack>();
            flash = GetComponent<HitFlash>();
            anim = GetComponent<CharacterAnimator>();
            health.Changed += (cur, max) =>
            {
                if (!Frenzied && !Transforming && cur > 0 && cur <= max * threshold) StartCoroutine(Frenzy());
            };
            health.Died += () => speech = null;
        }

        void Start() => cam = FindAnyObjectByType<CameraFollow>();

        /// <summary>Shows a line of speech over his head for a while.</summary>
        public void Say(string line, float seconds)
        {
            speech = line;
            speechStart = Time.time;
            speechUntil = Time.time + seconds;
        }

        IEnumerator Frenzy()
        {
            Transforming = true;
            // Let the current shot or leap play out.
            yield return new WaitUntil(() => health.IsDead || (!attacker.IsAttacking && (!leap || !leap.IsBusy)));
            if (health.IsDead) yield break;

            brain.Paused = true;
            mover.Stop();
            health.Immune = true;
            if (anim) anim.Celebrate();   // arms up, screaming
            Say(frenzyShout, shoutTime + 0.6f);
            bool voiced = Sfx.Has(frenzyVoice);
            if (voiced) Sfx.Play(frenzyVoice, 1f, 1f, 0f);
            Sfx.Play("big_roar", voiced ? 0.35f : 0.9f, 1.35f, 0f);
            if (cam) cam.Shake(0.22f, 0.6f);
            HitStop.Freeze(0.06f);

            var player = GameObject.FindWithTag("Player");
            if (player)
            {
                Vector2 away = player.transform.position - transform.position;
                if (away.magnitude < shoveRadius && player.TryGetComponent(out TopDownMover pm))
                    pm.ApplyKnockback((away.sqrMagnitude < 0.01f ? Vector2.right : away.normalized) * shoveSpeed, 0.3f);
            }

            for (float t = 0f; t < shoutTime; t += Time.deltaTime)
            {
                if (flash) flash.BaseColor = Color.Lerp(Color.white, frenzyTint, t / shoutTime);
                yield return null;
            }

            Frenzied = true;
            mover.SpeedMultiplier = frenzySpeed;
            brain.CooldownScale = frenzyCooldown;
            if (leap) leap.CooldownScale = frenzyCooldown;
            health.Immune = false;
            brain.Paused = false;
            Transforming = false;
        }

        void OnGUI()
        {
            if (PauseMenu.IsOpen) return;   // IMGUI draws over UI Toolkit: keep the pause menu on top
            if (string.IsNullOrEmpty(speech) || Time.time > speechUntil || health.IsDead) return;
            var c = Camera.main;
            if (!c) return;
            Vector3 s = c.WorldToScreenPoint(transform.position + Vector3.up * speechHeight);
            if (s.z < 0f) return;
            speechStyle ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, wordWrap = false };
            speechStyle.fontSize = Mathf.RoundToInt(Screen.height * 0.038f);
            float pop = Mathf.Clamp01((Time.time - speechStart) / 0.12f);
            float fade = Mathf.Clamp01((speechUntil - Time.time) / 0.3f);
            float shake = Frenzied ? 0f : Mathf.Sin(Time.time * 70f) * 2f;
            var r = new Rect(s.x - 300f + shake, Screen.height - s.y - 30f * pop, 600f, 50f);
            speechStyle.normal.textColor = new Color(0f, 0f, 0f, 0.85f * fade);
            GUI.Label(new Rect(r.x + 3, r.y + 3, r.width, r.height), speech, speechStyle);
            speechStyle.normal.textColor = new Color(1f, 0.92f, 0.55f, fade);
            GUI.Label(r, speech, speechStyle);
            GUI.color = Color.white;
        }
    }
}

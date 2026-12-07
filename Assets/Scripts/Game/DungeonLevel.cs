using System.Collections;
using UnityEngine;

namespace Ghastly
{
    /// <summary>
    /// Runs the dungeon level that leads up to the street: room titles as Felipe walks in, rooms that lock him in
    /// with iron bars until their enemies are down, and at the end the climb up the ladder and out through the
    /// manhole, which loads the street scene (where ManholeEntrance has him crawl out).
    /// </summary>
    public class DungeonLevel : LevelController
    {
        [Header("Exit")]
        [Tooltip("Foot of the ladder up to the manhole.")]
        [SerializeField] Vector2 ladderBase = new(70f, 1.5f);
        [SerializeField] float ladderTop = 5.6f;

        [Header("Entrance")]
        [Tooltip("Feet position on the steps in the stair arch he walks down from at the start (zero = start in place).")]
        [SerializeField] Vector2 entryFrom;

        float nextDrip;

        protected override string DefaultMusic => "music_dungeon";
        protected override bool ExitOpen => true;   // the ladder's there all along; the rooms before it are what stop him
        protected override Vector2 ExitFeet => ladderBase;
        protected override float ExitReach => 0.75f;
        protected override IEnumerator ExitSequence() => ClimbOut();

        protected override void Start()
        {
            base.Start();
            fadeTarget = 0f;
            PlayMusic(LevelMusic, 2f);   // the street theme comes back as Felipe climbs out
            nextDrip = Time.time + Random.Range(1.5f, 4f);
            if (entryFrom != Vector2.zero && player) StartCoroutine(Enter());
            else if (card) card.Show();
        }

        protected override void Update()
        {
            base.Update();
            if (!Exiting) Drips();
        }


        // Down the last of the stone steps from the club above and out of the arch, eyes adjusting to the dark.
        IEnumerator Enter()
        {
            InCutscene = true;
            var pc = player.GetComponent<PlayerController>();
            var body = player.GetComponent<Rigidbody2D>();
            var mover = player.GetComponent<TopDownMover>();
            var t = player.transform;
            var anim = t.GetComponentInChildren<Animator>();
            if (pc) pc.enabled = false;
            body.simulated = false;
            player.Immune = true;
            Vector2 end = Feet(t);
            Vector2 mid = new(Mathf.Lerp(entryFrom.x, end.x, 0.6f), 1.35f);
            // Only his body is tinted by the dark (not his health bar), and each part gets its own colour back.
            var renderers = System.Array.FindAll(t.GetComponentsInChildren<SpriteRenderer>(), r =>
                r.name != "Shadow" && !r.GetComponentInParent<WorldHealthBar>(true));
            var original = System.Array.ConvertAll(renderers, r => r.color);
            mover.FaceTowards(new Vector2(end.x - entryFrom.x, 0f).sqrMagnitude > 0.01f ? new Vector2(end.x - entryFrom.x, 0f) : Vector2.right);
            float total = 2.1f;
            for (float u = 0f; u < 1f; u += Time.deltaTime / total)
            {
                // Down the steps (a dip on each), then out across the floor.
                Vector2 p = u < 0.55f
                    ? Vector2.Lerp(entryFrom, mid, u / 0.55f) + Vector2.down * Mathf.Abs(Mathf.Sin(u / 0.55f * Mathf.PI * 4f)) * 0.06f
                    : Vector2.Lerp(mid, end, (u - 0.55f) / 0.45f);
                t.position = p + Vector2.up * 0.38f;
                if (anim) anim.SetFloat("Speed", 1.5f);
                for (int i = 0; i < renderers.Length; i++)
                {
                    var c = original[i] * Color.Lerp(new Color(0.2f, 0.22f, 0.35f), Color.white, Mathf.Clamp01(u * 2.2f));
                    c.a = renderers[i].color.a; renderers[i].color = c;
                }
                yield return null;
            }
            for (int i = 0; i < renderers.Length; i++) renderers[i].color = original[i];
            t.position = end + Vector2.up * 0.38f;
            if (anim) anim.SetFloat("Speed", 0f);
            body.simulated = true;
            player.Immune = false;
            if (pc) pc.enabled = true;
            InCutscene = false;
            if (card) card.Show();
        }

        // Water dripping somewhere in the dark, now and then.
        void Drips()
        {
            if (Time.time < nextDrip) return;
            nextDrip = Time.time + Random.Range(2.5f, 7f);
            Sfx.Play("drip_" + Random.Range(0, 3), Random.Range(0.25f, 0.5f), 1f, 0.12f);
        }

        IEnumerator ClimbOut()
        {
            var pc = player.GetComponent<PlayerController>();
            var pm = player.GetComponent<TopDownMover>();
            if (pc) pc.enabled = false;
            if (player.TryGetComponent(out MeleeAttacker pa)) pa.Cancel();
            pm.Stop();
            player.Immune = true;
            var body = player.GetComponent<Rigidbody2D>();
            body.linearVelocity = Vector2.zero;
            body.simulated = false;
            var t = player.transform;
            var anim = t.GetComponentInChildren<Animator>();
            var renderers = t.GetComponentsInChildren<SpriteRenderer>();
            foreach (var r in renderers)
                if (r.name == "Shadow" || r.transform.parent && r.transform.parent.name.StartsWith("HealthBar") || r.transform.parent && r.transform.parent.name == "FillAnchor")
                    r.enabled = false;

            // Step onto the bottom rung.
            Vector3 foot = (Vector3)ladderBase + Vector3.up * 0.38f;
            Vector3 from = t.position;
            for (float u = 0; u < 1f; u += Time.deltaTime / 0.35f)
            {
                t.position = Vector3.Lerp(from, foot, u);
                if (anim) anim.SetFloat("Speed", 3f);
                yield return null;
            }
            t.position = foot;
            if (anim) { anim.SetFloat("Speed", 0f); anim.Play("Jump", 0, 0.3f); anim.speed = 0f; }   // reaching up, frozen mid-pose
            if (cameraFollow) cameraFollow.SmoothTime = 0.5f;   // stays clamped: he climbs off the top of the frame
            Sfx.Play("title_toll", 0.35f, 1f, 0f);

            // Climb: rung by rung, a little hitch on each pull.
            float climb = ladderTop - ladderBase.y;
            int rungs = Mathf.Max(4, Mathf.RoundToInt(climb / 0.45f));
            for (int i = 0; i < rungs; i++)
            {
                Vector3 a = t.position, b = a + Vector3.up * (climb / rungs);
                Sfx.Play("swing", 0.25f, 0.6f, 0.1f);
                for (float u = 0; u < 1f; u += Time.deltaTime / 0.2f)
                {
                    float e = u * u * (3f - 2f * u);
                    t.position = Vector3.Lerp(a, b, e) + Vector3.right * Mathf.Sin((i + u) * Mathf.PI) * 0.03f;
                    // Into the shaft: fade out over the last few rungs.
                    float hide = Mathf.InverseLerp(rungs - 3.5f, rungs, i + u);
                    foreach (var r in renderers) if (r.enabled) { var c = r.color; c.a = 1f - hide; r.color = c; }
                    yield return null;
                }
                yield return new WaitForSeconds(0.08f);
            }

            // The cover scrapes aside above, moonlight floods in, and we cut to the street.
            Sfx.Play("manhole_clank", 0.7f, 1f, 0f);
            Music.Stop(1.2f);
            fadeTarget = 1f;
            yield return new WaitUntil(() => fade >= 1f);
            yield return new WaitForSeconds(0.3f);
            if (anim) anim.speed = 1f;
        }
    }
}

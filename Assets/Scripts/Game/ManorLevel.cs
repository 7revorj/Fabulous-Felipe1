using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Ghastly
{
    /// <summary>
    /// Level 4, played first: the Dark Manor. Felipe wakes on a vampire's canopy bed to a clock tolling and a lightning
    /// strike, fights his way room by room (the doors slam shut behind him and swing open once a room is cleared), and
    /// when the chapel falls quiet the bookcase slides aside on a stair down to the club. The storm, candlelight, mist,
    /// cobwebs, bats and mirror belong to <see cref="ManorAtmosphere"/>; this plays the thunder on its cue, flashes the
    /// painted stained glass with its lightning and runs the music, rain and room sounds. Built by AgentScripts/ManorStage.cs.
    /// </summary>
    public class ManorLevel : LevelController
    {
        [Header("Audio")]
        [Tooltip("The music box heard while he lies on the bed.")]
        [SerializeField] string calmMusic = "music_manor_calm";
        [Tooltip("Looping rain on the glass under everything (Resources/Sfx).")]
        [SerializeField] string rain = "rain_window";
        [SerializeField, Range(0f, 1f)] float rainVolume = 0.32f;
        [Tooltip("Seconds between random floorboard creaks while he walks (random in this range).")]
        [SerializeField] Vector2 creakGap = new(6f, 16f);

        [Header("Waking up")]
        [Tooltip("Where his feet are while he lies on the bed (the rig is turned on its back, head toward the pillows).")]
        [SerializeField] Vector2 lieFeet = new(5.35f, 1.95f);
        [Tooltip("His root's y while lying: in front of the bed's own sort point, so he draws on top of it.")]
        [SerializeField] float lieRootY = 1.2f;
        [Tooltip("Where he lands, feet on the floor, when he swings off the bed.")]
        [SerializeField] Vector2 standFeet = new(5.6f, 0.35f);
        [SerializeField] float lieTime = 3.2f;

        [Header("Atmosphere")]
        [SerializeField] ManorAtmosphere atmosphere;
        [Tooltip("The painted stained glass: tinted cold between strikes, flaring white with the atmosphere's lightning.")]
        [SerializeField] SpriteRenderer[] stainedGlass;
        [SerializeField] Color glassIdle = new(0.72f, 0.66f, 0.74f);
        [Tooltip("Chandelier roots handed to the atmosphere to sway on their chains.")]
        [SerializeField] Transform[] chandeliers;
        [Tooltip("Invisible glass masks over the painted mirrors, handed to the atmosphere as vampire mirrors.")]
        [SerializeField] SpriteRenderer[] mirrors;

        [Header("The way out")]
        [SerializeField] SpriteRenderer secretBookcase;
        [SerializeField] Sprite secretOpen;
        [SerializeField] Light2D stairGlow;
        [Tooltip("Feet position at the foot of the hidden staircase; walking here leaves the level.")]
        [SerializeField] Vector2 exitFeet = new(69f, 1.25f);
        [Tooltip("Plays as he goes down; its tail is the club track's lead-in, so the next scene loads as it ends.")]
        [SerializeField] string stairSound = "stair_down_bass";

        bool secretOpened;
        float nextCreak;
        AudioSource rainSource;

        protected override string DefaultMusic => "music_manor";
        protected override bool ExitOpen => secretOpened;
        protected override Vector2 ExitFeet => exitFeet;
        protected override IEnumerator ExitSequence() => GoDown();
        protected override Color TitleColor(bool boss) => new(0.9f, 0.78f, 0.86f);
        protected override Color SubtitleColor(bool boss) => new(0.8f, 0.3f, 0.36f);

        protected override void Start()
        {
            base.Start();
            if (!atmosphere) atmosphere = ManorAtmosphere.Instance ? ManorAtmosphere.Instance : FindAnyObjectByType<ManorAtmosphere>();
            if (atmosphere)
            {
                foreach (var c in chandeliers) if (c) atmosphere.Register(c);
                foreach (var m in mirrors) if (m) atmosphere.RegisterMirror(m);
                atmosphere.Thunder += OnThunder;
            }
            foreach (var g in stainedGlass) if (g) g.color = glassIdle;
            if (stairGlow && !secretOpened) stairGlow.enabled = false;
            StartRain();
            nextCreak = Time.time + Random.Range(creakGap.x, creakGap.y);
            if (player) StartCoroutine(Wake());
            else { fadeTarget = 0f; Music.Play(LevelMusic, 2f); }
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            if (atmosphere) atmosphere.Thunder -= OnThunder;
        }


        // The thunder, half a second after each flash: the recorded claps (thunder_1..5, sliced from SfxSource/Thunder.mp4)
        // in turn, never the same one twice running. The closer the strike (the shorter its delay), the louder.
        void OnThunder(float delay)
        {
            bool near = delay < 0.8f;
            float vol = Mathf.Lerp(1f, 0.85f, Mathf.InverseLerp(0.3f, 1.5f, delay));
            Sfx.PlayNext("thunder", vol, 1f, 0.03f);
            if (cameraFollow) cameraFollow.Shake(near ? 0.09f : 0.045f, near ? 0.5f : 0.35f);   // the house shudders with it
        }

        void StartRain()
        {
            var clip = Resources.Load<AudioClip>("Sfx/" + rain);
            if (!clip) return;
            rainSource = gameObject.AddComponent<AudioSource>();
            rainSource.clip = clip; rainSource.loop = true; rainSource.playOnAwake = false; rainSource.spatialBlend = 0f;
            rainSource.volume = 0f;
            rainSource.Play();
        }

        // He comes to on the vampire's bed: the music box, a clock tolling somewhere in the house, then lightning, and
        // he sits up and swings off onto the floor as the manor's theme kicks in.
        IEnumerator Wake()
        {
            InCutscene = true;
            if (atmosphere) atmosphere.Calm = true;
            Music.Play(calmMusic, 1.5f);
            var t = player.transform;
            var pc = player.GetComponent<PlayerController>();
            var body = player.GetComponent<Rigidbody2D>();
            var mover = player.GetComponent<TopDownMover>();
            var rig = t.Find("Felipe");
            var anim = rig ? rig.GetComponent<Animator>() : null;
            if (pc) pc.enabled = false;
            body.simulated = false;
            player.Immune = true;
            var hidden = new List<Renderer>();
            foreach (var r in t.GetComponentsInChildren<Renderer>())
                if (rig == null || !r.transform.IsChildOf(rig)) { if (r.enabled) hidden.Add(r); r.enabled = false; }
            Vector3 rigLocal = rig ? rig.localPosition : Vector3.zero;

            t.position = new Vector3(lieFeet.x, lieRootY);
            if (mover) mover.FaceTowards(Vector2.right);
            if (rig) { rig.position = lieFeet; rig.localRotation = Quaternion.Euler(0f, 0f, 90f); }
            if (anim) anim.SetFloat("Speed", 0f);

            fadeSpeed = 0.5f; fadeTarget = 0f;
            Sfx.Play("clock_toll", 0.55f, 1f, 0f, 0.6f);
            yield return new WaitForSeconds(lieTime);
            if (atmosphere) { atmosphere.Calm = false; atmosphere.Strike(); }
            yield return new WaitForSeconds(0.7f);

            Sfx.Play("bed_creak", 0.8f, 1f, 0.03f);
            Music.Play(LevelMusic, 2.5f);
            Vector3 rootFrom = t.position, rootTo = (Vector3)standFeet + Vector3.up * 0.38f;
            Vector3 rigFrom = rig ? rig.position : Vector3.zero;
            for (float u = 0f; u < 1f; u += Time.deltaTime / 0.85f)
            {
                float e = u * u * (3f - 2f * u);
                t.position = Vector3.Lerp(rootFrom, rootTo, e);
                if (rig)
                {
                    rig.localRotation = Quaternion.Euler(0f, 0f, 90f * (1f - Mathf.Clamp01(u * 1.6f)));
                    rig.position = Vector3.Lerp(rigFrom, t.position + rigLocal, e) + Vector3.up * Mathf.Sin(e * Mathf.PI) * 0.3f;
                }
                yield return null;
            }
            t.position = rootTo;
            if (rig) { rig.localPosition = rigLocal; rig.localRotation = Quaternion.identity; }
            foreach (var r in hidden) if (r) r.enabled = true;
            Sfx.Play("floor_creak_0", 0.6f);
            body.simulated = true;
            player.Immune = false;
            if (pc) pc.enabled = true;
            fadeSpeed = 1.4f;
            InCutscene = false;
            if (card) card.Show();
        }

        protected override void Update()
        {
            base.Update();
            if (rainSource) rainSource.volume = rainVolume * Sfx.Volume * (1f - fade * 0.6f) * (Exiting ? 0.3f : 1f);
            FlashGlass();
        }

        protected override void WhilePlaying(float x) => Creaks();

        protected override void OnAllCleared() { if (!secretOpened) StartCoroutine(OpenSecret()); }


        // The painted glass follows the atmosphere's lightning, so the art and the shafts it throws flash as one.
        void FlashGlass()
        {
            float flash = atmosphere ? atmosphere.LightningLevel : 0f;
            var c = Color.Lerp(glassIdle, Color.white * 1.6f, Mathf.Clamp01(flash * 1.3f));
            c.a = 1f;
            foreach (var g in stainedGlass) if (g) g.color = c;
        }

        // Old boards: now and then one complains under his feet.
        void Creaks()
        {
            if (Time.time < nextCreak) return;
            var body = player.GetComponent<Rigidbody2D>();
            if (!body || body.linearVelocity.sqrMagnitude < 0.5f) return;
            nextCreak = Time.time + Random.Range(creakGap.x, creakGap.y);
            Sfx.Play("floor_creak_" + Random.Range(0, 3), 0.45f, 1f, 0.08f);
        }

        // The chapel is quiet: a draft from below snuffs a candle, the bookcase grinds aside on a stair going down,
        // and bats pour out of the dark behind it.
        IEnumerator OpenSecret()
        {
            secretOpened = true;
            yield return new WaitForSeconds(0.8f);
            Sfx.Play("candle_snuff", 0.7f);
            yield return new WaitForSeconds(0.5f);
            Sfx.Play("bookcase_slide", 0.85f, 1f, 0f);
            if (cameraFollow) cameraFollow.Shake(0.06f, 1.2f);
            yield return new WaitForSeconds(1.6f);
            if (secretBookcase && secretOpen) secretBookcase.sprite = secretOpen;
            if (stairGlow) stairGlow.enabled = true;
            if (atmosphere && secretBookcase) atmosphere.BatBurst((Vector2)secretBookcase.transform.position + Vector2.up * 1.6f, 7);
            Sfx.Play("bats_flutter", 0.6f);
            ShowTitle("THE HIDDEN STAIRCASE", "The music is coming from below");
        }

        // Into the opening and down the stair: he shrinks into the dark as the club's bass rises out of the stairwell,
        // and the next scene loads just as that sound ends on the club track's loop point.
        IEnumerator GoDown()
        {
            var pc = player.GetComponent<PlayerController>();
            if (pc) pc.enabled = false;
            if (player.TryGetComponent(out MeleeAttacker pa)) pa.Cancel();
            if (player.TryGetComponent(out TopDownMover pm)) pm.Stop();
            player.Immune = true;
            var body = player.GetComponent<Rigidbody2D>();
            body.linearVelocity = Vector2.zero;
            body.simulated = false;
            if (atmosphere) atmosphere.Calm = true;
            var t = player.transform;
            var anim = t.GetComponentInChildren<Animator>();
            var renderers = t.GetComponentsInChildren<SpriteRenderer>();
            foreach (var r in renderers) if (r.name == "Shadow" || r.GetComponentInParent<WorldHealthBar>(true)) r.enabled = false;

            var stair = Resources.Load<AudioClip>("Sfx/" + stairSound);
            float length = stair ? stair.length : 2.5f;
            float started = Time.unscaledTime;
            Music.Stop(1.2f);
            Sfx.Play(stairSound, 1f, 1f, 0f);

            Vector3 from = t.position, to = new(exitFeet.x, exitFeet.y + 1.25f + 0.38f);
            Vector3 s0 = t.localScale;
            float walk = Mathf.Min(1.6f, length * 0.45f);
            for (float u = 0f; u < 1f; u += Time.deltaTime / walk)
            {
                t.position = Vector3.Lerp(from, to, u) + Vector3.down * Mathf.Abs(Mathf.Sin(u * Mathf.PI * 5f)) * 0.05f;
                t.localScale = s0 * Mathf.Lerp(1f, 0.6f, u);
                if (anim) anim.SetFloat("Speed", 1.2f);
                foreach (var r in renderers) if (r.enabled) { var c = r.color; c.r = c.g = c.b = Mathf.Lerp(1f, 0.15f, u); r.color = c; }
                yield return null;
            }
            fadeSpeed = 1f / Mathf.Max(0.5f, length - walk - 0.4f); fadeTarget = 1f;
            yield return new WaitUntil(() => Time.unscaledTime - started >= length - 0.05f);
        }
    }
}

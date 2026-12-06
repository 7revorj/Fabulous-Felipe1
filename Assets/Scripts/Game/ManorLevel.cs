using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Ghastly
{
    [Serializable]
    public class ManorSpawn
    {
        public GameObject prefab;
        public Vector2 position;
        public int wave;
    }

    [Serializable]
    public class ManorEncounter
    {
        public string name;
        [Tooltip("The fight starts when Felipe passes this x.")]
        public float triggerX;
        [Tooltip("Camera bounds while the fight is on.")]
        public Rect arena;
        public ManorDoor[] closeOnEnter;
        public ManorDoor[] openOnClear;
        public ManorSpawn[] spawns;
        [Tooltip("Optional sfx played as the doors shut and the fight begins.")]
        public string sting;
    }

    [Serializable]
    public class ManorArea
    {
        public string title;
        public string subtitle;
        public float startX;
    }

    /// <summary>
    /// Level 4, played first: the Dark Manor. Felipe wakes on a vampire's canopy bed to a clock tolling and a lightning
    /// strike, fights his way room by room (the doors slam shut behind him and swing open once a room is cleared), and
    /// when the chapel falls quiet the bookcase slides aside on a stair down to the club. The storm, candlelight, mist,
    /// cobwebs, bats and mirror belong to <see cref="ManorAtmosphere"/>; this plays the thunder on its cue, flashes the
    /// painted stained glass with its lightning and runs the music, rain and room sounds. Built by AgentScripts/ManorStage.cs.
    /// </summary>
    public class ManorLevel : MonoBehaviour
    {
        [SerializeField] Health player;
        [SerializeField] CameraFollow cameraFollow;
        [SerializeField] Rect levelBounds = new(0, -6, 72, 12);
        [SerializeField] ManorArea[] areas;
        [SerializeField] ManorEncounter[] encounters;
        [SerializeField] LevelCard card;
        [SerializeField] float restartDelay = 2f;
        [Tooltip("Health given back when a room is cleared (a toast to surviving it), so the chapel isn't fought on fumes.")]
        [SerializeField] int healOnClear = 35;

        [Header("Audio")]
        [SerializeField] string music = "music_manor";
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
        [Tooltip("Feet position at the foot of the hidden stair; walking here leaves the level.")]
        [SerializeField] Vector2 exitFeet = new(69f, 1.25f);
        [SerializeField] string nextScene = "Basement";
        [Tooltip("Plays as he goes down; its tail is the club track's lead-in, so the next scene loads as it ends.")]
        [SerializeField] string stairSound = "stair_down_bass";

        [Header("FX")]
        [SerializeField] Sprite circle;

        public bool Fighting { get; private set; }
        public bool Entering { get; private set; }
        public bool Exiting { get; private set; }
        bool secretOpened;

        int areaShown = -1, encounterIndex;
        float titleAlpha, goAlpha, fade = 1f, fadeTarget, fadeSpeed = 1.4f, nextCreak, healAlpha;
        int healShown;
        string titleText, subText;
        GUIStyle titleStyle, subStyle, label, big;
        AudioSource rainSource;

        void Start()
        {
            if (cameraFollow) cameraFollow.Bounds = levelBounds;
            if (player) player.Died += () =>
            {
                if (Resurrection.WillRise(player)) return;
                Music.Stop(1.5f); StartCoroutine(Restart());
            };
            if (!atmosphere) atmosphere = ManorAtmosphere.Instance ? ManorAtmosphere.Instance : FindAnyObjectByType<ManorAtmosphere>();
            if (atmosphere)
            {
                foreach (var c in chandeliers) if (c) atmosphere.Register(c);
                foreach (var m in mirrors) if (m) atmosphere.RegisterMirror(m);
                atmosphere.Thunder += OnThunder;
            }
            foreach (var g in stainedGlass) if (g) g.color = glassIdle;
            if (stairGlow) stairGlow.enabled = false;
            StartRain();
            nextCreak = Time.time + UnityEngine.Random.Range(creakGap.x, creakGap.y);
            if (card) areaShown = 0;
            if (player) StartCoroutine(Wake());
            else { fadeTarget = 0f; Music.Play(music, 2f); }
        }

        void OnDestroy()
        {
            if (atmosphere) atmosphere.Thunder -= OnThunder;
        }

        // The thunder follows each flash; the shorter the delay the closer the strike, so the nearer, louder clap.
        void OnThunder(float delay)
        {
            bool near = delay < 0.8f;
            float vol = near ? Mathf.Lerp(0.95f, 0.75f, Mathf.InverseLerp(0.3f, 0.8f, delay)) : Mathf.Lerp(0.7f, 0.5f, Mathf.InverseLerp(0.8f, 1.5f, delay));
            Sfx.Play((near ? "thunder_near_" : "thunder_far_") + UnityEngine.Random.Range(0, 2), vol, 1f, 0.05f);
            if (cameraFollow && near) cameraFollow.Shake(0.05f, 0.35f);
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
            Entering = true;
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
            Music.Play(music, 2.5f);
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
            Entering = false;
            if (card) card.Show();
        }

        void Update()
        {
            fade = Mathf.MoveTowards(fade, fadeTarget, Time.unscaledDeltaTime * fadeSpeed);
            titleAlpha = Mathf.MoveTowards(titleAlpha, 0f, Time.deltaTime * 0.3f);
            goAlpha = Mathf.MoveTowards(goAlpha, 0f, Time.deltaTime * 0.25f);
            healAlpha = Mathf.MoveTowards(healAlpha, 0f, Time.deltaTime * 0.8f);
            if (rainSource) rainSource.volume = rainVolume * Sfx.Volume * (1f - fade * 0.6f) * (Exiting ? 0.3f : 1f);
            FlashGlass();

            if (Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame && !Exiting)
                SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);

            if (player == null || player.IsDead || Exiting || Entering) return;
            float x = player.transform.position.x;
            Creaks();

            for (int i = areas.Length - 1; i >= 0; i--)
                if (x >= areas[i].startX)
                {
                    if (i > areaShown) { areaShown = i; ShowTitle(areas[i].title, areas[i].subtitle); }
                    break;
                }

            if (!Fighting && encounterIndex < encounters.Length && x >= encounters[encounterIndex].triggerX)
                StartCoroutine(Fight(encounters[encounterIndex++]));

            if (!Fighting && !secretOpened && encounterIndex >= encounters.Length) StartCoroutine(OpenSecret());

            if (secretOpened && !Fighting && Vector2.Distance(Feet(player.transform), exitFeet) < 0.8f)
                StartCoroutine(GoDown());
        }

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
            if (Fighting || Time.time < nextCreak) return;   // lost under the fight anyway; save them for the quiet rooms
            var body = player.GetComponent<Rigidbody2D>();
            if (!body || body.linearVelocity.sqrMagnitude < 0.5f) return;
            nextCreak = Time.time + UnityEngine.Random.Range(creakGap.x, creakGap.y);
            Sfx.Play("floor_creak_" + UnityEngine.Random.Range(0, 3), 0.45f, 1f, 0.08f);
        }

        static Vector2 Feet(Transform t) => (Vector2)t.position + Vector2.down * 0.38f;
        bool GameOver => player.IsDead && !Resurrection.WillRise(player);

        void ShowTitle(string title, string sub)
        {
            if (string.IsNullOrEmpty(title)) return;
            titleText = title; subText = sub; titleAlpha = 1.6f;
        }

        IEnumerator Fight(ManorEncounter e)
        {
            Fighting = true;
            foreach (var d in e.closeOnEnter) if (d) d.Close();
            if (!string.IsNullOrEmpty(e.sting)) Sfx.Play(e.sting, 0.8f, 1f, 0f, 0.25f);
            if (cameraFollow) cameraFollow.Bounds = e.arena;
            yield return new WaitForSeconds(0.6f);

            int last = 0;
            foreach (var s in e.spawns) last = Mathf.Max(last, s.wave);
            for (int w = 0; w <= last; w++)
            {
                foreach (var s in e.spawns)
                {
                    if (s.wave != w || !s.prefab) continue;
                    Emerge(s.position);
                    yield return new WaitForSeconds(0.35f);
                    Instantiate(s.prefab, s.position, Quaternion.identity);
                    yield return new WaitForSeconds(0.2f);
                }
                yield return new WaitUntil(() => EnemyBrain.Alive == 0 || GameOver);
                if (GameOver) yield break;
                yield return new WaitForSeconds(0.5f);
            }

            Sfx.Play("wave_clear", 0.8f, 1f, 0f);
            if (player.TryGetComponent(out CharacterAnimator anim)) anim.Celebrate();
            int before = player.Current;
            player.Heal(healOnClear);
            if (player.Current > before)
            {
                healShown = player.Current - before; healAlpha = 2f;
                Sfx.Play("glass_clink", 0.7f, 1f, 0.03f, 0.35f);
            }
            foreach (var d in e.openOnClear) if (d) d.Open();
            if (cameraFollow) cameraFollow.Bounds = levelBounds;
            goAlpha = 1.4f;
            Fighting = false;
        }

        // A puff of dark smoke where an enemy steps out of the shadows.
        void Emerge(Vector2 at)
        {
            Sfx.Play("eyes", 0.35f, 0.7f, 0.1f);
            if (!circle) return;
            for (int i = 0; i < 9; i++)
            {
                var go = new GameObject("Smoke");
                go.transform.position = at + new Vector2(UnityEngine.Random.Range(-0.6f, 0.6f), UnityEngine.Random.Range(-0.3f, 0.6f));
                go.transform.localScale = Vector3.one * UnityEngine.Random.Range(0.35f, 0.7f);
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = circle;
                sr.color = new Color(0.16f, 0.06f, 0.12f, 0.75f);
                sr.sortingOrder = 3000;
                go.AddComponent<FadeOut>();
            }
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
            ShowTitle("THE HIDDEN STAIR", "The music is coming from below");
        }

        // Into the opening and down the stair: he shrinks into the dark as the club's bass rises out of the stairwell,
        // and the next scene loads just as that sound ends on the club track's loop point.
        IEnumerator GoDown()
        {
            Exiting = true;
            var pc = player.GetComponent<PlayerController>();
            if (pc) pc.enabled = false;
            if (player.TryGetComponent(out MeleeAttacker pa)) pa.Cancel();
            if (player.TryGetComponent(out TopDownMover pm)) pm.Stop();
            player.Immune = true;
            var body = player.GetComponent<Rigidbody2D>();
            body.linearVelocity = Vector2.zero;
            body.simulated = false;
            if (atmosphere) { atmosphere.Calm = true; atmosphere.Thunder -= OnThunder; }   // no late clap following him into the club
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
            Resurrection.CarryOver = true;
            SceneManager.LoadScene(nextScene);
        }

        IEnumerator Restart()
        {
            var finish = FindAnyObjectByType<FinishSequence>();
            if (finish) yield return finish.GameOver(player ? player.transform : null);
            else yield return new WaitForSeconds(restartDelay);
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }

        void OnGUI()
        {
            label ??= new GUIStyle(GUI.skin.label) { fontSize = 18, normal = { textColor = Color.white } };
            big ??= new GUIStyle(label) { fontSize = 40, alignment = TextAnchor.MiddleCenter };
            titleStyle ??= new GUIStyle(label) { fontSize = 44, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            subStyle ??= new GUIStyle(label) { fontSize = 20, fontStyle = FontStyle.Italic, alignment = TextAnchor.MiddleCenter };

            if (player != null && !Exiting && !Entering)
            {
                GUI.color = new Color(0, 0, 0, 0.6f);
                GUI.DrawTexture(new Rect(16, 16, 260, 22), Texture2D.whiteTexture);
                GUI.color = Color.Lerp(new Color(0.9f, 0.2f, 0.2f), new Color(0.3f, 0.9f, 0.4f), player.Normalized);
                GUI.DrawTexture(new Rect(18, 18, 256 * player.Normalized, 18), Texture2D.whiteTexture);
                GUI.color = Color.white;
                GUI.Label(new Rect(16, 40, 400, 26), $"HP {player.Current}/{player.Max}" + (Fighting ? $"    Enemies {EnemyBrain.Alive}" : ""), label);
                Resurrection.DrawLives(286, 16);
                if (healAlpha > 0f)
                {
                    GUI.color = new Color(0.45f, 1f, 0.55f, Mathf.Clamp01(healAlpha));
                    GUI.Label(new Rect(180, 40 - (2f - healAlpha) * 6f, 120, 26), $"+{healShown} HP", label);
                    GUI.color = Color.white;
                }
                GUI.Label(new Rect(16, Screen.height - 34, 900, 26),
                    "WASD move · Mouse aims · Left Click blow a kiss · Right Click bubble gum · J combo (3 hits) · Space dash · R restart", label);
            }

            if (titleAlpha > 0f)
            {
                float a = Mathf.Clamp01(titleAlpha);
                float y = Screen.height * 0.2f;
                GUI.color = new Color(0, 0, 0, a * 0.8f);
                GUI.Label(new Rect(3, y + 3, Screen.width, 60), titleText, titleStyle);
                GUI.color = new Color(0.9f, 0.78f, 0.86f, a);
                GUI.Label(new Rect(0, y, Screen.width, 60), titleText, titleStyle);
                GUI.color = new Color(0.8f, 0.3f, 0.36f, a);
                GUI.Label(new Rect(0, y + 54, Screen.width, 30), subText, subStyle);
            }

            if (goAlpha > 0f && !Fighting && !Exiting)
            {
                float blink = Mathf.Repeat(Time.time * 2.5f, 1f) < 0.6f ? 1f : 0f;
                GUI.color = new Color(1f, 0.85f, 0.3f, Mathf.Clamp01(goAlpha) * blink);
                GUI.Label(new Rect(Screen.width - 260, Screen.height * 0.45f, 220, 60), "GO  ▶", big);
            }

            if (fade > 0f)
            {
                GUI.color = new Color(0, 0, 0, fade);
                GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            }
            GUI.color = Color.white;
        }
    }
}

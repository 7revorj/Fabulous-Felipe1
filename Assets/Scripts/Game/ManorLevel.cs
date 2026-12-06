using System;
using System.Collections;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Random = UnityEngine.Random;

namespace Ghastly
{
    [Serializable]
    public class ManorEncounter
    {
        public string name;
        [Tooltip("The fight starts when the player walks past this x.")]
        public float triggerX;
        [Tooltip("The camera stays inside this rect until the room is cleared.")]
        public Rect arena;
        public ManorGate[] closeOnEnter;
        public ManorGate[] openOnClear;
        public DungeonSpawn[] spawns;
    }

    /// <summary>
    /// Level 4, the first level: Madame Satan's dark manor, the vampire's house above the club. Opens on a cutscene of
    /// Felipe waking in a canopy bed as lightning flashes through the stained glass; he sits up, hops down and sets
    /// off. Two fights (in the grand hall and the gallery/chapel), each room shut by slamming doors and a line of
    /// haunted armour. It ends when he finds the bookcase at the back of the chapel, the club's bass thumping behind
    /// it: it slides aside onto a narrow stair down, which loads the basement (level 3).
    /// The fog-free gothic atmosphere (lightning, candlelight, bats, mirrors) comes from ManorAtmosphere when it
    /// exists, otherwise ManorFallbackFx. Built by AgentScripts/ManorStage.cs.
    /// </summary>
    public class ManorLevel : MonoBehaviour
    {
        [SerializeField] Health player;
        [SerializeField] CameraFollow cameraFollow;
        [SerializeField] Rect levelBounds = new(0, -6, 72, 12);
        [SerializeField] DungeonArea[] areas;
        [SerializeField] ManorEncounter[] encounters;
        [SerializeField] LevelCard card;
        [SerializeField] ManorFallbackFx fallbackFx;
        [SerializeField] Transform[] chandeliers;
        [SerializeField] Sprite circle;

        [Header("Intro: waking on the bed (feet positions)")]
        [SerializeField] Vector2 bedFeet = new(5f, 1.75f);
        [SerializeField] int bedSortingOrder = -128;
        [SerializeField] Vector2 landFeet = new(5.8f, 0.2f);
        [SerializeField] Vector2 introEndFeet = new(9.5f, -0.6f);

        [Header("Exit: the secret bookcase")]
        [SerializeField] SpriteRenderer bookcase;
        [SerializeField] Sprite bookcaseOpen;
        [SerializeField] Vector2 bookcaseFeet = new(69f, 1.2f);
        [SerializeField] Light2D stairGlow;
        [SerializeField] string nextScene = "Basement";
        [SerializeField] float restartDelay = 2f;

        public bool Fighting { get; private set; }
        public bool InCutscene { get; private set; }
        public bool Exiting { get; private set; }
        public bool ExitFound { get; private set; }

        int areaShown = -1, encounterIndex;
        float titleAlpha, goAlpha, fade = 1f, fadeTarget;
        string titleText, subText;
        GUIStyle titleStyle, subStyle, label, big;
        AudioSource rain, bassBehind;
        Component atmo;

        void Start()
        {
            if (cameraFollow) cameraFollow.Bounds = levelBounds;
            if (player) player.Died += () =>
            {
                if (Resurrection.WillRise(player)) return;
                Music.Stop(1.5f); StartCoroutine(Restart());
            };
            atmo = GetComponent("ManorAtmosphere");
            if (atmo)
            {
                foreach (var c in chandeliers) if (c) Call("Register", c);
                var thunder = atmo.GetType().GetEvent("Thunder");
                if (thunder != null) thunder.AddEventHandler(atmo, new Action<float>(PlayThunder));
            }
            rain = Loop("Sfx/rain_window", 0.35f);
            StartCoroutine(Intro());
        }

        // ------------------------------------------------------------------ helpers

        AudioSource Loop(string resource, float volume)
        {
            var clip = Resources.Load<AudioClip>(resource);
            if (!clip) return null;
            var s = gameObject.AddComponent<AudioSource>();
            s.clip = clip; s.loop = true; s.volume = volume * Sfx.Volume; s.spatialBlend = 0f; s.Play();
            return s;
        }

        static void PlayMusic(string name, float fade)
        {
            if (Resources.Load<AudioClip>("Music/" + name)) Music.Play(name, fade);
        }

        static void PlayThunder(float delay) =>
            Sfx.Play(delay < 0.8f ? "thunder_near_" + Random.Range(0, 2) : "thunder_far_" + Random.Range(0, 2), delay < 0.8f ? 0.9f : 0.65f, 1f, 0.05f, delay);

        // Calls a method on ManorAtmosphere when it exists (it's built alongside this level).
        void Call(string method, params object[] args)
        {
            if (!atmo) return;
            var types = Array.ConvertAll(args, a => a.GetType());
            atmo.GetType().GetMethod(method, BindingFlags.Public | BindingFlags.Instance, null, types, null)?.Invoke(atmo, args);
        }

        void Strike()
        {
            if (atmo) Call("Strike");
            else if (fallbackFx && fallbackFx.enabled) fallbackFx.Strike();
        }

        void SetCalm(bool calm)
        {
            if (fallbackFx) fallbackFx.Calm = calm;
            if (!atmo) return;
            var t = atmo.GetType();
            var f = t.GetField("Calm", BindingFlags.Public | BindingFlags.Instance);
            if (f != null) f.SetValue(atmo, calm);
            else t.GetProperty("Calm", BindingFlags.Public | BindingFlags.Instance)?.SetValue(atmo, calm);
        }

        static Vector2 Feet(Transform t) => (Vector2)t.position + Vector2.down * 0.38f;
        static float Smooth(float u) { u = Mathf.Clamp01(u); return u * u * (3f - 2f * u); }

        void Puppet(bool on)
        {
            var pc = player.GetComponent<PlayerController>();
            if (pc) pc.enabled = !on;
            var mover = player.GetComponent<TopDownMover>();
            mover.Stop();
            if (on && player.TryGetComponent(out MeleeAttacker atk)) atk.Cancel();
            var body = player.GetComponent<Rigidbody2D>();
            body.linearVelocity = Vector2.zero;
            body.simulated = !on;
            player.Immune = on;
            foreach (var r in player.GetComponentsInChildren<SpriteRenderer>(true))
                if (r.transform.parent && (r.transform.parent.name.StartsWith("HealthBar") || r.transform.parent.name == "FillAnchor"))
                    r.enabled = !on;
            InCutscene = on;
        }

        IEnumerator Walk(Vector2 feet, float speed, float animSpeed = 1.6f)
        {
            var t = player.transform;
            var mover = player.GetComponent<TopDownMover>();
            var anim = t.GetComponentInChildren<Animator>();
            Vector2 from = Feet(t);
            float dur = Vector2.Distance(from, feet) / speed;
            if (Mathf.Abs(feet.x - from.x) > 0.05f) mover.FaceTowards(new Vector2(feet.x - from.x, 0f));
            for (float u = 0f; u < 1f; u += Time.deltaTime / Mathf.Max(0.01f, dur))
            {
                t.position = Vector2.Lerp(from, feet, u) + Vector2.up * 0.38f;
                if (anim) anim.SetFloat("Speed", animSpeed);
                if (Random.value < Time.deltaTime * 0.8f) Sfx.Play("floor_creak_" + Random.Range(0, 3), 0.35f, 1f, 0.08f);
                yield return null;
            }
            t.position = feet + Vector2.up * 0.38f;
            if (anim) anim.SetFloat("Speed", 0f);
        }

        // ------------------------------------------------------------------ intro

        IEnumerator Intro()
        {
            Puppet(true);
            SetCalm(true);
            var t = player.transform;
            var anim = t.GetComponentInChildren<Animator>();
            var mover = player.GetComponent<TopDownMover>();
            var group = player.GetComponent<SortingGroup>();
            var ysort = player.GetComponent<YSort>();

            // Lying on the bed: drawn on top of it (he's further back than the bed's front edge).
            if (ysort) ysort.enabled = false;
            if (group) group.sortingOrder = bedSortingOrder + 5;
            t.position = bedFeet + Vector2.up * 0.38f;
            mover.FaceTowards(Vector2.right);
            if (anim) { anim.Play("Die", 0, 1f); anim.speed = 0f; }
            PlayMusic("music_manor_calm", 0.5f);
            fade = 1f; fadeTarget = 0f;
            yield return new WaitForSeconds(0.6f);
            Sfx.Play("clock_toll", 0.6f, 1f, 0f);   // a grandfather clock somewhere in the house
            yield return new WaitForSeconds(1.6f);

            // Lightning; he stirs and sits up (the fall played backwards), the old bed creaking.
            Strike();
            yield return new WaitForSeconds(0.9f);
            Sfx.Play("bed_creak", 0.7f, 1f, 0.05f);
            for (float u = 0f; u < 1f; u += Time.deltaTime / 1.2f)
            {
                if (anim) anim.Play("Die", 0, 1f - Smooth(u));
                yield return null;
            }
            if (anim) { anim.speed = 1f; anim.Play("Idle", 0, 0f); }
            yield return new WaitForSeconds(0.7f);

            // Hops down off the bed.
            Vector2 a = bedFeet, b = landFeet;
            if (anim) anim.Play("Jump", 0, 0f);
            for (float u = 0f; u < 1f; u += Time.deltaTime / 0.45f)
            {
                t.position = Vector2.Lerp(a, b, u) + Vector2.up * (0.38f + Mathf.Sin(u * Mathf.PI) * 0.45f);
                if (u > 0.5f && ysort && !ysort.enabled) ysort.enabled = true;   // in front of the bed once he's past its edge
                yield return null;
            }
            t.position = b + Vector2.up * 0.38f;
            if (ysort) ysort.enabled = true;
            if (anim) anim.Play("Idle", 0, 0f);
            Sfx.Play("floor_creak_0", 0.6f, 0.9f, 0.05f);
            yield return new WaitForSeconds(0.4f);

            // Off he goes.
            PlayMusic("music_manor", 2f);
            SetCalm(false);
            yield return Walk(introEndFeet, 2.6f);
            Puppet(false);
            if (card) card.Show();
            areaShown = 0;   // the card stands in for the first room's title
        }

        // ------------------------------------------------------------------ play

        void Update()
        {
            fade = Mathf.MoveTowards(fade, fadeTarget, Time.unscaledDeltaTime * 0.9f);
            titleAlpha = Mathf.MoveTowards(titleAlpha, 0f, Time.deltaTime * 0.3f);
            goAlpha = Mathf.MoveTowards(goAlpha, 0f, Time.deltaTime * 0.25f);

            if (Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame && !Exiting)
                SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);

            if (stairGlow && ExitFound && !Exiting) stairGlow.intensity = 0.5f + 0.25f * Mathf.Sin(Time.time * 4.1f);   // the bass, through the cracks

            if (player == null || player.IsDead || InCutscene || Exiting) return;
            float x = player.transform.position.x;

            for (int i = areas.Length - 1; i >= 0; i--)
                if (x >= areas[i].startX)
                {
                    if (i > areaShown) { areaShown = i; titleText = areas[i].title; subText = areas[i].subtitle; titleAlpha = 1.6f; }
                    break;
                }

            if (!Fighting && encounterIndex < encounters.Length && x >= encounters[encounterIndex].triggerX)
                StartCoroutine(Fight(encounters[encounterIndex++]));

            if (ExitFound && !Fighting && Vector2.Distance(Feet(player.transform), bookcaseFeet) < 1.5f)
                StartCoroutine(ThroughTheBookcase());
        }

        bool GameOver => player.IsDead && !Resurrection.WillRise(player);

        IEnumerator Fight(ManorEncounter e)
        {
            Fighting = true;
            foreach (var g in e.closeOnEnter) if (g) g.Close();
            if (cameraFollow) cameraFollow.Bounds = e.arena;
            Sfx.Play("organ_sting", 0.7f, 1f, 0f);
            Strike();
            yield return new WaitForSeconds(0.7f);

            int last = 0;
            foreach (var s in e.spawns) last = Mathf.Max(last, s.wave);
            for (int w = 0; w <= last; w++)
            {
                foreach (var s in e.spawns)
                {
                    if (s.wave != w || !s.prefab) continue;
                    Emerge(s.position + Vector2.down * 0.38f);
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
            foreach (var g in e.openOnClear) if (g) g.Open();
            if (cameraFollow) cameraFollow.Bounds = levelBounds;
            Fighting = false;
            if (encounterIndex >= encounters.Length) FindTheWayDown();
            else goAlpha = 1.4f;
        }

        // They step out of the shadows: a swirl of dark smoke, and bats scatter.
        void Emerge(Vector2 at)
        {
            Sfx.Play("bats_flutter", 0.45f, 1f, 0.1f);
            Call("BatBurst", at + Vector2.up * 1.2f, 5);
            if (!circle) return;
            for (int i = 0; i < 10; i++)
            {
                var go = new GameObject("Shadow Smoke");
                go.transform.position = at + new Vector2(Random.Range(-0.6f, 0.6f), Random.Range(-0.2f, 1f));
                go.transform.localScale = Vector3.one * Random.Range(0.45f, 0.85f);
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = circle;
                sr.color = Random.value < 0.6f ? new Color(0.12f, 0.04f, 0.1f, 0.75f) : new Color(0.45f, 0.08f, 0.2f, 0.6f);
                sr.sortingOrder = 3000;
                go.AddComponent<FadeOut>();
            }
        }

        // The last room is won: the club's bass, faint, from behind the bookcase at the back of the chapel.
        void FindTheWayDown()
        {
            ExitFound = true;
            bassBehind = Loop("Music/music_club_muffled", 0.12f);
            if (stairGlow) stairGlow.enabled = true;
            titleText = "A DRAFT FROM THE BOOKCASE"; subText = "...and music, somewhere below"; titleAlpha = 1.6f;
            goAlpha = 1.4f;
        }

        // ------------------------------------------------------------------ exit

        IEnumerator ThroughTheBookcase()
        {
            Exiting = true;
            Puppet(true);
            SetCalm(true);
            var t = player.transform;
            var anim = t.GetComponentInChildren<Animator>();
            var mover = player.GetComponent<TopDownMover>();

            yield return Walk(bookcaseFeet, 2.4f);
            mover.FaceTowards(Vector2.right);
            yield return new WaitForSeconds(0.4f);

            // He tugs at a book: a click, then the whole case grinds aside onto a stair going down.
            if (anim) anim.SetTrigger("Attack");
            Sfx.Play("bookcase_slide", 0.9f, 1f, 0f);
            yield return new WaitForSeconds(0.5f);
            if (cameraFollow) cameraFollow.Shake(0.12f, 1.1f);
            if (bookcase)
            {
                Vector3 home = bookcase.transform.position;
                for (float u = 0f; u < 1f; u += Time.deltaTime / 1.1f)
                {
                    bookcase.transform.position = home + Vector3.right * Mathf.Sin(u * 40f) * 0.02f;
                    yield return null;
                }
                bookcase.transform.position = home;
                if (bookcaseOpen) bookcase.sprite = bookcaseOpen;
            }
            if (stairGlow) { stairGlow.intensity = 1.3f; stairGlow.pointLightOuterRadius *= 1.3f; }
            Sfx.Play("stair_down_bass", 0.8f, 1f, 0f);
            Music.Stop(1.5f);
            if (bassBehind) bassBehind.volume = 0.3f * Sfx.Volume;
            yield return new WaitForSeconds(1.2f);
            if (bassBehind) Destroy(bassBehind);
            PlayMusic("music_club_muffled", 1.2f);   // the basement opens on this same track, so it carries straight on

            // Through the gap and down into the dark.
            var renderers = Array.FindAll(t.GetComponentsInChildren<SpriteRenderer>(), r => r.name != "Shadow" && !r.GetComponentInParent<WorldHealthBar>(true));
            var original = Array.ConvertAll(renderers, r => r.color);
            Vector2 from = Feet(t), into = bookcaseFeet + Vector2.up * 0.75f;
            for (int i = 0; i < 4; i++) Sfx.Play("floor_creak_" + (i % 3), 0.35f - i * 0.06f, 0.85f, 0.05f, i * 0.3f);
            for (float u = 0f; u < 1f; u += Time.deltaTime / 1.3f)
            {
                t.position = Vector2.Lerp(from, into, u) + Vector2.up * 0.38f;
                if (anim) anim.SetFloat("Speed", 1.4f);
                for (int i = 0; i < renderers.Length; i++)
                {
                    var c = original[i] * Color.Lerp(Color.white, new Color(0.35f, 0.12f, 0.3f), u);
                    c.a = 1f - Smooth((u - 0.35f) / 0.65f);
                    renderers[i].color = c;
                }
                yield return null;
            }

            fadeTarget = 1f;
            Sfx.Play("candle_snuff", 0.5f, 1f, 0.05f);   // the draught from below puts out a candle behind him
            if (rain) rain.volume *= 0.5f;
            yield return new WaitUntil(() => fade >= 1f);
            yield return new WaitForSeconds(0.4f);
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

        // ------------------------------------------------------------------ HUD

        void OnGUI()
        {
            label ??= new GUIStyle(GUI.skin.label) { fontSize = 18, normal = { textColor = Color.white } };
            big ??= new GUIStyle(label) { fontSize = 40, alignment = TextAnchor.MiddleCenter };
            titleStyle ??= new GUIStyle(label) { fontSize = 44, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            subStyle ??= new GUIStyle(label) { fontSize = 20, fontStyle = FontStyle.Italic, alignment = TextAnchor.MiddleCenter };

            if (player != null && !InCutscene && !Exiting)
            {
                GUI.color = new Color(0, 0, 0, 0.6f);
                GUI.DrawTexture(new Rect(16, 16, 260, 22), Texture2D.whiteTexture);
                GUI.color = Color.Lerp(new Color(0.9f, 0.2f, 0.2f), new Color(0.3f, 0.9f, 0.4f), player.Normalized);
                GUI.DrawTexture(new Rect(18, 18, 256 * player.Normalized, 18), Texture2D.whiteTexture);
                GUI.color = Color.white;
                GUI.Label(new Rect(16, 40, 400, 26), $"HP {player.Current}/{player.Max}" + (Fighting ? $"    Enemies {EnemyBrain.Alive}" : ""), label);
                Resurrection.DrawLives(286, 16);
                GUI.Label(new Rect(16, Screen.height - 34, 900, 26),
                    "WASD move · Mouse aims · Left Click blow a kiss · Right Click bubble gum · J combo (3 hits) · Space dash · R restart", label);
            }

            if (titleAlpha > 0f)
            {
                float a = Mathf.Clamp01(titleAlpha);
                float y = Screen.height * 0.2f;
                GUI.color = new Color(0, 0, 0, a * 0.8f);
                GUI.Label(new Rect(3, y + 3, Screen.width, 60), titleText, titleStyle);
                GUI.color = new Color(1f, 0.88f, 0.85f, a);
                GUI.Label(new Rect(0, y, Screen.width, 60), titleText, titleStyle);
                GUI.color = new Color(0.9f, 0.3f, 0.35f, a);
                GUI.Label(new Rect(0, y + 54, Screen.width, 30), subText, subStyle);
            }

            if (goAlpha > 0f && !Fighting && !Exiting && !InCutscene)
            {
                float blink = Mathf.Repeat(Time.time * 2.5f, 1f) < 0.6f ? 1f : 0f;
                GUI.color = new Color(0.95f, 0.25f, 0.3f, Mathf.Clamp01(goAlpha) * blink);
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

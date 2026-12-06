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
    }

    [Serializable]
    public class ManorArea
    {
        public string title;
        public string subtitle;
        public float startX;
    }

    /// <summary>
    /// Level 4, played first: the Dark Manor. Felipe wakes on a vampire's canopy bed as lightning flashes, fights his
    /// way room by room (the doors slam shut behind him and swing open once a room is cleared), and when the chapel
    /// falls quiet the bookcase slides aside on a stair down to the club. Built by AgentScripts/ManorStage.cs.
    /// </summary>
    public class ManorLevel : MonoBehaviour
    {
        [SerializeField] Health player;
        [SerializeField] CameraFollow cameraFollow;
        [SerializeField] Rect levelBounds = new(0, -6, 72, 12);
        [SerializeField] ManorArea[] areas;
        [SerializeField] ManorEncounter[] encounters;
        [SerializeField] LevelCard card;
        [SerializeField] string music = "music_club_muffled";
        [SerializeField] float restartDelay = 2f;

        [Header("Waking up")]
        [Tooltip("Where his feet are while he lies on the bed (the rig is turned on its back, head toward the pillows).")]
        [SerializeField] Vector2 lieFeet = new(5.35f, 1.95f);
        [Tooltip("His root's y while lying: in front of the bed's own sort point, so he draws on top of it.")]
        [SerializeField] float lieRootY = 1.2f;
        [Tooltip("Where he lands, feet on the floor, when he swings off the bed.")]
        [SerializeField] Vector2 standFeet = new(5.6f, 0.35f);
        [SerializeField] float lieTime = 1.8f;

        [Header("Storm")]
        [SerializeField] SpriteRenderer[] stainedGlass;
        [SerializeField] Light2D lightning;
        [SerializeField] Color glassIdle = new(0.72f, 0.66f, 0.74f);
        [SerializeField] Vector2 lightningGap = new(7f, 15f);

        [Header("Chandeliers")]
        [SerializeField] Transform[] chandeliers;
        [SerializeField] float swingDegrees = 2.2f;

        [Header("The way out")]
        [SerializeField] SpriteRenderer secretBookcase;
        [SerializeField] Sprite secretOpen;
        [SerializeField] Light2D stairGlow;
        [Tooltip("Feet position at the foot of the hidden stair; walking here leaves the level.")]
        [SerializeField] Vector2 exitFeet = new(69f, 1.25f);
        [SerializeField] string nextScene = "Basement";

        [Header("FX")]
        [SerializeField] Sprite circle;

        public bool Fighting { get; private set; }
        public bool Entering { get; private set; }
        public bool Exiting { get; private set; }
        bool secretOpened;

        int areaShown = -1, encounterIndex;
        float titleAlpha, goAlpha, fade = 1f, fadeTarget, fadeSpeed = 1.4f, nextLightning, flash;
        string titleText, subText;
        GUIStyle titleStyle, subStyle, label, big;
        float[] chandelierPhase;
        float lightningBase;

        void Start()
        {
            if (cameraFollow) cameraFollow.Bounds = levelBounds;
            if (player) player.Died += () =>
            {
                if (Resurrection.WillRise(player)) return;
                Music.Stop(1.5f); StartCoroutine(Restart());
            };
            Music.Play(music, 3f);
            chandelierPhase = new float[chandeliers.Length];
            for (int i = 0; i < chandelierPhase.Length; i++) chandelierPhase[i] = i * 1.7f;
            if (lightning) { lightningBase = lightning.intensity; lightning.intensity = 0f; }
            foreach (var g in stainedGlass) if (g) g.color = glassIdle;
            if (stairGlow) stairGlow.enabled = false;
            nextLightning = Time.time + 2f;
            if (card) areaShown = 0;
            if (player) StartCoroutine(Wake());
            else fadeTarget = 0f;
        }

        // He comes to on the vampire's bed: a flash of lightning, then he sits up and swings off onto the floor.
        IEnumerator Wake()
        {
            Entering = true;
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
            yield return new WaitForSeconds(lieTime);
            Strike();
            yield return new WaitForSeconds(0.7f);

            Sfx.Play("swing", 0.3f, 0.7f);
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
            Sfx.Play("stairs_step_0", 0.5f, 0.9f);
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
            Storm();
            for (int i = 0; i < chandeliers.Length; i++)
                if (chandeliers[i])
                    chandeliers[i].localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(Time.time * 0.8f + chandelierPhase[i]) * swingDegrees + flash * 1.5f);

            if (Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame && !Exiting)
                SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);

            if (player == null || player.IsDead || Exiting || Entering) return;
            float x = player.transform.position.x;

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

        // Lightning behind the stained glass now and then: two quick flashes, then thunder.
        void Storm()
        {
            if (Time.time >= nextLightning)
            {
                nextLightning = Time.time + UnityEngine.Random.Range(lightningGap.x, lightningGap.y);
                Strike();
            }
            flash = Mathf.MoveTowards(flash, 0f, Time.deltaTime * 3.5f);
            if (lightning) lightning.intensity = lightningBase * flash;
            var c = Color.Lerp(glassIdle, Color.white * 1.6f, flash);
            foreach (var g in stainedGlass) if (g) { c.a = 1f; g.color = c; }
        }

        void Strike() => StartCoroutine(Strikes());

        IEnumerator Strikes()
        {
            flash = 1f;
            yield return new WaitForSeconds(0.12f);
            flash = 0.35f;
            yield return new WaitForSeconds(0.08f);
            flash = 0.9f;
            Sfx.Play("rumble", 0.55f, 0.75f, 0.1f, UnityEngine.Random.Range(0.3f, 0.9f));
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

        // The chapel is quiet: somewhere a stone grinds, and the bookcase slides aside on a stair going down.
        IEnumerator OpenSecret()
        {
            secretOpened = true;
            yield return new WaitForSeconds(0.8f);
            Sfx.Play("door_iron_grind", 0.7f, 0.8f, 0f);
            if (cameraFollow) cameraFollow.Shake(0.06f, 0.9f);
            yield return new WaitForSeconds(0.7f);
            if (secretBookcase && secretOpen) secretBookcase.sprite = secretOpen;
            if (stairGlow) stairGlow.enabled = true;
            Sfx.Play("slam", 0.35f, 0.6f, 0f);
            ShowTitle("THE HIDDEN STAIR", "The music is coming from below");
        }

        // Into the opening and down the stair: he shrinks into the dark, the screen fades, and we cut to the club.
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
            var t = player.transform;
            var anim = t.GetComponentInChildren<Animator>();
            var renderers = t.GetComponentsInChildren<SpriteRenderer>();
            foreach (var r in renderers) if (r.name == "Shadow" || r.GetComponentInParent<WorldHealthBar>(true)) r.enabled = false;
            Music.Stop(1.6f);
            Sfx.Play("stairs_step_1", 0.5f, 0.9f);
            Vector3 from = t.position, to = new(exitFeet.x, exitFeet.y + 1.25f + 0.38f);
            Vector3 s0 = t.localScale;
            fadeSpeed = 0.9f; fadeTarget = 1f;
            for (float u = 0f; u < 1f; u += Time.deltaTime / 1.6f)
            {
                t.position = Vector3.Lerp(from, to, u) + Vector3.down * Mathf.Abs(Mathf.Sin(u * Mathf.PI * 5f)) * 0.05f;
                t.localScale = s0 * Mathf.Lerp(1f, 0.6f, u);
                if (anim) anim.SetFloat("Speed", 1.2f);
                foreach (var r in renderers) if (r.enabled) { var c = r.color; c.r = c.g = c.b = Mathf.Lerp(1f, 0.15f, u); r.color = c; }
                if (u > 0.4f && Mathf.Repeat(u * 5f, 1f) < Time.deltaTime / 1.6f * 5f) Sfx.Play("stairs_step_" + UnityEngine.Random.Range(0, 3), 0.35f, 0.9f);
                yield return null;
            }
            yield return new WaitUntil(() => fade >= 1f);
            yield return new WaitForSeconds(0.3f);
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

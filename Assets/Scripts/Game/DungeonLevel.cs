using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace Ghastly
{
    [Serializable]
    public class DungeonSpawn
    {
        public GameObject prefab;
        public Vector2 position;
        [Tooltip("Spawns once every enemy of the previous wave in this fight is down.")]
        public int wave;
        [Tooltip("This one is the room's boss: name card and boss music when he steps out, a boss health bar, and a K.O. when he falls.")]
        public bool boss;
    }

    [Serializable]
    public class DungeonEncounter
    {
        public string name;
        [Tooltip("The fight starts when the player walks past this x.")]
        public float triggerX;
        [Tooltip("The camera stays inside this rect until the room is cleared.")]
        public Rect arena;
        public DungeonGate[] closeOnEnter;
        public DungeonGate[] openOnClear;
        public DungeonSpawn[] spawns;
        [Tooltip("Boss rooms: the name card shown when the boss steps out.")]
        public string bossTitle;
        public string bossSubtitle;
        [Tooltip("Played while the boss is up (Resources/Music).")]
        public string bossMusic = "music_boss";
        [Tooltip("Seconds the boss stands and shows off before he starts fighting.")]
        public float bossIntro = 1.6f;
        [Tooltip("A ritual in progress (CultistRitual): the wave-0 spawns stand at their places from the start, chanting " +
                 "over a glowing circle, and Felipe walking in breaks it up instead of them walking in.")]
        public bool ritual;
        [Tooltip("The ritual circle painted on the floor (DungeonArt.RitualCircle): centre, and the ellipse's radii.")]
        public Vector2 ritualCentre, ritualRadii;
        [NonSerialized] public CultistRitual live;
    }

    [Serializable]
    public class DungeonArea
    {
        public string title;
        public string subtitle;
        public float startX;
    }

    /// <summary>
    /// Runs the dungeon level that leads up to the street: room titles as Felipe walks in, rooms that lock him in
    /// with iron bars until their enemies are down, and at the end the climb up the ladder and out through the
    /// manhole, which loads the street scene (where ManholeEntrance has him crawl out).
    /// </summary>
    public class DungeonLevel : MonoBehaviour
    {
        [SerializeField] Health player;
        [SerializeField] CameraFollow cameraFollow;
        [SerializeField] Rect levelBounds = new(0, -6, 76, 12);
        [SerializeField] DungeonArea[] areas;
        [SerializeField] DungeonEncounter[] encounters;

        [Header("Exit")]
        [Tooltip("Foot of the ladder up to the manhole.")]
        [SerializeField] Vector2 ladderBase = new(70f, 1.5f);
        [SerializeField] float ladderTop = 5.6f;
        [SerializeField] string nextScene = "Brawler";
        [SerializeField] float restartDelay = 2f;

        [Header("Entrance")]
        [Tooltip("Feet position on the steps in the stair arch he walks down from at the start (zero = start in place).")]
        [SerializeField] Vector2 entryFrom;
        [Tooltip("The LEVEL 2 card, shown once he's in (it stands in for the first room's title).")]
        [SerializeField] LevelCard card;

        public bool Fighting { get; private set; }
        public bool Exiting { get; private set; }
        public bool Entering { get; private set; }
        /// <summary>The boss of the current room, while he's up.</summary>
        public Health Boss { get; private set; }
        string bossName;
        bool bossIntroPlaying;

        int areaShown = -1, encounterIndex;
        float titleAlpha, goAlpha, fade = 1f, fadeTarget;
        string titleText, subText;
        GUIStyle titleStyle, subStyle, label, big;

        void Start()
        {
            fadeTarget = 0f;
            if (cameraFollow) cameraFollow.Bounds = levelBounds;
            if (player) player.Died += () =>
            {
                if (Resurrection.WillRise(player)) return;   // a life left: he'll be raised, the fight goes on
                Music.Stop(1.5f); StartCoroutine(Restart());
            };
            Music.Play("music_dungeon", 2f);   // the street theme comes back as Felipe climbs out
            nextDrip = Time.time + UnityEngine.Random.Range(1.5f, 4f);
            if (card) areaShown = 0;
            // Rooms where something's already going on when Felipe gets there.
            foreach (var e in encounters)
            {
                if (!e.ritual) continue;
                var here = new System.Collections.Generic.List<(GameObject, Vector2)>();
                foreach (var s in e.spawns) if (s.wave == 0 && s.prefab) here.Add((s.prefab, s.position));
                e.live = CultistRitual.Create(e.ritualCentre, e.ritualRadii, here);
            }
            if (entryFrom != Vector2.zero && player) StartCoroutine(Enter());
            else if (card) card.Show();
        }

        // Down the last of the stone steps from the club above and out of the arch, eyes adjusting to the dark.
        IEnumerator Enter()
        {
            Entering = true;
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
            Entering = false;
            if (card) card.Show();
        }

        float nextDrip;

        // Water dripping somewhere in the dark, now and then.
        void Drips()
        {
            if (Time.time < nextDrip) return;
            nextDrip = Time.time + UnityEngine.Random.Range(2.5f, 7f);
            Sfx.Play("drip_" + UnityEngine.Random.Range(0, 3), UnityEngine.Random.Range(0.25f, 0.5f), 1f, 0.12f);
        }

        void Update()
        {
            fade = Mathf.MoveTowards(fade, fadeTarget, Time.unscaledDeltaTime * 1.4f);
            titleAlpha = Mathf.MoveTowards(titleAlpha, 0f, Time.deltaTime * 0.3f);
            goAlpha = Mathf.MoveTowards(goAlpha, 0f, Time.deltaTime * 0.25f);
            if (!Exiting) Drips();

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

            if (!Fighting && Vector2.Distance(Feet(player.transform), ladderBase) < 0.75f)
                StartCoroutine(ClimbOut());
        }

        // Felipe is down for good (no resurrection coming).
        bool GameOver => player.IsDead && !Resurrection.WillRise(player);

        static Vector2 Feet(Transform t) => (Vector2)t.position + Vector2.down * 0.38f;

        bool bossTitle;

        void ShowTitle(string title, string sub, bool boss = false)
        {
            if (string.IsNullOrEmpty(title)) return;
            titleText = title; subText = sub; titleAlpha = 1.6f;   // >1 holds it fully visible for a moment
            bossTitle = boss;
        }

        IEnumerator Fight(DungeonEncounter e)
        {
            Fighting = true;
            foreach (var g in e.closeOnEnter) if (g) g.Close();
            if (cameraFollow) cameraFollow.Bounds = e.arena;
            if (e.live) yield return e.live.Interrupt(player ? player.transform : null);   // he walks in on them
            else yield return new WaitForSeconds(0.6f);

            int last = 0;
            foreach (var s in e.spawns) last = Mathf.Max(last, s.wave);
            for (int w = 0; w <= last; w++)
            {
                foreach (var s in e.spawns)
                {
                    if (s.wave != w || !s.prefab || EnemyEntrance.InPlace(s.prefab)) continue;   // ghosts come last, below
                    if (e.live && w == 0) continue;   // the ritual's cultists are already here
                    // In from off-screen; the boss walks all the way in before his name card comes up.
                    var spawned = EnemyEntrance.Spawn(this, s.prefab, s.position, out var walk);
                    if (s.boss) { yield return walk; yield return BossEntrance(e, spawned); }
                    yield return new WaitForSeconds(0.3f);
                }
                if (Boss)
                {
                    yield return new WaitUntil(() => Boss == null || Boss.IsDead || GameOver);
                    if (GameOver) yield break;
                    yield return new WaitWhile(() => Resurrection.WillRise(player));   // he fell as the boss did: K.O. once he's back up
                    yield return BossDown();
                }
                // Ghosts only haunt an empty room: they rise once everyone else in the wave is down.
                bool ghosts = false;
                foreach (var s in e.spawns) if (s.wave == w && EnemyEntrance.InPlace(s.prefab)) ghosts = true;
                if (ghosts)
                {
                    yield return new WaitUntil(() => EnemyBrain.Alive == 0 || GameOver);
                    if (GameOver) yield break;
                    yield return new WaitForSeconds(0.6f);
                    foreach (var s in e.spawns)
                    {
                        if (s.wave != w || !EnemyEntrance.InPlace(s.prefab)) continue;
                        EnemyEntrance.Spawn(this, s.prefab, s.position, out _);
                        yield return new WaitForSeconds(0.3f);
                    }
                }
                yield return new WaitUntil(() => EnemyBrain.Alive == 0 || GameOver);
                if (GameOver) yield break;
                yield return new WaitForSeconds(0.5f);
            }

            Sfx.Play("wave_clear", 0.8f, 1f, 0f);
            if (player.TryGetComponent(out CharacterAnimator anim)) anim.Celebrate();
            foreach (var g in e.openOnClear) if (g) g.Open();
            if (cameraFollow) cameraFollow.Bounds = levelBounds;
            goAlpha = 1.4f;
            Fighting = false;
        }

        // The boss steps out: he holds still and shows off while his name card comes up and the boss music kicks in.
        IEnumerator BossEntrance(DungeonEncounter e, GameObject boss)
        {
            Boss = boss.GetComponent<Health>();
            bossName = string.IsNullOrEmpty(e.bossTitle) ? boss.name.Replace("(Clone)", "") : e.bossTitle;
            var brain = boss.GetComponent<EnemyBrain>();
            if (brain) brain.Paused = true;
            bossIntroPlaying = true;
            yield return null;   // let him wake up (Start) before he's posed
            if (boss && boss.TryGetComponent(out TopDownMover bm))
                bm.FaceTowards(new Vector2(Mathf.Sign(player.transform.position.x - boss.transform.position.x), 0f));
            if (boss && boss.TryGetComponent(out CharacterAnimator ba)) ba.Celebrate();
            ShowTitle(bossName, e.bossSubtitle, boss: true);
            Sfx.Play("stinger", 0.55f, 1f, 0f);
            if (cameraFollow) cameraFollow.Shake(0.12f, 0.4f);
            if (!string.IsNullOrEmpty(e.bossMusic)) Music.Play(e.bossMusic, 0.4f);
            yield return new WaitForSeconds(e.bossIntro);
            bossIntroPlaying = false;
            if (brain && Boss && !Boss.IsDead) brain.Paused = false;
        }

        // The boss falls: the big K.O., then the dungeon's own music comes back.
        IEnumerator BossDown()
        {
            var fallen = Boss;
            Music.Stop(0.6f);
            var finish = FindAnyObjectByType<FinishSequence>();
            if (finish) yield return finish.KO(fallen ? fallen.transform : null);
            Boss = null;
            Music.Play("music_dungeon", 2f);
        }

        IEnumerator ClimbOut()
        {
            Exiting = true;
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
            Resurrection.CarryOver = true;   // his remaining lives come with him onto the street
            SceneManager.LoadScene(nextScene);
        }

        IEnumerator Restart()
        {
            var finish = FindAnyObjectByType<FinishSequence>();
            if (finish) yield return finish.GameOver(player ? player.transform : null);   // ends on a black screen
            else yield return new WaitForSeconds(restartDelay);
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }

        void OnGUI()
        {
            if (PauseMenu.IsOpen) return;   // IMGUI draws over UI Toolkit: keep the pause menu on top
            label ??= new GUIStyle(GUI.skin.label) { fontSize = 18, normal = { textColor = Color.white } };
            big ??= new GUIStyle(label) { fontSize = 40, alignment = TextAnchor.MiddleCenter };
            titleStyle ??= new GUIStyle(label) { fontSize = 44, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            subStyle ??= new GUIStyle(label) { fontSize = 20, fontStyle = FontStyle.Italic, alignment = TextAnchor.MiddleCenter };

            if (player != null && !Exiting)
            {
                GUI.color = new Color(0, 0, 0, 0.6f);
                GUI.DrawTexture(new Rect(16, 16, 260, 22), Texture2D.whiteTexture);
                GUI.color = Color.Lerp(new Color(0.9f, 0.2f, 0.2f), new Color(0.3f, 0.9f, 0.4f), player.Normalized);
                GUI.DrawTexture(new Rect(18, 18, 256 * player.Normalized, 18), Texture2D.whiteTexture);
                GUI.color = Color.white;
                Hud.Text(new Rect(16, 40, 400, 26), $"HP {player.Current}/{player.Max}" + (Fighting ? $"    Enemies {EnemyBrain.Alive}" : ""), label);
                Resurrection.DrawLives(286, 16);
                Hud.ControlsHint(label);

                // Boss health bar along the bottom.
                if (Boss != null && !Boss.IsDead && !bossIntroPlaying)
                {
                    float pw = BossPortrait.Width(Boss);
                    float w = Mathf.Min(720f, Screen.width - 80f - pw), bx = (Screen.width - w + pw) * 0.5f, by = Screen.height - 86f;
                    bool frenzied = Boss.TryGetComponent(out ShiaBoss shia) && shia.Frenzied;
                    float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 6f);
                    BossPortrait.Draw(Boss, new Rect(bx, by, w, 18), frenzied ? new Color(1f, 0.45f, 0.1f, 0.4f + 0.5f * pulse) : default);
                    GUI.color = new Color(0, 0, 0, 0.7f);
                    GUI.DrawTexture(new Rect(bx - 3, by - 3, w + 6, 24), Texture2D.whiteTexture);
                    GUI.color = frenzied ? Color.Lerp(new Color(0.95f, 0.3f, 0.05f), new Color(1f, 0.65f, 0.15f), pulse) : new Color(0.85f, 0.12f, 0.1f);
                    GUI.DrawTexture(new Rect(bx, by, w * Boss.Normalized, 18), Texture2D.whiteTexture);
                    GUI.color = frenzied ? new Color(1f, 0.7f, 0.35f) : Color.white;
                    Hud.Text(new Rect(bx, by - 28, w, 26), frenzied ? bossName + "  -  FRENZY" : bossName, label);
                    GUI.color = Color.white;
                }
            }

            if (titleAlpha > 0f)
            {
                float a = Mathf.Clamp01(titleAlpha);
                float y = Screen.height * 0.2f;
                GUI.color = new Color(0, 0, 0, a * 0.8f);
                GUI.Label(new Rect(3, y + 3, Screen.width, 60), titleText, titleStyle);
                GUI.color = bossTitle ? new Color(1f, 0.22f, 0.15f, a) : new Color(0.86f, 0.8f, 0.92f, a);
                GUI.Label(new Rect(0, y, Screen.width, 60), titleText, titleStyle);
                GUI.color = bossTitle ? new Color(1f, 0.85f, 0.75f, a) : new Color(0.75f, 0.35f, 0.35f, a);
                Hud.Text(new Rect(0, y + 54, Screen.width, 30), subText, subStyle);
            }

            if (goAlpha > 0f && !Fighting && !Exiting && player)
            {
                // The next fight's trigger, or once the boss is down, the ladder up to the manhole.
                Vector2 feet = Feet(player.transform);
                Vector2 target = encounterIndex < encounters.Length ? new Vector2(encounters[encounterIndex].triggerX + 0.5f, feet.y) : ladderBase;
                GoSign.Draw(goAlpha, feet, target);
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

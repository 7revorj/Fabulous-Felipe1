using System;
using System.Collections;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Random = UnityEngine.Random;

namespace Ghastly
{
    [Serializable]
    public class BasementEncounter
    {
        public string name;
        [Tooltip("The fight starts when the player walks past this x.")]
        public float triggerX;
        [Tooltip("The camera stays inside this rect until the room is cleared.")]
        public Rect arena;
        public CrowdWall[] closeOnEnter;
        public CrowdWall[] openOnClear;
        public DungeonSpawn[] spawns;
        [Tooltip("A boss already standing in the room (the DJ in his booth). He takes over once every wave is down: " +
                 "name card, boss health bar, and a K.O. when he falls.")]
        public DJBoss boss;
        public string bossTitle;
        public string bossSubtitle;
        [Tooltip("What he says into the mic as the music cuts out.")]
        public string bossLine;
        [Tooltip("Optional second line, once the first has been read: the punchline, with his name card.")]
        public string bossLine2;
        [Tooltip("His fight track (Resources/Music), dropped in from the top when the fight starts; ClubBeat locks to it.")]
        public string bossMusic = "music_djboss";
        [Tooltip("Seconds from the music cutting out to him starting to fight.")]
        public float bossIntro = 3f;
    }

    /// <summary>
    /// Level 3, the first level: the basement of a nightclub, drowned in fog and strobe. Opens on a cutscene of
    /// Felipe coming down the stairs into the club (the music muffled until he's in the room) and walking past the
    /// bar, where the bartender slides him a bottle. Then two fights on and past the dance floor, where the crowd
    /// packs in to box him in and the enemies are silhouettes. It ends when he finds the old iron door at the back:
    /// a cutscene of him forcing it open onto stone steps going down, which loads the dungeon (level 2).
    /// Built by AgentScripts/BasementStage.cs.
    /// </summary>
    public class BasementLevel : MonoBehaviour
    {
        [SerializeField] Health player;
        [SerializeField] CameraFollow cameraFollow;
        [SerializeField] Rect levelBounds = new(0, -6, 64, 12);
        [SerializeField] DungeonArea[] areas;
        [SerializeField] BasementEncounter[] encounters;
        [SerializeField] LevelCard card;
        [SerializeField] BasementFallbackFx fallbackFx;
        [SerializeField] Sprite circle;

        [Header("Intro: down the stairs and past the bar (feet positions)")]
        [SerializeField] Vector2 stairTop = new(1.2f, 5.8f);
        [SerializeField] Vector2 stairBottom = new(5.2f, 1.3f);
        [SerializeField] int steps = 12;
        [SerializeField] float stepTime = 0.15f;   // seconds per tread on the way down
        [SerializeField] float barWalkY = 0.35f;
        [SerializeField] float pauseAtX = 10.4f;
        [SerializeField] Transform bartender;
        [SerializeField] Transform bottle;
        [SerializeField] Vector2 bottleFrom = new(13.3f, 2.6725f), bottleTo = new(10.8f, 2.6725f);

        [Header("Exit: the old iron door")]
        [SerializeField] SpriteRenderer door;
        [SerializeField] Sprite doorOpen;
        [SerializeField] Vector2 doorFeet = new(61f, 1.2f);
        [SerializeField] Light2D doorLight;
        [SerializeField] string nextScene = "Dungeon";
        [SerializeField] float restartDelay = 2f;

        public bool Fighting { get; private set; }
        public bool InCutscene { get; private set; }
        public bool Exiting { get; private set; }
        public bool ExitFound { get; private set; }
        /// <summary>The boss of the current room, while he's up.</summary>
        public Health Boss { get; private set; }

        int areaShown = -1, encounterIndex;
        float titleAlpha, goAlpha, fade = 1f, fadeTarget;
        string titleText, subText, bossName;
        bool bossTitle, bossIntroPlaying;
        GUIStyle titleStyle, subStyle, label, big;
        AudioSource crowd, draft;
        Transform holder;   // inactive: enemies are made here so their silhouette is in place before they wake

        static readonly Type Silhouette = Type.GetType("Ghastly.ClubSilhouette");
        static readonly Color FallbackShade = new(0.07f, 0.05f, 0.1f);

        void Start()
        {
            if (cameraFollow) cameraFollow.Bounds = levelBounds;
            holder = new GameObject("[Spawn Holder]").transform;
            holder.gameObject.SetActive(false);
            if (player) player.Died += () =>
            {
                if (Resurrection.WillRise(player)) return;
                Music.Stop(1.5f); StartCoroutine(Restart());
            };
            foreach (var d in FindObjectsByType<Dancer>(FindObjectsInactive.Include)) Shade(d.gameObject);
            if (bartender) Shade(bartender.gameObject);
            crowd = Loop("club_crowd", 0.12f);
            StartCoroutine(Intro());
        }

        // ------------------------------------------------------------------ helpers

        AudioSource Loop(string sfx, float volume)
        {
            var clip = Resources.Load<AudioClip>("Sfx/" + sfx);
            if (!clip) return null;
            var s = gameObject.AddComponent<AudioSource>();
            s.clip = clip; s.loop = true; s.volume = volume * Sfx.Volume; s.spatialBlend = 0f; s.Play();
            return s;
        }

        static bool Has(string music) => Resources.Load<AudioClip>("Music/" + music);

        void PlayMusic(string name, float fade, bool keepTime = false)
        {
            if (Has(name)) Music.Play(name, fade, keepTime);
            else if (!Has("music_club")) Music.Play("music_stage", fade);   // until the club track exists
        }

        void SetCalm(bool calm)
        {
            if (fallbackFx) fallbackFx.Calm = calm;
            var atmo = GetComponent("ClubAtmosphere");
            if (!atmo) return;
            var t = atmo.GetType();
            var f = t.GetField("Calm", BindingFlags.Public | BindingFlags.Instance);
            if (f != null) f.SetValue(atmo, calm);
            else t.GetProperty("Calm", BindingFlags.Public | BindingFlags.Instance)?.SetValue(atmo, calm);
        }

        /// <summary>Turns a character or dancer into a silhouette (ClubSilhouette when it exists, a dark tint until then).</summary>
        static void Shade(GameObject go)
        {
            var apply = Silhouette?.GetMethod("Apply", BindingFlags.Public | BindingFlags.Static);
            if (apply != null) { apply.Invoke(null, new object[] { go }); return; }
            foreach (var sr in go.GetComponentsInChildren<SpriteRenderer>(true))
            {
                if (sr.GetComponentInParent<WorldHealthBar>(true) || sr.name == "Shadow" || sr.name == "Slash" || sr.transform.parent && sr.transform.parent.name.StartsWith("HealthBar")) continue;
                var c = FallbackShade; c.a = sr.color.a; sr.color = c;
            }
        }

        // Spawns an enemy just off-screen in its lane; it walks in through the crowd to its spot (a ghost rises out of
        // smoke on the spot instead).
        GameObject SpawnEnemy(GameObject prefab, Vector2 at)
        {
            var go = Instantiate(prefab, EnemyEntrance.StartPoint(prefab, at), Quaternion.identity, holder);
            Shade(go);
            go.transform.SetParent(null, true);   // wakes up now, recording the shaded colour as its own
            StartCoroutine(EnemyEntrance.Enter(go, at));
            return go;
        }

        static Vector2 Feet(Transform t) => (Vector2)t.position + Vector2.down * 0.38f;
        static float Smooth(float u) { u = Mathf.Clamp01(u); return u * u * (3f - 2f * u); }

        // Felipe as a puppet for a cutscene: no control, no physics, no HUD bits.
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

        // Walks Felipe's feet to a point at a walking pace, the walk cycle playing and him facing the way he goes.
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
            t.position = stairTop + Vector2.up * 0.38f;
            mover.FaceTowards(Vector2.right);
            PlayMusic("music_club_muffled", 0.5f);
            fade = 1f; fadeTarget = 0f;
            yield return new WaitForSeconds(0.6f);

            // Down the stairs, a step at a time, the thump of the club growing.
            Vector2 step = (stairBottom - stairTop) / steps;
            for (int i = 0; i < steps; i++)
            {
                Vector2 a = Feet(t), b = stairTop + step * (i + 1);
                Sfx.Play("stairs_step_" + (i % 3), 0.55f, 1f, 0.06f);
                if (crowd) crowd.volume = Mathf.Lerp(0.12f, 0.35f, (i + 1f) / steps) * Sfx.Volume;
                for (float u = 0f; u < 1f; u += Time.deltaTime / stepTime)
                {
                    // Forward along the flight, then the drop onto the next tread.
                    Vector2 p = new(Mathf.Lerp(a.x, b.x, Smooth(u)), Mathf.Lerp(a.y, b.y, u * u));
                    t.position = p + Vector2.up * 0.38f;
                    if (anim) anim.SetFloat("Speed", 2.4f);
                    yield return null;
                }
            }
            t.position = stairBottom + Vector2.up * 0.38f;

            // Through the door at the bottom and into the room: the music opens up.
            PlayMusic("music_club", 1.4f, keepTime: true);
            if (crowd) crowd.volume = 0.5f * Sfx.Volume;
            SetCalm(false);
            yield return Walk(new Vector2(stairBottom.x + 1.3f, barWalkY), 2.6f);

            // Past the bar. The bartender slides a bottle down to him; he blows a kiss, and he's yours.
            yield return Walk(new Vector2(pauseAtX, barWalkY), 2.6f);
            if (bottle)
            {
                Sfx.Play("bottle_slide", 0.7f, 1f, 0f);
                for (float u = 0f; u < 1f; u += Time.deltaTime / 0.75f)
                {
                    float e = 1f - (1f - u) * (1f - u);   // slides, slowing
                    bottle.position = Vector2.Lerp(bottleFrom, bottleTo, e);
                    yield return null;
                }
                bottle.position = bottleTo;
                Sfx.Play("glass_clink", 0.7f, 1f, 0.05f);
            }
            mover.FaceTowards(Vector2.right);
            yield return new WaitForSeconds(0.25f);
            if (anim) anim.SetTrigger("Kiss");
            Sfx.PlayNext("kiss", 0.8f, 1f, 0.06f);

            Puppet(false);
            if (card) card.Show();
            areaShown = 0;   // the card stands in for the first area's title
        }

        // ------------------------------------------------------------------ play

        void Update()
        {
            fade = Mathf.MoveTowards(fade, fadeTarget, Time.unscaledDeltaTime * 1.1f);
            titleAlpha = Mathf.MoveTowards(titleAlpha, 0f, Time.deltaTime * 0.3f);
            goAlpha = Mathf.MoveTowards(goAlpha, 0f, Time.deltaTime * 0.25f);

            if (Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame && !Exiting)
                SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);

            if (doorLight && ExitFound && !Exiting) doorLight.intensity = 1.6f + 0.5f * Mathf.Sin(Time.time * 2.2f);

            if (player == null || player.IsDead || InCutscene || Exiting) return;
            float x = player.transform.position.x;

            for (int i = areas.Length - 1; i >= 0; i--)
                if (x >= areas[i].startX)
                {
                    if (i > areaShown) { areaShown = i; ShowTitle(areas[i].title, areas[i].subtitle); }
                    break;
                }

            if (!Fighting && encounterIndex < encounters.Length && x >= encounters[encounterIndex].triggerX)
                StartCoroutine(Fight(encounters[encounterIndex++]));

            if (ExitFound && !Fighting && Vector2.Distance(Feet(player.transform), doorFeet) < 1.5f)
                StartCoroutine(ExitThroughDoor());
        }

        bool GameOver => player.IsDead && !Resurrection.WillRise(player);

        void ShowTitle(string title, string sub, bool boss = false)
        {
            if (string.IsNullOrEmpty(title)) return;
            titleText = title; subText = sub; titleAlpha = 1.6f;   // >1 holds it fully visible for a moment
            bossTitle = boss;
        }

        IEnumerator Fight(BasementEncounter e)
        {
            Fighting = true;
            foreach (var w in e.closeOnEnter) if (w) w.Close();
            if (cameraFollow) cameraFollow.Bounds = e.arena;
            yield return new WaitForSeconds(0.6f);

            int last = 0;
            foreach (var s in e.spawns) last = Mathf.Max(last, s.wave);
            for (int w = 0; w <= last; w++)
            {
                foreach (var s in e.spawns)
                {
                    if (s.wave != w || !s.prefab || EnemyEntrance.InPlace(s.prefab)) continue;   // ghosts come last, below
                    SpawnEnemy(s.prefab, s.position);   // walks in from off-screen
                    yield return new WaitForSeconds(0.3f);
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
                        SpawnEnemy(s.prefab, s.position);
                        yield return new WaitForSeconds(0.3f);
                    }
                }
                yield return new WaitUntil(() => EnemyBrain.Alive == 0 || GameOver);
                if (GameOver) yield break;
                yield return new WaitForSeconds(0.5f);
            }

            if (e.boss)
            {
                yield return BossFight(e);
                if (GameOver) yield break;
            }

            Sfx.Play("wave_clear", 0.8f, 1f, 0f);
            if (player.TryGetComponent(out CharacterAnimator anim)) anim.Celebrate();
            foreach (var w in e.openOnClear) if (w) w.Open();
            if (cameraFollow) cameraFollow.Bounds = levelBounds;
            Fighting = false;
            if (encounterIndex >= encounters.Length) FindTheWayOut();
            else goAlpha = 1.4f;
        }

        // The floor is clear and the DJ takes it personally: the record scratches to a stop, he grabs the mic, his name
        // card comes up, and the track drops back in from the top so the fight starts on a downbeat.
        IEnumerator BossFight(BasementEncounter e)
        {
            var dj = e.boss;
            Boss = dj.GetComponent<Health>();
            bossName = string.IsNullOrEmpty(e.bossTitle) ? dj.name : e.bossTitle;
            bossIntroPlaying = true;

            Music.Stop(0.15f);
            Sfx.Play("title_swish", 1f, 0.45f, 0f);   // the scratch
            if (crowd) crowd.volume *= 0.4f;
            if (cameraFollow) cameraFollow.Shake(0.1f, 0.3f);
            yield return new WaitForSeconds(0.6f);

            // "It seems nobody told you..." ... then the punchline lands with the arms-up pose and his name card. His lines
            // go in the dialogue box (as in the ending), each waiting until it's been read.
            bool two = !string.IsNullOrEmpty(e.bossLine2);
            if (two) yield return dj.Speak(e.bossLine);
            dj.ShowOff(e.bossIntro);
            ShowTitle(bossName, e.bossSubtitle, boss: true);
            Sfx.Play("stinger", 0.55f, 1f, 0f);
            if (cameraFollow) cameraFollow.Shake(0.14f, 0.4f);
            float cardAt = Time.time;
            yield return dj.Speak(two ? e.bossLine2 : e.bossLine);
            // Let the name card have its moment if the line was read quickly.
            float left = Mathf.Max(0.5f, e.bossIntro - 1.4f) - (Time.time - cardAt);
            if (left > 0f) yield return new WaitForSeconds(left);

            PlayMusic(Has(e.bossMusic) ? e.bossMusic : "music_club", 0.05f);   // from sample 0: ClubBeat locks bar 1 to it
            if (crowd) crowd.volume = 0.5f * Sfx.Volume;
            yield return new WaitForSeconds(0.8f);
            bossIntroPlaying = false;
            dj.Activate();

            yield return new WaitUntil(() => Boss == null || Boss.IsDead || GameOver);
            if (GameOver) yield break;
            yield return new WaitWhile(() => Resurrection.WillRise(player));   // he fell as the boss did: K.O. once he's back up

            // The big K.O.; the decks run on by themselves.
            var fallen = Boss;
            Music.Stop(0.6f);
            var finish = FindAnyObjectByType<FinishSequence>();
            if (finish) yield return finish.KO(fallen ? fallen.transform : null);
            Boss = null;
            PlayMusic("music_club", 2f);
        }

        // A burst from the fog machine (the door to the stair down).
        void Emerge(Vector2 at)
        {
            Sfx.Play("smoke_hiss", 0.45f, 1f, 0.1f);
            if (!circle) return;
            for (int i = 0; i < 10; i++)
            {
                var go = new GameObject("Smoke");
                go.transform.position = at + new Vector2(Random.Range(-0.7f, 0.7f), Random.Range(-0.2f, 0.9f));
                go.transform.localScale = Vector3.one * Random.Range(0.5f, 0.95f);
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = circle;
                sr.color = Random.value < 0.5f ? new Color(0.72f, 0.8f, 0.88f, 0.5f) : new Color(0.55f, 0.75f, 0.95f, 0.5f);
                sr.sortingOrder = 3000;
                go.AddComponent<FadeOut>();
            }
        }

        // The last room is clear: cold air from under the old door at the back, and a light seeping out.
        void FindTheWayOut()
        {
            ExitFound = true;
            draft = Loop("stone_wind", 0.5f);
            if (doorLight) doorLight.enabled = true;
            ShowTitle("THE WAY OUT", "Cold air, from somewhere below");
            goAlpha = 1.4f;
        }

        // ------------------------------------------------------------------ exit

        IEnumerator ExitThroughDoor()
        {
            Exiting = true;
            Puppet(true);
            SetCalm(true);
            var t = player.transform;
            var anim = t.GetComponentInChildren<Animator>();
            var mover = player.GetComponent<TopDownMover>();

            yield return Walk(doorFeet, 2.4f);
            mover.FaceTowards(Vector2.right);
            yield return new WaitForSeconds(0.35f);

            // Shoulder into it: the iron grinds, gives, and swings in onto old stone steps going down.
            if (anim) anim.SetTrigger("Attack");
            Sfx.Play("door_iron_grind", 0.9f, 1f, 0f);
            if (cameraFollow) cameraFollow.Shake(0.15f, 0.6f);
            yield return new WaitForSeconds(0.7f);
            if (door && doorOpen) door.sprite = doorOpen;
            if (cameraFollow) cameraFollow.Shake(0.25f, 0.3f);
            Emerge(doorFeet + Vector2.up * 0.4f);
            if (doorLight) { doorLight.intensity = 1.6f; doorLight.pointLightOuterRadius *= 1.4f; }
            PlayMusic("music_club_muffled", 1.6f, keepTime: true);
            if (crowd) crowd.volume *= 0.5f;
            if (draft) draft.volume = 0.8f * Sfx.Volume;
            yield return new WaitForSeconds(0.9f);

            // In and down: he steps through, sinking into the dark of the stairwell.
            // His sprites are looked up every frame: the strobe's overlay copies and afterimages (and anything else
            // parented to him) come and go, and a renderer cached here could be destroyed mid-walk, which threw and
            // stopped the level from ever loading the Dungeon.
            var renderers = new System.Collections.Generic.List<SpriteRenderer>();
            Vector2 from = Feet(t), into = doorFeet + Vector2.up * 0.75f;
            for (int i = 0; i < 4; i++) Sfx.Play("stairs_step_" + (i % 3), 0.4f - i * 0.07f, 0.9f, 0.05f, i * 0.3f);
            for (float u = 0f; u < 1f; u += Time.deltaTime / 1.3f)
            {
                t.position = Vector2.Lerp(from, into, u) + Vector2.up * 0.38f;
                if (anim) anim.SetFloat("Speed", 1.4f);
                t.GetComponentsInChildren(renderers);
                foreach (var r in renderers)
                {
                    if (!r || !r.enabled) continue;
                    var c = Color.Lerp(Color.white, new Color(0.2f, 0.25f, 0.4f), u); c.a = 1f - Smooth((u - 0.35f) / 0.65f);
                    r.color = c;
                }
                yield return null;
            }

            fadeTarget = 1f;
            Music.Stop(1.2f);
            yield return new WaitUntil(() => fade >= 1f);
            Sfx.Play("door_iron_slam", 0.6f, 1f, 0f);
            yield return new WaitForSeconds(0.6f);
            Resurrection.CarryOver = true;   // his remaining lives come with him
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
            if (PauseMenu.IsOpen) return;   // IMGUI draws over UI Toolkit: keep the pause menu on top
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
                Hud.Text(new Rect(16, 40, 400, 26), $"HP {player.Current}/{player.Max}" + (Fighting ? $"    Enemies {EnemyBrain.Alive}" : ""), label);
                Resurrection.DrawLives(286, 16);
                Hud.ControlsHint(label);
            }

            // Boss health bar along the bottom.
            if (Boss != null && !Boss.IsDead && !bossIntroPlaying && !InCutscene && !Exiting)
            {
                float pw = BossPortrait.Width(Boss);
                float w = Mathf.Min(720f, Screen.width - 80f - pw), bx = (Screen.width - w + pw) * 0.5f, by = Screen.height - 86f;
                bool frenzied = Boss.TryGetComponent(out DJBoss dj) && dj.Frenzied;
                float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 6f);
                BossPortrait.Draw(Boss, new Rect(bx, by, w, 18), frenzied ? new Color(0.3f, 0.85f, 1f, 0.4f + 0.5f * pulse) : default);
                GUI.color = new Color(0, 0, 0, 0.7f);
                GUI.DrawTexture(new Rect(bx - 3, by - 3, w + 6, 24), Texture2D.whiteTexture);
                GUI.color = frenzied ? Color.Lerp(new Color(1f, 0.15f, 0.6f), new Color(0.3f, 0.85f, 1f), pulse) : new Color(1f, 0.2f, 0.55f);
                GUI.DrawTexture(new Rect(bx, by, w * Boss.Normalized, 18), Texture2D.whiteTexture);
                GUI.color = frenzied ? new Color(0.6f, 0.95f, 1f) : Color.white;
                GUI.Label(new Rect(bx, by - 28, w, 26), frenzied ? bossName + "  -  FRENZY" : bossName, label);
                GUI.color = Color.white;
            }

            if (titleAlpha > 0f)
            {
                float a = Mathf.Clamp01(titleAlpha);
                float y = Screen.height * 0.2f;
                GUI.color = new Color(0, 0, 0, a * 0.8f);
                GUI.Label(new Rect(3, y + 3, Screen.width, 60), titleText, titleStyle);
                GUI.color = bossTitle ? new Color(1f, 0.25f, 0.55f, a) : new Color(1f, 0.85f, 0.97f, a);
                GUI.Label(new Rect(0, y, Screen.width, 60), titleText, titleStyle);
                GUI.color = new Color(0.55f, 0.85f, 1f, a);
                Hud.Text(new Rect(0, y + 54, Screen.width, 30), subText, subStyle);
            }

            if (goAlpha > 0f && !Fighting && !Exiting && !InCutscene && player)
            {
                // The next fight's trigger, or once the club is clear, the old iron door.
                Vector2 feet = Feet(player.transform);
                Vector2 target = encounterIndex < encounters.Length ? new Vector2(encounters[encounterIndex].triggerX + 0.5f, feet.y) : doorFeet;
                GoSign.Draw(goAlpha, feet, target, new Color(1f, 0.5f, 0.85f));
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

using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace Ghastly
{
    /// <summary>
    /// What every level shares, so a new level is only its own set pieces:
    /// - the player's death: a life left and he's raised (Resurrection); none, and GAME OVER, then the level restarts;
    ///   R restarts at once (testing);
    /// - the level's music (and back to it after a boss), area title cards as Felipe walks into each area;
    /// - the fight rooms (<see cref="Encounter"/>, run in LevelController.Encounters.cs): triggered by x, barriers, waves,
    ///   ghosts, bosses walking in or already in the room, name cards, the K.O.;
    /// - the way out: once <see cref="ExitOpen"/>, walking to <see cref="ExitFeet"/> plays the level's
    ///   <see cref="ExitSequence"/>, then his remaining lives carry over and <c>nextScene</c> loads;
    /// - the screen fade, cutscene helpers (<see cref="Puppet"/>, <see cref="Walk"/>) and the HUD: HP, lives,
    ///   controls, boss bar, title cards, the GO sign.
    /// Subclasses: ManorLevel, BasementLevel, DungeonLevel, StreetLevel. Override Start/Update/OnGUI/OnDestroy
    /// calling base, and the hooks below. Field names are what the scenes and AgentScripts stage builders use: keep them.
    /// </summary>
    public abstract partial class LevelController : MonoBehaviour
    {
        /// <summary>From Felipe's root to his feet.</summary>
        protected const float FeetOffset = 0.38f;

        [SerializeField] protected Health player;
        [SerializeField] protected CameraFollow cameraFollow;
        [SerializeField] protected Rect levelBounds = new(0, -6, 72, 12);
        [SerializeField] protected LevelArea[] areas = Array.Empty<LevelArea>();
        [SerializeField] protected Encounter[] encounters = Array.Empty<Encounter>();
        [Tooltip("The LEVEL card, shown once he's in (it stands in for the first area's title).")]
        [SerializeField] protected LevelCard card;
        [Tooltip("The level's music (Resources/Music). Empty = the level's default.")]
        [SerializeField] protected string music;
        [SerializeField] protected string nextScene;
        [Tooltip("Seconds before a restart when there's no GAME OVER sequence in the scene.")]
        [SerializeField] protected float restartDelay = 2f;

        public Health Player => player;
        /// <summary>A fight room is on.</summary>
        public bool Fighting { get; protected set; }
        /// <summary>The player has no control (an intro, a set piece, a boss's entrance); the HUD hides.</summary>
        public bool InCutscene { get; protected set; }
        /// <summary>He's on his way out to the next scene.</summary>
        public bool Exiting { get; protected set; }
        /// <summary>The boss currently up, if any (boss bar).</summary>
        public Health Boss { get; protected set; }
        public int EnemiesAlive => EnemyBrain.Alive;
        /// <summary>A fight room was cleared (or the final boss beaten): the player celebrates.</summary>
        public event Action WaveCleared;

        protected int encounterIndex, areaShown = -1;
        protected string bossName;
        protected bool bossIntroPlaying;
        protected float fade = 1f, fadeTarget, fadeSpeed = 1.4f, goAlpha;
        float titleAlpha;
        string titleText, subText;
        bool bossTitle;
        protected GUIStyle label;
        GUIStyle titleStyle, subStyle;

        /// <summary>Felipe is down for good (no resurrection coming).</summary>
        protected bool GameOver => player && player.IsDead && !Resurrection.WillRise(player);
        /// <summary>Every fight room is done.</summary>
        public bool AllCleared => encounterIndex >= encounters.Length && !Fighting;
        protected string LevelMusic => string.IsNullOrEmpty(music) ? DefaultMusic : music;

        // ---------------- Hooks ----------------

        protected virtual string DefaultMusic => "music_stage";
        /// <summary>Whether walking to <see cref="ExitFeet"/> leaves the level yet.</summary>
        protected virtual bool ExitOpen => false;
        protected virtual Vector2 ExitFeet => default;
        protected virtual float ExitReach => 0.8f;
        /// <summary>The walk out (stairs, door, ladder). The base then carries his lives over and loads the next scene.</summary>
        protected virtual IEnumerator ExitSequence() { yield break; }
        /// <summary>Called every frame while he's free to play (not dead, in a cutscene or leaving), after the base checks.</summary>
        protected virtual void WhilePlaying(float x) { }
        /// <summary>The last fight room is clear.</summary>
        protected virtual void OnAllCleared() { }
        protected virtual Color TitleColor(bool boss) => boss ? new Color(1f, 0.22f, 0.15f) : new Color(0.86f, 0.8f, 0.92f);
        protected virtual Color SubtitleColor(bool boss) => boss ? new Color(1f, 0.85f, 0.75f) : new Color(0.75f, 0.35f, 0.35f);
        protected virtual Color? GoColor => null;
        /// <summary>Hide the whole HUD (e.g. during the ending).</summary>
        protected virtual bool HudHidden => false;
        protected virtual bool ShowControls => true;

        /// <summary>Play a track (subclasses may fall back to another when it's missing).</summary>
        protected virtual void PlayMusic(string track, float fadeTime, bool keepTime = false) => Music.Play(track, fadeTime, keepTime);

        // ---------------- Lifecycle ----------------

        protected virtual void Start()
        {
            if (cameraFollow) cameraFollow.Bounds = levelBounds;
            if (player) player.Died += OnPlayerDied;
            if (card) areaShown = 0;   // the card stands in for the first area's title
            SetUpRituals();
        }

        protected virtual void OnDestroy()
        {
            if (player) player.Died -= OnPlayerDied;
        }

        void OnPlayerDied()
        {
            if (Resurrection.WillRise(player)) return;   // a life left: he'll be raised, the fight goes on
            Music.Stop(1.5f);
            StartCoroutine(Restart());
        }

        protected virtual void Update()
        {
            fade = Mathf.MoveTowards(fade, fadeTarget, Time.unscaledDeltaTime * fadeSpeed);
            titleAlpha = Mathf.MoveTowards(titleAlpha, 0f, Time.deltaTime * 0.3f);
            goAlpha = Mathf.MoveTowards(goAlpha, 0f, Time.deltaTime * 0.25f);

            if (Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame && !Exiting && !PauseMenu.Blocking)
                RestartNow();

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

            if (!Fighting && ExitOpen && Vector2.Distance(Feet(player.transform), ExitFeet) < ExitReach)
            {
                StartCoroutine(Leave());
                return;
            }
            WhilePlaying(x);
        }

        // ---------------- Leaving, restarting ----------------

        IEnumerator Leave()
        {
            Exiting = true;
            yield return ExitSequence();
            Resurrection.CarryOver = true;   // his remaining lives come with him
            SceneManager.LoadScene(nextScene);
        }

        IEnumerator Restart()
        {
            var finish = FindAnyObjectByType<FinishSequence>();
            if (finish) yield return finish.GameOver(player ? player.transform : null);   // ends on a black screen
            else yield return new WaitForSeconds(restartDelay);
            RestartNow();
        }

        protected static void RestartNow() => SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);

        protected void RaiseWaveCleared() => WaveCleared?.Invoke();

        // ---------------- Helpers ----------------

        protected static Vector2 Feet(Transform t) => (Vector2)t.position + Vector2.down * FeetOffset;
        protected static float Smooth(float u) { u = Mathf.Clamp01(u); return u * u * (3f - 2f * u); }

        /// <summary>Show a title card (an area's name, or a boss's name card).</summary>
        protected void ShowTitle(string title, string sub, bool boss = false)
        {
            if (string.IsNullOrEmpty(title)) return;
            titleText = title; subText = sub; titleAlpha = 1.6f;   // >1 holds it fully visible for a moment
            bossTitle = boss;
        }

        /// <summary>Felipe as a puppet for a cutscene: no control, no physics, can't be hurt, health bar hidden.</summary>
        protected void Puppet(bool on)
        {
            var pc = player.GetComponent<PlayerController>();
            if (pc) pc.enabled = !on;
            var mover = player.GetComponent<TopDownMover>();
            if (mover) mover.Stop();
            if (on && player.TryGetComponent(out MeleeAttacker atk)) atk.Cancel();
            var body = player.GetComponent<Rigidbody2D>();
            if (body) { body.linearVelocity = Vector2.zero; body.simulated = !on; }
            player.Immune = on;
            foreach (var r in player.GetComponentsInChildren<SpriteRenderer>(true))
                if (r.transform.parent && (r.transform.parent.name.StartsWith("HealthBar") || r.transform.parent.name == "FillAnchor"))
                    r.enabled = !on;
            InCutscene = on;
        }

        /// <summary>Walks Felipe's feet to a point at a walking pace, the walk cycle playing and him facing the way he goes.</summary>
        protected IEnumerator Walk(Vector2 feet, float speed, float animSpeed = 1.6f)
        {
            var t = player.transform;
            var mover = player.GetComponent<TopDownMover>();
            var anim = t.GetComponentInChildren<Animator>();
            Vector2 from = Feet(t);
            float dur = Vector2.Distance(from, feet) / speed;
            if (mover && Mathf.Abs(feet.x - from.x) > 0.05f) mover.FaceTowards(new Vector2(feet.x - from.x, 0f));
            for (float u = 0f; u < 1f; u += Time.deltaTime / Mathf.Max(0.01f, dur))
            {
                t.position = Vector2.Lerp(from, feet, u) + Vector2.up * FeetOffset;
                if (anim) anim.SetFloat("Speed", animSpeed);
                yield return null;
            }
            t.position = feet + Vector2.up * FeetOffset;
            if (anim) anim.SetFloat("Speed", 0f);
        }

        // ---------------- HUD ----------------

        protected virtual void OnGUI()
        {
            if (PauseMenu.IsOpen) return;   // IMGUI draws over UI Toolkit: keep the pause menu on top
            label ??= new GUIStyle(GUI.skin.label) { fontSize = 18, normal = { textColor = Color.white } };
            titleStyle ??= new GUIStyle(label) { fontSize = 44, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            subStyle ??= new GUIStyle(label) { fontSize = 20, fontStyle = FontStyle.Italic, alignment = TextAnchor.MiddleCenter };

            if (!HudHidden)
            {
                if (player != null && !InCutscene && !Exiting)
                {
                    GUI.color = new Color(0, 0, 0, 0.6f);
                    GUI.DrawTexture(new Rect(16, 16, 260, 22), Texture2D.whiteTexture);
                    GUI.color = Color.Lerp(new Color(0.9f, 0.2f, 0.2f), new Color(0.3f, 0.9f, 0.4f), player.Normalized);
                    GUI.DrawTexture(new Rect(18, 18, 256 * player.Normalized, 18), Texture2D.whiteTexture);
                    GUI.color = Color.white;
                    Hud.Text(new Rect(16, 40, 400, 26), $"HP {player.Current}/{player.Max}" + (Fighting ? $"    Enemies {EnemyBrain.Alive}" : ""), label);
                    Resurrection.DrawLives(286, 16);
                    if (ShowControls) Hud.ControlsHint(label);
                }

                if (Boss != null && !Boss.IsDead && !bossIntroPlaying && !InCutscene && !Exiting)
                    Hud.BossBar(Boss, bossName, label);

                if (titleAlpha > 0f)
                {
                    float a = Mathf.Clamp01(titleAlpha);
                    float y = Screen.height * 0.2f;
                    GUI.color = new Color(0, 0, 0, a * 0.8f);
                    GUI.Label(new Rect(3, y + 3, Screen.width, 60), titleText, titleStyle);
                    var tc = TitleColor(bossTitle); tc.a = a;
                    GUI.color = tc;
                    GUI.Label(new Rect(0, y, Screen.width, 60), titleText, titleStyle);
                    var sc = SubtitleColor(bossTitle); sc.a = a;
                    GUI.color = sc;
                    Hud.Text(new Rect(0, y + 54, Screen.width, 30), subText, subStyle);
                }

                if (goAlpha > 0f && !Fighting && !Exiting && !InCutscene && player)
                {
                    // The next fight's trigger, or once the rooms are done, the way out.
                    Vector2 feet = Feet(player.transform);
                    Vector2 target = encounterIndex < encounters.Length ? new Vector2(encounters[encounterIndex].triggerX + 0.5f, feet.y) : ExitFeet;
                    GoSign.Draw(goAlpha, feet, target, GoColor);
                }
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

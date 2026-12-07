using System.Collections.Generic;
using UnityEngine;

namespace Ghastly
{
    /// <summary>
    /// DJ Blackout, boss of the Basement. He never leaves the booth: everything he does lands on the club's 124 BPM
    /// beat (ClubBeat), in a loop of bars:
    ///   Groove  vinyl records flung at Felipe on beats 1 and 3 (every beat once frenzied), wound up half a beat early.
    ///   Build   a red ring marks how far the drop reaches and he counts it in, "3 . 2 . 1", one number per beat.
    ///   Drop    on the downbeat he slams the decks: a bass shockwave rolls out over the floor. Dash through it
    ///           (dashing is invulnerable) or be out of reach. Frenzied, a second wave follows on beat 3.
    ///   Blind   the lights go out: a steady dark with a small pool of sight around Felipe, while records keep
    ///           coming. The strobe still fires on the beat (through ClubAtmosphere's photosensitivity limiter, never
    ///           around it), but it only catches the subjects; the dark itself never pulses.
    /// Before the fight he's immune and just plays, nodding to the beat. At half health he finishes the bar, shouts and
    /// comes back frenzied, and his music cuts to its faster version (music_djboss_fast, 140 BPM): the beat clock follows
    /// it, so everything he does speeds up with the tempo. Felipe has to come right up to the front of the booth to hit him: his hurtbox reaches out
    /// over the decks. Built by AgentScripts/DJBossSetup.cs.
    /// </summary>
    [RequireComponent(typeof(Health))]
    public class DJBoss : ResidentBoss
    {
        enum Bar { Groove, Build, Drop, Blind, Shout }

        static readonly Bar[] PhaseOne = { Bar.Groove, Bar.Groove, Bar.Build, Bar.Drop, Bar.Blind, Bar.Blind, Bar.Groove, Bar.Build, Bar.Drop };
        static readonly Bar[] PhaseTwo = { Bar.Groove, Bar.Build, Bar.Drop, Bar.Blind, Bar.Blind, Bar.Blind, Bar.Build, Bar.Drop };

        [Header("Art (frames from the SpriteCook sheet)")]
        [SerializeField] SpriteRenderer body;
        [SerializeField] Sprite[] idle;
        [SerializeField] Sprite[] throwing;   // 0 wind-up, 1 release
        [SerializeField] Sprite[] hype;       // 0 arms up (count-in), 1 slam on the decks
        [SerializeField] Sprite[] hurt;
        [SerializeField] Sprite[] ko;

        [Header("Records")]
        [SerializeField] Projectile record;
        [Tooltip("Where records leave from: in front of the booth, on the floor (the record's art is raised).")]
        [SerializeField] Transform muzzle;
        [SerializeField] float recordSpeed = 8f;
        [SerializeField] float recordRange = 16f;
        [SerializeField] int recordDamage = 9;
        [SerializeField] float recordKnockback = 5f;
        [Tooltip("Frenzied, the downbeat throw is a fan of this many records.")]
        [SerializeField] int frenzyFan = 3;
        [SerializeField] float fanSpread = 16f;

        [Header("Bass drop")]
        [Tooltip("Where the shockwave starts: the floor just in front of the booth.")]
        [SerializeField] Transform dropCentre;
        [SerializeField] float dropReach = 9.5f;
        [Tooltip("How far the wave rolls per beat.")]
        [SerializeField] float dropSpeed = 4.2f;
        [SerializeField] float dropThickness = 0.4f;
        [SerializeField] int dropDamage = 16;
        [SerializeField] float dropKnockback = 10f;

        [Header("Strobe blind")]
        [Tooltip("How dark the room goes during the blind bar. Steady: it never pulses with the strobe.")]
        [SerializeField, Range(0f, 1f), UnityEngine.Serialization.FormerlySerializedAs("darknessNoStrobe")] float blindDarkness = 0.7f;
        [Tooltip("Radius, in world units, of the pool of sight left around Felipe.")]
        [SerializeField] float sight = 1.6f;

        [Header("Frenzy")]
        [SerializeField, Range(0f, 1f)] float threshold = 0.5f;
        [SerializeField] string frenzyShout = "DROP THE BASS!";
        [SerializeField] Color frenzyTint = new(1f, 0.7f, 0.85f);
        [SerializeField] float shoveRadius = 4f;
        [SerializeField] float shoveSpeed = 11f;
        [Tooltip("Cut straight in on the shout's downbeat (Resources/Music): the frenzy loop, faster. ClubBeat follows its tempo, " +
                 "so every beat-timed move speeds up with it.")]
        [SerializeField] string frenzyMusic = "music_djboss_fast";

        [Header("Speech")]
        [Tooltip("Height above his root of the count-in numbers.")]
        [SerializeField] float speechHeight = 2.4f;
        [Tooltip("His lines go in the DialogueBox (as in the ending), with this name tab, colour and voice blip pitch, " +
                 "and Resources/UI/Portrait_DJBlackout as his face.")]
        [SerializeField] string speakerName = "DJ Blackout";
        [SerializeField] Color speakerColor = new(0.55f, 0.95f, 1f);
        [SerializeField] float speakerPitch = 0.7f;
        [SerializeField] Material unlit;

        public bool Active { get; private set; }
        public bool Frenzied { get; private set; }
        /// <summary>0..1, how dark the room is right now (for anything else that wants to dim with it).</summary>
        public float Blackout { get; private set; }

        Health health;
        HitFlash flash;
        CameraFollow cam;
        Transform player;
        Bar[] pattern = PhaseOne;
        int patternPos = -1;
        Bar bar = Bar.Groove;
        bool frenzyPending, started, windup;
        float poseUntil, blindTarget, softGlow;
        Sprite pose;
        string countdown;
        float countAt;
        GUIStyle countStyle;
        DialogueBox box;
        Coroutine talking;
        static Sprite portrait;
        Sprite ring;
        Texture2D hole;
        SpriteRenderer telegraph;
        readonly List<Wave> waves = new();

        class Wave { public SpriteRenderer r; public float radius, prev; public bool hit; }

        void Awake()
        {
            health = GetComponent<Health>();
            flash = GetComponent<HitFlash>();
            health.Immune = true;   // just the DJ, until the fight starts
            health.Changed += (cur, max) =>
            {
                if (Active && !Frenzied && !frenzyPending && cur > 0 && cur <= max * threshold) frenzyPending = true;
            };
            health.Damaged += _ => { if (!health.IsDead && hurt.Length > 0) Pose(hurt[0], 0.4f); };
            health.Died += OnDied;
            ring = MakeRing();
            hole = MakeHole();
        }

        void Start()
        {
            cam = FindAnyObjectByType<CameraFollow>();
            var p = GameObject.FindWithTag("Player");
            if (p) player = p.transform;
        }

        void OnEnable() => ClubBeat.OnBeat += OnBeat;
        void OnDisable() { ClubBeat.OnBeat -= OnBeat; Blackout = 0f; }

        /// <summary>The intro card is done: he's fair game, and the loop starts on the next downbeat.</summary>
        public override void Activate()
        {
            Active = true;
            started = false;
            health.Immune = false;
        }

        /// <summary>
        /// One of his lines in the dialogue box, waiting until it has been read. `skippable`: a key finishes it
        /// (cutscene lines); off for lines said mid-fight, where the same keys attack.
        /// </summary>
        public override System.Collections.IEnumerator Speak(string line, bool skippable = true)
        {
            if (string.IsNullOrEmpty(line)) yield break;
            if (!box) box = DialogueBox.On(gameObject);
            if (!portrait) portrait = Resources.Load<Sprite>("UI/Portrait_DJBlackout");
            box.Skippable = skippable;
            // The bust inside the portrait's own 4 px frame (80 px), so the box's gold frame isn't doubled.
            var face = new DialogueBox.Face { sprite = portrait, region = new Rect(0.05f, 0.05f, 0.9f, 0.9f) };
            yield return box.Say(speakerName, speakerColor, line, speakerPitch, face);
            box.Skippable = true;
        }

        /// <summary>Says a line in the dialogue box without waiting (mid-fight): not skippable, the fight goes on.</summary>
        public void Say(string line)
        {
            if (talking != null) StopCoroutine(talking);
            talking = StartCoroutine(Speak(line, skippable: false));
        }

        /// <summary>Big arms-up pose, for the name card.</summary>
        public override void ShowOff(float seconds) { if (hype.Length > 0) Pose(hype[0], seconds); }

        void Pose(Sprite s, float seconds)
        {
            if (!s) return;
            pose = s;
            poseUntil = Time.time + seconds;
        }

        float Beats(float n) => n * ClubBeat.SecondsPerBeat;
        Sprite Idle(int beat) => idle[((beat % idle.Length) + idle.Length) % idle.Length];

        // ------------------------------------------------------------------ the beat

        void OnBeat(int beat)
        {
            if (health.IsDead) return;
            int k = ((beat % ClubBeat.BeatsPerBar) + ClubBeat.BeatsPerBar) % ClubBeat.BeatsPerBar;
            windup = false;

            if (!Active)
            {   // still just the DJ: a nod on every beat
                if (idle.Length > 0) Pose(Idle(beat), Beats(1f));
                return;
            }

            if (k == 0)
            {
                if (!started) started = true;
                if (frenzyPending) { frenzyPending = false; EnterBar(Bar.Shout); }
                else
                {
                    patternPos = (patternPos + 1) % pattern.Length;
                    EnterBar(pattern[patternPos]);
                }
            }
            if (!started) return;   // activated mid-bar: wait for the downbeat

            switch (bar)
            {
                case Bar.Groove:
                case Bar.Blind:
                    if (Throws(bar, k)) Throw(k == 0 && Frenzied);
                    else if (idle.Length > 0) Pose(Idle(k), Beats(1f));
                    if (bar == Bar.Blind) Strobe();
                    break;
                case Bar.Build:
                    if (k == 0) Sfx.Play("strobe_tick", 0.7f, 0.8f, 0f);
                    else
                    {
                        countdown = (4 - k).ToString();
                        countAt = Time.time;
                        Sfx.Play("strobe_tick", 0.8f, 0.8f + 0.18f * k, 0f);
                    }
                    if (hype.Length > 0) Pose(hype[0], Beats(1f));
                    break;
                case Bar.Drop:
                    if (k == 0 || (k == 2 && Frenzied)) Drop();
                    else if (idle.Length > 0) Pose(Idle(k), Beats(1f));
                    break;
                case Bar.Shout:
                    if (k == 0) Shout();
                    break;
            }

            // Wind up half a beat before the next throw.
            int nk = (k + 1) % ClubBeat.BeatsPerBar;
            Bar next = nk == 0 ? Peek() : bar;
            windup = Throws(next, nk);
        }

        Bar Peek() => frenzyPending ? Bar.Shout : pattern[(patternPos + 1) % pattern.Length];

        bool Throws(Bar b, int k) => (b == Bar.Groove || b == Bar.Blind) && (Frenzied || k % 2 == 0);

        void EnterBar(Bar b)
        {
            bar = b;
            blindTarget = b == Bar.Blind ? 1f : 0f;
            countdown = null;
            if (b == Bar.Build) ShowTelegraph(true);
            else ShowTelegraph(false);
            if (b == Bar.Blind && blindTarget > 0f && Blackout < 0.1f) Sfx.Play("candle_snuff", 0.9f, 0.6f, 0f);
        }

        // ------------------------------------------------------------------ moves

        void Throw(bool fan)
        {
            if (!record || !muzzle || !player) return;
            if (throwing.Length > 1) Pose(throwing[1], Beats(0.6f));
            Sfx.Play("swing", 0.7f, 1.3f, 0.08f);
            Vector2 from = muzzle.position;
            Vector2 aim = ((Vector2)player.position + Vector2.down * 0.38f) - from;
            if (aim.sqrMagnitude < 0.01f) aim = Vector2.down;
            int n = fan ? Mathf.Max(1, frenzyFan) : 1;
            for (int i = 0; i < n; i++)
            {
                float a = n == 1 ? 0f : Mathf.Lerp(-fanSpread, fanSpread, i / (n - 1f));
                Vector2 dir = Quaternion.Euler(0f, 0f, a) * aim.normalized;
                var p = Instantiate(record, from, Quaternion.identity);
                p.Launch(dir * recordSpeed * (Frenzied ? 1.15f : 1f), recordRange, new DamageInfo
                {
                    Amount = recordDamage,
                    Knockback = dir * recordKnockback,
                    HitStun = 0.25f,
                    Source = gameObject,
                }, Team.Enemy);
            }
        }

        // The bass drop: slam the decks, and a ring rolls out over the floor from the front of the booth.
        void Drop()
        {
            if (hype.Length > 1) Pose(hype[1], Beats(1f));
            Sfx.Play("boss_slam", 1f, 0.75f, 0f);
            Sfx.Play("stair_down_bass", 1f, 0.9f, 0f);
            if (cam) cam.Shake(0.3f, 0.45f);
            HitStop.Freeze(0.05f);
            ShowTelegraph(false);
            Vector2 at = dropCentre ? (Vector2)dropCentre.position : (Vector2)transform.position;
            var r = Fx(ring, at, new Color(1f, 0.3f, 0.75f, 0.95f), -890);
            waves.Add(new Wave { r = r, radius = 0.2f, prev = 0.2f });
            if (ClubAtmosphere.Instance) ClubAtmosphere.Instance.TryFlash();   // the drop hits with the lights
        }

        void Shout()
        {
            Music.Play(frenzyMusic, 0f);   // the tempo jumps on this downbeat; the next beat comes on the new track's grid
            Frenzied = true;
            pattern = PhaseTwo;
            patternPos = -1;
            ShowOff(Beats(4f));
            Say(frenzyShout);
            Sfx.Play("big_roar", 0.8f, 1.25f, 0f);
            Sfx.Play("boss_slam", 0.9f, 0.6f, 0f);
            if (cam) cam.Shake(0.25f, 0.6f);
            if (flash) flash.BaseColor = frenzyTint;
            if (player)
            {
                Vector2 at = dropCentre ? (Vector2)dropCentre.position : (Vector2)transform.position;
                Vector2 away = (Vector2)player.position - at;
                if (away.magnitude < shoveRadius && player.TryGetComponent(out TopDownMover pm))
                    pm.ApplyKnockback((away.sqrMagnitude < 0.01f ? Vector2.down : away.normalized) * shoveSpeed, 0.3f);
            }
        }

        void Strobe()
        {
            var atmo = ClubAtmosphere.Instance;
            if (atmo && ClubAtmosphere.StrobeIntensity > 0f) atmo.TryFlash();   // refused if it would break the limit: fine
            else softGlow = 1f;
        }

        void OnDied()
        {
            Active = false;
            blindTarget = 0f;
            countdown = null;
            if (box) box.Hide();
            ShowTelegraph(false);
            if (flash) flash.BaseColor = Color.white;
            foreach (var w in waves) if (w.r) Destroy(w.r.gameObject);
            waves.Clear();
            StopAllCoroutines();
            StartCoroutine(Slump());
        }

        System.Collections.IEnumerator Slump()
        {
            for (int i = 0; i < ko.Length; i++)
            {
                pose = ko[i]; poseUntil = float.MaxValue;
                yield return new WaitForSecondsRealtime(0.22f);
            }
        }

        // ------------------------------------------------------------------ frame

        void Update()
        {
            float dt = Time.deltaTime;

            // Art: a held pose, else the wind-up in the back half of the beat before a throw, else nodding along.
            if (body && !health.IsDead)
            {
                Sprite s = null;
                if (pose && Time.time < poseUntil) s = pose;
                else if (windup && Active && ClubBeat.Phase > 0.45f && throwing.Length > 0) s = throwing[0];
                else if (idle.Length > 0) s = Idle(ClubBeat.Beat);
                if (s) body.sprite = s;
                if (player) body.flipX = player.position.x < transform.position.x - 0.3f;
            }
            else if (body && pose) body.sprite = pose;

            // The dark.
            Blackout = Mathf.MoveTowards(Blackout, blindTarget, dt * (blindTarget > Blackout ? 3f : 2f));
            softGlow = Mathf.MoveTowards(softGlow, 0f, dt * 2.5f);

            // The telegraph ring pulses on the beat while he counts in.
            if (telegraph && telegraph.enabled)
            {
                float k = 1f - ClubBeat.Phase;
                telegraph.color = new Color(1f, 0.15f, 0.2f, 0.25f + 0.45f * k * k);
                float s = dropReach * 2f * (1f + 0.02f * k);
                telegraph.transform.localScale = new Vector3(s, s, 1f);
            }

            // Shockwaves roll out at a beat-locked speed; each hits Felipe once as it passes him.
            for (int i = waves.Count - 1; i >= 0; i--)
            {
                var w = waves[i];
                w.prev = w.radius;
                w.radius += dropSpeed / ClubBeat.SecondsPerBeat * dt;
                float u = w.radius / dropReach;
                if (w.r)
                {
                    float s = w.radius * 2f;
                    w.r.transform.localScale = new Vector3(s, s, 1f);
                    var c = w.r.color; c.a = 0.95f * (1f - u * u); w.r.color = c;
                }
                if (!w.hit && player) w.hit = TryHit(w);
                if (u >= 1f)
                {
                    if (w.r) Destroy(w.r.gameObject);
                    waves.RemoveAt(i);
                }
            }
        }

        bool TryHit(Wave w)
        {
            if (!player.TryGetComponent(out Health ph) || ph.IsDead) return false;
            Vector2 at = dropCentre ? (Vector2)dropCentre.position : (Vector2)transform.position;
            Vector2 feet = (Vector2)player.position + Vector2.down * 0.38f;
            float d = Vector2.Distance(feet, at);
            if (d < w.prev - dropThickness || d > w.radius + dropThickness) return false;
            if (!ph.CanBeHitBy(Team.Enemy)) return true;   // dashed through it: that wave is spent on him
            Vector2 away = d < 0.01f ? Vector2.down : (feet - at) / d;
            ph.TakeDamage(new DamageInfo { Amount = dropDamage, Knockback = away * dropKnockback, HitStun = 0.4f, Source = gameObject });
            HitStop.Freeze(0.06f);
            return true;
        }

        void ShowTelegraph(bool on)
        {
            if (on && !telegraph)
            {
                Vector2 at = dropCentre ? (Vector2)dropCentre.position : (Vector2)transform.position;
                telegraph = Fx(ring, at, new Color(1f, 0.15f, 0.2f, 0.5f), -895);
            }
            if (telegraph) telegraph.enabled = on;
        }

        SpriteRenderer Fx(Sprite sprite, Vector2 pos, Color color, int order)
        {
            var go = new GameObject("DJ FX");
            go.transform.position = pos;
            var r = go.AddComponent<SpriteRenderer>();
            r.sprite = sprite;
            r.color = color;
            r.sortingOrder = order;
            if (unlit) r.sharedMaterial = unlit;
            return r;
        }

        void OnDestroy()
        {
            if (telegraph) Destroy(telegraph.gameObject);
            foreach (var w in waves) if (w.r) Destroy(w.r.gameObject);
        }

        // A hollow ring, 1 unit across.
        static Sprite MakeRing()
        {
            const int N = 256;
            var t = new Texture2D(N, N, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var c = new Color32[N * N];
            for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
            {
                float d = new Vector2(x + 0.5f - N / 2f, y + 0.5f - N / 2f).magnitude / (N / 2f);
                float a = Mathf.Clamp01(1f - Mathf.Abs(d - 0.95f) / 0.04f);
                c[y * N + x] = new Color32(255, 255, 255, (byte)(a * 255));
            }
            t.SetPixels32(c); t.Apply();
            return Sprite.Create(t, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f), N);
        }

        // Black with a soft clear hole in the middle: the dark around Felipe's pool of sight.
        static Texture2D MakeHole()
        {
            const int N = 128;
            var t = new Texture2D(N, N, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var c = new Color32[N * N];
            for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
            {
                float d = new Vector2(x + 0.5f - N / 2f, y + 0.5f - N / 2f).magnitude / (N / 2f);
                float a = Mathf.SmoothStep(0f, 1f, (d - 0.55f) / 0.45f);
                c[y * N + x] = new Color32(0, 0, 0, (byte)(a * 255));
            }
            t.SetPixels32(c); t.Apply();
            return t;
        }

        // ------------------------------------------------------------------ overlay

        void OnGUI()
        {
            if (PauseMenu.IsOpen) return;   // IMGUI draws over UI Toolkit: keep the pause menu on top
            var c = Camera.main;
            if (!c) return;
            GUI.depth = 10;   // under the level's HUD

            // The blackout: steady, so the whole screen never flashes.
            if (Blackout > 0.001f && player && !health.IsDead)
            {
                float a = Blackout * blindDarkness * (1f - 0.3f * softGlow);
                Vector3 s = c.WorldToScreenPoint(player.position);
                float r = sight / c.orthographicSize * Screen.height * 0.5f;
                var hr = new Rect(s.x - r, Screen.height - s.y - r, r * 2f, r * 2f);
                GUI.color = new Color(0f, 0f, 0f, a);
                var black = Texture2D.whiteTexture;
                GUI.DrawTexture(new Rect(0, 0, Screen.width, Mathf.Max(0, hr.yMin)), black);
                GUI.DrawTexture(new Rect(0, hr.yMax, Screen.width, Mathf.Max(0, Screen.height - hr.yMax)), black);
                GUI.DrawTexture(new Rect(0, hr.yMin, Mathf.Max(0, hr.xMin), hr.height), black);
                GUI.DrawTexture(new Rect(hr.xMax, hr.yMin, Mathf.Max(0, Screen.width - hr.xMax), hr.height), black);
                GUI.color = new Color(1f, 1f, 1f, a);
                GUI.DrawTexture(hr, hole);
                GUI.color = Color.white;
            }

            if (health.IsDead) return;
            Vector3 head = c.WorldToScreenPoint(transform.position + Vector3.up * speechHeight);
            if (head.z < 0f) return;

            // The count-in.
            if (!string.IsNullOrEmpty(countdown))
            {
                countStyle ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
                float pop = Mathf.Clamp01((Time.time - countAt) / 0.1f), age = Time.time - countAt;
                countStyle.fontSize = Mathf.RoundToInt(Screen.height * Mathf.Lerp(0.09f, 0.065f, pop));
                float fade = Mathf.Clamp01(1f - (age - ClubBeat.SecondsPerBeat * 0.6f) / (ClubBeat.SecondsPerBeat * 0.4f));
                var r = new Rect(head.x - 100f, Screen.height - head.y - 110f, 200f, 90f);
                countStyle.normal.textColor = new Color(0f, 0f, 0f, 0.8f * fade);
                GUI.Label(new Rect(r.x + 3, r.y + 3, r.width, r.height), countdown, countStyle);
                countStyle.normal.textColor = new Color(1f, 0.25f, 0.4f, fade);
                GUI.Label(r, countdown, countStyle);
            }

            GUI.color = Color.white;
        }
    }
}

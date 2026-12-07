using System;
using System.Collections;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Random = UnityEngine.Random;

namespace Ghastly
{
    /// <summary>
    /// Level 3, the first level: the basement of a nightclub, drowned in fog and strobe. Opens on a cutscene of
    /// Felipe coming down the stairs into the club (the music muffled until he's in the room) and walking past the
    /// bar, where the bartender slides him a bottle. Then two fights on and past the dance floor, where the crowd
    /// packs in to box him in and the enemies are silhouettes. It ends when he finds the old iron door at the back:
    /// a cutscene of him forcing it open onto stone steps going down, which loads the dungeon (level 2).
    /// Built by AgentScripts/BasementStage.cs.
    /// </summary>
    public class BasementLevel : LevelController
    {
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

        public bool ExitFound { get; private set; }

        AudioSource crowd, draft;
        Transform holder;   // inactive: enemies are made here so their silhouette is in place before they wake

        static readonly Type Silhouette = Type.GetType("Ghastly.ClubSilhouette");
        static readonly Color FallbackShade = new(0.07f, 0.05f, 0.1f);

        protected override string DefaultMusic => "music_club";
        protected override bool ExitOpen => ExitFound;
        protected override Vector2 ExitFeet => doorFeet;
        protected override float ExitReach => 1.5f;
        protected override IEnumerator ExitSequence() => ExitThroughDoor();
        protected override Color TitleColor(bool boss) => boss ? new Color(1f, 0.25f, 0.55f) : new Color(1f, 0.85f, 0.97f);
        protected override Color SubtitleColor(bool boss) => new(0.55f, 0.85f, 1f);
        protected override Color? GoColor => new Color(1f, 0.5f, 0.85f);

        protected override void Start()
        {
            fadeSpeed = 1.1f;
            holder = new GameObject("[Spawn Holder]").transform;
            holder.gameObject.SetActive(false);
            base.Start();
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

        // Falls back to the level's track, then the stage theme, for tracks that don't exist yet.
        protected override void PlayMusic(string name, float fade, bool keepTime = false)
        {
            if (Has(name)) Music.Play(name, fade, keepTime);
            else if (Has(LevelMusic)) Music.Play(LevelMusic, fade);
            else Music.Play("music_stage", fade);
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
        // smoke on the spot instead), already a silhouette.
        protected override GameObject SpawnEnemy(GameObject prefab, Vector2 at, out Coroutine walk)
        {
            var go = Instantiate(prefab, EnemyEntrance.StartPoint(prefab, at), Quaternion.identity, holder);
            Shade(go);
            go.transform.SetParent(null, true);   // wakes up now, recording the shaded colour as its own
            walk = StartCoroutine(EnemyEntrance.Enter(go, at));
            return go;
        }

        // The crowd hushes while the DJ says his piece, and roars back in with the drop.
        protected override void OnBossMusicCue(bool cut)
        {
            if (!crowd) return;
            if (cut) crowd.volume *= 0.4f;
            else crowd.volume = 0.5f * Sfx.Volume;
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
        }

        protected override void Update()
        {
            base.Update();
            if (doorLight && ExitFound && !Exiting) doorLight.intensity = 1.6f + 0.5f * Mathf.Sin(Time.time * 2.2f);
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

        protected override void OnAllCleared() => FindTheWayOut();

        // ------------------------------------------------------------------ exit

        IEnumerator ExitThroughDoor()
        {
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
        }
    }
}

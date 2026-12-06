using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Random = UnityEngine.Random;

namespace Ghastly
{
    /// <summary>
    /// Final-boss intro: the gargoyle statue on the building's roof comes alive and becomes the boss.
    /// A crack from the roof startles Felipe out of his celebration dance, then letterbox and dim, camera pans up, eyes ignite, the stone rumbles and cracks with fire, the shell bursts
    /// into living flesh, wings flex in a roar, it crouches and leaps off the roof, growing as it falls,
    /// and slams down in the street, where the boss takes its place and roars. Run by WaveManager.
    /// The statue is layered sprites built by AgentScripts/BossSetup.cs.
    /// </summary>
    public class BossIntro : MonoBehaviour
    {
        [Header("Statue (on the building's roof; pivot at its base)")]
        [SerializeField] Transform statue;
        [SerializeField] SpriteRenderer stone;
        [Tooltip("The same statue recoloured as living flesh.")]
        [SerializeField] SpriteRenderer awake;
        [Tooltip("Glowing fissures (unlit).")]
        [SerializeField] SpriteRenderer cracks;
        [Tooltip("White silhouette (unlit) for the burst flash.")]
        [SerializeField] SpriteRenderer flash;
        [SerializeField] SpriteRenderer[] eyes;
        [SerializeField] Light2D eyeLight;

        [Header("Scene")]
        [SerializeField] CameraFollow cameraFollow;
        [SerializeField] Light2D globalLight;
        [Tooltip("Where the boss lands (moved aside if the player is standing there).")]
        [SerializeField] Vector2 landingPoint = new(3.5f, -1.8f);
        [Tooltip("How much bigger the boss is than the statue, so the statue grows to match during the leap.")]
        [SerializeField] float growTo = 1.9f;
        [SerializeField] float leapHeight = 2.6f;
        [Tooltip("Camera size while on the roof (zoomed in; the arena clamp is lifted so the camera can rise to the statue).")]
        [SerializeField] float roofZoom = 3.2f;
        [SerializeField] string title = "DEMON GARGOYLE";
        [SerializeField] string subtitle = "Guardian of Rua 1033";

        [Header("FX")]
        [SerializeField] Sprite square;
        [SerializeField] Sprite circle;
        [SerializeField] Material unlit;

        // Overlay state (drawn in OnGUI).
        float bars, screenFlash, titleAlpha;
        float exclaim;            // the "!" over Felipe's head when he's startled
        Transform exclaimOver;
        float exclaimHeight;
        GUIStyle exclaimStyle;
        string titleText, subText;
        GUIStyle titleStyle, subStyle;

        readonly List<Func<float, bool>> fx = new();   // running effects; return false when finished
        static readonly Color[] StoneBits = { new(0.42f, 0.38f, 0.4f), new(0.3f, 0.27f, 0.3f), new(0.56f, 0.5f, 0.5f), new(0.22f, 0.19f, 0.22f) };
        static readonly Color[] DustBits = { new(0.35f, 0.3f, 0.3f), new(0.25f, 0.2f, 0.22f), new(0.45f, 0.38f, 0.36f) };
        static readonly Color Ember = new(1f, 0.45f, 0.15f);

        public bool Playing { get; private set; }

        public IEnumerator Play(GameObject bossPrefab, Health player, Action<Health> spawned)
        {
            Playing = true;
            var pc = player.GetComponent<PlayerController>();
            var pm = player.GetComponent<TopDownMover>();
            var pa = player.GetComponent<MeleeAttacker>();
            if (pc) pc.enabled = false;
            if (pa) pa.Cancel();
            pm.Stop();

            // 0. Startled out of his dance: something cracks up on the roof.
            yield return Startle(player, pm);

            Transform camTarget = cameraFollow ? cameraFollow.Target : null;
            float camSmooth = cameraFollow ? cameraFollow.SmoothTime : 0.15f;
            var focus = new GameObject("[BossIntroFocus]").transform;
            focus.position = statue.position + Vector3.up * 0.1f;
            Camera cam = cameraFollow ? cameraFollow.GetComponent<Camera>() : null;
            float baseSize = cam ? cam.orthographicSize : 5f;
            bool camClamped = cameraFollow && cameraFollow.Clamped;
            if (cameraFollow) { cameraFollow.SmoothTime = 0.55f; cameraFollow.SetTarget(focus); cameraFollow.Clamped = false; }

            float baseI = globalLight ? globalLight.intensity : 1f;
            Color baseC = globalLight ? globalLight.color : Color.white;
            Vector3 home = statue.localPosition;

            // 1. Letterbox in, the street darkens, the camera rises to the roof.
            Music.Stop(2.5f);
            Sfx.Play("stinger", 0.35f, 0.5f, 0f);   // a low, distant swell
            yield return Tween(1.3f, u =>
            {
                bars = Ease(u);
                SetGlobal(Mathf.Lerp(baseI, baseI * 0.4f, u), baseC);
                if (cam) cam.orthographicSize = Mathf.Lerp(baseSize, roofZoom, Ease(u));
            });
            yield return Wait(0.35f);

            // 2. The eyes ignite: sputter, catch, burn.
            Sfx.Play("eyes", 0.8f, 1f, 0f);
            yield return Tween(1.0f, u =>
            {
                float sputter = u < 0.6f ? (Random.value < 0.35f ? 0f : u / 0.6f) : 1f;
                SetEyes(sputter);
            });
            Shake(0.05f, 0.25f);
            yield return Wait(0.45f);

            // 3. Rumble: the statue shudders harder and harder, fiery cracks spread, grit rains off the roof.
            Sfx.Play("rumble", 0.9f, 1f, 0f);
            float dust = 0f;
            yield return Tween(2.1f, u =>
            {
                float amp = Mathf.Lerp(0.006f, 0.05f, u * u);
                statue.localPosition = home + new Vector3(Snap(Random.Range(-amp, amp)), Snap(Random.Range(-amp, amp) * 0.4f), 0f);
                SetAlpha(cracks, Mathf.Clamp01(u * 1.5f) * (0.7f + 0.3f * Mathf.Sin(Time.time * 37f)));
                SetAlpha(awake, u * 0.25f);   // a living flush creeping under the stone
                SetEyes(1f + 0.25f * Mathf.Sin(Time.time * 24f));
                Shake(Mathf.Lerp(0.02f, 0.11f, u), 0.12f);
                dust += Time.deltaTime * Mathf.Lerp(6f, 40f, u);
                for (; dust >= 1f; dust -= 1f) Pebble(u);
            });
            statue.localPosition = home;

            // 4. Burst: the stone shell explodes off a body of living flesh.
            Sfx.Play("burst", 1f, 1f, 0f);
            SetAlpha(flash, 1f);
            SetAlpha(stone, 0f);
            SetAlpha(awake, 1f);
            SetAlpha(cracks, 0f);
            Vector2 chest = statue.position + Vector3.up * 0.6f;
            for (int i = 0; i < 46; i++) Chunk(chest + Random.insideUnitCircle * 0.5f, StoneBits, Random.Range(2.5f, 6.5f), statue.parent ? statue.parent.position.y - 0.2f : chest.y - 5f);
            for (int i = 0; i < 18; i++) Spark(chest + Random.insideUnitCircle * 0.4f);
            Ring(chest, 3.2f, 0.45f, new Color(1f, 0.35f, 0.2f, 0.9f), false);
            Shake(0.28f, 0.55f);
            HitStop.Freeze(0.09f);
            yield return Tween(0.4f, u => SetAlpha(flash, 1f - u));

            // 5. Wings flex twice in a roar; the title card rises.
            Sfx.Play("roar", 0.8f, 1.2f, 0f);
            titleText = "THE STATUE AWAKENS"; subText = "";
            yield return Tween(1.3f, u =>
            {
                float s = Mathf.Abs(Mathf.Sin(u * Mathf.PI * 2f));
                statue.localScale = new Vector3(1f + 0.13f * s, 1f + 0.05f * s, 1f);
                Shake(0.09f * s, 0.1f);
                titleAlpha = Mathf.Clamp01(u * 3f);
                if (eyeLight) eyeLight.intensity = 2.2f + 1.5f * s;
            });
            Ring(chest, 4.5f, 0.6f, new Color(1f, 0.2f, 0.15f, 0.6f), false);

            // 6. Crouch to spring.
            yield return Tween(0.28f, u => statue.localScale = new Vector3(1f + 0.08f * u, 1f - 0.16f * u, 1f));

            // 7. Leap off the roof, growing to full size as it falls toward the street.
            Sfx.Play("boss_leap", 1f, 0.9f, 0f);
            Vector2 land = ChooseLanding(player.transform.position);
            statue.SetParent(null, true);
            var group = statue.gameObject.AddComponent<SortingGroup>();
            group.sortingOrder = 30000;
            var shadow = Fx(circle, land, new Color(0f, 0f, 0f, 0f), 30000 - 1, false);
            Vector2 start = statue.position;
            float side = Mathf.Sign(land.x - start.x);
            if (cameraFollow) { cameraFollow.SmoothTime = 0.3f; cameraFollow.Clamped = camClamped; }
            yield return Tween(0.9f, u =>
            {
                float arc = 4f * u * (1f - u) * leapHeight;
                Vector2 p = Vector2.Lerp(start, land + Vector2.down * 0.35f, u) + Vector2.up * arc;
                statue.position = p;
                float s = Mathf.Lerp(1f, growTo, Ease(u));
                float stretch = u < 0.25f ? Mathf.Lerp(1.18f, 1f, u / 0.25f) : 1f;
                statue.localScale = new Vector3(s / stretch, s * stretch, 1f);
                statue.rotation = Quaternion.Euler(0f, 0f, -side * Mathf.Lerp(-4f, 10f, u));
                shadow.transform.localScale = new Vector3(Mathf.Lerp(0.6f, 2.6f, u), Mathf.Lerp(0.25f, 0.9f, u), 1f);
                shadow.color = new Color(0f, 0f, 0f, Mathf.Lerp(0.05f, 0.55f, u));
                focus.position = Vector3.Lerp(focus.position, (Vector3)p, 0.15f);
                if (cam) cam.orthographicSize = Mathf.Lerp(roofZoom, baseSize, Ease(u));
                titleAlpha = 1f - u;
            });

            // 8. Slam. The boss takes the statue's place behind the flash and the dust.
            Sfx.Play("boss_slam", 1f, 0.9f, 0f);
            Destroy(statue.gameObject);
            Destroy(shadow.gameObject);
            screenFlash = 1f;
            var boss = Instantiate(bossPrefab, land, Quaternion.identity);
            var bossHealth = boss.GetComponent<Health>();
            var brain = boss.GetComponent<EnemyBrain>();
            var bossMover = boss.GetComponent<TopDownMover>();
            if (brain) brain.enabled = false;
            bossMover.FaceTowards(new Vector2(Mathf.Sign(player.transform.position.x - land.x), 0f));
            spawned?.Invoke(bossHealth);

            Ring(land, 5.5f, 0.55f, new Color(0.9f, 0.85f, 0.8f, 0.85f), true);
            for (int i = 0; i < 40; i++) Chunk(land + new Vector2(Random.Range(-1.2f, 1.2f), Random.Range(-0.3f, 0.3f)), DustBits, Random.Range(2f, 5f), land.y - 0.5f + Random.Range(-0.3f, 0.3f));
            Shake(0.38f, 0.7f);
            HitStop.Freeze(0.12f);
            Vector2 away = (Vector2)player.transform.position - land;
            if (away.magnitude < 3.5f) pm.ApplyKnockback((away.sqrMagnitude < 0.01f ? Vector2.left : away.normalized) * 10f, 0.35f);
            focus.position = (Vector3)land + Vector3.up * 1.2f;
            yield return Tween(0.35f, u => screenFlash = 1f - u);
            screenFlash = 0f;

            // 9. The boss roars; name card; the street stays lit blood red for the fight.
            Sfx.Play("big_roar", 1f, 1f, 0f); Sfx.Play("stinger", 0.55f, 1f, 0f, 2.2f);
            if (boss.TryGetComponent(out CharacterAnimator anim)) anim.Celebrate();
            titleText = title; subText = subtitle;
            Ring(land + Vector2.up * 1.2f, 4f, 0.5f, new Color(1f, 0.2f, 0.15f, 0.5f), false);
            var fightColor = Color.Lerp(baseC, new Color(1f, 0.55f, 0.5f), 0.6f);
            yield return Tween(1.9f, u =>
            {
                titleAlpha = Mathf.Clamp01(u * 4f);
                Shake(0.07f * (1f - u), 0.1f);
                SetGlobal(Mathf.Lerp(baseI * 0.4f, baseI * 0.85f, u), Color.Lerp(baseC, fightColor, u));
            });

            // 10. Hand control back.
            Music.Play("music_boss", 0.15f);
            if (cameraFollow) { cameraFollow.SmoothTime = 0.45f; cameraFollow.SetTarget(camTarget); }
            if (brain) brain.enabled = true;
            if (pc && !player.IsDead) pc.enabled = true;
            yield return Tween(0.6f, u => { bars = 1f - Ease(u); titleAlpha = 1f - u; });
            if (cameraFollow) cameraFollow.SmoothTime = camSmooth;
            Destroy(focus.gameObject);
            Playing = false;
        }

        // Felipe is still dancing when stone cracks on the roof and the statue's eyes glint: he flinches, hops back,
        // spins round to face it and freezes with a "!" over his head, staring up as the camera rises.
        IEnumerator Startle(Health player, TopDownMover pm)
        {
            var t = player.transform;
            var body = player.GetComponent<Rigidbody2D>();
            var anim = t.GetComponentInChildren<Animator>();
            float side = statue.position.x >= t.position.x ? 1f : -1f;

            // Top of his body (not his health bar or shadow), for the "!".
            float top = t.position.y + 1.6f;
            bool any = false;
            foreach (var r in t.GetComponentsInChildren<SpriteRenderer>())
            {
                if (!r.enabled || r.name == "Shadow" || r.GetComponentInParent<WorldHealthBar>()) continue;
                top = any ? Mathf.Max(top, r.bounds.max.y) : r.bounds.max.y;
                any = true;
            }
            exclaimHeight = top - t.position.y + 0.25f;

            Sfx.Play("hit", 0.6f, 0.45f, 0f);       // a stone crack from up on the roof
            Sfx.Play("oof_1", 0.45f, 1.45f, 0f);    // a startled yelp
            Shake(0.06f, 0.2f);
            SetEyes(0.7f);                          // a glint in the statue's eyes
            if (anim) anim.Play("Hurt", 0, 0f);     // flinch
            pm.FaceTowards(new Vector2(side, 0f));
            exclaimOver = t;

            // A little hop back, away from the statue.
            bool sim = body && body.simulated;
            if (body) body.simulated = false;
            Vector3 from = t.position, to = from + new Vector3(-side * 0.25f, 0f, 0f);
            yield return Tween(0.3f, u =>
            {
                t.position = Vector3.Lerp(from, to, u) + Vector3.up * Mathf.Sin(u * Mathf.PI) * 0.45f;
                exclaim = Mathf.Clamp01(u * 4f);
                SetEyes(0.7f * (1f - u));
            });
            if (body) body.simulated = sim;
            SetEyes(0f);

            // Frozen, staring up at it.
            yield return Wait(0.55f);
            if (anim) anim.Play("Idle", 0, 0f);
            yield return Tween(0.25f, u => exclaim = 1f - u);
            exclaim = 0f;
            exclaimOver = null;
        }

        void DrawExclaim()
        {
            Vector3 p = Camera.main.WorldToScreenPoint(exclaimOver.position + Vector3.up * exclaimHeight);
            if (p.z < 0f) return;
            exclaimStyle ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.LowerCenter, fontStyle = FontStyle.Bold };
            float pop = 1f + 0.4f * Mathf.Sin(Mathf.Clamp01(exclaim) * Mathf.PI);   // swells as it pops in and out
            exclaimStyle.fontSize = Mathf.RoundToInt(Screen.height * 0.07f * pop);
            float w = Screen.height * 0.2f, h = Screen.height * 0.14f;
            var r = new Rect(p.x - w / 2f, Screen.height - p.y - h, w, h);
            GUI.color = Color.white;
            exclaimStyle.normal.textColor = new Color(0f, 0f, 0f, exclaim * 0.8f);
            GUI.Label(new Rect(r.x + 3, r.y + 3, r.width, r.height), "!", exclaimStyle);
            exclaimStyle.normal.textColor = new Color(1f, 0.9f, 0.25f, exclaim);
            GUI.Label(r, "!", exclaimStyle);
        }

        // ---------- Helpers ----------
        static IEnumerator Tween(float duration, Action<float> step)
        {
            for (float t = 0f; t < duration; t += Time.deltaTime)
            {
                step(t / duration);
                yield return null;
            }
            step(1f);
        }

        static IEnumerator Wait(float s) { yield return new WaitForSeconds(s); }
        static float Ease(float u) => u * u * (3f - 2f * u);
        static float Snap(float v) => Mathf.Round(v * 140f) / 140f;   // the building's pixel grid

        void Shake(float amp, float dur) { if (cameraFollow) cameraFollow.Shake(amp, dur); }

        void SetGlobal(float intensity, Color color)
        {
            if (!globalLight) return;
            globalLight.intensity = intensity;
            globalLight.color = color;
        }

        void SetEyes(float k)
        {
            foreach (var e in eyes) if (e) { SetAlpha(e, Mathf.Clamp01(k)); e.transform.localScale = Vector3.one * (0.9f + 0.25f * k) * baseEyeScale; }
            if (eyeLight) eyeLight.intensity = 2.2f * k;
        }

        float baseEyeScale = 1f;
        Sprite ring;

        // A soft-edged hollow ring, 1 unit across, for shock waves.
        static Sprite MakeRing()
        {
            const int N = 128;
            var t = new Texture2D(N, N, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var c = new Color32[N * N];
            for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
            {
                float d = new Vector2(x + 0.5f - N / 2f, y + 0.5f - N / 2f).magnitude / (N / 2f);   // 0 centre .. 1 edge
                float a = Mathf.Clamp01(1f - Mathf.Abs(d - 0.88f) / 0.1f);
                c[y * N + x] = new Color32(255, 255, 255, (byte)(a * a * 255));
            }
            t.SetPixels32(c); t.Apply();
            return Sprite.Create(t, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f), N);
        }

        void Awake()
        {
            ring = MakeRing();
            if (eyes != null && eyes.Length > 0 && eyes[0]) baseEyeScale = eyes[0].transform.localScale.x;
        }

        static void SetAlpha(SpriteRenderer r, float a)
        {
            if (!r) return;
            var c = r.color; c.a = a; r.color = c;
        }

        Vector2 ChooseLanding(Vector2 playerPos)
        {
            Vector2 p = landingPoint;
            if (Vector2.Distance(p, playerPos) < 2.5f) p.x += playerPos.x <= p.x ? 2.5f : -2.5f;
            p.x = Mathf.Clamp(p.x, -8.5f, 8.5f);
            return p;
        }

        SpriteRenderer Fx(Sprite sprite, Vector2 pos, Color color, int order, bool lit)
        {
            var go = new GameObject("FX");
            go.transform.position = pos;
            var r = go.AddComponent<SpriteRenderer>();
            r.sprite = sprite;
            r.color = color;
            r.sortingOrder = order;
            if (!lit && unlit) r.sharedMaterial = unlit;
            return r;
        }

        // A bit of stone/dust thrown out, falling under gravity to the floor line, bouncing once, fading.
        void Chunk(Vector2 at, Color[] palette, float speed, float floorY)
        {
            var r = Fx(square, at, palette[Random.Range(0, palette.Length)], 30500, false);
            float size = Random.Range(0.04f, 0.13f);
            r.transform.localScale = new Vector3(size, size * Random.Range(0.6f, 1.2f), 1f);
            Vector2 v = Random.insideUnitCircle.normalized * speed; v.y = Mathf.Abs(v.y) * 0.8f + 1f;
            float spin = Random.Range(-720f, 720f), life = Random.Range(1.1f, 1.8f), age = 0f;
            bool bounced = false;
            fx.Add(dt =>
            {
                if (!r) return false;
                age += dt;
                v.y -= 16f * dt;
                var p = (Vector2)r.transform.position + v * dt;
                if (p.y < floorY && v.y < 0f)
                {
                    p.y = floorY;
                    if (bounced) { v = Vector2.zero; spin = 0f; }
                    else { v = new Vector2(v.x * 0.5f, -v.y * 0.3f); bounced = true; spin *= 0.4f; }
                }
                r.transform.position = p;
                r.transform.Rotate(0f, 0f, spin * dt);
                var c = r.color; c.a = Mathf.Clamp01((life - age) / 0.4f); r.color = c;
                if (age < life) return true;
                Destroy(r.gameObject);
                return false;
            });
        }

        // Grit trickling off the roof crest around the statue's base.
        void Pebble(float strength)
        {
            Vector2 at = (Vector2)statue.position + new Vector2(Random.Range(-0.9f, 0.9f), Random.Range(-0.05f, 0.25f));
            float floor = statue.parent ? statue.parent.position.y - 0.25f : at.y - 5f;
            Chunk(at, StoneBits, Mathf.Lerp(0.3f, 1.6f, strength), floor);
        }

        // An ember spat out of the cracks.
        void Spark(Vector2 at)
        {
            var r = Fx(square, at, Ember, 30600, false);
            r.transform.localScale = Vector3.one * Random.Range(0.03f, 0.06f);
            Vector2 v = Random.insideUnitCircle * 4f + Vector2.up * 2f;
            float age = 0f, life = Random.Range(0.4f, 0.8f);
            fx.Add(dt =>
            {
                if (!r) return false;
                age += dt; v.y -= 6f * dt; v *= 1f - 2f * dt;
                r.transform.position += (Vector3)(v * dt);
                var c = r.color; c.a = 1f - age / life; r.color = c;
                if (age < life) return true;
                Destroy(r.gameObject);
                return false;
            });
        }

        // An expanding shock ring. Ground rings are flattened to lie on the floor.
        void Ring(Vector2 at, float size, float duration, Color color, bool ground)
        {
            var r = Fx(ring, at, color, ground ? -900 : 30400, false);
            float age = 0f;
            fx.Add(dt =>
            {
                if (!r) return false;
                age += dt;
                float u = Mathf.Clamp01(age / duration), s = Mathf.Lerp(0.2f, size, 1f - (1f - u) * (1f - u));
                r.transform.localScale = new Vector3(s, ground ? s * 0.4f : s, 1f);
                var c = color; c.a = color.a * (1f - u); r.color = c;
                if (u < 1f) return true;
                Destroy(r.gameObject);
                return false;
            });
        }

        void Update()
        {
            float dt = Time.deltaTime;
            for (int i = fx.Count - 1; i >= 0; i--) if (!fx[i](dt)) fx.RemoveAt(i);
        }

        void OnGUI()
        {
            if (exclaim > 0f && exclaimOver && Camera.main) DrawExclaim();
            if (bars <= 0f && screenFlash <= 0f) return;
            float h = Screen.height * 0.09f * bars;
            GUI.color = Color.black;
            GUI.DrawTexture(new Rect(0, 0, Screen.width, h), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(0, Screen.height - h, Screen.width, h), Texture2D.whiteTexture);

            GUI.color = Color.white;   // the bars' tint would darken the text
            if (titleAlpha > 0f && !string.IsNullOrEmpty(titleText))
            {
                titleStyle ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
                subStyle ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Italic };
                titleStyle.fontSize = Mathf.RoundToInt(Screen.height * 0.065f);
                subStyle.fontSize = Mathf.RoundToInt(Screen.height * 0.03f);
                float y = Screen.height * 0.64f, th = Screen.height * 0.09f;
                var r = new Rect(0, y, Screen.width, th);
                titleStyle.normal.textColor = new Color(0, 0, 0, titleAlpha * 0.8f);
                GUI.Label(new Rect(r.x + 3, r.y + 3, r.width, r.height), titleText, titleStyle);
                titleStyle.normal.textColor = new Color(1f, 0.22f, 0.15f, titleAlpha);
                GUI.Label(r, titleText, titleStyle);
                if (!string.IsNullOrEmpty(subText))
                {
                    subStyle.normal.textColor = new Color(1f, 0.85f, 0.75f, titleAlpha);
                    GUI.Label(new Rect(0, y + th, Screen.width, Screen.height * 0.05f), subText, subStyle);
                }
            }

            if (screenFlash > 0f)
            {
                GUI.color = new Color(1f, 1f, 1f, screenFlash * 0.85f);
                GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            }
            GUI.color = Color.white;
        }
    }
}

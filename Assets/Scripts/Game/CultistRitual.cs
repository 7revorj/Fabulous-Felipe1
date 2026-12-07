using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Ghastly
{
    /// <summary>
    /// A ritual in progress over the Ossuary's blood circle, until Felipe walks in on it.
    ///
    /// Five cultists stand on the points of the painted pentagram, facing in, swaying between holding their hex orb at the
    /// chest and raising it overhead in a ripple around the circle, in time with a droning chant. The circle burns
    /// magenta over the floor paint, embers rise off its lines, a beam runs from each orb to a dark swirling orb that
    /// hangs over the centre, and the whole room is lit purple by it.
    ///
    /// <see cref="Interrupt"/> (LevelController, as the room's gate shuts behind Felipe): the chant warps down and dies, the
    /// beams snap one by one in sparks, the orb shudders, sucks in and bursts into shards with a shockwave across the
    /// floor; the circle flickers out, the cultists are thrown back, turn on him, and the fight is on.
    ///
    /// Everything here is drawn in code. Sounds: Resources/Sfx/ritual_chant (loop) and ritual_break (made by
    /// AgentScripts/SfxBuilder.cs; the break's crackles and burst land on <see cref="Snaps"/> and <see cref="BurstAt"/>).
    /// </summary>
    public class CultistRitual : MonoBehaviour
    {
        const float Cycle = 1.6f;          // one chanted syllable; the ritual_chant loop is two
        const float OrbHeight = 1.75f;     // the orb hangs this far over the circle's centre
        const float FeetToRoot = 0.38f;
        const int Ppu = 32;                // the dungeon floor's pixel grid
        const float PoseLow = 0.241f, PoseHigh = 0.40f;   // Cultist_Attack frames 1 (orb at the chest) and 2 (held up)
        // Where the orb is in those frames, from the feet, art facing right.
        static readonly Vector2 HandLow = new(0.45f, 0.87f), HandHigh = new(-0.26f, 1.35f);
        // ritual_break: a crackle as each beam snaps, then the orb implodes and bursts.
        static readonly float[] Snaps = { 0.05f, 0.14f, 0.22f, 0.30f, 0.38f };
        const float BurstAt = 0.5f;

        static readonly Color Magenta = new(1f, 0.28f, 0.72f);
        static readonly Color Hot = new(1f, 0.6f, 0.92f);

        class Cultist
        {
            public GameObject go;
            public EnemyBrain brain;
            public Health health;
            public TopDownMover mover;
            public Animator anim;
            public Evade[] evades;
            public float phase;
            public bool high;
            public SpriteRenderer beam;
        }

        class Bit
        {
            public SpriteRenderer r;
            public Vector2 pos, vel, scale0, scale1;
            public float age, life, gravity, spin, alpha0;
            public Color col;
        }

        readonly List<Cultist> cultists = new();
        readonly List<Bit> bits = new();
        readonly List<SpriteRenderer> motes = new();
        Vector2 centre, radii;
        Vector2[] points;
        SpriteRenderer glow, orbHalo, orbCore, orbRim, pillar;
        Light2D lamp;
        AudioSource chant;
        Material unlit;
        Transform player;
        CameraFollow cam;
        int orbOrder;
        bool chanting = true, orbShown = true;
        float glowLevel = 1f, orbScale = 1f, emberDebt, lampBoost;
        Vector2 orbJitter;
        Color rimColor = Hot;

        static Sprite disc, solid, ring, beamSprite, speck;

        public bool Interrupted { get; private set; }

        Vector2 OrbPos => centre + new Vector2(0f, OrbHeight) + orbJitter;

        /// <summary>
        /// Sets the ritual going: the cultists (spawned on the spot, held still, unhurtable) and the effects.
        /// <paramref name="radii"/> are the painted circle's (DungeonArt.RitualCircle); spawn positions are roots.
        /// </summary>
        public static CultistRitual Create(Vector2 centre, Vector2 radii, IEnumerable<(GameObject prefab, Vector2 root)> spawns)
        {
            var go = new GameObject("Cultist Ritual");
            var r = go.AddComponent<CultistRitual>();
            r.centre = centre; r.radii = radii;
            foreach (var (prefab, root) in spawns)
                if (prefab) r.AddCultist(Instantiate(prefab, root, Quaternion.identity));
            r.Build();
            return r;
        }

        void AddCultist(GameObject go)
        {
            go.name = "Cultist (ritual)";
            var c = new Cultist
            {
                go = go,
                brain = go.GetComponent<EnemyBrain>(),
                health = go.GetComponent<Health>(),
                mover = go.GetComponent<TopDownMover>(),
                anim = go.GetComponentInChildren<Animator>(),
                evades = go.GetComponents<Evade>(),
            };
            if (c.brain) c.brain.Paused = true;
            if (c.health) c.health.Immune = true;
            foreach (var e in c.evades) e.enabled = false;
            Vector2 toCentre = centre - Feet(go.transform);
            if (Mathf.Abs(toCentre.x) < 0.3f) toCentre.x = -0.5f;   // the one at the top point: turn him a little, to the left
            if (c.mover) c.mover.FaceTowards(toCentre);
            if (c.anim) { c.anim.speed = 0f; c.anim.Play("Attack", 0, PoseLow); }
            // A ripple around the circle: each one raises his orb a beat after the one before.
            c.phase = Mathf.Repeat(Mathf.Atan2(-toCentre.y / radii.y, -toCentre.x / radii.x) / (2f * Mathf.PI), 1f);
            cultists.Add(c);
        }

        static Vector2 Feet(Transform t) => (Vector2)t.position + Vector2.down * FeetToRoot;

        void Build()
        {
            var shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default") ?? Shader.Find("Sprites/Default");
            unlit = new Material(shader);
            MakeSprites();
            cam = FindAnyObjectByType<CameraFollow>();
            var p = GameObject.FindWithTag("Player");
            if (p) player = p.transform;

            // Sorted like a character standing at the circle's centre: in front of the three at the back, behind the two
            // at the front.
            orbOrder = -Mathf.RoundToInt((centre.y + FeetToRoot) * 100f);

            points = new Vector2[5];
            for (int k = 0; k < 5; k++)
            {
                float a = (90f + 72f * k) * Mathf.Deg2Rad;
                points[k] = centre + new Vector2(Mathf.Cos(a) * radii.x * 0.84f, Mathf.Sin(a) * radii.y * 0.84f);
            }

            glow = Renderer("Circle Glow", PentagramSprite(out var at), -950);
            glow.transform.position = at;

            pillar = Renderer("Pillar", beamSprite, orbOrder - 3);
            orbHalo = Renderer("Orb Halo", disc, orbOrder);
            orbCore = Renderer("Orb Core", solid, orbOrder + 1);
            orbRim = Renderer("Orb Rim", ring, orbOrder + 2);
            orbCore.color = new Color(0.07f, 0f, 0.1f, 1f);
            for (int i = 0; i < 10; i++) motes.Add(Renderer("Mote", speck, orbOrder + 3));

            foreach (var c in cultists) c.beam = Renderer("Beam", beamSprite, orbOrder - 2);

            var lg = new GameObject("Ritual Light");
            lg.transform.SetParent(transform, false);
            lamp = lg.AddComponent<Light2D>();
            lamp.lightType = Light2D.LightType.Point;
            lamp.color = new Color(0.85f, 0.25f, 0.72f);
            lamp.pointLightOuterRadius = 6.5f;
            lamp.pointLightInnerRadius = 0.6f;
            lamp.intensity = 1.3f;

            var clip = Resources.Load<AudioClip>("Sfx/ritual_chant");
            if (clip)
            {
                chant = gameObject.AddComponent<AudioSource>();
                chant.clip = clip; chant.loop = true; chant.spatialBlend = 0f; chant.volume = 0f;
                chant.Play();
            }
        }

        SpriteRenderer Renderer(string name, Sprite sprite, int order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite; sr.sharedMaterial = unlit; sr.sortingOrder = order;
            return sr;
        }

        // Where in the chant we are, 0..1 through a syllable (follows the audio, so the sway stays on the voices).
        float Phase() => chant && chant.isPlaying ? Mathf.Repeat(chant.time / Cycle, 1f) : Mathf.Repeat(Time.time / Cycle, 1f);

        void Update()
        {
            float p = Phase();
            float pulse = 0.5f + 0.5f * Mathf.Cos(p * 2f * Mathf.PI);   // peaks as each syllable starts

            if (chanting)
            {
                foreach (var c in cultists)
                {
                    if (!c.go || !c.anim) continue;
                    bool high = Mathf.Repeat(p - c.phase * 0.5f, 1f) < 0.5f;
                    if (high != c.high) { c.high = high; c.anim.Play("Attack", 0, high ? PoseHigh : PoseLow); }
                }
                if (chant && player)
                {
                    float d = Vector2.Distance(player.position, centre);
                    chant.volume = Mathf.Lerp(0.1f, 0.5f, 1f - Mathf.Clamp01((d - 3f) / 18f)) * Sfx.Volume;
                }
                SpawnEmbers();
            }

            // The circle on the floor.
            var gc = Magenta; gc.a = glowLevel * (chanting ? 0.55f + 0.35f * pulse : 1f);
            glow.color = gc;
            glow.enabled = glowLevel > 0.01f;

            // The orb, its halo breathing with the chant, motes circling it.
            Vector2 orb = OrbPos;
            float breathe = 1f + 0.1f * pulse;
            orbHalo.enabled = orbCore.enabled = orbRim.enabled = pillar.enabled = orbShown;
            if (orbShown)
            {
                orbHalo.transform.position = orb; orbHalo.transform.localScale = Vector3.one * (2.3f * orbScale * breathe);
                orbHalo.color = new Color(0.95f, 0.25f, 0.75f, 0.5f);
                orbCore.transform.position = orb; orbCore.transform.localScale = Vector3.one * (0.6f * orbScale);
                orbRim.transform.position = orb; orbRim.transform.localScale = Vector3.one * (0.8f * orbScale * breathe);
                orbRim.color = rimColor;
                Stretch(pillar, centre, orb, 0.55f * orbScale, new Color(0.9f, 0.2f, 0.7f, 0.22f + 0.1f * pulse));
            }
            for (int i = 0; i < motes.Count; i++)
            {
                var m = motes[i];
                m.enabled = orbShown;
                if (!orbShown) continue;
                float a = Time.time * (1.6f + 0.25f * (i % 3)) + i * (2f * Mathf.PI / motes.Count);
                m.transform.position = orb + new Vector2(Mathf.Cos(a) * 0.75f, Mathf.Sin(a) * 0.3f) * orbScale;
                m.transform.localScale = Vector3.one * 1.5f;
                m.sortingOrder = Mathf.Sin(a) < 0f ? orbOrder + 3 : orbOrder - 1;   // passing in front of the orb, then behind
                m.color = new Color(1f, 0.55f, 0.9f, 0.6f + 0.4f * Mathf.Abs(Mathf.Sin(a * 2f)));
            }

            // A beam from each raised orb into the big one.
            foreach (var c in cultists)
            {
                if (!c.beam || !c.beam.enabled) continue;
                if (!c.go) { c.beam.enabled = false; continue; }
                Stretch(c.beam, Hand(c), orb, 0.08f + 0.04f * Random.value, new Color(1f, 0.4f, 0.86f, 0.55f + 0.3f * pulse));
            }

            if (lamp)
            {
                lamp.transform.position = orb;
                lamp.intensity = (chanting ? 1.2f + 0.4f * pulse : 1f) * glowLevel * (orbShown ? 1f : 0.6f) + lampBoost;
                lamp.enabled = lamp.intensity > 0.01f;
            }

            UpdateBits();
        }

        Vector2 Hand(Cultist c)
        {
            var h = c.high ? HandHigh : HandLow;
            if (c.mover && c.mover.Facing.x < 0f) h.x = -h.x;
            return Feet(c.go.transform) + h;
        }

        // Lays the beam sprite (1 unit long, pivot at its left end) from a to b.
        static void Stretch(SpriteRenderer r, Vector2 a, Vector2 b, float thickness, Color col)
        {
            Vector2 d = b - a;
            r.transform.position = a;
            r.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
            r.transform.localScale = new Vector3(d.magnitude, thickness, 1f);
            r.color = col;
        }

        void SpawnEmbers()
        {
            emberDebt += Time.deltaTime * 22f;
            while (emberDebt >= 1f)
            {
                emberDebt -= 1f;
                Vector2 at;
                if (Random.value < 0.55f)
                {   // along a line of the star
                    int k = Random.Range(0, 5);
                    at = Vector2.Lerp(points[k], points[(k + 2) % 5], Random.value);
                }
                else
                {   // or the ring
                    float a = Random.value * 2f * Mathf.PI, e = Random.value < 0.6f ? 1f : 0.84f;
                    at = centre + new Vector2(Mathf.Cos(a) * radii.x * e, Mathf.Sin(a) * radii.y * e);
                }
                var b = Spawn(speck, at, -Mathf.RoundToInt((at.y + FeetToRoot) * 100f) + 1);
                b.vel = new Vector2(Random.Range(-0.1f, 0.1f), Random.Range(0.5f, 1.1f));
                b.life = Random.Range(0.9f, 1.6f);
                b.scale0 = b.scale1 = Vector2.one * Random.Range(1f, 1.6f);
                b.col = Color.Lerp(Hot, new Color(1f, 0.55f, 0.3f), Random.value * 0.4f);
                b.alpha0 = 0.85f;
            }
        }

        Bit Spawn(Sprite sprite, Vector2 at, int order)
        {
            var r = Renderer("Bit", sprite, order);
            var b = new Bit { r = r, pos = at, scale0 = Vector2.one, scale1 = Vector2.one, alpha0 = 1f, col = Color.white };
            r.transform.position = at;
            bits.Add(b);
            return b;
        }

        void UpdateBits()
        {
            float dt = Time.deltaTime;
            for (int i = bits.Count - 1; i >= 0; i--)
            {
                var b = bits[i];
                b.age += dt;
                if (b.r) b.r.enabled = b.age >= 0f;   // a negative age is a delay before it appears
                if (b.age < 0f) continue;
                float u = b.age / b.life;
                if (u >= 1f || !b.r) { if (b.r) Destroy(b.r.gameObject); bits.RemoveAt(i); continue; }
                b.vel.y -= b.gravity * dt;
                b.pos += b.vel * dt;
                b.r.transform.position = b.pos;
                if (b.spin != 0f) b.r.transform.Rotate(0f, 0f, b.spin * dt);
                b.r.transform.localScale = Vector2.Lerp(b.scale0, b.scale1, u);
                var c = b.col; c.a = b.alpha0 * (1f - u * u);
                b.r.color = c;
            }
        }

        // ------------------------------------------------------------------ the interruption

        /// <summary>Felipe walks in on it. Returns once the cultists are free to fight.</summary>
        public IEnumerator Interrupt(Transform felipe)
        {
            if (Interrupted) yield break;
            Interrupted = true;
            chanting = false;
            if (felipe) player = felipe;
            Sfx.Play("ritual_break", 0.9f, 1f, 0f);
            if (chant) StartCoroutine(TapeStop(0.45f));

            // The beams snap, one at a time, in no particular order; the orb shudders, then sucks in.
            var order = new List<Cultist>(cultists);
            for (int i = order.Count - 1; i > 0; i--) { int j = Random.Range(0, i + 1); (order[i], order[j]) = (order[j], order[i]); }
            int snapped = 0;
            for (float t = 0f; t < BurstAt; t += Time.deltaTime)
            {
                while (snapped < order.Count && snapped < Snaps.Length && t >= Snaps[snapped]) Snap(order[snapped++]);
                float shake = 0.03f + 0.12f * t / BurstAt;
                orbJitter = Random.insideUnitCircle * shake;
                const float suck = 0.38f;
                orbScale = t < suck ? 1f + 0.3f * (t / suck) * Random.value : Mathf.Lerp(1.3f, 0.12f, (t - suck) / (BurstAt - suck));
                rimColor = Random.value < 0.35f ? Color.white : Hot;
                lampBoost = 1.5f * t / BurstAt;
                foreach (var c in cultists) if (c.go && c.anim) c.anim.Play("Attack", 0, Random.value < 0.5f ? PoseHigh : PoseLow);
                yield return null;
            }
            for (; snapped < order.Count; snapped++) Snap(order[snapped]);

            Burst();
            foreach (var c in cultists)
            {
                if (!c.go) continue;
                if (c.anim) { c.anim.speed = 1f; c.anim.Play("Hurt", 0, 0f); }
                Vector2 away = Feet(c.go.transform) - centre;
                if (c.mover) c.mover.ApplyKnockback(away.normalized * 5f, 0.45f);
            }
            StartCoroutine(FlickerOut(1.6f));
            yield return new WaitForSeconds(1.5f);   // reeling while the burst clears

            // They turn on him...
            foreach (var c in cultists)
            {
                if (!c.go) continue;
                if (player && c.mover) c.mover.FaceTowards((Vector2)player.position - (Vector2)c.go.transform.position);
                if (c.anim) c.anim.Play("Idle", 0, 0f);
            }
            yield return new WaitForSeconds(0.45f);

            // ...and it's a fight.
            foreach (var c in cultists)
            {
                if (!c.go) continue;
                if (c.health) c.health.Immune = false;
                foreach (var e in c.evades) if (e) e.enabled = true;
                if (c.brain) c.brain.Paused = false;
            }
        }

        void Snap(Cultist c)
        {
            if (!c.beam || !c.beam.enabled) return;
            c.beam.enabled = false;
            if (!c.go) return;
            Vector2 a = Hand(c), b = OrbPos;
            for (int i = 0; i < 7; i++)
            {
                var s = Spawn(speck, Vector2.Lerp(a, b, Random.Range(0f, 0.5f)), orbOrder + 4);
                s.vel = Random.insideUnitCircle * Random.Range(1.5f, 4f) + Vector2.up;
                s.gravity = 6f; s.life = Random.Range(0.2f, 0.4f);
                s.scale0 = Vector2.one * 2f; s.scale1 = Vector2.one * 0.8f;
                s.col = Random.value < 0.5f ? Color.white : Hot;
            }
        }

        // The orb gives: a blinding flash in a bloom of magenta, two rings of force rolling out across the floor, a hail of
        // shards, a cloud of dark smoke that hangs, and glitter drifting down for a good while after.
        void Burst()
        {
            Vector2 at = OrbPos;
            orbShown = false;
            orbJitter = Vector2.zero;
            if (cam) cam.Shake(0.4f, 0.9f);

            var bloom = Spawn(disc, at, orbOrder + 5);
            bloom.life = 0.9f; bloom.scale0 = Vector2.one * 1.5f; bloom.scale1 = Vector2.one * 11f; bloom.col = Magenta; bloom.alpha0 = 0.75f;
            var flash = Spawn(disc, at, orbOrder + 7);
            flash.life = 0.5f; flash.scale0 = Vector2.one * 0.8f; flash.scale1 = Vector2.one * 8f; flash.col = Color.white;

            float squash = radii.y / radii.x;
            for (int k = 0; k < 2; k++)
            {
                var shock = Spawn(ring, centre, -940);
                shock.age = -0.16f * k;   // the second one a beat behind
                shock.life = 1.2f - 0.2f * k;
                shock.scale0 = new Vector2(1f, squash); shock.scale1 = new Vector2(16f - 4f * k, (16f - 4f * k) * squash);
                shock.col = k == 0 ? Hot : Color.white; shock.alpha0 = k == 0 ? 1f : 0.7f;
            }

            for (int i = 0; i < 56; i++)
            {
                float a = Random.value * 2f * Mathf.PI;
                var s = Spawn(speck, at, Random.value < 0.5f ? orbOrder + 6 : orbOrder - 1);
                s.vel = new Vector2(Mathf.Cos(a), Mathf.Sin(a) * 0.8f) * Random.Range(3.5f, 11f) + Vector2.up * 2f;
                s.gravity = 8f; s.life = Random.Range(0.9f, 1.6f); s.spin = Random.Range(-720f, 720f);
                float l = Random.Range(3f, 7f);
                s.scale0 = new Vector2(l, l * Random.Range(0.4f, 1f)); s.scale1 = s.scale0 * 0.4f;
                s.col = Random.value < 0.25f ? Color.white : Random.value < 0.6f ? Hot : new Color(0.35f, 0.05f, 0.4f);
            }
            for (int i = 0; i < 16; i++)
            {
                var s = Spawn(disc, at + Random.insideUnitCircle * 0.5f, orbOrder + 4);
                s.vel = Random.insideUnitCircle * 1.6f + Vector2.up * 0.5f;
                s.life = Random.Range(1.3f, 2.1f);
                s.scale0 = Vector2.one * 0.8f; s.scale1 = Vector2.one * Random.Range(2.6f, 4f);
                s.col = new Color(0.16f, 0.04f, 0.14f); s.alpha0 = 0.8f;
            }
            for (int i = 0; i < 40; i++)
            {   // glitter, drifting down over the circle long after the bang
                var s = Spawn(speck, at + Random.insideUnitCircle * 2.2f, orbOrder + 6);
                s.age = -Random.Range(0.1f, 0.6f);
                s.vel = new Vector2(Random.Range(-0.3f, 0.3f), Random.Range(-0.6f, 0.2f));
                s.life = Random.Range(1.4f, 2.4f);
                s.scale0 = s.scale1 = Vector2.one * Random.Range(1f, 2f);
                s.col = Random.value < 0.5f ? Hot : Color.white; s.alpha0 = 0.9f;
            }
            StartCoroutine(LampFade());
        }

        IEnumerator LampFade()
        {
            for (float t = 0f; t < 1.6f; t += Time.deltaTime)
            {
                lampBoost = Mathf.Lerp(5f, 0f, t / 1.6f);
                yield return null;
            }
            lampBoost = 0f;
        }

        // The circle sputters out: on, off, dimmer each time.
        IEnumerator FlickerOut(float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                float left = 1f - t / seconds;
                glowLevel = Random.value < 0.35f + 0.4f * left ? left : 0f;
                yield return null;
            }
            glowLevel = 0f;
        }

        // The chant drags down in pitch and dies, like a tape stopped by hand.
        IEnumerator TapeStop(float seconds)
        {
            float v = chant.volume;
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                float u = t / seconds;
                chant.pitch = Mathf.Lerp(1f, 0.3f, u);
                chant.volume = v * (1f - u);
                yield return null;
            }
            chant.Stop();
        }

        void OnDestroy()
        {
            if (unlit) Destroy(unlit);
        }

        // ------------------------------------------------------------------ sprites

        // The painted circle again, as light: the same rings and star (DungeonArt.RitualCircle), on the floor's pixel
        // grid, each line with a soft halo. White; tinted by the renderer.
        Sprite PentagramSprite(out Vector2 origin)
        {
            const float pad = 0.4f;
            int u0 = Mathf.FloorToInt((centre.x - radii.x - pad) * Ppu), v0 = Mathf.FloorToInt((centre.y - radii.y - pad) * Ppu);
            int u1 = Mathf.CeilToInt((centre.x + radii.x + pad) * Ppu), v1 = Mathf.CeilToInt((centre.y + radii.y + pad) * Ppu);
            int w = u1 - u0, h = v1 - v0;
            var px = new Color32[w * h];
            const float px1 = 1f / Ppu;
            for (int v = 0; v < h; v++)
                for (int u = 0; u < w; u++)
                {
                    var p = new Vector2((u0 + u + 0.5f) * px1, (v0 + v + 0.5f) * px1);
                    float e = Mathf.Sqrt(Sq((p.x - centre.x) / radii.x) + Sq((p.y - centre.y) / radii.y));
                    float d = Mathf.Min(Mathf.Abs(e - 1f), Mathf.Min(Mathf.Abs(e - 0.84f), Mathf.Abs(e - 0.2f))) * radii.y;
                    for (int k = 0; k < 5; k++) d = Mathf.Min(d, SegmentDistance(p, points[k], points[(k + 2) % 5]));
                    float core = Mathf.Clamp01(1f - (d - 0.6f * px1) / px1);
                    float halo = Mathf.Exp(-d / 0.13f) * 0.45f;
                    float runes = e > 0.865f && e < 0.975f ? 0.2f : 0f;   // the band of glyphs between the rings
                    float a = Mathf.Clamp01(Mathf.Max(core, halo + runes));
                    px[v * w + u] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            tex.SetPixels32(px);
            tex.Apply();
            origin = new Vector2(u0 * px1, v0 * px1);
            return Sprite.Create(tex, new Rect(0, 0, w, h), Vector2.zero, Ppu);
        }

        static float Sq(float x) => x * x;

        static float SegmentDistance(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return Vector2.Distance(p, a + ab * t);
        }

        static void MakeSprites()
        {
            if (disc) return;
            disc = Radial(64, d => Mathf.Pow(Mathf.Clamp01(1f - d), 1.6f));             // soft glow, 1 unit across
            solid = Radial(32, d => Mathf.Clamp01((1f - d) * 16f));                      // hard-edged disc
            ring = Radial(64, d => Mathf.Exp(-Sq(d - 0.85f) / 0.006f));                  // thin soft ring
            // The beam: 1 x 1 unit, pivot at its left end, bright along the middle and soft at the edges; laid down by
            // scaling x to the length and y to the thickness.
            var bt = new Texture2D(16, 16, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var bp = new Color32[16 * 16];
            for (int y = 0; y < 16; y++)
            {
                float d = Mathf.Abs(y + 0.5f - 8f) / 8f;
                byte a = (byte)(255f * Mathf.Clamp01(Mathf.Exp(-d * d * 6f) * 1.1f));
                for (int x = 0; x < 16; x++) bp[y * 16 + x] = new Color32(255, 255, 255, a);
            }
            bt.SetPixels32(bp); bt.Apply();
            beamSprite = Sprite.Create(bt, new Rect(0, 0, 16, 16), new Vector2(0f, 0.5f), 16f);
            var st = new Texture2D(2, 2, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            st.SetPixels32(new[] { new Color32(255, 255, 255, 255), new Color32(255, 255, 255, 255), new Color32(255, 255, 255, 255), new Color32(255, 255, 255, 255) });
            st.Apply();
            speck = Sprite.Create(st, new Rect(0, 0, 2, 2), new Vector2(0.5f, 0.5f), Ppu);   // two floor pixels square
        }

        // A square texture, one unit across, alpha from the distance to its centre (0 at the centre, 1 at the edge).
        static Sprite Radial(int n, System.Func<float, float> alpha)
        {
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            float c = n * 0.5f;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float d = Mathf.Sqrt(Sq(x + 0.5f - c) + Sq(y + 0.5f - c)) / c;
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(255f * Mathf.Clamp01(alpha(d))));
                }
            tex.SetPixels32(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), n);
        }
    }
}

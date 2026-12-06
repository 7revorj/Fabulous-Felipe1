using System;
using System.Collections;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Ghastly
{
    /// <summary>
    /// The fake final boss, played by WaveManager between the manhole climb-out and the real boss intro.
    /// An engine roars off-screen and Two Guys on Moto skid up the street: letterbox, "TWO GUYS ON MOTO / The Final
    /// Boss", boss music, boss bar. They make drive-by passes at Felipe until a grab lands: hit-stop, "os caras robou
    /// sua celular!", and they ride off laughing with his phone held high. Felipe breathes out ("phew"), the rooftop
    /// rumbles, he jumps out of his skin, and the gargoyle's intro takes over. Built by AgentScripts/MotoBossSetup.cs.
    /// </summary>
    public class MotoAmbush : MonoBehaviour
    {
        [SerializeField] GameObject motoPrefab;
        [SerializeField] CameraFollow cameraFollow;
        [Tooltip("What Felipe looks at when he's startled (the statue on the roof).")]
        [SerializeField] Transform startleAt;
        [SerializeField] string title = MotoBoss.Title;
        [SerializeField] string subtitle = "The Final Boss";
        [SerializeField] string stolen = "os caras robou sua celular!";
        [SerializeField] string relief = "phew";
        [SerializeField] string startled = "!?";
        [Tooltip("Where they enter from (off the right edge) and where they skid to a stop, x relative to Felipe.")]
        [SerializeField] float enterX = 14f, parkOffset = 5.5f;

        /// <summary>The moto's Health while they're on the street (shown on the boss bar), else null.</summary>
        public Health Boss { get; private set; }
        public bool Playing { get; private set; }

        // Overlay (OnGUI).
        float bars, titleAlpha, bannerAlpha, bannerAt;
        string titleText, subText;
        string speech; float speechAt, speechUntil;
        Transform speaker;
        GUIStyle titleStyle, subStyle, bannerStyle, speechStyle;

        /// <param name="cutscene">Called with true while the player has no control (WaveManager hides the boss bar).</param>
        public IEnumerator Play(Health player, Action<bool> cutscene)
        {
            Playing = true;
            var pt = player.transform;
            var pc = player.GetComponent<PlayerController>();
            var pm = player.GetComponent<TopDownMover>();
            var pa = player.GetComponent<MeleeAttacker>();
            var anim = pt.GetComponentInChildren<Animator>();
            void Freeze() { if (pc) pc.enabled = false; if (pa) pa.Cancel(); pm.Stop(); }
            speaker = pt;
            cutscene(true);
            Freeze();

            // 1. An engine screams up the street; they skid to a stop beside him.
            Sfx.Play("moto_rev", 1f, 0.9f, 0f);
            yield return new WaitForSeconds(0.5f);
            pm.FaceTowards(Vector2.right);
            float laneY = Mathf.Clamp(pt.position.y, -4.6f, 0.4f);
            float parkX = Mathf.Clamp(pt.position.x + parkOffset, -7.5f, 7.5f);
            if (Mathf.Abs(parkX - pt.position.x) < 3f) parkX = pt.position.x - parkOffset;
            var go = Instantiate(motoPrefab, new Vector3(enterX * Mathf.Sign(parkX - pt.position.x + 0.001f), laneY + 0.15f, 0f), Quaternion.identity);
            go.name = motoPrefab.name;
            var moto = go.GetComponent<MotoBoss>();
            Boss = go.GetComponent<Health>();
            Sfx.Play("moto_pass", 0.9f, 0.9f, 0f);
            yield return moto.DriveTo(new Vector2(parkX, moto.LaneY(laneY, pt.position.x, parkX)), 16f);
            moto.Face(pt.position.x - parkX);
            pm.FaceTowards(new Vector2(Mathf.Sign(parkX - pt.position.x), 0f));
            Sfx.Play("slam", 0.35f, 1.6f);
            Shake(0.08f, 0.2f);

            // 2. The title card, played completely straight.
            Music.Stop(0.3f);
            Sfx.Play("stinger", 0.6f, 1f, 0f);
            titleText = title; subText = subtitle;
            yield return Tween(0.5f, u => { bars = Ease(u); titleAlpha = u; });
            Sfx.Play("moto_rev", 0.9f, 1.1f, 0f);
            yield return new WaitForSeconds(1.5f);
            Music.Play("music_boss", 0.1f);
            yield return Tween(0.45f, u => { bars = 1f - Ease(u); titleAlpha = 1f - u; });

            // 3. The fight: drive-bys until a grab lands (or Felipe goes down for good).
            cutscene(false);
            if (pc && !player.IsDead) pc.enabled = true;
            moto.Active = true;
            var fight = StartCoroutine(moto.Fight());
            yield return new WaitUntil(() => moto.HasPhone || (player.IsDead && !Resurrection.WillRise(player)));
            if (!moto.HasPhone)
            {
                StopCoroutine(fight);
                moto.Active = false;
                Playing = false;
                yield break;   // game over: WaveManager restarts the scene
            }

            // 4. The phone is gone.
            cutscene(true);
            Freeze();
            Music.Stop(0.25f);
            bannerAt = Time.time;
            bannerAlpha = 1f;
            Sfx.Play("stinger", 0.5f, 1.6f, 0f);
            // They keep going, the passenger waving the phone over his head.
            StopCoroutine(fight);   // the grab pose turns into the phone held high by itself
            float dir = moto.Dir, away = dir * 15f;
            Sfx.Play("moto_away", 1f, 1f, 0f);
            // Easing off to wave it about on the way across the screen, then flooring it off the edge.
            IEnumerator Getaway()
            {
                Vector2 p0 = moto.transform.position;
                float slowTo = Mathf.Clamp(pt.position.x + dir * 7.5f, -8.5f, 8.5f);
                if ((slowTo - p0.x) * dir > 0.5f) yield return moto.DriveTo(new Vector2(slowTo, moto.LaneY(p0.y, p0.x, slowTo)), 5.5f, false, false);
                Sfx.Play("moto_rev", 0.6f, 1.2f, 0f);
                yield return moto.DriveTo(new Vector2(away, moto.LaneY(p0.y, p0.x, away)), 17f, false, false);
            }
            var drive = StartCoroutine(Getaway());
            for (float t = 0f; t < 4.5f && moto && (away - moto.transform.position.x) * dir > 0.05f; t += Time.deltaTime) yield return null;
            StopCoroutine(drive);
            Boss = null;
            Destroy(go);
            yield return Tween(0.4f, u => bannerAlpha = 1f - u);
            bannerAlpha = 0f;
            yield return new WaitUntil(() => !pm.IsStunned);
            pm.Stop();

            // 5. Phew.
            yield return new WaitForSeconds(0.35f);
            pm.FaceTowards(new Vector2(dir, 0f));   // watching them go
            Sfx.Play("phew", 0.9f);
            Say(relief, 1.5f);
            yield return new WaitForSeconds(1.7f);

            // 6. The roof rumbles. He nearly jumps out of his heels.
            Sfx.Play("rumble", 0.7f, 0.8f, 0f);
            Shake(0.1f, 0.5f);
            yield return new WaitForSeconds(0.25f);
            if (startleAt) pm.FaceTowards(new Vector2(Mathf.Sign(startleAt.position.x - pt.position.x), 0f));
            Say(startled, 1.1f);
            Sfx.Play("leap", 0.5f, 1.5f);
            if (anim) anim.Play("Jump", 0, 0f);
            var rb = player.GetComponent<Rigidbody2D>();
            bool sim = rb && rb.simulated;
            if (rb) rb.simulated = false;
            Vector3 home = pt.position;
            yield return Tween(0.3f, u => pt.position = home + Vector3.up * Mathf.Sin(u * Mathf.PI) * 0.55f);
            pt.position = home;
            if (rb) rb.simulated = sim;
            if (anim) anim.Play("Idle", 0, 0f);
            Sfx.Play("slam", 0.25f, 1.4f);
            yield return new WaitForSeconds(0.6f);

            Playing = false;   // WaveManager hands over to the boss intro, still in cutscene
        }

        void Say(string line, float seconds) { speech = line; speechAt = Time.time; speechUntil = Time.time + seconds; }

        void Shake(float amp, float dur) { if (cameraFollow) cameraFollow.Shake(amp, dur); }

        static IEnumerator Tween(float duration, Action<float> step)
        {
            for (float t = 0f; t < duration; t += Time.deltaTime) { step(t / duration); yield return null; }
            step(1f);
        }

        static float Ease(float u) => u * u * (3f - 2f * u);

        void OnGUI()
        {
            float h = Screen.height * 0.09f * bars;
            if (h > 0f)
            {
                GUI.color = Color.black;
                GUI.DrawTexture(new Rect(0, 0, Screen.width, h), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(0, Screen.height - h, Screen.width, h), Texture2D.whiteTexture);
                GUI.color = Color.white;
            }

            // The title card, styled exactly like the real boss's.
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
                subStyle.normal.textColor = new Color(1f, 0.85f, 0.75f, titleAlpha);
                GUI.Label(new Rect(0, y + th, Screen.width, Screen.height * 0.05f), subText, subStyle);
            }

            // The banner: slams in big and shakes, then settles.
            if (bannerAlpha > 0f)
            {
                bannerStyle ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, wordWrap = true };
                float age = Time.time - bannerAt;
                float pop = Mathf.Clamp01(age / 0.12f);
                float scale = Mathf.Lerp(1.6f, 1f, pop);
                bannerStyle.fontSize = Mathf.RoundToInt(Screen.height * 0.075f * scale);
                float shake = age < 0.6f ? Mathf.Sin(age * 90f) * 6f * (1f - age / 0.6f) : 0f;
                var r = new Rect(Screen.width * 0.05f + shake, Screen.height * 0.3f, Screen.width * 0.9f, Screen.height * 0.16f);
                GUI.color = new Color(0f, 0f, 0f, 0.55f * bannerAlpha);
                GUI.DrawTexture(new Rect(0, r.y + r.height * 0.1f, Screen.width, r.height * 0.8f), Texture2D.whiteTexture);
                GUI.color = Color.white;
                bannerStyle.normal.textColor = new Color(0f, 0f, 0f, 0.9f * bannerAlpha);
                GUI.Label(new Rect(r.x + 4, r.y + 4, r.width, r.height), stolen, bannerStyle);
                bannerStyle.normal.textColor = new Color(1f, 0.86f, 0.2f, bannerAlpha);
                GUI.Label(r, stolen, bannerStyle);
            }

            // Felipe's lines, over his head.
            if (!string.IsNullOrEmpty(speech) && Time.time < speechUntil && speaker)
            {
                var c = Camera.main;
                if (!c) return;
                Vector3 s = c.WorldToScreenPoint(speaker.position + Vector3.up * 1.9f);
                if (s.z < 0f) return;
                speechStyle ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
                speechStyle.fontSize = Mathf.RoundToInt(Screen.height * 0.042f);
                float pop = Mathf.Clamp01((Time.time - speechAt) / 0.12f);
                float fade = Mathf.Clamp01((speechUntil - Time.time) / 0.3f);
                var r = new Rect(s.x - 200f, Screen.height - s.y - 30f * pop, 400f, 50f);
                speechStyle.normal.textColor = new Color(0f, 0f, 0f, 0.85f * fade);
                GUI.Label(new Rect(r.x + 3, r.y + 3, r.width, r.height), speech, speechStyle);
                speechStyle.normal.textColor = new Color(1f, 0.92f, 0.95f, fade);
                GUI.Label(r, speech, speechStyle);
            }
            GUI.color = Color.white;
        }
    }
}

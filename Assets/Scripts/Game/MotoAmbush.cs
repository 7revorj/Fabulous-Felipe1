using System;
using System.Collections;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Ghastly
{
    /// <summary>
    /// The fake final boss, played by WaveManager between the manhole climb-out and the real boss intro.
    /// An engine roars off-screen and Two Guys on Moto skid up the street: letterbox, a "TWO GUYS ON MOTO" title card,
    /// boss music, boss bar. They make drive-by passes at Felipe until a grab lands: hit-stop, "os caras robou
    /// sua celular!", and they ride off laughing with his phone held high. Felipe cries "Meu celular!", the rooftop
    /// rumbles, he jumps out of his skin, and the gargoyle's intro takes over. Their "Olha cel-u-laaaaar!" in the stand-off,
    /// the theft line and Felipe's lines use the ending's DialogueBox (the bikers' and Felipe's portraits, narration). Built by AgentScripts/MotoBossSetup.cs.
    /// </summary>
    public class MotoAmbush : MonoBehaviour
    {
        [SerializeField] GameObject motoPrefab;
        [SerializeField] CameraFollow cameraFollow;
        [Tooltip("What Felipe looks at when he's startled (the statue on the roof).")]
        [SerializeField] Transform startleAt;
        [Tooltip("Felipe's face in the dialogue box (UI_Portrait on his sheet).")]
        [SerializeField] Sprite felipePortrait;
        [SerializeField] string title = MotoBoss.Title;
        [Tooltip("Optional line under the title card; empty shows the title alone.")]
        [SerializeField] string subtitle = "";
        [Tooltip("What they shout in the stand-off, eyeing his phone, before the title card.")]
        [SerializeField] string bikersLine = "Olha cel-u-laaaaar!";
        [Tooltip("Their name tab colour and voice blip pitch in the dialogue box (face: Resources/UI/Portrait_TwoGuysOnMoto).")]
        [SerializeField] Color bikersColor = new(1f, 0.66f, 0.3f);
        [SerializeField] float bikersPitch = 1.2f;
        [SerializeField] string stolen = "os caras robou sua celular!";
        [SerializeField] string relief = "Meu celular!";
        [SerializeField] string startled = "!?";
        [Tooltip("Where they enter from (off the right edge) and where they skid to a stop, x relative to Felipe.")]
        [SerializeField] float enterX = 14f, parkOffset = 5.5f;
        [Tooltip("Seconds Felipe stands listening to the engine (his dance cut short) before they come into view.")]
        [SerializeField] float listenTime = 1.1f;
        [Tooltip("Top speed of the arrival up the street (they brake to a stop beside him).")]
        [SerializeField] float arriveSpeed = 10f;
        [Tooltip("The stand-off once they've stopped: seconds before the title card and boss bar.")]
        [SerializeField] float standoff = 1.6f;

        /// <summary>The moto's Health while they're on the street (shown on the boss bar), else null.</summary>
        public Health Boss { get; private set; }
        public bool Playing { get; private set; }

        // Overlay (OnGUI).
        float bars, titleAlpha;
        string titleText, subText;
        GUIStyle titleStyle, subStyle;
        DialogueBox box;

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
            box = DialogueBox.On(gameObject);
            cutscene(true);
            Freeze();

            // 1. An engine screams up the street, cutting his manhole dance short; they skid to a stop beside him.
            Sfx.Play("moto_rev", 1f, 0.9f, 0f);
            if (anim) anim.Play("Idle", 0, 0f);   // the dance stops dead
            pm.FaceTowards(Vector2.right);         // ...what was that?
            yield return new WaitForSeconds(listenTime);
            float laneY = Mathf.Clamp(pt.position.y, -4.6f, 0.4f);
            float parkX = Mathf.Clamp(pt.position.x + parkOffset, -7.5f, 7.5f);
            if (Mathf.Abs(parkX - pt.position.x) < 3f) parkX = pt.position.x - parkOffset;
            var go = Instantiate(motoPrefab, new Vector3(enterX * Mathf.Sign(parkX - pt.position.x + 0.001f), laneY + 0.15f, 0f), Quaternion.identity);
            go.name = motoPrefab.name;
            var moto = go.GetComponent<MotoBoss>();
            Boss = go.GetComponent<Health>();
            Sfx.Play("moto_pass", 0.9f, 0.9f, 0f);
            yield return moto.DriveTo(new Vector2(parkX, moto.LaneY(laneY, pt.position.x, parkX)), arriveSpeed);
            moto.Face(pt.position.x - parkX);
            pm.FaceTowards(new Vector2(Mathf.Sign(parkX - pt.position.x), 0f));
            Sfx.Play("slam", 0.35f, 1.6f);
            Shake(0.08f, 0.2f);

            // A stand-off: they sit there idling at him for a beat before anything is announced.
            yield return new WaitForSeconds(standoff * 0.55f);
            Sfx.Play("moto_rev", 0.55f, 1.05f, 0f);
            yield return new WaitForSeconds(standoff * 0.45f);
            // They've spotted his phone.
            if (!string.IsNullOrEmpty(bikersLine))
            {
                var face = new DialogueBox.Face { sprite = Resources.Load<Sprite>("UI/Portrait_TwoGuysOnMoto"), region = new Rect(0.05f, 0.05f, 0.9f, 0.9f) };
                yield return box.Say(MotoBoss.Title, bikersColor, bikersLine, bikersPitch, face);
            }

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
            Sfx.Play("stinger", 0.5f, 1.6f, 0f);
            StartCoroutine(box.Narrate(stolen));   // types out while they ride off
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
            yield return new WaitWhile(() => box.Showing);
            yield return new WaitUntil(() => !pm.IsStunned);
            pm.Stop();

            // 5. "Meu celular!"
            yield return new WaitForSeconds(0.35f);
            pm.FaceTowards(new Vector2(dir, 0f));   // watching them go
            yield return box.Felipe(relief, felipePortrait);
            yield return new WaitForSeconds(0.2f);

            // 6. The roof rumbles. He nearly jumps out of his heels.
            Sfx.Play("rumble", 0.7f, 0.8f, 0f);
            Shake(0.1f, 0.5f);
            yield return new WaitForSeconds(0.25f);
            if (startleAt) pm.FaceTowards(new Vector2(Mathf.Sign(startleAt.position.x - pt.position.x), 0f));
            StartCoroutine(box.Felipe(startled, felipePortrait));   // the jump plays under it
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
            yield return new WaitWhile(() => box.Showing);

            Playing = false;   // WaveManager hands over to the boss intro, still in cutscene
        }

        void Shake(float amp, float dur) { if (cameraFollow) cameraFollow.Shake(amp, dur); }

        static IEnumerator Tween(float duration, Action<float> step)
        {
            for (float t = 0f; t < duration; t += Time.deltaTime) { step(t / duration); yield return null; }
            step(1f);
        }

        static float Ease(float u) => u * u * (3f - 2f * u);

        void OnGUI()
        {
            if (PauseMenu.IsOpen) return;   // IMGUI draws over UI Toolkit: keep the pause menu on top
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
                if (!string.IsNullOrEmpty(subText)) GUI.Label(new Rect(0, y + th, Screen.width, Screen.height * 0.05f), subText, subStyle);
            }

            GUI.color = Color.white;
        }
    }
}

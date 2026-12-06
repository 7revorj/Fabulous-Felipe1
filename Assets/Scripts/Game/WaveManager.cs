using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace Ghastly
{
    /// <summary>
    /// Runs the street scene: the final boss fight. There are no waves: as soon as Felipe has climbed out of the
    /// dungeon's manhole (ManholeEntrance), the fake final boss (MotoAmbush: Two Guys on Moto) robs him, then the boss intro
    /// cutscene plays and the gargoyle comes down to fight.
    /// Tracks the player and restarts on death. (Kept the WaveManager name so scene references stay intact.)
    /// </summary>
    public class WaveManager : MonoBehaviour
    {
        [SerializeField] Health player;
        [Tooltip("Fallback spawn for the boss if there is no Boss Intro (the first point is used).")]
        [SerializeField] Transform[] spawnPoints;
        [SerializeField] float restartDelay = 2f;

        [Header("Final boss")]
        [SerializeField] GameObject bossPrefab;
        [SerializeField] BossIntro bossIntro;
        [Tooltip("The fake final boss first (Two Guys on Moto steal his phone), then the real one. Optional.")]
        [SerializeField] MotoAmbush fakeBoss;
        [Tooltip("Pause after Felipe lands from the manhole before the cutscene starts.")]
        [SerializeField] float introDelay = 0.4f;

        public int EnemiesAlive => EnemyBrain.Alive;
        public Health Player => player;
        /// <summary>Fired when the boss is beaten (the player celebrates).</summary>
        public event Action WaveCleared;
        public Health Boss { get; private set; }
        public bool InCutscene { get; private set; }
        public bool Victory { get; private set; }
        /// <summary>The ending cutscene is playing (the HUD hides).</summary>
        public bool InEnding { get; private set; }

        void Start()
        {
            if (player != null) player.Died += () =>
            {
                if (Resurrection.WillRise(player)) return;   // a life left: he'll be raised, the fight goes on
                Music.Stop(1.5f); StartCoroutine(Restart());
            };
            Music.Play("music_stage", 1f);   // carries on from the title screen if it's already playing
            StartCoroutine(BossFight());
        }

        IEnumerator BossFight()
        {
            InCutscene = true;   // the manhole climb-out and the boss intro run back to back
            yield return new WaitWhile(() => ManholeEntrance.Busy);   // Felipe is still climbing out of the manhole
            if (introDelay > 0f) yield return new WaitForSeconds(introDelay);
            if (player == null || player.IsDead || !bossPrefab) { InCutscene = false; yield break; }

            if (fakeBoss)
            {
                StartCoroutine(fakeBoss.Play(player, c => InCutscene = c));
                while (fakeBoss.Playing) { Boss = fakeBoss.Boss; yield return null; }
                Boss = null;
                InCutscene = true;
                if (player.IsDead && !Resurrection.WillRise(player)) yield break;   // the restart is already on its way
            }

            if (bossIntro) yield return bossIntro.Play(bossPrefab, player, h => Boss = h);
            else
            {
                Vector3 at = spawnPoints != null && spawnPoints.Length > 0 && spawnPoints[0] ? spawnPoints[0].position : Vector3.zero;
                Boss = Instantiate(bossPrefab, at, Quaternion.identity).GetComponent<Health>();
            }
            InCutscene = false;

            yield return new WaitUntil(() => Boss == null || Boss.IsDead || (player.IsDead && !Resurrection.WillRise(player)));
            yield return new WaitWhile(() => Resurrection.WillRise(player));   // e.g. a stray kiss finished him while Felipe was down
            if (!player.IsDead)
            {
                Music.Stop(0.6f);
                var finish = FindAnyObjectByType<FinishSequence>();
                if (finish) yield return finish.KO(Boss ? Boss.transform : null);   // the big K.O. on the beaten boss
                Victory = true;
                Sfx.Play("victory", 0.9f, 1f, 0f, 0.9f);   // after the boss's death crash
                WaveCleared?.Invoke();   // player celebrates
                var ending = FindAnyObjectByType<EndingCutscene>();
                if (ending) { InCutscene = InEnding = true; yield return ending.Play(player); }   // the door, Trevor & Marina, açaí
            }
        }

        IEnumerator Restart()
        {
            var finish = FindAnyObjectByType<FinishSequence>();
            if (finish) yield return finish.GameOver(player ? player.transform : null);   // ends on a black screen
            else yield return new WaitForSeconds(restartDelay);
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }

        void Update()
        {
            // Quick restart for testing.
            if (Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame)
                SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }
    }
}

using System.Collections;
using UnityEngine;

namespace Ghastly
{
    /// <summary>
    /// The street: the final boss fight. There are no fight rooms: as soon as Felipe has climbed out of the dungeon's
    /// manhole (ManholeEntrance), the fake final boss (MotoAmbush: Two Guys on Moto) robs him, then the boss intro
    /// cutscene plays and the gargoyle comes down to fight. Beating him plays the ending (EndingCutscene), or without
    /// one, DebugHUD's VICTORY card. Death, restarts, music and the HUD are the shared <see cref="LevelController"/>'s.
    /// (Was WaveManager; the script keeps its GUID so the street scene's reference holds.)
    /// </summary>
    public class StreetLevel : LevelController
    {
        [Tooltip("Fallback spawn for the boss if there is no Boss Intro (the first point is used).")]
        [SerializeField] Transform[] spawnPoints;

        [Header("Final boss")]
        [SerializeField] GameObject bossPrefab;
        [SerializeField] BossIntro bossIntro;
        [Tooltip("The fake final boss first (Two Guys on Moto steal his phone), then the real one. Optional.")]
        [SerializeField] MotoAmbush fakeBoss;
        [Tooltip("Pause after Felipe lands from the manhole before the cutscene starts.")]
        [SerializeField] float introDelay = 0.4f;

        public bool Victory { get; private set; }
        /// <summary>The ending cutscene is playing (the HUD hides).</summary>
        public bool InEnding { get; private set; }

        protected override string DefaultMusic => "music_stage";
        protected override bool HudHidden => InEnding;
        protected override bool ShowControls => !Victory;

        protected override void Start()
        {
            fade = 0f;   // ManholeEntrance brings the street up from black itself
            base.Start();
            PlayMusic(LevelMusic, 1f);   // carries on from the title screen if it's already playing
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
                bossName = MotoBoss.Title;
                StartCoroutine(fakeBoss.Play(player, c => InCutscene = c));
                while (fakeBoss.Playing) { Boss = fakeBoss.Boss; yield return null; }
                Boss = null;
                InCutscene = true;
                if (GameOver) yield break;   // the restart is already on its way
            }

            bossName = "DEMON GARGOYLE";
            if (bossIntro) yield return bossIntro.Play(bossPrefab, player, h => Boss = h);
            else
            {
                Vector3 at = spawnPoints != null && spawnPoints.Length > 0 && spawnPoints[0] ? spawnPoints[0].position : Vector3.zero;
                Boss = Instantiate(bossPrefab, at, Quaternion.identity).GetComponent<Health>();
            }
            InCutscene = false;

            yield return new WaitUntil(() => Boss == null || Boss.IsDead || GameOver);
            yield return new WaitWhile(() => Resurrection.WillRise(player));   // e.g. a stray kiss finished him while Felipe was down
            if (!player.IsDead)
            {
                Music.Stop(0.6f);
                var finish = FindAnyObjectByType<FinishSequence>();
                if (finish) yield return finish.KO(Boss ? Boss.transform : null);   // the big K.O. on the beaten boss
                Victory = true;
                Sfx.Play("victory", 0.9f, 1f, 0f, 0.9f);   // after the boss's death crash
                RaiseWaveCleared();   // he celebrates
                var ending = FindAnyObjectByType<EndingCutscene>();
                if (ending) { InCutscene = InEnding = true; yield return ending.Play(player); }   // the door, Trevor & Marina, açaí
            }
        }
    }
}

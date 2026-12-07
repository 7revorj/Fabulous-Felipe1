using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Ghastly
{
    // The encounter runner: how every fight room plays out, whatever level it's in.
    public abstract partial class LevelController
    {
        /// <summary>Bring an enemy in: it walks in from off-screen in its lane (a ghost rises on the spot). `walk` is
        /// the entrance, for waiting on it. Override to dress enemies for the level (the club's silhouettes).</summary>
        protected virtual GameObject SpawnEnemy(GameObject prefab, Vector2 at, out Coroutine walk) =>
            EnemyEntrance.Spawn(this, prefab, at, out walk);

        /// <summary>The resident boss's music cut out for his speech (true), or dropped back in for the fight (false).</summary>
        protected virtual void OnBossMusicCue(bool cut) { }

        // Rooms where something's already going on when Felipe gets there: the ritual's cultists stand at their places.
        void SetUpRituals()
        {
            foreach (var e in encounters)
            {
                if (e == null || !e.ritual) continue;
                var here = new List<(GameObject, Vector2)>();
                foreach (var s in e.spawns) if (s.wave == 0 && s.prefab) here.Add((s.prefab, s.position));
                e.live = CultistRitual.Create(e.ritualCentre, e.ritualRadii, here);
            }
            if (encounters.Length == 0) OnAllCleared();
        }

        IEnumerator Fight(Encounter e)
        {
            Fighting = true;
            if (e.closeOnEnter != null) foreach (var b in e.closeOnEnter) if (b) b.Close();
            if (!string.IsNullOrEmpty(e.sting)) Sfx.Play(e.sting, 0.8f, 1f, 0f, 0.25f);
            if (cameraFollow) cameraFollow.Bounds = e.arena;
            if (e.live) yield return e.live.Interrupt(player ? player.transform : null);   // he walks in on them
            else yield return new WaitForSeconds(0.6f);

            var spawns = e.spawns ?? System.Array.Empty<EncounterSpawn>();
            for (int w = 0; w <= e.LastWave; w++)
            {
                foreach (var s in spawns)
                {
                    if (s.wave != w || !s.prefab || EnemyEntrance.InPlace(s.prefab)) continue;   // ghosts come last, below
                    if (e.live && w == 0) continue;   // the ritual's cultists are already here
                    // In from off-screen; a boss walks all the way in before his name card comes up.
                    var spawned = SpawnEnemy(s.prefab, s.position, out var walk);
                    if (s.boss) { if (walk != null) yield return walk; yield return BossEntrance(e, spawned); }
                    yield return new WaitForSeconds(0.3f);
                }
                if (Boss)
                {
                    yield return new WaitUntil(() => Boss == null || Boss.IsDead || GameOver);
                    if (GameOver) yield break;
                    yield return new WaitWhile(() => Resurrection.WillRise(player));   // he fell as the boss did: K.O. once he's back up
                    yield return BossDown();
                }
                // Ghosts only haunt an empty room: they rise once everyone else in the wave is down.
                bool ghosts = false;
                foreach (var s in spawns) if (s.wave == w && EnemyEntrance.InPlace(s.prefab)) ghosts = true;
                if (ghosts)
                {
                    yield return new WaitUntil(() => EnemyBrain.Alive == 0 || GameOver);
                    if (GameOver) yield break;
                    yield return new WaitForSeconds(0.6f);
                    foreach (var s in spawns)
                    {
                        if (s.wave != w || !EnemyEntrance.InPlace(s.prefab)) continue;
                        SpawnEnemy(s.prefab, s.position, out _);
                        yield return new WaitForSeconds(0.3f);
                    }
                }
                yield return new WaitUntil(() => EnemyBrain.Alive == 0 || GameOver);
                if (GameOver) yield break;
                yield return new WaitForSeconds(0.5f);
            }

            if (e.boss)
            {
                yield return ResidentBossFight(e);
                if (GameOver) yield break;
            }

            Sfx.Play("wave_clear", 0.8f, 1f, 0f);
            RaiseWaveCleared();   // he celebrates
            if (e.openOnClear != null) foreach (var b in e.openOnClear) if (b) b.Open();
            if (cameraFollow) cameraFollow.Bounds = levelBounds;
            goAlpha = 1.4f;
            Fighting = false;
            if (encounterIndex >= encounters.Length) OnAllCleared();
        }

        // A boss steps out: he holds still and shows off while his name card comes up and the boss music kicks in.
        IEnumerator BossEntrance(Encounter e, GameObject boss)
        {
            Boss = boss.GetComponent<Health>();
            bossName = string.IsNullOrEmpty(e.bossTitle) ? boss.name.Replace("(Clone)", "") : e.bossTitle;
            var brain = boss.GetComponent<EnemyBrain>();
            if (brain) brain.Paused = true;
            bossIntroPlaying = true;
            yield return null;   // let him wake up (Start) before he's posed
            if (boss && boss.TryGetComponent(out TopDownMover bm))
                bm.FaceTowards(new Vector2(Mathf.Sign(player.transform.position.x - boss.transform.position.x), 0f));
            if (boss && boss.TryGetComponent(out CharacterAnimator ba)) ba.Celebrate();
            ShowTitle(bossName, e.bossSubtitle, boss: true);
            Sfx.Play("stinger", 0.55f, 1f, 0f);
            if (cameraFollow) cameraFollow.Shake(0.12f, 0.4f);
            if (!string.IsNullOrEmpty(e.bossMusic)) PlayMusic(e.bossMusic, 0.4f);
            yield return new WaitForSeconds(e.bossIntro);
            bossIntroPlaying = false;
            if (brain && Boss && !Boss.IsDead) brain.Paused = false;
        }

        // The floor is clear and the boss who was here all along takes it personally: the record scratches to a stop,
        // he says his piece, his name card comes up, and his track drops in from the top so the fight starts on a downbeat.
        IEnumerator ResidentBossFight(Encounter e)
        {
            var rb = e.boss;
            Boss = rb.GetComponent<Health>();
            bossName = string.IsNullOrEmpty(e.bossTitle) ? rb.name : e.bossTitle;
            bossIntroPlaying = true;

            Music.Stop(0.15f);
            Sfx.Play("title_swish", 1f, 0.45f, 0f);   // the scratch
            OnBossMusicCue(cut: true);
            if (cameraFollow) cameraFollow.Shake(0.1f, 0.3f);
            yield return new WaitForSeconds(0.6f);

            // Two lines: the set-up, then the punchline with the pose and his name card. Each waits until it's been read.
            bool two = !string.IsNullOrEmpty(e.bossLine2);
            if (two) yield return rb.Speak(e.bossLine);
            rb.ShowOff(e.bossIntro);
            ShowTitle(bossName, e.bossSubtitle, boss: true);
            Sfx.Play("stinger", 0.55f, 1f, 0f);
            if (cameraFollow) cameraFollow.Shake(0.14f, 0.4f);
            float cardAt = Time.time;
            if (!string.IsNullOrEmpty(two ? e.bossLine2 : e.bossLine)) yield return rb.Speak(two ? e.bossLine2 : e.bossLine);
            float left = Mathf.Max(0.5f, e.bossIntro - 1.4f) - (Time.time - cardAt);   // let the name card have its moment
            if (left > 0f) yield return new WaitForSeconds(left);

            PlayMusic(string.IsNullOrEmpty(e.bossMusic) ? LevelMusic : e.bossMusic, 0.05f);   // from sample 0, so beat clocks lock to it
            OnBossMusicCue(cut: false);
            yield return new WaitForSeconds(0.8f);
            bossIntroPlaying = false;
            rb.Activate();

            yield return new WaitUntil(() => Boss == null || Boss.IsDead || GameOver);
            if (GameOver) yield break;
            yield return new WaitWhile(() => Resurrection.WillRise(player));   // he fell as the boss did: K.O. once he's back up
            yield return BossDown();
        }

        // The boss falls: the big K.O., then the level's own music comes back.
        IEnumerator BossDown()
        {
            var fallen = Boss;
            Music.Stop(0.6f);
            var finish = FindAnyObjectByType<FinishSequence>();
            if (finish) yield return finish.KO(fallen ? fallen.transform : null);
            Boss = null;
            PlayMusic(LevelMusic, 2f);
        }
    }
}

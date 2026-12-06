using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace Ghastly
{
    [Serializable]
    public class SpawnEntry
    {
        public GameObject prefab;
        [Tooltip("First wave this enemy can appear in. That wave always includes at least one.")]
        public int firstWave = 1;
        [Tooltip("Relative chance per spawn once available.")]
        public float weight = 1f;
    }

    /// <summary>Spawns escalating waves of enemies, tracks the player, and restarts on death.</summary>
    public class WaveManager : MonoBehaviour
    {
        [Tooltip("Which enemies can spawn, from which wave, how often. Overrides Enemy Prefabs when set.")]
        [SerializeField] SpawnEntry[] spawnTable;
        [Tooltip("Picked at random for each spawn. Falls back to Enemy Prefab if empty.")]
        [SerializeField] GameObject[] enemyPrefabs;
        [SerializeField] GameObject enemyPrefab;
        [SerializeField] Transform[] spawnPoints;
        [SerializeField] Health player;
        [SerializeField] int firstWaveSize = 2;
        [SerializeField] int extraPerWave = 1;
        [SerializeField] float timeBetweenWaves = 2f;
        [SerializeField] float restartDelay = 2f;

        [Header("Final boss")]
        [Tooltip("Spawned by the boss intro once this many waves are cleared. Leave empty for endless waves.")]
        [SerializeField] GameObject bossPrefab;
        [SerializeField] int bossAfterWave = 5;
        [SerializeField] BossIntro bossIntro;

        public int Wave { get; private set; }
        public bool BetweenWaves { get; private set; } = true;
        public int EnemiesAlive => EnemyBrain.Alive;
        public Health Player => player;
        public event Action WaveCleared;
        public Health Boss { get; private set; }
        public bool InCutscene { get; private set; }
        public bool Victory { get; private set; }
        public int BossAfterWave => bossPrefab ? bossAfterWave : 0;

        void Start()
        {
            if (player != null) player.Died += () => { Music.Stop(1.5f); StartCoroutine(Restart()); };
            Music.Play("music_stage", 1f);   // carries on from the title screen if it's already playing
            StartCoroutine(Loop());
        }

        IEnumerator Loop()
        {
            while (player != null && !player.IsDead)
            {
                BetweenWaves = true;
                yield return new WaitForSeconds(timeBetweenWaves);
                Wave++;
                BetweenWaves = false;

                int count = firstWaveSize + extraPerWave * (Wave - 1);
                var debuts = Debuts(Wave);   // enemies introduced this wave spawn first, guaranteed
                for (int i = 0; i < count; i++)
                {
                    Transform p = spawnPoints[UnityEngine.Random.Range(0, spawnPoints.Length)];
                    Vector2 jitter = UnityEngine.Random.insideUnitCircle * 0.75f;
                    GameObject prefab = i < debuts.Count ? debuts[i] : Pick(Wave);
                    Instantiate(prefab, (Vector2)p.position + jitter, Quaternion.identity);
                    yield return new WaitForSeconds(0.25f);
                }

                yield return new WaitUntil(() => EnemyBrain.Alive == 0);
                if (!player.IsDead) { Sfx.Play("wave_clear", 0.8f, 1f, 0f); WaveCleared?.Invoke(); }

                if (bossPrefab && Wave >= bossAfterWave && !player.IsDead)
                {
                    yield return BossFight();
                    yield break;
                }
            }
        }

        IEnumerator BossFight()
        {
            yield return new WaitForSeconds(1.2f);   // let the wave-clear celebration play
            InCutscene = true;
            if (bossIntro) yield return bossIntro.Play(bossPrefab, player, h => Boss = h);
            else Boss = Instantiate(bossPrefab, spawnPoints[0].position, Quaternion.identity).GetComponent<Health>();
            InCutscene = false;
            BetweenWaves = false;
            yield return new WaitUntil(() => Boss == null || Boss.IsDead || player.IsDead);
            if (!player.IsDead)
            {
                Music.Stop(0.6f);
                var finish = FindAnyObjectByType<FinishSequence>();
                if (finish) yield return finish.KO(Boss ? Boss.transform : null);   // the big K.O. on the beaten boss
                Victory = true;
                Sfx.Play("victory", 0.9f, 1f, 0f, 0.9f);   // after the boss's death crash
                WaveCleared?.Invoke();   // player celebrates
            }
        }

        bool UsingTable => spawnTable != null && spawnTable.Length > 0;

        System.Collections.Generic.List<GameObject> Debuts(int wave)
        {
            var list = new System.Collections.Generic.List<GameObject>();
            if (UsingTable)
                foreach (var e in spawnTable)
                    if (e.prefab && e.firstWave == wave && wave > 1) list.Add(e.prefab);
            return list;
        }

        GameObject Pick(int wave)
        {
            if (UsingTable)
            {
                float total = 0f;
                foreach (var e in spawnTable) if (e.prefab && wave >= e.firstWave) total += e.weight;
                float r = UnityEngine.Random.value * total;
                foreach (var e in spawnTable)
                {
                    if (!e.prefab || wave < e.firstWave) continue;
                    r -= e.weight;
                    if (r <= 0f) return e.prefab;
                }
            }
            return enemyPrefabs != null && enemyPrefabs.Length > 0
                ? enemyPrefabs[UnityEngine.Random.Range(0, enemyPrefabs.Length)]
                : enemyPrefab;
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

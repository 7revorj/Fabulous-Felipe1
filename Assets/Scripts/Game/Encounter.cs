using System;
using System.Collections;
using UnityEngine;

namespace Ghastly
{
    /// <summary>
    /// One enemy in an <see cref="Encounter"/>: what, where it ends up (it walks in from off-screen, or a ghost rises on
    /// the spot) and which wave. A <see cref="boss"/> spawn gets a name card, boss music, a boss bar and a K.O.
    /// </summary>
    [Serializable]
    public class EncounterSpawn
    {
        public GameObject prefab;
        public Vector2 position;
        [Tooltip("Spawns once every enemy of the previous wave in this fight is down.")]
        public int wave;
        [Tooltip("This one is the room's boss: name card and boss music when he steps out, a boss health bar, and a K.O. when he falls.")]
        public bool boss;
    }

    /// <summary>
    /// A fight room, run by <see cref="LevelController"/>: it starts when Felipe walks past <see cref="triggerX"/>, the
    /// camera is held to <see cref="arena"/>, the barriers in closeOnEnter shut, the waves come in, and once the room
    /// is clear the barriers in openOnClear open. Optional extras: a boss among the spawns, a boss already standing
    /// in the room (<see cref="boss"/>, who takes over after the last wave), a ritual in progress, a sting.
    /// The field names match the old per-level encounter types, so scenes and the AgentScripts stage builders still fit.
    /// </summary>
    [Serializable]
    public class Encounter
    {
        public string name;
        [Tooltip("The fight starts when the player walks past this x.")]
        public float triggerX;
        [Tooltip("The camera stays inside this rect until the room is cleared.")]
        public Rect arena;
        public Barrier[] closeOnEnter;
        public Barrier[] openOnClear;
        public EncounterSpawn[] spawns;
        [Tooltip("Optional sfx played as the barriers shut and the fight begins.")]
        public string sting;

        [Header("Boss")]
        [Tooltip("A boss already standing in the room (the DJ in his booth). He takes over once every wave is down.")]
        public ResidentBoss boss;
        [Tooltip("The boss's name card (a spawned boss's, or the resident boss's).")]
        public string bossTitle;
        public string bossSubtitle;
        [Tooltip("Resident boss: what he says as the music cuts out.")]
        public string bossLine;
        [Tooltip("Resident boss: optional second line, the punchline, with his name card.")]
        public string bossLine2;
        [Tooltip("Played while the boss is up (Resources/Music).")]
        public string bossMusic = "music_boss";
        [Tooltip("Seconds the boss shows off before he starts fighting.")]
        public float bossIntro = 1.6f;

        [Header("Ritual")]
        [Tooltip("A ritual in progress (CultistRitual): the wave-0 spawns stand at their places from the start, chanting " +
                 "over a glowing circle, and Felipe walking in breaks it up instead of them walking in.")]
        public bool ritual;
        [Tooltip("The ritual circle painted on the floor (DungeonArt.RitualCircle): centre, and the ellipse's radii.")]
        public Vector2 ritualCentre, ritualRadii;
        [NonSerialized] public CultistRitual live;

        /// <summary>The highest wave number among the spawns.</summary>
        public int LastWave
        {
            get
            {
                int last = 0;
                if (spawns != null) foreach (var s in spawns) last = Mathf.Max(last, s.wave);
                return last;
            }
        }
    }

    /// <summary>A named stretch of a level: its title card shows the first time Felipe walks past <see cref="startX"/>.</summary>
    [Serializable]
    public class LevelArea
    {
        public string title;
        public string subtitle;
        public float startX;
    }

    /// <summary>Something that shuts a fight room and opens again once it's clear: the manor's doors, the club's crowd,
    /// the dungeon's iron bars.</summary>
    public abstract class Barrier : MonoBehaviour
    {
        public bool Closed { get; protected set; }
        public abstract void Close();
        public abstract void Open();
    }

    /// <summary>A boss already standing in his room when Felipe gets there (the DJ at his decks): he plays along until
    /// the room's waves are down, then says his piece, shows off under his name card and starts fighting.</summary>
    public abstract class ResidentBoss : MonoBehaviour
    {
        /// <summary>Say a line in the dialogue box; finishes once it's been read.</summary>
        public abstract IEnumerator Speak(string line, bool skippable = true);
        /// <summary>Strike a pose for the name card.</summary>
        public abstract void ShowOff(float seconds);
        /// <summary>Start fighting.</summary>
        public abstract void Activate();
    }
}

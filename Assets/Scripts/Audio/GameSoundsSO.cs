using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;

namespace Combat.Audio
{
    // The one list the game reads: the mixer, the limit for each group, and the shared sounds. Lives in Resources.
    public class GameSoundsSO : ScriptableObject
    {
        public const string ResourcePath = "Audio/GameSounds";

        [Serializable]
        public class GroupEntry
        {
            public SoundGroup group;
            [Tooltip("The mixer group its sounds go through.")]
            public AudioMixerGroup output;
            [Tooltip("Most sounds of this group playing at once.")]
            [Min(0)] public int mostAtOnce = 4;
        }

        public AudioMixer mixer;
        public List<GroupEntry> groups = new List<GroupEntry>();

        [Header("Your weapons (each weapon's own clips are used when it has them)")]
        public SoundSO weaponShot;
        public SoundSO emptyClick;
        public SoundSO reload;
        [Tooltip("Has no clip of its own: only weapons with a draw clip make a sound.")]
        public SoundSO weaponDraw;

        [Header("Hits (each damage type's own clip is used when it has one, except for precision hits)")]
        public SoundSO hit;
        public SoundSO precisionHit;
        public SoundSO statusDamageHit;
        public SoundSO kill;

        [Header("Your character")]
        public SoundSO footstep;

        [Header("Pickups")]
        public SoundSO itemPickup;
        public SoundSO coinPickup;
        public SoundSO ammoPickup;

        private static GameSoundsSO active;

        // Never null: without the asset it is an empty list, so the game runs silent
        public static GameSoundsSO Active
        {
            get
            {
                if (active != null) return active;
                active = Resources.Load<GameSoundsSO>(ResourcePath);
                if (active == null)
                {
                    Debug.LogWarning("[Sound] No GameSounds asset, so the game is silent. Run FPS0 > Audio > Set Up Sounds.");
                    active = CreateInstance<GameSoundsSO>();
                }
                return active;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => active = null;

        // Every shared sound that is set
        public IEnumerable<SoundSO> Shared()
        {
            if (weaponShot != null) yield return weaponShot;
            if (emptyClick != null) yield return emptyClick;
            if (reload != null) yield return reload;
            if (weaponDraw != null) yield return weaponDraw;
            if (hit != null) yield return hit;
            if (precisionHit != null) yield return precisionHit;
            if (statusDamageHit != null) yield return statusDamageHit;
            if (kill != null) yield return kill;
            if (footstep != null) yield return footstep;
            if (itemPickup != null) yield return itemPickup;
            if (coinPickup != null) yield return coinPickup;
            if (ammoPickup != null) yield return ammoPickup;
        }
    }
}

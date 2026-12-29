using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Combat.Core;
using Combat.Enemies;
using Combat.Weapons;

namespace Combat.Audio.EditorTools
{
    // Who uses which sound and clip in the project. Searches the project once when made, never while drawing.
    internal sealed class SoundUse
    {
        // How many weapons play one clip for one job; no clip = they use the shared sound
        public struct WeaponClip
        {
            public string Job;
            public AudioClip Clip;
            public int Weapons;
        }

        public readonly GameSoundsSO List;
        public readonly List<SoundSO> Sounds;
        public readonly List<string> EmptySlots = new List<string>();
        public readonly List<string> TypesWithoutHit = new List<string>();
        public readonly List<WeaponClip> WeaponClips = new List<WeaponClip>();
        public readonly int Enemies;

        private readonly HashSet<SoundSO> shared = new HashSet<SoundSO>();
        private readonly Dictionary<AudioClip, SortedSet<string>> users = new Dictionary<AudioClip, SortedSet<string>>();

        public SoundUse()
        {
            List = AssetDatabase.LoadAssetAtPath<GameSoundsSO>(SoundSetup.ListPath);
            Sounds = All<SoundSO>().OrderBy(s => s.group).ThenBy(s => s.name, StringComparer.OrdinalIgnoreCase).ToList();
            foreach (var sound in Sounds)
                foreach (var clip in sound.clips) Use(clip, sound.name);

            if (List != null)
            {
                foreach (var sound in List.Shared()) shared.Add(sound);
                foreach (var field in typeof(GameSoundsSO).GetFields())
                    if (field.FieldType == typeof(SoundSO) && field.GetValue(List) as SoundSO == null)
                        EmptySlots.Add(ObjectNames.NicifyVariableName(field.Name));
            }

            foreach (var type in All<DamageTypeSO>())
            {
                if (type.hitSound == null) TypesWithoutHit.Add(type.displayName);
                else Use(type.hitSound, type.displayName + " hit");
            }
            TypesWithoutHit.Sort(StringComparer.OrdinalIgnoreCase);

            var weapons = All<WeaponSO>().ToList();
            CountWeapons("Shot", weapons, w => w.fireClip);
            CountWeapons("Empty click", weapons, w => w.emptyClip);
            CountWeapons("Reload", weapons, w => w.reloadClip);

            Enemies = AssetDatabase.FindAssets("t:" + nameof(EnemyArchetypeSO)).Length;
        }

        // The game only reads sounds that are in the GameSounds list
        public bool IsShared(SoundSO sound) => shared.Contains(sound);

        // What plays the clip, by name; null when nothing does
        public string UsersOf(AudioClip clip)
            => clip != null && users.TryGetValue(clip, out var names) ? string.Join(", ", names) : null;

        // Clips doing more than one job, such as a pickup sound that is also a reload
        public IEnumerable<KeyValuePair<AudioClip, SortedSet<string>>> ClipsWithSeveralUsers()
            => users.Where(u => u.Value.Count > 1).OrderBy(u => u.Key.name, StringComparer.OrdinalIgnoreCase);

        private void CountWeapons(string job, List<WeaponSO> weapons, Func<WeaponSO, AudioClip> clipOf)
        {
            foreach (var same in weapons.GroupBy(clipOf).OrderByDescending(g => g.Count()))
            {
                WeaponClips.Add(new WeaponClip { Job = job, Clip = same.Key, Weapons = same.Count() });
                Use(same.Key, job + " of " + same.Count() + (same.Count() == 1 ? " weapon" : " weapons"));
            }
        }

        private void Use(AudioClip clip, string user)
        {
            if (clip == null) return;
            if (!users.TryGetValue(clip, out var names)) users[clip] = names = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            names.Add(user);
        }

        private static IEnumerable<T> All<T>() where T : UnityEngine.Object
        {
            foreach (var guid in AssetDatabase.FindAssets("t:" + typeof(T).Name))
            {
                var asset = AssetDatabase.LoadAssetAtPath<T>(AssetDatabase.GUIDToAssetPath(guid));
                if (asset != null) yield return asset;
            }
        }
    }
}

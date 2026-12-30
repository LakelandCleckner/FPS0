using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Combat.Weapons;

namespace Combat.Audio.EditorTools
{
    // Links every weapon to the clips in the folder with its name. Part of Set Up Sounds, safe to run again: clips follow the folder, timing is never touched.
    // Files are named after the part and numbered: "Shot 1", "Shot 2", "Magazine Out 1". "Burst Shot 1" and on play in order through a burst.
    internal static class WeaponSoundSetup
    {
        public const string ClipFolder = "Assets/Imports/Kits/FPS0/Audio/FX/Weapons/Sets";
        private const string AssetFolder = "Assets/GameData/Audio/Weapons";
        private const string BurstShot = "Burst Shot";

        public static void Run(List<string> made, List<string> problems)
        {
            if (!AssetDatabase.IsValidFolder(ClipFolder)) { problems.Add("There is no folder " + ClipFolder + ". Is the art repository checked out?"); return; }
            SoundSetup.Ensure(AssetFolder);

            var weapons = AssetDatabase.FindAssets("t:" + nameof(WeaponSO))
                .Select(guid => AssetDatabase.LoadAssetAtPath<WeaponSO>(AssetDatabase.GUIDToAssetPath(guid)))
                .Where(w => w != null).ToList();
            int linked = 0, changed = 0;
            foreach (var folder in AssetDatabase.GetSubFolders(ClipFolder))
            {
                string name = folder.Substring(folder.LastIndexOf('/') + 1);
                var weapon = weapons.Find(w => string.Equals(w.displayName, name, StringComparison.OrdinalIgnoreCase));
                if (weapon == null) { problems.Add("No weapon is named " + name + ", so " + folder + " isn't used."); continue; }

                if (weapon.sounds == null)
                {
                    weapon.sounds = MakeOrLoad(AssetFolder + "/" + name + ".asset");
                    EditorUtility.SetDirty(weapon);
                    linked++;
                }
                if (Fill(weapon.sounds, folder)) changed++;
                Check(weapon, problems);
            }
            if (linked > 0) made.Add("own sounds on " + linked + (linked == 1 ? " weapon" : " weapons"));
            if (changed > 0) made.Add("clips of " + changed + (changed == 1 ? " weapon" : " weapons"));
        }

        // True when any part's clips changed
        private static bool Fill(WeaponSoundsSO set, string folder)
        {
            var clips = Clips(folder);
            bool inOrder = clips.ContainsKey(BurstShot);
            bool changed = set.burstInOrder != inOrder;
            set.burstInOrder = inOrder;
            changed |= Put(ref set.shot, clips, inOrder ? BurstShot : "Shot");
            changed |= Put(ref set.draw, clips, "Draw");
            changed |= Put(ref set.empty, clips, "Empty");
            changed |= Put(ref set.magazineOut, clips, "Magazine Out");
            changed |= Put(ref set.magazineIn, clips, "Magazine In");
            changed |= Put(ref set.ready, clips, "Ready");
            changed |= Put(ref set.open, clips, "Open");
            changed |= Put(ref set.shell, clips, "Shell");
            changed |= Put(ref set.close, clips, "Close");
            if (changed) EditorUtility.SetDirty(set);
            return changed;
        }

        private static bool Put(ref AudioClip[] slot, Dictionary<string, SortedDictionary<int, AudioClip>> clips, string part)
        {
            var found = clips.TryGetValue(part, out var numbered) ? numbered.Values.ToArray() : new AudioClip[0];
            if (slot != null && slot.SequenceEqual(found)) return false;
            slot = found;
            return true;
        }

        private static void Check(WeaponSO weapon, List<string> problems)
        {
            var s = weapon.sounds;
            var missing = new List<string>();
            if (s.shot.Length == 0) missing.Add("shot");
            if (s.draw.Length == 0) missing.Add("draw");
            if (s.empty.Length == 0) missing.Add("empty click");
            bool shells = weapon.archetype != null && weapon.archetype.reloadStyle == ReloadStyle.PerShell;
            if (shells ? !s.HasShellReload : !s.HasMagazineReload) missing.Add(shells ? "one at a time reload" : "magazine reload");
            if (missing.Count > 0) problems.Add(weapon.displayName + " has no " + string.Join(", ", missing) + ".");
        }

        // By part name, then number
        private static Dictionary<string, SortedDictionary<int, AudioClip>> Clips(string folder)
        {
            var parts = new Dictionary<string, SortedDictionary<int, AudioClip>>(StringComparer.OrdinalIgnoreCase);
            foreach (var guid in AssetDatabase.FindAssets("t:AudioClip", new[] { folder }))
            {
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(AssetDatabase.GUIDToAssetPath(guid));
                if (clip == null) continue;
                int space = clip.name.LastIndexOf(' ');
                if (space <= 0 || !int.TryParse(clip.name.Substring(space + 1), out int number)) continue;
                string part = clip.name.Substring(0, space);
                if (!parts.TryGetValue(part, out var numbered)) parts[part] = numbered = new SortedDictionary<int, AudioClip>();
                numbered[number] = clip;
            }
            return parts;
        }

        private static WeaponSoundsSO MakeOrLoad(string path)
        {
            var set = AssetDatabase.LoadAssetAtPath<WeaponSoundsSO>(path);
            if (set != null) return set;
            set = ScriptableObject.CreateInstance<WeaponSoundsSO>();
            AssetDatabase.CreateAsset(set, path);
            return set;
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace Combat.Audio.EditorTools
{
    // Finds the sound files in the private art repository, and copies of the same file under other names.
    internal static class SoundFileList
    {
        private const string Folder = "Assets/Imports/Kits";
        // In the art repository, so it is committed together with the files it lists
        public const string ListPath = Folder + "/FPS0/Audio/SoundFiles.asset";

        // The weapons' clips are mixed from many recordings, so those are listed here instead of file by file
        public const string WeaponSourcesPath = Folder + "/FPS0/Audio/WeaponSoundSources.txt";

        // Freesound downloads are named number__user__title
        private static readonly Regex FreesoundName = new Regex(@"^(\d+)__(.+?)__");

        public static SoundFilesSO Load() => AssetDatabase.LoadAssetAtPath<SoundFilesSO>(ListPath);

        // Lists every file that isn't listed yet. Never changes an entry that is there. Returns how many it listed.
        public static int ListNewFiles(out string problem)
        {
            problem = null;
            var list = Load();
            if (list == null)
            {
                string folder = Path.GetDirectoryName(ListPath).Replace('\\', '/');
                if (!AssetDatabase.IsValidFolder(folder)) { problem = "There is no folder " + folder + ". Is the art repository checked out?"; return 0; }
                list = ScriptableObject.CreateInstance<SoundFilesSO>();
                AssetDatabase.CreateAsset(list, ListPath);
            }

            var known = new HashSet<AudioClip>(list.files.Where(f => f.clip != null).Select(f => f.clip));
            var added = Clips().Where(c => !known.Contains(c)).ToList();
            if (added.Count == 0) return 0;

            var copies = Copies();
            Undo.RecordObject(list, "List sound files");
            foreach (var clip in added)
            {
                var entry = new SoundFilesSO.Entry { clip = clip };
                // A renamed copy is recognized by the name of the file it was copied from
                if (!FillFromName(entry, clip.name) && copies.TryGetValue(clip, out var same))
                    foreach (var copy in same)
                        if (FillFromName(entry, copy.name)) break;
                list.files.Add(entry);
            }
            EditorUtility.SetDirty(list);
            AssetDatabase.SaveAssetIfDirty(list);
            return added.Count;
        }

        // For each file that has exact copies: the other files with the same contents
        public static Dictionary<AudioClip, List<AudioClip>> Copies()
        {
            var copies = new Dictionary<AudioClip, List<AudioClip>>();
            var files = Clips().Select(c => (clip: c, path: AssetDatabase.GetAssetPath(c)));
            // Only files of the same size can be copies, so few are read in full
            foreach (var size in files.GroupBy(f => new FileInfo(f.path).Length).Where(g => g.Count() > 1))
                foreach (var same in size.GroupBy(f => Fingerprint(f.path)).Where(g => g.Count() > 1))
                    foreach (var file in same)
                        copies[file.clip] = same.Where(f => f.clip != file.clip).Select(f => f.clip).ToList();
            return copies;
        }

        // Every credit line, once each, ready for a credits screen
        public static string Credits(SoundFilesSO list)
        {
            var text = new StringBuilder();
            foreach (var line in list.files.Where(f => f.license == SoundLicense.CreditNeeded && !string.IsNullOrWhiteSpace(f.credit))
                         .Select(f => f.credit.Trim()).Distinct().OrderBy(c => c, StringComparer.OrdinalIgnoreCase))
                text.AppendLine(line);
            return text.ToString();
        }

        private static bool FillFromName(SoundFilesSO.Entry entry, string name)
        {
            var match = FreesoundName.Match(name);
            if (!match.Success) return false;
            entry.source = "Freesound, by " + match.Groups[2].Value;
            entry.link = "https://freesound.org/s/" + match.Groups[1].Value + "/";
            return true;
        }

        private static IEnumerable<AudioClip> Clips()
        {
            if (!AssetDatabase.IsValidFolder(Folder)) yield break;
            foreach (var path in AssetDatabase.FindAssets("t:AudioClip", new[] { Folder }).Select(AssetDatabase.GUIDToAssetPath).Distinct().OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
            {
                if (path.StartsWith(WeaponSoundSetup.ClipFolder + "/", StringComparison.OrdinalIgnoreCase)) continue;
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                if (clip != null) yield return clip;
            }
        }

        private static string Fingerprint(string path)
        {
            using var md5 = MD5.Create();
            using var file = File.OpenRead(path);
            return Convert.ToBase64String(md5.ComputeHash(file));
        }
    }
}

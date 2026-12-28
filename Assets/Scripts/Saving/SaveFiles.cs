using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;

namespace Combat.Saving
{
    // Slot files on disk: slot_N.json with a .bak of the previous save. Writes go through a temp file.
    // Every profile is one slot, with no limit on how many. Deleted and damaged saves are moved to their own folders, never erased.
    public static class SaveFiles
    {
        private const string ActiveSlotKey = "FPS0.SaveSlot";
        private const string Prefix = "slot_", Extension = ".json";

        // Newer: a later version of the game made it, so it is left alone. Failed: neither the save nor its backup can be used.
        public enum ReadResult { Loaded, Missing, Failed, Newer }

        // One file, before deciding about the backup. Locked: it is there, but can't be opened right now.
        private enum FileState { Fine, Missing, Damaged, Locked, Newer }

        // The latest background write; everything else that touches the files waits for it first.
        private static Task<bool> writing;
        private static bool oldSavesKept;
        // Name for a profile that has no save yet, until its first save
        private static int newSlot;
        private static string newName;

        public static string Folder => Path.Combine(Application.persistentDataPath, "Saves");
        public static string DeletedFolder => Path.Combine(Folder, "Deleted");
        public static string DamagedFolder => Path.Combine(Folder, "Damaged");
        // The saves as they were before profiles had names, copied once.
        public static string OldSavesFolder => Path.Combine(Application.persistentDataPath, "Saves before profiles");

        public static string PathOf(int slot) => PathIn(Folder, slot);
        public static string BackupOf(int slot) => SafeFile.BackupOf(PathOf(slot));
        public static string PathIn(string folder, int slot) => Path.Combine(folder, Prefix + slot + Extension);

        // The slot the game loads and saves; remembered between sessions.
        public static int ActiveSlot
        {
            get => Mathf.Max(1, PlayerPrefs.GetInt(ActiveSlotKey, 1));
            set { PlayerPrefs.SetInt(ActiveSlotKey, Mathf.Max(1, value)); PlayerPrefs.Save(); }
        }

        // The slot to go on with: the remembered one, else the last one saved. 0 if there are no saves.
        // The editor and a build share the saves but not what they remember.
        public static int LastPlayed()
        {
            WaitForWrite();
            if (PlayerPrefs.HasKey(ActiveSlotKey) && Exists(ActiveSlot)) return ActiveSlot;
            var slots = NewestFirst();
            return slots.Count > 0 ? slots[0] : 0;
        }

        public static bool Exists(int slot) => File.Exists(PathOf(slot)) || File.Exists(BackupOf(slot));

        // ------------------------------------------------------------------ reading

        // The slot's save, or its backup if the save is missing or damaged. Changes nothing on disk.
        public static ReadResult Read(int slot, out SaveData data, out string problem)
        {
            WaitForWrite();
            var result = Read(PathOf(slot), out data, out problem, out bool fromBackup);
            if (fromBackup) Debug.LogWarning($"[Save] Slot {slot}: {problem} Using the backup.");
            return result;
        }

        // Read for a slot that will be saved again. A damaged save is moved out of the way, or the next save would make it the backup.
        public static ReadResult ReadToSave(int slot, out SaveData data, out string problem)
        {
            var result = Read(slot, out data, out problem);
            if (result != ReadResult.Loaded || problem == null || !File.Exists(PathOf(slot))) return result;
            try
            {
                KeepOldSaves();
                string kept = MoveTo(DamagedFolder, slot, PathOf(slot));
                Debug.LogWarning($"[Save] Slot {slot}'s damaged save was moved to {kept}.");
                return result;
            }
            catch (Exception e)
            {
                problem = $"{problem} It couldn't be moved out of the way ({e.Message}), so nothing is saved over it.";
                data = null;
                return ReadResult.Failed;
            }
        }

        // Works on any thread. T is the whole save, or only the parts of it that are wanted.
        // With a backup used, problem says what was wrong with the save.
        internal static ReadResult Read<T>(string path, out T data, out string problem, out bool fromBackup) where T : class, IVersioned
        {
            fromBackup = false;
            string backup = SafeFile.BackupOf(path);
            var main = ReadFile(path, out data, out problem);
            if (main == FileState.Fine) return ReadResult.Loaded;
            if (main == FileState.Newer) return ReadResult.Newer;
            if (main == FileState.Locked) return ReadResult.Failed;

            var second = ReadFile(backup, out data, out string backupProblem);
            if (main == FileState.Missing && second == FileState.Missing) { problem = null; return ReadResult.Missing; }
            if (second == FileState.Fine) { fromBackup = true; return ReadResult.Loaded; }
            problem = $"{problem} Backup: {backupProblem}";
            return second == FileState.Newer ? ReadResult.Newer : ReadResult.Failed;
        }

        private static FileState ReadFile<T>(string path, out T data, out string problem) where T : class, IVersioned
        {
            data = null;
            problem = "The save is missing.";
            if (!File.Exists(path)) return FileState.Missing;
            string text;
            try { text = File.ReadAllText(path); }
            catch (Exception e)
            {
                problem = $"The save can't be opened ({e.Message}).";
                return FileState.Locked;
            }

            T read = null;
            string reason = "it is empty";
            try { read = JsonUtility.FromJson<T>(text); }
            catch (Exception e) { reason = e.Message; }
            if (read == null) { problem = $"The save is damaged ({reason})."; return FileState.Damaged; }
            if (read.Version > SaveData.CurrentVersion)
            {
                problem = $"The save was made by a newer version of the game ({read.Version}; this one reads up to {SaveData.CurrentVersion}).";
                return FileState.Newer;
            }
            data = read;
            problem = null;
            return FileState.Fine;
        }

        // ------------------------------------------------------------------ writing

        // Writes the slot; the previous save becomes the backup. False (and logged) on failure.
        public static bool Write(int slot, SaveData data)
        {
            WaitForWrite();
            KeepOldSaves();
            return WriteTo(slot, PathOf(slot), BackupOf(slot), data);
        }

        // Same as Write, on a worker thread. The data must not change until it finishes.
        public static Task<bool> WriteInBackground(int slot, SaveData data)
        {
            WaitForWrite();
            KeepOldSaves();
            // Paths come from Unity, which only answers on the main thread
            string path = PathOf(slot), backup = BackupOf(slot);
            writing = Task.Run(() => WriteTo(slot, path, backup, data));
            return writing;
        }

        public static void WaitForWrite()
        {
            if (writing == null) return;
            writing.Wait();
            writing = null;
        }

        private static bool WriteTo(int slot, string path, string backup, SaveData data)
        {
            try
            {
                SafeFile.Write(path, backup, JsonUtility.ToJson(data, true));
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError($"[Save] Couldn't write slot {slot}: {e.Message}");
                return false;
            }
        }

        // Copies the Saves folder once, before anything here changes a file in it.
        public static void KeepOldSaves()
        {
            if (oldSavesKept) return;
            oldSavesKept = true;
            string from = Folder, to = OldSavesFolder, temp = to + ".tmp";
            if (Directory.Exists(to) || !Directory.Exists(from)) return;
            try
            {
                // Named only once it is whole, so a copy cut short is made again
                if (Directory.Exists(temp)) Directory.Delete(temp, true);
                Directory.CreateDirectory(temp);
                foreach (string file in Directory.GetFiles(from)) File.Copy(file, Path.Combine(temp, Path.GetFileName(file)));
                Directory.Move(temp, to);
                Debug.Log($"[Save] Copied the saves to {to}.");
            }
            catch (Exception e)
            {
                Debug.LogError($"[Save] Couldn't copy the saves to {to}: {e.Message}");
            }
        }

        // ------------------------------------------------------------------ slots

        // Slot numbers with a save or backup on disk, ascending.
        public static List<int> Slots()
        {
            var slots = new List<int>();
            if (!Directory.Exists(Folder)) return slots;
            foreach (string file in Directory.GetFiles(Folder, Prefix + "*" + Extension + "*"))
            {
                int slot = SlotOf(file);
                if (slot > 0 && !slots.Contains(slot) && Exists(slot)) slots.Add(slot);
            }
            slots.Sort();
            return slots;
        }

        // Every slot on disk, the last one written first.
        public static List<int> NewestFirst()
        {
            var slots = Slots();
            var times = new Dictionary<int, DateTime>();
            foreach (int slot in slots) times[slot] = File.GetLastWriteTimeUtc(File.Exists(PathOf(slot)) ? PathOf(slot) : BackupOf(slot));
            slots.Sort((a, b) => times[b] != times[a] ? times[b].CompareTo(times[a]) : b.CompareTo(a));
            return slots;
        }

        // One past the highest number ever used, as far as the saves and the Deleted folder show.
        public static int NextNumber()
        {
            int highest = 0;
            foreach (string folder in new[] { Folder, DeletedFolder })
            {
                if (!Directory.Exists(folder)) continue;
                foreach (string file in Directory.GetFiles(folder, Prefix + "*")) highest = Mathf.Max(highest, SlotOf(file));
            }
            return highest + 1;
        }

        // The number after slot_, also in names such as "slot_7 (2).json". 0 if there is none.
        private static int SlotOf(string file)
        {
            string name = Path.GetFileName(file);
            int end = Prefix.Length;
            while (end < name.Length && char.IsDigit(name[end])) end++;
            return int.TryParse(name.Substring(Prefix.Length, end - Prefix.Length), out int slot) ? slot : 0;
        }

        // ------------------------------------------------------------------ profiles

        // Makes the slot active with a name for its first save. Writing an empty save here would skip the starting kit.
        public static void StartNew(int slot, string name)
        {
            ActiveSlot = slot;
            newSlot = slot;
            newName = name;
        }

        // The name given to a new profile; empty if it has none.
        public static string TakeNewName(int slot)
        {
            string name = slot == newSlot ? newName : null;
            newSlot = 0;
            newName = null;
            return name ?? "";
        }

        // Leaves the time it was last played as it was.
        public static bool Rename(int slot, string name)
        {
            KeepOldSaves();
            if (!CanChange(slot, out var data)) return false;
            data.name = name;
            data.slot = slot.ToString();
            return Write(slot, data);
        }

        // Saves a slot under another number, with its own name. The slot it replaces, if any, goes to the Deleted folder.
        public static bool Copy(int from, int to, string name)
        {
            if (from == to || !CanRead(from, out var data) || !Delete(to)) return false;
            data.name = name;
            data.slot = to.ToString();
            return Write(to, data);
        }

        private static bool CanRead(int slot, out SaveData data)
            => Usable(slot, Read(slot, out data, out string problem), problem);

        private static bool CanChange(int slot, out SaveData data)
            => Usable(slot, ReadToSave(slot, out data, out string problem), problem);

        private static bool Usable(int slot, ReadResult result, string problem)
        {
            if (result == ReadResult.Loaded) return true;
            Debug.LogError($"[Save] Slot {slot} can't be changed: {problem ?? "there is no save."}");
            return false;
        }

        // Moves the slot's save to the Deleted folder, or its backup if that is all there is. False (and logged) on failure.
        public static bool Delete(int slot)
        {
            WaitForWrite();
            KeepOldSaves();
            try
            {
                string path = PathOf(slot), backup = BackupOf(slot);
                if (!Exists(slot)) return true;
                var state = ReadFile(path, out SaveData _, out string problem);
                if (state == FileState.Locked) throw new IOException(problem);
                // Without a good save, the backup may be the only good copy, so it gets the name to put back
                if (state != FileState.Fine && File.Exists(backup)) MoveTo(DeletedFolder, slot, backup);
                if (File.Exists(path)) MoveTo(DeletedFolder, slot, path);
                Erase(slot);
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError($"[Save] Couldn't delete slot {slot}: {e.Message}");
                return false;
            }
        }

        // Removes the slot's files for good. For saves made by tools.
        public static void Erase(int slot)
        {
            WaitForWrite();
            foreach (string file in new[] { PathOf(slot), BackupOf(slot), SafeFile.TempOf(PathOf(slot)) })
                if (File.Exists(file)) File.Delete(file);
        }

        // Moved files keep the slot's name, so putting one back in the Saves folder is enough to bring it back.
        private static string MoveTo(string folder, int slot, string file)
        {
            Directory.CreateDirectory(folder);
            string to = PathIn(folder, slot);
            for (int n = 2; File.Exists(to); n++) to = Path.Combine(folder, $"{Prefix}{slot} ({n}){Extension}");
            File.Move(file, to);
            return to;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetState()
        {
            oldSavesKept = false;
            newSlot = 0;
            newName = null;
        }
    }
}

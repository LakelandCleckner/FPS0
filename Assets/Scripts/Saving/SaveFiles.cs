using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;

namespace Combat.Saving
{
    // Slot files on disk: slot_N.json with a .bak of the previous save. Writes go through a temp file.
    public static class SaveFiles
    {
        private const string ActiveSlotKey = "FPS0.SaveSlot";

        public enum ReadResult { Loaded, Missing, Failed }

        // The latest background write; everything else that touches the files waits for it first.
        private static Task<bool> writing;

        public static string Folder => Path.Combine(Application.persistentDataPath, "Saves");
        public static string PathOf(int slot) => Path.Combine(Folder, $"slot_{slot}.json");
        public static string BackupOf(int slot) => SafeFile.BackupOf(PathOf(slot));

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
            int last = 0;
            var lastTime = DateTime.MinValue;
            foreach (int slot in Slots())
            {
                if (!Exists(slot)) continue;
                string path = File.Exists(PathOf(slot)) ? PathOf(slot) : BackupOf(slot);
                var time = File.GetLastWriteTimeUtc(path);
                if (last > 0 && time <= lastTime) continue;
                last = slot;
                lastTime = time;
            }
            return last;
        }

        public static bool Exists(int slot) => File.Exists(PathOf(slot)) || File.Exists(BackupOf(slot));

        // The slot's save, or its backup if the save is missing or unreadable.
        public static ReadResult Read(int slot, out SaveData data, out string problem)
        {
            data = null;
            problem = null;
            WaitForWrite();
            if (!Exists(slot)) return ReadResult.Missing;

            if (TryParse(PathOf(slot), out data, out problem)) return ReadResult.Loaded;
            string mainProblem = problem;
            if (TryParse(BackupOf(slot), out data, out problem))
            {
                Debug.LogWarning($"[Save] Slot {slot} save unreadable ({mainProblem}); loaded the backup.");
                return ReadResult.Loaded;
            }
            problem = $"save: {mainProblem}; backup: {problem}";
            return ReadResult.Failed;
        }

        private static bool TryParse(string path, out SaveData data, out string problem)
        {
            data = null;
            problem = null;
            try
            {
                if (!File.Exists(path)) { problem = "missing"; return false; }
                data = JsonUtility.FromJson<SaveData>(File.ReadAllText(path));
                if (data == null) { problem = "empty"; return false; }
                if (data.version > SaveData.CurrentVersion) { problem = $"made by a newer version ({data.version})"; data = null; return false; }
                return true;
            }
            catch (Exception e)
            {
                problem = e.Message;
                data = null;
                return false;
            }
        }

        // Writes the slot; the previous save becomes the backup. False (and logged) on failure.
        public static bool Write(int slot, SaveData data)
        {
            WaitForWrite();
            return WriteTo(slot, PathOf(slot), BackupOf(slot), data);
        }

        // Same as Write, on a worker thread. The data must not change until it finishes.
        public static Task<bool> WriteInBackground(int slot, SaveData data)
        {
            WaitForWrite();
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

        // Slot numbers with a save or backup on disk, ascending.
        public static List<int> Slots()
        {
            var slots = new List<int>();
            if (!Directory.Exists(Folder)) return slots;
            foreach (var f in Directory.GetFiles(Folder, "slot_*.json*"))
            {
                string name = Path.GetFileName(f);
                int end = name.IndexOf(".json", StringComparison.Ordinal);
                if (end > 5 && int.TryParse(name.Substring(5, end - 5), out int n) && n >= 1 && !slots.Contains(n)) slots.Add(n);
            }
            slots.Sort();
            return slots;
        }

        public static int NextFree()
        {
            int n = 1;
            while (Exists(n)) n++;
            return n;
        }

        // Copies a slot's save and backup over another slot.
        public static bool Copy(int from, int to)
        {
            WaitForWrite();
            if (from == to || !Exists(from)) return false;
            try
            {
                Directory.CreateDirectory(Folder);
                Delete(to);
                if (File.Exists(PathOf(from))) File.Copy(PathOf(from), PathOf(to));
                if (File.Exists(BackupOf(from))) File.Copy(BackupOf(from), BackupOf(to));
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError($"[Save] Couldn't copy slot {from} to {to}: {e.Message}");
                return false;
            }
        }

        // Removes the slot's save and backup.
        public static void Delete(int slot)
        {
            WaitForWrite();
            foreach (var p in new[] { PathOf(slot), BackupOf(slot), SafeFile.TempOf(PathOf(slot)) })
                if (File.Exists(p)) File.Delete(p);
        }
    }
}

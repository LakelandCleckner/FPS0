using System;
using System.Collections.Generic;
using System.IO;
using Combat.Saving;
using UnityEngine;

// settings.json, shared by every save profile. Holds only the settings that differ from their default.
public static class SettingsFile
{
    private const int CurrentVersion = 1;

    [Serializable]
    public struct Entry
    {
        public string id;
        public string value;
    }

    [Serializable]
    private class Contents
    {
        public int version;
        public List<Entry> settings = new List<Entry>();
    }

    // Beside the Saves folder, not in it, so copying or deleting a profile never touches it.
    public static string FilePath => Path.Combine(Application.persistentDataPath, "settings.json");
    public static string BackupPath => SafeFile.BackupOf(FilePath);

    // The saved entries, from the backup if the file is damaged. Empty if there are none or neither can be read.
    public static List<Entry> Read(out string problem)
    {
        problem = null;
        try
        {
            string path = FilePath, backup = BackupPath;
            if (!File.Exists(path) && !File.Exists(backup)) return new List<Entry>();
            if (TryRead(path, out var entries, out string fileProblem)) return entries;
            if (TryRead(backup, out entries, out string backupProblem))
            {
                problem = $"The settings file couldn't be read ({fileProblem}), so the backup was used.";
                // Put back now, or the next save would keep the damaged file as the backup
                File.Copy(backup, path, true);
                return entries;
            }
            problem = $"The settings file couldn't be read ({fileProblem}) and neither could its backup ({backupProblem}), so every setting is at its default.";
        }
        catch (Exception e)
        {
            problem = $"The settings file couldn't be read or repaired ({e.Message}).";
        }
        return new List<Entry>();
    }

    public static bool Write(List<Entry> entries)
    {
        try
        {
            string path = FilePath;
            SafeFile.Write(path, SafeFile.BackupOf(path), JsonUtility.ToJson(new Contents { version = CurrentVersion, settings = entries }, true));
            return true;
        }
        catch (Exception e)
        {
            Debug.LogError($"[Settings] Couldn't write the settings file: {e.Message}");
            return false;
        }
    }

    private static bool TryRead(string path, out List<Entry> entries, out string problem)
    {
        entries = null;
        problem = null;
        try
        {
            if (!File.Exists(path)) { problem = "missing"; return false; }
            var contents = JsonUtility.FromJson<Contents>(File.ReadAllText(path));
            if (contents == null || contents.version < 1) { problem = "empty"; return false; }
            entries = contents.settings;
            return true;
        }
        catch (Exception e)
        {
            problem = e.Message;
            return false;
        }
    }
}

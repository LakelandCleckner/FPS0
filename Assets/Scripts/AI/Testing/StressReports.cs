#if UNITY_EDITOR || STATUS_DEBUG
using System;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Combat.Testing
{
    // Where stress test reports go and how they are written: plain ASCII text, never inside the project.
    public static class StressReports
    {
        public const string PrefKey = "FPS0.StressReportsFolder";

        public static string LastSaved { get; private set; } = "";

        // The folder holding Assets
        public static string ProjectRoot => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));

        // Beside the project folder, outside the repo
        public static string DefaultFolder => Path.GetFullPath(Path.Combine(ProjectRoot, "..", "StressReports"));

        public static bool InsideProject(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            string full = Path.GetFullPath(path).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
            string root = ProjectRoot.TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
            return full.StartsWith(root, StringComparison.OrdinalIgnoreCase);
        }

#if UNITY_EDITOR
        // The chosen folder, else the default; a folder inside the project is never used
        public static string Folder
        {
            get
            {
                string p = UnityEditor.EditorPrefs.GetString(PrefKey, "");
                return string.IsNullOrEmpty(p) || InsideProject(p) ? DefaultFolder : p;
            }
        }

        // Empty resets to the default; false when the path is inside the project
        public static bool SetFolder(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) { UnityEditor.EditorPrefs.DeleteKey(PrefKey); return true; }
            if (InsideProject(path)) return false;
            UnityEditor.EditorPrefs.SetString(PrefKey, Path.GetFullPath(path));
            return true;
        }
#else
        private static bool loggedFolder;

        // Development builds write beside the player's save data
        public static string Folder
        {
            get
            {
                string p = Path.Combine(Application.persistentDataPath, "StressReports");
                if (!loggedFolder) { loggedFolder = true; Debug.Log("[StressReports] Saving to " + p); }
                return p;
            }
        }
#endif

        // Editor-only facts the runtime can't read (Game view VSync), added to every header
        public static string EditorNote { get; set; } = "";

        private const string StressTitle = "FPS0 enemy stress report";

        // Writes header, run lines and body to a new file; returns its full path, or null on failure
        public static string Save(string fileStem, string runLines, string body, string folder = null, string title = StressTitle)
        {
            try
            {
                string dir = string.IsNullOrEmpty(folder) ? Folder : folder;
                Directory.CreateDirectory(dir);
                string path = Path.Combine(dir, fileStem + ".txt");
                for (int i = 2; File.Exists(path); i++) path = Path.Combine(dir, fileStem + "_" + i + ".txt");
                File.WriteAllText(path, Ascii(MachineHeader(title) + runLines + Environment.NewLine + body), Encoding.ASCII);
                LastSaved = path;
                return path;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[StressReports] Save failed: " + e.Message);
                return null;
            }
        }

        // A new folder for one suite's reports
        public static string NewSuiteFolder() => Path.Combine(Folder, $"suite_{DateTime.Now:yyyy-MM-dd_HHmmss}");

        // Plain text file in a folder; returns its path, or null on failure
        public static string WriteText(string folder, string fileName, string text)
        {
            try
            {
                Directory.CreateDirectory(folder);
                string path = Path.Combine(folder, fileName);
                File.WriteAllText(path, Ascii(text), Encoding.ASCII);
                LastSaved = path;
                return path;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[StressReports] Write failed: " + e.Message);
                return null;
            }
        }

        // Letters, digits and dashes only, for file names
        public static string Token(string s)
        {
            if (string.IsNullOrEmpty(s)) return "none";
            var sb = new StringBuilder(s.Length);
            foreach (char c in s) sb.Append(c < 128 && char.IsLetterOrDigit(c) ? c : '-');
            return sb.ToString().Trim('-');
        }

        // Machine, settings and scene the run was made on
        public static string MachineHeader(string title = StressTitle)
        {
            var sb = new StringBuilder();
            sb.AppendLine(title);
            sb.AppendLine($"Saved: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            sb.AppendLine($"Unity: {Application.unityVersion}, {(Application.isEditor ? "editor play mode" : Debug.isDebugBuild ? "development build" : "release build")}");
            sb.AppendLine($"CPU: {SystemInfo.processorType}, {SystemInfo.processorCount} threads, {SystemInfo.systemMemorySize} MB RAM");
            sb.AppendLine($"GPU: {SystemInfo.graphicsDeviceName}, {SystemInfo.graphicsMemorySize} MB, {SystemInfo.graphicsDeviceType}");
            int q = QualitySettings.GetQualityLevel();
            string quality = q >= 0 && q < QualitySettings.names.Length ? QualitySettings.names[q] : q.ToString();
            sb.AppendLine($"Screen: {Screen.width}x{Screen.height}, quality {quality}, vSyncCount {QualitySettings.vSyncCount}, targetFrameRate {Application.targetFrameRate}");
            if (EditorNote.Length > 0) sb.AppendLine(EditorNote);
            sb.AppendLine($"Scene: {SceneManager.GetActiveScene().name}");
            string branch = Branch();
            if (branch != null) sb.AppendLine($"Branch: {branch}");
            return sb.ToString();
        }

        // Current git branch from .git/HEAD; null when it can't be read cheaply
        private static string Branch()
        {
#if UNITY_EDITOR
            try
            {
                string head = Path.Combine(ProjectRoot, ".git", "HEAD");
                if (!File.Exists(head)) return null;
                string line = File.ReadAllText(head).Trim();
                const string refs = "ref: refs/heads/";
                return line.StartsWith(refs) ? line.Substring(refs.Length) : null;
            }
            catch (Exception) { return null; }
#else
            return null;
#endif
        }

        private static string Ascii(string s)
        {
            var sb = new StringBuilder(s.Length);
            foreach (char c in s) sb.Append(c < 128 ? c : '?');
            return sb.ToString();
        }
    }
}
#endif

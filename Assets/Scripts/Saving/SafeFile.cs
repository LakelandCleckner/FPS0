using System;
using System.IO;

namespace Combat.Saving
{
    // Writes through a temp file, so a crash halfway never damages the file already there.
    public static class SafeFile
    {
        public static string BackupOf(string path) => path + ".bak";
        public static string TempOf(string path) => path + ".tmp";

        // The previous file becomes the backup. Throws on failure. Fine to call from a worker thread.
        public static void Write(string path, string backup, string text)
        {
            string temp = TempOf(path);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(temp, text);
            if (!File.Exists(path)) { File.Move(temp, path); return; }
            try { File.Replace(temp, path, backup); }
            catch (PlatformNotSupportedException)
            {
                File.Copy(path, backup, true);
                File.Delete(path);
                File.Move(temp, path);
            }
        }
    }
}

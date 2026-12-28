using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace Combat.Saving
{
    // What the menus show of one profile.
    public sealed class ProfileFacts
    {
        public int Slot;
        // Empty for a save made before profiles had names
        public string SavedName = "";
        public int Level;
        public int HighestCleared;
        public double PlaySeconds;
        // Local time, from the file itself if the save doesn't say
        public DateTime LastPlayed;
        // Loaded, or why it can't be played
        public SaveFiles.ReadResult State;

        public bool Playable => State == SaveFiles.ReadResult.Loaded;
        public string Name => SavedName.Length > 0 ? SavedName : NameOf(Slot);
        public string Progress => State == SaveFiles.ReadResult.Newer ? "Made by a newer version of the game"
                                : !Playable ? "This save can't be read"
                                : $"Level {Level}, " + (HighestCleared > 0 ? $"tier {HighestCleared} cleared" : "no tier cleared");

        // A profile without a name of its own goes by its number.
        public static string NameOf(int slot) => "Profile " + slot;
    }

    // Reads the facts of every save on a worker thread, the last written first, and hands them over as they come in.
    public sealed class ProfileList
    {
        // Only the values the menus show, so the items in a save are never built.
        [Serializable]
        private class Parts : IVersioned
        {
            public int version = SaveData.CurrentVersion;
            public string name = "";
            public string savedAt = "";
            public double playSeconds;
            public PlayerData player = new PlayerData();
            public RunData runs = new RunData();
            public int Version => version;
        }

        private readonly List<ProfileFacts> all = new List<ProfileFacts>();
        private readonly ConcurrentQueue<ProfileFacts> arrived = new ConcurrentQueue<ProfileFacts>();
        private readonly CancellationTokenSource stop = new CancellationTokenSource();
        // Changed while the reading went on, so what arrives for them is old
        private readonly HashSet<int> changed = new HashSet<int>();
        private Task reading;

        // Last played first.
        public IReadOnlyList<ProfileFacts> All => all;
        public bool Reading => reading != null;

        public static ProfileFacts Read(int slot)
        {
            SaveFiles.WaitForWrite();
            return Read(slot, SaveFiles.PathOf(slot));
        }

        public void Begin()
        {
            SaveFiles.WaitForWrite();
            // Paths come from Unity, which only answers on the main thread
            string folder = SaveFiles.Folder;
            var slots = SaveFiles.NewestFirst();
            var token = stop.Token;
            reading = Task.Run(() =>
            {
                foreach (int slot in slots)
                {
                    if (token.IsCancellationRequested) return;
                    arrived.Enqueue(Read(slot, SaveFiles.PathIn(folder, slot)));
                }
            });
        }

        // Takes in what was read since the last call. True if anything changed.
        public bool Update()
        {
            if (reading == null) return false;
            // Asked first, so nothing that arrives in between is left behind
            bool done = reading.IsCompleted;
            while (arrived.TryDequeue(out var facts)) if (!changed.Contains(facts.Slot)) all.Add(facts);
            all.Sort(LastPlayedFirst);
            if (done) reading = null;
            return true;
        }

        public void Stop()
        {
            stop.Cancel();
            reading = null;
        }

        // Reads one slot again after a change; it leaves the list if it is gone.
        public void Refresh(int slot)
        {
            changed.Add(slot);
            all.RemoveAll(p => p.Slot == slot);
            if (!SaveFiles.Exists(slot)) return;
            all.Add(Read(slot));
            all.Sort(LastPlayedFirst);
        }

        // A name for the next new profile that nobody uses yet.
        public string FreeName(int slot)
        {
            while (all.Exists(p => string.Equals(p.Name, ProfileFacts.NameOf(slot), StringComparison.OrdinalIgnoreCase))) slot++;
            return ProfileFacts.NameOf(slot);
        }

        private static ProfileFacts Read(int slot, string path)
        {
            string file = File.Exists(path) ? path : SafeFile.BackupOf(path);
            var facts = new ProfileFacts { Slot = slot, LastPlayed = File.GetLastWriteTime(file) };
            facts.State = SaveFiles.Read(path, out Parts parts, out _, out _);
            if (!facts.Playable) return facts;
            facts.SavedName = parts.name ?? "";
            facts.Level = parts.player.level;
            facts.HighestCleared = parts.runs.highestCleared;
            facts.PlaySeconds = parts.playSeconds;
            if (DateTime.TryParse(parts.savedAt, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var time)) facts.LastPlayed = time.ToLocalTime();
            return facts;
        }

        private static int LastPlayedFirst(ProfileFacts a, ProfileFacts b)
            => a.LastPlayed != b.LastPlayed ? b.LastPlayed.CompareTo(a.LastPlayed) : b.Slot.CompareTo(a.Slot);
    }
}

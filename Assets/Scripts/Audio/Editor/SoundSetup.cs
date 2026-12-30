using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;

namespace Combat.Audio.EditorTools
{
    // Makes the shared sound assets and the GameSounds list from the clips the game already uses. Only fills in what is missing. Safe to run again.
    public static class SoundSetup
    {
        private const string SoundFolder = "Assets/GameData/Audio/Sounds";
        private const string ListFolder = "Assets/Resources/Audio";
        internal const string ListPath = "Assets/Resources/" + GameSoundsSO.ResourcePath + ".asset";
        private const string MixerPath = ListFolder + "/GameMixer.mixer";
        private const string Clips = "Assets/Imports/Kits/FPS0/Audio/FX/";
        private const string Shot = Clips + "Weapons/Handgun/Gunfire.wav";
        private const string Empty = Clips + "Weapons/Handgun/GunEmpty.wav";
        private const string Pickup = Clips + "Weapons/Handgun/AmmoCollect.wav";
        private const string DefaultHit = Clips + "Hits/Ballistic Hit.wav";
        private const string PrecisionHit = Clips + "Hits/Precision Hit.wav";
        private const string Kill = Clips + "Hits/Kill.wav";
        private const string Step = Clips + "Footsteps/Footstep0";
        private const string Tag = "[SoundSetup] ";

        // Most at once for each group, in SoundGroup order. With the fading sources they stay under the 64 Unity mixes at once.
        private static readonly int[] limits = { 4, 4, 8, 8, 12, 5, 4, 4, 3, 4 };

        private static readonly List<string> made = new List<string>();
        private static readonly List<string> problems = new List<string>();

        [MenuItem("FPS0/Audio/Set Up Sounds", priority = 540)]
        public static void Run()
        {
            made.Clear();
            problems.Clear();
            Ensure(SoundFolder);
            Ensure(ListFolder);

            var list = AssetDatabase.LoadAssetAtPath<GameSoundsSO>(ListPath);
            if (list == null)
            {
                list = ScriptableObject.CreateInstance<GameSoundsSO>();
                AssetDatabase.CreateAsset(list, ListPath);
                made.Add("GameSounds list");
            }

            Fill(ref list.weaponShot, "Weapon Shot", SoundGroup.YourWeapons, 60, 5, 0.5f, Vector2.one, false, Shot);
            Fill(ref list.emptyClick, "Empty Click", SoundGroup.YourWeapons, 40, 2, 1f, Vector2.one, false, Empty);
            Fill(ref list.reload, "Reload", SoundGroup.YourWeapons, 70, 3, 1f, Vector2.one, false, Pickup);
            Fill(ref list.weaponDraw, "Weapon Draw", SoundGroup.YourWeapons, 50, 1, 1f, Vector2.one, false);
            Fill(ref list.hit, "Hit", SoundGroup.HitsAndKills, 40, 3, 1f, Vector2.one, false, DefaultHit);
            Fill(ref list.precisionHit, "Precision Hit", SoundGroup.HitsAndKills, 60, 3, 1f, Vector2.one, false, PrecisionHit);
            Fill(ref list.statusDamageHit, "Status Damage Hit", SoundGroup.HitsAndKills, 10, 2, 0.25f, Vector2.one, false, DefaultHit);
            Fill(ref list.kill, "Kill", SoundGroup.HitsAndKills, 100, 3, 1f, Vector2.one, false, Kill);
            Fill(ref list.footstep, "Footstep", SoundGroup.YourCharacter, 30, 3, 1f, new Vector2(0.95f, 1.05f), true, Step + "1.wav", Step + "2.wav", Step + "3.wav", Step + "4.wav");
            Fill(ref list.itemPickup, "Item Pickup", SoundGroup.PickupsAndWorld, 60, 2, 1f, Vector2.one, false, Pickup);
            Fill(ref list.coinPickup, "Coin Pickup", SoundGroup.PickupsAndWorld, 30, 2, 1f, Vector2.one, false, Pickup);
            Fill(ref list.ammoPickup, "Ammo Pickup", SoundGroup.PickupsAndWorld, 40, 2, 1f, Vector2.one, false, Pickup);

            WeaponSoundSetup.Run(made, problems);
            ConnectMixer(list);
            EditorUtility.SetDirty(list);
            AssetDatabase.SaveAssets();
            Selection.activeObject = list;

            string text = Tag + (made.Count == 0 ? "Nothing was missing." : "Made: " + string.Join(", ", made) + ".");
            if (problems.Count == 0) Debug.Log(text, list);
            else Debug.LogError(text + "\nProblems:\n" + string.Join("\n", problems), list);
        }

        // Only makes the sound when there is none, so tuned values are never touched
        private static void Fill(ref SoundSO slot, string name, SoundGroup group, int importance, int mostAtOnce, float volume, Vector2 pitch, bool inWorld, params string[] clipPaths)
        {
            if (slot != null) return;
            string path = SoundFolder + "/" + name + ".asset";
            slot = AssetDatabase.LoadAssetAtPath<SoundSO>(path);
            if (slot != null) return;

            var clips = new List<AudioClip>();
            foreach (var p in clipPaths)
            {
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(p);
                if (clip != null) clips.Add(clip);
                else problems.Add("No clip at " + p + " for " + name + ".");
            }

            var sound = ScriptableObject.CreateInstance<SoundSO>();
            sound.clips = clips.ToArray();
            sound.group = group;
            sound.importance = importance;
            sound.mostAtOnce = mostAtOnce;
            sound.volume = new Vector2(volume, volume);
            sound.pitch = pitch;
            sound.inWorld = inWorld;
            AssetDatabase.CreateAsset(sound, path);
            made.Add(name);
            slot = sound;
        }

        // Points each group at the mixer group of the same name and checks its volume can be set
        private static void ConnectMixer(GameSoundsSO list)
        {
            if (list.mixer == null) list.mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerPath);
            if (list.mixer == null) problems.Add("No mixer at " + MixerPath + ", so volumes can't be changed.");

            var outputs = list.mixer != null ? list.mixer.FindMatchingGroups(string.Empty) : new AudioMixerGroup[0];
            var exposed = Exposed(list.mixer);
            if (list.mixer != null && !exposed.Contains(SoundMixer.OverallParameter)) problems.Add("The mixer has no exposed volume named " + SoundMixer.OverallParameter + ".");

            for (int i = 0; i < SoundGroups.Count; i++)
            {
                var id = (SoundGroup)i;
                var entry = list.groups.Find(g => g != null && g.group == id);
                if (entry == null) list.groups.Add(entry = new GameSoundsSO.GroupEntry { group = id, mostAtOnce = limits[i] });
                if (list.mixer == null) continue;
                if (entry.output == null) entry.output = System.Array.Find(outputs, o => o.name == SoundGroups.Label(id));
                if (entry.output == null) problems.Add("The mixer has no group named " + SoundGroups.Label(id) + ".");
                if (!exposed.Contains(SoundMixer.Parameter(id))) problems.Add("The mixer has no exposed volume named " + SoundMixer.Parameter(id) + ".");
            }
        }

        private static HashSet<string> Exposed(AudioMixer mixer)
        {
            var names = new HashSet<string>();
            if (mixer == null) return names;
            var all = new SerializedObject(mixer).FindProperty("m_ExposedParameters");
            for (int i = 0; all != null && i < all.arraySize; i++)
                names.Add(all.GetArrayElementAtIndex(i).FindPropertyRelative("name").stringValue);
            return names;
        }

        internal static void Ensure(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder)) return;
            int slash = folder.LastIndexOf('/');
            Ensure(folder.Substring(0, slash));
            AssetDatabase.CreateFolder(folder.Substring(0, slash), folder.Substring(slash + 1));
        }
    }
}

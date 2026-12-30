using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using static Combat.Progression.EditorTools.LabGui;

namespace Combat.Audio.EditorTools
{
    // Every sound in the game: hear and tune it, see what plays and what was skipped, what has no sound yet, and where each file came from.
    public class SoundLibraryWindow : EditorWindow
    {
        private const float NumberWidth = 62f;
        private const float FarthestPreview = 150f;

        private readonly SoundPreview preview = new SoundPreview();
        private readonly List<PlayingSound> playing = new List<PlayingSound>();
        private readonly bool[] groupClosed = new bool[SoundGroups.Count];

        private Vector2 scroll;
        private bool soundsOpen = true, playingOpen = true, missingOpen, filesOpen;
        private string search = "", fileSearch = "";
        private bool onlyProblems = true;
        private float distance = 5f;

        // Found once and kept until the project changes
        private SoundUse use;
        private Dictionary<AudioClip, List<AudioClip>> copies;
        private SoundFilesSO files;
        private SoundFilesSO.Entry editedFile;

        private SoundSO selected;
        private Editor inspector;
        private string message;

        [MenuItem("FPS0/Audio/Sound Library", priority = 541)]
        private static void Open() => GetWindow<SoundLibraryWindow>("Sound Library");

        private void OnEnable() => EditorApplication.playModeStateChanged += OnPlayModeChanged;

        private void OnDisable()
        {
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            preview.Clear();
            if (inspector != null) DestroyImmediate(inspector);
        }

        private void OnPlayModeChanged(PlayModeStateChange change)
        {
            preview.Clear();
            message = null;
        }

        // Clips set on a weapon or damage type since last time show up when the window is clicked
        private void OnFocus() => use = null;

        private void OnProjectChange()
        {
            use = null;
            copies = null;
            files = null;
            Repaint();
        }

        private void Update() => preview.Tick();
        private void OnInspectorUpdate() { if (Application.isPlaying) Repaint(); }

        private void OnGUI()
        {
            if (use == null) use = new SoundUse();
            if (use.List == null) EditorGUILayout.HelpBox("There is no GameSounds list, so the game is silent. Run FPS0 > Audio > Set Up Sounds.", MessageType.Warning);
            if (EditorUtility.audioMasterMute) EditorGUILayout.HelpBox("Mute Audio is on in the Game view's toolbar, so nothing can be heard.", MessageType.Warning);

            scroll = EditorGUILayout.BeginScrollView(scroll);
            if (Section(ref soundsOpen, "Sounds")) SoundsSection();
            if (Section(ref playingOpen, "Playing now")) PlayingSection();
            if (Section(ref missingOpen, "Still without a sound of their own")) MissingSection();
            if (Section(ref filesOpen, "Files and licenses")) FilesSection();
            EditorGUILayout.EndScrollView();
        }

        private static bool Section(ref bool open, string title)
        {
            EditorGUILayout.Space();
            open = EditorGUILayout.Foldout(open, title, true, EditorStyles.foldoutHeader);
            return open;
        }

        // ------------------------------------------------------------------ sounds

        private void SoundsSection()
        {
            search = EditorGUILayout.TextField("Search", search);
            using (new EditorGUILayout.HorizontalScope())
            {
                distance = EditorGUILayout.Slider(new GUIContent("Preview distance (meters)", "How far away a sound is played from. Sounds that aren't placed in the world ignore it."), distance, 0f, FarthestPreview);
                if (GUILayout.Button("Stop", GUILayout.Width(50))) preview.Stop();
            }
            EditorGUILayout.HelpBox(message ?? (Application.isPlaying
                ? "Playing: previews go through the game's own player, with its limits and volumes."
                : "Not playing: previews ignore the limits and the volume sliders."), message != null ? MessageType.Warning : MessageType.None);

            bool any = false;
            foreach (var group in use.Sounds.Where(Matches).GroupBy(s => s.group))
            {
                any = true;
                int id = (int)group.Key;
                groupClosed[id] = !EditorGUILayout.Foldout(!groupClosed[id], $"{SoundGroups.Label(group.Key)} ({group.Count()})", true);
                if (groupClosed[id]) continue;
                foreach (var sound in group) SoundRow(sound);
            }
            if (!any) EditorGUILayout.HelpBox(use.Sounds.Count == 0 ? "There are no sounds yet. Run FPS0 > Audio > Set Up Sounds." : "No sound matches.", MessageType.None);
        }

        // A sound can be deleted before the list is found again
        private bool Matches(SoundSO sound) => sound != null && (Has(sound.name, search) || Has(SoundGroups.Label(sound.group), search));

        private static bool Has(string text, string part) => string.IsNullOrWhiteSpace(part) || text.IndexOf(part.Trim(), StringComparison.OrdinalIgnoreCase) >= 0;

        private void SoundRow(SoundSO sound)
        {
            int clips = sound.clips.Count(c => c != null);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Space(14f);
                using (new EditorGUI.DisabledScope(clips == 0))
                    if (GUILayout.Button("Play", GUILayout.Width(42))) message = Named(sound, preview.Play(sound, distance));
                using (new EditorGUI.DisabledScope(clips == 0 || !Application.isPlaying))
                    if (GUILayout.Button(new GUIContent("Crowd", $"{SoundPreview.CrowdSize} at once, all around you, near the preview distance. Shows what the limits do, so it needs play mode."), GUILayout.Width(54)))
                    {
                        message = null;
                        preview.Crowd(sound, distance);
                    }

                bool open = selected == sound;
                if (GUILayout.Button(sound.name, open ? EditorStyles.boldLabel : EditorStyles.label, GUILayout.MinWidth(110))) Select(open ? null : sound);
                GUILayout.FlexibleSpace();

                if (sound.clips.Length == 0 && use.OnlyWeaponClips(sound)) GUILayout.Label("Weapons' clips", GUILayout.Width(105));
                else if (clips < sound.clips.Length || clips == 0) ColoredLabel(clips == 0 ? "No clip" : "A clip is missing", Bad, EditorStyles.label, 105);
                else if (!use.IsShared(sound)) ColoredLabel("Nothing plays it", Warn, EditorStyles.label, 105);
                else GUILayout.Label(clips == 1 ? "1 clip" : clips + " clips", GUILayout.Width(105));
                GUILayout.Label(new GUIContent("Importance " + sound.importance, "When its group is full, a sound with a higher number replaces one with a lower number."), GUILayout.Width(95));
                GUILayout.Label(new GUIContent(sound.inWorld ? $"{SoundPreview.Loudness(sound, distance) * 100f:0}% loud" : "Everywhere",
                    sound.inWorld ? "How much of its volume is left at the preview distance." : "The same volume at any distance."), GUILayout.Width(78));
            }
            if (selected == sound) Details();
        }

        private static string Named(SoundSO sound, string problem) => problem == null ? null : sound.name + ": " + problem;

        private void Select(SoundSO sound)
        {
            selected = sound;
            GUI.FocusControl(null);
            // The rows below change, so this drawing pass can't go on
            GUIUtility.ExitGUI();
        }

        // The sound's own fields. The game reads them at every play, so changes are heard at once and are kept after play mode.
        private void Details()
        {
            Editor.CreateCachedEditor(selected, null, ref inspector);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Space(28f);
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    inspector.OnInspectorGUI();
                    if (GUILayout.Button("Show in the Project window", GUILayout.Width(190))) EditorGUIUtility.PingObject(selected);
                }
            }
        }

        // ------------------------------------------------------------------ playing now

        private void PlayingSection()
        {
            if (!Application.isPlaying || !SoundPlayer.Ready) { EditorGUILayout.HelpBox("Shows in play mode, in any scene.", MessageType.None); return; }

            for (int i = 0; i < SoundGroups.Count; i++)
            {
                var id = (SoundGroup)i;
                SoundPlayer.GroupUse(id, out int count, out int limit);
                var old = GUI.contentColor;
                if (count > 0 && count >= limit) GUI.contentColor = Warn;
                EditorGUILayout.LabelField(SoundGroups.Label(id), $"{count} of {limit}", EditorStyles.boldLabel);
                GUI.contentColor = old;
                SoundPlayer.GetPlaying(id, playing);
                // One line for each group, so the window doesn't jump while sounds come and go
                EditorGUILayout.LabelField(" ", playing.Count == 0 ? "-" : string.Join(", ", playing.Select(Describe)), EditorStyles.miniLabel);
            }

            EditorGUILayout.Space();
            HistoryRow("Since play started", "Played", "Replaced", "No room", "Too soon", "Too far", EditorStyles.miniBoldLabel);
            foreach (var pair in SoundPlayer.Histories.Where(h => h.Key != null).OrderBy(h => h.Key.group).ThenBy(h => h.Key.name, StringComparer.OrdinalIgnoreCase))
            {
                var h = pair.Value;
                HistoryRow(pair.Key.name, h.Played.ToString(), h.Replaced.ToString(), h.NoRoom.ToString(), h.TooSoon.ToString(), h.TooFar.ToString(), EditorStyles.label);
            }
            EditorGUILayout.HelpBox("Replaced = cut off by a more important, closer or newer sound. No room = skipped, everything playing mattered more. Too soon = skipped, the same clip had just played. Too far = skipped, it started past its far distance.", MessageType.None);
        }

        private static string Describe(PlayingSound p)
        {
            string name = p.Sound != null ? p.Sound.name : "Deleted sound";
            return p.Distance < 0f ? name : $"{name} at {p.Distance:0} meters";
        }

        private static void HistoryRow(string name, string played, string replaced, string noRoom, string tooSoon, string tooFar, GUIStyle style)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(name, style, GUILayout.MinWidth(100), GUILayout.ExpandWidth(true));
                GUILayout.Label(played, style, GUILayout.Width(NumberWidth));
                GUILayout.Label(replaced, style, GUILayout.Width(NumberWidth));
                GUILayout.Label(noRoom, style, GUILayout.Width(NumberWidth));
                GUILayout.Label(tooSoon, style, GUILayout.Width(NumberWidth));
                GUILayout.Label(tooFar, style, GUILayout.Width(NumberWidth));
            }
        }

        // ------------------------------------------------------------------ missing

        private void MissingSection()
        {
            Line("Shared sounds", use.List == null ? "No GameSounds list" : use.EmptySlots.Count == 0 ? "All set" : "Empty: " + string.Join(", ", use.EmptySlots), use.List != null && use.EmptySlots.Count == 0);
            Line("Damage types", use.TypesWithoutHit.Count == 0 ? "Each has its own hit sound" : "Use the shared hit sound: " + string.Join(", ", use.TypesWithoutHit), use.TypesWithoutHit.Count == 0);
            Line("Enemies", $"{use.Enemies} enemy types, all silent. Enemies can't be given sounds yet.", false);

            EditorGUILayout.Space(4f);
            Line("Weapons", $"{use.WithOwnSounds} of {use.Weapons} have their own shot, reload, draw and empty click.", use.WithOwnSounds == use.Weapons);
            if (use.WeaponClips.Count > 0) EditorGUILayout.LabelField("Other weapons, by the clip they play", EditorStyles.boldLabel);
            foreach (var w in use.WeaponClips)
                EditorGUILayout.LabelField(w.Job, (w.Weapons == 1 ? "1 weapon: " : w.Weapons + " weapons: ") + (w.Clip != null ? w.Clip.name : "the shared sound"));

            EditorGUILayout.Space(4f);
            EditorGUILayout.LabelField(new GUIContent("Clips used in several places", "Fine for a sound with a few versions of itself, not for two different things that sound the same."), EditorStyles.boldLabel);
            bool any = false;
            foreach (var pair in use.ClipsWithSeveralUsers())
            {
                any = true;
                EditorGUILayout.LabelField(pair.Key.name, string.Join(", ", pair.Value), EditorStyles.wordWrappedLabel);
            }
            if (!any) EditorGUILayout.LabelField("None");
        }

        private static void Line(string label, string text, bool good)
        {
            var old = GUI.contentColor;
            GUI.contentColor = good ? Good : Warn;
            EditorGUILayout.LabelField(label, text, EditorStyles.wordWrappedLabel);
            GUI.contentColor = old;
        }

        // ------------------------------------------------------------------ files

        private void FilesSection()
        {
            if (files == null) files = SoundFileList.Load();
            if (copies == null) copies = SoundFileList.Copies();

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("List new files", "Lists every sound file in fps0-kits that isn't here yet. Files named the way Freesound names them get their source and link filled in. Nothing already listed is changed.")))
                {
                    int count = SoundFileList.ListNewFiles(out string problem);
                    ShowNotification(new GUIContent(problem ?? (count == 0 ? "Every file is listed" : count == 1 ? "1 file listed" : count + " files listed")));
                    files = null;
                    GUIUtility.ExitGUI();
                }
                using (new EditorGUI.DisabledScope(files == null))
                    if (GUILayout.Button(new GUIContent("Copy credits", "Copies the credit line of every file that needs one.")))
                    {
                        string credits = SoundFileList.Credits(files);
                        EditorGUIUtility.systemCopyBuffer = credits;
                        ShowNotification(new GUIContent(credits.Length == 0 ? "No file has a credit line" : "Copied"));
                    }
            }
            if (files == null) { EditorGUILayout.HelpBox("No files are listed yet. Press List new files.", MessageType.None); return; }

            int problems = files.files.Count(f => f.Problem() != null);
            Line("Ready for release", problems == 0 ? $"All {files.files.Count} files" : $"{files.files.Count - problems} of {files.files.Count} files", problems == 0);
            fileSearch = EditorGUILayout.TextField("Search", fileSearch);
            bool picked = EditorGUILayout.Toggle("Only files not ready", onlyProblems);
            if (picked != onlyProblems) { onlyProblems = picked; editedFile = null; GUIUtility.ExitGUI(); }
            for (int i = 0; i < files.files.Count; i++)
            {
                var file = files.files[i];
                // The one being edited stays in view after its problem is solved, until the filter is used again
                if (onlyProblems && file.Problem() == null && file != editedFile) continue;
                if (!Has(file.clip != null ? file.clip.name : "", fileSearch) && !Has(file.source, fileSearch)) continue;
                if (!FileRow(file)) continue;
                Undo.RecordObject(files, "Remove sound file");
                files.files.RemoveAt(i);
                EditorUtility.SetDirty(files);
                GUIUtility.ExitGUI();
            }
            EditorGUILayout.HelpBox("The weapons' own clips aren't in this list. The recordings they were made from, and the licenses still to check, are in " + SoundFileList.WeaponSourcesPath + ".", MessageType.Info);
            EditorGUILayout.HelpBox("Saved in " + SoundFileList.ListPath + ", so it is committed in fps0-kits with the files. Save the project after changing it.", MessageType.None);
        }

        // True when a file that is gone should be taken off the list
        private bool FileRow(SoundFilesSO.Entry file)
        {
            bool remove = false;
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button(file.clip != null ? file.clip.name : "Missing file", EditorStyles.boldLabel, GUILayout.MinWidth(120)) && file.clip != null)
                        EditorGUIUtility.PingObject(file.clip);
                    GUILayout.FlexibleSpace();
                    string problem = file.Problem();
                    ColoredLabel(problem ?? "Ready", problem == null ? Good : file.license == SoundLicense.MustBeReplaced ? Bad : Warn, EditorStyles.label, 200);
                    if (file.clip == null) remove = GUILayout.Button("Remove", GUILayout.Width(64));
                }

                string users = use.UsersOf(file.clip);
                EditorGUILayout.LabelField("Used by", users ?? "Nothing", EditorStyles.wordWrappedLabel);
                if (file.clip != null && copies.TryGetValue(file.clip, out var same))
                    EditorGUILayout.LabelField("Same file as", string.Join(", ", same.Where(c => c != null).Select(c => c.name)), EditorStyles.wordWrappedLabel);

                EditorGUI.BeginChangeCheck();
                string source = EditorGUILayout.TextField("Source", file.source);
                string link;
                using (new EditorGUILayout.HorizontalScope())
                {
                    link = EditorGUILayout.TextField("Link", file.link);
                    using (new EditorGUI.DisabledScope(!link.StartsWith("https://", StringComparison.Ordinal)))
                        if (GUILayout.Button("Open", GUILayout.Width(50))) Application.OpenURL(link);
                }
                var license = (SoundLicense)EditorGUILayout.EnumPopup("License", file.license);
                string credit = file.license == SoundLicense.CreditNeeded ? EditorGUILayout.TextField("Credit line", file.credit) : file.credit;
                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(files, "Change sound file");
                    file.source = source;
                    file.link = link;
                    file.license = license;
                    file.credit = credit;
                    editedFile = file;
                    EditorUtility.SetDirty(files);
                }
            }
            return remove;
        }
    }
}

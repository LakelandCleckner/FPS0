using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

// Every player setting: change, search and reset them, playing or not, and check the settings file.
public class SettingsLabWindow : EditorWindow
{
    private static readonly Color Good = new Color(0.35f, 0.75f, 0.4f, 1f);
    private static readonly Color Warn = new Color(0.9f, 0.75f, 0.3f, 1f);

    private Vector2 scroll;
    private string search = "";
    private bool onlyChanged;

    [MenuItem("FPS0/Settings/Settings Lab", priority = 770)]
    private static void Open() => GetWindow<SettingsLabWindow>("Settings Lab");

    // Keeps up with changes made in the game and with the delayed save.
    private void OnInspectorUpdate() => Repaint();

    private void OnGUI()
    {
        Header();
        scroll = EditorGUILayout.BeginScrollView(scroll);
        Settings();
        EditorGUILayout.Space();
        NotRead();
        EditorGUILayout.Space();
        SettingsFileSection();
        EditorGUILayout.EndScrollView();
    }

    private void Header()
    {
        if (GameSettings.LoadProblem != null) EditorGUILayout.HelpBox(GameSettings.LoadProblem, MessageType.Warning);

        int changed = GameSettings.ChangedCount;
        using (new EditorGUILayout.HorizontalScope())
        {
            var old = GUI.contentColor;
            GUI.contentColor = changed == 0 ? Good : Warn;
            EditorGUILayout.LabelField(changed == 0 ? "Every setting is at its default" : $"{changed} of {GameSettings.All.Count} settings differ from their default", EditorStyles.boldLabel);
            GUI.contentColor = old;
            using (new EditorGUI.DisabledScope(changed == 0))
                if (GUILayout.Button("Reset all", GUILayout.Width(80))
                    && EditorUtility.DisplayDialog("Reset all settings", $"Put {changed} changed settings back to their defaults?", "Reset", "Cancel"))
                {
                    GameSettings.ResetAll();
                    GUI.FocusControl(null);
                }
        }
        search = EditorGUILayout.TextField("Search", search);
        onlyChanged = EditorGUILayout.Toggle("Only changed", onlyChanged);
        EditorGUILayout.Space();
    }

    // ------------------------------------------------------------------ settings

    private void Settings()
    {
        var shown = GameSettings.All.Where(Matches).ToList();
        if (shown.Count == 0) { EditorGUILayout.HelpBox("No setting matches.", MessageType.None); return; }

        foreach (var tab in shown.GroupBy(s => s.Tab))
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField(ObjectNames.NicifyVariableName(tab.Key.ToString()), EditorStyles.largeLabel);
                if (GUILayout.Button("Reset tab", GUILayout.Width(80)))
                {
                    GameSettings.ResetTab(tab.Key);
                    GUI.FocusControl(null);
                }
            }
            foreach (var group in tab.GroupBy(s => s.Group))
            {
                EditorGUILayout.LabelField(group.Key, EditorStyles.boldLabel);
                foreach (var s in group) Row(s);
            }
            EditorGUILayout.Space();
        }
    }

    private bool Matches(GameSetting s)
    {
        if (onlyChanged && s.IsDefault) return false;
        return string.IsNullOrWhiteSpace(search) || Has(s.Name) || Has(s.Group) || Has(s.Note) || Has(s.Id);
    }

    private bool Has(string text) => text.IndexOf(search.Trim(), StringComparison.OrdinalIgnoreCase) >= 0;

    private static void Row(GameSetting s)
    {
        var label = new GUIContent(s.Name, $"{s.Note}\n\nDefault: {s.DefaultLabel}\nSaved as: {s.Id}");
        using (new EditorGUILayout.HorizontalScope())
        {
            var style = s.IsDefault ? EditorStyles.label : EditorStyles.boldLabel;
            EditorGUILayout.LabelField(label, style, GUILayout.Width(190));
            switch (s)
            {
                case NumberSetting number: Number(number); break;
                case SwitchSetting toggle:
                {
                    EditorGUI.BeginChangeCheck();
                    bool on = EditorGUILayout.Toggle(toggle.ShownValue);
                    if (EditorGUI.EndChangeCheck()) toggle.Value = on;
                    break;
                }
                case ColorSetting color: ColorRow(color); break;
                case IChoiceSetting choice:
                {
                    EditorGUI.BeginChangeCheck();
                    var labels = choice.Labels.ToList();
                    // A preset that is Custom right now shows it, though it can't be picked
                    if (choice.Index < 0) labels.Add(s.ShownLabel);
                    int index = EditorGUILayout.Popup(choice.Index < 0 ? labels.Count - 1 : choice.Index, labels.ToArray());
                    if (EditorGUI.EndChangeCheck() && index < choice.Labels.Count) choice.Index = index;
                    break;
                }
                // Changed on the game's own settings screen, which can listen for a key or button
                case KeySetting key: EditorGUILayout.LabelField(key.ShownLabel); break;
                case ButtonSetting button: EditorGUILayout.LabelField(button.ShownLabel); break;
            }
            using (new EditorGUI.DisabledScope(s.IsDefault))
                if (GUILayout.Button("Reset", GUILayout.Width(50)))
                {
                    s.Reset();
                    // A field being typed in would keep showing the old number
                    GUI.FocusControl(null);
                }
        }
    }

    // The slider moves in steps; the field takes any number in range.
    private static void Number(NumberSetting s)
    {
        EditorGUI.BeginChangeCheck();
        float slid = GUILayout.HorizontalSlider(s.ShownValue, s.Low, s.High, GUILayout.ExpandWidth(true));
        if (EditorGUI.EndChangeCheck())
        {
            s.Value = s.Snap(slid);
            GUI.FocusControl(null);
        }

        EditorGUI.BeginChangeCheck();
        float typed = EditorGUILayout.DelayedFloatField(s.ShownValue, GUILayout.Width(60));
        if (EditorGUI.EndChangeCheck()) s.Value = typed;
        GUILayout.Label(s.Unit.Trim(), GUILayout.Width(24));
    }

    // A named color, a hex value or the color picker. Text that isn't a color changes nothing.
    private static void ColorRow(ColorSetting s)
    {
        EditorGUI.BeginChangeCheck();
        int index = EditorGUILayout.Popup(s.Index, s.Labels.ToArray());
        if (EditorGUI.EndChangeCheck())
        {
            s.Index = index;
            GUI.FocusControl(null);
        }

        EditorGUI.BeginChangeCheck();
        string typed = EditorGUILayout.DelayedTextField(s.ShownValue == ColorSetting.Off ? "" : ColorSetting.HexOf(s.ShownColor), GUILayout.Width(70));
        if (EditorGUI.EndChangeCheck() && ColorSetting.TryHex(typed, out string hex)) ColorSets.Pick(s, hex);

        EditorGUI.BeginChangeCheck();
        var picked = EditorGUILayout.ColorField(GUIContent.none, s.ShownColor, true, false, false, GUILayout.Width(60));
        if (EditorGUI.EndChangeCheck())
        {
            ColorSets.Pick(s, ColorSetting.HexOf(picked));
            GUI.FocusControl(null);
        }
    }

    // ------------------------------------------------------------------ checks

    private static void NotRead()
    {
        EditorGUILayout.LabelField("Settings nothing in the game reads", EditorStyles.boldLabel);
        List<string> names = GameSettings.All.Where(s => !s.WasRead).Select(s => s.Name).ToList();
        if (names.Count == GameSettings.All.Count) EditorGUILayout.HelpBox("Play a scene with the player in it to check.", MessageType.None);
        else if (names.Count == 0) EditorGUILayout.HelpBox("Every setting has been read since play started.", MessageType.None);
        else EditorGUILayout.HelpBox("Not read since play started: " + string.Join(", ", names)
            + ".\nSome are only read when they matter. Flat aiming multiplier, for example, is only read when aiming sensitivity is Flat.", MessageType.Info);
    }

    private static void SettingsFileSection()
    {
        EditorGUILayout.LabelField("Settings file", EditorStyles.boldLabel);
        bool exists = File.Exists(SettingsFile.FilePath), backup = File.Exists(SettingsFile.BackupPath);
        EditorGUILayout.LabelField(GameSettings.HoldingChanges && GameSettings.Unapplied.Any() ? "Changes waiting for Apply on the settings screen"
            : GameSettings.SaveWaiting ? "Changes waiting to save"
            : !exists ? "No file yet; it is made on the first change"
            : "Saved " + File.GetLastWriteTime(SettingsFile.FilePath).ToString("g") + (backup ? ", with a backup" : ", no backup until the next save"));

        using (new EditorGUILayout.HorizontalScope())
        {
            using (new EditorGUI.DisabledScope(!exists))
                if (GUILayout.Button("Show in folder")) EditorUtility.RevealInFinder(SettingsFile.FilePath);
            using (new EditorGUI.DisabledScope(!exists || !backup || Application.isPlaying))
                if (GUILayout.Button(new GUIContent("Damage the file", "Writes nonsense over the file to test that the backup takes over the next time you play."))
                    && EditorUtility.DisplayDialog("Damage the settings file", "Write nonsense over the settings file? The next time you play, the backup should take over.", "Damage", "Cancel"))
                {
                    GameSettings.SaveNow();
                    File.WriteAllText(SettingsFile.FilePath, "damaged on purpose");
                    Debug.Log("[Settings Lab] Settings file damaged. Press play to test the backup.");
                }
        }
    }
}

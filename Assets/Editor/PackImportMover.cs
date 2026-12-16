using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

// Moves each newly imported asset pack's top folders into Assets/Imports/Packs.
// Moves use AssetDatabase.MoveAsset, so GUIDs and references stay intact.
[InitializeOnLoad]
public static class PackImportMover
{
    private const string PacksFolder = "Assets/Imports/Packs";
    private const string BeforeKey = "PackImportMover.Before";
    private const string PendingKey = "PackImportMover.Pending";

    // Unity special folders (plus Imports) that stay at the Assets root
    private static readonly HashSet<string> SpecialFolders = new HashSet<string>
    {
        "Editor", "Editor Default Resources", "Gizmos", "Plugins", "Resources",
        "StreamingAssets", "Standard Assets", "Imports"
    };

    static PackImportMover()
    {
        AssetDatabase.importPackageStarted += OnStarted;
        AssetDatabase.importPackageCompleted += OnCompleted;
        AssetDatabase.importPackageCancelled += OnStopped;
        AssetDatabase.importPackageFailed += OnFailed;

        // Resume moves that a domain reload interrupted
        if (!string.IsNullOrEmpty(SessionState.GetString(PendingKey, "")))
            EditorApplication.delayCall += MovePending;
    }

    private static void OnStarted(string packageName)
    {
        // SessionState survives a domain reload mid-import
        SessionState.SetString(BeforeKey, string.Join("|", TopFolders()));
    }

    private static void OnCompleted(string packageName)
    {
        string snapshot = SessionState.GetString(BeforeKey, "");
        SessionState.EraseString(BeforeKey);

        // Without a snapshot every top folder would look new
        if (string.IsNullOrEmpty(snapshot))
        {
            Debug.LogWarning($"[PackImportMover] {packageName}: nothing was moved because the import start was never seen. Move its folder by hand.");
            return;
        }

        var before = new HashSet<string>(snapshot.Split('|'));
        var added = TopFolders().Where(f => !before.Contains(f)).ToList();
        foreach (var name in added.Where(SpecialFolders.Contains))
            Debug.LogWarning($"[PackImportMover] {packageName}: left Assets/{name} in place (Unity special folder).");

        var toMove = added.Where(f => !SpecialFolders.Contains(f)).ToList();
        if (toMove.Count == 0) return;

        var pending = SessionState.GetString(PendingKey, "");
        var all = pending.Split('|').Where(s => s.Length > 0).Concat(toMove).Distinct();
        SessionState.SetString(PendingKey, string.Join("|", all));
        EditorApplication.delayCall += MovePending;
    }

    private static void OnStopped(string packageName) => SessionState.EraseString(BeforeKey);

    private static void OnFailed(string packageName, string error) => SessionState.EraseString(BeforeKey);

    private static void MovePending()
    {
        var pending = SessionState.GetString(PendingKey, "").Split('|').Where(s => s.Length > 0).ToList();
        SessionState.EraseString(PendingKey);
        if (pending.Count == 0) return;

        EnsureFolder(PacksFolder);
        foreach (var name in pending)
        {
            string from = "Assets/" + name;
            string to = PacksFolder + "/" + name;
            if (!AssetDatabase.IsValidFolder(from)) continue;

            if (AssetDatabase.IsValidFolder(to))
            {
                Debug.LogWarning($"[PackImportMover] {to} already exists, so {from} was left in place. Merge it by hand.");
                continue;
            }

            string error = AssetDatabase.MoveAsset(from, to);
            if (string.IsNullOrEmpty(error)) Debug.Log($"[PackImportMover] Moved {from} to {to}");
            else Debug.LogError($"[PackImportMover] Could not move {from}: {error}");
        }
    }

    // Folder names directly under Assets
    private static List<string> TopFolders()
    {
        return AssetDatabase.GetSubFolders("Assets").Select(Path.GetFileName).ToList();
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }
}

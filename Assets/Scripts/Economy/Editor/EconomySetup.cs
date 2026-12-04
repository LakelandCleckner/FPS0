using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Combat.Loadout;
using Combat.Perks;
using Combat.Saving.EditorTools;
using Combat.UI;

namespace Combat.Economy.EditorTools
{
    // Creates the currencies and their database, adds the wallet to the player and rebuilds the save registry. Safe to run again.
    public static class EconomySetup
    {
        private const string Folder = "Assets/GameData/Economy";
        private const string DatabasePath = Folder + "/CurrencyDatabase.asset";
        private const string StylePath = "Assets/GameData/UI/UIStyle.asset";
        private const string PlayerDir = "Assets/Prefabs/Player";
        private const string Tag = "[EconomySetup] ";
        private static readonly Color GoldColor = new Color(0.96f, 0.7f, 0.22f, 1f);

        [MenuItem("FPS0/Economy/Setup Economy", priority = 780)]
        public static void Run()
        {
            var log = new List<string>();
            var db = Database(log);
            SetupPlayerPrefabs(db, log);
            SetupScene(db, log);

            var issues = SaveSetup.Rebuild();
            log.Add("Save registry rebuilt" + (issues.Count == 0 ? "." : ", problems:\n" + string.Join("\n", issues)));

            AssetDatabase.SaveAssets();
            Selection.activeObject = db;
            string text = Tag + "Done.\n" + string.Join("\n", log);
            if (issues.Count > 0) Debug.LogWarning(text); else Debug.Log(text);
        }

        // ------------------------------------------------------------------ assets

        private static CurrencyDatabaseSO Database(List<string> log)
        {
            Ensure(Folder);
            var style = AssetDatabase.LoadAssetAtPath<UIStyleSO>(StylePath);
            if (style == null) log.Add("No UIStyle at " + StylePath + "; coins get default rarity colours.");

            var gold = Currency("gold", "Gold", GoldColor, 0, log);
            var coins = new List<KeyValuePair<Rarity, CurrencySO>>();
            int order = 1;
            foreach (Rarity r in System.Enum.GetValues(typeof(Rarity)))
            {
                if (r == Rarity.Common) continue;
                var color = style != null ? style.RarityColor(r) : Color.white;
                coins.Add(new KeyValuePair<Rarity, CurrencySO>(r, Currency("coin_" + r.ToString().ToLowerInvariant(), r + " Coin", color, order++, log)));
            }

            var db = AssetDatabase.LoadAssetAtPath<CurrencyDatabaseSO>(DatabasePath);
            if (db == null)
            {
                db = ScriptableObject.CreateInstance<CurrencyDatabaseSO>();
                AssetDatabase.CreateAsset(db, DatabasePath);
                log.Add("Created " + DatabasePath + ".");
            }

            // Fills gaps only, so hand edits stay.
            if (db.gold == null) db.gold = gold;
            foreach (var kv in coins)
            {
                if (db.CoinFor(kv.Key) == null) db.rarityCoins.Add(new CurrencyDatabaseSO.RarityCoin { rarity = kv.Key, coin = kv.Value });
                if (!db.currencies.Contains(kv.Value)) db.currencies.Add(kv.Value);
            }
            if (!db.currencies.Contains(gold)) db.currencies.Insert(0, gold);
            db.currencies.RemoveAll(c => c == null);
            EditorUtility.SetDirty(db);
            return db;
        }

        // Found by id, else created; an existing asset keeps its values.
        private static CurrencySO Currency(string id, string displayName, Color color, int order, List<string> log)
        {
            foreach (var guid in AssetDatabase.FindAssets("t:" + nameof(CurrencySO)))
            {
                var c = AssetDatabase.LoadAssetAtPath<CurrencySO>(AssetDatabase.GUIDToAssetPath(guid));
                if (c != null && c.id == id) return c;
            }

            var asset = ScriptableObject.CreateInstance<CurrencySO>();
            asset.id = id;
            asset.displayName = displayName;
            asset.color = color;
            asset.sortOrder = order;
            string path = AssetDatabase.GenerateUniqueAssetPath(Folder + "/Currency_" + displayName.Replace(" ", "") + ".asset");
            AssetDatabase.CreateAsset(asset, path);
            log.Add("Created " + path + ".");
            return asset;
        }

        // ------------------------------------------------------------------ player

        private static void SetupPlayerPrefabs(CurrencyDatabaseSO db, List<string> log)
        {
            var done = new HashSet<string>();
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { PlayerDir }))
                SetupPlayerPrefab(AssetDatabase.GUIDToAssetPath(guid), db, done, log);
        }

        // Edits each component in the prefab that owns it, so nested and variant prefabs never get duplicates.
        private static void SetupPlayerPrefab(string path, CurrencyDatabaseSO db, HashSet<string> done, List<string> log)
        {
            if (!done.Add(path)) return;

            var root = PrefabUtility.LoadPrefabContents(path);
            var sources = new List<string>();
            bool changed = false;

            foreach (var inv in root.GetComponentsInChildren<PlayerInventory>(true))
            {
                if (Owned(inv.gameObject, path, sources)) continue;
                changed |= Wire(inv.gameObject, db, false, path, log);
            }

            if (changed) PrefabUtility.SaveAsPrefabAsset(root, path);
            PrefabUtility.UnloadPrefabContents(root);

            foreach (var s in sources) SetupPlayerPrefab(s, db, done, log);
        }

        // Covers a player placed in the open scene without a prefab.
        private static void SetupScene(CurrencyDatabaseSO db, List<string> log)
        {
            bool dirty = false;
            foreach (var inv in Object.FindObjectsByType<PlayerInventory>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                dirty |= Wire(inv.gameObject, db, true, "scene " + inv.gameObject.scene.name, log);
            if (dirty) EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        }

        // Wallet and its debug keys next to the inventory, wallet pointing at the database.
        private static bool Wire(GameObject go, CurrencyDatabaseSO db, bool undo, string where, List<string> log)
        {
            bool changed = false;
            var wallet = go.GetComponent<PlayerWallet>();
            if (wallet == null)
            {
                wallet = undo ? Undo.AddComponent<PlayerWallet>(go) : go.AddComponent<PlayerWallet>();
                log.Add("PlayerWallet on " + go.name + " (" + where + ").");
                changed = true;
            }
            if (go.GetComponent<WalletDebugKeys>() == null)
            {
                if (undo) Undo.AddComponent<WalletDebugKeys>(go); else go.AddComponent<WalletDebugKeys>();
                log.Add("WalletDebugKeys on " + go.name + " (" + where + ").");
                changed = true;
            }
            if (WalletDatabase(wallet) == null)
            {
                var so = new SerializedObject(wallet);
                so.FindProperty("database").objectReferenceValue = db;
                if (undo) so.ApplyModifiedProperties(); else so.ApplyModifiedPropertiesWithoutUndo();
                log.Add("Wallet on " + go.name + " uses the currency database (" + where + ").");
                changed = true;
            }
            return changed;
        }

        private static Object WalletDatabase(PlayerWallet w) => new SerializedObject(w).FindProperty("database").objectReferenceValue;

        // True when the object comes from another prefab; that prefab's path is queued instead.
        private static bool Owned(GameObject go, string path, List<string> sources)
        {
            if (!PrefabUtility.IsPartOfPrefabInstance(go)) return false;
            var src = PrefabUtility.GetCorrespondingObjectFromOriginalSource(go);
            string p = src != null ? AssetDatabase.GetAssetPath(src) : null;
            if (string.IsNullOrEmpty(p) || p == path) return false;
            if (!sources.Contains(p)) sources.Add(p);
            return true;
        }

        private static void Ensure(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            int slash = path.LastIndexOf('/');
            string parent = path.Substring(0, slash);
            Ensure(parent);
            AssetDatabase.CreateFolder(parent, path.Substring(slash + 1));
        }
    }
}

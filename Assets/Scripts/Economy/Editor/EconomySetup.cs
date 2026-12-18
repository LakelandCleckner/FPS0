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
    // Currencies, database, economy settings and coin pickup; wallet on the player, settings on enemy loot droppers; rebuilds the save registry. Safe to run again.
    public static class EconomySetup
    {
        private const string Folder = "Assets/GameData/Economy";
        private const string DatabasePath = Folder + "/CurrencyDatabase.asset";
        private const string StylePath = "Assets/GameData/UI/UIStyle.asset";
        private const string PlayerDir = "Assets/Prefabs/Player";
        private const string EnemyDir = "Assets/Prefabs/Enemies";
        private const string SettingsPath = Folder + "/EconomySettings.asset";
        private const string CoinPath = "Assets/Prefabs/Loot/CoinDrop.prefab";
        private const string MarkerPath = "Assets/GameData/Loot/LootMarker.mat";
        private const string ClipPath = "Assets/Imports/Kits/FPS0/Audio/FX/Weapons/Handgun/AmmoCollect.wav";
        private const string Tag = "[EconomySetup] ";
        private static readonly Color GoldColor = new Color(0.96f, 0.7f, 0.22f, 1f);

        [MenuItem("FPS0/Economy/Setup Economy", priority = 780)]
        public static void Run()
        {
            var log = new List<string>();
            var db = Database(log);
            SetupPlayerPrefabs(db, log);
            SetupScene(db, log);
            var settings = Settings(db, CoinPrefab(log), log);
            SetupEnemyPrefabs(settings, log);
            SetupRunSettings(settings, log);
            SetupWallets(settings, log);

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

        // Created once; afterwards only empty references are filled.
        private static EconomySettingsSO Settings(CurrencyDatabaseSO db, CoinDrop coin, List<string> log)
        {
            var s = AssetDatabase.LoadAssetAtPath<EconomySettingsSO>(SettingsPath);
            if (s == null)
            {
                s = ScriptableObject.CreateInstance<EconomySettingsSO>();
                s.groundMask = LayerMask.GetMask("Default", "Ground");
                AssetDatabase.CreateAsset(s, SettingsPath);
                log.Add("Created " + SettingsPath + ".");
            }
            if (s.currencies == null) s.currencies = db;
            if (s.coinPrefab == null) s.coinPrefab = coin;
            EditorUtility.SetDirty(s);
            return s;
        }

        // Small spinning coin with a glow, tinted per currency when it spawns.
        private static CoinDrop CoinPrefab(List<string> log)
        {
            var existing = AssetDatabase.LoadAssetAtPath<CoinDrop>(CoinPath);
            if (existing != null) return existing;
            Ensure(CoinPath.Substring(0, CoinPath.LastIndexOf('/')));

            var root = new GameObject("CoinDrop");
            var col = root.AddComponent<SphereCollider>();
            col.isTrigger = true;
            col.center = new Vector3(0f, 0.35f, 0f);
            col.radius = 0.5f;
            var body = root.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            var drop = root.AddComponent<CoinDrop>();

            var visual = new GameObject("Visual").transform;
            visual.SetParent(root.transform, false);
            visual.localPosition = new Vector3(0f, 0.35f, 0f);
            var coin = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Object.DestroyImmediate(coin.GetComponent<Collider>());
            coin.name = "Coin";
            coin.transform.SetParent(visual, false);
            coin.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            coin.transform.localScale = new Vector3(0.28f, 0.025f, 0.28f);
            var renderer = coin.GetComponent<MeshRenderer>();
            var mat = AssetDatabase.LoadAssetAtPath<Material>(MarkerPath);
            if (mat != null) renderer.sharedMaterial = mat;
            else log.Add("No " + MarkerPath + "; run FPS0/Items & Perks/Item Drops for the coin material.");
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            var glowGo = new GameObject("Glow");
            glowGo.transform.SetParent(root.transform, false);
            glowGo.transform.localPosition = new Vector3(0f, 0.4f, 0f);
            var glow = glowGo.AddComponent<Light>();
            glow.type = LightType.Point;
            glow.range = 1.5f;
            glow.intensity = 1.5f;
            glow.shadows = LightShadows.None;

            // Shots and the ground probe ignore pickups.
            int ignore = LayerMask.NameToLayer("Ignore Raycast");
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = ignore;

            var so = new SerializedObject(drop);
            so.FindProperty("visual").objectReferenceValue = visual;
            var tinted = so.FindProperty("tinted");
            tinted.arraySize = 1;
            tinted.GetArrayElementAtIndex(0).objectReferenceValue = renderer;
            so.FindProperty("glow").objectReferenceValue = glow;
            so.FindProperty("pickupClip").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(ClipPath);
            so.ApplyModifiedPropertiesWithoutUndo();

            var saved = PrefabUtility.SaveAsPrefabAsset(root, CoinPath);
            Object.DestroyImmediate(root);
            log.Add("Created " + CoinPath + ".");
            return saved.GetComponent<CoinDrop>();
        }

        // Every run settings asset without economy settings gets them, for the chest's Gold and coins.
        private static void SetupRunSettings(EconomySettingsSO settings, List<string> log)
        {
            foreach (var guid in AssetDatabase.FindAssets("t:" + nameof(Combat.Runs.RunSettingsSO)))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var rs = AssetDatabase.LoadAssetAtPath<Combat.Runs.RunSettingsSO>(path);
                if (rs == null || rs.economy != null) continue;
                rs.economy = settings;
                EditorUtility.SetDirty(rs);
                log.Add("Economy settings on " + path + ".");
            }
        }

        // Wallets in player prefabs and the open scene get the economy settings, for scrap values.
        private static void SetupWallets(EconomySettingsSO settings, List<string> log)
        {
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { PlayerDir }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var root = PrefabUtility.LoadPrefabContents(path);
                bool changed = false;
                // Only wallets this prefab owns; nested ones are set in their own prefab.
                foreach (var w in root.GetComponentsInChildren<PlayerWallet>(true))
                    if (!PrefabUtility.IsPartOfPrefabInstance(w)) changed |= SetEconomy(w, settings, false);
                if (changed) { PrefabUtility.SaveAsPrefabAsset(root, path); log.Add("Wallet economy settings in " + path + "."); }
                PrefabUtility.UnloadPrefabContents(root);
            }
            bool dirty = false;
            foreach (var w in Object.FindObjectsByType<PlayerWallet>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                dirty |= SetEconomy(w, settings, true);
            if (dirty) EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        }

        private static bool SetEconomy(PlayerWallet w, EconomySettingsSO settings, bool undo)
        {
            var so = new SerializedObject(w);
            var prop = so.FindProperty("economy");
            if (prop == null || prop.objectReferenceValue != null) return false;
            prop.objectReferenceValue = settings;
            if (undo) so.ApplyModifiedProperties(); else so.ApplyModifiedPropertiesWithoutUndo();
            return true;
        }

        // ------------------------------------------------------------------ enemies

        // Every enemy prefab with a loot dropper gets the settings, in the prefab that owns the dropper.
        private static void SetupEnemyPrefabs(EconomySettingsSO settings, List<string> log)
        {
            var done = new HashSet<string>();
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { EnemyDir }))
                SetupEnemyPrefab(AssetDatabase.GUIDToAssetPath(guid), settings, done, log);
        }

        private static void SetupEnemyPrefab(string path, EconomySettingsSO settings, HashSet<string> done, List<string> log)
        {
            if (!done.Add(path)) return;
            var root = PrefabUtility.LoadPrefabContents(path);
            var sources = new List<string>();
            bool changed = false;

            foreach (var dropper in root.GetComponentsInChildren<Combat.Enemies.EnemyLootDropper>(true))
            {
                if (Owned(dropper.gameObject, path, sources)) continue;
                var so = new SerializedObject(dropper);
                var prop = so.FindProperty("economy");
                if (prop == null || prop.objectReferenceValue != null) continue;
                prop.objectReferenceValue = settings;
                so.ApplyModifiedPropertiesWithoutUndo();
                log.Add("Economy settings on the loot dropper in " + path + ".");
                changed = true;
            }

            if (changed) PrefabUtility.SaveAsPrefabAsset(root, path);
            PrefabUtility.UnloadPrefabContents(root);
            foreach (var s in sources) SetupEnemyPrefab(s, settings, done, log);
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

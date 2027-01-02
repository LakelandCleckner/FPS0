using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Profiling;
using UnityEngine;
using Combat.Armor;
using Combat.Attributes;
using Combat.Economy;
using Combat.Loadout;
using Combat.Loot;
using Combat.Progression;
using Combat.Runs;
using Combat.Weapons;

namespace Combat.Saving
{
    // Loads the active slot before the player initializes and saves it on changes, clears, run ends and quit.
    // Items fill the loadout in Awake (before PlayerLoadout builds the starting loadout); levels and points apply in Start.
    [DefaultExecutionOrder(-500)]
    public class SaveManager : MonoBehaviour
    {
        [SerializeField] private SaveRegistrySO registry;
        [Tooltip("Seconds between a change (pickup, level-up, loadout) and its save. Run ends and quitting save at once.")]
        [Min(0f)] [SerializeField] private float autosaveDelay = 3f;
        [SerializeField] private bool logSaves = false;

        private static readonly ProfilerMarker GatherMarker = new ProfilerMarker("Save.Gather");
        // Only saves the game waits for; autosaves write on a worker thread
        private static readonly ProfilerMarker WriteMarker = new ProfilerMarker("Save.Write");

        public static SaveManager Active { get; private set; }

        private PlayerXp xp;
        private PlayerAttributes attributes;
        private GearXp gear;
        private PlayerLoadout loadout;
        private PlayerInventory inventory;
        private PlayerVault vault;
        private PlayerWallet wallet;
        private RunManager run;
        private PlayerBody body;

        // Last loaded or saved data; sections with no component in this scene carry over unchanged.
        private SaveData current = new SaveData();
        private bool loadedFromFile;
        // Not serialized, so it is false again after scripts recompile during play. That empties the inventory, and saving it would wipe the slot.
        [NonSerialized] private bool ready;
        private bool dirty;
        private float dueAt;
        private double playSeconds;
        // Autosave still being written, and what it holds
        private Task<bool> writing;
        private SaveData writingData;

        public int Slot { get; private set; }
        // A save exists but couldn't be read, or is from a newer version; autosave stays off so it isn't overwritten.
        public bool Blocked { get; private set; }
        public bool Dirty => dirty || writing != null;
        public SaveData Current => current;
        public SaveRegistrySO Registry => registry;

        public event Action<SaveManager> Saved;

        private void Awake()
        {
            if (Active != null && Active != this)
            {
                Debug.LogWarning("[Save] More than one SaveManager; this one is off.", this);
                enabled = false;
                return;
            }
            Active = this;
            if (registry != null) SaveRegistry.Active = registry;
            else Debug.LogWarning("[Save] No save registry assigned; run FPS0/Save/Setup Save.", this);

            xp = FindFirstObjectByType<PlayerXp>();
            attributes = FindFirstObjectByType<PlayerAttributes>();
            gear = FindFirstObjectByType<GearXp>();
            loadout = FindFirstObjectByType<PlayerLoadout>();
            inventory = loadout != null && loadout.Inventory != null ? loadout.Inventory : FindFirstObjectByType<PlayerInventory>();
            // The vault pickups and the inventory screen use
            vault = inventory != null ? inventory.GetComponent<PlayerVault>() : null;
            if (vault == null) vault = FindFirstObjectByType<PlayerVault>();
            if (FindObjectsByType<PlayerVault>(FindObjectsSortMode.None).Length > 1)
                Debug.LogWarning("[Save] More than one PlayerVault in the scene; only the one next to the inventory is saved.", this);
            wallet = FindFirstObjectByType<PlayerWallet>();
            body = FindFirstObjectByType<PlayerBody>();

            Slot = SaveFiles.ActiveSlot;
            var result = SaveFiles.ReadToSave(Slot, out var data, out var problem);
            if (result == SaveFiles.ReadResult.Failed || result == SaveFiles.ReadResult.Newer)
            {
                Blocked = true;
                Debug.LogError($"[Save] Slot {Slot} can't be used. {problem} Autosave is off so the file isn't overwritten.", this);
            }
            else if (result == SaveFiles.ReadResult.Loaded)
            {
                current = data;
                loadedFromFile = true;
                playSeconds = data.playSeconds;
                ApplyItems(data);
                // Before the body wakes, so it is built once
                if (body != null) body.LoadCharacter(data.character);
            }
            else current.name = SaveFiles.TakeNewName(Slot);
        }

#if UNITY_EDITOR
        // Runs again after a recompile during play, when Active is lost and Awake doesn't run.
        private void OnEnable()
        {
            if (Active == null)
                Debug.LogWarning("[Save] Scripts recompiled during play, so saving is off until Play is restarted.", this);
        }

        private void SaveBeforeRecompile()
        {
            if (ready && !Blocked) SaveNow();
        }
#endif

        private void Start()
        {
            run = RunManager.Active;
            if (loadedFromFile) ApplyProgress(current);
            Subscribe(true);
            ready = true;
#if UNITY_EDITOR
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload += SaveBeforeRecompile;
#endif
            // A new profile is written on the first frame, once everything in the scene has started
            if (loadedFromFile || Blocked) return;
            dirty = true;
            dueAt = Time.unscaledTime;
        }

        private void OnDestroy()
        {
#if UNITY_EDITOR
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload -= SaveBeforeRecompile;
#endif
            if (Active != this) return;
            Subscribe(false);
            Active = null;
        }

        private void Update()
        {
            // Stands still while the game is paused
            if (!SceneLoader.Busy) playSeconds += Time.deltaTime;
            if (writing != null)
            {
                if (!writing.IsCompleted) return;
                FinishAutosave();
            }
            if (ready && dirty && Time.unscaledTime >= dueAt) Autosave();
        }

        // Before anything is torn down, so every component is still there to gather from.
        private void OnApplicationQuit()
        {
            if (ready) SaveNow();
        }

        // ------------------------------------------------------------------ saving

        // Saves within the autosave delay; repeated calls don't push it back.
        public void MarkDirty()
        {
            if (!ready || Blocked || dirty) return;
            QueueSave();
        }

        private void QueueSave()
        {
            dirty = true;
            dueAt = Time.unscaledTime + autosaveDelay;
        }

        // Gathers now, then writes on a worker thread.
        private void Autosave()
        {
            writingData = Snapshot();
            dirty = false;
            writing = SaveFiles.WriteInBackground(Slot, writingData);
        }

        // Waits for the autosave if it is still writing. A failed one is saved again after the delay.
        private void FinishAutosave()
        {
            if (writing == null) return;
            bool ok = writing.Result;
            var data = writingData;
            writing = null;
            writingData = null;
            if (ok) HandleSaved(data);
            else if (!dirty) QueueSave();
        }

        // Saves before returning, after any autosave still being written.
        public bool SaveNow()
        {
            if (Blocked) { Debug.LogWarning("[Save] Not saving: the slot couldn't be read when it loaded.", this); return false; }
            FinishAutosave();
            var data = Snapshot();
            bool ok;
            using (WriteMarker.Auto()) ok = SaveFiles.Write(Slot, data);
            if (!ok) { QueueSave(); return false; }
            dirty = false;
            HandleSaved(data);
            return true;
        }

        private void HandleSaved(SaveData data)
        {
            current = data;
            if (logSaves) Debug.Log($"[Save] Slot {Slot} saved.", this);
            Saved?.Invoke(this);
        }

        private SaveData Snapshot()
        {
            using (GatherMarker.Auto())
            {
                var data = Gather();
                data.slot = Slot.ToString();
                data.savedAt = DateTime.UtcNow.ToString("o");
                return data;
            }
        }

        // Every section is replaced, never edited: the rest are shared with the last save, which may still be writing.
        private SaveData Gather()
        {
            var d = current.ShallowCopy();
            d.version = SaveData.CurrentVersion;
            d.playSeconds = playSeconds;

            if (xp != null && xp.Player != null)
                d.player = new PlayerData
                {
                    level = xp.Player.Level,
                    xp = xp.Player.Xp,
                    attributePoints = xp.AttributePoints,
                    talentPoints = xp.TalentPoints,
                    nonCombatPoints = xp.NonCombatPoints,
                };

            if (attributes != null && attributes.Library != null)
            {
                d.attributes = new List<AttributeData>();
                foreach (var a in attributes.Library.attributes)
                {
                    string id = SaveRegistrySO.IdOf(a);
                    if (!string.IsNullOrEmpty(id)) d.attributes.Add(new AttributeData { id = id, points = attributes.Points(a) });
                }
            }

            if (gear != null)
            {
                d.mastery = new List<TrackData>();
                foreach (var m in gear.MasteryTracks)
                    if (m != null && m.archetype != null && m.track != null)
                        d.mastery.Add(new TrackData { id = SaveRegistrySO.IdOf(m.archetype), level = m.track.Level, xp = m.track.Xp });
            }

            if (loadout != null)
            {
                d.loadout = new LoadoutData();
                for (int i = 0; i < loadout.WeaponSlotCount; i++)
                {
                    var w = loadout.GetWeapon(i);
                    if (w != null) d.loadout.weapons.Add(new WeaponSlotData { slot = i, weapon = ItemSaves.ToData(w) });
                }
                for (int i = 0; i < loadout.ArmorSlotCount; i++)
                {
                    var a = loadout.GetArmor(i);
                    if (a != null) d.loadout.armor.Add(new ArmorSlotData { slot = SaveRegistrySO.IdOf(a.Slot) ?? "", piece = ItemSaves.ToData(a) });
                }
            }

            if (inventory != null)
            {
                d.carriedWeapons = new List<WeaponData>();
                d.carriedArmor = new List<ArmorData>();
                d.ammo = new List<AmountData>();
                foreach (var w in inventory.Weapons) d.carriedWeapons.Add(ItemSaves.ToData(w));
                foreach (var a in inventory.Armor) d.carriedArmor.Add(ItemSaves.ToData(a));
                foreach (var kv in inventory.Pools)
                    if (kv.Key != null) d.ammo.Add(new AmountData { id = SaveRegistrySO.IdOf(kv.Key), amount = kv.Value });
            }

            if (vault != null)
            {
                d.vaultWeapons = new List<WeaponData>();
                d.vaultArmor = new List<ArmorData>();
                foreach (var w in vault.Weapons) d.vaultWeapons.Add(ItemSaves.ToData(w));
                foreach (var a in vault.Armor) d.vaultArmor.Add(ItemSaves.ToData(a));
            }

            if (wallet != null)
            {
                // Amounts of currencies that didn't load stay in the save.
                var reg = registry != null ? registry : SaveRegistry.Active;
                var kept = d.currencies.FindAll(c => reg == null || reg.Currency(c.id) == null);
                d.currencies = new List<AmountData>();
                foreach (var kv in wallet.Amounts)
                {
                    string id = SaveRegistrySO.IdOf(kv.Key);
                    if (!string.IsNullOrEmpty(id) && kv.Value > 0) d.currencies.Add(new AmountData { id = id, amount = kv.Value });
                }
                d.currencies.AddRange(kept);
            }

            if (run != null) d.runs = new RunData { highestCleared = run.HighestCleared };
            if (body != null && body.Character != null) d.character = body.Character;
            return d;
        }

        // ------------------------------------------------------------------ loading

        // Items: equipped, carried, vault, then old orphans that resolve again (to the vault). Misfits go to the vault too.
        private void ApplyItems(SaveData data)
        {
            var reg = registry != null ? registry : SaveRegistry.Active;
            var orphanWeapons = new List<WeaponData>();
            var orphanArmor = new List<ArmorData>();
            var toVault = new List<object>();
            int loaded = 0;

            if (loadout != null)
            {
                var slotWeapons = new List<WeaponInstance>();
                foreach (var s in data.loadout.weapons)
                {
                    if (!Restore(s.weapon, reg, "slot " + s.slot, orphanWeapons, out var w)) continue;
                    while (slotWeapons.Count <= s.slot) slotWeapons.Add(null);
                    if (slotWeapons[s.slot] == null) slotWeapons[s.slot] = w; else toVault.Add(w);
                    loaded++;
                }
                var pieces = new List<ArmorInstance>();
                foreach (var s in data.loadout.armor)
                    if (Restore(s.piece, reg, "armor " + s.slot, orphanArmor, out var a)) { pieces.Add(a); loaded++; }

                if (!loadout.TryInitializeFromSave(slotWeapons, pieces, toVault))
                {
                    Debug.LogWarning("[Save] The loadout was already set up; saved equipped items go to the vault.", this);
                    foreach (var w in slotWeapons) if (w != null) toVault.Add(w);
                    toVault.AddRange(pieces);
                }
            }

            if (inventory != null)
            {
                foreach (var d in data.carriedWeapons)
                    if (Restore(d, reg, "carried", orphanWeapons, out var w)) { loaded++; if (!inventory.TryAddWeapon(w)) toVault.Add(w); }
                foreach (var d in data.carriedArmor)
                    if (Restore(d, reg, "carried", orphanArmor, out var a)) { loaded++; if (!inventory.TryAddArmor(a)) toVault.Add(a); }
                foreach (var amt in data.ammo)
                {
                    var pool = reg != null ? reg.AmmoPool(amt.id) : null;
                    if (pool != null) inventory.SetAmmo(pool, amt.amount);
                    else Debug.LogWarning($"[Save] Ammo pool '{amt.id}' not found; its {amt.amount} rounds are dropped.", this);
                }
            }

            if (vault != null)
            {
                foreach (var d in data.vaultWeapons)
                    if (Restore(d, reg, "vault", orphanWeapons, out var w)) { loaded++; toVault.Add(w); }
                foreach (var d in data.vaultArmor)
                    if (Restore(d, reg, "vault", orphanArmor, out var a)) { loaded++; toVault.Add(a); }
            }

            int recovered = 0;
            foreach (var d in data.orphanWeapons)
                if (Restore(d, reg, d.location, orphanWeapons, out var w)) { recovered++; toVault.Add(w); }
            foreach (var d in data.orphanArmor)
                if (Restore(d, reg, d.location, orphanArmor, out var a)) { recovered++; toVault.Add(a); }

            foreach (var item in toVault)
            {
                if (item is WeaponInstance w && (vault == null || !vault.TryAddWeapon(w)))
                    orphanWeapons.Add(Located(ItemSaves.ToData(w), "vault"));
                else if (item is ArmorInstance a && (vault == null || !vault.TryAddArmor(a)))
                    orphanArmor.Add(Located(ItemSaves.ToData(a), "vault"));
            }

            data.orphanWeapons = orphanWeapons;
            data.orphanArmor = orphanArmor;
            int orphans = orphanWeapons.Count + orphanArmor.Count;
            string extra = (recovered > 0 ? $", {recovered} recovered to the vault" : "") + (orphans > 0 ? $", {orphans} kept aside (missing assets)" : "");
            Debug.Log($"[Save] Slot {Slot} loaded: {loaded} items{extra}.", this);
        }

        // Levels, points, attributes, mastery and highest cleared, once every component has woken.
        private void ApplyProgress(SaveData data)
        {
            var reg = registry != null ? registry : SaveRegistry.Active;
            if (xp != null)
                xp.Restore(data.player.level, data.player.xp, data.player.attributePoints, data.player.talentPoints, data.player.nonCombatPoints);

            if (attributes != null && reg != null)
                foreach (var a in data.attributes)
                {
                    var attr = reg.Attribute(a.id);
                    if (attr != null) attributes.SetPoints(attr, a.points);
                    else if (a.points > 0) Debug.LogWarning($"[Save] Attribute '{a.id}' not found; its {a.points} points are skipped.", this);
                }

            if (gear != null && reg != null)
                foreach (var m in data.mastery)
                {
                    var arch = reg.Archetype(m.id);
                    if (arch != null) gear.Track(arch).Restore(m.level, m.xp);
                    else Debug.LogWarning($"[Save] Archetype '{m.id}' not found; its mastery is skipped.", this);
                }

            if (wallet != null && reg != null)
                foreach (var c in data.currencies)
                {
                    var currency = reg.Currency(c.id);
                    if (currency != null) wallet.Set(currency, c.amount);
                    else Debug.LogWarning($"[Save] Currency '{c.id}' not found; its {c.amount} stay in the save.", this);
                }

            if (run != null) run.SetHighestCleared(data.runs.highestCleared);
        }

        private bool Restore(WeaponData d, SaveRegistrySO reg, string location, List<WeaponData> orphans, out WeaponInstance w)
        {
            if (ItemSaves.TryRestore(d, reg, out w, out var problem)) return true;
            Debug.LogWarning($"[Save] Weapon '{d?.definition}' ({location}) kept aside: {problem}.", this);
            if (d != null) orphans.Add(Located(d, location));
            return false;
        }

        private bool Restore(ArmorData d, SaveRegistrySO reg, string location, List<ArmorData> orphans, out ArmorInstance a)
        {
            if (ItemSaves.TryRestore(d, reg, out a, out var problem)) return true;
            Debug.LogWarning($"[Save] Armor '{d?.definition}' ({location}) kept aside: {problem}.", this);
            if (d != null) orphans.Add(Located(d, location));
            return false;
        }

        private static WeaponData Located(WeaponData d, string location) { d.location = location ?? ""; return d; }
        private static ArmorData Located(ArmorData d, string location) { d.location = location ?? ""; return d; }

        // ------------------------------------------------------------------ autosave triggers

        private void Subscribe(bool on)
        {
            if (on) ItemDrop.Collected += HandleCollected; else ItemDrop.Collected -= HandleCollected;
            if (inventory != null) { if (on) inventory.Changed += MarkDirty; else inventory.Changed -= MarkDirty; }
            if (vault != null) { if (on) vault.Changed += MarkDirty; else vault.Changed -= MarkDirty; }
            if (wallet != null) { if (on) wallet.Changed += MarkDirty; else wallet.Changed -= MarkDirty; }
            if (body != null) { if (on) body.CharacterChanged += MarkDirty; else body.CharacterChanged -= MarkDirty; }
            if (attributes != null) { if (on) attributes.Changed += MarkDirty; else attributes.Changed -= MarkDirty; }
            if (loadout != null)
            {
                if (on) { loadout.WeaponSlotChanged += HandleWeaponSlot; loadout.ArmorSlotChanged += HandleArmorSlot; }
                else { loadout.WeaponSlotChanged -= HandleWeaponSlot; loadout.ArmorSlotChanged -= HandleArmorSlot; }
            }
            if (xp != null)
            {
                if (on) { xp.LevelledUp += HandleLevel; xp.PointsChanged += MarkDirty; }
                else { xp.LevelledUp -= HandleLevel; xp.PointsChanged -= MarkDirty; }
            }
            if (gear != null)
            {
                if (on) { gear.ItemLevelledUp += HandleItemLevel; gear.MasteryLevelledUp += HandleMastery; }
                else { gear.ItemLevelledUp -= HandleItemLevel; gear.MasteryLevelledUp -= HandleMastery; }
            }
            if (run != null)
            {
                if (on) { run.Cleared += HandleRunEnded; run.Ended += HandleRunEnded; }
                else { run.Cleared -= HandleRunEnded; run.Ended -= HandleRunEnded; }
            }
        }

        private void HandleCollected(PlayerInventory inv, object item, bool toVault) => MarkDirty();
        private void HandleWeaponSlot(int slot, WeaponInstance from, WeaponInstance to) => MarkDirty();
        private void HandleArmorSlot(ArmorSlotSO slot, ArmorInstance from, ArmorInstance to) => MarkDirty();
        private void HandleLevel(int level) => MarkDirty();
        private void HandleItemLevel(object item, int level) => MarkDirty();
        private void HandleMastery(WeaponArchetypeSO archetype, int level) => MarkDirty();
        private void HandleRunEnded(RunManager r) { if (ready) SaveNow(); }
    }
}

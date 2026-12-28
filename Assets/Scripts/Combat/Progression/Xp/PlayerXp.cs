using System;
using System.Collections.Generic;
using UnityEngine;
using Combat.Enemies;
using Combat.Events;
using Combat.Sources;
using Combat.Stats;

namespace Combat.Progression
{
    // The player's level and XP. Each enemy death awards kill XP once, from the player's weapon kill events.
    public class PlayerXp : MonoBehaviour
    {
        [SerializeField] private XpSettingsSO settings;
        [Tooltip("Found under this object's root if empty.")]
        [SerializeField] private WeaponEventBus bus;
        [Tooltip("The player's stats, for XP bonus stats. Found on this object or its parents if empty.")]
        [SerializeField] private CombatantStats stats;

        [SerializeField] private XpTrack player;
        [SerializeField] private int attributePoints;
        [SerializeField] private int talentPoints;
        [SerializeField] private int nonCombatPoints;

        private readonly HashSet<CombatantHealth> awardedThisFrame = new HashSet<CombatantHealth>();
        private int awardFrame = -1;

        public XpSettingsSO Settings => settings;
        public XpTrack Player => player;
        public int Level => player != null ? player.Level : 1;
        public int AttributePoints => attributePoints;
        public int TalentPoints => talentPoints;
        public int NonCombatPoints => nonCombatPoints;

        // A kill's XP before any type's share or bonus: rank, tier, the weapon that got it, the amount.
        public event Action<EnemyRank, int, WeaponDamageSource, float> KillAwarded;
        // XP added, with the bonus stat in it.
        public event Action<float> Gained;
        public event Action<int> LevelledUp;
        public event Action PointsChanged;

        private void Awake()
        {
            if (bus == null) bus = transform.root.GetComponentInChildren<WeaponEventBus>(true);
            if (stats == null) stats = GetComponentInParent<CombatantStats>();
            if (settings == null) Debug.LogWarning("[PlayerXp] No XP settings; kills give no XP.");
            if (player == null || player.Type == null) player = new XpTrack(settings != null ? settings.player : null);
            player.LevelledUp += HandleLevel;
        }

        private void OnEnable()
        {
            if (bus == null) return;
            bus.Subscribe(WeaponEventType.Kill, HandleKill, null, HitSourceMask.All);
            bus.Subscribe(WeaponEventType.PrecisionKill, HandleKill, null, HitSourceMask.All);
        }

        private void OnDisable()
        {
            if (bus == null) return;
            bus.Unsubscribe(WeaponEventType.Kill, HandleKill);
            bus.Unsubscribe(WeaponEventType.PrecisionKill, HandleKill);
        }

        private void OnDestroy()
        {
            if (player != null) player.LevelledUp -= HandleLevel;
        }

        // Shared status kills and precision kills fire several events for one death; only the first counts.
        private void HandleKill(WeaponEvent e)
        {
            var target = e.Hit != null ? e.Hit.Target as Component : null;
            if (target == null) return;
            var health = target.GetComponentInParent<CombatantHealth>();
            if (health == null) return;

            if (awardFrame != Time.frameCount) { awardFrame = Time.frameCount; awardedThisFrame.Clear(); }
            if (!awardedThisFrame.Add(health)) return;

            var enemy = target.GetComponentInParent<EnemyDefinitionApplier>();
            GrantKill(enemy != null ? enemy.Rank : EnemyRank.Minor, Tier.Current, e.Weapon);
        }

        public void GrantKill(EnemyRank rank, int tier, WeaponDamageSource weapon)
        {
            if (settings == null) return;
            float xp = settings.KillXp(rank, tier);
            AddXp(xp * (settings.player != null ? settings.player.killShare : 1f));
            KillAwarded?.Invoke(rank, tier, weapon, xp);
        }

        // Player XP with its bonus stat applied.
        public void AddXp(float amount)
        {
            amount *= Bonus(settings != null ? settings.player : null);
            if (amount <= 0f) return;
            player.Add(amount);
            Gained?.Invoke(amount);
        }

        public void GrantLevels(int levels) => player.SetLevel(player.Level + levels);

        // Level, XP and banked points as saved, without level-up rewards.
        public void Restore(int level, float xp, int attribute, int talent, int nonCombat)
        {
            player.Restore(level, xp);
            attributePoints = Mathf.Max(0, attribute);
            talentPoints = Mathf.Max(0, talent);
            nonCombatPoints = Mathf.Max(0, nonCombat);
            PointsChanged?.Invoke();
        }

        // 1 + the type's bonus stat on the player.
        public float Bonus(XpTypeSO type)
        {
            if (type == null || type.bonusStat == null || stats == null || stats.Container == null) return 1f;
            return Mathf.Max(0f, 1f + stats.Container.Resolve(type.bonusStat));
        }

        // Spends banked attribute points; false if there aren't enough.
        public bool SpendAttributePoints(int amount)
        {
            if (amount < 0 || amount > attributePoints) return false;
            attributePoints -= amount;
            PointsChanged?.Invoke();
            return true;
        }

        public void RefundAttributePoints(int amount)
        {
            if (amount <= 0) return;
            attributePoints += amount;
            PointsChanged?.Invoke();
        }

        private void HandleLevel(XpTrack track, int level)
        {
            if (settings != null && level <= settings.softCap)
            {
                attributePoints += settings.attributePointsPerLevel;
                talentPoints += settings.talentPointsPerLevel;
            }
            else nonCombatPoints++;
            LevelledUp?.Invoke(level);
            PointsChanged?.Invoke();
            Debug.Log($"[PlayerXp] Level {level}. Unspent attribute points {attributePoints}, talent points {talentPoints}.");
        }
    }
}

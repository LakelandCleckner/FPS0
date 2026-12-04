using UnityEngine;
using Combat.Economy;
using Combat.Loot;
using Combat.Progression;

namespace Combat.Enemies
{
    // On death: gear at the rank's chance (or the table's without economy settings), extra rolls, and Gold at the body.
    [RequireComponent(typeof(CombatantHealth))]
    public class EnemyLootDropper : MonoBehaviour
    {
        [SerializeField] private LootTableSO lootTable;
        [Tooltip("Gear chance by rank and Gold drops. Empty = the table's drop chance and no Gold.")]
        [SerializeField] private EconomySettingsSO economy;
        [Tooltip("Where the drop spawns. Empty = this object.")]
        [SerializeField] private Transform dropPoint;

        [Tooltip("Spread of extra drops around the drop point (m).")]
        [SerializeField] private float extraDropSpread = 0.75f;

        private CombatantHealth health;
        private EnemyDefinitionApplier definition;
        private LootTableSO tableOverride;
        private bool guaranteedDrop;
        private int extraDrops;

        private void Awake()
        {
            health = GetComponent<CombatantHealth>();
            definition = GetComponentInParent<EnemyDefinitionApplier>();
            if (definition == null) definition = transform.root.GetComponentInChildren<EnemyDefinitionApplier>(true);
        }

        // Re-subscribed each life for pooled enemies.
        private void OnEnable() { if (health != null) health.OnDeath += HandleDeath; }
        private void OnDisable() { if (health != null) health.OnDeath -= HandleDeath; }

        // Table override (null = authored), guaranteed first drop and extra rolls, set by the enemy definition.
        public void Configure(LootTableSO table, bool guaranteed, int extra)
        {
            tableOverride = table;
            guaranteedDrop = guaranteed;
            extraDrops = Mathf.Max(0, extra);
        }

        private void HandleDeath()
        {
            var at = dropPoint != null ? dropPoint : transform;
            var rank = definition != null ? definition.Rank : EnemyRank.Minor;

            var table = tableOverride != null ? tableOverride : lootTable;
            if (table != null)
            {
                float? chance = economy != null ? economy.GearChance(rank) : null;
                bool drops = guaranteedDrop || Random.value < (chance ?? table.dropChance);
                if (drops) table.SpawnDrop(at.position, true);
                for (int i = 0; i < extraDrops; i++)
                {
                    Vector2 o = Random.insideUnitCircle * extraDropSpread;
                    table.SpawnDrop(at.position + new Vector3(o.x, 0f, o.y));
                }
            }

            if (economy != null && economy.currencies != null)
                economy.SpawnCoins(at.position, economy.currencies.gold, economy.RollGold(rank, Tier.Current));
        }
    }
}

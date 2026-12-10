using System.Collections.Generic;
using UnityEngine;
using Combat.Economy;
using Combat.Loot;

namespace Combat.Runs
{
    // Reward chest in the boss room: opens when the player touches it and drops its items in an arc in front.
    public class RunChest : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private LootTableSO table;
        private int drops;
        private EconomySettingsSO economy;
        private int tier, deaths;
        private Transform lidHinge;
        private bool opened;
        private float openTime = -1f;

        public bool Opened => opened;
        public readonly List<ItemDrop> Spawned = new List<ItemDrop>();
        // Item each drop held when it fell; a pooled drop reused elsewhere holds something else
        private readonly List<object> spawnedItems = new List<object>();

        // This chest's drops still lying on the floor
        public void Left(List<ItemDrop> into)
        {
            into.Clear();
            for (int i = 0; i < Spawned.Count; i++)
            {
                var d = Spawned[i];
                if (d != null && d.OnFloor && d.Item == spawnedItems[i]) into.Add(d);
            }
        }

        // Builds a chest from primitives under the parent, facing -Z local (toward the room's entrance).
        // Economy (optional) adds Gold and a rarity coin for the run's tier and deaths.
        public static RunChest Create(Transform parent, Vector3 localPosition, LootTableSO table, int drops, Color color,
                                      EconomySettingsSO economy = null, int tier = 1, int deaths = 0)
        {
            var go = new GameObject("Reward Chest");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localRotation = Quaternion.identity;

            var chest = go.AddComponent<RunChest>();
            chest.table = table;
            chest.drops = Mathf.Max(0, drops);
            chest.economy = economy;
            chest.tier = Mathf.Max(1, tier);
            chest.deaths = deaths;

            Part(go.transform, "Body", new Vector3(0f, 0.35f, 0f), new Vector3(1.4f, 0.7f, 0.9f), color, true);

            var hinge = new GameObject("Lid Hinge").transform;
            hinge.SetParent(go.transform, false);
            hinge.localPosition = new Vector3(0f, 0.7f, 0.45f);
            Part(hinge, "Lid", new Vector3(0f, 0.12f, -0.45f), new Vector3(1.46f, 0.24f, 0.96f), color * 0.8f, false);
            chest.lidHinge = hinge;

            var trigger = go.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.center = new Vector3(0f, 0.6f, 0f);
            trigger.size = new Vector3(2.6f, 1.6f, 2.2f);

            var light = new GameObject("Glow").AddComponent<Light>();
            light.transform.SetParent(go.transform, false);
            light.transform.localPosition = new Vector3(0f, 1.4f, -0.6f);
            light.type = LightType.Point;
            light.color = color;
            light.range = 4f;
            light.intensity = 2f;
            return chest;
        }

        private static GameObject Part(Transform parent, string name, Vector3 pos, Vector3 size, Color color, bool solid)
        {
            var p = GameObject.CreatePrimitive(PrimitiveType.Cube);
            p.name = name;
            p.transform.SetParent(parent, false);
            p.transform.localPosition = pos;
            p.transform.localScale = size;
            if (!solid) Destroy(p.GetComponent<Collider>());
            var r = p.GetComponent<Renderer>();
            var block = new MaterialPropertyBlock();
            r.GetPropertyBlock(block);
            block.SetColor(BaseColorId, color);
            block.SetColor(ColorId, color);
            r.SetPropertyBlock(block);
            return p;
        }

        private void OnTriggerEnter(Collider other) { if (other.CompareTag("Player")) Open(); }

        public void Open()
        {
            if (opened) return;
            opened = true;
            openTime = Time.time;
            if (table == null) Debug.LogWarning("[RunChest] No chest loot table; set Chest Loot on the run settings.");
            else
            {
                for (int i = 0; i < drops; i++)
                {
                    float t = drops > 1 ? i / (drops - 1f) : 0.5f;
                    float angle = Mathf.Lerp(-60f, 60f, t);
                    Vector3 local = Quaternion.Euler(0f, angle, 0f) * new Vector3(0f, 0f, -1.8f);
                    var drop = table.SpawnDrop(transform.TransformPoint(local), true);
                    if (drop == null) continue;
                    drop.transform.SetParent(transform.parent, true);
                    Spawned.Add(drop);
                    spawnedItems.Add(drop.Item);
                }
            }
            string coins = Currency();
            Debug.Log($"[RunChest] Opened: {Spawned.Count} drops{coins}.");
        }

        // Gold and the rarity coin as pickups either side of the chest's front; they pull toward the player.
        private string Currency()
        {
            if (economy == null || economy.currencies == null) return "";
            int gold = economy.ChestGold(tier);
            var coin = economy.ChestCoin(table, tier);
            int count = coin != null ? economy.ChestCoins(deaths) : 0;
            Coins(economy.currencies.gold, gold, new Vector3(-0.7f, 0f, -1.1f));
            Coins(coin, count, new Vector3(0.7f, 0f, -1.1f));
            return $", {gold} {(economy.currencies.gold != null ? economy.currencies.gold.DisplayName : "Gold")}" + (count > 0 ? $", {count} {coin.DisplayName}" : "");
        }

        private void Coins(CurrencySO currency, int amount, Vector3 local)
        {
            var c = economy.SpawnCoins(transform.TransformPoint(local), currency, amount);
            if (c != null) c.transform.SetParent(transform.parent, true);
        }

        // Lid swings open over a short moment.
        private void Update()
        {
            if (openTime < 0f || lidHinge == null) return;
            float k = Mathf.Clamp01((Time.time - openTime) / 0.4f);
            lidHinge.localRotation = Quaternion.Euler(110f * k, 0f, 0f);
            if (k >= 1f) openTime = -1f;
        }
    }
}

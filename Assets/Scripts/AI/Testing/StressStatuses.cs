#if UNITY_EDITOR || STATUS_DEBUG
using System.Collections.Generic;
using UnityEngine;
using Combat.AI;
using Combat.Core;
using Combat.Stats;
using Combat.Status;
using Combat.Weapons;

namespace Combat.Testing
{
    // Holds statuses on every enemy for status runs: applied through the held weapon's hit pipeline, kept at full aura, enemies kept alive.
    public class StressStatuses
    {
        private const float HoldInterval = 0.5f;
        // x1000 max health, so ticks can't kill between heals
        private const float ToughBonus = 999f;

        private class Entry
        {
            public StatusSO Status;
            public StatusReceiver Receiver;
            public CombatantHealth Health;
            public ICombatant Victim;
            public StatContainer Stats;
        }

        private readonly List<StatusSO> statuses = new List<StatusSO>();
        private readonly Dictionary<EnemyBrain, Entry> entries = new Dictionary<EnemyBrain, Entry>();
        private readonly object owner = new object();
        private int nextStatus;
        private float nextHold;

        public bool Active => statuses.Count > 0;

        // Each new enemy gets the next status in the list
        public void Begin(IList<StatusSO> list)
        {
            End();
            if (list == null) return;
            foreach (var s in list) if (s != null) statuses.Add(s);
            nextStatus = 0;
            nextHold = 0f;
        }

        public void Tick(WeaponFireController weapon)
        {
            if (!Active || weapon == null || weapon.DamageSource == null) return;
            var source = weapon.DamageSource;
            bool hold = Time.time >= nextHold;
            if (hold) nextHold = Time.time + HoldInterval;

            var list = EnemyBrain.Active;
            for (int i = 0; i < list.Count; i++)
            {
                var b = list[i];
                if (b == null || !b.isActiveAndEnabled) continue;
                if (!entries.TryGetValue(b, out var e)) e = Add(b);
                if (e == null || e.Receiver == null || e.Victim == null || e.Health == null || e.Health.IsDying) continue;

                if (e.Health.CurrentHealth < e.Health.MaxHealth * 0.5f) e.Health.Heal(e.Health.MaxHealth);
                int want = e.Status.AuraMaxStacks;
                var tickType = e.Status.damageType != null ? e.Status.damageType : source.BaseDamageType;
                var victim = e.Victim;
                for (int guard = 0; e.Receiver.Stacks(e.Status) < want && guard < want; guard++)
                    e.Receiver.Apply(e.Status, weapon.Resolver, source.Attacker, source, tickType, source.Faction, 0, 1f,
                                     dmg => victim.TakeDamage(dmg, BodyPart.Torso, tickType));
                if (hold) e.Receiver.Hold(e.Status);
            }
        }

        // Lifts the health bonus and the statuses from every enemy touched
        public void End()
        {
            foreach (var kv in entries)
            {
                var e = kv.Value;
                if (e.Stats != null) e.Stats.RemoveAllFromOwner(owner);
                if (e.Receiver != null) e.Receiver.ClearStatuses();
                if (e.Health != null && !e.Health.IsDying) e.Health.Heal(e.Health.MaxHealth);
            }
            entries.Clear();
            statuses.Clear();
        }

        private Entry Add(EnemyBrain b)
        {
            var e = new Entry
            {
                Status = statuses[nextStatus++ % statuses.Count],
                Receiver = b.GetComponentInChildren<StatusReceiver>(),
                Health = b.GetComponentInChildren<CombatantHealth>(),
            };
            var cs = b.GetComponentInChildren<CombatantStats>();
            e.Victim = cs;
            e.Stats = cs != null ? cs.Container : null;
            if (e.Stats != null && e.Health != null && e.Health.MaxHealthStat != null)
            {
                e.Stats.AddModifier(new StatModifier(e.Health.MaxHealthStat, StatResolver.MULTIPLICATIVE, ToughBonus), owner);
                e.Health.Heal(e.Health.MaxHealth);
            }
            entries[b] = e;
            return e;
        }
    }
}
#endif

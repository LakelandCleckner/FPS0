using System.Collections.Generic;
using UnityEngine;

namespace Combat.AI
{
    public enum AttackKind { Ranged }

    // Limits how many enemies shoot at one target at once; melee has no limit. A holder keeps its token while engaged and
    // gives it back when it dies, despawns, loses the target or breaks off (e.g. to take cover).
    public static class AttackTokens
    {
        public const int Unlimited = -1;
        public const int DefaultRangedBudget = Unlimited;

        private class Pool
        {
            public int Budget;
            public readonly HashSet<object> Holders = new HashSet<object>();
            // Everyone who asked and got none, and when each last had one
            public readonly Dictionary<object, Ask> Waiting = new Dictionary<object, Ask>();
            public readonly Dictionary<object, float> LastHeld = new Dictionary<object, float>();

            public void Return(object holder)
            {
                if (Holders.Remove(holder)) LastHeld[holder] = Time.time;
            }

            public void Forget(object holder)
            {
                Holders.Remove(holder);
                Waiting.Remove(holder);
                LastHeld.Remove(holder);
            }
        }

        private struct Ask
        {
            public float At;
            public float Rank;   // lowest goes first
        }

        private static readonly Dictionary<(Transform, AttackKind), Pool> pools = new Dictionary<(Transform, AttackKind), Pool>();

        // Asks older than this no longer count as waiting (s)
        private const float AskLife = 0.3f;
        // How much later in line an enemy without a clear shot stands (s)
        private const float NoShotDelay = 2f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => pools.Clear();

        // Negative = unlimited
        public static void SetBudget(Transform target, AttackKind kind, int budget)
        {
            if (target != null) Get(target, kind).Budget = budget < 0 ? Unlimited : budget;
        }

        public static int Budget(Transform target, AttackKind kind)
            => target != null ? Get(target, kind).Budget : DefaultRangedBudget;

        public static bool Holds(Transform target, object holder, AttackKind kind)
            => target != null && pools.TryGetValue((target, kind), out var p) && p.Holders.Contains(holder);

        // With a limit, whoever has gone longest without a token goes first; a clear shot and a head start (s) count in its favour.
        public static bool TryAcquire(Transform target, object holder, AttackKind kind, bool clearShot = true, float headStart = 0f)
        {
            if (target == null || holder == null) return false;
            var p = Get(target, kind);
            if (p.Holders.Contains(holder)) return true;
            if (p.Budget != Unlimited && !MyTurn(p, holder, clearShot, headStart)) return false;
            p.Waiting.Remove(holder);
            p.Holders.Add(holder);
            return true;
        }

        // A token is free and nobody ahead in line wants it
        private static bool MyTurn(Pool p, object holder, bool clearShot, float headStart)
        {
            float now = Time.time;
            p.LastHeld.TryGetValue(holder, out float rank);
            if (!clearShot) rank += NoShotDelay;
            rank -= headStart;
            p.Waiting[holder] = new Ask { At = now, Rank = rank };

            int free = p.Budget - p.Holders.Count;
            if (free <= 0) return false;
            int ahead = 0;
            foreach (var kv in p.Waiting)
                if (kv.Key != holder && now - kv.Value.At <= AskLife && kv.Value.Rank < rank && ++ahead >= free) return false;
            return true;
        }

        public static void Release(Transform target, object holder, AttackKind kind)
        {
            if (target != null && pools.TryGetValue((target, kind), out var p)) p.Return(holder);
        }

        // Drops every token this holder has, on any target and kind.
        public static void ReleaseAll(object holder)
        {
            foreach (var p in pools.Values) p.Forget(holder);
        }

        public static int InUse(Transform target, AttackKind kind)
            => target != null && pools.TryGetValue((target, kind), out var p) ? p.Holders.Count : 0;

        private static Pool Get(Transform target, AttackKind kind)
        {
            if (!pools.TryGetValue((target, kind), out var p))
                pools[(target, kind)] = p = new Pool { Budget = DefaultRangedBudget };
            return p;
        }
    }
}

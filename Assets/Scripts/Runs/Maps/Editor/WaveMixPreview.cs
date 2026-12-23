using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;
using Combat.AI;
using Combat.Enemies;

namespace Combat.Runs.EditorTools
{
    // What the waves send at any tier, worked out from the wave settings without playing.
    [System.Serializable]
    public class WaveMixPreview
    {
        private struct Row
        {
            public string Squad, Members, Share;
            public bool Comes;
        }

        [SerializeField] private int tier = 1;
        [SerializeField] private bool open = true;

        private readonly List<Row> rows = new List<Row>();
        private readonly List<EnemyModifierSO> layers = new List<EnemyModifierSO>();
        private readonly float[] ranks = new float[System.Enum.GetValues(typeof(EnemyRank)).Length];
        private float gunners;
        private string rankText = "";
        private bool any;

        public void Draw(WaveSettingsSO waves, MapSO map)
        {
            open = EditorGUILayout.Foldout(open, "Mix preview", true);
            if (!open) return;
            tier = Mathf.Max(1, EditorGUILayout.IntField(new GUIContent("Preview tier", "Only this preview; a running map keeps its own tier."), tier));
            if (Event.current.type == EventType.Layout) Build(waves, map);

            EditorGUILayout.LabelField("Alive near you", $"{waves.AliveTarget(tier)}, never more than {waves.maxAlive} in all");
            if (!any) EditorGUILayout.HelpBox("No squad comes at this tier.", MessageType.Warning);
            else
            {
                EditorGUILayout.LabelField("Ranks", rankText);
                EditorGUILayout.LabelField("Gunners", Percent(gunners) + " of enemies");
            }
            foreach (var r in rows)
            {
                using (new EditorGUI.DisabledScope(!r.Comes))
                {
                    EditorGUILayout.LabelField(r.Squad, r.Share);
                    using (new EditorGUI.IndentLevelScope()) EditorGUILayout.LabelField(r.Members, EditorStyles.miniLabel);
                }
            }
        }

        private void Build(WaveSettingsSO waves, MapSO map)
        {
            rows.Clear();
            System.Array.Clear(ranks, 0, ranks.Length);
            gunners = 0f;
            int target = waves.AliveTarget(tier);
            var mapSquads = waves.MapEntries(map != null ? map.squads : null);

            float squads = 0f, enemies = 0f;
            foreach (var e in waves.Mix(mapSquads))
            {
                if (!Comes(e, target)) continue;
                squads += e.weight;
                enemies += e.weight * e.Size;
            }
            any = squads > 0f;

            foreach (var e in waves.Mix(mapSquads))
            {
                if (e.squad == null) continue;
                bool comes = Comes(e, target);
                rows.Add(new Row
                {
                    Squad = e.squad.Label + (mapSquads.Contains(e) ? " (this map)" : ""),
                    Members = Members(e.squad),
                    Comes = comes,
                    Share = comes ? $"{Percent(e.weight / squads)} of squads, {Percent(e.weight * e.Size / enemies)} of enemies" : WhyNot(e)
                });
                if (comes) AddMembers(waves, e, e.weight / enemies);
            }

            var sb = new StringBuilder();
            for (int i = 0; i < ranks.Length; i++)
            {
                if (ranks[i] <= 0f) continue;
                if (sb.Length > 0) sb.Append(", ");
                sb.Append(Percent(ranks[i])).Append(' ').Append((EnemyRank)i);
            }
            rankText = sb.ToString();
        }

        private bool Comes(WaveSettingsSO.SquadEntry e, int target) => e.ComesAt(tier) && e.Size <= target;

        private string WhyNot(WaveSettingsSO.SquadEntry e)
        {
            if (e.Size == 0) return "never: no weight or no enemies";
            if (tier < e.fromTier) return $"from tier {e.fromTier}";
            if (!e.ComesAt(tier)) return $"only until tier {e.toTier}";
            return "never: bigger than the alive number";
        }

        // Each member's share of all enemies, split over the ranks it can come as.
        private void AddMembers(WaveSettingsSO waves, WaveSettingsSO.SquadEntry e, float share)
        {
            foreach (var m in e.squad.members)
            {
                if (!m.IsSet) continue;
                float part = share * Mathf.Max(1, m.count);
                var def = m.Def;
                if (Shoots(def)) gunners += part;

                int rank = (int)def.Rank;
                float left = 1f;
                if (e.rollRanks)
                    foreach (var r in waves.rankRolls)
                    {
                        if (r.layer == null) continue;
                        float chance = Mathf.Min(left, waves.RankChance(r, tier));
                        ranks[Mathf.Max(rank, (int)r.layer.raiseRankTo)] += part * chance;
                        left -= chance;
                    }
                ranks[rank] += part * left;
            }
        }

        // The last layer with a behaviour wins over the archetype's own.
        private bool Shoots(EnemySpawnDef def)
        {
            var profile = def.Archetype.behaviourProfile;
            def.CollectLayers(layers);
            foreach (var l in layers) if (l.behaviourProfile != null) profile = l.behaviourProfile;
            return profile != null && profile.ranged;
        }

        private static string Members(EnemySquadSO squad)
        {
            var sb = new StringBuilder();
            foreach (var m in squad.members)
            {
                if (!m.IsSet) continue;
                if (sb.Length > 0) sb.Append(", ");
                sb.Append(Mathf.Max(1, m.count)).Append(' ').Append(m.Def.DisplayName);
            }
            return sb.ToString();
        }

        private static string Percent(float share) => (share * 100f).ToString(share < 0.1f ? "0.#" : "0") + "%";
    }
}

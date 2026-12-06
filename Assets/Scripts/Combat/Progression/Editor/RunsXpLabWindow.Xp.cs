using UnityEditor;
using UnityEngine;
using Combat.Enemies;
using Combat.Loadout;
using Combat.Weapons;
using static Combat.Progression.EditorTools.LabGui;

namespace Combat.Progression.EditorTools
{
    // XP tab: kill XP settings, XP type curves, a simulated kill, and play-mode XP readouts and grants.
    public partial class RunsXpLabWindow
    {
        private XpSettingsSO xpSettings;
        private SerializedObject xpSettingsSo;
        private int xpTypeTab;
        private int xpStep = 10, xpTo = 100;
        private EnemyRank simRank = EnemyRank.Minor;
        private int simXpTier = 1, simPlayerLevel = 1, simItemLevel = 1;
        private float grantXp = 1000f;

        private void XpTab()
        {
            if (xpSettings == null)
            {
                var live = Application.isPlaying ? Object.FindFirstObjectByType<PlayerXp>() : null;
                xpSettings = live != null && live.Settings != null ? live.Settings : AssetDatabase.LoadAssetAtPath<XpSettingsSO>(XpSettingsPath);
                xpSettingsSo = xpSettings != null ? new SerializedObject(xpSettings) : null;
            }
            if (xpSettings == null) { EditorGUILayout.HelpBox("No XP settings. Run FPS0/Progression/Setup XP.", MessageType.Warning); return; }

            EditorGUILayout.LabelField("Kill XP", EditorStyles.boldLabel);
            xpSettingsSo.Update();
            foreach (var p in new[] { "baseKillXp", "tierGrowth", "gapBonusPerTier", "aboveTierFactor", "attributePointsPerLevel", "talentPointsPerLevel", "softCap" })
                EditorGUILayout.PropertyField(xpSettingsSo.FindProperty(p));
            EditorGUILayout.PropertyField(xpSettingsSo.FindProperty("rankMultipliers"), new GUIContent("Rank multipliers (Minor..Boss)"), true);
            xpSettingsSo.ApplyModifiedProperties();

            var types = new[] { xpSettings.player, xpSettings.item, xpSettings.mastery };
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Curves", EditorStyles.boldLabel);
            xpTypeTab = GUILayout.Toolbar(xpTypeTab, new[] { "Player", "Item", "Mastery" });
            var type = types[xpTypeTab];
            if (type == null) { EditorGUILayout.HelpBox("This XP type isn't linked on the settings.", MessageType.Warning); return; }
            var typeSo = new SerializedObject(type);
            typeSo.Update();
            foreach (var p in new[] { "baseXp", "growth", "ramp", "maxLevel", "killShare" })
                EditorGUILayout.PropertyField(typeSo.FindProperty(p));
            typeSo.ApplyModifiedProperties();

            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel("Levels");
                xpTo = Mathf.Max(1, EditorGUILayout.IntField(xpTo, GUILayout.Width(60)));
                GUILayout.Label("step", GUILayout.Width(30));
                xpStep = Mathf.Max(1, EditorGUILayout.IntField(xpStep, GUILayout.Width(40)));
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("Level", EditorStyles.miniBoldLabel, GUILayout.Width(60));
                GUILayout.Label("XP to next", EditorStyles.miniBoldLabel, GUILayout.Width(100));
                GUILayout.Label("Total XP", EditorStyles.miniBoldLabel, GUILayout.Width(100));
                GUILayout.Label("Minor kills at tier = level", EditorStyles.miniBoldLabel);
            }
            float total = 0f;
            int last = type.maxLevel > 0 ? Mathf.Min(xpTo, type.maxLevel) : xpTo;
            for (int l = 1; l <= last; l++)
            {
                float need = type.Needed(l);
                if (l == 1 || l % xpStep == 0 || l == last)
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        float kill = xpSettings.KillXp(EnemyRank.Minor, l) * type.killShare;
                        GUILayout.Label(l.ToString(), GUILayout.Width(60));
                        GUILayout.Label(type.IsCapped(l) ? "max" : Short(need), GUILayout.Width(100));
                        GUILayout.Label(Short(total), GUILayout.Width(100));
                        GUILayout.Label(type.IsCapped(l) || kill <= 0f ? "-" : (need / kill).ToString("0.#"));
                    }
                total += need;
            }

            SimulateKill(types);
            LiveXp();
        }

        // One kill's XP to each track and the kills each needs for its next level.
        private void SimulateKill(XpTypeSO[] types)
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Simulate a kill", EditorStyles.boldLabel);
            simRank = (EnemyRank)EditorGUILayout.EnumPopup("Rank", simRank);
            simXpTier = Mathf.Max(1, EditorGUILayout.IntField("Tier", simXpTier));
            simPlayerLevel = Mathf.Max(1, EditorGUILayout.IntField("Player level", simPlayerLevel));
            simItemLevel = Mathf.Max(1, EditorGUILayout.IntField("Item level", simItemLevel));

            float kill = xpSettings.KillXp(simRank, simXpTier);
            float gap = xpSettings.GapFactor(simItemLevel, simXpTier);
            Line("Player", types[0], kill, simPlayerLevel, 1f);
            Line("Item", types[1], kill, simItemLevel, gap);
            Line("Mastery", types[2], kill, simPlayerLevel, 1f);
            EditorGUILayout.HelpBox($"Kill XP {Short(kill)}. Item gap factor x{gap:0.##}. Mastery uses the player level field as its level.", MessageType.None);
        }

        private static void Line(string label, XpTypeSO type, float kill, int level, float factor)
        {
            if (type == null) return;
            float xp = kill * type.killShare * factor;
            string kills = type.IsCapped(level) ? "max level" : xp > 0f ? $"{Mathf.CeilToInt(type.Needed(level) / xp)} kills to next level" : "no XP";
            EditorGUILayout.LabelField(label, $"+{Short(xp)} XP   {kills}");
        }

        private void LiveXp()
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Live", EditorStyles.boldLabel);
            if (!Application.isPlaying) { EditorGUILayout.HelpBox("Enter play mode to see and grant XP.", MessageType.None); return; }
            var px = Object.FindFirstObjectByType<PlayerXp>();
            if (px == null || px.Player == null) { EditorGUILayout.HelpBox("No PlayerXp in the scene.", MessageType.Warning); return; }

            var t = px.Player;
            EditorGUILayout.LabelField("Player", $"Level {t.Level}   {Short(t.Xp)} / {Short(t.Needed)} XP   unspent attribute {px.AttributePoints}, talent {px.TalentPoints}, non-combat {px.NonCombatPoints}");
            float kill = xpSettings.KillXp(simRank, Tier.Current) * (xpSettings.player != null ? xpSettings.player.killShare : 1f);
            if (kill > 0f) EditorGUILayout.LabelField("", $"~{Mathf.CeilToInt((t.Needed - t.Xp) / kill)} {simRank} kills to next level at tier {Tier.Current}");

            var held = Object.FindFirstObjectByType<WeaponLoadout>();
            var source = held != null && held.Active != null ? held.Active.DamageSource : null;
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button($"Kill ({simRank}, tier {Tier.Current})")) px.GrantKill(simRank, Tier.Current, source);
                if (GUILayout.Button("+1 level")) px.GrantLevels(1);
                if (GUILayout.Button("+10 levels")) px.GrantLevels(10);
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                grantXp = EditorGUILayout.FloatField("Add XP", grantXp);
                if (GUILayout.Button("Add", GUILayout.Width(60))) px.AddXp(grantXp);
            }

            var gun = source != null ? source.Instance : null;
            if (gun != null && xpSettings.item != null)
                EditorGUILayout.LabelField("Held gun", $"{gun.Definition.name}  Lv {gun.ItemLevel}   {Short(gun.ItemXp)} / {Short(xpSettings.item.Needed(gun.ItemLevel))} XP");

            var gear = px.GetComponent<GearXp>();
            if (gear == null) return;
            foreach (var m in gear.MasteryTracks)
                if (m != null && m.archetype != null && m.track != null)
                    EditorGUILayout.LabelField(m.archetype.name + " mastery", $"Level {m.track.Level}   {Short(m.track.Xp)} / {Short(m.track.Needed)} XP");
        }
    }
}

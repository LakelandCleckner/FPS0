using UnityEngine;
using Combat.Core;
using Combat.Info;
using Combat.Loading;

namespace Combat.Enemies
{
    // A recharging shield layer an enemy modifier can grant.
    [CreateAssetMenu(fileName = "EnemyShield", menuName = "Combat/Enemies/Enemy Shield")]
    public class EnemyShieldSO : ScriptableObject, IDescribable
    {
        [Tooltip("Shield element. Also sets the bar and break colour.")]
        public DamageTypeSO element;
        [Tooltip("Shield size as a fraction of max health.")]
        [Min(0f)] public float percentOfMaxHealth = 0.5f;

        [Header("Damage taken")]
        [Tooltip("Multiplier for damage of the shield's element.")]
        [Min(0f)] public float matchingMultiplier = 2f;
        [Tooltip("Multiplier for every other damage type.")]
        [Min(0f)] public float otherMultiplier = 1f;

        [Header("Recharge")]
        [Tooltip("Seconds without shield damage before it refills. 0 = never refills.")]
        [Min(0f)] public float rechargeDelay = 4f;
        [Tooltip("Seconds to refill from empty.")]
        [Min(0.01f)] public float rechargeTime = 2f;

        [Header("Break")]
        [Tooltip("Fires where the shield breaks, e.g. a blast that hurts nearby enemies.")]
        public EnemyDeathEffectSO breakEffect;
        [Tooltip("Only fire the break effect when the matching element breaks it.")]
        public bool breakEffectOnlyOnMatch = true;
        [Tooltip("Used when there's no element.")]
        public Color fallbackColor = new Color(0.4f, 0.8f, 1f, 1f);

        [Header("VFX")]
        [Tooltip("Shell around the body (FPS0/Art/Build Shield VFX). Empty = no shell.")]
        public GameObject shellVfx;
        [Tooltip("Gap between the body and the shell (m).")]
        [Min(0f)] public float shellPadding = 0.25f;
        [Tooltip("Shells made ahead of time per tint, the first time a shield of this kind is set up. 0 = none.")]
        [Min(0)] public int shellPrewarm = 128;
        [Tooltip("Plays where a shot hits the shield.")]
        public GameObject hitVfx;
        [Min(0.05f)] public float hitVfxLifetime = 1f;
        [Min(0.01f)] public float hitVfxScale = 0.5f;
        [Tooltip("Fewest seconds between hit effects.")]
        [Min(0f)] public float hitVfxInterval = 0.08f;
        [Tooltip("Hit effects made ahead of time per tint, the first time a shield of this kind is set up. 0 = none.")]
        [Min(0)] public int hitVfxPrewarm = 256;
        [Tooltip("Tint the shell, hits and pop to the shield colour.")]
        public bool tintVfx = true;
        [Tooltip("Also tint white and grey parts.")]
        public bool colorizeVfx = false;
        [Tooltip("Below this fill the shell flickers at random, more as it drops. 0 = never.")]
        [Range(0f, 1f)] public float flickerBelow = 0.25f;

        public Color Color => element != null ? element.color : fallbackColor;

        // Shells, hit effects and the break effect. Carriers = enemies wearing this shield, one shell each.
        public void AddWarmup(WarmupPlan plan, DamageTypeSO enemyElement, int carriers)
        {
            Color tint = tintVfx ? Color : Color.clear;
            plan.AddVfx("Shields", shellVfx, tint, shellPrewarm, colorizeVfx, carriers);
            plan.AddVfx("Shield hits", hitVfx, tint, hitVfxPrewarm, colorizeVfx);
            if (breakEffect != null) breakEffect.AddWarmup(plan, enemyElement);
        }

        public void Describe(Describer d)
        {
            if (element != null) d.Element(element).Add(" ");
            d.Keyword("shield", "shield").Add(" worth ").Percent(percentOfMaxHealth, "size").Add(" of max health.");
            if (element != null) d.Next().Add("Takes ").Num("x" + Describer.Trim(matchingMultiplier), "matching").Add(" damage from ").Element(element)
                                         .Add(", ").Num("x" + Describer.Trim(otherMultiplier), "other").Add(" from everything else.");
            if (rechargeDelay > 0f) d.Next().Add("Refills after ").Seconds(rechargeDelay, "delay").Add(" without damage, over ").Seconds(rechargeTime, "refill").Add(".");
            else d.Next().Add("Never refills.");
            if (breakEffect != null)
            {
                d.Next();
                breakEffect.DescribeAs(d, breakEffectOnlyOnMatch && element != null ? "Broken with its element: " : "When broken: ");
            }
        }
    }
}

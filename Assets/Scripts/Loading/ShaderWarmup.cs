using UnityEngine;

namespace Combat.Loading
{
    // Warms the recorded shader variant list behind the loading screen, once per session.
    public static class ShaderWarmup
    {
        // Saved by Performance Live's Save tracked shader variants button
        public const string ResourcePath = "Warmup/ShaderVariants";
        public const string AssetPath = "Assets/Resources/" + ResourcePath + ".shadervariants";
        // Variants compiled per warm-up item, so the bar keeps moving
        private const int VariantsPerItem = 8;

        private static bool warmed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => warmed = false;

        // Null when there is no list or it is already warm
        public static WarmupPlan.Step Step()
        {
            if (warmed) return null;
            var list = Resources.Load<ShaderVariantCollection>(ResourcePath);
            if (list == null || list.variantCount == 0) return null;

            int total = Mathf.CeilToInt(list.variantCount / (float)VariantsPerItem);
            return new WarmupPlan.Step
            {
                Label = $"Shaders ({list.variantCount} variants)",
                Total = total,
                Cost = 2f,
                Make = i =>
                {
                    if (warmed) return;
                    if (list.WarmUpProgressively(VariantsPerItem) || i == total - 1) warmed = true;
                }
            };
        }
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace Combat.Loading.EditorTools
{
    // The keywords the game never uses. When a build compiles shaders, any variant that turns on one of these
    // keywords is left out of the build (see ShaderVariantStripping). Only the first list asset found is used.
    [CreateAssetMenu(menuName = "FPS0/Shader Variant Stripping List", fileName = "ShaderVariantStrippingList")]
    public class ShaderVariantStrippingList : ScriptableObject
    {
        [Tooltip("Turn off to build with every variant, for example to check whether stripping caused a missing shader.")]
        public bool stripListedKeywords = true;

        [Tooltip("Variants that turn on any of these keywords are left out of builds. Names are matched exactly.")]
        public List<string> keywords = new List<string>(DefaultKeywords);

        [Tooltip("Writes StrippedShaderVariants.txt next to the built game, listing what was left out.")]
        public bool writeStrippedLog = true;

        // Features the game doesn't use (decided 2026-12-16): baked lighting, fog, light cookies,
        // light layers, level of detail cross fade.
        public static readonly string[] DefaultKeywords =
        {
            // Baked lighting
            "LIGHTMAP_ON", "DIRLIGHTMAP_COMBINED", "DYNAMICLIGHTMAP_ON", "LIGHTMAP_SHADOW_MIXING", "SHADOWS_SHADOWMASK",
            // Fog
            "FOG_LINEAR", "FOG_EXP", "FOG_EXP2",
            // Light cookies
            "_LIGHT_COOKIES",
            // Light layers
            "_LIGHT_LAYERS",
            // Level of detail cross fade
            "LOD_FADE_CROSSFADE",
        };

        private void Reset() => keywords = new List<string>(DefaultKeywords);
    }
}

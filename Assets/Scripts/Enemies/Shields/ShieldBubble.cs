using UnityEngine;
using Combat.Effects;

namespace Combat.Enemies
{
    // One layer of a mesh shield bubble (FPS0/ShieldBubble): restarts its fade when the shell appears and takes the shield's tint.
    [RequireComponent(typeof(MeshRenderer))]
    public class ShieldBubble : MonoBehaviour, IVfxTinted
    {
        private static readonly int StartTimeId = Shader.PropertyToID("_StartTime");
        private static readonly int ParticleColorId = Shader.PropertyToID("_ParticleColor");
        private static readonly int CustomColorId = Shader.PropertyToID("_CustomColor");
        private static MaterialPropertyBlock block;

        private MeshRenderer rend;

        private void OnEnable()
        {
            Read();
            block.SetFloat(StartTimeId, Time.time);
            rend.SetPropertyBlock(block, 0);
        }

        // Vectors, not colours, so HDR values reach the shader unconverted
        public void SetTint(System.Func<Color, Color> tint)
        {
            Read();
            var m = rend.sharedMaterial;
            if (m == null) return;
            block.SetVector(ParticleColorId, tint(m.GetVector(ParticleColorId)));
            block.SetVector(CustomColorId, tint(m.GetVector(CustomColorId)));
            rend.SetPropertyBlock(block, 0);
        }

        private void Read()
        {
            if (rend == null) rend = GetComponent<MeshRenderer>();
            block ??= new MaterialPropertyBlock();
            rend.GetPropertyBlock(block, 0);
        }
    }
}

using UnityEngine;

namespace Combat.Effects
{
    // One mesh layer of an effect (FPS0/MeshVfx): restarts when the effect appears, hides once spent and takes the effect's tint.
    [RequireComponent(typeof(MeshRenderer))]
    public class MeshVfx : MonoBehaviour, IVfxTinted
    {
        [Tooltip("Seconds until a one-shot layer is spent and stops drawing. 0 = loops.")]
        [Min(0f)] public float life;

        private static readonly int StartTimeId = Shader.PropertyToID("_StartTime");
        private static readonly int SeedId = Shader.PropertyToID("_Seed");
        private static readonly int ParticleColorId = Shader.PropertyToID("_ParticleColor");
        private static readonly int CustomColorId = Shader.PropertyToID("_CustomColor");
        private static MaterialPropertyBlock block;

        private MeshRenderer rend;
        private float hideAt;

        private void OnEnable()
        {
            Read();
            block.SetFloat(StartTimeId, Time.time);
            block.SetFloat(SeedId, Random.value);
            rend.SetPropertyBlock(block, 0);
            if (life <= 0f) return;
            hideAt = Time.time + life;
            rend.enabled = true;
        }

        private void Update()
        {
            if (life > 0f && rend.enabled && Time.time >= hideAt) rend.enabled = false;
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

        // How strongly a one-shot layer shows, 1 = as made.
        public void SetStrength(float share)
        {
            if (life <= 0f) return;
            Read();
            var m = rend.sharedMaterial;
            if (m == null) return;
            Vector4 made = m.GetVector(ParticleColorId);
            Vector4 color = block.HasVector(ParticleColorId) ? block.GetVector(ParticleColorId) : made;
            color.w = made.w * share;
            block.SetVector(ParticleColorId, color);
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

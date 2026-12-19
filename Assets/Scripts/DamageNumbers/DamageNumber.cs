using UnityEngine;
using TMPro;

namespace Combat.Feedback
{
    // One floating damage number. Size, lifetime, and rise speed are all set at
    // spawn (locked, never resizes) so bigger hits are larger, linger longer,
    // and hang near the enemy by rising slower. Font, style (bold/italic), and
    // color gradient come from the damage type's 2x2 (crit x debuff) state.
    // Pure presentation, holds no combat state. Moved and faded by the pool.
    [RequireComponent(typeof(TextMeshPro))]
    public class DamageNumber : MonoBehaviour
    {
        // Longest text a number normally shows
        private const string WidestText = "888,888";

        private TextMeshPro text;
        private float lifetime;
        private float age;
        private Vector3 velocity;
        // Vertex colors as built, per sub-mesh; the fade scales their alpha
        private Color32[][] baseColors = new Color32[0][];
        private float appliedAlpha;

        private void Awake()
        {
            text = GetComponent<TextMeshPro>();
        }

        // Called once when made: sizes the text buffers so the first showing allocates nothing for them
        public void Prepare()
        {
            // Numbers never change scale, so TMP can skip its per-frame check
            text.isTextObjectScaleStatic = true;
            text.text = WidestText;
            text.ForceMeshUpdate(true);
            SaveBaseColors();
        }

        // Called by the pool when handed out. Sets everything for one showing.
        public void Activate(
            Vector3 worldPos,
            Quaternion facing,
            string content,
            VertexGradient gradient,
            TMP_FontAsset font,
            FontStyles style,
            float lifetime,
            float riseSpeed,
            float horizontalDrift,
            float fontSize)
        {
            this.lifetime = Mathf.Max(0.05f, lifetime);

            age = 0f;
            transform.SetPositionAndRotation(worldPos, facing);

            text.text = content;
            text.fontSize = fontSize;
            if (font != null) text.font = font;
            text.fontStyle = style;

            // color comes from the type's gradient for this crit/debuff state
            text.enableVertexGradient = true;
            text.colorGradient = gradient;
            text.alpha = 1f;

            // up + a random left/right drift so rapid numbers fan out
            float drift = Random.Range(-horizontalDrift, horizontalDrift);
            velocity = new Vector3(drift, riseSpeed, 0f);

            gameObject.SetActive(true);

            // Mesh built once here; the fade only rewrites vertex alpha, so TMP never re-lays the text
            text.ForceMeshUpdate();
            SaveBaseColors();
            appliedAlpha = 1f;
        }

        // One frame of movement and fade, called by the pool. False when its time is up.
        public bool Tick(float dt, Quaternion facing)
        {
            age += dt;
            if (age >= lifetime) return false;

            transform.SetPositionAndRotation(transform.position + velocity * dt, facing);

            // fade out over the back half of life (overall alpha; gradient kept)
            float t = age / lifetime;
            float alpha = t < 0.5f ? 1f : Mathf.InverseLerp(1f, 0.5f, t);
            if (!Mathf.Approximately(alpha, appliedAlpha))
            {
                ApplyAlpha(alpha);
                appliedAlpha = alpha;
            }
            return true;
        }

        private void SaveBaseColors()
        {
            var meshes = text.textInfo.meshInfo;
            if (baseColors.Length < meshes.Length) System.Array.Resize(ref baseColors, meshes.Length);
            for (int m = 0; m < meshes.Length; m++)
            {
                int n = meshes[m].vertexCount;
                if (baseColors[m] == null || baseColors[m].Length < n) baseColors[m] = new Color32[n];
                if (n > 0) System.Array.Copy(meshes[m].colors32, baseColors[m], n);
            }
        }

        private void ApplyAlpha(float alpha)
        {
            var meshes = text.textInfo.meshInfo;
            int count = Mathf.Min(meshes.Length, baseColors.Length);
            for (int m = 0; m < count; m++)
            {
                var src = baseColors[m];
                var dst = meshes[m].colors32;
                if (src == null || dst == null) continue;
                int n = Mathf.Min(meshes[m].vertexCount, Mathf.Min(src.Length, dst.Length));
                for (int i = 0; i < n; i++)
                {
                    var c = src[i];
                    c.a = (byte)(c.a * alpha);
                    dst[i] = c;
                }
            }
            text.UpdateVertexData(TMP_VertexDataUpdateFlags.Colors32);
        }
    }
}
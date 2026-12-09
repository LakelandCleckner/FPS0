using UnityEngine;
using TMPro;

namespace Combat.Feedback
{
    // One floating damage number. Size, lifetime, and rise speed are all set at
    // spawn (locked, never resizes) so bigger hits are larger, linger longer,
    // and hang near the enemy by rising slower. Font, style (bold/italic), and
    // color gradient come from the damage type's 2x2 (crit x debuff) state.
    // Pure presentation — holds no combat state.
    [RequireComponent(typeof(TextMeshPro))]
    public class DamageNumber : MonoBehaviour
    {
        private TextMeshPro text;
        private DamageNumberPool pool;
        private float lifetime;
        private float age;
        private Vector3 velocity;
        private float baseAlpha = 1f;
        private Camera cam;
        // Vertex colors as built, per sub-mesh; the fade scales their alpha
        private Color32[][] baseColors = new Color32[0][];
        private float appliedAlpha;

        private void Awake()
        {
            text = GetComponent<TextMeshPro>();
        }

        // Called by the pool when handed out. Sets everything for one showing.
        public void Activate(
            DamageNumberPool pool,
            Vector3 worldPos,
            string content,
            VertexGradient gradient,
            TMP_FontAsset font,
            FontStyles style,
            float lifetime,
            float riseSpeed,
            float horizontalDrift,
            float fontSize)
        {
            this.pool = pool;
            this.lifetime = Mathf.Max(0.05f, lifetime);

            age = 0f;
            transform.position = worldPos;

            text.text = content;
            text.fontSize = fontSize;
            if (font != null) text.font = font;
            text.fontStyle = style;

            // color comes from the type's gradient for this crit/debuff state
            text.enableVertexGradient = true;
            text.colorGradient = gradient;
            text.alpha = 1f;
            baseAlpha = 1f;

            // up + a random left/right drift so rapid numbers fan out
            float drift = Random.Range(-horizontalDrift, horizontalDrift);
            velocity = new Vector3(drift, riseSpeed, 0f);

            cam = Camera.main;
            gameObject.SetActive(true);

            // Mesh built once here; the fade only rewrites vertex alpha, so TMP never re-lays the text
            text.ForceMeshUpdate();
            SaveBaseColors();
            appliedAlpha = 1f;
        }

        private void Update()
        {
            age += Time.deltaTime;
            if (age >= lifetime)
            {
                ReturnToPool();
                return;
            }

            // move
            transform.position += velocity * Time.deltaTime;

            // fade out over the back half of life (overall alpha; gradient kept)
            float t = age / lifetime;
            float alpha = t < 0.5f ? 1f : Mathf.InverseLerp(1f, 0.5f, t);
            alpha *= baseAlpha;
            if (!Mathf.Approximately(alpha, appliedAlpha))
            {
                ApplyAlpha(alpha);
                appliedAlpha = alpha;
            }

            // billboard
            if (cam != null)
                transform.forward = cam.transform.forward;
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

        private void ReturnToPool()
        {
            gameObject.SetActive(false);
            if (pool != null) pool.Return(this);
        }
    }
}
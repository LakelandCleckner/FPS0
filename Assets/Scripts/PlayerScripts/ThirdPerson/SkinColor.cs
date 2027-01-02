using System.Collections.Generic;
using UnityEngine;

// Skin of any color on a body or arms model. The top half of their color pictures is one skin color with its shading and the
// bottom half flat colors, so a picture can be made again for another skin while clothes keep theirs
public static class SkinColor
{
    private const int Side = 128, SkinRows = 64;
    private const int Near = 4;    // flat colors this close to the skin or the nails are skin too (of 255)

    // What the skin color is multiplied by, in linear light
    private static readonly Vector3 Blush = new Vector3(0.9662f, 0.6358f, 0.6402f), Shade = new Vector3(0.4697f, 0.3722f, 0.3464f);
    private static readonly Vector3 Palm = new Vector3(1.1667f, 1.3334f, 1.5654f), Nail = new Vector3(1.3758f, 1.745f, 2.6457f);

    // Real skin from the lightest to the darkest
    private static readonly Color32[] Tones =
    {
        new Color32(247, 220, 203, 255), new Color32(235, 191, 159, 255), new Color32(207, 154, 110, 255),
        new Color32(160, 106, 68, 255), new Color32(111, 66, 41, 255), new Color32(64, 38, 26, 255)
    };

    private sealed class Picture
    {
        public Color32[] Pixels;   // from the bottom row up
        public Color32 Skin;
    }

    private static readonly Dictionary<Texture, Picture> pictures = new Dictionary<Texture, Picture>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Forget() => pictures.Clear();

    // tone 0 = light, 1 = dark; warmth 0 = pink, 1 = golden
    public static Color32 Natural(float tone, float warmth)
    {
        float at = Mathf.Clamp01(tone) * (Tones.Length - 1);
        int i = Mathf.Min((int)at, Tones.Length - 2);
        Color c = Color.Lerp(Tones[i], Tones[i + 1], at - i);
        float k = Mathf.Clamp01(warmth) * 2f - 1f;
        var by = k > 0f ? new Vector3(0.01f, 0.012f, -0.085f) * k : new Vector3(0f, 0.03f, -0.045f) * k;
        return new Color(Mathf.Clamp01(c.r * (1f + by.x)), Mathf.Clamp01(c.g * (1f + by.y)), Mathf.Clamp01(c.b * (1f + by.z)), 1f);
    }

    // The closest the two sliders get to this color
    public static void Closest(Color32 skin, out float tone, out float warmth)
    {
        tone = warmth = 0.5f;
        int best = int.MaxValue;
        for (int t = 0; t <= 50; t++)
            for (int w = 0; w <= 10; w++)
            {
                var c = Natural(t / 50f, w / 10f);
                int r = c.r - skin.r, g = c.g - skin.g, b = c.b - skin.b, off = r * r + g * g + b * b;
                if (off >= best) continue;
                best = off;
                tone = t / 50f;
                warmth = w / 10f;
            }
    }

    // The skin this material was made with; false for one without such a picture
    public static bool Of(Material material, out Color32 skin)
    {
        var picture = Read(material != null ? material.mainTexture : null);
        skin = picture != null ? picture.Skin : default;
        return picture != null;
    }

    // Gives the renderer its own copies of its materials, to be painted. Adds them to made; destroy them with the renderer's mesh
    public static void Prepare(Renderer on, List<UnityEngine.Object> made, List<Paint> paints)
    {
        var materials = on.sharedMaterials;
        for (int i = 0; i < materials.Length; i++)
        {
            var picture = Read(materials[i] != null ? materials[i].mainTexture : null);
            if (picture == null) continue;
            var paint = new Paint(materials[i], picture.Pixels, picture.Skin);
            made.Add(paint.Material);
            made.Add(paint.Texture);
            paints.Add(paint);
            materials[i] = paint.Material;
        }
        on.sharedMaterials = materials;
    }

    public sealed class Paint
    {
        public readonly Material Material;
        public readonly Texture2D Texture;
        private readonly Color32[] source, pixels;
        private readonly Color32 sourceSkin;

        public Paint(Material from, Color32[] source, Color32 sourceSkin)
        {
            this.source = source;
            this.sourceSkin = sourceSkin;
            pixels = (Color32[])source.Clone();
            Texture = new Texture2D(Side, Side, TextureFormat.RGBA32, false) { name = from.name + " skin", filterMode = FilterMode.Point, wrapMode = from.mainTexture.wrapMode };
            Material = new Material(from) { name = from.name + " skin" };
            foreach (string slot in new[] { "_BaseMap", "_MainTex" })
                if (Material.HasProperty(slot)) Material.SetTexture(slot, Texture);
        }

        public void Set(Color32 skin)
        {
            Vector3 middle = Linear(skin), blush = Times(middle, Blush), shade = Times(middle, Shade), palm = Times(middle, Palm);
            for (int y = 0; y < SkinRows; y++)
            {
                float t = (y + 0.5f) / SkinRows * 2f - 1f;   // from the palm over the plain skin to the shade
                Vector3 left = t < 0f ? middle * (1f + t) - palm * t : middle * (1f - t) + shade * t;
                int row = (Side - 1 - y) * Side;
                for (int x = 0; x < Side; x++) pixels[row + x] = Screen(Vector3.Lerp(left, blush, (x + 0.5f) / Side));
            }

            Color32 nail = Screen(Times(middle, Nail)), oldNail = Screen(Times(Linear(sourceSkin), Nail));
            for (int i = 0; i < (Side - SkinRows) * Side; i++)
                pixels[i] = Same(source[i], sourceSkin) ? skin : Same(source[i], oldNail) ? nail : source[i];
            Texture.SetPixels32(pixels);
            Texture.Apply(false);
        }
    }

    // ===== Reading =====

    // Pictures aren't readable, so they are drawn once and read back
    private static Picture Read(Texture texture)
    {
        if (texture == null || texture.width != Side || texture.height != Side) return null;
        if (pictures.TryGetValue(texture, out var known)) return known;

        var target = RenderTexture.GetTemporary(Side, Side, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        var before = RenderTexture.active;
        Graphics.Blit(texture, target);
        RenderTexture.active = target;
        var copy = new Texture2D(Side, Side, TextureFormat.RGBA32, false);
        copy.ReadPixels(new Rect(0f, 0f, Side, Side), 0, 0);
        RenderTexture.active = before;
        RenderTexture.ReleaseTemporary(target);

        // The plain skin is halfway down the skin part, at its left edge
        var picture = new Picture { Pixels = copy.GetPixels32() };
        Object.Destroy(copy);
        int middle = Side - SkinRows / 2;
        picture.Skin = Screen((Linear(picture.Pixels[middle * Side]) + Linear(picture.Pixels[(middle - 1) * Side])) * 0.5f);
        pictures[texture] = picture;
        return picture;
    }

    private static bool Same(Color32 a, Color32 b) => Mathf.Abs(a.r - b.r) <= Near && Mathf.Abs(a.g - b.g) <= Near && Mathf.Abs(a.b - b.b) <= Near;
    private static Vector3 Times(Vector3 a, Vector3 b) => Vector3.Scale(a, b);

    private static Vector3 Linear(Color32 c)
        => new Vector3(Mathf.GammaToLinearSpace(c.r / 255f), Mathf.GammaToLinearSpace(c.g / 255f), Mathf.GammaToLinearSpace(c.b / 255f));

    private static Color32 Screen(Vector3 c)
        => new Color(Mathf.LinearToGammaSpace(Mathf.Clamp01(c.x)), Mathf.LinearToGammaSpace(Mathf.Clamp01(c.y)), Mathf.LinearToGammaSpace(Mathf.Clamp01(c.z)), 1f);
}

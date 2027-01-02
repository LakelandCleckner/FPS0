using UnityEngine;

// Body sliders. Legs, arms and hands count against a normal body, limb thickness and neck length are in metres, the rest counts
// against the model they are put on. A new slider needs a field and a line at the end of All or of FaceShape.All; random bodies
// then use it too.
// Characters are saved by slider name, so renaming one loses what players picked for it
[System.Serializable]
public struct BodyShape
{
    public const float NormalLeg = 0.777f;    // hip to ankle (m)
    public const float NormalArm = 0.42f;     // shoulder to wrist (m)
    public const float NormalHand = 0.119f;   // wrist to middle knuckle (m)

    public float Legs, Arms, Hands, Feet;
    public float Thigh, Calf, UpperArm, Forearm;   // skin to bone, halfway along (m)
    public float NeckLength;                       // neck joint to head joint (m)
    public float NeckWidth;
    public float Belly, Butt;                      // added to the front and the back (m)
    public float Weight;                           // thickness of the trunk
    public float Torso;                            // length
    public float Shoulders, Chest, Hips;           // width, depth, width
    public float Head;
    public float SkinTone, SkinWarmth;             // light to dark, pink to golden
    public bool OwnSkin;                           // the picked color below instead of those two
    public Color32 PickedSkin;
    public FaceShape Face;

    public Color32 Skin => OwnSkin ? PickedSkin : SkinColor.Natural(SkinTone, SkinWarmth);

    public delegate ref float Field(ref BodyShape shape);

    public sealed class Slider
    {
        public readonly string Name;
        public readonly float Min, Max;
        public readonly float Flat;      // share of random bodies that get the smallest value
        public readonly Field Of;
        public string Page = "Body";    // of the slider screen

        public Slider(string name, float min, float max, Field of, float flat = 0f)
        {
            Name = name; Min = min; Max = max; Of = of; Flat = flat;
        }
    }

    // Every slider, the face's last
    public static readonly Slider[] All = Join(new[]
    {
        new Slider("legs", 0.7f, 1.35f, (ref BodyShape s) => ref s.Legs),
        new Slider("arms", 0.7f, 1.4f, (ref BodyShape s) => ref s.Arms),
        new Slider("hands", 0.85f, 1.25f, (ref BodyShape s) => ref s.Hands),
        new Slider("feet", 0.8f, 1.35f, (ref BodyShape s) => ref s.Feet),
        new Slider("thigh", 0.045f, 0.15f, (ref BodyShape s) => ref s.Thigh),
        new Slider("calf", 0.025f, 0.11f, (ref BodyShape s) => ref s.Calf),
        new Slider("upper arm", 0.022f, 0.1f, (ref BodyShape s) => ref s.UpperArm),
        new Slider("forearm", 0.018f, 0.075f, (ref BodyShape s) => ref s.Forearm),
        new Slider("neck length", 0.03f, 0.2f, (ref BodyShape s) => ref s.NeckLength),
        new Slider("neck width", 0.6f, 2f, (ref BodyShape s) => ref s.NeckWidth),
        new Slider("belly", 0f, 0.22f, (ref BodyShape s) => ref s.Belly, 0.3f),
        new Slider("butt", 0f, 0.12f, (ref BodyShape s) => ref s.Butt, 0.3f),
        new Slider("weight", 0.8f, 1.25f, (ref BodyShape s) => ref s.Weight),
        new Slider("torso", 0.9f, 1.12f, (ref BodyShape s) => ref s.Torso),
        new Slider("shoulders", 0.85f, 1.2f, (ref BodyShape s) => ref s.Shoulders),
        new Slider("chest", 0.85f, 1.2f, (ref BodyShape s) => ref s.Chest),
        new Slider("hips", 0.85f, 1.2f, (ref BodyShape s) => ref s.Hips),
        new Slider("head", 0.9f, 1.1f, (ref BodyShape s) => ref s.Head),
        new Slider("skin light to dark", 0f, 1f, (ref BodyShape s) => ref s.SkinTone),
        new Slider("skin cool to warm", 0f, 1f, (ref BodyShape s) => ref s.SkinWarmth),
    }, FaceShape.All);

    private static Slider[] Join(Slider[] body, Slider[] face)
    {
        var all = new Slider[body.Length + face.Length];
        body.CopyTo(all, 0);
        face.CopyTo(all, body.Length);
        return all;
    }

    // Every slider on its own, anywhere in its range. The same number always gives the same body
    public static BodyShape Random(int seed)
    {
        var dice = new System.Random(seed * 7919 + 17);
        var s = new BodyShape();
        foreach (var slider in All)
        {
            bool flat = dice.NextDouble() < slider.Flat;
            float at = (float)dice.NextDouble();
            slider.Of(ref s) = flat ? slider.Min : Mathf.Lerp(slider.Min, slider.Max, at);
        }
        return s;
    }

    // Every slider at one of its ends
    public static BodyShape Extreme(int seed)
    {
        var dice = new System.Random(seed * 7919 + 17);
        var s = new BodyShape();
        foreach (var slider in All) slider.Of(ref s) = dice.NextDouble() < 0.5 ? slider.Min : slider.Max;
        return s;
    }

    // The body's sliders and the skin; the face's are in FaceText
    public override string ToString() => Text(false) + ", skin #" + ColorUtility.ToHtmlStringRGB(Skin);
    public string FaceText => Text(true);

    private string Text(bool face)
    {
        var text = new System.Text.StringBuilder();
        foreach (var slider in All)
        {
            if (slider.Page == "Body" == face) continue;
            if (text.Length > 0) text.Append(", ");
            text.Append(slider.Name).Append(' ').Append(slider.Of(ref this).ToString(slider.Max < 0.5f ? "F3" : "F2"));
        }
        return text.ToString();
    }
}

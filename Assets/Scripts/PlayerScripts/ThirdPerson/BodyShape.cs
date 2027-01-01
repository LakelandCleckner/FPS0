using UnityEngine;

// Body sliders. Legs, arms and hands count against a normal body, the rest against the model they are put on
[System.Serializable]
public struct BodyShape
{
    public const float NormalLeg = 0.777f;    // hip to ankle (m)
    public const float NormalArm = 0.42f;     // shoulder to wrist (m)
    public const float NormalHand = 0.119f;   // wrist to middle knuckle (m)

    public static readonly Vector2 LegLimits = new Vector2(0.7f, 1.35f);
    public static readonly Vector2 ArmLimits = new Vector2(0.7f, 1.4f);
    public static readonly Vector2 HandLimits = new Vector2(0.85f, 1.25f);
    public static readonly Vector2 BellyLimits = new Vector2(0f, 0.22f);
    public static readonly Vector2 WeightLimits = new Vector2(0.8f, 1.25f);
    public static readonly Vector2 TorsoLimits = new Vector2(0.9f, 1.12f);
    public static readonly Vector2 ShoulderLimits = new Vector2(0.85f, 1.2f);
    public static readonly Vector2 HeadLimits = new Vector2(0.9f, 1.1f);

    public float Legs, Arms, Hands;
    public float Belly;       // added to the front (m)
    public float Weight;      // thickness
    public float Torso;       // length
    public float Shoulders;   // width
    public float Head;

    // The same number always gives the same body
    public static BodyShape Random(int seed)
    {
        var dice = new System.Random(seed * 7919 + 17);
        float Pick(Vector2 range) => Mathf.Lerp(range.x, range.y, (float)dice.NextDouble());
        var s = new BodyShape
        {
            Legs = Pick(LegLimits), Arms = Pick(ArmLimits), Hands = Pick(HandLimits), Belly = Pick(BellyLimits),
            Weight = Pick(WeightLimits), Torso = Pick(TorsoLimits), Shoulders = Pick(ShoulderLimits), Head = Pick(HeadLimits)
        };
        if (dice.NextDouble() < 0.4) s.Belly = 0f;
        return s;
    }

    // The smallest and largest of each slider; corner's bits choose
    public static BodyShape Extreme(int corner)
    {
        float Side(Vector2 range, int bit) => (corner >> bit & 1) == 0 ? range.x : range.y;
        return new BodyShape
        {
            Legs = Side(LegLimits, 0), Arms = Side(ArmLimits, 1), Hands = Side(HandLimits, 2), Belly = Side(BellyLimits, 3),
            Weight = Side(WeightLimits, 4), Torso = 1f, Shoulders = Side(ShoulderLimits, 5), Head = 1f
        };
    }

    public override string ToString()
        => $"legs {Legs:F2}, arms {Arms:F2}, hands {Hands:F2}, belly {Belly * 100f:F0} cm, weight {Weight:F2}, torso {Torso:F2}, shoulders {Shoulders:F2}, head {Head:F2}";
}

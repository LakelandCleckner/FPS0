// Face sliders, part of BodyShape. 0 = the face as its model was made, -1 and 1 = the two shapes stored in the model for that slider.
// Only models with those shapes react to them. Saved by name like the body sliders
[System.Serializable]
public struct FaceShape
{
    public float FaceWidth, FaceLength, FaceFat, FaceSquare, FaceAge, ForeheadHeight, ForeheadSlope;
    public float Cheekbones, Cheeks, JawWidth, ChinWidth, ChinLength, ChinForward, Underbite;
    public float NoseSize, NoseWidth, NoseLength, NoseSticksOut, NoseBump, NoseTip, Nostrils;
    public float NoseHeight, EarSize, EarsStickOut, EarLobes, EarPoints, EarHeight;
    public float EyeSize, EyeSpacing, EyeHeight, EyeTilt, EyesOpen, EyeBags, BrowHeight;
    public float BrowAngle, BrowThickness, MouthWidth, MouthHeight, MouthCorners, UpperLip, LowerLip;
    public float LipsStickOut, CupidsBow;

    public static readonly BodyShape.Slider[] All =
    {
        new BodyShape.Slider("face width", -1f, 1f, (ref BodyShape s) => ref s.Face.FaceWidth) { Page = "Face" },
        new BodyShape.Slider("face length", -1f, 1f, (ref BodyShape s) => ref s.Face.FaceLength) { Page = "Face" },
        new BodyShape.Slider("face fat", -1f, 1f, (ref BodyShape s) => ref s.Face.FaceFat) { Page = "Face" },
        new BodyShape.Slider("face square", -1f, 1f, (ref BodyShape s) => ref s.Face.FaceSquare) { Page = "Face" },
        new BodyShape.Slider("face age", 0f, 1f, (ref BodyShape s) => ref s.Face.FaceAge, 0.3f) { Page = "Face" },
        new BodyShape.Slider("forehead height", -1f, 1f, (ref BodyShape s) => ref s.Face.ForeheadHeight) { Page = "Face" },
        new BodyShape.Slider("forehead slope", -1f, 1f, (ref BodyShape s) => ref s.Face.ForeheadSlope) { Page = "Face" },
        new BodyShape.Slider("cheekbones", -1f, 1f, (ref BodyShape s) => ref s.Face.Cheekbones) { Page = "Face" },
        new BodyShape.Slider("cheeks", -1f, 1f, (ref BodyShape s) => ref s.Face.Cheeks) { Page = "Face" },
        new BodyShape.Slider("jaw width", -1f, 1f, (ref BodyShape s) => ref s.Face.JawWidth) { Page = "Face" },
        new BodyShape.Slider("chin width", -1f, 1f, (ref BodyShape s) => ref s.Face.ChinWidth) { Page = "Face" },
        new BodyShape.Slider("chin length", -1f, 1f, (ref BodyShape s) => ref s.Face.ChinLength) { Page = "Face" },
        new BodyShape.Slider("chin forward", -1f, 1f, (ref BodyShape s) => ref s.Face.ChinForward) { Page = "Face" },
        new BodyShape.Slider("underbite", -1f, 1f, (ref BodyShape s) => ref s.Face.Underbite) { Page = "Face" },
        new BodyShape.Slider("nose size", -1f, 1f, (ref BodyShape s) => ref s.Face.NoseSize) { Page = "Nose and ears" },
        new BodyShape.Slider("nose width", -1f, 1f, (ref BodyShape s) => ref s.Face.NoseWidth) { Page = "Nose and ears" },
        new BodyShape.Slider("nose length", -1f, 1f, (ref BodyShape s) => ref s.Face.NoseLength) { Page = "Nose and ears" },
        new BodyShape.Slider("nose sticks out", -1f, 1f, (ref BodyShape s) => ref s.Face.NoseSticksOut) { Page = "Nose and ears" },
        new BodyShape.Slider("nose bump", -1f, 1f, (ref BodyShape s) => ref s.Face.NoseBump) { Page = "Nose and ears" },
        new BodyShape.Slider("nose tip", -1f, 1f, (ref BodyShape s) => ref s.Face.NoseTip) { Page = "Nose and ears" },
        new BodyShape.Slider("nostrils", -1f, 1f, (ref BodyShape s) => ref s.Face.Nostrils) { Page = "Nose and ears" },
        new BodyShape.Slider("nose height", -1f, 1f, (ref BodyShape s) => ref s.Face.NoseHeight) { Page = "Nose and ears" },
        new BodyShape.Slider("ear size", -1f, 1f, (ref BodyShape s) => ref s.Face.EarSize) { Page = "Nose and ears" },
        new BodyShape.Slider("ears stick out", -1f, 1f, (ref BodyShape s) => ref s.Face.EarsStickOut) { Page = "Nose and ears" },
        new BodyShape.Slider("ear lobes", -1f, 1f, (ref BodyShape s) => ref s.Face.EarLobes) { Page = "Nose and ears" },
        new BodyShape.Slider("ear points", 0f, 1f, (ref BodyShape s) => ref s.Face.EarPoints, 0.6f) { Page = "Nose and ears" },
        new BodyShape.Slider("ear height", -1f, 1f, (ref BodyShape s) => ref s.Face.EarHeight) { Page = "Nose and ears" },
        new BodyShape.Slider("eye size", -1f, 1f, (ref BodyShape s) => ref s.Face.EyeSize) { Page = "Eyes and mouth" },
        new BodyShape.Slider("eye spacing", -1f, 1f, (ref BodyShape s) => ref s.Face.EyeSpacing) { Page = "Eyes and mouth" },
        new BodyShape.Slider("eye height", -1f, 1f, (ref BodyShape s) => ref s.Face.EyeHeight) { Page = "Eyes and mouth" },
        new BodyShape.Slider("eye tilt", -1f, 1f, (ref BodyShape s) => ref s.Face.EyeTilt) { Page = "Eyes and mouth" },
        new BodyShape.Slider("eyes open", -1f, 1f, (ref BodyShape s) => ref s.Face.EyesOpen) { Page = "Eyes and mouth" },
        new BodyShape.Slider("eye bags", -1f, 1f, (ref BodyShape s) => ref s.Face.EyeBags) { Page = "Eyes and mouth" },
        new BodyShape.Slider("brow height", -1f, 1f, (ref BodyShape s) => ref s.Face.BrowHeight) { Page = "Eyes and mouth" },
        new BodyShape.Slider("brow angle", -1f, 1f, (ref BodyShape s) => ref s.Face.BrowAngle) { Page = "Eyes and mouth" },
        new BodyShape.Slider("brow thickness", -1f, 1f, (ref BodyShape s) => ref s.Face.BrowThickness) { Page = "Eyes and mouth" },
        new BodyShape.Slider("mouth width", -1f, 1f, (ref BodyShape s) => ref s.Face.MouthWidth) { Page = "Eyes and mouth" },
        new BodyShape.Slider("mouth height", -1f, 1f, (ref BodyShape s) => ref s.Face.MouthHeight) { Page = "Eyes and mouth" },
        new BodyShape.Slider("mouth corners", -1f, 1f, (ref BodyShape s) => ref s.Face.MouthCorners) { Page = "Eyes and mouth" },
        new BodyShape.Slider("upper lip", -1f, 1f, (ref BodyShape s) => ref s.Face.UpperLip) { Page = "Eyes and mouth" },
        new BodyShape.Slider("lower lip", -1f, 1f, (ref BodyShape s) => ref s.Face.LowerLip) { Page = "Eyes and mouth" },
        new BodyShape.Slider("lips stick out", -1f, 1f, (ref BodyShape s) => ref s.Face.LipsStickOut) { Page = "Eyes and mouth" },
        new BodyShape.Slider("cupids bow", -1f, 1f, (ref BodyShape s) => ref s.Face.CupidsBow) { Page = "Eyes and mouth" },
    };
}

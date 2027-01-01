using System.Collections.Generic;
using UnityEngine;

// Spreads arm twist over three bones per arm part, so sleeves turn gradually instead of wringing
[DefaultExecutionOrder(130)]   // after both hands are on the gun
public class BodyTwist : MonoBehaviour
{
    private sealed class Arm
    {
        public Transform Shoulder, Upper, Lower, Hand;
        public Transform[] UpperTwist, LowerTwist;
        public Quaternion ShoulderRest, LowerRest, HandRest, UpperFrame, LowerFrame;
        public Quaternion[] UpperTwistRest, LowerTwistRest;
        public Vector3 UpperAxis, LowerAxis, Hinge;
    }

    private Arm[] arms;

    // Call while the model stands in its bind pose at the origin
    public void Setup(Dictionary<string, Transform> bones)
    {
        arms = new[] { MakeArm(bones, "Left", Vector3.up), MakeArm(bones, "Right", Vector3.down) };
    }

    private static Arm MakeArm(Dictionary<string, Transform> bones, string side, Vector3 hinge)
    {
        var a = new Arm
        {
            Shoulder = bones[PlayerBody.Bone(side + "Shoulder")],
            Upper = bones[PlayerBody.Bone(side + "Arm")],
            Lower = bones[PlayerBody.Bone(side + "ForeArm")],
            Hand = bones[PlayerBody.Bone(side + "Hand")],
            UpperTwist = new Transform[3], LowerTwist = new Transform[3],
            UpperTwistRest = new Quaternion[3], LowerTwistRest = new Quaternion[3],
            Hinge = hinge
        };
        for (int i = 0; i < 3; i++)
        {
            a.UpperTwist[i] = bones[$"Twist {side}Arm {i + 1}"];
            a.LowerTwist[i] = bones[$"Twist {side}ForeArm {i + 1}"];
            a.UpperTwistRest[i] = a.UpperTwist[i].rotation;
            a.LowerTwistRest[i] = a.LowerTwist[i].rotation;
        }
        a.ShoulderRest = Quaternion.Inverse(a.Shoulder.rotation);
        a.LowerRest = Quaternion.Inverse(a.Lower.rotation);
        a.HandRest = Quaternion.Inverse(a.Hand.rotation);
        a.UpperAxis = (a.Lower.position - a.Upper.position).normalized;
        a.LowerAxis = (a.Hand.position - a.Lower.position).normalized;
        a.UpperFrame = Quaternion.Inverse(Quaternion.LookRotation(a.UpperAxis, hinge));
        a.LowerFrame = Quaternion.Inverse(Quaternion.LookRotation(a.LowerAxis, hinge));
        return a;
    }

    private void LateUpdate()
    {
        if (arms == null) return;
        Turn(arms[0]);
        Turn(arms[1]);
    }

    private static void Turn(Arm a)
    {
        Vector3 upper = (a.Lower.position - a.Upper.position).normalized;
        Vector3 lower = (a.Hand.position - a.Lower.position).normalized;

        // The elbow's hinge; on a straight arm the forearm's own turn stands in
        Vector3 hinge = Vector3.Cross(upper, lower);
        if (hinge.sqrMagnitude < 0.0025f) hinge = a.Lower.rotation * a.LowerRest * a.Hinge;

        Quaternion bend = Quaternion.LookRotation(upper, hinge) * a.UpperFrame;
        Quaternion shoulder = a.Shoulder.rotation * a.ShoulderRest;
        Quaternion swing = Quaternion.FromToRotation(shoulder * a.UpperAxis, upper) * shoulder;

        Quaternion elbow = Quaternion.LookRotation(lower, hinge) * a.LowerFrame;
        Quaternion hand = a.Hand.rotation * a.HandRest;
        Quaternion wrist = Quaternion.FromToRotation(hand * a.LowerAxis, lower) * hand;

        for (int i = 0; i < 3; i++)
        {
            float t = i * 0.5f;
            a.UpperTwist[i].rotation = Quaternion.Slerp(swing, bend, t) * a.UpperTwistRest[i];
            a.LowerTwist[i].rotation = Quaternion.Slerp(elbow, wrist, t) * a.LowerTwistRest[i];
        }
    }
}

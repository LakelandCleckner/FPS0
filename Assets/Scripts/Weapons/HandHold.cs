using System;
using UnityEngine;

namespace Combat.Weapons
{
    // A hand's place in another object's space, read from four bones so hands of different skeletons can be matched
    public struct HandHold
    {
        public Vector3 Palm;      // halfway from the wrist to the middle knuckle
        public Quaternion Turn;   // forward to the knuckles, up to the index finger
        public float Length;      // wrist to middle knuckle (m)
        public Quaternion[] Fingers;   // how far each finger joint is turned from rest, in the Turn directions; see HandBones
        public Vector3[] Knuckles;     // first joint of each finger from the wrist, in the Turn directions, in hand lengths

        public bool Valid => Length > 0f;

        public static HandHold Read(Transform space, Transform hand, Transform index, Transform middle, Transform little)
        {
            if (space == null || hand == null || index == null || middle == null || little == null) return default;
            Vector3 along = middle.position - hand.position;
            return new HandHold
            {
                Palm = space.InverseTransformPoint(hand.position + along * 0.5f),
                Turn = Quaternion.Inverse(space.rotation) * TurnOf(hand.position, index.position, middle.position, little.position),
                Length = along.magnitude
            };
        }

        public static Quaternion TurnOf(Vector3 hand, Vector3 index, Vector3 middle, Vector3 little)
            => Quaternion.LookRotation(middle - hand, index - little);
    }

    // The bones of one hand. Hands built in the same rest shape can copy each other's fingers, whatever their bones are called
    public sealed class HandBones
    {
        public const int FingerJoints = 15;   // thumb, index, middle, ring, little: three each
        private const int Index = 3, Middle = 6, Little = 12;

        private readonly Transform hand;
        private readonly Transform[] fingers;

        // The rest shape: turns in the hand's own Turn directions, lengths in the rest's units
        private bool hasRest;
        private Quaternion handRest;
        private readonly Quaternion[] fingerRest = new Quaternion[FingerJoints];
        private readonly Vector3[] knuckleRest = new Vector3[FingerJoints / 3];   // as local places
        private float length, boneLength;

        private HandBones(Transform hand, Transform[] fingers)
        {
            this.hand = hand;
            this.fingers = fingers;
        }

        // Null if a bone is missing
        public static HandBones Find(Func<string, Transform> bone, string hand, string[] fingerNames)
        {
            var wrist = bone(hand);
            var list = new Transform[FingerJoints];
            for (int i = 0; i < FingerJoints; i++)
                if ((list[i] = bone(fingerNames[i])) == null) return null;
            return wrist != null ? new HandBones(wrist, list) : null;
        }

        // The pose the bones stand in now is the rest shape
        public void RestIsNow()
        {
            SetRest(hand.position, hand.rotation, i => fingers[i].position, i => fingers[i].rotation);
            for (int i = 0; i < knuckleRest.Length; i++) knuckleRest[i] = fingers[i * 3].localPosition;
        }

        // The rest shape the mesh was skinned in
        public void RestFrom(Transform[] bones, Matrix4x4[] bindposes)
        {
            if (!At(hand, bones, bindposes, out var wrist)) return;
            var at = new Matrix4x4[FingerJoints];
            for (int i = 0; i < FingerJoints; i++)
                if (!At(fingers[i], bones, bindposes, out at[i])) return;
            SetRest(wrist.GetColumn(3), wrist.rotation, i => at[i].GetColumn(3), i => at[i].rotation);
        }

        private static bool At(Transform bone, Transform[] bones, Matrix4x4[] bindposes, out Matrix4x4 place)
        {
            int i = Array.IndexOf(bones, bone);
            bool found = i >= 0 && i < bindposes.Length;
            place = found ? bindposes[i].inverse : Matrix4x4.identity;
            return found;
        }

        private void SetRest(Vector3 wrist, Quaternion wristTurn, Func<int, Vector3> place, Func<int, Quaternion> turnOf)
        {
            Quaternion back = Quaternion.Inverse(HandHold.TurnOf(wrist, place(Index), place(Middle), place(Little)));
            handRest = back * wristTurn;
            for (int i = 0; i < FingerJoints; i++) fingerRest[i] = back * turnOf(i);
            length = Vector3.Distance(wrist, place(Middle));
            boneLength = Vector3.Distance(place(Index), place(Index + 1));
            hasRest = length > 0f && boneLength > 0f;
        }

        // Clips also slide the knuckles a little, so the hand's turn and length come from the wrist bone and the rest shape
        private Quaternion Turn => hand.rotation * Quaternion.Inverse(handRest);
        private float Length => length * Vector3.Distance(fingers[Index].position, fingers[Index + 1].position) / boneLength;

        // Without a rest shape only the hand's own place is known
        public HandHold Read(Transform space)
        {
            if (!hasRest) return HandHold.Read(space, hand, fingers[Index], fingers[Middle], fingers[Little]);

            Quaternion turn = Turn, back = Quaternion.Inverse(turn);
            float size = Length;
            var hold = new HandHold
            {
                Palm = space.InverseTransformPoint(hand.position + turn * Vector3.forward * (size * 0.5f)),
                Turn = Quaternion.Inverse(space.rotation) * turn,
                Length = size,
                Fingers = new Quaternion[FingerJoints],
                Knuckles = new Vector3[FingerJoints / 3]
            };
            for (int i = 0; i < FingerJoints; i++) hold.Fingers[i] = back * fingers[i].rotation * Quaternion.Inverse(fingerRest[i]);
            for (int i = 0; i < hold.Knuckles.Length; i++) hold.Knuckles[i] = back * (fingers[i * 3].position - hand.position) / size;
            return hold;
        }

        // Puts the fingers as in the other hand's hold; needs RestIsNow
        public void Close(in HandHold hold, float weight)
        {
            if (hold.Fingers == null || !hasRest || weight <= 0f) return;
            Quaternion turn = Turn;
            float size = Length;
            for (int i = 0; i < FingerJoints; i++)   // knuckle first, so the next joints keep their own turn
            {
                if (i % 3 == 0)
                    fingers[i].position = Vector3.Lerp(fingers[i].position, hand.position + turn * hold.Knuckles[i / 3] * size, weight);
                fingers[i].rotation = Quaternion.Slerp(fingers[i].rotation, turn * hold.Fingers[i] * fingerRest[i], weight);
            }
        }

        // Knuckles back to their own places; animation only turns them
        public void Release()
        {
            for (int i = 0; i < knuckleRest.Length; i++) fingers[i * 3].localPosition = knuckleRest[i];
        }
    }
}

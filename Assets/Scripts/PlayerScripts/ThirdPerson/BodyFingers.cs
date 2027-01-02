using System.Collections.Generic;
using UnityEngine;
using Combat.Weapons;

// Closes the body's fingers round the held gun the way first person does
[DefaultExecutionOrder(125)]   // after both hands are on the gun, before the arms' twist
public class BodyFingers : MonoBehaviour
{
    private static readonly string[] FingerNames = { "Thumb", "Index", "Middle", "Ring", "Pinky" };

    private HandBones left, right;
    private ThirdPersonWeapon gun;
    private PlayerPresentation presentation;

    // Call while the model stands in its bind pose; false if a finger bone is missing
    public bool Setup(Dictionary<string, Transform> bones)
    {
        left = Find(bones, "LeftHand");
        right = Find(bones, "RightHand");
        return left != null && right != null;
    }

    private static HandBones Find(Dictionary<string, Transform> bones, string hand)
    {
        var names = new string[HandBones.FingerJoints];
        for (int i = 0; i < names.Length; i++) names[i] = PlayerBody.Bone($"{hand}{FingerNames[i / 3]}{i % 3 + 1}");
        var found = HandBones.Find(n => bones.TryGetValue(n, out var t) ? t : null, PlayerBody.Bone(hand), names);
        if (found != null) found.RestIsNow();
        return found;
    }

    private void Start()
    {
        gun = GetComponent<ThirdPersonWeapon>();
        presentation = GetComponentInParent<PlayerPresentation>();
    }

    // Before the animation, so everything in between sees the body's own hands
    private void Update()
    {
        if (left != null) left.Release();
        if (right != null) right.Release();
    }

    private void LateUpdate()
    {
        if (gun == null || presentation == null || gun.HoldWeight <= 0f) return;
        var s = presentation.State;
        if (!s.GunSeen) return;
        if (left != null) left.Close(s.LeftHand, gun.HoldWeight);
        if (right != null) right.Close(s.RightHand, gun.HoldWeight);
    }
}

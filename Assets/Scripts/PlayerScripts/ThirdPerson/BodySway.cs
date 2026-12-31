using UnityEngine;

// Loosens the held gun pose: shoulders swing against the legs, the chest stops copying the hips, the head stays level
[DefaultExecutionOrder(117)]   // after the feet are placed, before the gun is held and aimed
public class BodySway : MonoBehaviour
{
    [Tooltip("Shoulder turn at a full stride forward or back (degrees).")]
    [SerializeField] private float strideTurn = 9f;
    [Tooltip("The same for a full stride sideways.")]
    [SerializeField] private float sideTurn = 5f;
    [Tooltip("Chest nod with the bounce of each step (degrees).")]
    [SerializeField] private float nod = 2f;
    [Tooltip("How much of the hips' own swing is kept out of the chest.")]
    [Range(0f, 1f)]
    [SerializeField] private float steadyChest = 0.6f;
    [Tooltip("How much of the shoulder turn is kept out of the head.")]
    [Range(0f, 1f)]
    [SerializeField] private float steadyHead = 0.75f;
    [Tooltip("Share of the sway left at full aim.")]
    [Range(0f, 1f)]
    [SerializeField] private float whileAiming = 0.2f;

    private static readonly int StepSpeedParam = Animator.StringToHash("StepSpeed");

    private PlayerPresentation presentation;
    private ThirdPersonWeapon gun;
    private Animator animator;
    private Transform hips, leftFoot, rightFoot, spine, chest, upperChest, neck, head;
    private int layer;
    private float legLength;
    private float weight;
    private Quaternion usualHips;
    private float usualHeight;
    private bool ready;

    private void OnEnable() => ready = false;

    // Bones are read on the first frame, when the Animator is surely set up
    private bool Prepare()
    {
        presentation = GetComponentInParent<PlayerPresentation>();
        gun = GetComponent<ThirdPersonWeapon>();
        animator = GetComponent<Animator>();
        if (presentation == null || animator == null || !animator.isHuman) return false;

        hips = animator.GetBoneTransform(HumanBodyBones.Hips);
        leftFoot = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
        rightFoot = animator.GetBoneTransform(HumanBodyBones.RightFoot);
        spine = animator.GetBoneTransform(HumanBodyBones.Spine);
        chest = animator.GetBoneTransform(HumanBodyBones.Chest);
        upperChest = animator.GetBoneTransform(HumanBodyBones.UpperChest);
        neck = animator.GetBoneTransform(HumanBodyBones.Neck);
        head = animator.GetBoneTransform(HumanBodyBones.Head);
        var hip = animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
        var knee = animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
        if (hips == null || leftFoot == null || rightFoot == null || spine == null || chest == null ||
            upperChest == null || neck == null || head == null || hip == null || knee == null) return false;

        legLength = Vector3.Distance(hip.position, knee.position) + Vector3.Distance(knee.position, leftFoot.position);
        layer = animator.GetLayerIndex("UpperBody");
        usualHips = Quaternion.Inverse(transform.rotation) * hips.rotation;
        usualHeight = hips.position.y - transform.position.y;
        weight = 0f;
        return legLength > 0.01f;
    }

    private void LateUpdate()
    {
        if (!ready)
        {
            ready = Prepare();
            if (!ready) { enabled = false; return; }
        }

        var s = presentation.State;
        float dt = Time.deltaTime;
        Quaternion body = transform.rotation;

        // Slow average of the hips; what differs from it is the swing of the current step
        float follow = 1f - Mathf.Exp(-3f * dt);
        Quaternion hipsNow = Quaternion.Inverse(body) * hips.rotation;
        float heightNow = hips.position.y - transform.position.y;
        usualHips = Quaternion.Slerp(usualHips, hipsNow, follow);
        usualHeight = Mathf.Lerp(usualHeight, heightNow, follow);

        weight = Mathf.MoveTowards(weight, s.Grounded ? Mathf.Clamp01(s.Move.magnitude) : 0f, 5f * dt);
        float hold = weight * (layer >= 0 ? animator.GetLayerWeight(layer) : 0f);   // empty hands use the clip's own upper body
        if (hold <= 0f) return;

        Quaternion level = body * usualHips * Quaternion.Inverse(hips.rotation);
        spine.rotation = Quaternion.Slerp(Quaternion.identity, level, steadyChest * hold) * spine.rotation;

        // Short legs step faster, so they swing less
        float sway = hold / Mathf.Sqrt(Mathf.Max(0.5f, animator.GetFloat(StepSpeedParam)));
        if (gun != null) sway *= Mathf.Lerp(1f, whileAiming, gun.PoseAim);

        Vector3 stride = (leftFoot.position - rightFoot.position) / legLength;
        float ahead = Mathf.Clamp(Vector3.Dot(stride, transform.forward), -1f, 1f);
        float aside = Mathf.Clamp(-Vector3.Dot(stride, transform.right), -1f, 1f);
        float turn = (aside * sideTurn - ahead * strideTurn) * sway;
        float bounce = Mathf.Clamp((heightNow - usualHeight) / (0.064f * legLength), -1f, 1f) * nod * sway;

        Quaternion half = Quaternion.AngleAxis(turn * 0.5f, transform.up);
        chest.rotation = half * chest.rotation;
        upperChest.rotation = Quaternion.AngleAxis(bounce, transform.right) * half * upperChest.rotation;

        Quaternion back = Quaternion.AngleAxis(-turn * steadyHead * 0.5f, transform.up);
        neck.rotation = back * neck.rotation;
        head.rotation = back * head.rotation;
    }
}

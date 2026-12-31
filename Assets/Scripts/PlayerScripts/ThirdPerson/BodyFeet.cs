using System.Collections.Generic;
using UnityEngine;

// Keeps shoes and knees on the floor for any leg length and matches step speed to the legs
[DefaultExecutionOrder(115)]   // after the body's animation, before the gun is placed
public class BodyFeet : MonoBehaviour
{
    [Tooltip("Most the hips drop to bring the shoes down (m).")]
    [SerializeField] private float maxDrop = 0.15f;
    [Tooltip("Speed the hips rise back when a step ends lower (m/s).")]
    [SerializeField] private float riseSpeed = 0.1f;
    [Tooltip("The same right after landing (m/s).")]
    [SerializeField] private float landSpeed = 0.5f;
    [Tooltip("Step speed for this leg length when walking, then crouched. Tuned against foot sliding.")]
    [SerializeField] private Vector2 stepMatch = new Vector2(1.04f, 1.35f);

    private static readonly int StepSpeedParam = Animator.StringToHash("StepSpeed");

    private struct Point { public Transform Bone; public Vector3 Local; }

    private sealed class Leg
    {
        public Transform Upper, Lower, Foot;
        public Point[] Sole;
    }

    private PlayerPresentation presentation;
    private Animator animator;
    private Transform hips;
    private Leg[] legs;
    private Point[] knees;
    private float legRatio = 1f;
    private float drop;
    private float landed;
    private float weight = 1f;

    public void Setup(SkinnedMeshRenderer mesh, Dictionary<string, Transform> bones, float ratio)
    {
        legRatio = Mathf.Max(0.1f, ratio);
        hips = bones[PlayerBody.Bone("Hips")];
        var points = BodyMesh.PointsByBone(mesh);
        var knee = new List<Point>();
        legs = new Leg[2];
        for (int i = 0; i < 2; i++)
        {
            string side = i == 0 ? "Left" : "Right";
            var leg = legs[i] = new Leg
            {
                Upper = bones[PlayerBody.Bone(side + "UpLeg")],
                Lower = bones[PlayerBody.Bone(side + "Leg")],
                Foot = bones[PlayerBody.Bone(side + "Foot")]
            };
            var sole = new List<Point>();
            Collect(points, leg.Foot, sole);
            Collect(points, bones[PlayerBody.Bone(side + "ToeBase")], sole);
            leg.Sole = sole.ToArray();
            Collect(points, leg.Upper, knee);
            Collect(points, leg.Lower, knee);
        }
        knees = knee.ToArray();
    }

    private static void Collect(Dictionary<Transform, List<Vector3>> points, Transform bone, List<Point> into)
    {
        if (!points.TryGetValue(bone, out var list)) return;
        foreach (var p in BodyMesh.Outer(list, 32)) into.Add(new Point { Bone = bone, Local = p });
    }

    private void Awake()
    {
        presentation = GetComponentInParent<PlayerPresentation>();
        animator = GetComponent<Animator>();
    }

    private void Update()
    {
        if (presentation == null || animator == null) return;
        var s = presentation.State;
        float matched = Mathf.Lerp(stepMatch.x, stepMatch.y, s.Crouch) / legRatio;
        animator.SetFloat(StepSpeedParam, Mathf.Lerp(1f, matched, s.Move.magnitude), 0.1f, Time.deltaTime);
    }

    private void LateUpdate()
    {
        if (presentation == null || legs == null) return;
        float dt = Time.deltaTime;
        bool grounded = presentation.State.Grounded;
        landed = grounded ? landed + dt : 0f;
        weight = Mathf.MoveTowards(weight, grounded ? 1f : 0f, 8f * dt);
        if (weight <= 0f) { drop = 0f; return; }

        float floor = transform.position.y;
        float left = Lowest(legs[0].Sole) - floor, right = Lowest(legs[1].Sole) - floor;
        float low = Mathf.Min(left, right);

        // The hips follow the lowest shoe down slowly and come back up at once
        float rate = landed < 0.4f ? landSpeed : riseSpeed;
        drop = Mathf.Clamp(low < drop ? low : Mathf.Min(low, drop + rate * dt), 0f, maxDrop);

        float knee = Lowest(knees) - floor - drop;
        float lift = Mathf.Max(0f, -knee);
        float shift = (lift - drop) * weight;
        hips.position += Vector3.up * shift;

        // Lifted for a knee: both shoes go back down by the same amount
        float down = lift > 0f ? Mathf.Max(0f, low + shift) : 0f;
        MoveFoot(legs[0], left + shift, down);
        MoveFoot(legs[1], right + shift, down);
    }

    private void MoveFoot(Leg leg, float height, float down)
    {
        float move = Mathf.Max(-height, -down) * weight;
        if (Mathf.Abs(move) < 0.0005f || (move < 0f && down <= 0f)) return;
        ThirdPersonWeapon.SolveTwoBone(leg.Upper, leg.Lower, leg.Foot, leg.Foot.position + Vector3.up * move, leg.Foot.rotation, 1f, 1f);
    }

    private static float Lowest(Point[] points)
    {
        float low = float.MaxValue;
        Transform bone = null;
        Matrix4x4 m = default;
        for (int i = 0; i < points.Length; i++)
        {
            if (points[i].Bone != bone) { bone = points[i].Bone; m = bone.localToWorldMatrix; }
            Vector3 p = points[i].Local;
            float y = m.m10 * p.x + m.m11 * p.y + m.m12 * p.z + m.m13;
            if (y < low) low = y;
        }
        return low;
    }
}

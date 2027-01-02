using System.Collections.Generic;
using UnityEngine;

// The sizes the game needs from a body: typed in for a finished model, measured for a reshaped one
public struct BodyFit
{
    public float Height, Radius, CrouchedHeight;
    public Vector2 EyeHeight;      // standing and crouched, holding a gun
    public Vector2 EyesFromHead;   // up and forward from the head bone
    public float EyesApart;        // how much further each eye is from the middle than usual
    public float GunForward, LegsBack;
    public Vector3 Belt;

    private const float HatRoom = 0.08f;    // collision above the top of the head
    private const float HeadRoom = 0.12f;   // the crouched camera stays this far under the top of the collision
    private const float MaxDrop = 0.15f;    // as far as BodyFeet lowers the hips

    public static BodyFit Typed(PlayerBodySO body) => new BodyFit
    {
        Height = body.height, Radius = body.radius, CrouchedHeight = body.crouchedHeight, EyeHeight = body.eyeHeight,
        EyesFromHead = body.eyesFromHead, GunForward = body.gunForward, LegsBack = body.legsBack, Belt = body.belt
    };

    // Everything that can be read from the bind pose; call at the origin, before the avatar is made.
    // eyes = how far the face sliders moved the right eye: apart, up, forward
    public static BodyFit Measure(PlayerBodySO body, BodyShape shape, Dictionary<string, Transform> bones, SkinnedMeshRenderer full, Vector3 eyes)
    {
        var fit = Typed(body);
        var mesh = full.sharedMesh;
        var place = full.transform.localToWorldMatrix;
        var points = mesh.vertices;
        var owners = new bool[full.bones.Length];
        for (int b = 0; b < owners.Length; b++)
        {
            string n = full.bones[b].name;
            owners[b] = n == PlayerBody.Bone("Hips") || n.StartsWith(PlayerBody.Bone("Spine")) || n.EndsWith("UpLeg");
        }
        var weights = mesh.boneWeights;
        var trunk = new bool[points.Length];
        float top = 0f, reach = 0f;
        for (int v = 0; v < points.Length; v++)
        {
            Vector3 p = points[v] = place.MultiplyPoint3x4(points[v]);
            top = Mathf.Max(top, p.y);
            trunk[v] = owners[weights[v].boneIndex0];
            if (!trunk[v]) continue;
            reach = Mathf.Max(reach, Mathf.Sqrt(p.x * p.x + p.z * p.z));
        }

        fit.Height = Mathf.Clamp(top + HatRoom, 1.2f, 2f);
        fit.Radius = Mathf.Clamp(0.16f + 0.78f * reach, 0.24f, 0.42f);
        fit.EyesFromHead = (body.eyesFromHead + new Vector2(eyes.y, eyes.z)) * shape.Head;
        fit.EyesApart = eyes.x * shape.Head;
        fit.LegsBack = body.legsBack + shape.Belly * 0.5f;

        // Magazines hang where a line from the front left meets the hip
        var hips = bones[PlayerBody.Bone("Hips")];
        Vector3 from = hips.position + new Vector3(-1f, 0.03f, 0.35f), dir = new Vector3(1f, 0f, -0.33f).normalized;
        float near = Hit(from, dir, points, mesh.triangles, trunk);
        if (near < float.MaxValue) fit.Belt = Quaternion.Inverse(hips.rotation) * (from + dir * near - hips.position);
        return fit;
    }

    // Eye height in the pose the body stands in now, with the lean that brings the eyes over the middle
    public float EyesNow(Transform root, Dictionary<string, Transform> bones, Quaternion headRest, List<(Transform bone, Vector3 local)> soles)
    {
        float low = float.MaxValue;
        foreach (var (bone, local) in soles) low = Mathf.Min(low, bone.TransformPoint(local).y);
        low = Mathf.Clamp(low - root.position.y, 0f, MaxDrop);

        var head = bones[PlayerBody.Bone("Head")];
        Vector3 eyes = head.position + head.rotation * (Quaternion.Inverse(headRest) * new Vector3(0f, EyesFromHead.x, EyesFromHead.y));
        float aside = Vector3.Dot(eyes - root.position, root.right);
        float above = eyes.y - bones[PlayerBody.Bone("Spine")].position.y;
        return eyes.y - root.position.y - low + Mathf.Sqrt(above * above + aside * aside) - above;
    }

    public void SetEyes(float standing, float crouched)
    {
        EyeHeight = new Vector2(Mathf.Clamp(standing, 0.7f, Height - 0.05f), crouched);
        CrouchedHeight = Mathf.Clamp(crouched + HeadRoom, 0.85f, 1.2f);
        EyeHeight.y = Mathf.Min(crouched, EyeHeight.x);
    }

    // Distance to the first triangle a line meets, looking only at marked points
    private static float Hit(Vector3 from, Vector3 dir, Vector3[] points, int[] triangles, bool[] use)
    {
        float best = float.MaxValue;
        for (int i = 0; i < triangles.Length; i += 3)
        {
            if (!use[triangles[i]] || !use[triangles[i + 1]] || !use[triangles[i + 2]]) continue;
            Vector3 a = points[triangles[i]], ab = points[triangles[i + 1]] - a, ac = points[triangles[i + 2]] - a;
            Vector3 p = Vector3.Cross(dir, ac);
            float det = Vector3.Dot(ab, p);
            if (Mathf.Abs(det) < 1e-9f) continue;
            Vector3 s = from - a;
            float u = Vector3.Dot(s, p) / det;
            if (u < 0f || u > 1f) continue;
            Vector3 q = Vector3.Cross(s, ab);
            float w = Vector3.Dot(dir, q) / det;
            if (w < 0f || u + w > 1f) continue;
            float t = Vector3.Dot(ac, q) / det;
            if (t > 0f && t < best) best = t;
        }
        return best;
    }

    public override string ToString()
        => $"height {Height:F2}, radius {Radius:F2}, crouched {CrouchedHeight:F2}, eyes {EyeHeight.x:F2} / {EyeHeight.y:F2}, gun forward {GunForward:F2}, legs back {LegsBack:F2}, belt {Belt}";
}

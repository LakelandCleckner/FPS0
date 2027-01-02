#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections.Generic;
using UnityEngine;

// For the body test keys: how deep a gun's real surface is inside the body's real skin in the pose of this moment
public sealed class GunInBody
{
    private const float Layer = 0.02f;
    private const float None = 9f;

    private readonly SkinnedMeshRenderer skin;
    private readonly Mesh baked = new Mesh();
    private readonly List<int> trunk = new List<int>();   // corners of the triangles on hips, back and thighs
    private readonly Dictionary<int, List<int>> layers = new Dictionary<int, List<int>>();   // triangles by height
    private readonly List<Vector3> points = new List<Vector3>();

    public GunInBody(SkinnedMeshRenderer skin)
    {
        this.skin = skin;
        var tris = skin.sharedMesh.triangles;
        var weights = skin.sharedMesh.boneWeights;
        for (int t = 0; t < tris.Length; t += 3)
        {
            string n = skin.bones[weights[tris[t]].boneIndex0].name;
            if (n != PlayerBody.Bone("Hips") && !n.StartsWith(PlayerBody.Bone("Spine")) && !n.EndsWith("UpLeg")) continue;
            trunk.Add(tris[t]); trunk.Add(tris[t + 1]); trunk.Add(tris[t + 2]);
        }
    }

    public void Destroy() => Object.Destroy(baked);

    // Turned into the body's own space, so the four ways out are front, back and the sides (m)
    public float Depth(Transform body, Transform gun, GunShape shape)
    {
        skin.BakeMesh(baked, true);
        baked.GetVertices(points);
        var toBody = body.worldToLocalMatrix * skin.transform.localToWorldMatrix;
        for (int v = 0; v < points.Count; v++) points[v] = toBody.MultiplyPoint3x4(points[v]);
        foreach (var list in layers.Values) list.Clear();
        for (int t = 0; t < trunk.Count; t += 3)
        {
            float a = points[trunk[t]].y, b = points[trunk[t + 1]].y, c = points[trunk[t + 2]].y;
            int last = Mathf.FloorToInt(Mathf.Max(a, Mathf.Max(b, c)) / Layer);
            for (int k = Mathf.FloorToInt(Mathf.Min(a, Mathf.Min(b, c)) / Layer); k <= last; k++)
            {
                if (!layers.TryGetValue(k, out var list)) layers[k] = list = new List<int>();
                list.Add(t);
            }
        }

        var toGun = body.worldToLocalMatrix * gun.localToWorldMatrix;
        float deep = 0f;
        foreach (var g in shape.Points) deep = Mathf.Max(deep, Depth(toGun.MultiplyPoint3x4(g)));
        return deep;
    }

    // Skin on all four sides means inside; the nearest side is the depth
    private float Depth(Vector3 q)
    {
        if (!layers.TryGetValue(Mathf.FloorToInt(q.y / Layer), out var list)) return 0f;
        float front = None, back = None, right = None, left = None;
        foreach (int t in list)
        {
            Vector3 a = points[trunk[t]] - q, b = points[trunk[t + 1]] - q, c = points[trunk[t + 2]] - q;
            if (Cut(a.x, a.y, a.z, b.x, b.y, b.z, c.x, c.y, c.z, out float z))
            {
                if (z > 0f) front = Mathf.Min(front, z); else back = Mathf.Min(back, -z);
            }
            if (Cut(a.z, a.y, a.x, b.z, b.y, b.x, c.z, c.y, c.x, out float x))
            {
                if (x > 0f) right = Mathf.Min(right, x); else left = Mathf.Min(left, -x);
            }
        }
        if (front == None || back == None || right == None || left == None) return 0f;
        return Mathf.Min(Mathf.Min(front, back), Mathf.Min(right, left));
    }

    // Where a line through the middle meets a triangle, seen along that line
    private static bool Cut(float ax, float ay, float ad, float bx, float by, float bd, float cx, float cy, float cd, out float d)
    {
        d = 0f;
        float u = bx * cy - by * cx, v = cx * ay - cy * ax, w = ax * by - ay * bx, sum = u + v + w;
        if (Mathf.Abs(sum) < 1e-12f) return false;
        u /= sum; v /= sum; w /= sum;
        if (u < 0f || v < 0f || w < 0f) return false;
        d = u * ad + v * bd + w * cd;
        return true;
    }
}
#endif

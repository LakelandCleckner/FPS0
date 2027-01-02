using System.Collections.Generic;
using UnityEngine;

// The outline of a held gun from its real mesh, seen from the grip: for every slice along the barrel how far it
// reaches up, down and to the sides. Keeps guns out of bodies, whatever gun it is
public sealed class GunShape
{
    private const float Slice = 0.02f;   // along the barrel (m)
    private const int Behind = 30, Count = 90;   // slices behind the grip and in all

    private readonly float[] low = new float[Count], high = new float[Count], left = new float[Count], right = new float[Count];

    // Some points on the gun, in its root's space
    public readonly List<Vector3> Points = new List<Vector3>();

    // False when a mesh can't be read. turn = the gun's own forward and up in the world
    public static bool TryRead(Transform root, Renderer[] parts, Vector3 grip, Quaternion turn, out GunShape shape)
    {
        shape = new GunShape();
        for (int i = 0; i < Count; i++) { shape.low[i] = shape.left[i] = float.MaxValue; shape.high[i] = shape.right[i] = float.MinValue; }
        var samples = new List<Vector3>();
        foreach (var part in parts)
        {
            var skinned = part as SkinnedMeshRenderer;
            var filter = skinned == null ? part.GetComponent<MeshFilter>() : null;
            var mesh = skinned != null ? skinned.sharedMesh : filter != null ? filter.sharedMesh : null;
            if (mesh == null) continue;
            if (!mesh.isReadable)
            {
                Debug.LogWarning($"[GunShape] '{mesh.name}' of '{root.name}' isn't readable; turn on Read/Write on its model. Using a rough box for this gun.");
                return false;
            }

            var points = mesh.vertices;
            var weights = skinned != null ? mesh.boneWeights : null;
            if (weights != null && weights.Length == points.Length && skinned.bones.Length > 0)
            {
                var binds = mesh.bindposes;
                var bones = skinned.bones;
                var place = new Matrix4x4[bones.Length];
                for (int b = 0; b < bones.Length; b++) place[b] = (bones[b] != null ? bones[b] : part.transform).localToWorldMatrix * binds[b];
                for (int v = 0; v < points.Length; v++) points[v] = place[weights[v].boneIndex0].MultiplyPoint3x4(points[v]);
            }
            else
            {
                var place = part.transform.localToWorldMatrix;
                for (int v = 0; v < points.Length; v++) points[v] = place.MultiplyPoint3x4(points[v]);
            }
            var tris = mesh.triangles;
            for (int t = 0; t < tris.Length; t += 3) BodyMesh.Cover(points[tris[t]], points[tris[t + 1]], points[tris[t + 2]], Slice, samples);
        }
        if (samples.Count == 0) return false;

        var back = Quaternion.Inverse(turn);
        var taken = new HashSet<Vector3Int>();
        foreach (var p in samples)
        {
            Vector3 d = back * (p - grip);
            shape.Add(d);
            if (taken.Add(Vector3Int.FloorToInt(d / Slice))) shape.Points.Add(root.InverseTransformPoint(p));
        }
        return true;
    }

    // Stand-in for a gun whose mesh can't be read: barrel and stock up to the sights, grip and magazine under them
    public static GunShape Box(float behind, float ahead, float below, float sights, float middle)
    {
        var shape = new GunShape();
        for (int i = 0; i < Count; i++)
        {
            float z = (i - Behind + 0.5f) * Slice;
            bool there = z > -Mathf.Max(behind, 0.04f) && z < ahead;
            shape.low[i] = there ? (z > -0.04f && z < 0.2f ? -below : 0f) : float.MaxValue;
            shape.high[i] = there ? sights : float.MinValue;
            shape.left[i] = middle - 0.028f;
            shape.right[i] = middle + 0.028f;
        }
        return shape;
    }

    private void Add(Vector3 d)
    {
        int i = Mathf.FloorToInt(d.z / Slice) + Behind;
        if (i < 0 || i >= Count) return;
        low[i] = Mathf.Min(low[i], d.y);
        high[i] = Mathf.Max(high[i], d.y);
        left[i] = Mathf.Min(left[i], d.x);
        right[i] = Mathf.Max(right[i], d.x);
    }

    // How far right the gun has to go until a point is outside it on its left; eases in just above and below it
    public float Past(float x, float y, float z, float gap)
    {
        const float Near = 0.015f;
        int i = Mathf.FloorToInt(z / Slice) + Behind;
        if (i < 0 || i >= Count || y <= low[i] - Near || y >= high[i] + Near || x <= left[i] - gap) return 0f;
        return (x - left[i] + gap) * Mathf.Clamp01((Mathf.Min(high[i] - y, y - low[i]) + Near) / Near);
    }

    // Is a point inside the gun? Right, up and forward of the grip (m)
    public bool Holds(float x, float y, float z, float gap)
    {
        int i = Mathf.FloorToInt(z / Slice) + Behind;
        return i >= 0 && i < Count && y > low[i] - gap && y < high[i] + gap && x > left[i] - gap && x < right[i] + gap;
    }
}

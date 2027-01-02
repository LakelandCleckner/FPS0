using System.Collections.Generic;
using UnityEngine;

// Reads a skinned mesh at runtime: which points belong to which bone, and convex hulls from them
public static class BodyMesh
{
    // Below Unity's 255 face limit for convex colliders
    private const int HullDirections = 64;

    // Vertices in the space of the bone that moves them most
    public static Dictionary<Transform, List<Vector3>> PointsByBone(SkinnedMeshRenderer smr)
    {
        var result = new Dictionary<Transform, List<Vector3>>();
        var mesh = smr.sharedMesh;
        if (mesh == null || !mesh.isReadable)
        {
            Debug.LogError($"[BodyMesh] '{smr.name}' isn't readable; turn on Read/Write on its model.");
            return result;
        }
        var verts = mesh.vertices;
        var weights = mesh.boneWeights;
        var binds = mesh.bindposes;
        var bones = smr.bones;
        for (int v = 0; v < weights.Length; v++)
        {
            int b = weights[v].boneIndex0;   // the strongest weight comes first
            if (bones[b] == null) continue;
            if (!result.TryGetValue(bones[b], out var list)) result[bones[b]] = list = new List<Vector3>();
            list.Add(binds[b].MultiplyPoint3x4(verts[v]));
        }
        return result;
    }

    // Points on the surface over these bones, one per cell of this size (m), in the space of the bone that moves them most.
    // Call in the bind pose
    public static List<(Transform bone, Vector3 local)> Surface(SkinnedMeshRenderer smr, ICollection<Transform> over, float cell)
    {
        var result = new List<(Transform, Vector3)>();
        var mesh = smr.sharedMesh;
        if (mesh == null || !mesh.isReadable) return result;
        var verts = mesh.vertices;
        var weights = mesh.boneWeights;
        var bones = smr.bones;
        var tris = mesh.triangles;
        var place = smr.transform.localToWorldMatrix;
        for (int v = 0; v < verts.Length; v++) verts[v] = place.MultiplyPoint3x4(verts[v]);
        var taken = new HashSet<Vector3Int>();
        var samples = new List<Vector3>();
        for (int t = 0; t < tris.Length; t += 3)
        {
            var bone = bones[weights[tris[t]].boneIndex0];
            if (!over.Contains(bone)) continue;
            Vector3 a = verts[tris[t]], b = verts[tris[t + 1]], c = verts[tris[t + 2]];
            samples.Clear();
            Cover(a, b, c, cell, samples);
            foreach (var p in samples)
                if (taken.Add(Vector3Int.FloorToInt(p / cell))) result.Add((bone, bone.InverseTransformPoint(p)));
        }
        return result;
    }

    // Points all over a triangle, at most this far apart (m)
    public static void Cover(Vector3 a, Vector3 b, Vector3 c, float apart, List<Vector3> into)
    {
        float longest = Mathf.Max((b - a).magnitude, Mathf.Max((c - a).magnitude, (c - b).magnitude));
        int parts = Mathf.Clamp(Mathf.CeilToInt(longest / apart), 1, 40);
        for (int i = 0; i <= parts; i++)
            for (int j = 0; j <= parts - i; j++)
                into.Add(a + (b - a) * ((float)i / parts) + (c - a) * ((float)j / parts));
    }

    // Outermost point in each of n evenly spread directions, without repeats
    public static List<Vector3> Outer(List<Vector3> verts, int n)
    {
        var picked = new HashSet<int>();
        float golden = Mathf.PI * (3f - Mathf.Sqrt(5f));
        for (int d = 0; d < n && verts.Count > 0; d++)
        {
            float y = 1f - (d + 0.5f) * 2f / n;
            float r = Mathf.Sqrt(1f - y * y);
            var dir = new Vector3(Mathf.Cos(golden * d) * r, y, Mathf.Sin(golden * d) * r);
            int best = 0;
            float far = float.MinValue;
            for (int i = 0; i < verts.Count; i++)
            {
                float dot = Vector3.Dot(verts[i], dir);
                if (dot > far) { far = dot; best = i; }
            }
            picked.Add(best);
        }
        var result = new List<Vector3>(picked.Count);
        foreach (int i in picked) result.Add(verts[i]);
        return result;
    }

    // Source mesh for a convex collider; the triangles only have to touch every point
    public static Mesh Hull(List<Vector3> verts, string name)
    {
        var points = Outer(verts, HullDirections);
        if (points.Count < 4) return null;
        var tris = new List<int>((points.Count - 2) * 3);
        for (int i = 1; i + 1 < points.Count; i++) { tris.Add(0); tris.Add(i); tris.Add(i + 1); }
        var mesh = new Mesh { name = name };
        mesh.SetVertices(points);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds();
        return mesh;
    }
}

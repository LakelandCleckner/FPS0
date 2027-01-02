using System.Collections.Generic;
using UnityEngine;

// Puts the face sliders on a model. Their shapes are blend shapes in the model file, named like the slider plus " -" or " +".
// Two more only mark points: "brow points" (1 mm = front side, 2 mm = back side) and "eye points"
public static class FaceShaper
{
    private const float BrowLift = 0.0015f;    // brows in front of the skin (m)
    private const float BrowClear = 0.0008f;   // the least between two brow points
    private const float BrowDeep = 0.006f;     // front to back of a brow
    private const float BrowRoom = 0.02f;      // skin this far round the brows is looked at

    private struct Offset
    {
        public int Point;
        public Vector3 By;
    }

    // Points at the same place on the front of a brow, and those right behind them
    private sealed class BrowPoint
    {
        public readonly List<int> Front = new List<int>(), Back = new List<int>();
    }

    private sealed class Face
    {
        public Offset[][] Less, More;     // per slider of FaceShape.All
        public readonly List<int> RightEye = new List<int>();
        public readonly List<BrowPoint> Brows = new List<BrowPoint>();
        public readonly List<Vector3Int> BrowFaces = new List<Vector3Int>();   // triangles of Brows
        public readonly List<Vector3Int> Skin = new List<Vector3Int>();        // triangles of the head's front without the brows
    }

    private static readonly Dictionary<Mesh, Face> known = new Dictionary<Mesh, Face>();

    public static bool Has(Mesh mesh) => mesh != null && mesh.blendShapeCount > 0;

    // Moves the points, which are the mesh's in world space, standing in the bind pose at the origin. world = from the mesh to there, per bone.
    // Returns how far the right eye moved: apart from the other, up, forward
    public static Vector3 Apply(Mesh mesh, Matrix4x4[] world, BoneWeight[] weights, Vector3[] points, BodyShape shape)
    {
        if (!Has(mesh)) return Vector3.zero;
        bool any = false;
        foreach (var slider in FaceShape.All) any |= slider.Of(ref shape) != 0f;
        if (!any) return Vector3.zero;
        if (!known.TryGetValue(mesh, out var face)) known[mesh] = face = Read(mesh, world, weights, points);

        Vector3 before = Middle(face.RightEye, points);
        for (int i = 0; i < FaceShape.All.Length; i++)
        {
            float value = FaceShape.All[i].Of(ref shape), by = Mathf.Abs(value);
            var offsets = value < 0f ? face.Less[i] : face.More[i];
            if (by == 0f || offsets == null) continue;
            foreach (var o in offsets) points[o.Point] += o.By * by;
        }
        LayBrows(face, points);
        return Middle(face.RightEye, points) - before;
    }

    private static Vector3 Middle(List<int> of, Vector3[] points)
    {
        if (of.Count == 0) return Vector3.zero;
        Vector3 sum = Vector3.zero;
        foreach (int v in of) sum += points[v];
        return sum / of.Count;
    }

    // ===== Reading the model =====

    private static Face Read(Mesh mesh, Matrix4x4[] world, BoneWeight[] weights, Vector3[] points)
    {
        var shapes = new Dictionary<string, int>();
        for (int i = 0; i < mesh.blendShapeCount; i++)
        {
            string name = mesh.GetBlendShapeName(i);
            shapes[name.Substring(name.LastIndexOf('.') + 1)] = i;
        }

        Vector3[] by = new Vector3[points.Length], normals = new Vector3[points.Length], tangents = new Vector3[points.Length];
        Offset[] Offsets(string name)
        {
            if (!shapes.TryGetValue(name, out int shape)) return null;
            mesh.GetBlendShapeFrameVertices(shape, mesh.GetBlendShapeFrameCount(shape) - 1, by, normals, tangents);
            var list = new List<Offset>();
            for (int v = 0; v < by.Length; v++)
                if (by[v] != Vector3.zero) list.Add(new Offset { Point = v, By = world[weights[v].boneIndex0].MultiplyVector(by[v]) });
            return list.ToArray();
        }

        var all = FaceShape.All;
        var face = new Face { Less = new Offset[all.Length][], More = new Offset[all.Length][] };
        for (int i = 0; i < all.Length; i++)
        {
            face.Less[i] = Offsets(all[i].Name + " -");
            face.More[i] = Offsets(all[i].Name + " +");
            if (face.More[i] == null) Debug.LogWarning($"[FaceShaper] '{mesh.name}' has no shape for the slider '{all[i].Name}'.");
        }

        var eyes = Offsets("eye points");
        if (eyes != null)
            foreach (var o in eyes) if (points[o.Point].x > 0f) face.RightEye.Add(o.Point);
        var brows = Offsets("brow points");
        if (brows != null && brows.Length > 0) ReadBrows(mesh, face, brows, points);
        return face;
    }

    private static void ReadBrows(Mesh mesh, Face face, Offset[] marks, Vector3[] points)
    {
        var browOf = new Dictionary<int, int>();   // front points only
        var isBrow = new HashSet<int>();
        Vector3 low = points[marks[0].Point], high = low;
        foreach (var mark in marks)
        {
            Vector3 p = points[mark.Point];
            low = Vector3.Min(low, p);
            high = Vector3.Max(high, p);
            isBrow.Add(mark.Point);
            int at = face.Brows.FindIndex(b =>
            {
                Vector3 q = points[b.Front.Count > 0 ? b.Front[0] : b.Back[0]];
                return Mathf.Abs(q.x - p.x) < 5e-5f && Mathf.Abs(q.y - p.y) < 5e-5f;
            });
            if (at < 0) { at = face.Brows.Count; face.Brows.Add(new BrowPoint()); }
            if (mark.By.magnitude > 0.0015f) face.Brows[at].Back.Add(mark.Point);
            else { face.Brows[at].Front.Add(mark.Point); browOf[mark.Point] = at; }
        }
        face.Brows.ForEach(b => { if (b.Front.Count == 0) Debug.LogWarning($"[FaceShaper] '{mesh.name}' has a brow point without a front."); });

        // Every slider together moves skin a few centimetres, so the region is taken wide
        float wide = BrowRoom * 3f, back = low.z - 0.06f;
        var t = mesh.triangles;
        for (int i = 0; i < t.Length; i += 3)
        {
            int a = t[i], b = t[i + 1], c = t[i + 2];
            if (isBrow.Contains(a))
            {
                if (browOf.TryGetValue(a, out int x) && browOf.TryGetValue(b, out int y) && browOf.TryGetValue(c, out int z)) face.BrowFaces.Add(new Vector3Int(x, y, z));
                continue;
            }
            Vector3 from = Vector3.Min(points[a], Vector3.Min(points[b], points[c])), to = Vector3.Max(points[a], Vector3.Max(points[b], points[c]));
            if (to.x > low.x - wide && from.x < high.x + wide && to.y > low.y - wide && from.y < high.y + wide && to.z > back) face.Skin.Add(new Vector3Int(a, b, c));
        }
    }

    // ===== Brows =====

    private static readonly Vector3[] Between =
    {
        new Vector3(0.5f, 0.5f, 0f), new Vector3(0f, 0.5f, 0.5f), new Vector3(0.5f, 0f, 0.5f), new Vector3(1f / 3f, 1f / 3f, 1f / 3f),
        new Vector3(0.25f, 0.75f, 0f), new Vector3(0.75f, 0.25f, 0f), new Vector3(0f, 0.25f, 0.75f), new Vector3(0f, 0.75f, 0.25f),
        new Vector3(0.25f, 0f, 0.75f), new Vector3(0.75f, 0f, 0.25f)
    };

    // The sliders move brows and skin on their own, so on some mixes brows would sink in: lays them on the finished face
    private static void LayBrows(Face face, Vector3[] points)
    {
        int count = face.Brows.Count;
        if (count == 0) return;
        var at = new Vector3[count];
        Vector3 low = Vector3.one * float.MaxValue, high = -low;
        for (int i = 0; i < count; i++)
        {
            var b = face.Brows[i];
            if (b.Front.Count == 0) return;
            at[i] = points[b.Front[0]];
            low = Vector3.Min(low, at[i]);
            high = Vector3.Max(high, at[i]);
        }

        var near = new List<Vector3Int>();
        foreach (var t in face.Skin)
        {
            Vector3 a = points[t.x], b = points[t.y], c = points[t.z];
            if (Mathf.Max(a.x, Mathf.Max(b.x, c.x)) > low.x - BrowRoom && Mathf.Min(a.x, Mathf.Min(b.x, c.x)) < high.x + BrowRoom
                && Mathf.Max(a.y, Mathf.Max(b.y, c.y)) > low.y - BrowRoom && Mathf.Min(a.y, Mathf.Min(b.y, c.y)) < high.y + BrowRoom) near.Add(t);
        }

        for (int i = 0; i < count; i++)
            if (Front(near, points, at[i].x, at[i].y, out float z)) at[i].z = z + BrowLift;

        // Skin that bulges out between the points
        var up = new float[count];
        foreach (var t in face.BrowFaces)
            foreach (var share in Between)
            {
                Vector3 p = at[t.x] * share.x + at[t.y] * share.y + at[t.z] * share.z;
                if (!Front(near, points, p.x, p.y, out float z)) continue;
                float more = z + BrowClear - p.z;
                if (share.x > 0f) up[t.x] = Mathf.Max(up[t.x], more);
                if (share.y > 0f) up[t.y] = Mathf.Max(up[t.y], more);
                if (share.z > 0f) up[t.z] = Mathf.Max(up[t.z], more);
            }

        for (int i = 0; i < count; i++)
        {
            Vector3 p = at[i] + Vector3.forward * up[i];
            foreach (int v in face.Brows[i].Front) points[v] = p;
            foreach (int v in face.Brows[i].Back) points[v] = p - Vector3.forward * BrowDeep;
        }
    }

    // Front-most skin at this place, seen from the front
    private static bool Front(List<Vector3Int> triangles, Vector3[] points, float x, float y, out float z)
    {
        z = float.MinValue;
        foreach (var t in triangles)
        {
            Vector3 a = points[t.x], b = points[t.y] - a, c = points[t.z] - a;
            float det = b.x * c.y - b.y * c.x;
            if (Mathf.Abs(det) < 1e-12f) continue;
            float u = ((x - a.x) * c.y - (y - a.y) * c.x) / det, w = (b.x * (y - a.y) - b.y * (x - a.x)) / det;
            if (u >= -1e-5f && w >= -1e-5f && u + w <= 1.00001f) z = Mathf.Max(z, a.z + u * b.z + w * c.z);
        }
        return z > float.MinValue;
    }
}

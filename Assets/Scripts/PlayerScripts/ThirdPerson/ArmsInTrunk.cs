using System.Collections.Generic;
using UnityEngine;

// How deep the arms are inside the trunk or each other, for keeping them apart while a gun is held.
// The trunk is a grid that knows how deep each place in it is; the arms are points all over their sleeves
public sealed class ArmsInTrunk
{
    private const float Cell = 0.02f;      // of the grid (m)
    private const float ArmCell = 0.05f;   // one point of a sleeve per this distance (m)
    private const float FromShoulder = 0.6f;   // the upper arm counts from here; before that it is always in the trunk
    private const float OtherArm = 0.3f;        // how much the arms touching each other counts against an arm in the trunk

    private const float Spread = 3f;   // how much of the sleeve is in the trunk counts besides the deepest place

    private struct Point { public Transform Bone; public Vector3 Local; }

    private sealed class Arm
    {
        public Transform Upper, Lower, Hand;
        public List<Point> Skin;
        public Vector3[] Places;
        public float UpperRadius, LowerRadius;
    }

    // The grid stands as the trunk does in the bind pose; each layer of it moves with the joint at its height
    private readonly Transform[] joints;
    private readonly Vector3[] jointFrom;
    private readonly Quaternion[] jointRest;
    private readonly Matrix4x4[] toGrid;
    private Vector3 corner;
    private int wide, high, deep;
    private float[] depth;

    private readonly Arm[] arms = new Arm[2];   // left, right

    // Call while the model stands in its bind pose
    public static ArmsInTrunk Read(SkinnedMeshRenderer smr, Dictionary<string, Transform> bones)
    {
        var mesh = smr.sharedMesh;
        return mesh != null && mesh.isReadable ? new ArmsInTrunk(smr, mesh, bones) : null;
    }

    private ArmsInTrunk(SkinnedMeshRenderer smr, Mesh mesh, Dictionary<string, Transform> named)
    {
        var verts = mesh.vertices;
        var weights = mesh.boneWeights;
        var tris = mesh.triangles;
        var bones = smr.bones;
        var place = smr.transform.localToWorldMatrix;
        for (int v = 0; v < verts.Length; v++) verts[v] = place.MultiplyPoint3x4(verts[v]);
        Transform Get(string name) => named[PlayerBody.Bone(name)];

        var taken = new HashSet<Vector3Int>();
        var samples = new List<Vector3>();
        List<Point> Skin(System.Func<Transform, Transform> onto, float cell)
        {
            var result = new List<Point>();
            taken.Clear();
            for (int t = 0; t < tris.Length; t += 3)
            {
                var bone = onto(bones[weights[tris[t]].boneIndex0]);
                if (bone == null) continue;
                Vector3 a = verts[tris[t]], b = verts[tris[t + 1]], c = verts[tris[t + 2]];
                samples.Clear();
                BodyMesh.Cover(a, b, c, cell, samples);
                foreach (var p in samples)
                    if (taken.Add(Vector3Int.FloorToInt(p / cell)))
                        result.Add(new Point { Bone = bone, Local = bone.InverseTransformPoint(p) });
            }
            return result;
        }

        joints = new[] { Get("Hips"), Get("Spine"), Get("Spine1"), Get("Spine2") };
        jointFrom = new Vector3[joints.Length];
        jointRest = new Quaternion[joints.Length];
        toGrid = new Matrix4x4[joints.Length];
        for (int j = 0; j < joints.Length; j++) { jointFrom[j] = joints[j].position; jointRest[j] = joints[j].rotation; }

        var middle = new HashSet<Transform>(joints) { Get("LeftShoulder"), Get("RightShoulder") };
        var faces = new List<Vector3>();
        for (int t = 0; t < tris.Length; t += 3)
            if (middle.Contains(bones[weights[tris[t]].boneIndex0]))
                for (int c = 0; c < 3; c++) faces.Add(verts[tris[t + c]]);
        Fill(faces);

        for (int i = 0; i < 2; i++)
        {
            string side = i == 0 ? "Left" : "Right";
            var arm = arms[i] = new Arm { Upper = Get(side + "Arm"), Lower = Get(side + "ForeArm"), Hand = Get(side + "Hand") };
            // Twist joints hang on the limb they belong to and only turn round it
            arm.Skin = Skin(b => b == arm.Upper || b == arm.Lower ? b
                               : b.name.StartsWith("Twist ") && (b.parent == arm.Upper || b.parent == arm.Lower) ? b.parent : null, ArmCell);
            Vector3 shoulder = arm.Upper.position, along = arm.Lower.position - shoulder;
            arm.Skin.RemoveAll(p => p.Bone == arm.Upper && Vector3.Dot(p.Bone.TransformPoint(p.Local) - shoulder, along) < along.sqrMagnitude * FromShoulder);
            arm.Places = new Vector3[arm.Skin.Count];
            arm.UpperRadius = Radius(arm.Skin, arm.Upper, arm.Lower);
            arm.LowerRadius = Radius(arm.Skin, arm.Lower, arm.Hand);
        }
    }

    private static float Radius(List<Point> skin, Transform limb, Transform next)
    {
        Vector3 axis = (next.position - limb.position).normalized;
        float sum = 0f;
        int count = 0;
        foreach (var p in skin)
        {
            if (p.Bone != limb) continue;
            sum += Vector3.Cross(p.Bone.TransformPoint(p.Local) - limb.position, axis).magnitude;
            count++;
        }
        return count > 0 ? sum / count : 0.04f;
    }

    // How far each cell of the trunk is from its skin to the front, back, left and right, whichever is least
    private void Fill(List<Vector3> faces)
    {
        if (faces.Count == 0) { depth = new float[0]; return; }
        Vector3 min = faces[0], max = faces[0];
        foreach (var p in faces) { min = Vector3.Min(min, p); max = Vector3.Max(max, p); }
        corner = min;
        wide = Mathf.CeilToInt((max.x - min.x) / Cell) + 1;
        high = Mathf.CeilToInt((max.y - min.y) / Cell) + 1;
        deep = Mathf.CeilToInt((max.z - min.z) / Cell) + 1;

        // Outermost skin along every line through the cells
        var back = new float[wide * high]; var front = new float[wide * high];
        var left = new float[deep * high]; var right = new float[deep * high];
        for (int i = 0; i < back.Length; i++) { back[i] = float.MaxValue; front[i] = float.MinValue; }
        for (int i = 0; i < left.Length; i++) { left[i] = float.MaxValue; right[i] = float.MinValue; }
        for (int t = 0; t < faces.Count; t += 3)
        {
            Vector3 a = faces[t] - corner, b = faces[t + 1] - corner, c = faces[t + 2] - corner;
            Cross(new Vector3(a.x, a.y, a.z), new Vector3(b.x, b.y, b.z), new Vector3(c.x, c.y, c.z), wide, back, front);
            Cross(new Vector3(a.z, a.y, a.x), new Vector3(b.z, b.y, b.x), new Vector3(c.z, c.y, c.x), deep, left, right);
        }

        depth = new float[wide * high * deep];
        for (int y = 0; y < high; y++)
            for (int z = 0; z < deep; z++)
                for (int x = 0; x < wide; x++)
                {
                    int across = y * wide + x, along = y * deep + z;
                    float px = x * Cell, pz = z * Cell;
                    float least = Mathf.Min(Mathf.Min(pz - back[across], front[across] - pz), Mathf.Min(px - left[along], right[along] - px));
                    depth[(y * deep + z) * wide + x] = Mathf.Max(0f, least);
                }
    }

    // Marks where a triangle crosses the lines that run along its third coordinate
    private void Cross(Vector3 a, Vector3 b, Vector3 c, int columns, float[] near, float[] far)
    {
        float area = (b.x - a.x) * (c.y - a.y) - (c.x - a.x) * (b.y - a.y);
        if (Mathf.Abs(area) < 1e-9f) return;
        int x0 = Mathf.CeilToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x)) / Cell), x1 = Mathf.Min(columns - 1, Mathf.FloorToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x)) / Cell));
        int y0 = Mathf.CeilToInt(Mathf.Min(a.y, Mathf.Min(b.y, c.y)) / Cell), y1 = Mathf.Min(high - 1, Mathf.FloorToInt(Mathf.Max(a.y, Mathf.Max(b.y, c.y)) / Cell));
        for (int y = Mathf.Max(0, y0); y <= y1; y++)
            for (int x = Mathf.Max(0, x0); x <= x1; x++)
            {
                float px = x * Cell, py = y * Cell;
                float u = ((b.x - px) * (c.y - py) - (c.x - px) * (b.y - py)) / area;
                float v = ((c.x - px) * (a.y - py) - (a.x - px) * (c.y - py)) / area;
                if (u < 0f || v < 0f || u + v > 1f) continue;
                float at = a.z * u + b.z * v + c.z * (1f - u - v);
                near[y * columns + x] = Mathf.Min(near[y * columns + x], at);
                far[y * columns + x] = Mathf.Max(far[y * columns + x], at);
            }
    }

    private float InTrunk(Vector3 p)
    {
        // The highest joint that is still below this place
        for (int j = joints.Length - 1; j >= 0; j--)
        {
            Vector3 q = toGrid[j].MultiplyPoint3x4(p);
            if (j > 0 && q.y + corner.y < jointFrom[j].y) continue;
            int x = Mathf.RoundToInt(q.x / Cell), y = Mathf.RoundToInt(q.y / Cell), z = Mathf.RoundToInt(q.z / Cell);
            return x < 0 || y < 0 || z < 0 || x >= wide || y >= high || z >= deep ? 0f : depth[(y * deep + z) * wide + x];
        }
        return 0f;
    }

    // Reads where trunk and arms are now. Call before Depth
    public void Refresh()
    {
        for (int j = 0; j < joints.Length; j++)
        {
            Quaternion turn = jointRest[j] * Quaternion.Inverse(joints[j].rotation);
            toGrid[j] = Matrix4x4.TRS(jointFrom[j] - corner - turn * joints[j].position, turn, Vector3.one);
        }
        foreach (var arm in arms)
            for (int i = 0; i < arm.Places.Length; i++) arm.Places[i] = arm.Skin[i].Bone.TransformPoint(arm.Skin[i].Local);
    }

    public float Depth(int side) => Depth(side, Quaternion.identity);

    // How deep this arm would be if it were turned like this about its shoulder (m)
    public float Depth(int side, Quaternion turn)
    {
        var arm = arms[side];
        Vector3 shoulder = arm.Upper.position;
        float most = 0f, sum = 0f;
        foreach (var at in arm.Places)
        {
            float d = InTrunk(shoulder + turn * (at - shoulder));
            most = Mathf.Max(most, d);
            sum += d;
        }
        return most * 0.5f + sum / Mathf.Max(1, arm.Places.Length) * Spread + OtherArm * Touching(arm, arms[1 - side], turn);
    }

    // How far two arms are into each other, as round tubes
    private static float Touching(Arm arm, Arm other, Quaternion turn)
    {
        Vector3 shoulder = arm.Upper.position;
        float deep = 0f;
        for (int i = 1; i < 8; i++)
        {
            Vector3 p = shoulder + turn * (Along(arm, i, out float mine) - shoulder);
            for (int j = 1; j < 8; j++) deep = Mathf.Max(deep, mine - Vector3.Distance(p, Along(other, j, out float its)) + its);
        }
        return deep;
    }

    // Seven places from the middle of the upper arm to the wrist
    private static Vector3 Along(Arm arm, int step, out float radius)
    {
        bool upper = step < 3;
        radius = upper ? arm.UpperRadius : arm.LowerRadius;
        return upper ? Vector3.Lerp(arm.Upper.position, arm.Lower.position, 0.35f + step * 0.2f)
                     : Vector3.Lerp(arm.Lower.position, arm.Hand.position, (step - 3) * 0.22f + 0.05f);
    }
}

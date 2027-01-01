using System.Collections.Generic;
using UnityEngine;

// Gives a body other proportions while the game runs: moves the joints and the skin with them.
// Joints keep their directions, so clips, grips and fingers still fit. The imported mesh is never changed.
public static class BodyShaper
{
    public const float MaxTop = 1.96f;     // top of the head (m); the collision goes up to 2
    public const float MaxReach = 0.42f;   // how far the trunk may stick out from the middle (m)

    private const float GunRoom = 0.04f;   // from the chest to the hands on a gun (m)

    private static readonly string[] Trunk = { "Hips", "Spine", "Spine1", "Spine2" };

    // How one joint's skin and children spread out from it
    private struct Grow
    {
        public Vector3 Axis;      // zero = scaled along the world's axes instead
        public float Along, Across;
        public Vector3 World;

        public Vector3 Apply(Vector3 d)
            => Axis == Vector3.zero ? Vector3.Scale(d, World) : d * Across + Axis * (Vector3.Dot(d, Axis) * (Along - Across));

        public Vector3 ApplyNormal(Vector3 n)
            => Axis == Vector3.zero ? new Vector3(n.x / World.x, n.y / World.y, n.z / World.z)
                                    : n / Across + Axis * (Vector3.Dot(n, Axis) * (1f / Along - 1f / Across));
    }

    // Call while the model stands in its bind pose at the origin. Returns the shape it really got: too tall or too wide gets reduced.
    // New meshes go into made; destroy them with the body.
    public static BodyShape Apply(BodyShape shape, Dictionary<string, Transform> bones, SkinnedMeshRenderer full, SkinnedMeshRenderer legs, List<UnityEngine.Object> made)
    {
        if (!full.sharedMesh.isReadable || (legs != null && !legs.sharedMesh.isReadable))
        {
            Debug.LogError($"[BodyShaper] '{full.name}' isn't readable; turn on Read/Write on its model.");
            return shape;
        }

        var order = new List<Transform>();
        foreach (var t in bones.Values) if (t.name.StartsWith("mixamorig:") || t.name.StartsWith("Twist ")) order.Add(t);
        order.Sort((a, b) => Depth(a).CompareTo(Depth(b)));
        var from = new Dictionary<Transform, Vector3>();
        foreach (var t in order) from[t] = t.position;

        var body = new Skin(full);
        var low = legs != null ? new Skin(legs) : null;
        float floor = body.Lowest(), top = body.Highest();

        // Legs give way first when the body gets too tall
        for (int i = 0; i < 4; i++)
        {
            var to = Places(shape, bones, order, from, out _);
            float tall = (top - from[Get(bones, "Head")].y) * shape.Head + to[Get(bones, "Head")].y - (to[Get(bones, "LeftFoot")].y - from[Get(bones, "LeftFoot")].y) - floor;
            if (tall <= MaxTop) break;
            float less = (tall - MaxTop) / BodyShape.NormalLeg;
            if (shape.Legs - less >= BodyShape.LegLimits.x) shape.Legs -= less * 1.01f;
            else { shape.Legs = BodyShape.LegLimits.x; shape.Torso *= 0.95f; }
        }

        // Then the belly, and the weight if that isn't enough. Arms have to reach round to a gun in front of the chest
        Dictionary<Transform, Vector3> places = null;
        for (int i = 0; i < 10; i++)
        {
            places = Places(shape, bones, order, from, out var grow);
            body.Move(grow, from, places);
            body.Belly(shape.Belly, bones, places);
            float over = body.Reach() - MaxReach;
            float missing = ArmNeeded(body, bones, places) - shape.Arms * BodyShape.NormalArm;
            if ((over <= 0.001f && missing <= 0.002f) || i == 9)
            {
                if (low != null) { low.Move(grow, from, places); low.Belly(shape.Belly, bones, places); }
                break;
            }
            if (over > 0.001f)
            {
                if (shape.Belly > 0f) shape.Belly = Mathf.Max(0f, shape.Belly - over * 1.15f);
                else shape.Weight *= MaxReach / (MaxReach + over) * 0.99f;
            }
            if (missing > 0.002f)
            {
                shape.Arms = Mathf.Min(shape.Arms + missing * 0.6f / BodyShape.NormalArm, BodyShape.ArmLimits.y);
                if (shape.Belly > 0f) shape.Belly = Mathf.Max(0f, shape.Belly - missing * 0.5f);
                else shape.Shoulders *= 1f - missing * 0.5f;
            }
        }

        float up = floor - body.Lowest();
        foreach (var t in order) t.position = places[t] + Vector3.up * up;
        body.Finish(up, made);
        if (low != null) low.Finish(up, made);
        return shape;
    }

    private static Transform Get(Dictionary<string, Transform> bones, string name) => bones[PlayerBody.Bone(name)];

    // Shortest arm that holds a gun with both hands in front of this chest (m)
    private static float ArmNeeded(Skin body, Dictionary<string, Transform> bones, Dictionary<Transform, Vector3> at)
    {
        Vector3 left = at[Get(bones, "LeftArm")], right = at[Get(bones, "RightArm")];
        float front = Mathf.Max(0f, body.ChestFront(left.y) - (left.z + right.z) * 0.5f) + GunRoom;
        float side = Vector3.Distance(left, right) * 0.5f;
        return Mathf.Sqrt(side * side + front * front);
    }

    private static int Depth(Transform t)
    {
        int n = 0;
        while (t.parent != null) { t = t.parent; n++; }
        return n;
    }

    // ===== Joints =====

    private static Dictionary<Transform, Vector3> Places(BodyShape s, Dictionary<string, Transform> bones, List<Transform> order,
                                                         Dictionary<Transform, Vector3> from, out Dictionary<Transform, Grow> grow)
    {
        grow = Grows(s, bones, order, from);
        var to = new Dictionary<Transform, Vector3>(order.Count);
        foreach (var t in order)
        {
            var p = t.parent;
            to[t] = p != null && to.TryGetValue(p, out var at) ? at + grow[p].Apply(from[t] - from[p]) : from[t];
        }
        return to;
    }

    private static Dictionary<Transform, Grow> Grows(BodyShape s, Dictionary<string, Transform> bones, List<Transform> order, Dictionary<Transform, Vector3> from)
    {
        float Length(string a, string b, string c) => Vector3.Distance(from[Get(bones, a)], from[Get(bones, b)]) + Vector3.Distance(from[Get(bones, b)], from[Get(bones, c)]);
        float leg = s.Legs * BodyShape.NormalLeg / Length("LeftUpLeg", "LeftLeg", "LeftFoot");
        float arm = s.Arms * BodyShape.NormalArm / Length("LeftArm", "LeftForeArm", "LeftHand");
        float hand = s.Hands * BodyShape.NormalHand / Vector3.Distance(from[Get(bones, "RightHand")], from[Get(bones, "RightHandMiddle1")]);
        float Thick(float share) => 1f + (s.Weight - 1f) * share;

        Grow Even(float size) => new Grow { World = Vector3.one * size };
        Grow Limb(string a, string b, float along, float across)
            => new Grow { Axis = (from[Get(bones, b)] - from[Get(bones, a)]).normalized, Along = along, Across = across };

        var result = new Dictionary<Transform, Grow>(order.Count);
        foreach (string name in Trunk)
        {
            float t = name == "Spine2" ? Thick(0.6f) : s.Weight;
            result[Get(bones, name)] = new Grow { World = new Vector3(name == "Spine2" ? t * s.Shoulders : t, s.Torso, t) };
        }
        result[Get(bones, "Neck")] = Even(1f);
        result[Get(bones, "Head")] = Even(s.Head);
        foreach (string side in new[] { "Left", "Right" })
        {
            result[Get(bones, side + "Shoulder")] = Limb(side + "Shoulder", side + "Arm", s.Shoulders, (Thick(0.35f) + Thick(0.6f)) * 0.5f);
            result[Get(bones, side + "Arm")] = Limb(side + "Arm", side + "ForeArm", arm, Thick(0.35f));
            result[Get(bones, side + "ForeArm")] = Limb(side + "ForeArm", side + "Hand", arm, Thick(0.25f));
            result[Get(bones, side + "Hand")] = Even(hand);
            result[Get(bones, side + "UpLeg")] = Limb(side + "UpLeg", side + "Leg", leg, Thick(0.55f));
            result[Get(bones, side + "Leg")] = Limb(side + "Leg", side + "Foot", leg, Thick(0.35f));
            result[Get(bones, side + "Foot")] = Even(1f);
        }
        // Fingers, toes and twist joints grow like what they hang on
        foreach (var t in order)
            if (!result.ContainsKey(t)) result[t] = t.parent != null && result.TryGetValue(t.parent, out var g) ? g : Even(1f);
        return result;
    }

    // ===== Skin =====

    // A skinned mesh's points in world space, and its copy in the making
    private sealed class Skin
    {
        private readonly SkinnedMeshRenderer smr;
        private readonly Mesh source;
        private readonly Transform[] bones;
        private readonly BoneWeight[] weights;
        private readonly Vector3[] rest, restNormals;
        private readonly Vector3[] points, normals;
        private readonly float[] trunk, hips, hands;
        private bool moved;

        public Skin(SkinnedMeshRenderer smr)
        {
            this.smr = smr;
            source = smr.sharedMesh;
            bones = smr.bones;
            weights = source.boneWeights;
            rest = source.vertices;
            restNormals = source.normals;
            points = new Vector3[rest.Length];
            normals = new Vector3[rest.Length];

            // The bind pose in world space, whatever the import did with scale and axes
            var binds = source.bindposes;
            var world = new Matrix4x4[bones.Length];
            var inTrunk = new float[bones.Length];
            var inHips = new float[bones.Length];
            var inHand = new float[bones.Length];
            for (int b = 0; b < bones.Length; b++)
            {
                world[b] = bones[b].localToWorldMatrix * binds[b];
                string n = bones[b].name;
                foreach (string t in Trunk) if (n == PlayerBody.Bone(t)) inTrunk[b] = 1f;
                if (n.EndsWith("UpLeg")) inHips[b] = 1f;
                if (n.Contains("Hand")) inHand[b] = 1f;
            }
            trunk = new float[rest.Length];
            hips = new float[rest.Length];
            hands = new float[rest.Length];
            for (int v = 0; v < rest.Length; v++)
            {
                var w = weights[v];
                var m = world[w.boneIndex0];
                rest[v] = m.MultiplyPoint3x4(rest[v]);
                if (restNormals.Length > 0) restNormals[v] = m.MultiplyVector(restNormals[v]).normalized;
                trunk[v] = Share(inTrunk, w);
                hips[v] = Share(inHips, w);
                hands[v] = Share(inHand, w);
            }
        }

        private static float Share(float[] of, in BoneWeight w)
            => of[w.boneIndex0] * w.weight0 + of[w.boneIndex1] * w.weight1 + of[w.boneIndex2] * w.weight2 + of[w.boneIndex3] * w.weight3;

        public void Move(Dictionary<Transform, Grow> grow, Dictionary<Transform, Vector3> from, Dictionary<Transform, Vector3> to)
        {
            var g = new Grow[bones.Length];
            var a = new Vector3[bones.Length];
            var b = new Vector3[bones.Length];
            for (int i = 0; i < bones.Length; i++) { g[i] = grow[bones[i]]; a[i] = from[bones[i]]; b[i] = to[bones[i]]; }

            moved = true;
            for (int v = 0; v < rest.Length; v++)
            {
                var w = weights[v];
                Vector3 p = Vector3.zero, n = Vector3.zero, r = rest[v], rn = restNormals.Length > 0 ? restNormals[v] : Vector3.up;
                Add(w.boneIndex0, w.weight0);
                Add(w.boneIndex1, w.weight1);
                Add(w.boneIndex2, w.weight2);
                Add(w.boneIndex3, w.weight3);
                points[v] = p;
                normals[v] = n.normalized;

                void Add(int i, float share)
                {
                    if (share <= 0f) return;
                    p += (g[i].Apply(r - a[i]) + b[i]) * share;
                    n += g[i].ApplyNormal(rn) * share;
                }
            }
        }

        // Pushes the front of the trunk out, most at the navel
        public void Belly(float size, Dictionary<string, Transform> bones, Dictionary<Transform, Vector3> at)
        {
            if (size <= 0f) return;
            Vector3 waist = at[Get(bones, "Spine")];
            float height = (waist.y + at[Get(bones, "Spine1")].y) * 0.5f - 0.02f;
            for (int v = 0; v < points.Length; v++)
            {
                float t = trunk[v] + hips[v];
                if (t <= 0f) continue;
                Vector3 p = points[v];
                float across = (p.x - waist.x) / 0.21f, up = (p.y - height) / 0.17f;
                p.z += size * t * Mathf.Exp(-across * across - up * up) * Mathf.Clamp01((p.z - waist.z) / 0.1f);
                points[v] = p;
            }
        }

        // How far the trunk sticks out from the middle
        public float Reach()
        {
            float far = 0f;
            for (int v = 0; v < points.Length; v++)
                if (trunk[v] > 0.5f) far = Mathf.Max(far, points[v].x * points[v].x + points[v].z * points[v].z);
            return Mathf.Sqrt(far);
        }

        // Front of the middle of the trunk, from the shoulders down to where a gun is held
        public float ChestFront(float shoulders)
        {
            float far = float.MinValue;
            for (int v = 0; v < points.Length; v++)
                if (trunk[v] > 0.5f && points[v].y > shoulders - 0.25f && Mathf.Abs(points[v].x) < 0.1f) far = Mathf.Max(far, points[v].z);
            return far;
        }

        public float Lowest() { float y = float.MaxValue; foreach (var p in Now()) y = Mathf.Min(y, p.y); return y; }
        public float Highest() { float y = float.MinValue; foreach (var p in Now()) y = Mathf.Max(y, p.y); return y; }
        private Vector3[] Now() => moved ? points : rest;

        public void Finish(float up, List<UnityEngine.Object> made)
        {
            var mesh = Object.Instantiate(source);
            mesh.name = source.name + " shaped";
            made.Add(mesh);

            var toLocal = smr.transform.worldToLocalMatrix;
            for (int v = 0; v < points.Length; v++) points[v] = toLocal.MultiplyPoint3x4(points[v] + Vector3.up * up);
            mesh.vertices = points;

            // Clothes are flat shaded and take new normals; hands are smooth and keep theirs
            if (restNormals.Length > 0)
            {
                mesh.RecalculateNormals();
                var fresh = mesh.normals;
                for (int v = 0; v < fresh.Length; v++)
                    if (hands[v] > 0f) fresh[v] = Vector3.Slerp(fresh[v], toLocal.MultiplyVector(normals[v]).normalized, hands[v] * 4f);
                mesh.normals = fresh;
            }

            var binds = new Matrix4x4[bones.Length];
            var place = smr.transform.localToWorldMatrix;
            for (int b = 0; b < bones.Length; b++) binds[b] = bones[b].worldToLocalMatrix * place;
            mesh.bindposes = binds;
            mesh.RecalculateBounds();
            smr.sharedMesh = mesh;

            // Bounds in the root bone's space, roomy enough for any pose
            var root = smr.rootBone != null ? smr.rootBone : smr.transform;
            smr.localBounds = new Bounds(root.InverseTransformPoint(place.MultiplyPoint3x4(mesh.bounds.center)), Vector3.one * (mesh.bounds.size.magnitude * 1.1f));
        }
    }
}

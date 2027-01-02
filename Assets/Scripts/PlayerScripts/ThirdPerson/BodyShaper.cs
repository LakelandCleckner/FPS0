using System.Collections.Generic;
using UnityEngine;

// Gives a body other proportions while the game runs: moves the joints and the skin with them.
// Joints keep their directions, so clips, grips and fingers still fit. The imported mesh is never changed.
public static class BodyShaper
{
    public const float MaxTop = 1.96f;     // top of the head (m); the collision goes up to 2
    public const float MaxReach = 0.42f;   // how far the trunk may stick out from the middle (m)

    private const float MaxThighs = 0.46f; // how far the thighs may stick out to the side (m)
    private const float MaxNeck = 0.13f;   // thickest neck, skin to bone (m)
    private const float GunRoom = 0.04f;   // from the chest to the hands on a gun (m)

    private const float ShortestLegs = 0.7f, LongestArms = 1.4f;   // as far as the limits below change them

    private static readonly string[] Trunk = { "Hips", "Spine", "Spine1", "Spine2" };

    // How one joint's skin and children spread out from it
    private struct Grow
    {
        public Vector3 Axis;      // zero = scaled along the world's axes instead
        public float Along, Across;
        public Vector3 World;
        public float Start, End;  // thickness at the limb's two ends; Across is halfway
        public float Length, From;   // of the limb, and where on it this joint sits (m)

        public bool Loose;           // neck only: its skin isn't stretched; the chin hangs on the head and pulls the rest along

        public Vector3 ApplyToSkin(Vector3 d)
        {
            if (!Loose) return Apply(d);
            float along = Vector3.Dot(d, Axis);
            return d * Across + Axis * (along * (1f - Across));
        }

        public Vector3 Apply(Vector3 d)
        {
            if (Axis == Vector3.zero) return Vector3.Scale(d, World);
            float along = Vector3.Dot(d, Axis), across = Thickness(along);
            return d * across + Axis * (along * (Along - across));
        }

        public Vector3 ApplyNormal(Vector3 n)
            => Axis == Vector3.zero ? new Vector3(n.x / World.x, n.y / World.y, n.z / World.z)
                                    : n / Across + Axis * (Vector3.Dot(n, Axis) * (1f / Along - 1f / Across));

        // Runs smoothly into the thickness of the neighbours
        private float Thickness(float along)
        {
            if (Length <= 0f) return Across;
            float at = Mathf.Clamp01((along + From) / Length);
            return at < 0.5f ? Mathf.SmoothStep(Start, Across, at * 2f) : Mathf.SmoothStep(Across, End, at * 2f - 1f);
        }
    }

    // Call while the model stands in its bind pose at the origin. Returns the shape it really got: too tall or too wide gets reduced.
    // New meshes go into made; destroy them with the body. eyes = how far the face sliders moved the right eye: apart, up, forward (m)
    public static BodyShape Apply(BodyShape shape, Dictionary<string, Transform> bones, SkinnedMeshRenderer full, SkinnedMeshRenderer legs, List<UnityEngine.Object> made, out Vector3 eyes)
    {
        eyes = Vector3.zero;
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
        var size = new Sizes(body, bones, from);
        eyes = body.Face(shape);
        float floor = body.Lowest(), top = body.Highest();
        shape.NeckWidth = Mathf.Min(shape.NeckWidth, MaxNeck / size.Neck);
        shape.Thigh = Mathf.Min(shape.Thigh, size.ThighRoom(MaxThighs, shape.Weight * shape.Hips));

        // Legs give way first when the body gets too tall
        for (int i = 0; i < 4; i++)
        {
            var to = Places(shape, bones, order, from, out _, size);
            float tall = (top - from[Get(bones, "Head")].y) * shape.Head + to[Get(bones, "Head")].y - to[Get(bones, "LeftFoot")].y + (from[Get(bones, "LeftFoot")].y - floor) * shape.Feet;
            if (tall <= MaxTop) break;
            float less = (tall - MaxTop) / BodyShape.NormalLeg;
            if (shape.Legs - less >= ShortestLegs) shape.Legs -= less * 1.01f;
            else { shape.Legs = Mathf.Min(shape.Legs, ShortestLegs); shape.Torso *= 0.95f; }
        }

        // Then the belly, and the weight if that isn't enough. Arms have to reach round to a gun in front of the chest
        Dictionary<Transform, Vector3> places = null;
        for (int i = 0; i < 10; i++)
        {
            places = Places(shape, bones, order, from, out var grow, size);
            body.Move(grow, from, places);
            body.Bulge(shape, bones, places);
            float over = body.Reach() - MaxReach;
            float missing = ArmNeeded(body, bones, places) - shape.Arms * BodyShape.NormalArm;
            if ((over <= 0.001f && missing <= 0.002f) || i == 9)
            {
                if (low != null) { low.Move(grow, from, places); low.Bulge(shape, bones, places); }
                break;
            }
            if (over > 0.001f)
            {
                if (body.ReachIsBehind && shape.Butt > 0f) shape.Butt = Mathf.Max(0f, shape.Butt - over * 1.15f);
                else if (!body.ReachIsBehind && shape.Belly > 0f) shape.Belly = Mathf.Max(0f, shape.Belly - over * 1.15f);
                else shape.Weight *= MaxReach / (MaxReach + over) * 0.99f;
            }
            if (missing > 0.002f)
            {
                shape.Arms = Mathf.Min(shape.Arms + missing * 0.6f / BodyShape.NormalArm, LongestArms);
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

    // The sliders that give this model as it was made, as near as their ranges allow. Call like Apply
    public static BodyShape Natural(Dictionary<string, Transform> bones, SkinnedMeshRenderer full)
    {
        var shape = new BodyShape { Feet = 1f, NeckWidth = 1f, Weight = 1f, Torso = 1f, Shoulders = 1f, Chest = 1f, Hips = 1f, Head = 1f };
        if (full.sharedMesh.isReadable)
        {
            var from = new Dictionary<Transform, Vector3>();
            foreach (var t in bones.Values) from[t] = t.position;
            float Length(string a, string b) => Vector3.Distance(from[Get(bones, a)], from[Get(bones, b)]);
            var size = new Sizes(new Skin(full), bones, from);
            shape.Legs = (Length("LeftUpLeg", "LeftLeg") + Length("LeftLeg", "LeftFoot")) / BodyShape.NormalLeg;
            shape.Arms = (Length("LeftArm", "LeftForeArm") + Length("LeftForeArm", "LeftHand")) / BodyShape.NormalArm;
            shape.Hands = Length("RightHand", "RightHandMiddle1") / BodyShape.NormalHand;
            shape.Thigh = size.Thigh;
            shape.Calf = size.Calf;
            shape.UpperArm = size.UpperArm;
            shape.Forearm = size.Forearm;
            shape.NeckLength = size.NeckLength;
        }
        if (SkinColor.Of(full.sharedMaterial, out var skin))
        {
            SkinColor.Closest(skin, out shape.SkinTone, out shape.SkinWarmth);
            shape.OwnSkin = true;
            shape.PickedSkin = skin;
        }
        foreach (var slider in BodyShape.All)
        {
            ref float value = ref slider.Of(ref shape);
            value = Mathf.Clamp(value, slider.Min, slider.Max);
        }
        return shape;
    }

    // ===== First person arms =====

    // First person arms as thick as this body's. Their length, wrists and hands stay, so every gun animation still fits
    public static Mesh Arms(in BodyShape shape, SkinnedMeshRenderer arms, List<UnityEngine.Object> made)
    {
        var source = arms.sharedMesh;
        if (!source.isReadable)
        {
            Debug.LogError($"[BodyShaper] '{arms.name}' isn't readable; turn on Read/Write on its model.");
            return source;
        }

        var bones = arms.bones;
        var binds = source.bindposes;
        var weights = source.boneWeights;
        var points = source.vertices;
        int Find(string name) => System.Array.FindIndex(bones, b => b != null && b.name == name);
        int first = Find("hand_l");
        if (first < 0) return source;
        var place = bones[first].localToWorldMatrix * binds[first];   // from the mesh to metres
        var back = place.inverse;
        for (int v = 0; v < points.Length; v++) points[v] = place.MultiplyPoint3x4(points[v]);

        var grow = new Grow[bones.Length];
        var start = new Vector3[bones.Length];
        var moves = new bool[bones.Length];
        foreach (string side in new[] { "_l", "_r" })
        {
            int upper = Find("upperArm" + side), lower = Find("lowerArm" + side), hand = Find("hand" + side);
            if (upper < 0 || lower < 0 || hand < 0) continue;
            Vector3 At(int b) => place.MultiplyPoint3x4(binds[b].inverse.MultiplyPoint3x4(Vector3.zero));
            Vector3 shoulder = At(upper), elbow = At(lower), wrist = At(hand);
            bool OnUpper(int b) => b == upper;
            bool OnLower(int b) => b == lower || (bones[b] != null && bones[b].name.StartsWith("twist_") && bones[b].name.EndsWith("_arm" + side));
            float up = shape.UpperArm / Thickness(OnUpper, shoulder, elbow), low = shape.Forearm / Thickness(OnLower, elbow, wrist);
            float bend = Mathf.Sqrt(up * low);
            for (int b = 0; b < bones.Length; b++)
            {
                bool above = OnUpper(b);
                if (!above && !OnLower(b)) continue;
                Vector3 a = above ? shoulder : elbow, d = (above ? elbow : wrist) - a;
                moves[b] = true;
                start[b] = a;
                grow[b] = new Grow { Axis = d.normalized, Along = 1f, Start = above ? up : bend, Across = above ? up : low, End = above ? bend : 1f, Length = d.magnitude };
            }
        }

        for (int v = 0; v < points.Length; v++)
        {
            var w = weights[v];
            Vector3 r = points[v], p = Vector3.zero;
            Add(w.boneIndex0, w.weight0);
            Add(w.boneIndex1, w.weight1);
            Add(w.boneIndex2, w.weight2);
            Add(w.boneIndex3, w.weight3);
            points[v] = back.MultiplyPoint3x4(p);

            void Add(int b, float share)
            {
                if (share > 0f) p += (moves[b] ? start[b] + grow[b].Apply(r - start[b]) : r) * share;
            }
        }

        var mesh = Object.Instantiate(source);
        mesh.name = source.name + " shaped";
        made.Add(mesh);
        mesh.vertices = points;
        mesh.RecalculateBounds();
        return mesh;

        // Average distance from the bone to the skin round the middle half
        float Thickness(System.Func<int, bool> on, Vector3 a, Vector3 b)
        {
            Vector3 axis = (b - a).normalized;
            float length = (b - a).magnitude, sum = 0f;
            int count = 0;
            for (int v = 0; v < points.Length; v++)
            {
                if (!on(weights[v].boneIndex0)) continue;
                Vector3 d = points[v] - a;
                float along = Vector3.Dot(d, axis);
                if (along < length * 0.25f || along > length * 0.75f) continue;
                sum += (d - axis * along).magnitude;
                count++;
            }
            return count > 0 ? sum / count : 0.025f;
        }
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
                                                         Dictionary<Transform, Vector3> from, out Dictionary<Transform, Grow> grow, Sizes size)
    {
        grow = Grows(s, bones, order, from, size);
        var to = new Dictionary<Transform, Vector3>(order.Count);
        foreach (var t in order)
        {
            var p = t.parent;
            to[t] = p != null && to.TryGetValue(p, out var at) ? at + grow[p].Apply(from[t] - from[p]) : from[t];
            // Thick thighs push the legs apart
            if (!t.name.EndsWith("UpLeg")) continue;
            var spread = to[t];
            spread.x = Mathf.Sign(spread.x) * Mathf.Max(Mathf.Abs(spread.x), size.ThighInside * s.Thigh / size.Thigh);
            to[t] = spread;
        }
        return to;
    }

    private static Dictionary<Transform, Grow> Grows(BodyShape s, Dictionary<string, Transform> bones, List<Transform> order, Dictionary<Transform, Vector3> from, Sizes size)
    {
        float Length(string a, string b, string c) => Vector3.Distance(from[Get(bones, a)], from[Get(bones, b)]) + Vector3.Distance(from[Get(bones, b)], from[Get(bones, c)]);
        float leg = s.Legs * BodyShape.NormalLeg / Length("LeftUpLeg", "LeftLeg", "LeftFoot");
        float arm = s.Arms * BodyShape.NormalArm / Length("LeftArm", "LeftForeArm", "LeftHand");
        float hand = s.Hands * BodyShape.NormalHand / Vector3.Distance(from[Get(bones, "RightHand")], from[Get(bones, "RightHandMiddle1")]);
        float Thick(float share) => 1f + (s.Weight - 1f) * share;

        float thigh = s.Thigh / size.Thigh, calf = s.Calf / size.Calf, upper = s.UpperArm / size.UpperArm, fore = s.Forearm / size.Forearm;
        float neck = s.NeckWidth, shoulder = (upper + Thick(0.6f)) * 0.5f;
        float Joint(float a, float b) => Mathf.Sqrt(a * b);

        Grow Even(float by) => new Grow { World = Vector3.one * by };
        Grow Limb(string a, string b, float along, float start, float across, float end)
        {
            Vector3 d = from[Get(bones, b)] - from[Get(bones, a)];
            return new Grow { Axis = d.normalized, Along = along, Start = start, Across = across, End = end, Length = d.magnitude };
        }

        var result = new Dictionary<Transform, Grow>(order.Count);
        foreach (string name in Trunk)
        {
            bool chest = name == "Spine2";
            float t = chest ? Thick(0.6f) : s.Weight;
            result[Get(bones, name)] = new Grow { World = new Vector3(t * (chest ? s.Shoulders : name == "Hips" ? s.Hips : 1f), s.Torso, t * (chest ? s.Chest : 1f)) };
        }
        var throat = Limb("Neck", "Head", s.NeckLength / size.NeckLength, neck, neck, neck);
        throat.Loose = true;
        result[Get(bones, "Neck")] = throat;
        result[Get(bones, "Head")] = Even(s.Head);
        foreach (string side in new[] { "Left", "Right" })
        {
            result[Get(bones, side + "Shoulder")] = Limb(side + "Shoulder", side + "Arm", s.Shoulders, shoulder, shoulder, shoulder);
            result[Get(bones, side + "Arm")] = Limb(side + "Arm", side + "ForeArm", arm, shoulder, upper, Joint(upper, fore));
            result[Get(bones, side + "ForeArm")] = Limb(side + "ForeArm", side + "Hand", arm, Joint(upper, fore), fore, Joint(fore, hand));
            result[Get(bones, side + "Hand")] = Even(hand);
            result[Get(bones, side + "UpLeg")] = Limb(side + "UpLeg", side + "Leg", leg, thigh, thigh, Joint(thigh, calf));
            result[Get(bones, side + "Leg")] = Limb(side + "Leg", side + "Foot", leg, Joint(thigh, calf), calf, Joint(calf, s.Feet));
            result[Get(bones, side + "Foot")] = Even(s.Feet);
        }
        // Fingers, toes and twist joints grow like what they hang on
        foreach (var t in order)
        {
            if (result.ContainsKey(t)) continue;
            var g = t.parent != null && result.TryGetValue(t.parent, out var above) ? above : Even(1f);
            if (g.Axis != Vector3.zero) g.From += Vector3.Dot(from[t] - from[t.parent], g.Axis);
            result[t] = g;
        }
        return result;
    }

    // How thick the model is, in the same measure as the sliders
    private sealed class Sizes
    {
        public readonly float Thigh, Calf, UpperArm, Forearm, Neck, NeckLength;
        public readonly float ThighInside, ThighOutside;   // from the hip joint to the sides (m)
        private readonly float hip;

        public Sizes(Skin body, Dictionary<string, Transform> bones, Dictionary<Transform, Vector3> from)
        {
            float Of(string a, string b) => body.Thickness(Get(bones, a), from[Get(bones, a)], from[Get(bones, b)]);
            Thigh = Of("LeftUpLeg", "LeftLeg");
            Calf = Of("LeftLeg", "LeftFoot");
            UpperArm = Of("LeftArm", "LeftForeArm");
            Forearm = Of("LeftForeArm", "LeftHand");
            Neck = Of("Neck", "Head");
            NeckLength = Vector3.Distance(from[Get(bones, "Neck")], from[Get(bones, "Head")]);
            hip = Mathf.Abs(from[Get(bones, "LeftUpLeg")].x);
            body.Sides(Get(bones, "LeftUpLeg"), from[Get(bones, "LeftUpLeg")], from[Get(bones, "LeftLeg")], out ThighInside, out ThighOutside);
        }

        // Thickest thigh that stays within this distance from the middle
        public float ThighRoom(float far, float wider)
        {
            float joint = hip * wider;
            return Thigh * Mathf.Min((far - joint) / ThighOutside, Mathf.Max(joint / ThighInside, far / (ThighInside + ThighOutside)));
        }
    }

    // ===== Skin =====

    // A skinned mesh's points in world space, and its copy in the making
    private sealed class Skin
    {
        private readonly SkinnedMeshRenderer smr;
        private readonly Mesh source;
        private readonly Transform[] bones;
        private readonly BoneWeight[] weights;
        private readonly Matrix4x4[] world;   // from the mesh to world space, per bone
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
            world = new Matrix4x4[bones.Length];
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

        // Before anything else moves the points
        public Vector3 Face(in BodyShape shape) => FaceShaper.Apply(source, world, weights, rest, shape);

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
                    p += (g[i].ApplyToSkin(r - a[i]) + b[i]) * share;
                    n += g[i].ApplyNormal(rn) * share;
                }
            }
        }

        // Pushes the belly out to the front, most at the navel, and the butt to the back and a little to the sides
        public void Bulge(in BodyShape shape, Dictionary<string, Transform> bones, Dictionary<Transform, Vector3> at)
        {
            if (shape.Belly <= 0f && shape.Butt <= 0f) return;
            Vector3 waist = at[Get(bones, "Spine")];
            float navel = (waist.y + at[Get(bones, "Spine1")].y) * 0.5f - 0.02f;
            float seat = at[Get(bones, "LeftUpLeg")].y - 0.015f;
            for (int v = 0; v < points.Length; v++)
            {
                float t = trunk[v] + hips[v];
                if (t <= 0f) continue;
                Vector3 p = points[v];
                float x = p.x - waist.x, z = p.z - waist.z;
                float across = x / 0.21f, up = (p.y - navel) / 0.17f;
                p.z += shape.Belly * t * Mathf.Exp(-across * across - up * up) * Mathf.Clamp01(z / 0.1f);

                float cheek = (Mathf.Abs(x) - 0.085f) / 0.106f, high = (p.y - seat) / 0.135f;
                p.z -= shape.Butt * t * Mathf.Exp(-cheek * cheek - high * high) * Mathf.Clamp01(-z / 0.07f);
                p.x += Mathf.Sign(x) * shape.Butt * 0.35f * t * Mathf.Exp(-high * high) * Mathf.Clamp01(Mathf.Abs(x) / 0.12f);
                points[v] = p;
            }
        }

        // How far the trunk sticks out from the middle, and whether that is at the back
        public float Reach()
        {
            float far = 0f;
            for (int v = 0; v < points.Length; v++)
            {
                float d = points[v].x * points[v].x + points[v].z * points[v].z;
                if (trunk[v] <= 0.5f || d <= far) continue;
                far = d;
                ReachIsBehind = points[v].z < 0f;
            }
            return Mathf.Sqrt(far);
        }

        public bool ReachIsBehind { get; private set; }

        // Average distance from the bone to the skin round the middle half of a limb
        public float Thickness(Transform limb, Vector3 a, Vector3 b)
        {
            Vector3 axis = (b - a).normalized;
            float length = (b - a).magnitude, sum = 0f;
            int count = 0;
            for (int v = 0; v < rest.Length; v++)
            {
                if (!On(v, limb)) continue;
                Vector3 d = rest[v] - a;
                float along = Vector3.Dot(d, axis);
                if (along < length * 0.25f || along > length * 0.75f) continue;
                sum += (d - axis * along).magnitude;
                count++;
            }
            return count > 0 ? sum / count : 0.05f;
        }

        // How far the upper half of a limb reaches to the body's middle and away from it
        public void Sides(Transform limb, Vector3 a, Vector3 b, out float inside, out float outside)
        {
            inside = outside = 0.01f;
            float middle = (a.y + b.y) * 0.5f, side = Mathf.Sign(a.x);
            for (int v = 0; v < rest.Length; v++)
            {
                if (!On(v, limb) || rest[v].y > a.y || rest[v].y < middle) continue;
                float x = (rest[v].x - a.x) * side;
                inside = Mathf.Max(inside, -x);
                outside = Mathf.Max(outside, x);
            }
        }

        // Twist joints hang on the limb they belong to
        private bool On(int v, Transform limb)
        {
            var bone = bones[weights[v].boneIndex0];
            return bone == limb || (bone.name.StartsWith("Twist ") && bone.parent == limb);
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
            mesh.ClearBlendShapes();   // the face sliders are in the points already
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

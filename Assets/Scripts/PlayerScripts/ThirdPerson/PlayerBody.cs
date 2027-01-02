using System.Collections.Generic;
using UnityEngine;
using Combat.Core;
using Combat.Saving;

// Swaps the player's body: builds any model with the shared skeleton into a working third person body
[DefaultExecutionOrder(-50)]
public class PlayerBody : MonoBehaviour
{
    private const string ArmsMeshName = "FPS_Arms_Mesh";
    private const string ChoiceKey = "FPS0.TestBody";
    private const float NormalEyeHeight = 1.56f;

    [Tooltip("Bodies to pick from.")]
    [SerializeField] private PlayerBodySO[] bodies;
    [Tooltip("Body used until another one is picked.")]
    [SerializeField] private int startBody = 0;
    [Tooltip("The body already in the prefab.")]
    [SerializeField] private GameObject prefabModel;

    private Animator prefabBody;
    private RuntimeAnimatorController controller;
    private HumanDescription skeletonMap;
    private SkinnedMeshRenderer armsMesh;
    private PlayerCrouch crouch;
    private Transform prefabHead;
    private Quaternion prefabHeadRest;
    private const float TrunkCell = 0.03f;   // distance between the points that keep guns out of the body (m)
    private const float SkullCell = 0.012f;
    private Ready built;
    private int index;

    // A body that is built but may not be in use yet
    private sealed class Ready
    {
        public GameObject Model;
        public SkinnedMeshRenderer Skin;
        public readonly List<UnityEngine.Object> Made = new List<UnityEngine.Object>();   // avatar and meshes, destroyed with the model
        public BodyFit Fit;
        public BodyShape Shape;
        public readonly List<SkinColor.Paint> Paints = new List<SkinColor.Paint>();

        public void Destroy()
        {
            if (Model != null) { Model.SetActive(false); Object.Destroy(Model); }
            foreach (var o in Made) Object.Destroy(o);
        }
    }

    public BodyVisibility Visibility { get; private set; }
    // How tall this body is next to the normal one; enemies scale the heights they aim at and hide from by it
    public float SizeShare { get; private set; } = 1f;
    // Sliders of the body in use, within the size limits; null = the model as it was made
    public BodyShape? Shape { get; private set; }
    // The same sliders as they were picked, before the size limits
    public BodyShape? Picked { get; private set; }
    // The profile's own body, which may not be the one in use; null = none made yet
    public CharacterData Character { get; private set; }
    public event System.Action CharacterChanged;
    public BodyFit Fit { get; private set; }
    // The whole body's mesh; null while the prefab's own body is in use
    public SkinnedMeshRenderer Skin => built?.Skin;
    public string CurrentName => bodies != null && index < bodies.Length && bodies[index] != null ? bodies[index].name : "none";

    private void Awake()
    {
        prefabBody = prefabModel != null ? prefabModel.GetComponent<Animator>() : null;
        if (prefabBody == null) return;
        controller = prefabBody.runtimeAnimatorController;
        skeletonMap = ReadSkeletonMap(prefabBody);
        Visibility = prefabBody.GetComponent<BodyVisibility>();
        prefabModel.AddComponent<BodySway>();
        crouch = GetComponent<PlayerCrouch>();
        foreach (var t in prefabBody.GetComponentsInChildren<Transform>(true))
            if (t.name == Bone("Head")) { prefabHead = t; break; }
        if (prefabHead != null) prefabHeadRest = Quaternion.Inverse(prefabBody.transform.rotation) * prefabHead.rotation;
        foreach (var r in GetComponentsInChildren<SkinnedMeshRenderer>(true))
            if (r.name == ArmsMeshName) { armsMesh = r; break; }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        startBody = PlayerPrefs.GetInt(ChoiceKey, startBody);
        gameObject.AddComponent<PlayerBodyTester>();
#endif
        if (!UseCharacter() && bodies != null && bodies.Length > 0) Use(Mathf.Clamp(startBody, 0, bodies.Length - 1));
    }

    private void OnDestroy() => Clear();

    // ===== Character =====

    // The body from the save. Used when this wakes up, or right away if it already has
    public void LoadCharacter(CharacterData saved)
    {
        if (saved == null || string.IsNullOrEmpty(saved.body)) return;
        Character = saved;
        if (prefabBody != null) UseCharacter();
    }

    // Makes the body in use the profile's own
    public void KeepCharacter()
    {
        if (!Picked.HasValue) return;
        if (string.IsNullOrEmpty(bodies[index].id))
        {
            Debug.LogWarning($"[PlayerBody] '{bodies[index].name}' has no id, so this character isn't saved.");
            return;
        }
        Character = CharacterData.From(bodies[index].id, Picked.Value, Character);
        CharacterChanged?.Invoke();
    }

    private bool UseCharacter()
    {
        if (Character == null || bodies == null) return false;
        int i = System.Array.FindIndex(bodies, b => b != null && b.model != null && b.id == Character.body);
        if (i < 0)
        {
            Debug.LogWarning($"[PlayerBody] Body '{Character.body}' not found; the saved character is kept but not used.");
            return false;
        }
        return Use(i, Character.ToShape(Character.Complete ? default : Natural(i)), anywhere: true);
    }

    // False when the next body doesn't fit in this spot
    public bool Next()
    {
        if (bodies == null || bodies.Length == 0) return false;
        int next = (index + 1) % bodies.Length;
        if (crouch != null && bodies[next] != null && !crouch.MakeRoom(BodyFit.Typed(bodies[next]))) return false;
        Use(next);
        PlayerPrefs.SetInt(ChoiceKey, index);
        return true;
    }

    public void Use(int i) => Use(i, null);

    // Body of this number in the list, reshaped by the sliders. False when it can't be built or doesn't fit in this spot.
    // goOn = its animation carries on where the last body's was; anywhere = without looking for room, for a player who is being placed
    public bool Use(int i, BodyShape? shape, bool goOn = false, bool anywhere = false)
    {
        var body = bodies[i];
        if (body == null || prefabBody == null) return false;

        Ready next = null;
        if (body.model != null) next = Build(body, shape);
        if (shape.HasValue)
        {
            if (next == null) return false;
            if (!anywhere && crouch != null && !crouch.MakeRoom(next.Fit)) { next.Destroy(); return false; }
        }

        index = i;
        var mode = Visibility != null ? Visibility.Current : BodyVisibility.Mode.FirstPerson;
        var motion = goOn && built != null && next != null ? new Motion(built.Model.GetComponent<Animator>()) : null;
        Clear();
        built = next;
        if (built != null) built.Model.SetActive(true);
        prefabBody.gameObject.SetActive(built == null);
        Fit = built != null ? built.Fit : BodyFit.Typed(body);
        Shape = built != null && shape.HasValue ? built.Shape : (BodyShape?)null;
        Picked = Shape.HasValue ? shape : null;

        Visibility = (built != null ? built.Model : prefabBody.gameObject).GetComponent<BodyVisibility>();
        if (Visibility != null) Visibility.SetMode(mode);
        if (motion != null)
        {
            built.Model.GetComponent<ThirdPersonWeapon>().HoldNow();
            motion.GiveTo(built.Model.GetComponent<Animator>());
        }
        SwapArms(body.arms, Shape.HasValue ? built : null);

        if (built == null) GiveEyes(prefabBody.GetComponent<ThirdPersonWeapon>(), prefabHead, prefabHeadRest, Fit);
        if (crouch != null) crouch.SetBody(Fit);
        SizeShare = Fit.EyeHeight.x / NormalEyeHeight;
        return true;
    }

    // Another skin color on the reshaped body in use, without building it again. False when there is none
    public bool SetSkin(in BodyShape from)
    {
        if (built == null || !Shape.HasValue) return false;
        Shape = built.Shape = WithSkin(Shape.Value, from);
        Picked = WithSkin(Picked.Value, from);
        foreach (var paint in built.Paints) paint.Set(from.Skin);
        return true;
    }

    private static BodyShape WithSkin(BodyShape shape, in BodyShape from)
    {
        shape.SkinTone = from.SkinTone;
        shape.SkinWarmth = from.SkinWarmth;
        shape.OwnSkin = from.OwnSkin;
        shape.PickedSkin = from.PickedSkin;
        return shape;
    }

    public int Current => index;
    public int Count => bodies != null ? bodies.Length : 0;
    // Name of a body that can be reshaped; null for one that can't
    public string ModelName(int i) => bodies[i] != null && bodies[i].model != null ? bodies[i].name : null;

    // Whether the face sliders do anything on this body
    public bool HasFace(int i)
    {
        foreach (var r in bodies[i].model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            if (FaceShaper.Has(r.sharedMesh)) return true;
        return false;
    }

    // The sliders that give this body as its model was made
    public BodyShape Natural(int i)
    {
        var go = Instantiate(bodies[i].model, Vector3.zero, Quaternion.identity);
        var bones = new Dictionary<string, Transform>();
        foreach (var t in go.GetComponentsInChildren<Transform>(true)) bones[t.name] = t;
        var shape = new BodyShape();
        foreach (var r in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            if (r.name != "Legs") { shape = BodyShaper.Natural(bones, r); break; }
        go.SetActive(false);
        Destroy(go);
        return shape;
    }

    // What an Animator is playing, for the next body's one
    private sealed class Motion
    {
        private readonly List<(AnimatorControllerParameter of, float value)> values = new List<(AnimatorControllerParameter, float)>();
        private readonly List<(int state, float time, float weight)> layers = new List<(int, float, float)>();

        public Motion(Animator from)
        {
            foreach (var p in from.parameters)
            {
                if (p.type == AnimatorControllerParameterType.Float) values.Add((p, from.GetFloat(p.nameHash)));
                else if (p.type == AnimatorControllerParameterType.Int) values.Add((p, from.GetInteger(p.nameHash)));
                else if (p.type == AnimatorControllerParameterType.Bool) values.Add((p, from.GetBool(p.nameHash) ? 1f : 0f));
            }
            for (int i = 0; i < from.layerCount; i++)
            {
                var state = from.GetCurrentAnimatorStateInfo(i);
                layers.Add((state.fullPathHash, state.normalizedTime, from.GetLayerWeight(i)));
            }
        }

        public void GiveTo(Animator to)
        {
            foreach (var (p, value) in values)
            {
                if (to.IsParameterControlledByCurve(p.nameHash)) continue;
                if (p.type == AnimatorControllerParameterType.Float) to.SetFloat(p.nameHash, value);
                else if (p.type == AnimatorControllerParameterType.Int) to.SetInteger(p.nameHash, (int)value);
                else to.SetBool(p.nameHash, value > 0f);
            }
            for (int i = 0; i < layers.Count && i < to.layerCount; i++)
            {
                to.SetLayerWeight(i, layers[i].weight);
                to.Play(layers[i].state, i, layers[i].time);
            }
        }
    }

    // The body a number stands for: always the same one. Alternates between the models
    public bool UseRandom(int number)
    {
        var models = new List<int>();
        for (int i = 0; bodies != null && i < bodies.Length; i++) if (bodies[i] != null && bodies[i].model != null) models.Add(i);
        return models.Count > 0 && Use(models[(number + models.Count - 1) % models.Count], BodyShape.Random(number));
    }

    // Tells the held gun where this body's eyes are; headRest is the head's turn while the model stands in its rest pose
    private static void GiveEyes(ThirdPersonWeapon gun, Transform head, Quaternion headRest, in BodyFit fit)
    {
        if (gun == null || head == null) return;
        gun.SetEyes(head, Quaternion.Inverse(headRest) * new Vector3(0f, fit.EyesFromHead.x, fit.EyesFromHead.y), Quaternion.Inverse(headRest) * Vector3.right * (1f + fit.EyesApart / ThirdPersonWeapon.AimEye));

        // A plain head shape round the eyes, until the real one is known
        var egg = new List<Vector3>();
        var middle = new Vector3(0f, fit.EyesFromHead.x, fit.EyesFromHead.y - 0.1f);
        for (int around = 0; around < 16; around++)
            for (int ring = 1; ring < 10; ring++)
                egg.Add(Quaternion.Inverse(headRest) * (middle + Vector3.Scale(Quaternion.Euler(ring * 18f - 90f, around * 22.5f, 0f) * Vector3.forward, new Vector3(0.118f, 0.145f, 0.135f))));
        gun.SetFace(egg);
    }

    private void Clear()
    {
        if (built != null) built.Destroy();
        built = null;
    }

    // ===== Body =====

    // Comes back switched off
    private Ready Build(PlayerBodySO body, BodyShape? shape)
    {
        var ready = new Ready();
        // The avatar is measured at the origin with nothing above it
        var go = Instantiate(body.model, Vector3.zero, Quaternion.identity);
        go.name = body.model.name;
        ready.Model = go;

        var bones = new Dictionary<string, Transform>();
        foreach (var t in go.GetComponentsInChildren<Transform>(true)) bones[t.name] = t;
        var old = new Dictionary<string, Transform>();
        foreach (var t in prefabBody.GetComponentsInChildren<Transform>(true))
            if (!old.ContainsKey(t.name)) old[t.name] = t;

        SkinnedMeshRenderer full = null, legs = null;
        foreach (var r in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            if (r.name == "Legs") legs = r; else full = r;

        if (full == null)
        {
            Debug.LogError($"[PlayerBody] '{body.name}' has no skinned mesh; set its model's Rig to Generic. Keeping the prefab's body.");
            ready.Destroy();
            return null;
        }

        ready.Skin = full;
        ready.Fit = BodyFit.Typed(body);
        if (shape.HasValue)
        {
            ready.Shape = BodyShaper.Apply(shape.Value, bones, full, legs, ready.Made, out var eyes);
            ready.Fit = BodyFit.Measure(body, ready.Shape, bones, full, eyes);
            SkinColor.Prepare(full, ready.Made, ready.Paints);
            if (legs != null) SkinColor.Prepare(legs, ready.Made, ready.Paints);
            foreach (var paint in ready.Paints) paint.Set(ready.Shape.Skin);
        }

        // Rest pose data has to be read before the avatar pose is set
        var trunk = TrunkPoints(full, bones);
        var skull = SkullPoints(full, bones);
        var arms = ArmsInTrunk.Read(full, bones);
        var head = bones[Bone("Head")];
        Quaternion headRest = head.rotation;
        var twist = go.AddComponent<BodyTwist>();
        twist.Setup(bones);
        bool closes = go.AddComponent<BodyFingers>().Setup(bones);
        var avatar = MakeAvatar(go, bones);
        if (avatar != null) ready.Made.Add(avatar);
        if (avatar == null || !avatar.isValid || !avatar.isHuman)
        {
            Debug.LogError($"[PlayerBody] '{body.name}' can't be used: its skeleton gives no valid Humanoid avatar. Keeping the prefab's body.");
            ready.Destroy();
            return null;
        }

        if (!go.TryGetComponent<Animator>(out var anim)) anim = go.AddComponent<Animator>();
        anim.avatar = avatar;
        anim.runtimeAnimatorController = controller;
        anim.applyRootMotion = false;
        anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        var points = BodyMesh.PointsByBone(full);
        if (shape.HasValue) MeasureEyes(ref ready.Fit, anim, bones, headRest, points);

        go.SetActive(false);
        var place = prefabBody.transform;
        go.transform.SetParent(place.parent, false);
        go.transform.SetLocalPositionAndRotation(place.localPosition, place.localRotation);

        AddHitboxes(points, bones, go.transform, ready.Made);

        var hips = bones[Bone("Hips")];
        var belt = new GameObject("TP_Belt").transform;
        belt.SetParent(hips, false);
        belt.localPosition = ready.Fit.Belt;

        go.AddComponent<ThirdPersonBodyAnimator>();
        var show = go.AddComponent<BodyVisibility>();
        show.Setup(new Renderer[] { full }, legs != null ? new Renderer[] { legs } : null);
        var gun = go.AddComponent<ThirdPersonWeapon>();
        gun.GripOffset = 0.5f * (Knuckle(bones) - Knuckle(old));
        gun.GunForward = ready.Fit.GunForward;
        gun.CopyRightHand = closes;
        GiveEyes(gun, head, headRest, ready.Fit);
        if (points.TryGetValue(head, out var face)) gun.SetFace(BodyMesh.Outer(face, 400));
        gun.SetSkull(skull);
        gun.SetTrunk(trunk);
        gun.SetArms(arms);
        go.AddComponent<BodyFeet>().Setup(full, bones, LegLength(bones) / Mathf.Max(0.01f, LegLength(old)));
        go.AddComponent<BodySway>();
        if (legs != null) legs.gameObject.AddComponent<FirstPersonLegsOffset>().Offset = ready.Fit.LegsBack;
        return ready;
    }

    private static List<(Transform bone, Vector3 local)> TrunkPoints(SkinnedMeshRenderer full, Dictionary<string, Transform> bones)
    {
        var over = new HashSet<Transform>();
        foreach (string name in new[] { "Hips", "Spine", "Spine1", "Spine2", "LeftUpLeg", "RightUpLeg" }) over.Add(bones[Bone(name)]);
        return BodyMesh.Surface(full, over, TrunkCell);
    }

    // Points on the right half of head and neck, where the gun is, close enough together for a thin stock
    private static List<(bool onNeck, Vector3 local)> SkullPoints(SkinnedMeshRenderer full, Dictionary<string, Transform> bones)
    {
        Transform head = bones[Bone("Head")], neck = bones[Bone("Neck")];
        var result = new List<(bool, Vector3)>();
        foreach (var (bone, local) in BodyMesh.Surface(full, new HashSet<Transform> { head, neck }, SkullCell))
            if (bone.TransformPoint(local).x > head.position.x - 0.01f) result.Add((bone == neck, local));
        return result;
    }

    // Lets the body stand and crouch with a gun for a moment and reads how high its eyes are; it gets its old pose back
    private void MeasureEyes(ref BodyFit fit, Animator anim, Dictionary<string, Transform> bones, Quaternion headRest, Dictionary<Transform, List<Vector3>> points)
    {
        var all = anim.GetComponentsInChildren<Transform>(true);
        var places = new (Vector3 pos, Quaternion rot, Vector3 scale)[all.Length];
        for (int i = 0; i < all.Length; i++) places[i] = (all[i].localPosition, all[i].localRotation, all[i].localScale);

        var soles = new List<(Transform, Vector3)>();
        foreach (string name in new[] { "LeftFoot", "RightFoot", "LeftToeBase", "RightToeBase" })
            if (points.TryGetValue(bones[Bone(name)], out var list))
                foreach (var p in BodyMesh.Outer(list, 32)) soles.Add((bones[Bone(name)], p));

        float rest = fit.EyesNow(anim.transform, bones, headRest, soles);
        int layer = anim.GetLayerIndex("UpperBody");
        if (layer >= 0) anim.SetLayerWeight(layer, 1f);
        anim.SetBool("Grounded", true);
        anim.SetFloat("StepSpeed", 1f);
        anim.SetFloat("Crouch", 0f);
        anim.Update(0f);
        float standing = fit.EyesNow(anim.transform, bones, headRest, soles);
        anim.SetFloat("Crouch", 1f);
        anim.Update(0f);
        float crouched = fit.EyesNow(anim.transform, bones, headRest, soles);

        if (standing < rest * 0.8f || standing > rest * 1.05f || crouched < rest * 0.35f || crouched > standing)
        {
            Debug.LogWarning($"[PlayerBody] Eyes measured at {standing:F2} / {crouched:F2} m on a body with eyes at {rest:F2} m; using an estimate.");
            standing = rest * 0.945f;
            crouched = rest * 0.7f;
        }
        fit.SetEyes(standing, crouched);

        for (int i = 0; i < all.Length; i++)
        {
            all[i].SetLocalPositionAndRotation(places[i].pos, places[i].rot);
            all[i].localScale = places[i].scale;
        }
    }

    public static string Bone(string name) => "mixamorig:" + name;

    // Middle knuckle in the right hand's space
    private static Vector3 Knuckle(Dictionary<string, Transform> b)
    {
        var hand = b[Bone("RightHand")];
        return Quaternion.Inverse(hand.rotation) * (b[Bone("RightHandMiddle1")].position - hand.position);
    }

    private static float LegLength(Dictionary<string, Transform> b)
    {
        Vector3 hip = b[Bone("LeftUpLeg")].position, knee = b[Bone("LeftLeg")].position, foot = b[Bone("LeftFoot")].position;
        return Vector3.Distance(hip, knee) + Vector3.Distance(knee, foot);
    }

    // Which bone is which on the prefab's body; asks the Animator if its avatar doesn't carry the list
    private static HumanDescription ReadSkeletonMap(Animator from)
    {
        var desc = from.avatar != null ? from.avatar.humanDescription : default;
        if (desc.human != null && desc.human.Length > 0) return desc;

        Debug.LogWarning("[PlayerBody] The prefab's avatar has no bone list; hands may sit slightly off.");
        var human = new List<HumanBone>();
        for (int i = 0; i < (int)HumanBodyBones.LastBone; i++)
        {
            var t = from.isHuman ? from.GetBoneTransform((HumanBodyBones)i) : null;
            if (t != null) human.Add(new HumanBone { humanName = HumanTrait.BoneName[i], boneName = t.name, limit = new HumanLimit { useDefaultValues = true } });
        }
        return new HumanDescription
        {
            human = human.ToArray(), upperArmTwist = 0.5f, lowerArmTwist = 0.5f, upperLegTwist = 0.5f, lowerLegTwist = 0.5f,
            armStretch = 0.05f, legStretch = 0.05f
        };
    }

    // Same bone map, limits and T-pose as the prefab's body, on the new body's own proportions
    private Avatar MakeAvatar(GameObject go, Dictionary<string, Transform> bones)
    {
        if (skeletonMap.human == null || skeletonMap.human.Length == 0) return null;
        var desc = skeletonMap;

        string hips = Bone("Hips");
        if (desc.skeleton != null) foreach (var s in desc.skeleton)
            if (s.name != hips && s.name.StartsWith("mixamorig:") && bones.TryGetValue(s.name, out var t)) t.localRotation = s.rotation;
        foreach (var h in desc.human)
            if (!bones.ContainsKey(h.boneName)) { Debug.LogError($"[PlayerBody] '{go.name}' has no bone '{h.boneName}'."); return null; }

        var all = go.GetComponentsInChildren<Transform>(true);
        var skeleton = new SkeletonBone[all.Length];
        for (int i = 0; i < all.Length; i++)
            skeleton[i] = new SkeletonBone { name = all[i].name, position = all[i].localPosition, rotation = all[i].localRotation, scale = all[i].localScale };
        desc.skeleton = skeleton;

        var made = AvatarBuilder.BuildHumanAvatar(go, desc);
        made.name = go.name;
        return made;
    }

    // ===== Hitboxes =====

    // One convex hull per hitbox of the prefab's body, cut from the new mesh by bone weight
    private void AddHitboxes(Dictionary<Transform, List<Vector3>> points, Dictionary<string, Transform> bones, Transform root, List<UnityEngine.Object> made)
    {
        var groups = new Dictionary<string, List<Vector3>>();
        var source = new Dictionary<string, PlayerHitbox>();
        foreach (var h in prefabBody.GetComponentsInChildren<PlayerHitbox>(true)) source[h.transform.parent.name] = h;

        foreach (var kv in points)
        {
            var owner = kv.Key;
            while (owner != null && owner != root && !source.ContainsKey(owner.name)) owner = owner.parent;
            if (owner == null || owner == root) continue;
            if (!groups.TryGetValue(owner.name, out var list)) groups[owner.name] = list = new List<Vector3>();
            foreach (var p in kv.Value) list.Add(owner.InverseTransformPoint(kv.Key.TransformPoint(p)));
        }

        foreach (var kv in source)
        {
            if (!groups.TryGetValue(kv.Key, out var verts)) continue;
            var hull = BodyMesh.Hull(verts, kv.Value.name);
            if (hull == null) continue;
            made.Add(hull);

            var go = new GameObject(kv.Value.name) { layer = kv.Value.gameObject.layer };
            go.transform.SetParent(bones[kv.Key], false);
            var hit = go.AddComponent<PlayerHitbox>();
            hit.bodyPart = kv.Value.bodyPart;
            hit.damageMultiplier = kv.Value.damageMultiplier;
            var col = go.AddComponent<MeshCollider>();
            col.convex = true;
            col.isTrigger = true;
            col.sharedMesh = hull;
        }
    }

    // ===== First person arms =====

    // Same skeleton, so only the mesh, its bone list and the material change. like = the reshaped body they belong to
    private void SwapArms(GameObject model, Ready like)
    {
        if (model == null || armsMesh == null) return;
        SkinnedMeshRenderer from = null;
        foreach (var r in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            if (from == null || r.name == ArmsMeshName) from = r;
        var arms = armsMesh.transform.parent;   // the mesh sits beside the armature
        if (from == null || arms == null) return;

        var have = new Dictionary<string, Transform>();
        foreach (var t in arms.GetComponentsInChildren<Transform>(true))
            if (!have.ContainsKey(t.name)) have[t.name] = t;

        var source = from.bones;
        var list = new Transform[source.Length];
        for (int i = 0; i < source.Length; i++)
            if (source[i] == null || !have.TryGetValue(source[i].name, out list[i]))
            {
                Debug.LogError($"[PlayerBody] Arms '{model.name}' don't match the arms skeleton.");
                return;
            }
        armsMesh.bones = list;
        armsMesh.sharedMesh = like != null ? BodyShaper.Arms(like.Shape, from, like.Made) : from.sharedMesh;
        armsMesh.sharedMaterials = from.sharedMaterials;
        if (like == null) return;
        int own = like.Paints.Count;
        SkinColor.Prepare(armsMesh, like.Made, like.Paints);
        for (int i = own; i < like.Paints.Count; i++) like.Paints[i].Set(like.Shape.Skin);
    }
}

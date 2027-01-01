using System.Collections.Generic;
using UnityEngine;
using Combat.Core;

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
    private GameObject built;
    private Avatar avatar;
    private readonly List<Mesh> hulls = new List<Mesh>();
    private int index;

    public BodyVisibility Visibility { get; private set; }
    // How tall this body is next to the normal one; enemies scale the heights they aim at and hide from by it
    public float SizeShare { get; private set; } = 1f;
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
        if (bodies != null && bodies.Length > 0) Use(Mathf.Clamp(startBody, 0, bodies.Length - 1));
    }

    private void OnDestroy() => Clear();

    // False when the next body doesn't fit in this spot
    public bool Next()
    {
        if (bodies == null || bodies.Length == 0) return false;
        int next = (index + 1) % bodies.Length;
        if (crouch != null && bodies[next] != null && !crouch.MakeRoom(bodies[next])) return false;
        Use(next);
        PlayerPrefs.SetInt(ChoiceKey, index);
        return true;
    }

    public void Use(int i)
    {
        var body = bodies[i];
        if (body == null || prefabBody == null) return;
        index = i;

        var mode = Visibility != null ? Visibility.Current : BodyVisibility.Mode.FirstPerson;
        Clear();
        if (body.model != null) built = Build(body);
        prefabBody.gameObject.SetActive(built == null);

        Visibility = (built != null ? built : prefabBody.gameObject).GetComponent<BodyVisibility>();
        if (Visibility != null) Visibility.SetMode(mode);
        SwapArms(body.arms);

        if (built == null) GiveEyes(prefabBody.GetComponent<ThirdPersonWeapon>(), prefabHead, prefabHeadRest, body);
        if (crouch != null) crouch.SetBody(body);
        SizeShare = body.eyeHeight.x / NormalEyeHeight;
    }

    // Tells the held gun where this body's eyes are; headRest is the head's turn while the model stands in its rest pose
    private static void GiveEyes(ThirdPersonWeapon gun, Transform head, Quaternion headRest, PlayerBodySO body)
    {
        if (gun == null || head == null) return;
        gun.SetEyes(head, Quaternion.Inverse(headRest) * new Vector3(0f, body.eyesFromHead.x, body.eyesFromHead.y));

        // A plain head shape round the eyes, until the real one is known
        var egg = new List<Vector3>();
        var middle = new Vector3(0f, body.eyesFromHead.x, body.eyesFromHead.y - 0.1f);
        for (int around = 0; around < 16; around++)
            for (int ring = 1; ring < 10; ring++)
                egg.Add(Quaternion.Inverse(headRest) * (middle + Vector3.Scale(Quaternion.Euler(ring * 18f - 90f, around * 22.5f, 0f) * Vector3.forward, new Vector3(0.118f, 0.145f, 0.135f))));
        gun.SetFace(egg);
    }

    private void Clear()
    {
        if (built != null) { built.SetActive(false); Destroy(built); }
        if (avatar != null) Destroy(avatar);
        foreach (var m in hulls) Destroy(m);
        hulls.Clear();
        built = null;
        avatar = null;
    }

    // ===== Body =====

    private GameObject Build(PlayerBodySO body)
    {
        // The avatar is measured at the origin with nothing above it
        var go = Instantiate(body.model, Vector3.zero, Quaternion.identity);
        go.name = body.model.name;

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
            Destroy(go);
            return null;
        }

        // Rest pose data has to be read before the avatar pose is set
        var head = bones[Bone("Head")];
        Quaternion headRest = head.rotation;
        var twist = go.AddComponent<BodyTwist>();
        twist.Setup(bones);
        bool closes = go.AddComponent<BodyFingers>().Setup(bones);
        avatar = MakeAvatar(go, bones);
        if (avatar == null || !avatar.isValid || !avatar.isHuman)
        {
            Debug.LogError($"[PlayerBody] '{body.name}' can't be used: its skeleton gives no valid Humanoid avatar. Keeping the prefab's body.");
            Destroy(go);
            return null;
        }

        go.SetActive(false);
        var place = prefabBody.transform;
        go.transform.SetParent(place.parent, false);
        go.transform.SetLocalPositionAndRotation(place.localPosition, place.localRotation);

        if (!go.TryGetComponent<Animator>(out var anim)) anim = go.AddComponent<Animator>();
        anim.avatar = avatar;
        anim.runtimeAnimatorController = controller;
        anim.applyRootMotion = false;
        anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;

        AddHitboxes(full, bones, go.transform);

        var hips = bones[Bone("Hips")];
        var belt = new GameObject("TP_Belt").transform;
        belt.SetParent(hips, false);
        belt.localPosition = body.belt;

        go.AddComponent<ThirdPersonBodyAnimator>();
        var show = go.AddComponent<BodyVisibility>();
        show.Setup(new Renderer[] { full }, legs != null ? new Renderer[] { legs } : null);
        var gun = go.AddComponent<ThirdPersonWeapon>();
        gun.GripOffset = 0.5f * (Knuckle(bones) - Knuckle(old));
        gun.GunForward = body.gunForward;
        gun.CopyRightHand = closes;
        GiveEyes(gun, head, headRest, body);
        if (BodyMesh.PointsByBone(full).TryGetValue(head, out var face)) gun.SetFace(BodyMesh.Outer(face, 400));
        go.AddComponent<BodyFeet>().Setup(full, bones, LegLength(bones) / Mathf.Max(0.01f, LegLength(old)));
        go.AddComponent<BodySway>();
        if (legs != null) legs.gameObject.AddComponent<FirstPersonLegsOffset>().Offset = body.legsBack;

        go.SetActive(true);
        return go;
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
    private void AddHitboxes(SkinnedMeshRenderer mesh, Dictionary<string, Transform> bones, Transform root)
    {
        var points = BodyMesh.PointsByBone(mesh);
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
            hulls.Add(hull);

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

    // Same skeleton, so only the mesh, its bone list and the material change
    private void SwapArms(GameObject model)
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
        armsMesh.sharedMesh = from.sharedMesh;
        armsMesh.sharedMaterials = from.sharedMaterials;
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;
using Combat.Weapons;

// Holds the held weapon's world model on the third-person body: grip in the right hand, barrel onto the
// animated left hand for long guns, aim, fire raise and kick, procedural reload and equip/stow lowering
[DefaultExecutionOrder(120)]
public class ThirdPersonWeapon : MonoBehaviour
{
    [Header("Refs (found automatically if empty)")]
    [SerializeField] private PlayerPresentation presentation;
    [SerializeField] private Animator animator;
    [SerializeField] private BodyVisibility visibility;
    [Tooltip("Where the left hand fetches mags and shells. Found as TP_Belt under the body if empty.")]
    [SerializeField] private Transform belt;

    [Header("Upper body layer")]
    [SerializeField] private string upperBodyLayer = "UpperBody";
    [Tooltip("Seconds to fade the weapon pose in or out.")]
    [SerializeField] private float layerFade = 0.15f;

    [Header("Aim")]
    [SerializeField] private float maxPitch = 70f;
    [Tooltip("Share of the aim turn per bone: spine, chest, upper chest.")]
    [SerializeField] private Vector3 pitchWeights = new Vector3(0.3f, 0.3f, 0.4f);
    [Tooltip("How much the barrel is turned onto the aim line at hip (0 = pose as authored, 1 = on target). ADS is always 1.")]
    [Range(0f, 1f)]
    [SerializeField] private float hipAimWeight = 0f;

    [Header("Raise on fire")]
    [Tooltip("Seconds to snap from low ready to shouldered when firing at hip.")]
    [SerializeField] private float raiseTime = 0.08f;
    [Tooltip("Seconds the gun stays shouldered after the last shot.")]
    [SerializeField] private float holdAfterShot = 0.6f;
    [Tooltip("Seconds to lower back to low ready.")]
    [SerializeField] private float lowerTime = 0.25f;

    [Header("Fire kick")]
    [Tooltip("Upward upper-body kick per shot, in degrees.")]
    [SerializeField] private float kickDegrees = 3f;
    [Tooltip("Kick never lasts longer than this, even on slow weapons.")]
    [SerializeField] private float maxKickTime = 0.15f;

    [Header("Reload")]
    [Tooltip("Gun roll during a reload, in degrees. Flip the sign if it rolls away from the body.")]
    [SerializeField] private float reloadTilt = 25f;
    [Tooltip("Seconds to roll the gun in or out.")]
    [SerializeField] private float tiltTime = 0.15f;
    [Tooltip("Seconds for the hand to return to the gun after a cancel.")]
    [SerializeField] private float cancelReturnTime = 0.15f;

    [Header("Equip / stow")]
    [Tooltip("Right arm swing down when fully stowed, in degrees.")]
    [SerializeField] private float lowerDegrees = 50f;

    [Header("Left hand")]
    [Tooltip("Seconds to blend the left hand onto the gun (and the barrel onto the left hand) on or off.")]
    [SerializeField] private float supportBlend = 0.15f;

    [Header("Match the first person view")]
    [Tooltip("How much the gun is held where the player sees it in first person (0 = the pose's own place).")]
    [Range(0f, 1f)]
    [SerializeField] private float matchGun = 1f;
    [Tooltip("How much the body leans to bring its eyes over the camera.")]
    [Range(0f, 1f)]
    [SerializeField] private float leanToEyes = 1f;
    [Tooltip("Share of looking up and down done by the neck and arms instead of the back, so the eyes stay near the camera.")]
    [Range(0f, 1f)]
    [SerializeField] private float neckShare = 0.5f;
    [Tooltip("How fast the gun and lean follow; slow enough to keep the sway of each step.")]
    [SerializeField] private float matchSpeed = 12f;

    [Header("Gun at the shoulder")]
    [Tooltip("Where the end of the stock sits from the right shoulder joint when aiming: right, up, forward (m).")]
    [SerializeField] private Vector3 stockAtAim = new Vector3(0.01f, 0.05f, 0.08f);
    [Tooltip("The same at the hip.")]
    [SerializeField] private Vector3 stockAtHip = new Vector3(0.01f, 0f, 0.13f);
    [Tooltip("How far the sights rise from there toward the eyes when aiming (1 = eye level).")]
    [Range(0f, 1f)]
    [SerializeField] private float raiseToEyes = 0.4f;
    [Tooltip("How far neck and head lean over the stock when aiming, in degrees: down, sideways.")]
    [SerializeField] private Vector2 cheekLean = new Vector2(14f, 18f);
    [Tooltip("Aiming down sights, how much gun and head come together until the eye is behind the sights.")]
    [Range(0f, 1f)]
    [SerializeField] private float eyeOnSight = 1f;
    [Tooltip("Looking up or down this far, gun and head start to let go of each other, and have by the second (degrees).")]
    [SerializeField] private Vector2 letGo = new Vector2(15f, 55f);
    [Tooltip("Most the neck leans to bring the eye to the sights (degrees).")]
    [SerializeField] private float maxNeckLean = 10f;
    [Tooltip("Most the head tilts over the stock (degrees).")]
    [SerializeField] private float maxHeadTilt = 20f;
    [Tooltip("Space kept between the face and the gun (m).")]
    [SerializeField] private float cheekGap = 0.005f;

    [Header("Gun in front of the belly")]
    [Tooltip("Most the gun is pushed out to clear the trunk (m).")]
    [SerializeField] private float maxPush = 0.45f;
    [Tooltip("Most the muzzle comes up at the hip when a push isn't enough (degrees).")]
    [SerializeField] private float maxTip = 60f;
    [Tooltip("How fast the push follows; slow enough not to shake with each step.")]
    [SerializeField] private float pushSpeed = 14f;

    [Header("Arms out of the chest")]
    [Tooltip("Most the chest turns back from the sideways stance, when that keeps the arms out of it (degrees).")]
    [SerializeField] private float maxChestTurn = 25f;
    [Tooltip("Most the shoulders reach for the gun, when that keeps the arms out of the chest: out, forward (m).")]
    [SerializeField] private Vector2 maxReach = new Vector2(0.04f, 0.09f);
    [Tooltip("Most an elbow swings away from the body (degrees).")]
    [SerializeField] private float maxElbowSwing = 60f;
    [Tooltip("How fast chest and elbows follow.")]
    [SerializeField] private float armSpeed = 8f;

    public const float AimEye = 0.03f;        // the right eye from the middle of both (m)
    private const float MaxAway = 25f;    // the head makes this much room for the gun (degrees), then the gun moves aside
    private const float StockGap = 0.008f;     // between the head and the gun when aiming (m)
    private const float HasStock = 0.1f;      // guns reaching this far behind the grip go to the shoulder (m)
    private const float StockDrop = 0.115f;   // middle of a stock under its sights (m)
    private const float GunTop = 0.04f, GunBottom = 0.23f, GunHalfWidth = 0.028f;   // the part of a gun beside the face, from its sights
    private const float MaxLean = 30f;
    private const float TrunkGap = 0.015f;   // added beside the gun against the trunk, which is only known at some points
    private const float MostNeed = 0.5f;
    private const float StockInChest = 0.05f;   // how deep the end of a stock may press into the chest (m)
    private const float ArmReach = 0.97f;   // an arm on the gun never goes quite straight

    private sealed class WorldModel
    {
        public GameObject Root;
        public GunModel Gun;
        public Renderer[] Renderers;
        public Vector3 BaseLocalPos;
        public Quaternion BaseLocalRot;
        public float Behind = -1f;   // how far it reaches behind the grip (m), once known
        public GunShape Shape;
        public Vector3? Cheek;   // how this head lies on it when aiming, once known: tilt, beside the eye, end of the stock ahead of the eye
        public bool CheekSettled;
        public readonly Stance[] Stances = { new Stance(), new Stance(), new Stance(), new Stance() };   // standing, crouched, the same aimed
    }

    // How far chest and shoulders move out of the clip's pose for one body and gun
    private sealed class Stance
    {
        public float Turn, Reach;   // degrees; 0..1 of the most
        public int Tried;           // tries done; known once all are
        public float Cost = float.MaxValue;
        public bool Known => Tried >= TurnTries * ReachTries;

        // How far the muzzle has to come up to clear this body, for each look angle from level down (degrees)
        public readonly float[] Tips = new float[TipTries];
        public int Tipped;

        public float TipAt(float look)
        {
            if (Tipped < TipTries) return 0f;
            float at = Mathf.Clamp(look / TipStep, 0f, TipTries - 1);
            int low = Mathf.Min((int)at, TipTries - 2);
            return Mathf.Lerp(Tips[low], Tips[low + 1], at - low);
        }
    }
    private const int TurnTries = 5, ReachTries = 3, TipTries = 8;
    private const float TipStep = 10f;

    private const float HalfPalm = 0.015f;   // half the thickness of the first person palm (m)
    private HandHold ownLeft, ownRight;      // this body's hands, each in its own space

    private enum HandState { Hold, Mag, ShellStart, ShellLoad, ShellEnd, Return }

    private static readonly int AimBlendParam = Animator.StringToHash("AimBlend");

    private readonly Dictionary<WeaponSO, WorldModel> models = new Dictionary<WeaponSO, WorldModel>();
    private WorldModel current;
    private WeaponSO currentWeapon;
    private RuntimeAnimatorController baseController;

    private int layer = -1;
    private float layerWeight;
    private float supportWeight;
    private float alignWeight;

    // Where the animated left palm sits on the gun this frame, in the gun's space (fallback when the gun has no TP_Support)
    private Vector3 glueLocalPos;
    private Quaternion glueLocalRot = Quaternion.identity;

    private float kickTime = -1f;
    private float kickDuration;
    private float fireRaise;
    private float lastShotTime = float.NegativeInfinity;

    private HandState hand = HandState.Hold;
    private float handTime;
    private ReloadInfo reload;
    private float returnDuration;
    private Vector3 returnFrom;
    private Vector3 reloadFrom;
    private Vector3 lastTarget;
    private float tilt;

    private float lowered;
    private float lowerTarget;
    private float lowerRate;

    private Transform head, neck;
    private Vector3 eyeInHead, eyeRight;   // in the head bone's own directions
    private Quaternion neckUpright, headUpright;   // before they lean to the sights
    private Vector3 cheek;      // the held gun's Cheek, eased in
    private float pull;         // how much gun and head come together this frame
    private float gunAside, asideRate;   // how far the gun has moved beside the sights for the head (m)
    private float headAway;     // how far the head gives way to the gun (degrees)
    private List<Vector3> face;   // outer points of the head in its bone's space
    private List<(bool onNeck, Vector3 local)> skull;   // points all over head and neck, close enough together for a thin stock
    private List<(Transform bone, Vector3 local)> trunk;   // points on hips, belly, back and thighs
    private readonly List<Vector3> nearGun = new List<Vector3>();   // those the gun can touch, in the world
    private float push, tip, pushRate, headRate;
    private readonly float[] swingRate = new float[2];
    private readonly Vector3[] elbowSide = new Vector3[2];   // where each elbow points, seen from the chest
    private bool following;
    private ArmsInTrunk arms;
    private float chestTurn, reach;
    private Vector3 leftHome, rightHome;   // the shoulder joints' own places
    private readonly float[] swing = new float[2];   // left, right elbow
    private const int Swings = 13;   // places an elbow is tried at
    private bool trying;   // stances are being tried out: everything goes to its place at once
    private float lean;
    private Vector3 gunMove;

    private Transform rightMiddle, rightHand, rightUpper, rightLower, leftUpper, leftLower, leftHand, leftMiddle, hips;
    private readonly Transform[] spine = new Transform[3];

    // Pose aim: ADS or fire raise, whichever is higher
    public float PoseAim { get; private set; }

    // Hand size against the hands the guns were fitted to, in the right hand's space
    public Vector3 GripOffset { get; set; }
    // How far the gun is held out in front, for big bellies
    public float GunForward { get; set; }
    // Right hand on the gun exactly as in first person; for bodies whose fingers close the same way
    public bool CopyRightHand { get; set; }
    // How much the hands are on a gun this frame
    public float HoldWeight { get; private set; }

    private void Awake()
    {
        if (presentation == null) presentation = GetComponentInParent<PlayerPresentation>();
        if (animator == null) animator = GetComponent<Animator>();
        if (visibility == null) visibility = GetComponent<BodyVisibility>();
        if (animator == null) return;

        baseController = animator.runtimeAnimatorController;
        layer = animator.GetLayerIndex(upperBodyLayer);

        rightHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
        rightUpper = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
        rightLower = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
        leftUpper = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
        leftLower = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
        leftHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
        leftMiddle = animator.GetBoneTransform(HumanBodyBones.LeftMiddleProximal);
        ownLeft = HandHold.Read(leftHand, leftHand, animator.GetBoneTransform(HumanBodyBones.LeftIndexProximal), leftMiddle,
                                animator.GetBoneTransform(HumanBodyBones.LeftLittleProximal));
        rightMiddle = animator.GetBoneTransform(HumanBodyBones.RightMiddleProximal);
        ownRight = HandHold.Read(rightHand, rightHand, animator.GetBoneTransform(HumanBodyBones.RightIndexProximal), rightMiddle,
                                 animator.GetBoneTransform(HumanBodyBones.RightLittleProximal));
        if (leftUpper != null) leftHome = leftUpper.localPosition;
        if (rightUpper != null) rightHome = rightUpper.localPosition;
        hips = animator.GetBoneTransform(HumanBodyBones.Hips);
        spine[0] = animator.GetBoneTransform(HumanBodyBones.Spine);
        spine[1] = animator.GetBoneTransform(HumanBodyBones.Chest);
        spine[2] = animator.GetBoneTransform(HumanBodyBones.UpperChest);

        if (belt == null)
            foreach (var t in GetComponentsInChildren<Transform>(true))
                if (t.name == "TP_Belt") { belt = t; break; }
    }

    // The eyes as a point on the head bone, in that bone's own directions
    public void SetEyes(Transform headBone, Vector3 local, Vector3 right)
    {
        head = headBone;
        neck = headBone != null ? headBone.parent : null;
        eyeInHead = local;
        eyeRight = right;
        following = false;
    }

    public void SetFace(List<Vector3> points)
    {
        face = points;
        foreach (var model in models.Values) model.Cheek = null;
    }
    public void SetSkull(List<(bool onNeck, Vector3 local)> points) => skull = points;
    public void SetTrunk(List<(Transform bone, Vector3 local)> points) => trunk = points;
    public void SetArms(ArmsInTrunk measured) => arms = measured;

    private Vector3 Eyes => head.position + head.rotation * eyeInHead;
    private Vector3 AimingEye => head.position + head.rotation * (eyeInHead + eyeRight * AimEye);

    private void OnEnable()
    {
        if (presentation == null) return;
        presentation.EquipStarted += HandleEquipStarted;
        presentation.StowStarted += HandleStowStarted;
        presentation.WeaponEquipped += Show;
        presentation.Fired += HandleFired;
        presentation.ReloadStarted += HandleReloadStarted;
        presentation.ReloadCancelled += HandleReloadCancelled;
        presentation.ReloadInterrupted += HandleReloadInterrupted;
    }

    private void OnDisable()
    {
        ShouldersHome();
        if (presentation == null) return;
        presentation.EquipStarted -= HandleEquipStarted;
        presentation.StowStarted -= HandleStowStarted;
        presentation.WeaponEquipped -= Show;
        presentation.Fired -= HandleFired;
        presentation.ReloadStarted -= HandleReloadStarted;
        presentation.ReloadCancelled -= HandleReloadCancelled;
        presentation.ReloadInterrupted -= HandleReloadInterrupted;
    }

    // ===== Events =====

    // A new model comes up from the bottom; a reversed stow carries on from where it is
    private void HandleEquipStarted(WeaponSO weapon, float duration)
    {
        bool changed = weapon != currentWeapon;
        Show(weapon);
        if (changed) lowered = 1f;
        SetLower(0f, duration);
    }

    private void HandleStowStarted(WeaponSO weapon, float duration)
    {
        SetLower(1f, duration);
        BeginReturn(cancelReturnTime);
    }

    private void HandleFired(float interval)
    {
        if (current == null) return;
        lastShotTime = Time.time;
        kickDuration = Mathf.Max(0.01f, Mathf.Min(interval, maxKickTime));
        kickTime = 0f;
    }

    private void HandleReloadStarted(ReloadInfo info)
    {
        if (current == null) return;
        reload = info;
        hand = info.Shell ? HandState.ShellStart : HandState.Mag;
        reloadFrom = lastTarget;
        handTime = 0f;
    }

    private void HandleReloadCancelled() => BeginReturn(cancelReturnTime);
    private void HandleReloadInterrupted(float ready) => BeginReturn(ready);

    // Moves from the current lowered amount to target over duration
    private void SetLower(float target, float duration)
    {
        lowerTarget = target;
        lowerRate = Mathf.Abs(target - lowered) / Mathf.Max(0.01f, duration);
    }

    private void BeginReturn(float duration)
    {
        if (hand == HandState.Hold || hand == HandState.Return) return;
        hand = HandState.Return;
        handTime = 0f;
        returnDuration = Mathf.Max(0.01f, duration);
        returnFrom = lastTarget;
    }

    // ===== Frame =====

    private void Update()
    {
        if (animator == null) return;
        float dt = Time.deltaTime;

        // Follow the held weapon; covers startup, where no equip event fires
        if (presentation != null && presentation.State.HeldWeapon != currentWeapon)
            Show(presentation.State.HeldWeapon);

        layerWeight = Mathf.MoveTowards(layerWeight, current != null ? 1f : 0f, dt / Mathf.Max(0.01f, layerFade));
        if (layer >= 0) animator.SetLayerWeight(layer, layerWeight);

        bool raised = current != null && Time.time - lastShotTime < holdAfterShot;
        float raiseRate = 1f / Mathf.Max(0.01f, raised ? raiseTime : lowerTime);
        fireRaise = Mathf.MoveTowards(fireRaise, raised ? 1f : 0f, raiseRate * dt);
        PoseAim = Mathf.Max(presentation != null ? presentation.State.AimBlend : 0f, fireRaise);
        animator.SetFloat(AimBlendParam, PoseAim);

        float blendRate = dt / Mathf.Max(0.01f, supportBlend);
        bool hasGun = current != null && current.Gun != null;
        supportWeight = Mathf.MoveTowards(supportWeight, hasGun ? 1f : 0f, blendRate);
        alignWeight = Mathf.MoveTowards(alignWeight, hasGun && hand == HandState.Hold ? 1f : 0f, blendRate);

        lowered = Mathf.MoveTowards(lowered, lowerTarget, lowerRate * dt);

        TickHand(dt);
        if (hasGun) current.Gun.HideMagazine(presentation != null && presentation.State.MagazineOut);
        bool tilted = hand == HandState.Mag ? reload.Staged || handTime < reload.Duration * 0.75f
                    : hand == HandState.ShellStart || hand == HandState.ShellLoad;
        tilt = Mathf.MoveTowards(tilt, tilted ? 1f : 0f, dt / Mathf.Max(0.01f, tiltTime));
    }

    // Advances the reload hand path; stops when the ammo says the reload is over
    private void TickHand(float dt)
    {
        if (hand == HandState.Hold) return;
        handTime += dt;
        bool reloading = presentation != null && presentation.State.Reloading;

        switch (hand)
        {
            case HandState.Mag:
                if (reload.Staged) { if (!reloading) BeginReturn(cancelReturnTime); }
                else if (handTime >= reload.Duration || !reloading) hand = HandState.Hold;
                break;

            case HandState.ShellStart:
                if (!reloading) BeginReturn(cancelReturnTime);
                else if (handTime >= reload.ShellStart) { hand = HandState.ShellLoad; handTime = 0f; }
                break;

            case HandState.ShellLoad:
                if (!reloading) { BeginReturn(cancelReturnTime); break; }
                if (handTime < reload.ShellStep) break;
                handTime -= reload.ShellStep;
                if (!presentation.State.ShellContinue) { hand = HandState.ShellEnd; handTime = 0f; }
                break;

            case HandState.ShellEnd:
                if (handTime >= reload.ShellEnd) hand = HandState.Hold;
                break;

            case HandState.Return:
                if (handTime >= returnDuration) hand = HandState.Hold;
                break;
        }
    }

    // After animation: aim, lower, roll, then the left hand onto the moved gun
    private void LateUpdate()
    {
        if (animator == null || presentation == null) return;

        float kick = 0f;
        if (kickTime >= 0f)
        {
            kickTime += Time.deltaTime;
            if (kickTime >= kickDuration) kickTime = -1f;
            else kick = kickDegrees * (1f - kickTime / kickDuration);
        }

        float pitch = Mathf.Clamp(presentation.State.Pitch, -maxPitch, maxPitch) - kick;
        bool holding = current != null && current.Gun != null && layerWeight > 0f;
        HoldWeight = holding ? layerWeight : 0f;
        if (holding && arms != null)
        {
            TryStance();
            WantedStance(out float turn, out float far);
            float ease = 1f - Mathf.Exp(-armSpeed * Time.deltaTime);
            chestTurn = Mathf.Lerp(chestTurn, turn, ease);
            reach = Mathf.Lerp(reach, far, ease);
        }
        PoseBody(pitch, holding);
    }

    // Everything done to the animated pose: chest, aim, gun and both hands
    private void PoseBody(float pitch, bool holding)
    {
        ShouldersHome();
        if (holding)
        {
            if (arms != null)
            {
                float ready = layerWeight * (1f - Mathf.SmoothStep(0f, 1f, lowered));
                TurnChest(chestTurn * ready);
                ReachOut(reach * ready);
            }
            PushGun();
            HoldGun();
        }

        // The back does part of the look; neck and hands do the rest once the gun is aimed
        float match = holding && head != null && presentation.State.GunSeen ? layerWeight * (1f - Mathf.SmoothStep(0f, 1f, lowered)) : 0f;
        float follow = following ? 1f - Mathf.Exp(-matchSpeed * Time.deltaTime) : 1f;
        following = match > 0f;
        float look = pitch;
        float rest = pitch * neckShare * match * matchGun;
        pitch -= rest;
        if (match > 0f) LeanToCamera(match * leanToEyes, follow);

        if (holding)
        {
            float aimWeight = layerWeight * Mathf.Lerp(hipAimWeight, 1f, PoseAim) * (1f - lowered);
            ApplyPitch(pitch * (1f - aimWeight));
            if (aimWeight > 0f)
            {
                Vector3 aimDir = transform.rotation * Quaternion.Euler(pitch, 0f, 0f) * Vector3.forward;
                AimSpine(aimDir, aimWeight);
            }
        }
        else
        {
            ApplyPitch(pitch);
        }

        if (!holding) return;
        if (match > 0f) HoldWhereSeen(look, rest, match * matchGun, follow);

        if (lowered > 0f && rightUpper != null)
            rightUpper.rotation = Quaternion.AngleAxis(lowerDegrees * Mathf.SmoothStep(0f, 1f, lowered), transform.right) * rightUpper.rotation;

        if (tilt > 0f && rightHand != null)
        {
            Vector3 barrel = current.Root.transform.TransformDirection(current.Gun.TpAimAxis);
            rightHand.rotation = Quaternion.AngleAxis(reloadTilt * Mathf.SmoothStep(0f, 1f, tilt), barrel) * rightHand.rotation;
        }

        if (CopyRightHand) PlaceRightHand(current.Root.transform, look);
        if (match > 0f) MeetSights(presentation.State.AimBlend * match, pull * match);

        // Left palm onto TP_Support with its rotation (the clip's own left hand is rolled on these bodies);
        // without a support point it stays where the animation put it on the gun
        if (supportWeight > 0f && leftHand != null)
        {
            var root = current.Root.transform;
            LeftHold(root, out Vector3 hold, out Quaternion holdRot);
            Vector3 target = LeftHandTarget(hold);
            lastTarget = target;
            PlaceLeftHand(leftUpper, leftLower, leftHand, leftMiddle, target, holdRot, supportWeight);
        }

        if (arms != null) SwingElbows();
    }

    // ===== Arms out of the chest =====

    // Turns the chest to the left under the arms, which keep their directions
    private void TurnChest(float degrees)
    {
        if (degrees < 0.01f || neck == null || spine[2] == null) return;
        Quaternion left = leftUpper.rotation, right = rightUpper.rotation, headRot = head.rotation, neckRot = neck.rotation;
        Quaternion third = Quaternion.AngleAxis(-degrees / 3f, transform.up);
        foreach (var bone in spine) if (bone != null) bone.rotation = third * bone.rotation;
        leftUpper.rotation = left;
        rightUpper.rotation = right;
        neck.rotation = Quaternion.AngleAxis(-degrees * 0.5f, transform.up) * neckRot;
        head.rotation = headRot;
    }

    // The Animator never moves these joints, so they have to be put back
    private void ShouldersHome()
    {
        if (arms == null || leftUpper == null || rightUpper == null) return;
        leftUpper.localPosition = leftHome;
        rightUpper.localPosition = rightHome;
    }

    private void ReachOut(float amount)
    {
        if (amount < 0.001f || leftUpper == null || rightUpper == null) return;
        Vector3 outward = (rightUpper.position - leftUpper.position).normalized * (maxReach.x * amount);
        Vector3 ahead = transform.forward * (maxReach.y * amount);
        leftUpper.position += ahead - outward;
        rightUpper.position += ahead + outward;
    }

    private void WantedStance(out float turn, out float far)
    {
        var stances = current.Stances;
        Vector2 Of(int aimed)
        {
            Stance stand = stances[aimed], low = stances[aimed + 1];
            if (!stand.Known) stand = low;
            if (!low.Known) low = stand;
            return Vector2.Lerp(new Vector2(stand.Turn, stand.Reach), new Vector2(low.Turn, low.Reach), presentation.State.Crouch);
        }
        bool hip = stances[0].Known || stances[1].Known, aim = stances[2].Known || stances[3].Known;
        Vector2 want = Vector2.zero;
        if (hip || aim) want = Vector2.Lerp(Of(hip ? 0 : 2), Of(aim ? 2 : 0), PoseAim);
        turn = want.x;
        far = want.y;
    }

    // The first time a gun is held this way, finds the chest turn and reach that keep arms and gun out of this body best, one try a frame
    private void TryStance()
    {
        var s = presentation.State;
        bool aimed = PoseAim > 0.99f, crouched = s.Crouch > 0.99f;
        if ((!aimed && PoseAim > 0.01f) || Mathf.Abs(s.AimBlend - PoseAim) > 0.01f || (!crouched && s.Crouch > 0.01f)) return;
        if (!s.GunSeen || !s.Grounded || hand != HandState.Hold || layerWeight < 1f || supportWeight < 1f || alignWeight < 1f || lowered > 0f) return;
        var stance = current.Stances[(aimed ? 2 : 0) + (crouched ? 1 : 0)];
        if ((stance.Known && (aimed || stance.Tipped >= TipTries)) || neck == null || leftUpper == null || rightUpper == null || rightHand == null || leftHand == null) return;

        var bones = new[] { spine[0], spine[1], spine[2], neck, head, leftUpper, leftLower, leftHand, rightUpper, rightLower, rightHand };
        var pose = new Quaternion[bones.Length];
        for (int i = 0; i < bones.Length; i++) if (bones[i] != null) pose[i] = bones[i].localRotation;
        var before = (push, tip, lean, gunMove, following, lastTarget, chestTurn, reach, swing[0], swing[1], cheek, headAway, gunAside);

        trying = true;
        following = false;
        swing[0] = swing[1] = 0f;
        bool tipping = stance.Known;
        chestTurn = tipping ? stance.Turn : maxChestTurn * (stance.Tried % TurnTries) / (TurnTries - 1);
        reach = tipping ? stance.Reach : (float)(stance.Tried / TurnTries) / (ReachTries - 1);
        PoseBody(tipping ? stance.Tipped * TipStep : 0f, true);
        if (tipping)
        {
            // Never less than looking less far down, so the muzzle doesn't swing back and forth on the way
            stance.Tips[stance.Tipped] = stance.Tipped > 0 ? Mathf.Max(tip, stance.Tips[stance.Tipped - 1]) : tip;
            stance.Tipped++;
        }
        else
        {
            FindNear(current.Root.transform);
            arms.Refresh();
            float cost = arms.Depth(0) + arms.Depth(1) + InTrunk(current.Root.transform, Vector3.zero) + chestTurn * 0.0004f + reach * 0.01f;
            if (cost < stance.Cost)
            {
                stance.Cost = cost;
                stance.Turn = chestTurn;
                stance.Reach = reach;
            }
            stance.Tried++;
        }
        trying = false;

        for (int b = 0; b < bones.Length; b++) if (bones[b] != null) bones[b].localRotation = pose[b];
        (push, tip, lean, gunMove, following, lastTarget, chestTurn, reach, swing[0], swing[1], cheek, headAway, gunAside) = before;
    }

    // Swings each elbow round the line from shoulder to wrist to where the arm is least in the way; the hands stay on the gun
    private void SwingElbows()
    {
        if (leftHand == null || rightHand == null) return;
        float follow = trying ? 1f : 1f - Mathf.Exp(-armSpeed * Time.deltaTime);
        float weight = layerWeight * (1f - Mathf.SmoothStep(0f, 1f, lowered));
        arms.Refresh();
        for (int side = 1; side >= 0; side--)
        {
            Transform upper = side == 0 ? leftUpper : rightUpper, wrist = side == 0 ? leftHand : rightHand;
            Vector3 axis = (wrist.position - upper.position).normalized;

            float best = float.MaxValue, want = 0f;
            for (int i = 0; i < Swings; i++)
            {
                float angle = maxElbowSwing * (2f * i / (Swings - 1) - 1f);
                // Close to the clip's own elbow and to where it is already
                float cost = arms.Depth(side, Quaternion.AngleAxis(angle, axis)) + Mathf.Abs(angle) * 0.0003f + Mathf.Abs(angle - swing[side]) * 0.0002f;
                if (cost >= best) continue;
                best = cost;
                want = angle;
            }
            swing[side] = trying ? want : Mathf.SmoothDamp(swing[side], want, ref swingRate[side], 2f / pushSpeed, float.PositiveInfinity, Time.deltaTime);

            Quaternion handRot = wrist.rotation;
            upper.rotation = Quaternion.AngleAxis(swing[side] * weight, axis) * upper.rotation;

            // A nearly straight arm can flip its elbow to the other side from one frame to the next: it goes there, but not at once
            Transform lower = side == 0 ? leftLower : rightLower;
            Vector3 points = Vector3.ProjectOnPlane(lower.position - upper.position, axis);
            if (!trying && points.sqrMagnitude > 1e-6f)
            {
                Vector3 now = Quaternion.Inverse(spine[2].rotation) * points.normalized;
                Vector3 last = elbowSide[side];
                elbowSide[side] = last == Vector3.zero ? now : Vector3.Slerp(last, now, 1f - Mathf.Exp(-armSpeed * Time.deltaTime));
                Vector3 aim = Vector3.ProjectOnPlane(spine[2].rotation * elbowSide[side], axis);
                if (aim.sqrMagnitude > 1e-4f) upper.rotation = Quaternion.AngleAxis(Vector3.SignedAngle(points, aim, axis) * weight, axis) * upper.rotation;
            }
            wrist.rotation = handRot;
        }
    }

    // Moves the right hand to where first person grips the gun. The gun hangs on that hand, so its own place is kept;
    // it only comes closer when the arm is too short to get there
    private void PlaceRightHand(Transform root, float look)
    {
        var seen = presentation.State.RightHand;
        if (!presentation.State.GunSeen || !seen.Valid || !ownRight.Valid) return;

        // Out of the belly as far as both arms can follow. At the hip the muzzle comes up too if that isn't enough
        Vector3 startPos = root.position;
        Quaternion startRot = root.rotation;
        float ready = layerWeight * (1f - Mathf.SmoothStep(0f, 1f, lowered));
        FindNear(root);
        // Never above level
        Vector3 barrel = root.rotation * (Quaternion.Inverse(presentation.State.GunTurn) * Vector3.forward);
        float most = Mathf.Min(maxTip, Mathf.Asin(Mathf.Clamp(-barrel.y, 0f, 1f)) * Mathf.Rad2Deg) * (1f - PoseAim);
        float up = 0f, need;
        if (!trying)
        {
            // Measured once for this body and gun, so the muzzle only follows the look and never picks anew
            var stances = current.Stances;
            Stance stand = stances[0].Tipped >= TipTries ? stances[0] : stances[1], low = stances[1].Tipped >= TipTries ? stances[1] : stand;
            up = Mathf.Min(Mathf.Lerp(stand.TipAt(look), low.TipAt(look), presentation.State.Crouch), most);
            Tip(root, startPos, startRot, up);
            need = InTrunk(root, Vector3.zero);
        }
        else if ((need = InTrunk(root, Vector3.zero)) > 0.01f)
        {
            float least = float.MaxValue;
            for (float turn = 0f; turn <= most; turn += 8f)
            {
                Tip(root, startPos, startRot, turn);
                float outward = InTrunk(root, Vector3.zero);
                float left = InTrunk(root, Settle(root, outward, 1f));
                if (left > least - 0.01f) continue;
                least = left;
                need = outward;
                up = turn;
                if (left < 0.03f) break;   // a little is fine, tipping the gun shows more
            }
        }
        float follow = trying ? 1f : 1f - Mathf.Exp(-pushSpeed * Time.deltaTime);
        // Slow to come back, so breathing doesn't pump the gun in and out
        float wanted = Mathf.Min(need, maxPush);
        push = trying ? wanted : Mathf.SmoothDamp(push, wanted, ref pushRate, (wanted < push ? 8f : 1.6f) / pushSpeed, float.PositiveInfinity, Time.deltaTime);
        tip = Mathf.Lerp(tip, up, follow);

        Tip(root, startPos, startRot, tip * ready);
        Vector3 gunPos = root.position + Settle(root, push, ready);
        Quaternion gunRot = root.rotation;
        RightHold(root, out Vector3 palm, out Quaternion handRot);
        PlaceLeftHand(rightUpper, rightLower, rightHand, rightMiddle, palm + gunPos - root.position, handRot, layerWeight);
        root.SetPositionAndRotation(gunPos, gunRot);
    }

    // Turns the gun's muzzle up about its grip
    private void Tip(Transform root, Vector3 pos, Quaternion rot, float degrees)
    {
        root.SetPositionAndRotation(pos, rot);
        if (degrees < 0.01f || current.Gun.TpGrip == null) return;
        Vector3 grip = current.Gun.TpGrip.position;
        Quaternion turn = Quaternion.AngleAxis(-degrees, transform.right);
        root.SetPositionAndRotation(grip + turn * (pos - grip), turn * rot);
    }

    // The move that pushes the gun out, then brings it back to where both hands reach it, beside the face
    private Vector3 Settle(Transform root, float outward, float weight)
    {
        Vector3 pushed = transform.forward * (Mathf.Min(outward, maxPush) * weight);
        Vector3 closer = IntoReach(root, pushed) * layerWeight;
        // A short gun only has to mind the face once the arms pull it back there
        float near = Mathf.Clamp01(closer.magnitude / 0.05f);
        Vector3 aside = Aside(root, root.position + pushed + closer, root.rotation, near) * weight;
        Vector3 right = root.rotation * (Quaternion.Inverse(presentation.State.GunTurn) * Vector3.right);
        aside += right * (gunAside * presentation.State.AimBlend * weight);
        Vector3 move = pushed + closer + aside;
        return aside.sqrMagnitude > 1e-8f ? move + IntoReach(root, move) * layerWeight : move;
    }

    // Where first person's right palm rests on the gun, for this hand's size
    private void RightHold(Transform root, out Vector3 palm, out Quaternion handRot)
    {
        var seen = presentation.State.RightHand;
        Quaternion turn = root.rotation * seen.Turn;
        float thicker = HalfPalm * Mathf.Max(0f, ownRight.Length / seen.Length - 1f);
        palm = root.TransformPoint(seen.Palm) + turn * Vector3.right * thicker;
        handRot = turn * Quaternion.Inverse(ownRight.Turn);
    }

    // How far the gun has to come closer so both wrists are within reach of their shoulders; moved = where it is going already
    private Vector3 IntoReach(Transform root, Vector3 moved)
    {
        RightHold(root, out Vector3 palm, out Quaternion handRot);
        Vector3 rightWrist = palm + moved - handRot * (Quaternion.Inverse(rightHand.rotation) * (PalmOf(rightHand, rightMiddle) - rightHand.position));
        float rightReach = ArmReach * (Vector3.Distance(rightUpper.position, rightLower.position) + Vector3.Distance(rightLower.position, rightHand.position));

        bool both = leftUpper != null && leftLower != null && leftHand != null && hand == HandState.Hold;
        Vector3 leftWrist = default;
        float leftReach = 0f;
        if (both)
        {
            LeftHold(root, out Vector3 hold, out Quaternion holdRot);
            leftWrist = hold + moved - holdRot * (Quaternion.Inverse(leftHand.rotation) * (PalmOf(leftHand, leftMiddle) - leftHand.position));
            leftReach = ArmReach * (Vector3.Distance(leftUpper.position, leftLower.position) + Vector3.Distance(leftLower.position, leftHand.position));
        }

        Vector3 closer = Vector3.zero;
        for (int i = 0; i < 30; i++)
        {
            Vector3 right = Beyond(rightWrist + closer - rightUpper.position, rightReach);
            closer -= right;
            Vector3 left = both ? Beyond(leftWrist + closer - leftUpper.position, leftReach) * alignWeight : Vector3.zero;
            closer -= left;
            if (right.sqrMagnitude + left.sqrMagnitude < 1e-8f) break;
        }
        return closer;
    }

    private static Vector3 Beyond(Vector3 to, float reach)
        => to.sqrMagnitude > reach * reach ? to * (1f - reach / to.magnitude) : Vector3.zero;

    // Points of the trunk beside or in the gun, wherever it may be moved from here
    private void FindNear(Transform root)
    {
        nearGun.Clear();
        if (trunk == null || current.Gun.TpGrip == null) return;
        Vector3 right = root.rotation * (Quaternion.Inverse(presentation.State.GunTurn) * Vector3.right);
        Vector3 grip = current.Gun.TpGrip.position;
        foreach (var (bone, local) in trunk)
        {
            Vector3 p = bone.TransformPoint(local);
            if (Mathf.Abs(Vector3.Dot(p - grip, right)) < 0.2f) nearGun.Add(p);
        }
    }

    // How far forward the gun has to go to come out of hips, belly and chest
    private float InTrunk(Transform root, Vector3 moved)
    {
        var s = presentation.State;
        if (trunk == null || current.Gun.TpGrip == null || Behind(root, s.GunTurn) < 0f) return 0f;
        Quaternion gun = root.rotation * Quaternion.Inverse(s.GunTurn);
        Vector3 forward = gun * Vector3.forward, up = gun * Vector3.up, right = gun * Vector3.right;
        Vector3 grip = current.Gun.TpGrip.position + moved;
        float ahead = Vector3.Dot(transform.forward, forward), rise = Vector3.Dot(transform.forward, up);
        float butt = StockInChest - current.Behind;

        float need = 0f;
        bool inside = true;
        while (inside && need < MostNeed)
        {
            inside = false;
            foreach (var p in nearGun)
            {
                Vector3 d = p - grip;
                float x = Vector3.Dot(d, right), y = Vector3.Dot(d, up), z = Vector3.Dot(d, forward);
                while (need < MostNeed && z - ahead * need > butt && current.Shape.Holds(x, y - rise * need, z - ahead * need, TrunkGap))
                {
                    need += 0.01f;
                    inside = true;
                }
            }
        }
        return need;
    }

    // Where the left palm rests on the gun, and how it is turned: as in first person, whatever the body's arms and hands measure
    private void LeftHold(Transform root, out Vector3 hold, out Quaternion holdRot)
    {
        var seen = presentation.State.LeftHand;
        if (presentation.State.GunSeen && seen.Valid && ownLeft.Valid)
        {
            Quaternion turn = root.rotation * seen.Turn;
            float thicker = HalfPalm * Mathf.Max(0f, ownLeft.Length / seen.Length - 1f);
            hold = root.TransformPoint(seen.Palm) + turn * Vector3.left * thicker;
            holdRot = turn * Quaternion.Inverse(ownLeft.Turn);
            return;
        }

        var support = current.Gun.TpLeftHandIK ? current.Gun.TpSupport : null;
        hold = support != null ? support.position : root.TransformPoint(glueLocalPos);
        holdRot = support != null ? support.rotation : root.rotation * glueLocalRot;
    }

    // Leans the back sideways until the eyes are over the middle of the body, where the camera is
    private void LeanToCamera(float weight, float follow)
    {
        if (spine[0] == null) return;
        Vector3 eyes = Eyes;
        float aside = Vector3.Dot(eyes - transform.position, transform.right);
        float height = Mathf.Max(0.2f, eyes.y - spine[0].position.y);
        lean = Mathf.Lerp(lean, Mathf.Clamp(Mathf.Atan2(aside, height) * Mathf.Rad2Deg, -MaxLean, MaxLean), follow);
        Bend(lean * weight, transform.forward);
    }

    // Looks the rest of the way with neck and hands, then puts the gun where it belongs: stock at the shoulder,
    // cheek beside it. Guns without a stock go where first person shows them
    private void HoldWhereSeen(float look, float rest, float weight, float follow)
    {
        if (rightHand == null) return;
        var s = presentation.State;
        var root = current.Root.transform;
        Vector3 across = transform.right;
        Quaternion view = transform.rotation * Quaternion.Euler(look, 0f, 0f);
        bool stocked = Behind(root, s.GunTurn) > HasStock;
        pull = s.AimBlend * eyeOnSight * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(letGo.x, letGo.y, Mathf.Abs(look))));

        if (neck != null) neck.rotation = Quaternion.AngleAxis(rest * 0.5f, across) * neck.rotation;
        head.rotation = Quaternion.AngleAxis(rest * 0.5f, across) * head.rotation;
        if (stocked && neck != null)
        {
            // The neck does the leaning; the head turns half of it back to keep looking ahead
            float lay = Mathf.Max(0f, PoseAim - s.AimBlend * eyeOnSight) * weight;
            Vector3 ahead = view * Vector3.forward;
            Quaternion headRot = head.rotation;
            neck.rotation = Quaternion.AngleAxis(cheekLean.x * lay, across) * Quaternion.AngleAxis(-cheekLean.y * lay, ahead) * neck.rotation;
            head.rotation = Quaternion.AngleAxis(-cheekLean.y * 0.6f * lay, ahead) * headRot;
        }
        rightHand.rotation = Quaternion.AngleAxis(rest, across) * rightHand.rotation;

        // Aimed, the barrel points exactly where the player looks
        Quaternion onTarget = view * s.GunTurn * Quaternion.Inverse(root.rotation);
        rightHand.rotation = Quaternion.Slerp(Quaternion.identity, onTarget, PoseAim * weight) * rightHand.rotation;

        Vector3 grip = current.Gun.TpGrip != null ? current.Gun.TpGrip.position : rightHand.position;
        Vector3 place = stocked ? AtShoulder(root, s) : Eyes + view * (Vector3.Lerp(s.GunAtHip, s.GunAtAim, s.AimBlend) + Vector3.forward * (GunForward * s.AimBlend));
        neckUpright = neck.rotation;
        headUpright = head.rotation;
        if (pull > 0f) place = Vector3.Lerp(place, AtEye(root, s, place, stocked, pull * weight), pull);
        gunMove = Vector3.Lerp(gunMove, Quaternion.Inverse(view) * (place - grip), Mathf.Lerp(follow, 1f, pull));

        Vector3 move = view * gunMove * weight;
        move -= BeyondLeftArm(move);
        SolveTwoBone(rightUpper, rightLower, rightHand, rightHand.position + move, rightHand.rotation, 1f, 1f);

        Vector3 aside = Aside(root, root.position, root.rotation, 0f) * weight;
        if (aside.sqrMagnitude > 0f) SolveTwoBone(rightUpper, rightLower, rightHand, rightHand.position + aside, rightHand.rotation, 1f, 1f);
    }

    // Grip position with the sights at the eye, the head tilted over the stock. Leaves the head tilted
    private Vector3 AtEye(Transform root, in PresentationState s, Vector3 place, bool stocked, float weight)
    {
        Quaternion gun = root.rotation * Quaternion.Inverse(s.GunTurn);
        Vector3 forward = gun * Vector3.forward, up = gun * Vector3.up, right = gun * Vector3.right;
        if (stocked && !current.CheekSettled)
        {
            current.Cheek = FindCheek(place - forward * current.Behind, forward, up, right);
            // The shoulder only is where it stays once fully aimed, in the stance this body ends up with
            current.CheekSettled = !trying && s.AimBlend > 0.99f && (arms == null || current.Stances[s.Crouch > 0.5f ? 3 : 2].Known);
        }

        // From here on the gun hangs on the head, so both breathe together
        Vector3 want = stocked ? current.Cheek.Value : new Vector3(0f, 0f, Vector3.Dot(place - forward * current.Behind - AimingEye, forward));
        cheek = trying || !stocked || s.AimBlend < 0.05f ? want : Vector3.Lerp(cheek, want, 1f - Mathf.Exp(-matchSpeed * Time.deltaTime));
        Tilt(cheek.x * weight, forward);
        return AimingEye + right * (cheek.y + s.GunAtAim.x) + up * s.GunAtAim.y + forward * (cheek.z + current.Behind);
    }

    // The head tilt (degrees) that lets this gun come closest to the eye of this head, how far beside the eye it then
    // still is, and how far ahead of it the stock ends (m)
    private Vector3 FindCheek(Vector3 from, Vector3 forward, Vector3 up, Vector3 right)
    {
        Vector3 best = Vector3.zero;
        float least = float.MaxValue, height = Vector3.Dot(AimingEye, up);
        for (float tilt = 12f; tilt <= maxHeadTilt; tilt += 5f)
        {
            Tilt(tilt, forward);
            Vector3 eye = AimingEye;
            float drop = height - Vector3.Dot(eye, up);
            for (float ahead = 0f; ahead < 0.13f; ahead += 0.04f)
            {
                float beside = BesideFace(eye + forward * (Vector3.Dot(from - eye, forward) + ahead), forward, up, right, true);
                float cost = beside + Mathf.Max(0f, drop) * 0.5f + tilt * 0.0004f + ahead * 0.15f;
                if (cost >= least) continue;
                least = cost;
                best = new Vector3(tilt, beside, Vector3.Dot(from - eye, forward) + ahead);
            }
        }
        return best;
    }

    private void Tilt(float degrees, Vector3 forward)
    {
        Quaternion turn = Quaternion.AngleAxis(-degrees, forward);
        neck.rotation = Quaternion.AngleAxis(-degrees * 0.5f, forward) * neckUpright;
        head.rotation = turn * headUpright;
    }

    // The gun is where the arms could bring it: the head goes the rest of the way to the sights
    private void MeetSights(float weight, float lean)
    {
        if (weight <= 0f || neck == null || current.Gun.TpGrip == null) return;
        var s = presentation.State;
        Quaternion gun = current.Root.transform.rotation * Quaternion.Inverse(s.GunTurn);
        Vector3 line = current.Gun.TpGrip.position - gun * new Vector3(s.GunAtAim.x, s.GunAtAim.y, 0f);
        Vector3 forward = gun * Vector3.forward, up = gun * Vector3.up, right = gun * Vector3.right;
        LeanNeck(line - right * cheek.y, forward, up, right, lean);

        // Whatever the arms could do, the head gives way before the gun goes into it. Quick to go, slow to come back,
        // so it holds still while the body breathes
        Quaternion neckRot = neck.rotation, headRot = head.rotation;
        float lever = Mathf.Max(0.1f, Vector3.Distance(Eyes, neck.position)), away = 0f;
        Vector3 back = line - forward * current.Behind - right * gunAside;   // the gun as if it hadn't moved aside
        for (int i = 0; i < 8; i++)
        {
            float into = BesideFace(back, forward, up, right, true);
            if (into < 0.0005f) break;
            away = Mathf.Min(away + Mathf.Min(into / lever * Mathf.Rad2Deg, 12f), MaxAway);
            GiveWay(away);
        }
        float left = BesideFace(back, forward, up, right, true);
        if (left < 0.0005f) left = 0f;
        gunAside = trying ? left : Mathf.SmoothDamp(gunAside, left, ref asideRate, left > gunAside ? 0.12f : 1f, float.PositiveInfinity, Time.deltaTime);
        headAway = trying ? away : Mathf.SmoothDamp(headAway, away, ref headRate, away > headAway ? 0.12f : 1f, float.PositiveInfinity, Time.deltaTime);
        GiveWay(headAway * weight);

        void GiveWay(float degrees)
        {
            neck.rotation = Quaternion.AngleAxis(degrees * 0.6f, forward) * neckRot;
            head.rotation = Quaternion.AngleAxis(degrees, forward) * headRot;
        }
    }

    // Leans neck and head a little toward the line through the sights, where the arms couldn't bring the gun to the eye
    private void LeanNeck(Vector3 line, Vector3 forward, Vector3 up, Vector3 right, float weight)
    {
        if (weight <= 0f) return;
        Vector3 off = line - AimingEye;
        float lever = Mathf.Max(0.1f, Vector3.Distance(AimingEye, neck.position));
        float side = Soft(Vector3.Dot(off, right) / lever), down = Soft(-Vector3.Dot(off, up) / lever);
        Quaternion headRot = head.rotation;
        Quaternion sideways = Quaternion.AngleAxis(-side * weight, forward);
        neck.rotation = Quaternion.AngleAxis(Mathf.Max(0f, down) * weight, right) * sideways * neck.rotation;
        head.rotation = sideways * sideways * headRot;

        // Grows ever slower toward the most, so nothing stops or starts suddenly
        float Soft(float slope) => maxNeckLean * slope * Mathf.Rad2Deg / (maxNeckLean + Mathf.Abs(slope) * Mathf.Rad2Deg);
    }

    // Grip position with the stock at the right shoulder, moved aside as far as the face needs
    private Vector3 AtShoulder(Transform root, in PresentationState s)
    {
        Quaternion gun = root.rotation * Quaternion.Inverse(s.GunTurn);   // the gun's own forward and up
        Vector3 forward = gun * Vector3.forward, up = gun * Vector3.up, right = gun * Vector3.right;
        Vector3 offset = Vector3.Lerp(stockAtHip, stockAtAim, PoseAim);
        Vector3 stock = rightUpper.position + transform.right * offset.x + transform.up * offset.y + forward * (offset.z + GunForward);

        // The sights' line over the stock; the grip hangs from it as in first person
        Vector3 line = stock + up * StockDrop;
        line += up * (Mathf.Max(0f, Vector3.Dot(Eyes - line, up)) * raiseToEyes * PoseAim);
        line += right * BesideFace(line, forward, up, right);
        return line + forward * current.Behind + right * s.GunAtAim.x + up * s.GunAtAim.y;
    }

    // What is still needed to clear the face with the gun at this place, after the arms had their say
    private Vector3 Aside(Transform root, Vector3 pos, Quaternion rot, float shortGun)
    {
        var s = presentation.State;
        if (face == null || (current.Behind <= HasStock && shortGun <= 0f) || current.Gun.TpGrip == null) return Vector3.zero;
        Quaternion gun = rot * Quaternion.Inverse(s.GunTurn);
        Vector3 forward = gun * Vector3.forward, up = gun * Vector3.up, right = gun * Vector3.right;
        Vector3 grip = pos + current.Gun.TpGrip.position - root.position;
        // On the sights the gun has its place beside the face already, and the head gives way if the arms can't reach it
        float off = (1f - pull) * (current.Behind > HasStock ? 1f : shortGun);
        if (off <= 0f) return Vector3.zero;
        return right * (BesideFace(grip - forward * current.Behind - right * s.GunAtAim.x - up * s.GunAtAim.y, forward, up, right) * off);
    }

    // How far right the gun has to go so no part of the head is inside it
    private float BesideFace(Vector3 line, Vector3 forward, Vector3 up, Vector3 right, bool aimed = false)
    {
        var s = presentation.State;
        float onSight = skull == null ? 0f : aimed ? 1f : pull;
        float aside = 0f;
        if (face != null && onSight < 1f)
            foreach (var p in face)
            {
                Vector3 d = head.TransformPoint(p) - line;
                if (Vector3.Dot(d, forward) < -0.02f) continue;
                float height = Vector3.Dot(d, up);
                float into = Mathf.Min(GunTop - height, height + GunBottom);
                if (into <= 0f) continue;
                float need = Vector3.Dot(d, right) + GunHalfWidth + cheekGap;
                aside = Mathf.Max(aside, need * Mathf.Clamp01(into / 0.03f));   // eases in, so nodding doesn't make it jump
            }
        if (onSight <= 0f) return aside;

        // Aiming, the gun's real shape: behind the sights there is mostly just the stock, which leaves room for the head above it
        float shaped = 0f;
        Vector3 grip = line + right * s.GunAtAim.x + up * s.GunAtAim.y + forward * current.Behind;
        Matrix4x4 headPlace = head.localToWorldMatrix, neckPlace = neck.localToWorldMatrix;
        foreach (var (onNeck, local) in skull)
        {
            Vector3 d = (onNeck ? neckPlace : headPlace).MultiplyPoint3x4(local) - grip;
            shaped = Mathf.Max(shaped, current.Shape.Past(Vector3.Dot(d, right), Vector3.Dot(d, up), Vector3.Dot(d, forward), StockGap));
        }
        return Mathf.Lerp(aside, shaped, onSight);
    }

    // How far the held gun reaches behind its grip
    private float Behind(Transform root, Quaternion turn)
    {
        if (current.Behind >= 0f || current.Gun.TpGrip == null) return current.Behind;
        Vector3 back = root.rotation * (Quaternion.Inverse(turn) * Vector3.back);
        Vector3 grip = current.Gun.TpGrip.position;
        Vector3 down = root.rotation * (Quaternion.Inverse(turn) * Vector3.down);
        float far = 0f, ahead = 0f, below = 0f;
        foreach (var r in current.Renderers)
        {
            var b = r.localBounds;
            // A skinned part's bounds are in its root bone's space
            var space = r is SkinnedMeshRenderer skinned && skinned.rootBone != null ? skinned.rootBone : r.transform;
            for (int i = 0; i < 8; i++)
            {
                var corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) * 2 - 1, (i >> 1 & 1) * 2 - 1, (i >> 2) * 2 - 1));
                Vector3 from = space.TransformPoint(corner) - grip;
                far = Mathf.Max(far, Vector3.Dot(from, back));
                ahead = Mathf.Max(ahead, -Vector3.Dot(from, back));
                below = Mathf.Max(below, Vector3.Dot(from, down));
            }
        }
#if UNITY_EDITOR
        Debug.Log($"[Hold] {current.Root.name}: reaches {far * 100f:F0} cm behind the grip ({(far > HasStock ? "shoulder" : "no stock")}), " +
                  $"first person hands: left {(presentation.State.LeftHand.Valid ? "found" : "MISSING")}, right {(presentation.State.RightHand.Valid ? "found" : "MISSING")}");
#endif
        if (!GunShape.TryRead(root, current.Renderers, grip, root.rotation * Quaternion.Inverse(turn), out current.Shape))
            current.Shape = GunShape.Box(far, ahead, below, presentation.State.GunAtAim.y < 0f ? -presentation.State.GunAtAim.y : 0.1f, -presentation.State.GunAtAim.x);
        return current.Behind = far;
    }

    // How much of a move the left arm can't follow: straight back to the shoulder at the hip, along the barrel once aimed
    private Vector3 BeyondLeftArm(Vector3 move)
    {
        if (leftUpper == null || leftLower == null || leftHand == null) return Vector3.zero;
        var root = current.Root.transform;
        LeftHold(root, out Vector3 hold, out Quaternion holdRot);
        Vector3 palm = holdRot * (Quaternion.Inverse(leftHand.rotation) * (PalmOf(leftHand, leftMiddle) - leftHand.position));
        Vector3 to = hold + move - palm - leftUpper.position;
        float reach = ArmReach * (Vector3.Distance(leftUpper.position, leftLower.position) + Vector3.Distance(leftLower.position, leftHand.position));
        if (to.sqrMagnitude <= reach * reach) return Vector3.zero;

        Vector3 barrel = root.TransformDirection(current.Gun.TpAimAxis);
        float along = Vector3.Dot(to, barrel);
        float inside = along * along - (to.sqrMagnitude - reach * reach);
        Vector3 straight = to * (1f - reach / to.magnitude);
        if (inside < 0f || along <= 0f) return straight;
        // Sliding back along the barrel fades out where the arm only just reaches the barrel's line, or the gun would jump there
        float slide = Mathf.SmoothStep(0f, 1f, Mathf.Sqrt(inside) / (0.35f * reach));
        return Vector3.Lerp(straight, barrel * (along - Mathf.Sqrt(inside)), presentation.State.AimBlend * slide);
    }

    // Right hand a bit further out, so the gun clears the belly
    private void PushGun()
    {
        if (GunForward <= 0f || hips == null || rightHand == null) return;
        Vector3 ahead = Vector3.ProjectOnPlane(hips.forward, Vector3.up).normalized;
        SolveTwoBone(rightUpper, rightLower, rightHand, rightHand.position + ahead * GunForward, rightHand.rotation, layerWeight, layerWeight);
    }

    // Gun back to its grip pose, turned onto the animated left hand for two-hand guns; notes where that hand sits on it
    private void HoldGun()
    {
        var root = current.Root.transform;
        root.localPosition = current.BaseLocalPos;
        root.localRotation = current.BaseLocalRot;
        if (leftHand == null) return;

        AlignToLeftHand(root, current.Gun, PalmOf(leftHand, leftMiddle), alignWeight);
        glueLocalPos = root.InverseTransformPoint(PalmOf(leftHand, leftMiddle));
        glueLocalRot = Quaternion.Inverse(root.rotation) * leftHand.rotation;
    }

    // ===== Reload hand path =====

    // Where the left hand should be this frame, given the reload state
    private Vector3 LeftHandTarget(Vector3 sup)
    {
        var gun = current.Gun;
        Vector3 mag = gun.TpMagWell != null ? gun.TpMagWell.position : sup;
        Vector3 port = gun.TpLoadPort != null ? gun.TpLoadPort.position : mag;
        Vector3 pouch = BeltPosition();

        switch (hand)
        {
            case HandState.Mag:
                // A resumed reload starts partway along the path, so ease onto it
                if (reload.Staged) return Vector3.Lerp(reloadFrom, MagPath(sup, mag, pouch, StagedPath()), Mathf.SmoothStep(0f, 1f, handTime / 0.15f));
                return MagPath(sup, mag, pouch, Frac(handTime, reload.Duration));

            case HandState.ShellStart:
                return Ease(sup, pouch, Frac(handTime, reload.ShellStart));

            case HandState.ShellLoad:
                return ShellPath(pouch, port, Frac(handTime, reload.ShellStep));

            case HandState.ShellEnd:
                return Ease(pouch, sup, Frac(handTime, reload.ShellEnd));

            case HandState.Return:
                return Ease(returnFrom, sup, handTime / returnDuration);

            default:
                return sup;
        }
    }

    private Vector3 BeltPosition() => BeltPosition(belt, hips, transform);

    // Belt point, or front-left of the hips when there is none
    public static Vector3 BeltPosition(Transform belt, Transform hips, Transform body)
    {
        if (belt != null) return belt.position;
        Vector3 origin = hips != null ? hips.position : body.position + Vector3.up;
        return origin - body.right * 0.12f + body.forward * 0.1f;
    }

    // Mag reload, p 0..1: hold -> mag well -> belt -> mag well (seat) -> hold
    public static Vector3 MagPath(Vector3 sup, Vector3 mag, Vector3 pouch, float p)
    {
        if (p < 0.15f) return Ease(sup, mag, p / 0.15f);
        if (p < 0.35f) return Ease(mag, pouch, (p - 0.15f) / 0.2f);
        if (p < 0.6f) return Ease(pouch, mag, (p - 0.35f) / 0.25f);
        if (p < 0.75f) return mag;
        return Ease(mag, sup, (p - 0.75f) / 0.25f);
    }

    // Place on MagPath for a staged reload: magazine to the belt, new one seated, hand on the gun
    private float StagedPath()
    {
        var s = presentation.State;
        if (s.ReloadStage == ReloadStage.None) return Mathf.Lerp(0f, 0.35f, s.StageProgress);
        if (s.ReloadStage == ReloadStage.MagazineOut) return Mathf.Lerp(0.35f, 0.6f, s.StageProgress);
        return Mathf.Lerp(0.6f, 0.75f, s.StageProgress);
    }

    // One shell, c 0..1: belt -> port -> belt
    public static Vector3 ShellPath(Vector3 pouch, Vector3 port, float c)
        => c < 0.6f ? Ease(pouch, port, c / 0.6f) : Ease(port, pouch, (c - 0.6f) / 0.4f);

    private static Vector3 Ease(Vector3 a, Vector3 b, float t) => Vector3.Lerp(a, b, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t)));
    private static float Frac(float time, float duration) => duration > 0f ? Mathf.Clamp01(time / duration) : 1f;

    // ===== Weapon model =====

    // Takes the gun in hand at once, without fading in; for a body that replaces one that held it already
    public void HoldNow()
    {
        if (animator == null || presentation == null) return;
        Show(presentation.State.HeldWeapon);
        bool gun = current != null && current.Gun != null;
        layerWeight = current != null ? 1f : 0f;
        supportWeight = alignWeight = gun ? 1f : 0f;
        lowered = lowerTarget = 0f;
        if (layer >= 0) animator.SetLayerWeight(layer, layerWeight);
    }

    private void Show(WeaponSO weapon)
    {
        if (weapon == currentWeapon) return;
        currentWeapon = weapon;
        hand = HandState.Hold;
        tilt = 0f;

        if (current != null) current.Root.SetActive(false);
        current = weapon != null ? Acquire(weapon) : null;
        if (current != null) current.Root.SetActive(true);

        if (visibility != null) visibility.SetWeaponRenderers(current != null ? current.Renderers : Array.Empty<Renderer>());
        ApplyController(weapon);
    }

    private WorldModel Acquire(WeaponSO weapon)
    {
        if (models.TryGetValue(weapon, out var cached)) return cached;

        var go = rightHand != null ? SpawnWorldModel(weapon) : null;
        if (go == null)
        {
            models[weapon] = null;
            return null;
        }
        var prefab = weapon.viewmodel.gunPrefab;

        var visible = new List<Renderer>();
        foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            if (r.enabled) visible.Add(r);

        var gun = go.GetComponent<GunModel>();
        Attach(go.transform, gun, rightHand, prefab.transform.localScale);
        go.transform.position += rightHand.rotation * GripOffset;
        if (gun == null || gun.TpGrip == null)
            Debug.LogWarning($"[ThirdPersonWeapon] '{prefab.name}' has no TP grip; run Tools > TP Grip Tool.");

        var model = new WorldModel
        {
            Root = go, Gun = gun, Renderers = visible.ToArray(),
            BaseLocalPos = go.transform.localPosition, BaseLocalRot = go.transform.localRotation
        };
        go.SetActive(false);
        models[weapon] = model;
        return model;
    }

    // Static world copy of a weapon's gun prefab: skin and shader, no gun animation, no colliders, Default layer
    public static GameObject SpawnWorldModel(WeaponSO weapon)
    {
        var prefab = weapon != null && weapon.viewmodel != null ? weapon.viewmodel.gunPrefab : null;
        if (prefab == null) return null;

        var go = Instantiate(prefab);
        go.name = "TP_" + prefab.name;
        WeaponLoadout.ApplySkin(go, weapon.viewmodelSkin);
        if (weapon.defaultShader != null) weapon.defaultShader.ApplyTo(go);

        foreach (var a in go.GetComponentsInChildren<Animator>(true)) a.enabled = false;
        foreach (var c in go.GetComponentsInChildren<Collider>(true)) c.enabled = false;
        foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 0;
        return go;
    }

    // Left palm: halfway from the wrist to the middle knuckle
    public static Vector3 PalmOf(Transform hand, Transform middle)
        => middle != null ? Vector3.Lerp(hand.position, middle.position, 0.5f) : hand.position;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    // How far each palm is from its place on the gun (m). False without a settled hold
    public bool CheckHold(out float left, out float right)
    {
        left = right = 0f;
        if (current == null || current.Gun == null || !presentation.State.GunSeen || hand != HandState.Hold ||
            HoldWeight < 1f || lowered > 0f || supportWeight < 1f || alignWeight < 1f) return false;
        var root = current.Root.transform;
        LeftHold(root, out Vector3 hold, out _);
        left = Vector3.Distance(PalmOf(leftHand, leftMiddle), hold);
        if (CopyRightHand && presentation.State.RightHand.Valid && ownRight.Valid)
        {
            RightHold(root, out Vector3 palm, out _);
            right = Vector3.Distance(PalmOf(rightHand, rightMiddle), palm);
        }
        return true;
    }

    public string HeldName => current != null ? current.Root.name.Replace("TP_", "") : "no gun";
    public Transform HeldRoot => current?.Root.transform;
    public GunShape HeldShape => current?.Shape;
#endif

    // Puts the left palm (not the wrist) on palmTarget with the hand at handRot, elbow kept on the animation's side
    public static void PlaceLeftHand(Transform upper, Transform lower, Transform hand, Transform middle,
                                     Vector3 palmTarget, Quaternion handRot, float weight)
    {
        if (upper == null || lower == null || hand == null || weight <= 0f) return;
        Quaternion rot = Quaternion.Slerp(hand.rotation, handRot, weight);
        Vector3 palmOffset = rot * (Quaternion.Inverse(hand.rotation) * (PalmOf(hand, middle) - hand.position));
        SolveTwoBone(upper, lower, hand, palmTarget - palmOffset, handRot, weight, weight);
    }

    // Two Hand only: turns the gun about its grip so the barrel runs toward the left palm. False otherwise.
    public static bool AlignToLeftHand(Transform root, GunModel gun, Vector3 palm, float weight)
    {
        if (gun == null || gun.TpGrip == null || weight <= 0f || gun.TpHold != TpHold.TwoHand) return false;

        Vector3 grip = gun.TpGrip.position;
        Vector3 toPalm = palm - grip;

        // A palm behind or beside the grip means the hand is off the gun: don't spin the gun round to it
        Vector3 barrel = root.TransformDirection(gun.TpAimAxis);
        if (Vector3.Angle(barrel, toPalm) > 75f) return false;

        var delta = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(barrel, toPalm), weight);
        root.SetPositionAndRotation(grip + delta * (root.position - grip), delta * root.rotation);
        return true;
    }

    // Parents a gun to the hand so its TP grip sits on the hand, at the authored scale
    public static void Attach(Transform root, GunModel gun, Transform hand, Vector3 baseScale)
    {
        float s = gun != null ? gun.TpScale : 1f;
        Vector3 hs = hand.lossyScale;

        root.SetParent(hand, false);
        root.localScale = new Vector3(baseScale.x * s / hs.x, baseScale.y * s / hs.y, baseScale.z * s / hs.z);
        root.localPosition = Vector3.zero;
        root.localRotation = Quaternion.identity;

        var grip = gun != null ? gun.TpGrip : null;
        if (grip == null) return;
        root.rotation = hand.rotation * Quaternion.Inverse(grip.rotation) * root.rotation;
        root.position += hand.position - grip.position;
    }

    // Swaps to the weapon's TP override, keeping the locomotion state and time
    private void ApplyController(WeaponSO weapon)
    {
        var vm = weapon != null ? weapon.viewmodel : null;
        var rc = vm != null && vm.thirdPersonController != null ? vm.thirdPersonController : baseController;
        if (rc == null || rc == animator.runtimeAnimatorController) return;

        var info = animator.GetCurrentAnimatorStateInfo(0);
        animator.runtimeAnimatorController = rc;
        animator.Play(info.fullPathHash, 0, info.normalizedTime);
        layer = animator.GetLayerIndex(upperBodyLayer);
        if (layer >= 0) animator.SetLayerWeight(layer, layerWeight);
    }

    // ===== Procedural =====

    private void ApplyPitch(float degrees) => Bend(degrees, transform.right);

    // Spreads a turn over the spine bones
    private void Bend(float degrees, Vector3 axis)
    {
        if (Mathf.Approximately(degrees, 0f)) return;

        float total = 0f;
        for (int i = 0; i < spine.Length; i++) if (spine[i] != null) total += pitchWeights[i];
        if (total <= 0f) return;

        for (int i = 0; i < spine.Length; i++)
        {
            if (spine[i] == null) continue;
            float share = pitchWeights[i] / total;
            spine[i].rotation = Quaternion.AngleAxis(degrees * share, axis) * spine[i].rotation;
        }
    }

    private void AimSpine(Vector3 aimDir, float weight)
        => AimSpine(current.Root.transform, current.Gun.TpAimAxis, spine, pitchWeights, aimDir, weight);

    // Turns the spine so the gun's barrel axis points along aimDir; the last bone takes the remainder
    public static void AimSpine(Transform gun, Vector3 axis, Transform[] spine, Vector3 weights, Vector3 aimDir, float weight)
    {
        float remaining = 0f;
        for (int i = 0; i < spine.Length; i++) if (spine[i] != null) remaining += weights[i];
        if (remaining <= 0f) return;

        for (int i = 0; i < spine.Length; i++)
        {
            if (spine[i] == null) continue;
            float share = weights[i] / remaining;
            remaining -= weights[i];

            Vector3 barrel = gun.TransformDirection(axis);
            var delta = Quaternion.FromToRotation(barrel, aimDir);
            spine[i].rotation = Quaternion.Slerp(Quaternion.identity, delta, share * weight) * spine[i].rotation;
        }
    }

    // Analytic two-bone IK: bends the elbow to reach, then aims the shoulder
    public static void SolveTwoBone(Transform a, Transform b, Transform c, Vector3 targetPos, Quaternion targetRot,
                                    float weight, float rotationWeight)
    {
        if (a == null || b == null || c == null) return;

        Vector3 aPos = a.position, bPos = b.position, cPos = c.position;
        Vector3 hint = bPos;   // the animation's elbow: keep the arm bending to that side
        Vector3 t = Vector3.Lerp(cPos, targetPos, weight);

        Vector3 ab = bPos - aPos, bc = cPos - bPos, ac = cPos - aPos, at = t - aPos;
        float abLen = ab.magnitude, bcLen = bc.magnitude;
        float acLen = ac.magnitude;
        float atLen = Mathf.Clamp(at.magnitude, 0.001f, abLen + bcLen - 0.001f);

        float oldAngle = TriangleAngle(acLen, abLen, bcLen);
        float newAngle = TriangleAngle(atLen, abLen, bcLen);

        Vector3 axis = Vector3.Cross(ab, bc);
        if (axis.sqrMagnitude < 1e-8f) axis = Vector3.Cross(ab, Vector3.up);
        if (axis.sqrMagnitude < 1e-8f) axis = Vector3.Cross(ab, Vector3.forward);
        axis.Normalize();

        b.rotation = Quaternion.AngleAxis((oldAngle - newAngle) * Mathf.Rad2Deg, axis) * b.rotation;

        ac = c.position - aPos;
        if (ac.sqrMagnitude > 1e-8f && at.sqrMagnitude > 1e-8f)
        {
            a.rotation = Quaternion.FromToRotation(ac, at) * a.rotation;

            // Twist about shoulder-to-target (hand stays put) so the elbow returns to the animation's side
            Vector3 n = at.normalized;
            Vector3 e = Vector3.ProjectOnPlane(b.position - aPos, n);
            Vector3 h = Vector3.ProjectOnPlane(hint - aPos, n);
            if (e.sqrMagnitude > 1e-6f && h.sqrMagnitude > 1e-6f)
                a.rotation = Quaternion.AngleAxis(Vector3.SignedAngle(e, h, n), n) * a.rotation;
        }

        if (rotationWeight > 0f) c.rotation = Quaternion.Slerp(c.rotation, targetRot, rotationWeight);
    }

    // Angle opposite side `opposite` in a triangle, radians
    private static float TriangleAngle(float opposite, float side1, float side2)
    {
        float denom = 2f * side1 * side2;
        if (denom <= 0f) return 0f;
        float cos = (side1 * side1 + side2 * side2 - opposite * opposite) / denom;
        return Mathf.Acos(Mathf.Clamp(cos, -1f, 1f));
    }
}

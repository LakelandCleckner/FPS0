using System;
using UnityEngine;

namespace Combat.Weapons
{
    // The single shared first-person arms rig. Weapons don't own arms: on equip,
    // WeaponLoadout hands the rig the weapon's arms controller, and gun models are
    // spawned onto the hand socket.
    //
    // Also the one place the BASE clips are declared. A weapon's clip length for a
    // role is found through its override controller (aoc[baseClip]), so adding a
    // weapon needs no clip names or lengths anywhere.
    //
    // SIGHT ALIGNMENT: on each equip the rig samples the weapon's AimPose clip, finds
    // where the gun's Sight point lands relative to the viewmodel camera's center
    // line, and stores the offset that would put it dead center. While aiming, that
    // offset is applied scaled by PlayerAim.Blend. Measured ONCE from the static pose,
    // not corrected per frame — per-frame correction would pin the sights and erase
    // aim-walk bob, breathing and recoil kick.
    public class ViewmodelRig : MonoBehaviour
    {
        [Serializable]
        public class ClipRoles
        {
            public AnimationClip fire;
            public AnimationClip reload;
            public AnimationClip reloadStart;
            public AnimationClip reloadStep;
            public AnimationClip reloadEnd;
            public AnimationClip equip;
            public AnimationClip stow;
            [Tooltip("Arms only: the static aimed pose, used to measure sight alignment.")]
            public AnimationClip aimPose;
        }

        [Header("Rig")]
        [Tooltip("Animator on Arms_Armature (not the FBX root — clip paths start at root/).")]
        [SerializeField] private Animator armsAnimator;
        [Tooltip("hand_item_r")]
        [SerializeField] private Transform gunSocket;

        [Header("Base clips (the clips used in the BASE controllers)")]
        public ClipRoles armsBaseClips = new ClipRoles();
        public ClipRoles gunBaseClips = new ClipRoles();

        [Header("Sight alignment")]
        [Tooltip("The overlay camera that renders the viewmodel.")]
        [SerializeField] private Camera viewmodelCamera;
        [Tooltip("Found in parents if empty.")]
        [SerializeField] private PlayerAim playerAim;
        [Tooltip("Debug: a dot at true screen center while aiming, to line the sight up against.")]
        [SerializeField] private bool debugCenterDot = false;

        [Tooltip("Found in parents if empty.")]
        [SerializeField] private PlayerMovement playerMovement;

        [Header("Interrupt cross-fade targets")]
        [SerializeField] private string armsActionsLayer = "Actions";
        [SerializeField] private string armsEmptyState = "Empty";
        [SerializeField] private string gunRestState = "Base Pose";

        public Animator Arms => armsAnimator;
        public Transform GunSocket => gunSocket;

        // The weapon whose controller the arms are currently running. Only that
        // weapon's WeaponAnimator may drive the arms.
        public WeaponFireController Current { get; private set; }

        public int ArmsActionsLayer { get; private set; } = -1;

        private Vector3 basePosition;
        private Vector3 aimOffset;      // parent-space shift that centers the sight
        private WeaponViewmodelSO viewmodel;
        private Transform sightPoint;
        private Quaternion baseRotation;
        private WeaponFireController firing;
        private Vector3 kickPos, kickPosVel;   // metres in camera space: x right, y up, z forward
        private Vector3 kickRot, kickRotVel;   // degrees in camera space: pitch up, yaw right, roll

        private const float ShootingHold = 0.2f;     // after the last shot, longer for slow guns
        private const float ShootingIn = 0.08f;
        private const float ShootingOut = 0.35f;
        private const float AirWhileAimed = 0.08f;   // shares of the jump motion
        private const float AirWhileShooting = 0.35f;

        private readonly ViewmodelAirMotion air = new ViewmodelAirMotion();
        private float shootingLeft;
        private float shooting;

        // 0..1, how much the gun is being fired right now; fades out after the last shot
        public float Shooting => Mathf.SmoothStep(0f, 1f, shooting);
        public bool Airborne => air.Airborne;

        // Where the held gun's grip sits from the camera (right, up, forward), so the outside body can hold it there too
        public bool GunMeasured { get; private set; }
        public Vector3 GunAtHip { get; private set; }
        public Vector3 GunAtAim { get; private set; }
        public Quaternion GunTurn { get; private set; } = Quaternion.identity;   // how the aimed gun is turned from the view
        public HandHold LeftHand { get; private set; }   // how each hand holds the gun, in the gun's space
        public HandHold RightHand { get; private set; }

        private static readonly int AimState = Animator.StringToHash("Aim");
        private static readonly string[] FingerNames = { "thumb", "index", "middle", "ring", "pinky" };
        private HandBones leftHand, rightHand;

        public int ArmsEmptyStateHash { get; private set; }
        public int GunRestStateHash { get; private set; }

        private void Awake()
        {
            ArmsEmptyStateHash = Animator.StringToHash(armsEmptyState);
            GunRestStateHash = Animator.StringToHash(gunRestState);
            if (armsAnimator != null)
                ArmsActionsLayer = armsAnimator.GetLayerIndex(armsActionsLayer);

            basePosition = transform.localPosition;
            baseRotation = transform.localRotation;
            if (playerAim == null) playerAim = GetComponentInParent<PlayerAim>();
            if (playerMovement == null) playerMovement = GetComponentInParent<PlayerMovement>();
        }

        private void LateUpdate()
        {
            float blend = playerAim != null ? playerAim.Blend : 0f;
            transform.localPosition = basePosition + (aimOffset + Nudge()) * blend;
            transform.localRotation = baseRotation;
            Tilt(blend);
            TickShooting();
            ApplyAir(blend);
            ApplyKick();
        }

        private void OnDestroy()
        {
            if (firing != null) firing.OnFired -= HandleFired;
        }

        // Per-shot visual kick from the current viewmodel, smaller with stability and while aimed.
        private void HandleFired()
        {
            if (viewmodel == null) return;
            var source = Current != null ? Current.DamageSource : null;
            float rpm = source != null ? source.ResolvedRPM : 0f;
            shootingLeft = Mathf.Max(ShootingHold, rpm > 0f ? 1.3f * 60f / rpm : 0f);
            float stability = source != null ? source.ResolvedStability / 100f : 0.5f;
            float scale = Mathf.Lerp(1f, viewmodel.kickAtMaxStability, stability);
            scale *= Mathf.Lerp(1f, viewmodel.adsKickScale, playerAim != null ? playerAim.Blend : 0f);

            // Impulse sized so a critically damped spring peaks at the authored size (v = size x sqrt(k) x e).
            float w = Mathf.Sqrt(viewmodel.springStiffness) * 2.718f;
            kickPosVel += new Vector3(0f, 0f, -viewmodel.kickBackMm * 0.001f) * w * scale;
            kickRotVel += new Vector3(viewmodel.kickPitchDeg,
                                      UnityEngine.Random.Range(-1f, 1f) * viewmodel.kickYawDeg,
                                      UnityEngine.Random.Range(-1f, 1f) * viewmodel.kickRollDeg) * w * scale;
        }

        private void TickShooting()
        {
            shootingLeft -= Time.deltaTime;
            bool on = shootingLeft > 0f;
            shooting = Mathf.MoveTowards(shooting, on ? 1f : 0f, Time.deltaTime / (on ? ShootingIn : ShootingOut));
        }

        // Jumping and landing: arms and gun move as one. Turns about the hand at the hip and about the eye when aimed,
        // where up, down and sideways fade out too, so the sights stay close to the centre.
        private void ApplyAir(float blend)
        {
            if (playerMovement == null || viewmodelCamera == null) return;
            air.Step(Time.deltaTime, playerMovement.IsGrounded, playerMovement.VerticalVelocity);
            float scale = viewmodel != null ? viewmodel.airMotion : 0f;
            if (scale <= 0f) return;

            scale *= Mathf.Lerp(1f, AirWhileAimed, blend) * Mathf.Lerp(1f, AirWhileShooting, Shooting);
            Vector3 move = air.Move * scale, turn = air.Turn * scale;
            var cam = viewmodelCamera.transform;
            Vector3 pivot = gunSocket != null ? Vector3.Lerp(gunSocket.position, cam.position, blend) : cam.position;
            transform.RotateAround(pivot, cam.forward, turn.z);
            transform.RotateAround(pivot, cam.right, -turn.x);
            transform.RotateAround(pivot, cam.up, turn.y);
            transform.position += cam.right * (move.x * (1f - blend)) + cam.up * (move.y * (1f - blend)) + cam.forward * move.z;
        }

        private void ApplyKick()
        {
            float k = viewmodel != null ? viewmodel.springStiffness : 320f;
            float c = viewmodel != null ? viewmodel.springDamping : 30f;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            // Two substeps keep the spring stable at low frame rates.
            for (int i = 0; i < 2; i++)
            {
                float h = dt * 0.5f;
                kickPosVel += (-k * kickPos - c * kickPosVel) * h;
                kickPos += kickPosVel * h;
                kickRotVel += (-k * kickRot - c * kickRotVel) * h;
                kickRot += kickRotVel * h;
            }
            // Camera axes, not the rig's: the rig is rotated in the prefab, so its own axes push sideways.
            var cam = viewmodelCamera != null ? viewmodelCamera.transform : transform;
            Vector3 world = cam.right * kickPos.x + cam.up * kickPos.y + cam.forward * kickPos.z;
            transform.localPosition += transform.parent != null ? transform.parent.InverseTransformVector(world) : world;

            // Turns about the sight, so the dot stays on screen centre while the muzzle rises.
            Vector3 pivot = sightPoint != null ? sightPoint.position : transform.position;
            transform.RotateAround(pivot, cam.right, -kickRot.x);
            transform.RotateAround(pivot, cam.up, kickRot.y);
            transform.RotateAround(pivot, cam.forward, kickRot.z);
        }

        // The viewmodel's ADS tilt, rotated around the front sight so the post stays put.
        private void Tilt(float blend)
        {
            if (viewmodel == null || viewmodel.adsTiltDeg == Vector2.zero || sightPoint == null || viewmodelCamera == null || blend <= 0f) return;
            var cam = viewmodelCamera.transform;
            Vector3 pivot = sightPoint.position;
            transform.RotateAround(pivot, cam.right, -viewmodel.adsTiltDeg.x * blend);
            transform.RotateAround(pivot, cam.up, viewmodel.adsTiltDeg.y * blend);
        }

        // The viewmodel's ADS nudge, read live so it can be tuned in play mode.
        private Vector3 Nudge()
        {
            if (viewmodel == null || viewmodel.adsNudgeMm == Vector2.zero || viewmodelCamera == null) return Vector3.zero;
            Vector3 world = viewmodelCamera.transform.TransformVector(new Vector3(viewmodel.adsNudgeMm.x, viewmodel.adsNudgeMm.y, 0f) * 0.001f);
            return transform.parent != null ? transform.parent.InverseTransformVector(world) : world;
        }

        private void OnGUI()
        {
            if (!debugCenterDot || playerAim == null || playerAim.Blend < 0.99f) return;
            float x = Screen.width * 0.5f, y = Screen.height * 0.5f;
            var old = GUI.color;
            GUI.color = Color.black;
            GUI.DrawTexture(new Rect(x - 2f, y - 2f, 4f, 4f), Texture2D.whiteTexture);
            GUI.color = Color.red;
            GUI.DrawTexture(new Rect(x - 1f, y - 1f, 2f, 2f), Texture2D.whiteTexture);
            GUI.color = old;
        }

        // Called by WeaponLoadout BEFORE OnEquipStarted fires. Swapping the controller
        // and rebinding clears triggers, so the Equip trigger must come after this.
        public void SetWeapon(WeaponFireController weapon, RuntimeAnimatorController controller,
                              Transform sight)
        {
            if (firing != null) firing.OnFired -= HandleFired;
            Current = weapon;
            firing = weapon;
            if (firing != null) firing.OnFired += HandleFired;
            kickPos = kickPosVel = kickRot = kickRotVel = Vector3.zero;
            shootingLeft = shooting = 0f;
            var source = weapon != null ? weapon.DamageSource : null;
            viewmodel = source != null && source.Weapon != null ? source.Weapon.viewmodel : null;
            sightPoint = sight;
            GunMeasured = false;
            if (armsAnimator == null || controller == null) return;

            if (armsAnimator.runtimeAnimatorController != controller)
                armsAnimator.runtimeAnimatorController = controller;

            MeasureSightAlignment(controller, sight);

            // Also restores the pose the measurement sampled over.
            armsAnimator.Rebind();
            armsAnimator.Update(0f);
            MeasureHold(sight);

            if (ArmsActionsLayer < 0)
                ArmsActionsLayer = armsAnimator.GetLayerIndex(armsActionsLayer);
        }

        private void MeasureSightAlignment(RuntimeAnimatorController controller, Transform sight)
        {
            aimOffset = Vector3.zero;
            var baseClip = armsBaseClips.aimPose;
            if (sight == null || viewmodelCamera == null || baseClip == null) return;

            var clip = controller is AnimatorOverrideController aoc ? aoc[baseClip] : baseClip;
            if (clip == null) return;

            transform.localPosition = basePosition;
            transform.localRotation = baseRotation;
            clip.SampleAnimation(armsAnimator.gameObject, 0f);

            // Where the sight sits relative to the camera's center line; zero X/Y
            // there means dead center on screen, whatever the FOV.
            var cam = viewmodelCamera.transform;
            Vector3 local = cam.InverseTransformPoint(sight.position);
            Vector3 worldShift = cam.TransformVector(new Vector3(-local.x, -local.y, 0f));

            aimOffset = transform.parent != null
                ? transform.parent.InverseTransformVector(worldShift)
                : worldShift;
        }

        // Read right after the rebind, while the arms stand in their hip pose; then once more in the aimed pose
        private void MeasureHold(Transform sight)
        {
            var gun = sight != null ? sight.GetComponentInParent<GunModel>(true) : null;
            if (gun == null || gun.TpGrip == null || viewmodelCamera == null) return;
            var cam = viewmodelCamera.transform;
            transform.localPosition = basePosition;
            transform.localRotation = baseRotation;
            GunAtHip = GunAtAim = cam.InverseTransformPoint(gun.TpGrip.position);
            FindHands();
            GunTurn = Quaternion.Inverse(cam.rotation) * gun.transform.rotation;
            LeftHand = leftHand != null ? leftHand.Read(gun.transform) : default;
            RightHand = rightHand != null ? rightHand.Read(gun.transform) : default;

            if (armsAnimator.HasState(0, AimState))
            {
                armsAnimator.Play(AimState, 0, 0f);
                armsAnimator.Update(0f);
                transform.localPosition = basePosition + aimOffset + Nudge();
                GunAtAim = cam.InverseTransformPoint(gun.TpGrip.position);
                GunTurn = Quaternion.Inverse(cam.rotation) * gun.transform.rotation;
                transform.localPosition = basePosition;
                armsAnimator.Rebind();
                armsAnimator.Update(0f);
            }
            GunMeasured = true;
        }

        // Every set of arms has the same skeleton and rest shape, so the bones are looked up once
        private void FindHands()
        {
            if (leftHand != null && rightHand != null) return;
            // From the rig's root: the arms mesh sits beside the armature with the Animator, not under it
            foreach (var mesh in GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var bones = mesh.bones;
                if (mesh.sharedMesh == null || Array.Find(bones, t => t != null && t.name == "hand_l") == null) continue;
                var binds = mesh.sharedMesh.isReadable ? mesh.sharedMesh.bindposes : null;
                leftHand = FindHand("_l", bones, binds);
                rightHand = FindHand("_r", bones, binds);
                break;
            }
            if (leftHand == null || rightHand == null)
                Debug.LogWarning("[ViewmodelRig] No hand bones found on the first person arms; the outside body can't copy the hold.", this);
        }

        private static HandBones FindHand(string side, Transform[] bones, Matrix4x4[] binds)
        {
            var names = new string[HandBones.FingerJoints];
            for (int i = 0; i < names.Length; i++) names[i] = $"{FingerNames[i / 3]}_0{i % 3 + 1}{side}";
            var hand = HandBones.Find(n => Array.Find(bones, t => t != null && t.name == n), "hand" + side, names);
            if (hand != null && binds != null) hand.RestFrom(bones, binds);
            return hand;
        }

        // Length of the clip this controller plays for a base clip's role.
        public static float LengthOf(RuntimeAnimatorController controller, AnimationClip baseClip)
        {
            if (controller == null || baseClip == null) return 0f;
            var clip = controller is AnimatorOverrideController aoc ? aoc[baseClip] : baseClip;
            return clip != null ? clip.length : 0f;
        }
    }
}
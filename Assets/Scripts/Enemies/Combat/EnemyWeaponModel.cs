using System.Collections.Generic;
using UnityEngine;
using Combat.AI;
using Combat.Core;
using Combat.Stats;
using Combat.Weapons;

namespace Combat.Enemies
{
    // Holds a weapon's world model by its TP grip, same as the player body: barrel onto the animated left hand for long guns, aimed through the spine.
    // Goes on the back while EnemyTraversal needs both hands (climbs, jumps and falls), and back in them right after.
    [DefaultExecutionOrder(120)]
    [RequireComponent(typeof(Animator))]
    public class EnemyWeaponModel : MonoBehaviour
    {
        [Tooltip("Visual only: gun prefab, skin and shader come from its viewmodel. Damage comes from the ranged stats.")]
        [SerializeField] private WeaponSO weapon;

        [Header("Aim")]
        [Tooltip("Seconds to blend the barrel onto the aim line when raising or lowering.")]
        [SerializeField, Min(0.01f)] private float aimBlend = 0.2f;
        [Tooltip("Share of the aim turn per bone: spine, chest, upper chest.")]
        [SerializeField] private Vector3 spineWeights = new Vector3(0.3f, 0.3f, 0.4f);
        [Tooltip("How far the back bends to aim up or down (degrees). The right arm and the head take the rest.")]
        [SerializeField, Range(0f, 90f)] private float maxSpinePitch = 15f;
        [Tooltip("Height on the target the barrel points at between bursts (m).")]
        [SerializeField] private float targetAimHeight = 1.2f;

        [Header("Left hand")]
        [Tooltip("Seconds to blend the barrel onto the animated left hand.")]
        [SerializeField, Min(0.01f)] private float supportBlend = 0.15f;

        [Header("Fire kick")]
        [Tooltip("Upward upper-body kick per shot (degrees).")]
        [SerializeField] private float kickDegrees = 3f;
        [Tooltip("Seconds the kick takes to settle.")]
        [SerializeField, Min(0.01f)] private float kickTime = 0.12f;

        [Header("Reload")]
        [Tooltip("The controller plays a reload clip: the left hand follows it off the gun. Off: the gun just rolls.")]
        [SerializeField] private bool reloadClip;
        [Tooltip("Gun roll during a reload (degrees). Flip the sign if it rolls away from the body.")]
        [SerializeField] private float reloadTilt = 25f;
        [Tooltip("Seconds to roll the gun in or out.")]
        [SerializeField, Min(0.01f)] private float tiltTime = 0.15f;

        [Header("On the back (climbs and drops)")]
        [Tooltip("Seconds to move the gun between the hand and the back.")]
        [SerializeField, Min(0.01f)] private float stowTime = 0.25f;
        [Tooltip("Where the middle of the gun sits, from the upper chest: right, up, forward (m). More negative forward = further off the back.")]
        [SerializeField] private Vector3 backOffset = new Vector3(0f, 0f, -0.25f);
        [Tooltip("Lean of the barrel from straight up, toward the left shoulder (degrees).")]
        [SerializeField, Range(-180f, 180f)] private float backAngle = 35f;

        public WeaponSO Weapon => weapon;
        public GunModel Gun { get; private set; }
        public Transform Muzzle => Gun != null ? Gun.Muzzle : null;

        private Animator animator;
        private EnemyRangedAttack ranged;
        private CombatantStats stats;
        private EnemyPerception perception;
        private EnemyMover mover;
        private readonly Transform[] spine = new Transform[3];
        private float aimWeight;
        private Transform rightHand, rightUpper, neck, leftUpper, leftLower, leftHand, leftMiddle;
        private float kickClock = -1f, tilt;
        private Vector3 glueLocalPos;
        private Quaternion glueLocalRot = Quaternion.identity;
        private Vector3 baseLocalPos;
        private Quaternion baseLocalRot;
        private float supportWeight;
        private float stow; // 0 = in the hand, 1 = on the back
        private bool spawned;

        private void Awake() => EnsureModel();

        private void OnEnable()
        {
            if (ranged != null) ranged.Fired += HandleFired;
        }

        private void OnDisable()
        {
            if (ranged != null) ranged.Fired -= HandleFired;
            kickClock = -1f;
            tilt = 0f;
            stow = 0f;
        }

        private void HandleFired() => kickClock = 0f;

        // Spawns and attaches the model once; safe to call from other components' Awake
        public GunModel EnsureModel()
        {
            if (spawned) return Gun;
            spawned = true;

            animator = GetComponent<Animator>();
            ranged = GetComponentInParent<EnemyRangedAttack>();
            stats = GetComponentInParent<CombatantStats>();
            perception = GetComponentInParent<EnemyPerception>();
            mover = GetComponentInParent<EnemyMover>();
            if (animator == null || !animator.isHuman) return null;

            rightHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
            rightUpper = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            neck = animator.GetBoneTransform(HumanBodyBones.Neck);
            leftUpper = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            leftLower = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            leftHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
            leftMiddle = animator.GetBoneTransform(HumanBodyBones.LeftMiddleProximal);
            spine[0] = animator.GetBoneTransform(HumanBodyBones.Spine);
            spine[1] = animator.GetBoneTransform(HumanBodyBones.Chest);
            spine[2] = animator.GetBoneTransform(HumanBodyBones.UpperChest);
            if (rightHand == null) return null;

            var model = ThirdPersonWeapon.SpawnWorldModel(weapon);
            if (model == null) return null;
            Gun = model.GetComponent<GunModel>();
            ThirdPersonWeapon.Attach(model.transform, Gun, rightHand, weapon.viewmodel.gunPrefab.transform.localScale);
            baseLocalPos = model.transform.localPosition;
            baseLocalRot = model.transform.localRotation;
            return Gun;
        }

        // After animation and look-at: gun back to its grip, barrel onto the animated left hand, then aimed through the spine
        private void LateUpdate()
        {
            if (Gun == null) return;
            if (stats != null && stats.IsDying)
            {
                supportWeight = aimWeight = 0f;
                // Killed on the wall: the gun stays on the back instead of trailing the hand
                if (stow > 0f)
                {
                    Gun.transform.localPosition = baseLocalPos;
                    Gun.transform.localRotation = baseLocalRot;
                    MoveToBack();
                }
                return;
            }

            float dt = Time.deltaTime;
            bool handsBusy = mover != null && mover.HandsBusy;
            stow = Mathf.MoveTowards(stow, handsBusy ? 1f : 0f, dt / stowTime);
            bool reloading = !handsBusy && ranged != null && ranged.IsReloading;
            bool handOnGun = animator.enabled && !handsBusy && !(reloading && reloadClip);
            supportWeight = Mathf.MoveTowards(supportWeight, handOnGun ? 1f : 0f, dt / supportBlend);
            tilt = Mathf.MoveTowards(tilt, reloading && !reloadClip ? 1f : 0f, dt / tiltTime);

            var root = Gun.transform;
            root.localPosition = baseLocalPos;
            root.localRotation = baseLocalRot;
            if (leftHand != null)
            {
                ThirdPersonWeapon.AlignToLeftHand(root, Gun, ThirdPersonWeapon.PalmOf(leftHand, leftMiddle), supportWeight);
                // Where the animation's left palm sits on the gun before the procedural moves
                glueLocalPos = root.InverseTransformPoint(ThirdPersonWeapon.PalmOf(leftHand, leftMiddle));
                glueLocalRot = Quaternion.Inverse(root.rotation) * leftHand.rotation;
            }

            UpdateAim();
            ApplyKick(dt);

            // Reload: roll the gun about its barrel; the left hand stays with the hold pose
            if (tilt > 0f && rightHand != null)
            {
                Vector3 barrel = root.TransformDirection(Gun.TpAimAxis);
                rightHand.rotation = Quaternion.AngleAxis(reloadTilt * Mathf.SmoothStep(0f, 1f, tilt), barrel) * rightHand.rotation;
            }

            // Left palm onto TP_Support (when the gun asks for it), else kept where the animation had it on the gun
            var support = Gun.TpLeftHandIK ? Gun.TpSupport : null;
            Vector3 palm = support != null ? support.position : root.TransformPoint(glueLocalPos);
            Quaternion palmRot = support != null ? support.rotation : root.rotation * glueLocalRot;
            ThirdPersonWeapon.PlaceLeftHand(leftUpper, leftLower, leftHand, leftMiddle, palm, palmRot, supportWeight);

            if (stow > 0f) MoveToBack();
        }

        // Moves the gun from its place in the hand toward the back: flat against it, barrel up, middle of the gun on backOffset.
        // Reads the upper chest's axes as right, up and forward, which holds for Mixamo bodies.
        private void MoveToBack()
        {
            var chest = spine[2] != null ? spine[2] : spine[1] != null ? spine[1] : spine[0];
            if (chest == null) return;

            var root = Gun.transform;
            Vector3 handPos = root.position;
            Quaternion handRot = root.rotation;

            Quaternion lean = chest.rotation * Quaternion.AngleAxis(backAngle, Vector3.forward);
            // The gun's own top (its Y axis) turns to the side, so it lies flat
            root.rotation = Quaternion.LookRotation(lean * Vector3.up, lean * Vector3.right)
                            * Quaternion.Inverse(Quaternion.LookRotation(Gun.TpAimAxis, Vector3.up));
            Vector3 grip = Gun.TpGrip != null ? Gun.TpGrip.position : root.position;
            Vector3 middle = Gun.Muzzle != null ? (grip + Gun.Muzzle.position) * 0.5f : grip;
            Vector3 backPos = root.position + chest.position + chest.rotation * backOffset - middle;
            Quaternion backRot = root.rotation;

            // Swings out past the right side on the way, not through the body
            float t = Mathf.SmoothStep(0f, 1f, stow);
            Vector3 swing = chest.right * (Mathf.Sin(t * Mathf.PI) * 0.25f);
            root.SetPositionAndRotation(Vector3.Lerp(handPos, backPos, t) + swing, Quaternion.Slerp(handRot, backRot, t));
        }

        // Upper body pitches up on each shot and settles back
        private void ApplyKick(float dt)
        {
            if (kickClock < 0f) return;
            kickClock += dt;
            if (kickClock >= kickTime) { kickClock = -1f; return; }

            float degrees = -kickDegrees * (1f - kickClock / kickTime);
            Vector3 axis = transform.right;
            float total = spineWeights.x + spineWeights.y + spineWeights.z;
            if (total <= 0f) return;
            for (int i = 0; i < spine.Length; i++)
                if (spine[i] != null) spine[i].rotation = Quaternion.AngleAxis(degrees * spineWeights[i] / total, axis) * spine[i].rotation;
        }

        // Raised weapon: turn the spine so the barrel points at the aim point (burst aim, else the believed target)
        private void UpdateAim()
        {
            var phase = ranged != null ? ranged.CurrentPhase : EnemyRangedAttack.Phase.Lowered;
            bool raised = animator.enabled && stow <= 0f && (ranged == null || !ranged.Staggered)
                          && (phase == EnemyRangedAttack.Phase.Raising || phase == EnemyRangedAttack.Phase.Ready
                              || phase == EnemyRangedAttack.Phase.Bursting);
            bool hasPoint = perception != null && (perception.HasTarget || perception.HasLastKnown);
            aimWeight = Mathf.MoveTowards(aimWeight, raised && hasPoint ? 1f : 0f, Time.deltaTime / aimBlend);
            if (aimWeight <= 0f || !hasPoint) return;

            Vector3 point = phase == EnemyRangedAttack.Phase.Bursting && ranged.LastAimPoint != Vector3.zero
                ? ranged.LastAimPoint
                : perception.AimSpot + Vector3.up * AITargets.OnBody(targetAimHeight);
            var gun = Gun.transform;
            Vector3 dir = point - gun.position;
            if (dir.sqrMagnitude < 0.01f) return;
            dir.Normalize();
            Vector3 flat = new Vector3(dir.x, 0f, dir.z);
            float pitch = Mathf.Asin(Mathf.Clamp(dir.y, -1f, 1f)) * Mathf.Rad2Deg;
            float bend = Mathf.Clamp(pitch, -maxSpinePitch, maxSpinePitch);
            if (Mathf.Approximately(pitch, bend) || flat.sqrMagnitude < 0.0001f || rightUpper == null)
            {
                ThirdPersonWeapon.AimSpine(gun, Gun.TpAimAxis, spine, spineWeights, dir, aimWeight);
                return;
            }

            // Steep aim: the back bends a little, the shoulder raises the gun the rest of the way and the left hand follows it
            Vector3 right = Vector3.Cross(Vector3.up, flat.normalized);
            ThirdPersonWeapon.AimSpine(gun, Gun.TpAimAxis, spine, spineWeights, Quaternion.AngleAxis(-bend, right) * flat.normalized, aimWeight);
            var rest = Quaternion.AngleAxis(-(pitch - bend) * aimWeight, right);
            rightUpper.rotation = rest * rightUpper.rotation;
            if (neck != null) neck.rotation = Quaternion.Slerp(Quaternion.identity, rest, 0.6f) * neck.rotation;
        }

        // Spawned gun's muzzle, or the prefab's before play
        public bool HasMuzzle
        {
            get
            {
                if (Gun != null) return Gun.Muzzle != null;
                var gun = PrefabGun();
                return gun != null && gun.Muzzle != null;
            }
        }

        private GunModel PrefabGun()
        {
            var prefab = weapon != null && weapon.viewmodel != null ? weapon.viewmodel.gunPrefab : null;
            return prefab != null ? prefab.GetComponent<GunModel>() : null;
        }

        // Problems the debug markers list
        public void CollectIssues(List<string> issues)
        {
            var anim = GetComponent<Animator>();
            if (anim == null || anim.avatar == null || !anim.avatar.isHuman) issues.Add("Weapon model: Animator is not Humanoid");
            if (weapon == null) { issues.Add("Weapon model: no weapon"); return; }
            var prefab = weapon.viewmodel != null ? weapon.viewmodel.gunPrefab : null;
            if (prefab == null) { issues.Add($"Weapon model: '{weapon.name}' has no viewmodel gun prefab"); return; }
            var gun = prefab.GetComponent<GunModel>();
            if (gun == null || gun.TpGrip == null) issues.Add($"Weapon model: '{prefab.name}' has no TP grip (Tools > TP Grip Tool)");
            if (gun != null && gun.Muzzle == null) issues.Add($"Weapon model: '{prefab.name}' has no muzzle");
        }
    }
}

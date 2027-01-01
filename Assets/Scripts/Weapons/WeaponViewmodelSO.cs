using UnityEngine;

namespace Combat.Weapons
{
    // Presentation data for a weapon, kept out of WeaponSO's combat data.
    // WeaponSO.viewmodel references one of these.
    [CreateAssetMenu(fileName = "WeaponViewmodel", menuName = "Combat/Weapons/Weapon Viewmodel")]
    public class WeaponViewmodelSO : ScriptableObject
    {
        [Tooltip("Arms controller for this weapon: its AOC_Arms_* override " +
                 "(or AC_Arms_Base directly).")]
        public RuntimeAnimatorController armsController;

        [Tooltip("Gun model prefab. Spawned onto the rig's hand socket per loadout slot. " +
                 "Must contain its own Animator with the gun override controller.")]
        public GameObject gunPrefab;

        [Tooltip("Third-person body controller: an AOC_TP_* override. Empty = the body's base controller.")]
        public RuntimeAnimatorController thirdPersonController;

        [Header("Staged reload")]
        [Tooltip("The magazine reload keeps each finished stage when sprinting or swapping interrupts it. " +
                 "The times below are shares of the reload clip; the arms and gun clips need the same length.")]
        public bool stagedReload = false;
        [Tooltip("The old magazine is gone and the new one isn't in view yet.")]
        [Range(0f, 1f)] public float magazineOutEnd = 0.25f;
        [Tooltip("The new magazine is seated. The rounds count from here, and a gun that wasn't empty can fire.")]
        [Range(0f, 1f)] public float magazineInEnd = 0.55f;
        [Tooltip("The slide or handle is home: an empty gun can fire. The reload time stat runs up to here.")]
        [Range(0f, 1f)] public float readyEnd = 0.85f;
        [Tooltip("Where the motion of an empty reload stops. 1 = the end of the clip.")]
        [Range(0f, 1f)] public float emptyEnd = 1f;
        [Tooltip("Where a gun that wasn't empty carries on after its magazine is in: the hand going back to the hold.")]
        [Range(0f, 1f)] public float finishStart = 0.85f;

        [Header("First draw of a run")]
        [Tooltip("The arms clip of the first draw in a run, like racking the handle. Empty = every draw is the normal one. " +
                 "The arms and gun overrides need the same clip in their First Draw state.")]
        public AnimationClip firstDraw;
        [Tooltip("Share of the clip where the gun can fire, aim and reload. The rest is the hand going back to the hold.")]
        [Range(0.05f, 1f)] public float firstDrawReady = 0.7f;
        [Tooltip("Share of the clip where the ready sound plays: the handle or slide springs home.")]
        [Range(0f, 1f)] public float firstDrawSoundAt = 0.65f;
        [Tooltip("How much longer than a normal draw it takes until the gun is ready.")]
        [Min(0.1f)] public float firstDrawTime = 1.6f;

        [Header("Sway")]
        [Tooltip("Share of the walking sway left while shooting from the hip. 1 = all of it.")]
        [Range(0f, 1f)] public float shootingSway = 1f;
        [Tooltip("Share of the walking sway left while shooting aimed. 1 = all of it.")]
        [Range(0f, 1f)] public float shootingSwayAimed = 1f;
        [Tooltip("How strongly the arms and gun move when jumping and landing. 0 = not at all.")]
        [Range(0f, 2f)] public float airMotion = 0f;

        [Header("Sight alignment")]
        [Tooltip("Fine shift of the aimed pose in millimetres (x right, y up), added to the measured sight alignment. " +
                 "Tune live in play mode with the rig's Debug Center Dot on.")]
        public Vector2 adsNudgeMm = Vector2.zero;
        [Tooltip("Tilt of the aimed pose in degrees around the front sight (x pitch, + raises the muzzle; y yaw, + turns right). " +
                 "Use it to centre the front post in the rear sight, then fix the height with the nudge.")]
        public Vector2 adsTiltDeg = Vector2.zero;

        [Header("Recoil (visual)")]
        [Tooltip("Play the arms fire clip. Off = the procedural kick below does the visual recoil.")]
        public bool playArmsFireClip = false;
        [Tooltip("Play the gun model's own fire clip (bolt, slide).")]
        public bool playGunFireClip = true;
        [Tooltip("Push back toward the camera per shot (mm).")]
        public float kickBackMm = 22f;
        [Tooltip("Muzzle rise per shot (deg).")]
        public float kickPitchDeg = 2.5f;
        [Tooltip("Random sideways turn per shot (deg).")]
        public float kickYawDeg = 0.6f;
        [Tooltip("Random roll per shot (deg).")]
        public float kickRollDeg = 1.5f;
        [Tooltip("Kick scale while fully aimed, so the sights stay readable.")]
        [Range(0f, 1f)] public float adsKickScale = 0.35f;
        [Tooltip("Kick scale at 100 stability (0 stability = full kick).")]
        [Range(0f, 1f)] public float kickAtMaxStability = 0.45f;
        [Tooltip("Spring stiffness. Higher snaps back faster.")]
        [Min(1f)] public float springStiffness = 320f;
        [Tooltip("Spring damping. About 2 x sqrt(stiffness) settles without wobble.")]
        [Min(0f)] public float springDamping = 30f;
    }
}

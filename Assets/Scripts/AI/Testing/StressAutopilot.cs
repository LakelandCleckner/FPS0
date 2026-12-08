#if UNITY_EDITOR || STATUS_DEBUG
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Combat.AI;
using Combat.Weapons;

namespace Combat.Testing
{
    // Plays the player for the stress suite: a virtual gamepad for move, fire and reload, MouseLook for aim.
    public class StressAutopilot
    {
        public enum Mode { Still, Move, Shoot }

        private const float CircleRadius = 8f;
        private const float AimHeight = 1.2f;
        private const float AimRate = 30f;
        // Enemies this close ahead and this near the walking line are in the way
        private const float PathLength = 5f;
        private const float PathHalfWidth = 1.2f;
        private const float ShotRange = 100f;
        // Trigger held this long with no shot gets released for a frame (semi-auto)
        private const float RepressAfter = 0.25f;

        private Gamepad pad;
        private Transform player;
        private MouseLook look;
        private PlayerMovement mover;
        private CharacterController controller;
        private WeaponLoadout loadout;
        private WeaponFireController weapon;
        private WeaponAmmo ammo;
        private Camera cam;

        private Vector2 sentStick;
        private bool sentFire, sentReload;
        private float lastShot;
        private EnemyBrain target;
        private Vector3 centre;
        private bool hasCentre;

        public bool Running => pad != null;
        // The held weapon as of the last tick
        public WeaponFireController HeldWeapon => weapon;

        // Finds the player and adds the virtual gamepad; false when there is no player to drive
        public bool Begin()
        {
            player = AITargets.Player;
            if (player == null) return false;
            look = player.GetComponentInChildren<MouseLook>(true);
            mover = player.GetComponent<PlayerMovement>();
            controller = player.GetComponent<CharacterController>();
            loadout = player.GetComponentInChildren<WeaponLoadout>(true);
            if (look == null) return false;
            pad = InputSystem.AddDevice<Gamepad>("StressAutopilot");
            sentStick = Vector2.zero;
            sentFire = sentReload = false;
            return true;
        }

        public void End()
        {
            Bind(null);
            if (pad != null) InputSystem.RemoveDevice(pad);
            pad = null;
        }

        public void Tick(Mode mode, float dt)
        {
            if (pad == null || look == null) return;
            if (cam == null) cam = Camera.main;
            BindActiveWeapon();

            Vector2 stick = Vector2.zero;
            bool fire = false, reload = false;
            float k = 1f - Mathf.Exp(-AimRate * dt);

            if (mode == Mode.Move)
            {
                // Walk forward while turning: a circle the enemies keep re-pathing after
                stick = Vector2.up;
                float speed = mover != null ? mover.WalkSpeed : 4f;
                look.AddLook(speed / CircleRadius * Mathf.Rad2Deg * dt, look.Pitch * k);
            }
            else if (mode == Mode.Shoot)
            {
                // Walk the circle; the stick is the world direction in the body's frame
                Vector3 walk = CircleDirection();
                Transform body = mover != null ? mover.transform : player;
                stick = new Vector2(Vector3.Dot(walk, body.right), Vector3.Dot(walk, body.forward));

                PickTarget(walk);
                if (target != null && cam != null)
                {
                    Vector3 to = target.transform.position + Vector3.up * AimHeight - cam.transform.position;
                    Vector3 flat = new Vector3(to.x, 0f, to.z);
                    Vector3 fwd = cam.transform.forward;
                    float yawErr = Vector3.SignedAngle(new Vector3(fwd.x, 0f, fwd.z), flat, Vector3.up);
                    float wantPitch = -Mathf.Atan2(to.y, flat.magnitude) * Mathf.Rad2Deg;
                    float pitchErr = look.Pitch - wantPitch;
                    look.AddLook(yawErr * k, pitchErr * k);
                }
                fire = cam != null && CrosshairOnEnemy();

                if (ammo != null && ammo.Magazine == 0 && !ammo.IsReloading) reload = !sentReload;
                if (fire && sentFire && Time.time - lastShot > RepressAfter) { fire = false; lastShot = Time.time; }
            }
            else look.AddLook(0f, look.Pitch * k);

            if (stick != sentStick || fire != sentFire || reload != sentReload)
            {
                var state = new GamepadState { leftStick = stick, rightTrigger = fire ? 1f : 0f };
                if (reload) state = state.WithButton(GamepadButton.West);
                InputSystem.QueueStateEvent(pad, state);
                sentStick = stick;
                sentFire = fire;
                sentReload = reload;
            }
        }

        // Back to a spot and facing, level view, no momentum
        public void PlaceAt(Vector3 position, Quaternion rotation)
        {
            if (player == null) return;
            bool on = controller != null && controller.enabled;
            if (on) controller.enabled = false;
            player.SetPositionAndRotation(position, rotation);
            if (on) controller.enabled = true;
            if (mover != null) mover.ResetVelocity();
            if (look != null) look.AddLook(0f, look.Pitch);
            centre = position;
            hasCentre = true;
            target = null;
        }

        // Tangent of the circle around the start, steered back toward its radius
        private Vector3 CircleDirection()
        {
            Vector3 c = hasCentre ? centre : player.position;
            Vector3 r = player.position - c;
            r.y = 0f;
            float dist = r.magnitude;
            if (dist < 0.5f) return player.forward;
            Vector3 radial = r / dist;
            Vector3 tangent = Vector3.Cross(Vector3.up, radial);
            return (tangent - radial * Mathf.Clamp((dist - CircleRadius) / CircleRadius, -1f, 1f)).normalized;
        }

        // An enemy in the walking path first, else the current target until it dies, else the nearest
        private void PickTarget(Vector3 walk)
        {
            Vector3 p = player.position;
            EnemyBrain blocker = null, nearest = null;
            float blockerDist = float.MaxValue, nearestSq = float.MaxValue;
            var list = EnemyBrain.Active;
            for (int i = 0; i < list.Count; i++)
            {
                var b = list[i];
                if (b == null || !b.isActiveAndEnabled) continue;
                Vector3 to = b.transform.position - p;
                to.y = 0f;
                float sq = to.sqrMagnitude;
                if (sq < nearestSq) { nearestSq = sq; nearest = b; }
                float ahead = Vector3.Dot(to, walk);
                if (ahead <= 0f || ahead > PathLength) continue;
                float side = (to - walk * ahead).magnitude;
                if (side <= PathHalfWidth && ahead < blockerDist) { blockerDist = ahead; blocker = b; }
            }
            if (blocker != null) target = blocker;
            else if (target == null || !target.isActiveAndEnabled) target = nearest;
        }

        // The weapon's own centre-screen ray lands on a living enemy
        private bool CrosshairOnEnemy()
        {
            Ray ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            if (!Physics.Raycast(ray, out var hit, ShotRange, Combat.Core.PhysicsLayers.ShotMask(~0), QueryTriggerInteraction.Ignore)) return false;
            var b = hit.collider.GetComponentInParent<EnemyBrain>();
            return b != null && b.isActiveAndEnabled;
        }

        private void BindActiveWeapon()
        {
            var active = loadout != null ? loadout.Active : null;
            if (active != weapon) Bind(active);
        }

        private void Bind(WeaponFireController w)
        {
            if (weapon != null) weapon.OnFired -= HandleFired;
            weapon = w;
            ammo = w != null ? w.GetComponent<WeaponAmmo>() : null;
            if (weapon != null) weapon.OnFired += HandleFired;
        }

        private void HandleFired() => lastShot = Time.time;
    }
}
#endif

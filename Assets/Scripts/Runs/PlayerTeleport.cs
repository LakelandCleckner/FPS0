using UnityEngine;

namespace Combat.Runs
{
    // Moves the player without the character controller pulling them back.
    public static class PlayerTeleport
    {
        public static Transform FindPlayer()
        {
            var movement = Object.FindFirstObjectByType<PlayerMovement>();
            return movement != null ? movement.transform : null;
        }

        // Feet go to the given floor point, so the capsule never starts inside the floor.
        public static void Feet(Transform player, Vector3 feet, Quaternion rotation)
        {
            if (player == null) return;
            var cc = player.GetComponent<CharacterController>();
            Vector3 offset = Vector3.zero;
            if (cc != null)
            {
                Vector3 bottom = player.TransformPoint(cc.center) - Vector3.up * (cc.height * 0.5f * player.lossyScale.y);
                offset = player.position - bottom + Vector3.up * (cc.skinWidth + 0.05f);
            }
            To(player, feet + offset, rotation);
        }

        public static void To(Transform player, Vector3 position, Quaternion rotation)
        {
            if (player == null) return;
            var cc = player.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;
            player.SetPositionAndRotation(position, rotation);
            Physics.SyncTransforms();
            if (cc != null) cc.enabled = true;
            var movement = player.GetComponent<PlayerMovement>();
            if (movement != null) movement.ResetVelocity();
        }
    }
}

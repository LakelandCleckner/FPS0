using UnityEngine;
using Combat.Core;

// Shoves corpses aside as the player walks through them; the player is never blocked or slowed.
[RequireComponent(typeof(CharacterController))]
public class CorpseNudge : MonoBehaviour
{
    [Tooltip("Speed a touched bone is pushed to, as a share of the player's speed. 0 = off.")]
    [Range(0f, 1.5f)] [SerializeField] private float strength = 0.7f;
    [Tooltip("How far past the player's capsule bones are pushed (m).")]
    [Min(0f)] [SerializeField] private float reach = 0.05f;
    [Tooltip("Slower than this (m/s) pushes nothing, so bodies at your feet can settle.")]
    [Min(0f)] [SerializeField] private float minSpeed = 0.5f;

    private static readonly Collider[] hits = new Collider[64];

    private CharacterController cc;

    private void Awake() => cc = GetComponent<CharacterController>();

    private void FixedUpdate()
    {
        if (strength <= 0f || !cc.enabled) return;

        Vector3 velocity = cc.velocity;
        velocity.y = 0f;
        float speed = velocity.magnitude;
        if (speed <= minSpeed) return;
        Vector3 heading = velocity / speed;

        Vector3 centre = transform.TransformPoint(cc.center);
        Vector3 half = Vector3.up * Mathf.Max(0f, cc.height * 0.5f - cc.radius);
        int n = Physics.OverlapCapsuleNonAlloc(centre - half, centre + half, cc.radius + reach, hits,
                                               PhysicsLayers.CorpseMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var rb = hits[i].attachedRigidbody;
            if (rb != null && !rb.isKinematic) Nudge(rb, centre, heading, speed * strength);
        }
    }

    // Forward and out to the side, only up to the target speed, so pushes never stack
    private static void Nudge(Rigidbody rb, Vector3 centre, Vector3 heading, float targetSpeed)
    {
        Vector3 away = rb.worldCenterOfMass - centre;
        away.y = 0f;
        if (Vector3.Dot(away, heading) < 0f) return;   // already behind the player

        Vector3 dir = (away.normalized + heading).normalized;
        float missing = targetSpeed - Vector3.Dot(rb.linearVelocity, dir);
        if (missing > 0f) rb.linearVelocity += dir * missing;
    }
}

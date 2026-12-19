using System.Collections;
using UnityEngine;
using Combat.Loadout;
using Combat.Status;

namespace Combat.Runs
{
    // Player death: costs run time, locks input for a moment, then respawns at full health with a short invulnerability.
    // In a run the player returns where the run space says (room entrance, map respawn point); outside one, to where they started the scene.
    [RequireComponent(typeof(RunManager))]
    public class PlayerRespawn : MonoBehaviour
    {
        private RunManager run;
        private Transform body;
        private CombatantHealth health;
        private PlayerInputRouter input;
        private Vector3 startPosition;
        private Quaternion startRotation;
        private Coroutine routine;

        public bool Down { get; private set; }

        private void Awake()
        {
            run = GetComponent<RunManager>();
            var player = FindFirstObjectByType<PlayerLoadout>();
            if (player != null) health = player.GetComponentInParent<CombatantHealth>();
            if (health == null && player != null) health = player.GetComponentInChildren<CombatantHealth>();
            if (health == null) Debug.LogWarning("[PlayerRespawn] No player CombatantHealth found.");
        }

        private void Start()
        {
            if (health == null) return;
            var mover = health.GetComponentInParent<PlayerMovement>();
            body = mover != null ? mover.transform : health.transform;
            startPosition = body.position;
            startRotation = body.rotation;
        }

        private void OnEnable() { if (health != null) health.OnDeath += HandleDeath; }

        private void OnDisable()
        {
            if (health != null) health.OnDeath -= HandleDeath;
            if (routine != null) { StopCoroutine(routine); routine = null; }
            if (input != null) input.PopLock(this);
            if (health != null) health.Invulnerable = false;
            Down = false;
        }

        private void HandleDeath()
        {
            if (Down) return;
            // A kill that skips damage (self-detonation) can land inside the grace window.
            if (routine != null) StopCoroutine(routine);
            health.Invulnerable = false;
            routine = StartCoroutine(Respawn());
        }

        private IEnumerator Respawn()
        {
            Down = true;
            bool inRun = run.InRun;
            Vector3 diedAt = body.position;
            if (inRun) run.RecordDeath();

            input = PlayerInputRouter.For(health);
            if (input != null) input.PushLock(this);
            var status = health.GetComponent<StatusReceiver>();
            if (status != null) status.ClearStatuses();

            var s = run.Settings;
            float delay = s != null ? s.respawnDelay : 1.5f;
            float grace = s != null ? s.respawnInvulnerability : 2f;
            if (delay > 0f) yield return new WaitForSeconds(delay);

            if (run.InRun || run.AwaitingExit)
            {
                var space = run.Space;
                if (space != null && space.TryGetRespawn(diedAt, out var feet, out var facing)) PlayerTeleport.Feet(body, feet, facing);
            }
            else if (!inRun) PlayerTeleport.To(body, startPosition, startRotation);

            health.Revive();
            if (input != null) input.PopLock(this);
            Down = false;

            health.Invulnerable = grace > 0f;
            if (grace > 0f) yield return new WaitForSeconds(grace);
            health.Invulnerable = false;
            routine = null;
        }

        [ContextMenu("Kill player")]
        private void KillPlayer()
        {
            if (health != null && Application.isPlaying) health.Kill();
        }
    }
}

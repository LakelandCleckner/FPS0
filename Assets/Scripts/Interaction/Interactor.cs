using UnityEngine;
using UnityEngine.InputSystem;

namespace Combat.Interaction
{
    // Finds the interactable the player is looking at and uses it on Player/Interact.
    public class Interactor : MonoBehaviour
    {
        [Tooltip("Reach from the camera, in metres.")]
        [Min(0.1f)] [SerializeField] private float range = 3f;
        [SerializeField] private LayerMask mask = ~0;

        private static readonly RaycastHit[] hits = new RaycastHit[16];

        private PlayerInputRouter input;
        private InputAction interact;
        private Camera cam;

        // What the player can use right now, or null.
        public Interactable Target { get; private set; }

        // Keyboard binding's display name, following rebinds.
        public string KeyName => interact != null ? interact.GetBindingDisplayString(0) : "";

        private void OnDisable() => Target = null;

        private void Update()
        {
            if (input == null) input = PlayerInputRouter.For(this);
            if (input == null) return;
            if (interact == null && !FindAction()) return;

            Target = input.InUI || input.Locked ? null : Find();
            if (Target != null && interact.WasPressedThisFrame()) Target.Interact(this);
        }

        // Looked up by name so this compiles before the input wrapper regenerates.
        private bool FindAction()
        {
            interact = input.Inputs.asset.FindAction("Player/Interact");
            if (interact != null) return true;
            Debug.LogWarning("[Interact] Interact missing from the Player input map.");
            enabled = false;
            return false;
        }

        // The nearest thing hit that isn't the player decides, so walls block the ray.
        private Interactable Find()
        {
            if (cam == null) cam = Camera.main;
            if (cam == null) return null;

            var t = cam.transform;
            int count = Physics.RaycastNonAlloc(t.position, t.forward, hits, range,
                                               Combat.Core.PhysicsLayers.NoCorpses(mask), QueryTriggerInteraction.Ignore);
            Collider nearest = null;
            float best = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                if (hits[i].distance >= best || hits[i].collider.transform.root == transform.root) continue;
                best = hits[i].distance;
                nearest = hits[i].collider;
            }
            if (nearest == null) return null;
            var found = nearest.GetComponentInParent<Interactable>();
            return found != null && found.CanInteract ? found : null;
        }
    }
}

using UnityEngine;

namespace Combat.Interaction
{
    // Something the player can look at and use. Needs a collider on it or a child.
    public abstract class Interactable : MonoBehaviour
    {
        [Tooltip("Shown after the key on the HUD.")]
        [SerializeField] protected string prompt = "Use";

        public string Prompt => prompt;
        public virtual bool CanInteract => isActiveAndEnabled;

        public abstract void Interact(Interactor by);
    }
}

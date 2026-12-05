using UnityEngine;
using Combat.Interaction;
using Combat.Runs;
using Combat.UI;

namespace Combat.Economy
{
    // The hub's interactable for raising item level; opens the inventory screen on its bench tab.
    public class UpgradeBench : Interactable
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        [SerializeField] private Color color = new Color(1f, 0.62f, 0.25f, 1f);

        public override bool CanInteract => base.CanInteract && !SceneLoader.Busy;

        private void Reset() => prompt = "Upgrade gear";

        private void Awake()
        {
            var r = GetComponent<Renderer>();
            if (r == null) return;
            var block = new MaterialPropertyBlock();
            block.SetColor(BaseColorId, color);
            r.SetPropertyBlock(block);
        }

        public override void Interact(Interactor by)
        {
            var screen = InventoryScreen.Active;
            if (screen == null) { Debug.LogWarning("[UpgradeBench] No inventory screen in the scene."); return; }
            screen.OpenBench();
        }
    }
}

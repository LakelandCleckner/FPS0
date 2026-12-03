using UnityEngine;
using Combat.Interaction;

namespace Combat.Runs
{
    // The hub's interactable for starting runs.
    public class RunStone : Interactable
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        [SerializeField] private Color color = new Color(0.4f, 0.8f, 1f, 1f);

        private void Reset() => prompt = "Choose tier";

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
            var run = RunManager.Active;
            if (run != null) Debug.Log($"[RunStone] Tiers 1 to {run.HighestCleared + 1} unlocked.");
        }
    }
}

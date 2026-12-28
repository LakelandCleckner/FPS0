using UnityEngine;
using Combat.Interaction;

namespace Combat.Runs
{
    // The hub's interactable for starting runs.
    public class RunStone : Interactable
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        [SerializeField] private Color color = new Color(0.4f, 0.8f, 1f, 1f);

        public override bool CanInteract => base.CanInteract && !SceneLoader.Busy;

        private void Reset() => prompt = "Choose tier";

        private void Awake()
        {
            var r = GetComponent<Renderer>();
            if (r == null) return;
            var block = new MaterialPropertyBlock();
            block.SetColor(BaseColorId, color);
            r.SetPropertyBlock(block);
        }

        // Opens the tier picker; without one, launches the newest unlocked tier.
        public override void Interact(Interactor by)
        {
            var picker = Combat.UI.TierPicker.Active;
            if (picker != null) { picker.Open(); return; }
            var run = RunManager.Active;
            Launch(run != null ? run.HighestCleared + 1 : 1);
        }

        // cut = black at once instead of fading out.
        public static bool Launch(int tier, bool cut = false)
        {
            var run = RunManager.Active;
            if (run != null && !run.IsUnlocked(tier)) { Debug.LogWarning($"[RunStone] Tier {tier} is locked."); return false; }
            RunLaunch.Request(tier);
            if (SceneLoader.Travel(RunLaunch.DungeonScene, cut)) return true;
            RunLaunch.Clear();
            return false;
        }
    }
}

using UnityEngine;
using Combat.UI;

namespace Combat.Runs
{
    // What happens when a run launched from the hub ends: the results screen, which leads on from there, or straight back to the hub after giving up.
    // Runs started in the Dungeon itself (debug key, tools) stay here.
    [RequireComponent(typeof(RunManager))]
    public class RunReturn : MonoBehaviour
    {
        private RunManager run;
        private RunRecord record;

        private void Awake()
        {
            run = GetComponent<RunManager>();
            record = gameObject.AddComponent<RunRecord>();
        }

        private void OnEnable() => run.Ended += HandleEnded;
        private void OnDisable() => run.Ended -= HandleEnded;

        private void HandleEnded(RunManager r)
        {
            // Busy: already leaving for the main menu
            if (!r.Launched || SceneLoader.Busy) return;
            // Both cover the screen this frame, before the run space's teleport shows. The loader saves after the rest of Ended has run.
            if (r.GaveUp || !RunResults.Show(r, record)) SceneLoader.Travel(RunLaunch.HubScene, cut: true);
        }
    }
}

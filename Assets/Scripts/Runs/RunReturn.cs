using System.Collections;
using UnityEngine;

namespace Combat.Runs
{
    // Sends the player back to the hub when a run launched from there ends: at once through the exit or by giving up, after a delay on any other fail.
    // Runs started in the Dungeon itself (debug key, tools) stay here.
    [RequireComponent(typeof(RunManager))]
    public class RunReturn : MonoBehaviour
    {
        [Tooltip("Seconds between a failed run and the return, so the fail message can be read.")]
        [Min(0f)] [SerializeField] private float failDelay = 3f;

        private RunManager run;

        private void Awake() => run = GetComponent<RunManager>();
        private void OnEnable() => run.Ended += HandleEnded;
        private void OnDisable() => run.Ended -= HandleEnded;

        private void HandleEnded(RunManager r)
        {
            if (!r.Launched) return;
            // Black this frame, before the rooms' teleport shows; the loader saves after the rest of Ended has run.
            if (r.Current == RunManager.State.Failed && !r.GaveUp) StartCoroutine(AfterFail());
            else SceneLoader.Travel(RunLaunch.HubScene, cut: true);
        }

        private IEnumerator AfterFail()
        {
            yield return new WaitForSecondsRealtime(failDelay);
            // A new run started during the delay keeps the player here.
            if (run.InRun || run.Current == RunManager.State.Loading) yield break;
            SceneLoader.Travel(RunLaunch.HubScene);
        }
    }
}

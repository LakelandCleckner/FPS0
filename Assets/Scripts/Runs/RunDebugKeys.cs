using UnityEngine;
using UnityEngine.InputSystem;

namespace Combat.Runs
{
    // Run debug commands. Public so tools can call them; keys come from the Debug input map.
    [RequireComponent(typeof(RunManager))]
    public class RunDebugKeys : MonoBehaviour
    {
        private RunManager run;
        private PlayerInputRouter input;
        private InputAction startRun;

        private void Awake()
        {
            run = GetComponent<RunManager>();
            input = PlayerInputRouter.For(this);
        }

        private void Update()
        {
            if (input == null) input = PlayerInputRouter.For(this);
            if (input == null) return;
            if (startRun == null && !FindActions()) return;
            if (startRun.WasPressedThisFrame()) StartOrExit();
        }

        // Looked up by name so this compiles before the input wrapper regenerates.
        private bool FindActions()
        {
            startRun = input.Inputs.asset.FindAction("Debug/StartRun");
            if (startRun != null) return true;
            Debug.LogWarning("[RunDebug] StartRun missing from the Debug input map.");
            enabled = false;
            return false;
        }

        // Takes the exit of a cleared run, else starts the next tier; nothing during a run.
        public void StartOrExit()
        {
            if (run.InRun) { Debug.Log("[RunDebug] A run is already going."); return; }
            if (run.Current == RunManager.State.Loading) { Debug.Log("[RunDebug] A run is still loading."); return; }
            if (run.AwaitingExit) { run.ExitRun(); return; }
            run.ReturnToIdle();
            run.StartRun(run.HighestCleared + 1);
        }
    }
}

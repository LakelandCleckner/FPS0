using System.Collections;
using UnityEngine;
using Combat.AI;

namespace Combat.Runs
{
    // Where a run takes place: generated rooms or a loaded map. The RunManager picks one per run.
    public interface IRunSpace
    {
        // Work before the run starts (a map load); null when there is none.
        IEnumerator Prepare(RunManager run);
        // False when Prepare failed; the run then doesn't start.
        bool Ready { get; }
        // The run's boss once it has spawned.
        EnemyBrain Boss { get; }
        // A boss waiting somewhere the player has to go; false during the fight.
        bool TryGetBossWaypoint(out Vector3 at);
        // Where a player who died at 'from' comes back.
        bool TryGetRespawn(Vector3 from, out Vector3 feet, out Quaternion facing);
        // Parent and local spots for the reward chest and the exit.
        bool TryGetRewardSpot(float exitInset, float chestGap, out Transform parent, out Vector3 chest, out Vector3 exit);
        // Fills the bar and takes the player to the boss.
        bool SkipToBoss();
    }
}

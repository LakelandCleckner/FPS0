using UnityEngine;
using Combat.Enemies;

namespace Combat.AI
{
    // What a gunner does for a few seconds when its squad leader dies or it gets badly hurt.
    public enum ShakenReaction { None, RunForCover, DuckAndHold, Push }

    // How a rank fights on top of its profile: cover use, range, peek rhythm, strafe, dodge and pace.
    [System.Serializable]
    public struct RankTactics
    {
        [Tooltip("Positive: extra cost on open-ground shooting while cover exists (prefers cover). Negative: extra cost on cover instead (prefers the open).")]
        public float coverPreference;
        [Tooltip("Added to the preferred range (m). Negative pushes closer.")]
        public float rangeShift;
        [Tooltip("Multiplier on hide times between peeks.")]
        public float hideScale;
        [Tooltip("Bursts added per peek.")]
        public int extraPeekBursts;
        [Tooltip("Multiplier on cover hold times.")]
        public float coverHoldScale;
        [Tooltip("Multiplier on strafe intervals (lower = more often).")]
        public float strafeIntervalScale;
        [Tooltip("Multiplier on dodge chances.")]
        public float dodgeChanceScale;
        [Tooltip("Multiplier on walk and run speed.")]
        public float speedScale;
        [Tooltip("Gunners, when their leader dies or they get badly hurt. Run For Cover: stops firing and runs to the nearest cover. Duck And Hold: stays down where it is. Push: runs to closer cover, with shorter breaks between bursts.")]
        public ShakenReaction shakenReaction;
        [Tooltip("Longest that reaction lasts (s).")]
        public float shakenTime;

        public static RankTactics Neutral => new RankTactics
        {
            coverPreference = 4f, rangeShift = 0f, hideScale = 1f, extraPeekBursts = 0, coverHoldScale = 1f,
            strafeIntervalScale = 1f, dodgeChanceScale = 1f, speedScale = 1f,
            shakenReaction = ShakenReaction.None, shakenTime = 0f
        };

        // Takes cover loosely, peeks often
        public static RankTactics Minor => new RankTactics
        {
            coverPreference = 2f, rangeShift = 0f, hideScale = 0.7f, extraPeekBursts = 0, coverHoldScale = 0.7f,
            strafeIntervalScale = 0.8f, dodgeChanceScale = 1f, speedScale = 1.1f,
            shakenReaction = ShakenReaction.RunForCover, shakenTime = 3.5f
        };

        // Holds cover, longer peeks
        public static RankTactics Major => new RankTactics
        {
            coverPreference = 5f, rangeShift = 0f, hideScale = 1f, extraPeekBursts = 1, coverHoldScale = 1.3f,
            strafeIntervalScale = 1f, dodgeChanceScale = 1f, speedScale = 1f,
            shakenReaction = ShakenReaction.DuckAndHold, shakenTime = 2f
        };

        public static RankTactics Elite => new RankTactics
        {
            coverPreference = 4f, rangeShift = -1f, hideScale = 0.8f, extraPeekBursts = 1, coverHoldScale = 1f,
            strafeIntervalScale = 0.8f, dodgeChanceScale = 1.5f, speedScale = 1.1f,
            shakenReaction = ShakenReaction.Push, shakenTime = 5f
        };

        // Advances while firing, rarely hides, dodges a lot
        public static RankTactics Miniboss => new RankTactics
        {
            coverPreference = -3f, rangeShift = -4f, hideScale = 0.5f, extraPeekBursts = 2, coverHoldScale = 0.6f,
            strafeIntervalScale = 0.7f, dodgeChanceScale = 2f, speedScale = 1.15f,
            shakenReaction = ShakenReaction.Push, shakenTime = 5f
        };
    }

    // How an enemy fights: which GOAP capabilities its agent type gets, plus their tuning.
    // Archetypes set a default; modifiers can override it (last layer that sets one wins).
    [CreateAssetMenu(fileName = "BehaviourProfile", menuName = "Combat/Enemies/Behaviour Profile")]
    public class EnemyBehaviourProfileSO : ScriptableObject
    {
        [Header("Capabilities")]
        [Tooltip("Rush in and swing.")]
        public bool melee = true;
        [Tooltip("Sprint at the target and self-detonate in range.")]
        public bool kamikaze = false;
        [Tooltip("When its shield breaks, take cover until it recharges.")]
        public bool shieldCover = false;
        [Tooltip("Hold a firing position and shoot with EnemyRangedAttack.")]
        public bool ranged = false;
        [Tooltip("Search the last known position after losing the target.")]
        public bool search = true;
        [Tooltip("Wander when there's nothing to do.")]
        public bool idle = true;

        [Header("Kamikaze")]
        public float kamikazeTriggerRange = 2.5f;
        [Tooltip("Speed factor on move_speed while rushing.")]
        public float kamikazeSpeedFactor = 2.5f;

        [Header("Cover")]
        [Tooltip("How far from itself the enemy looks for cover.")]
        public float coverSearchRadius = 15f;
        [Tooltip("Cover closer than this to the target is ignored.")]
        public float coverMinTargetDistance = 6f;
        [Tooltip("With no cover found, back away this far from the target instead.")]
        public float retreatDistance = 10f;

        [Header("Ranged: range band")]
        [Tooltip("Closer than this: melee if it has melee, otherwise back up a few steps while shooting, then stand its ground. Max range comes from ranged_max_range.")]
        public float rangedMinRange = 5f;
        [Tooltip("Preferred distance at Normal defensiveness.")]
        public float rangedPreferredRange = 18f;
        [Tooltip("Preferred distance shift toward min (Aggressive) or max (Defensive), as a fraction of the band. 0 = the same distance hurt or not.")]
        [Range(0f, 1f)] public float rangedBandShift = 0f;

        [Header("Ranged: firing positions")]
        [Tooltip("How far from itself the enemy looks for firing points.")]
        public float firingPointSearchRadius = 14f;
        [Tooltip("Seconds between firing point checks.")]
        public float firingPointRecheck = 0.75f;
        [Tooltip("Counts as at the firing point within this distance (m).")]
        public float firingPointTolerance = 1.25f;
        [Tooltip("Other enemies within this distance of a point count against it (m).")]
        public float allySpacing = 2.5f;
        public PointWeights fireWeights = PointWeights.Fire;
        [Tooltip("Speed for short repositions: a combat walk with the rifle up (m/s).")]
        public float walkSpeed = 2f;
        [Tooltip("Speed for long moves and advances (m/s).")]
        public float runSpeed = 3.5f;
        [Tooltip("Moves longer than this run, shorter ones walk (m). With a clear shot it always walks.")]
        public float runDistance = 6f;
        [Tooltip("Face a visible target while walking (strafe). Running always faces the way it's going.")]
        public bool faceWhileMoving = true;
        [Tooltip("Keep firing bursts while walking between firing points with the target in sight. Running never fires.")]
        public bool fireWhileWalking = true;
        [Tooltip("Seconds held at a firing point before looking for a better one (random between min and max). A point that breaks is left at once.")]
        public float pointHoldMin = 2f;
        public float pointHoldMax = 4f;

        [Header("Ranged: strafe and suppress")]
        [Tooltip("Sidestep across the target's view while shooting from an open firing point.")]
        public bool strafe = true;
        [Tooltip("Furthest sidestep either side of the firing point (m).")]
        public float strafeDistance = 2.5f;
        [Tooltip("Seconds between sidesteps (random between min and max).")]
        public float strafeIntervalMin = 1.2f;
        public float strafeIntervalMax = 2.5f;
        [Tooltip("Keep firing at the last known position for a moment after losing sight.")]
        public bool suppress = true;
        [Tooltip("Seconds after losing sight that bursts may still start (capped by Lower After).")]
        public float suppressTime = 2f;
        [Tooltip("Extra aim cone while suppressing (degrees).")]
        public float suppressSpread = 3f;

        [Tooltip("Seconds some of them keep the gun on where a hidden target should come out before moving on (random between min and max).")]
        public float holdAngleMin = 3f;
        public float holdAngleMax = 6f;

        [Header("Ranged: cover")]
        [Tooltip("Fight from cover when there is some in the range band: hide, peek out, burst, duck back. Falls back to firing points.")]
        public bool useCover = true;
        public PointWeights coverWeights = PointWeights.Cover;
        [Tooltip("Seconds held at a cover spot before looking for a better one (random between min and max). Cover that stops hiding is left at once.")]
        public float coverHoldMin = 8f;
        public float coverHoldMax = 15f;
        [Tooltip("Seconds hidden between peeks (random between min and max).")]
        public float hideMin = 0.8f;
        public float hideMax = 2f;
        [Tooltip("Bursts fired per peek before ducking back.")]
        [Min(1)] public int peekBursts = 1;
        [Tooltip("Longest time out of cover per peek (s).")]
        public float peekMaxTime = 3f;

        [Header("Ranged: firing feel")]
        [Tooltip("Aim cone growth per m/s of target speed (degrees).")]
        public float aimErrorPerTargetSpeed = 0.6f;
        [Tooltip("Random spread on burst separation (0 = exact, 0.5 = +-50%). 0 lets a group fire together.")]
        [Range(0f, 1f)] public float burstSeparationJitter = 0f;
        [Tooltip("Seconds without sight of the target before the weapon is lowered (raising again plays the wind-up).")]
        public float lowerAfter = 2.5f;

        [Header("Ranged: fire by distance")]
        [Tooltip("Up to this distance it fires its longest bursts (m).")]
        public float closeFireRange = 9f;
        [Tooltip("From this distance on it fires short, aimed bursts (m).")]
        public float farFireRange = 22f;
        [Tooltip("Multiplier on burst size up close.")]
        [Min(0.1f)] public float closeBurstScale = 1.7f;
        [Tooltip("Multiplier on burst size far away.")]
        [Min(0.1f)] public float farBurstScale = 0.67f;
        [Tooltip("Multiplier on the time between bursts up close.")]
        [Min(0.1f)] public float closePauseScale = 0.75f;
        [Tooltip("Multiplier on the aim cone far away (lower = more accurate).")]
        [Range(0.1f, 1f)] public float farAimScale = 0.75f;
        [Tooltip("How far the aim must settle before a far burst (0-1). Up close it fires at once.")]
        [Range(0f, 1f)] public float farSettle = 0.25f;

        [Header("Dodge")]
        [Tooltip("Quick sidestep when hit, or near announced danger (explosives).")]
        public bool dodge = false;
        [Tooltip("Chance to dodge when hit.")]
        [Range(0f, 1f)] public float dodgeChanceHit = 0.25f;
        [Tooltip("Chance to dodge announced danger in range.")]
        [Range(0f, 1f)] public float dodgeChanceDanger = 0.9f;
        [Tooltip("Seconds between dodges.")]
        public float dodgeCooldown = 3f;
        [Tooltip("Sidestep length (m).")]
        public float dodgeDistance = 2.5f;
        [Tooltip("Dodge speed (m/s).")]
        public float dodgeSpeed = 7f;

        [Header("Ranged: shaken")]
        [Tooltip("Badly hurt below this share of max health: reacts once the way its rank does (see Rank tactics). 0 = never.")]
        [Range(0f, 1f)] public float hurtReactionBelow = 0.5f;
        [Tooltip("Farthest cover it runs to when shaken (m). With none, it gets down where it stands.")]
        [Min(0f)] public float shakenCoverRadius = 10f;

        [Header("Rank tactics")]
        [Tooltip("Adjust tactics by the enemy's rank. Off: every rank fights the same.")]
        public bool useRankTactics = true;
        public RankTactics minorTactics = RankTactics.Minor;
        public RankTactics majorTactics = RankTactics.Major;
        public RankTactics eliteTactics = RankTactics.Elite;
        public RankTactics minibossTactics = RankTactics.Miniboss;
        public RankTactics bossTactics = RankTactics.Miniboss;

        public RankTactics TacticsFor(EnemyRank rank)
        {
            if (!useRankTactics) return RankTactics.Neutral;
            switch (rank)
            {
                case EnemyRank.Major: return majorTactics;
                case EnemyRank.Elite: return eliteTactics;
                case EnemyRank.Miniboss: return minibossTactics;
                case EnemyRank.Boss: return bossTactics;
                default: return minorTactics;
            }
        }

        [Header("Defensiveness")]
        [Tooltip("Added per fraction of max health lost.")]
        public float defDamage = 1.5f;
        [Tooltip("Added per second while the target aims at this enemy.")]
        public float defAimedAt = 0.25f;
        [Tooltip("Added per ally death within Ally Death Radius.")]
        public float defAllyDeath = 0.2f;
        public float defAllyDeathRadius = 12f;
        [Tooltip("Added per second while the target is inside the min range.")]
        public float defProximity = 0.3f;
        [Tooltip("Added when hit from beyond ranged_max_range.")]
        public float defOutranged = 0.35f;
        [Tooltip("Removed per second.")]
        public float defDecay = 0.1f;
        [Range(0f, 1f)] public float aggressiveBelow = 0.33f;
        [Range(0f, 1f)] public float defensiveAbove = 0.66f;

        // Agent type id for this profile.
        public string AgentTypeId => "Enemy_" + name;
    }
}

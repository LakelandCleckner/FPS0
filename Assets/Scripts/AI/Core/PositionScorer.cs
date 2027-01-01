using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.AI;

namespace Combat.AI
{
    // How much each factor counts when scoring a point. One set per purpose (fire now; cover, retreat, search later).
    [Serializable]
    public struct PointWeights
    {
        [Tooltip("Penalty per range-band fraction away from the preferred distance.")]
        public float range;
        [Tooltip("Penalty for distance from the enemy's current position.")]
        public float travel;
        [Tooltip("Penalty per ally standing or reserved near the point.")]
        public float allySpacing;
        [Tooltip("Bonus for a point next to a wall or obstacle.")]
        public float nearCover;
        [Tooltip("Penalty for points inside the target's view direction.")]
        public float exposure;
        [Tooltip("Bonus for keeping the current point (stops flip-flopping).")]
        public float keepCurrent;

        public static PointWeights Fire => new PointWeights
        {
            range = 1f, travel = 0.4f, allySpacing = 1f, nearCover = 0.4f, exposure = 0.3f, keepCurrent = 0.6f
        };

        // Combat cover: nearCover is unused (every candidate is cover)
        public static PointWeights Cover => new PointWeights
        {
            range = 1f, travel = 0.6f, allySpacing = 1f, nearCover = 0f, exposure = 0.3f, keepCurrent = 0.8f
        };
    }

    public enum PointPurpose { Fire }

    // One candidate from the last evaluation, kept for the debug overlay.
    public struct ScoredPoint
    {
        public Vector3 Position;
        public float Score;
        public bool Rejected;
    }

    // Keeps a squad member's points within reach of the squad's anchor.
    public struct Leash
    {
        public bool Active;
        public Vector3 Anchor;
        public float Radius;

        public bool Holds(Vector3 p)
        {
            if (!Active) return true;
            Vector3 d = p - Anchor;
            d.y = 0f;
            return d.sqrMagnitude <= Radius * Radius;
        }

        // 0 at the anchor, 1 at the edge
        public float Stretch(Vector3 p)
        {
            if (!Active || Radius <= 0f) return 0f;
            Vector3 d = p - Anchor;
            d.y = 0f;
            return d.magnitude / Radius;
        }
    }

    // Everything a point search needs.
    public struct PointQuery
    {
        public PointPurpose Purpose;
        public object Owner;
        public Transform Self;
        public Vector3 From;
        public Vector3 Threat;
        // Where the target is heading
        public Vector3 ThreatNext;
        public Vector3 ThreatViewForward;
        public float MinRange;
        public float PreferredRange;
        public float MaxRange;
        public float SearchRadius;
        public float AllySpacing;
        public PointWeights Weights;
        public bool HasCurrent;
        public Vector3 Current;
        public Collider Area;
        // Squad flankers: bonus for points off the threat in this direction (zero = none)
        public Vector3 FlankDir;
        public Leash Leash;
        // Encounter room: points must be inside it
        public bool HasZone;
        public Bounds Zone;
        // Enemy height relative to normal (0 counts as 1)
        public float Size;
    }

    // Weighted NavMesh point choice with a per-frame evaluation cap; callers keep their old point and retry next frame.
    public static class PositionScorer
    {
        public const int MaxEvaluationsPerFrame = 2;
        private const double SecondTurnMs = 0.5;     // searches took this long already: no second turn this frame
        private static readonly long SecondTurnLimit = (long)(SecondTurnMs * 0.001 * Stopwatch.Frequency);
        public const float EyeHeight = 1.5f;
        private const float NormalTargetHeight = 1.2f;
        public static float TargetHeight => AITargets.OnBody(NormalTargetHeight);

        private static readonly float[] Rings = { 3f, 6f, 10f, 14f };
        private const int RingDirections = 10;
        private const int ThreatDirections = 12;
        private const float CoverEdgeDistance = 1.2f;
        public const float FlankWeight = 0.8f;
        // Pull toward the squad's anchor, at the leash edge
        public const float CohesionWeight = 0.5f;
        // Against points on the far side of the threat, which lead past it
        public const float FarSideWeight = 0.8f;

        private static readonly Dictionary<object, Vector3> reserved = new Dictionary<object, Vector3>();
        private static readonly List<Vector3> candidates = new List<Vector3>(64);

        // The best few get a closer look: sight of where the target is heading, cover beside them, allies in the line of fire
        public const int Finalists = 6;
        private const float ForesightWeight = 0.4f;
        private const float CoverBesideWeight = 0.35f;
        private const float AllyLineWeight = 0.6f;
        private const float CoverBesideStep = 1.5f;
        private const float CrouchHeight = 0.9f;
        private const float AllyLineReach = 8f;
        private const float AllyLineWidth = 0.5f;
        private const float AllyHeight = 1.9f;
        private static readonly Vector3[] finalPoints = new Vector3[Finalists];
        private static readonly float[] finalScores = new float[Finalists];

        // Where a hidden target may step out
        private static readonly float[] ExitRings = { 1.5f, 3f, 5f };
        private const int ExitDirections = 8;
        private static int frame = -1;
        private static int evaluations;
        private static long searchTime;
        private static int geometryMask = -1;

        public static int RaysThisFrame { get; private set; }

        private static int GeometryMask
        {
            get
            {
                if (geometryMask == -1) geometryMask = LayerMask.GetMask("Default", "Ground");
                return geometryMask;
            }
        }

        // False once this frame's budget is spent
        public static bool TryBeginEvaluation()
        {
            Tick();
            if (evaluations >= MaxEvaluationsPerFrame) return false;
            if (evaluations > 0 && searchTime >= SecondTurnLimit) return false;
            evaluations++;
            return true;
        }

        // Counts the time until it's disposed as searching
        public static SearchTimer TimeSearch() => new SearchTimer(Stopwatch.GetTimestamp());

        public readonly struct SearchTimer : IDisposable
        {
            private readonly long start;

            public SearchTimer(long start) => this.start = start;

            public void Dispose()
            {
                Tick();
                searchTime += Stopwatch.GetTimestamp() - start;
            }
        }

        // From the eye of an enemy of this size at the point
        public static bool HasLineOfSight(Vector3 point, Vector3 threat, float size = 1f)
        {
            Tick();
            RaysThisFrame++;
            return !Physics.Linecast(point + Vector3.up * EyeHeight * size, threat + Vector3.up * TargetHeight,
                                     GeometryMask, QueryTriggerInteraction.Ignore);
        }

        public static void Release(object owner) => reserved.Remove(owner);

        // How well a point sits on the flank side of the threat
        public static float FlankBonus(Vector3 flankDir, Vector3 threat, Vector3 p)
        {
            if (flankDir.sqrMagnitude < 0.01f) return 0f;
            Vector3 off = Flat(p - threat);
            return off.sqrMagnitude > 0.01f ? FlankWeight * Vector3.Dot(off.normalized, flankDir) : 0f;
        }

        // 0 on our side of the threat, up to FarSideWeight straight behind it
        public static float FarSidePenalty(Vector3 from, Vector3 threat, Vector3 p)
        {
            Vector3 us = Flat(from - threat);
            Vector3 there = Flat(p - threat);
            if (us.sqrMagnitude < 0.01f || there.sqrMagnitude < 0.01f) return 0f;
            return FarSideWeight * Mathf.Max(0f, -Vector3.Dot(us.normalized, there.normalized));
        }

        // Inside the zone's footprint (height ignored)
        public static bool InZone(in Bounds zone, Vector3 p)
        {
            p.y = zone.center.y;
            return zone.Contains(p);
        }

        public static bool TryGetReserved(object owner, out Vector3 point) => reserved.TryGetValue(owner, out point);

        // Best point for the query; record (optional) receives every candidate for debugging.
        public static bool Find(in PointQuery q, out Vector3 best, List<ScoredPoint> record = null)
        {
            using var marker = AIProfiling.FiringPoint.Auto();
            using var timer = TimeSearch();
            best = q.From;
            record?.Clear();
            Gather(q);

            int finalists = 0;
            for (int i = 0; i < candidates.Count; i++)
            {
                Vector3 p = candidates[i];
                bool ok = Score(q, p, out float score);
                record?.Add(new ScoredPoint { Position = p, Score = score, Rejected = !ok });
                if (!ok) continue;
                int at = Place(finalScores, ref finalists, score);
                if (at < 0) continue;
                for (int m = finalists - 1; m > at; m--) finalPoints[m] = finalPoints[m - 1];
                finalPoints[at] = p;
            }

            float bestScore = float.NegativeInfinity;
            bool found = finalists > 0;
            for (int i = 0; i < finalists; i++)
            {
                Vector3 p = finalPoints[i];
                float size = q.Size > 0f ? q.Size : 1f;
                float score = finalScores[i] + CloserLook(p, q.Threat, q.ThreatNext, q.Self, size);
                if (CoverBeside(p, q.Threat, size)) score += CoverBesideWeight;
                if (score <= bestScore) continue;
                bestScore = score;
                best = p;
            }

            if (found) reserved[q.Owner] = best;
            else reserved.Remove(q.Owner);
            return found;
        }

        // Puts a score in its place in the best few, highest first; -1 when it doesn't make it
        public static int Place(float[] scores, ref int count, float score)
        {
            int at = count;
            while (at > 0 && scores[at - 1] < score) at--;
            if (at >= scores.Length) return -1;
            if (count < scores.Length) count++;
            for (int m = count - 1; m > at; m--) scores[m] = scores[m - 1];
            scores[at] = score;
            return at;
        }

        // Extra score for a spot to shoot from: it also sees where the target is heading, and no ally stands in the way
        public static float CloserLook(Vector3 p, Vector3 threat, Vector3 next, Transform self, float size)
        {
            float score = 0f;
            if (Flat(next - threat).sqrMagnitude > 1f && HasLineOfSight(p, next, size)) score += ForesightWeight;
            if (AllyInLine(p + Vector3.up * EyeHeight * size, threat + Vector3.up * TargetHeight, self)) score -= AllyLineWeight;
            return score;
        }

        // A step to either side is hidden from the target, at least crouched
        private static bool CoverBeside(Vector3 p, Vector3 threat, float size)
        {
            Vector3 to = Flat(threat - p);
            if (to.sqrMagnitude < 0.01f) return false;
            Vector3 side = Vector3.Cross(Vector3.up, to.normalized) * CoverBesideStep;
            Vector3 crouched = p + Vector3.up * CrouchHeight * size;
            Vector3 eye = CoverFinder.EyeOf(threat);
            RaysThisFrame += 2;
            return Physics.Linecast(eye, crouched + side, GeometryMask, QueryTriggerInteraction.Ignore)
                   || Physics.Linecast(eye, crouched - side, GeometryMask, QueryTriggerInteraction.Ignore);
        }

        // Another enemy stands in the first few metres of this shot
        public static bool AllyInLine(Vector3 from, Vector3 to, Transform self)
        {
            Vector3 dir = Flat(to - from);
            float length = dir.magnitude;
            if (length < 0.01f) return false;
            dir /= length;
            float reach = Mathf.Min(AllyLineReach, length - 1f);
            var all = EnemyBrain.Active;
            for (int i = 0; i < all.Count; i++)
            {
                var b = all[i];
                if (b == null || b.transform == self) continue;
                Vector3 at = b.transform.position;
                Vector3 off = Flat(at - from);
                float along = Vector3.Dot(off, dir);
                if (along < 0.3f || along > reach) continue;
                if ((off - dir * along).sqrMagnitude > AllyLineWidth * AllyLineWidth) continue;
                float y = Mathf.Lerp(from.y, to.y, along / length);
                if (y > at.y - 0.2f && y < at.y + AllyHeight * b.SizeScale) return true;
            }
            return false;
        }

        // Where a hidden target should come into view of an enemy here: the nearest spot it can walk straight to
        // that we can see, favouring the way it was heading
        public static bool FindExit(Vector3 from, Vector3 target, Vector3 heading, float size, out Vector3 exit)
        {
            using var marker = AIProfiling.Exit.Auto();
            using var timer = TimeSearch();
            exit = target;
            if (!NavMesh.SamplePosition(target, out var start, 2f, NavMesh.AllAreas)) return false;
            heading = Flat(heading);
            heading = heading.sqrMagnitude > 0.04f ? heading.normalized : Vector3.zero;

            float best = float.MaxValue;
            for (int r = 0; r < ExitRings.Length; r++)
            {
                for (int d = 0; d < ExitDirections; d++)
                {
                    float a = (d + r * 0.5f) * Mathf.PI * 2f / ExitDirections;
                    Vector3 dir = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                    float score = ExitRings[r] - 2f * Vector3.Dot(dir, heading);
                    if (score >= best) continue;
                    if (!NavMesh.SamplePosition(start.position + dir * ExitRings[r], out var hit, 1f, NavMesh.AllAreas)) continue;
                    if (NavMesh.Raycast(start.position, hit.position, out _, NavMesh.AllAreas)) continue;
                    if (!HasLineOfSight(from, hit.position, size)) continue;
                    best = score;
                    exit = hit.position;
                }
            }
            return best < float.MaxValue;
        }

        // Rings around the enemy, a ring around the threat at the preferred range, and the current point
        private static void Gather(in PointQuery q)
        {
            candidates.Clear();
            if (q.HasCurrent) candidates.Add(q.Current);

            // Leashed: search around the squad's anchor; outside our zone (e.g. still in a doorway): around the zone
            bool outside = !q.Leash.Active && q.HasZone && !InZone(q.Zone, q.From);
            Vector3 center = q.Leash.Active ? q.Leash.Anchor : outside ? q.Zone.center : q.From;
            float reach = q.Leash.Active ? Mathf.Min(q.SearchRadius, q.Leash.Radius)
                        : outside ? Mathf.Max(q.SearchRadius, q.PreferredRange + 1f) : q.SearchRadius;

            for (int r = 0; r < Rings.Length; r++)
            {
                if (Rings[r] > reach) break;
                for (int d = 0; d < RingDirections; d++)
                {
                    float a = (d + r * 0.5f) * Mathf.PI * 2f / RingDirections;
                    AddSample(center + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * Rings[r]);
                }
            }

            Vector3 fromThreat = Flat(q.From - q.Threat);
            float baseAngle = fromThreat.sqrMagnitude > 0.01f ? Mathf.Atan2(fromThreat.x, fromThreat.z) : 0f;
            for (int d = 0; d < ThreatDirections; d++)
            {
                float a = baseAngle + (d - ThreatDirections / 2) * Mathf.PI * 2f / ThreatDirections;
                Vector3 p = q.Threat + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * q.PreferredRange;
                if (Flat(p - center).sqrMagnitude <= reach * reach) AddSample(p);
            }
        }

        private static void AddSample(Vector3 p)
        {
            if (NavMesh.SamplePosition(p, out var hit, 2f, NavMesh.AllAreas)) candidates.Add(hit.position);
        }

        private static bool Score(in PointQuery q, Vector3 p, out float score)
        {
            score = 0f;
            float dist = Flat(p - q.Threat).magnitude;
            if (dist < q.MinRange || dist > q.MaxRange) return false;
            if (q.Area != null && (q.Area.ClosestPoint(p) - p).sqrMagnitude > 0.01f) return false;
            if (!q.Leash.Holds(p)) return false;
            if (q.HasZone && !InZone(q.Zone, p)) return false;
            if (!HasLineOfSight(p, q.Threat, q.Size > 0f ? q.Size : 1f)) return false;

            var w = q.Weights;
            float band = Mathf.Max(1f, q.MaxRange - q.MinRange);
            score -= w.range * Mathf.Abs(dist - q.PreferredRange) / band;
            score -= w.travel * Flat(p - q.From).magnitude / Mathf.Max(1f, q.SearchRadius);
            score -= w.allySpacing * AlliesNear(q, p);

            if (w.nearCover != 0f && NavMesh.FindClosestEdge(p, out var edge, NavMesh.AllAreas) && edge.distance <= CoverEdgeDistance)
                score += w.nearCover;

            if (w.exposure != 0f)
            {
                Vector3 toPoint = Flat(p - q.Threat);
                Vector3 view = Flat(q.ThreatViewForward);
                if (toPoint.sqrMagnitude > 0.01f && view.sqrMagnitude > 0.01f)
                    score -= w.exposure * Mathf.Max(0f, Vector3.Dot(view.normalized, toPoint.normalized));
            }

            if (q.HasCurrent && Flat(p - q.Current).sqrMagnitude < 1f) score += w.keepCurrent;
            score += FlankBonus(q.FlankDir, q.Threat, p);
            score -= FarSidePenalty(q.From, q.Threat, p);
            score -= CohesionWeight * q.Leash.Stretch(p);
            return true;
        }

        // Other enemies standing near the point, plus points other enemies have reserved
        private static int AlliesNear(in PointQuery q, Vector3 p)
        {
            float r2 = q.AllySpacing * q.AllySpacing;
            int n = 0;
            var all = EnemyBrain.Active;
            for (int i = 0; i < all.Count; i++)
            {
                var b = all[i];
                if (b == null || b.transform == q.Self) continue;
                if (Flat(b.transform.position - p).sqrMagnitude < r2) n++;
            }
            foreach (var kv in reserved)
                if (kv.Key != q.Owner && Flat(kv.Value - p).sqrMagnitude < r2) n++;
            return n;
        }

        private static void Tick()
        {
            if (frame == Time.frameCount) return;
            frame = Time.frameCount;
            evaluations = 0;
            searchTime = 0;
            RaysThisFrame = 0;
        }

        private static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }
    }
}

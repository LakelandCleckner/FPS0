using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace Combat.AI
{
    // The way into gun range: the next spot hidden from the target, reached with as little of the way in its sight as possible.
    // Closer means less way to go along its route, so walking round through a gate counts.
    // Or a short sprint off to one side, when there is none.
    public static class ApproachFinder
    {
        private static readonly float[] Rings = { 6f, 11f, 16f, 22f };
        private const int Directions = 12;
        private const int Finalists = 5;
        private const float MinProgress = 3f;        // a hidden spot has to bring it this much closer (m)
        private const float BreakSightLoss = 3f;     // to get out of sight it may even give up this much (m)
        private const float EdgeReach = 2f;
        private const float SameSpot = 1.5f;
        private const float SampleStep = 2f;
        private const float MaxDetour = 2.2f;        // the walk may be this many times the straight line
        private const float MaxSeen = 8f;            // more of the way in sight than this isn't a hidden way (m)
        private const float MaxSeenExposed = 14f;    // the same, when it stands in sight already
        private const float ExposedCost = 1.5f;      // per metre in sight, against 1 per metre closer
        private const float LengthCost = 0.25f;
        private const float SideWeight = 3f;
        private const float DashLength = 9f;
        private static readonly float[] DashAngles = { 40f, 20f, 60f, 0f };

        private static readonly Dictionary<object, Vector3> reserved = new Dictionary<object, Vector3>();
        private static readonly Vector3[] points = new Vector3[Finalists];
        private static readonly float[] scores = new float[Finalists];
        private static NavMeshPath path;

        // Points along the route to the target and the way left from each
        private static readonly float[] RouteSteps = { 0f, 6f, 12f, 18f, 24f, 40f };
        private static readonly Vector3[] routePoints = new Vector3[RouteSteps.Length + 1];
        private static readonly float[] routeLeft = new float[RouteSteps.Length + 1];
        private static int routeCount;
        private static float routeLength;
        private static readonly Vector3[] corners = new Vector3[64];

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { reserved.Clear(); path = null; }

        // exposed = it stands in the target's sight now: then any hidden spot nearby will do, closer or not.
        // side = 1 or -1: which way round the target it would rather go.
        public static bool FindHidden(Vector3 from, Vector3 threat, bool exposed, int side, float minDistance, float size, object owner,
                                      in Leash leash, bool hasZone, Bounds zone, out Vector3 spot)
        {
            using var marker = AIProfiling.HiddenWay.Auto();
            spot = from;
            Vector3 eye = CoverFinder.EyeOf(threat);
            Route(from, threat);
            Vector3 across = Vector3.Cross(Vector3.up, Flat(from - threat).normalized) * side;

            int count = 0;
            for (int r = 0; r < Rings.Length; r++)
                for (int d = 0; d < Directions; d++)
                {
                    float a = (d + r * 0.5f) * Mathf.PI * 2f / Directions;
                    Vector3 sample = from + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * Rings[r];
                    if (!NavMesh.SamplePosition(sample, out var hit, 2f, NavMesh.AllAreas)) continue;
                    Vector3 p = hit.position;
                    // Against a wall rather than out in its shadow
                    if (NavMesh.FindClosestEdge(p, out var edge, NavMesh.AllAreas) && edge.distance < EdgeReach) p = edge.position;

                    float dist = Flat(p - threat).magnitude;
                    if (dist < minDistance) continue;
                    if (Flat(p - from).sqrMagnitude < SameSpot * SameSpot || Taken(p, owner)) continue;
                    if (!leash.Holds(p) || (hasZone && !PositionScorer.InZone(zone, p))) continue;
                    if (!CoverFinder.Hidden(p, eye, size)) continue;
                    float progress = Progress(p);
                    if (progress < (exposed ? -BreakSightLoss : MinProgress)) continue;

                    float score = progress - LengthCost * Flat(p - from).magnitude + SideWeight * Vector3.Dot(Flat(p - from).normalized, across);
                    Place(p, score, ref count);
                }

            float best = float.NegativeInfinity;
            for (int i = 0; i < count; i++)
            {
                if (!Walk(from, points[i], eye, size, out float length, out float seen)) continue;
                if (seen > (exposed ? MaxSeenExposed : MaxSeen)) continue;
                float straight = Flat(points[i] - from).magnitude;
                if (length > straight * MaxDetour + 4f) continue;
                float score = scores[i] - LengthCost * (length - straight) - ExposedCost * seen;
                if (score <= best) continue;
                best = score;
                spot = points[i];
            }
            if (best == float.NegativeInfinity) return false;
            reserved[owner] = spot;
            return true;
        }

        // A short run toward the target, off to the given side so it never comes straight on
        public static bool FindDash(Vector3 from, Vector3 threat, int side, float minDistance, object owner, out Vector3 spot)
        {
            using var marker = AIProfiling.Dash.Auto();
            spot = from;
            float length = Mathf.Min(DashLength, Flat(threat - from).magnitude - minDistance);
            Route(from, threat);
            Vector3 to = Flat(routePoints[Mathf.Min(1, routeCount - 1)] - from);
            if (length < 1f || to.sqrMagnitude < 0.01f) return false;
            to.Normalize();
            for (int s = 0; s < 2; s++)
                for (int i = 0; i < DashAngles.Length; i++)
                {
                    Vector3 p = from + Quaternion.AngleAxis(DashAngles[i] * (s == 0 ? side : -side), Vector3.up) * to * length;
                    if (!NavMesh.SamplePosition(p, out var hit, 1.5f, NavMesh.AllAreas) || Taken(hit.position, owner)) continue;
                    if (NavMesh.Raycast(from, hit.position, out _, NavMesh.AllAreas)) continue;
                    spot = hit.position;
                    reserved[owner] = spot;
                    return true;
                }
            return false;
        }

        public static void Release(object owner) => reserved.Remove(owner);

        // Works out the way to the target; a straight line when it can't be walked
        private static void Route(Vector3 from, Vector3 threat)
        {
            if (path == null) path = new NavMeshPath();
            int n = 0;
            if (NavMesh.SamplePosition(threat, out var on, 4f, NavMesh.AllAreas)
                && NavMesh.CalculatePath(from, on.position, NavMesh.AllAreas, path) && path.status == NavMeshPathStatus.PathComplete)
                n = path.GetCornersNonAlloc(corners);
            if (n < 2)
            {
                corners[0] = from;
                corners[1] = threat;
                n = 2;
            }

            routeLength = 0f;
            for (int i = 1; i < n; i++) routeLength += Vector3.Distance(corners[i - 1], corners[i]);
            routeCount = 0;
            float before = 0f;
            for (int i = 1; i < n && routeCount < RouteSteps.Length; i++)
            {
                float part = Vector3.Distance(corners[i - 1], corners[i]);
                while (part > 0.01f && routeCount < RouteSteps.Length && RouteSteps[routeCount] <= before + part)
                {
                    float at = RouteSteps[routeCount];
                    routePoints[routeCount] = Vector3.Lerp(corners[i - 1], corners[i], (at - before) / part);
                    routeLeft[routeCount++] = routeLength - at;
                }
                before += part;
            }
            routePoints[routeCount] = corners[n - 1];
            routeLeft[routeCount++] = 0f;
        }

        // How much less way is left from this point: straight to a point of the route, then along it
        private static float Progress(Vector3 p)
        {
            float best = float.NegativeInfinity;
            for (int i = 0; i < routeCount; i++)
            {
                float progress = routeLength - routeLeft[i] - Vector3.Distance(p, routePoints[i]);
                if (progress <= best || NavMesh.Raycast(p, routePoints[i], out _, NavMesh.AllAreas)) continue;
                best = progress;
            }
            return best;
        }

        // Length of the walk and how much of it the target can see; false when it can't get there
        private static bool Walk(Vector3 from, Vector3 to, Vector3 eye, float size, out float length, out float seen)
        {
            length = seen = 0f;
            if (path == null) path = new NavMeshPath();
            if (!NavMesh.CalculatePath(from, to, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete) return false;
            int n = path.GetCornersNonAlloc(corners);
            for (int i = 1; i < n; i++)
            {
                Vector3 a = corners[i - 1], b = corners[i];
                float part = Vector3.Distance(a, b);
                length += part;
                int steps = Mathf.Max(1, Mathf.CeilToInt(part / SampleStep));
                for (int s = 0; s < steps; s++)
                    if (!CoverFinder.Hidden(Vector3.Lerp(a, b, (s + 0.5f) / steps), eye, size)) seen += part / steps;
            }
            return n > 1;
        }

        private static void Place(Vector3 p, float score, ref int count)
        {
            int at = count;
            while (at > 0 && scores[at - 1] < score) at--;
            if (at >= Finalists) return;
            if (count < Finalists) count++;
            for (int m = count - 1; m > at; m--) { scores[m] = scores[m - 1]; points[m] = points[m - 1]; }
            scores[at] = score;
            points[at] = p;
        }

        private static bool Taken(Vector3 p, object owner)
        {
            foreach (var kv in reserved)
                if (kv.Key != owner && (kv.Value - p).sqrMagnitude < SameSpot * SameSpot) return true;
            return false;
        }

        private static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }
    }
}

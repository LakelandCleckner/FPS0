using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.AI;

namespace Combat.AI
{
    public enum HiddenWay { Searching, Found, None }

    // Everything a search for a hidden way in needs.
    public struct HiddenWayQuery
    {
        public object Owner;
        public Vector3 From;
        public Vector3 Threat;
        // It stands in the target's sight now: then any hidden spot nearby will do, closer or not
        public bool Exposed;
        // 1 or -1: which way round the target it would rather go
        public int Side;
        public float MinDistance;
        public float Size;
        public Leash Leash;
        public bool HasZone;
        public Bounds Zone;
    }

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

        private class RouteLine
        {
            public readonly Vector3[] Points = new Vector3[RouteSteps.Length + 1];
            public readonly float[] Left = new float[RouteSteps.Length + 1];
            public int Count;
            public float Length;
        }

        // A search lasts several frames and a dash can come in between, so each has its own
        private static readonly RouteLine searchRoute = new RouteLine();
        private static readonly RouteLine dashRoute = new RouteLine();
        private static readonly Vector3[] corners = new Vector3[64];

        private const double FrameShareMs = 0.4;     // all hidden way searches together, per frame; at least one step always runs
        private static readonly long FrameShare = (long)(FrameShareMs * 0.001 * Stopwatch.Frequency);
        private const float ScoreSlack = 0.1f;       // a path starts and ends on the NavMesh, so it can be a hair shorter than the straight line

        private class Search
        {
            public HiddenWayQuery Query;
            public HiddenWay Result;
            public Vector3 Spot;
            public int AskedAt;
        }

        // In the order they were asked for; only the current one is being worked on
        private static readonly List<Search> queue = new List<Search>();
        private static readonly Stack<Search> spare = new Stack<Search>();
        private static Search current;
        private static bool routed;
        private static int sampleAt, count, walkAt;
        private static float best;
        private static int workFrame = -1;
        private static long worked;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            reserved.Clear();
            queue.Clear();
            current = null;
            workFrame = -1;
            path = null;
        }

        // Asks for a hidden way in. A search is spread over frames and takes its turn, so the owner asks every frame
        // until it has an answer; one that stops asking is dropped.
        public static HiddenWay FindHidden(in HiddenWayQuery q, out Vector3 spot)
        {
            spot = q.From;
            DropForgotten();
            var s = SearchOf(q.Owner);
            if (s == null)
            {
                s = spare.Count > 0 ? spare.Pop() : new Search();
                s.Result = HiddenWay.Searching;
                queue.Add(s);
            }
            // Waiting for its turn: it starts from how things are by then
            if (s != current && s.Result == HiddenWay.Searching) s.Query = q;
            s.AskedAt = Time.frameCount;
            Work();
            if (s.Result == HiddenWay.Searching) return HiddenWay.Searching;

            // Out of date by now: look again
            bool outdated = s.Result == HiddenWay.Found
                ? !CoverFinder.Hidden(s.Spot, CoverFinder.EyeOf(q.Threat), q.Size)
                : s.Query.Exposed != q.Exposed;
            if (outdated)
            {
                s.Query = q;
                s.Result = HiddenWay.Searching;
                return HiddenWay.Searching;
            }

            var result = s.Result;
            if (result == HiddenWay.Found) spot = s.Spot;
            Remove(s);
            return result;
        }

        // Keeps a search going, and its answer waiting, while the owner is busy
        public static void KeepSearch(object owner)
        {
            var s = SearchOf(owner);
            if (s == null) return;
            s.AskedAt = Time.frameCount;
            Work();
        }

        // Works on the searches in the order they were asked for until this frame's share is used up
        private static void Work()
        {
            if (current == null && !StartNext()) return;
            if (workFrame != Time.frameCount)
            {
                workFrame = Time.frameCount;
                worked = 0;
            }
            if (worked >= FrameShare) return;

            using var marker = AIProfiling.HiddenWay.Auto();
            using var timer = PositionScorer.TimeSearch();
            long start = Stopwatch.GetTimestamp();
            long before = worked;
            do
            {
                if (Step()) StartNext();
                worked = before + Stopwatch.GetTimestamp() - start;
            }
            while (current != null && worked < FrameShare);
        }

        private static bool StartNext()
        {
            current = null;
            for (int i = 0; i < queue.Count && current == null; i++)
                if (queue[i].Result == HiddenWay.Searching) current = queue[i];
            routed = false;
            sampleAt = count = walkAt = 0;
            best = float.NegativeInfinity;
            return current != null;
        }

        // One small part of the current search: the route, one spot or one walk. True when the search is done
        private static bool Step()
        {
            ref var q = ref current.Query;
            if (!routed)
            {
                Route(q.From, q.Threat, searchRoute);
                routed = true;
                return false;
            }
            if (sampleAt < Rings.Length * Directions)
            {
                TrySpot(q, sampleAt / Directions, sampleAt % Directions);
                sampleAt++;
                return false;
            }
            // Best first: a walk only ever lowers the score, so the rest can't win any more
            if (walkAt < count && scores[walkAt] + ScoreSlack > best)
            {
                TryWalk(q, walkAt++);
                return false;
            }

            bool found = best > float.NegativeInfinity;
            current.Result = found ? HiddenWay.Found : HiddenWay.None;
            if (found) reserved[q.Owner] = current.Spot;
            return true;
        }

        private static void TrySpot(in HiddenWayQuery q, int r, int d)
        {
            float a = (d + r * 0.5f) * Mathf.PI * 2f / Directions;
            Vector3 sample = q.From + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * Rings[r];
            if (!NavMesh.SamplePosition(sample, out var hit, 2f, NavMesh.AllAreas)) return;
            Vector3 p = hit.position;
            // Against a wall rather than out in its shadow
            if (NavMesh.FindClosestEdge(p, out var edge, NavMesh.AllAreas) && edge.distance < EdgeReach) p = edge.position;

            if (Flat(p - q.Threat).magnitude < q.MinDistance) return;
            if (Flat(p - q.From).sqrMagnitude < SameSpot * SameSpot || Taken(p, q.Owner)) return;
            if (!q.Leash.Holds(p) || (q.HasZone && !PositionScorer.InZone(q.Zone, p))) return;
            if (!CoverFinder.Hidden(p, CoverFinder.EyeOf(q.Threat), q.Size)) return;
            float progress = Progress(p);
            if (progress < (q.Exposed ? -BreakSightLoss : MinProgress)) return;

            Vector3 across = Vector3.Cross(Vector3.up, Flat(q.From - q.Threat).normalized) * q.Side;
            float score = progress - LengthCost * Flat(p - q.From).magnitude + SideWeight * Vector3.Dot(Flat(p - q.From).normalized, across);
            Place(p, score, ref count);
        }

        private static void TryWalk(in HiddenWayQuery q, int i)
        {
            if (!Walk(q.From, points[i], out int n, out float length)) return;
            float straight = Flat(points[i] - q.From).magnitude;
            if (length > straight * MaxDetour + 4f) return;
            float score = scores[i] - LengthCost * (length - straight);
            // More in sight than this and it's no hidden way, or no better than the best one
            float maxSeen = Mathf.Min(q.Exposed ? MaxSeenExposed : MaxSeen, (score - best) / ExposedCost);
            if (maxSeen < 0f) return;
            float seen = Seen(n, CoverFinder.EyeOf(q.Threat), q.Size, maxSeen);
            if (seen > maxSeen) return;
            score -= ExposedCost * seen;
            if (score <= best) return;
            best = score;
            current.Spot = points[i];
        }

        private static Search SearchOf(object owner)
        {
            for (int i = 0; i < queue.Count; i++)
                if (queue[i].Query.Owner == owner) return queue[i];
            return null;
        }

        private static void DropForgotten()
        {
            for (int i = queue.Count - 1; i >= 0; i--)
            {
                var s = queue[i];
                if (Time.frameCount - s.AskedAt <= 1) continue;
                if (s.Result == HiddenWay.Found) reserved.Remove(s.Query.Owner);
                Remove(s);
            }
        }

        private static void Remove(Search s)
        {
            queue.Remove(s);
            s.Query = default;
            spare.Push(s);
            if (s == current) StartNext();
        }

        // A short run toward the target, off to the given side so it never comes straight on
        public static bool FindDash(Vector3 from, Vector3 threat, int side, float minDistance, object owner, out Vector3 spot)
        {
            using var marker = AIProfiling.Dash.Auto();
            using var timer = PositionScorer.TimeSearch();
            spot = from;
            float length = Mathf.Min(DashLength, Flat(threat - from).magnitude - minDistance);
            Route(from, threat, dashRoute);
            Vector3 to = Flat(dashRoute.Points[Mathf.Min(1, dashRoute.Count - 1)] - from);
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

        public static void Release(object owner)
        {
            var s = SearchOf(owner);
            if (s != null) Remove(s);
            reserved.Remove(owner);
        }

        // Works out the way to the target; a straight line when it can't be walked
        private static void Route(Vector3 from, Vector3 threat, RouteLine line)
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

            line.Length = 0f;
            for (int i = 1; i < n; i++) line.Length += Vector3.Distance(corners[i - 1], corners[i]);
            line.Count = 0;
            float before = 0f;
            for (int i = 1; i < n && line.Count < RouteSteps.Length; i++)
            {
                float part = Vector3.Distance(corners[i - 1], corners[i]);
                while (part > 0.01f && line.Count < RouteSteps.Length && RouteSteps[line.Count] <= before + part)
                {
                    float at = RouteSteps[line.Count];
                    line.Points[line.Count] = Vector3.Lerp(corners[i - 1], corners[i], (at - before) / part);
                    line.Left[line.Count++] = line.Length - at;
                }
                before += part;
            }
            line.Points[line.Count] = corners[n - 1];
            line.Left[line.Count++] = 0f;
        }

        // How much less way is left from this point: straight to a point of the route, then along it
        private static float Progress(Vector3 p)
        {
            float best = float.NegativeInfinity;
            for (int i = 0; i < searchRoute.Count; i++)
            {
                float progress = searchRoute.Length - searchRoute.Left[i] - Vector3.Distance(p, searchRoute.Points[i]);
                if (progress <= best || NavMesh.Raycast(p, searchRoute.Points[i], out _, NavMesh.AllAreas)) continue;
                best = progress;
            }
            return best;
        }

        // Length of the walk, its corners left in the shared list; false when it can't get there
        private static bool Walk(Vector3 from, Vector3 to, out int n, out float length)
        {
            n = 0;
            length = 0f;
            if (path == null) path = new NavMeshPath();
            if (!NavMesh.CalculatePath(from, to, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete) return false;
            n = path.GetCornersNonAlloc(corners);
            for (int i = 1; i < n; i++) length += Vector3.Distance(corners[i - 1], corners[i]);
            return n > 1;
        }

        // How much of that walk the target can see; stops counting once it's more than max
        private static float Seen(int n, Vector3 eye, float size, float max)
        {
            float seen = 0f;
            for (int i = 1; i < n; i++)
            {
                Vector3 a = corners[i - 1], b = corners[i];
                float part = Vector3.Distance(a, b);
                int steps = Mathf.Max(1, Mathf.CeilToInt(part / SampleStep));
                for (int s = 0; s < steps; s++)
                {
                    if (CoverFinder.Hidden(Vector3.Lerp(a, b, (s + 0.5f) / steps), eye, size)) continue;
                    seen += part / steps;
                    if (seen > max) return seen;
                }
            }
            return seen;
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

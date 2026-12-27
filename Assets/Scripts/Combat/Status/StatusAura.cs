using System.Collections.Generic;
using UnityEngine;
using Combat.Effects;

namespace Combat.Status
{
    // On a status aura: scales particle emission with the stack count and can emit from body points (hit hulls or baked skin).
    public sealed class StatusAura : MonoBehaviour
    {
        // A surface point held by up to two bones; w blends from a toward b.
        [System.Serializable]
        public struct BodyPoint
        {
            public Transform a;
            public Vector3 la;
            public Transform b;
            public Vector3 lb;
            public float w;

            public bool Valid => a != null;
            public Vector3 World => b == null ? a.TransformPoint(la) : Vector3.LerpUnclamped(a.TransformPoint(la), b.TransformPoint(lb), w);
        }

        private const int PointsPerBody = 96;
        private static readonly List<(MeshCollider col, float area)> hulls = new List<(MeshCollider, float)>(16);

        private ParticleSystem[] systems;
        private float[] baseRates;
        private float[] lifetimes;
        // Each system's rate for the stacks and the particle settings, before fading
        private float[] rates;
        private float amount = 1f;
        private float[] carry;
        private AuraShareCurve[] curves;
        private StatusReceiver receiver;
        private StatusSO status;
        private BodyPoint[] points;
        private float share = 1f;
        private float fade = 1f;
        private int shown = -1;

        public StatusReceiver Receiver => receiver;
        public StatusSO Status => status;
        public BodyPoint[] Points => points;
        // Fade-out strength this frame, 1 outside the fade window.
        public float Fade => fade;

        // Share of the particles both settings leave
        private static float Amount => ParticleAmount.Share * DetailShare;

        // Less than 1 below High in the Enemy status effects setting.
        public static float DetailShare
        {
            get
            {
                switch (GameSettings.EnemyStatusEffects.Value)
                {
                    case GameSettings.StatusEffectDetail.Low: return 0.4f;
                    case GameSettings.StatusEffectDetail.Medium: return 0.7f;
                    default: return 1f;
                }
            }
        }

        public void Bind(StatusReceiver r, StatusSO s, BodyPoint[] body)
        {
            Capture();
            receiver = r;
            status = s;
            points = body != null && body.Length > 0 ? body : null;
            shown = -1;
            share = 1f;
            fade = 1f;
            amount = Amount;

            for (int i = 0; i < systems.Length; i++)
            {
                var em = systems[i].emission;
                em.enabled = points == null || Own(i);
                carry[i] = 0f;
            }

            enabled = s.auraScalesWithStacks || points != null || s.fadeOutTime > 0f;
            if (!s.auraScalesWithStacks) SetRates(1f);
            else Refresh();
        }

        private void Update()
        {
            using var marker = Combat.AI.AIProfiling.StatusVfx.Auto();
            if (amount != Amount) { amount = Amount; SetRates(share); }
            if (status.auraScalesWithStacks) Refresh();
            if (status.fadeOutTime > 0f && receiver != null)
            {
                float f = receiver.Fade(status);
                if (f != fade) { fade = f; Apply(); }
            }
            if (points != null) EmitOnBody();
        }

        private void Refresh()
        {
            int n = receiver != null ? receiver.Stacks(status) : 0;
            if (n == shown) return;
            shown = n;
            SetRates(status.ShareAt(n));
        }

        private void SetRates(float f)
        {
            share = f;
            for (int i = 0; i < systems.Length; i++)
            {
                float full = baseRates[i] * Share(i);
                // Thinned from what these stacks show, so a few stacks don't thin away to nothing
                rates[i] = full * ParticleAmount.OfRate(full, lifetimes[i], amount);
            }
            Apply();
        }

        private void Apply()
        {
            for (int i = 0; i < systems.Length; i++)
            {
                if (points != null && !Own(i)) continue;
                var em = systems[i].emission;
                em.rateOverTimeMultiplier = rates[i] * fade;
            }
        }

        // Emits at random hull points, at the prefab's rate times the stack share.
        private void EmitOnBody()
        {
            float dt = Time.deltaTime;
            for (int i = 0; i < systems.Length; i++)
            {
                if (Own(i)) continue;
                carry[i] += rates[i] * fade * dt;
                if (carry[i] < 1f) continue;

                var ps = systems[i];
                var speed = ps.main.startSpeed;
                while (carry[i] >= 1f)
                {
                    carry[i] -= 1f;
                    var p = points[Random.Range(0, points.Length)];
                    if (!p.Valid) continue;
                    var e = new ParticleSystem.EmitParams
                    {
                        position = p.World,
                        velocity = Random.onUnitSphere * Random.Range(speed.constantMin, speed.constantMax),
                        applyShapeToPosition = false
                    };
                    ps.Emit(e, 1);
                }
            }
        }

        // Stack share for one system, through its curve if it has one.
        private bool Own(int i) => curves[i] != null && curves[i].OwnShape;

        private float Share(int i) => curves[i] != null ? curves[i].Evaluate(share) : share;

        // Prefab rates, read once before anything changes them.
        private void Capture()
        {
            if (systems != null) return;
            systems = GetComponentsInChildren<ParticleSystem>(true);
            baseRates = new float[systems.Length];
            lifetimes = new float[systems.Length];
            rates = new float[systems.Length];
            carry = new float[systems.Length];
            var instance = GetComponent<VfxInstance>();
            curves = new AuraShareCurve[systems.Length];
            for (int i = 0; i < systems.Length; i++)
            {
                baseRates[i] = instance != null ? instance.FullRate(systems[i]) : systems[i].emission.rateOverTimeMultiplier;
                lifetimes[i] = ParticleAmount.Lifetime(systems[i]);
                curves[i] = systems[i].GetComponent<AuraShareCurve>();
            }
        }

        // Area-weighted surface points on every readable convex hull under root. Empty if there are none.
        public static BodyPoint[] Sample(Transform root)
        {
            hulls.Clear();
            float total = 0f;
            foreach (var c in root.GetComponentsInChildren<MeshCollider>(true))
            {
                if (!c.convex || c.sharedMesh == null || !c.sharedMesh.isReadable) continue;
                float a = Area(c.sharedMesh, c.transform.lossyScale);
                if (a <= 0f) continue;
                hulls.Add((c, a));
                total += a;
            }
            if (hulls.Count == 0) return System.Array.Empty<BodyPoint>();

            var result = new List<BodyPoint>(PointsPerBody);
            foreach (var (col, area) in hulls)
            {
                int n = Mathf.Max(1, Mathf.RoundToInt(PointsPerBody * area / total));
                var mesh = col.sharedMesh;
                var verts = mesh.vertices;
                var tris = mesh.triangles;
                int triCount = tris.Length / 3;
                for (int k = 0; k < n; k++)
                {
                    int t = Random.Range(0, triCount) * 3;
                    result.Add(new BodyPoint { a = col.transform, la = PointOnTriangle(verts[tris[t]], verts[tris[t + 1]], verts[tris[t + 2]]) });
                }
            }
            hulls.Clear();
            return result.ToArray();
        }

        public static float Area(Mesh mesh, Vector3 scale)
        {
            var v = mesh.vertices;
            var t = mesh.triangles;
            float a = 0f;
            for (int i = 0; i < t.Length; i += 3)
            {
                var p0 = Vector3.Scale(v[t[i]], scale);
                var p1 = Vector3.Scale(v[t[i + 1]], scale);
                var p2 = Vector3.Scale(v[t[i + 2]], scale);
                a += Vector3.Cross(p1 - p0, p2 - p0).magnitude * 0.5f;
            }
            return a;
        }

        public static Vector3 PointOnTriangle(Vector3 a, Vector3 b, Vector3 c)
        {
            float u = Random.value, w = Random.value;
            if (u + w > 1f) { u = 1f - u; w = 1f - w; }
            return a + (b - a) * u + (c - a) * w;
        }
    }
}

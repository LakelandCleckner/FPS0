using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;
using Combat.Effects;

namespace Combat.AI.EditorTools
{
    // Counts the live particles per effect twice a second while the Profiler records in play mode, for the spike dump.
    [InitializeOnLoad]
    public static class ParticleSampler
    {
        private const double SampleSeconds = 0.5;
        private const int MaxSamples = 240;
        private const int QuadVerts = 4;
        private const int TopEffects = 20;

        // One effect prefab's live totals
        private class Effect
        {
            public string Name, HeaviestPart;
            public int Copies, OnScreen, Particles, Trails, HeaviestVerts;
            public long Verts, ScreenVerts;
        }

        private class Sample
        {
            public int Frame, Systems, Particles;
            public long Verts, ScreenVerts;
            public readonly List<Effect> Effects = new List<Effect>();
        }

        private static readonly List<Sample> samples = new List<Sample>();
        private static readonly Dictionary<Mesh, int> meshVerts = new Dictionary<Mesh, int>();
        private static readonly Mesh[] meshes = new Mesh[4];
        private static double nextSample;

        static ParticleSampler()
        {
            EditorApplication.update += Tick;
            EditorApplication.playModeStateChanged += change =>
            {
                if (change != PlayModeStateChange.EnteredPlayMode) return;
                samples.Clear();
                meshVerts.Clear();
                nextSample = 0;
            };
        }

        private static void Tick()
        {
            if (!EditorApplication.isPlaying || EditorApplication.isPaused || !ProfilerDriver.enabled) return;
            if (EditorApplication.timeSinceStartup < nextSample) return;
            nextSample = EditorApplication.timeSinceStartup + SampleSeconds;
            if (samples.Count >= MaxSamples) samples.RemoveAt(0);
            samples.Add(Take());
        }

        private static Sample Take()
        {
            var sample = new Sample { Frame = ProfilerDriver.lastFrameIndex };
            var byName = new Dictionary<string, Effect>();
            var copies = new Dictionary<GameObject, bool>();
            foreach (var r in Object.FindObjectsByType<ParticleSystemRenderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled || !r.TryGetComponent<ParticleSystem>(out var ps)) continue;
                int count = ps.particleCount;
                if (count == 0) continue;
                bool trails = ps.trails.enabled;
                int verts = count * VertsPerParticle(r);
                bool onScreen = r.isVisible;

                var root = Root(ps);
                string name = root.name.Replace("(Clone)", "").Trim();
                if (!byName.TryGetValue(name, out var e))
                {
                    byName[name] = e = new Effect { Name = name, HeaviestPart = "" };
                    sample.Effects.Add(e);
                }
                if (!copies.TryGetValue(root, out bool seen)) e.Copies++;
                if (onScreen && !seen) e.OnScreen++;
                copies[root] = seen || onScreen;

                e.Particles += count;
                if (trails) e.Trails += count;
                e.Verts += verts;
                if (onScreen) e.ScreenVerts += verts;
                if (verts > e.HeaviestVerts) { e.HeaviestVerts = verts; e.HeaviestPart = r.name; }

                sample.Systems++;
                sample.Particles += count;
                sample.Verts += verts;
                if (onScreen) sample.ScreenVerts += verts;
            }
            return sample;
        }

        // The pooled effect the system belongs to, else its topmost particle system
        private static GameObject Root(ParticleSystem ps)
        {
            var inst = ps.GetComponentInParent<VfxInstance>();
            if (inst != null) return inst.gameObject;
            var top = ps.transform;
            for (var t = top.parent; t != null; t = t.parent)
                if (t.TryGetComponent<ParticleSystem>(out _)) top = t;
            return top.gameObject;
        }

        // Vertices per particle without trails; mesh particles use the average of their meshes
        private static int VertsPerParticle(ParticleSystemRenderer r)
        {
            if (r.renderMode == ParticleSystemRenderMode.None) return 0;
            if (r.renderMode != ParticleSystemRenderMode.Mesh) return QuadVerts;
            int n = r.GetMeshes(meshes), sum = 0, used = 0;
            for (int i = 0; i < n; i++)
            {
                var m = meshes[i];
                if (m == null) continue;
                if (!meshVerts.TryGetValue(m, out int v)) meshVerts[m] = v = m.vertexCount;
                sum += v;
                used++;
            }
            return used > 0 ? sum / used : 0;
        }

        // Every sample in the frame range, then the effects of the heaviest, lightest and last one
        public static void Write(StringBuilder sb, int first, int last, IReadOnlyDictionary<int, double> geometryMs)
        {
            var inRange = samples.FindAll(s => s.Frame >= first && s.Frame <= last);
            sb.AppendLine("Live particles, sampled twice a second (vertices are estimates, trails not included)");
            if (inRange.Count == 0)
            {
                sb.AppendLine("  No samples in these frames.");
                sb.AppendLine();
                return;
            }

            sb.AppendLine($"  {"Frame",8} {"Geom ms",8} {"Systems",8} {"Particles",10} {"Vertices",10} {"On screen",10}");
            Sample heavy = inRange[0], light = inRange[0], latest = inRange[inRange.Count - 1];
            foreach (var s in inRange)
            {
                string ms = geometryMs.TryGetValue(s.Frame, out double g) ? g.ToString("0.00") : "-";
                sb.AppendLine($"  {s.Frame,8} {ms,8} {s.Systems,8} {s.Particles,10} {s.Verts,10} {s.ScreenVerts,10}");
                if (s.ScreenVerts > heavy.ScreenVerts) heavy = s;
                if (s.ScreenVerts < light.ScreenVerts) light = s;
            }
            sb.AppendLine();
            WriteEffects(sb, heavy, "most on screen");
            if (light != heavy) WriteEffects(sb, light, "least on screen");
            if (latest != heavy && latest != light) WriteEffects(sb, latest, "last sample");
        }

        private static void WriteEffects(StringBuilder sb, Sample s, string label)
        {
            s.Effects.Sort((a, b) => b.ScreenVerts != a.ScreenVerts ? b.ScreenVerts.CompareTo(a.ScreenVerts) : b.Verts.CompareTo(a.Verts));
            sb.AppendLine($"Live effects at frame {s.Frame} [{label}]");
            sb.AppendLine($"  {"On screen",10} {"Vertices",10} {"Copies",7} {"Seen",6} {"Particles",10} {"Trails",7}  Effect (heaviest part)");
            for (int i = 0; i < s.Effects.Count && i < TopEffects; i++)
            {
                var e = s.Effects[i];
                sb.AppendLine($"  {e.ScreenVerts,10} {e.Verts,10} {e.Copies,7} {e.OnScreen,6} {e.Particles,10} {e.Trails,7}  {e.Name} ({e.HeaviestPart})");
            }
            sb.AppendLine();
        }
    }
}

#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using UnityEditor;
using UnityEngine;

namespace Combat.Loading
{
    // Editor only: compiles the game's methods behind the loading screen, so the first fight doesn't wait on Mono.
    public static class CodeWarmup
    {
        private const string PrefKey = "FPS0.CompileCode";
        // Bar share until the methods are counted
        private const int RoughCount = 16000;
        // Calls followed out of the game's own methods, and the most methods that can add
        private const int MaxDepth = 6;
        private const int MaxFollowed = 8000;

        private static readonly string[] AssemblyNames =
        {
            "Assembly-CSharp",
            "CrashKonijn.Agent.Core", "CrashKonijn.Agent.Runtime",
            "CrashKonijn.Goap.Core", "CrashKonijn.Goap.Resolver", "CrashKonijn.Goap.Runtime",
            "Unity.TextMeshPro", "UnityEngine.UI"
        };

        private static readonly OpCode[] oneByteOps = new OpCode[256];
        private static readonly OpCode[] twoByteOps = new OpCode[256];

        // Compiled code lasts until the next script reload, and so does this
        private static bool done;

        public static bool Enabled
        {
            get => EditorPrefs.GetBool(PrefKey, true);
            set => EditorPrefs.SetBool(PrefKey, value);
        }

        public static bool Wanted => Enabled && !done;

        public static WarmupPlan.Step Step()
        {
            List<MethodBase> methods = null;
            CallFollower calls = null;
            WarmupPlan.Step step = null;
            int own = 0, failed = 0;
            return new WarmupPlan.Step
            {
                Label = "Compiling code",
                Cost = 0.4f,
                Total = RoughCount,
                Prepare = s =>
                {
                    methods = Collect();
                    own = methods.Count;
                    calls = new CallFollower(methods);
                    s.Total = methods.Count;
                    step = s;
                },
                Make = i =>
                {
                    // Asking for the address makes Mono compile the method
                    try { methods[i].MethodHandle.GetFunctionPointer(); }
                    catch (Exception) { failed++; }

                    // Adds what it calls to the end of the list
                    calls.Follow(i);
                    step.Total = methods.Count;

                    if (i < methods.Count - 1) return;
                    done = true;
                    step = null;
                    Debug.Log($"[Warmup] Compiled {methods.Count - failed} methods: {own} in the game's assemblies, {methods.Count - own} generic or .NET ones they call{(calls.Full ? " (limit reached)" : "")}. {failed} didn't compile ahead.");
                }
            };
        }

        private static List<MethodBase> Collect()
        {
            const BindingFlags Own = BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
            var list = new List<MethodBase>(RoughCount);
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (Array.IndexOf(AssemblyNames, assembly.GetName().Name) < 0) continue;
                foreach (var type in TypesOf(assembly))
                {
                    if (type == null || type.ContainsGenericParameters) continue;
                    foreach (var m in type.GetMethods(Own)) if (CanCompile(m)) list.Add(m);
                    foreach (var c in type.GetConstructors(Own)) if (!c.IsStatic && CanCompile(c)) list.Add(c);
                }
            }
            return list;
        }

        // Types that fail to load come back null
        private static Type[] TypesOf(Assembly assembly)
        {
            try { return assembly.GetTypes(); }
            catch (ReflectionTypeLoadException e) { return e.Types; }
        }

        // Open generics have no single version to compile; abstract, native and delegate methods have no body
        private static bool CanCompile(MethodBase m)
        {
            if (m.IsAbstract || m.ContainsGenericParameters) return false;
            if ((m.Attributes & MethodAttributes.PinvokeImpl) != 0) return false;
            return (m.GetMethodImplementationFlags() & (MethodImplAttributes.CodeTypeMask | MethodImplAttributes.InternalCall)) == 0;
        }

        // Reads compiled methods for the calls they make, and lists the generic versions and .NET methods Collect can't see.
        // Calls through interfaces, overrides and reflection aren't followed.
        private sealed class CallFollower
        {
            private readonly List<MethodBase> methods;
            private readonly List<int> depths;
            private readonly int limit;
            private readonly HashSet<IntPtr> seen = new HashSet<IntPtr>();
            private readonly HashSet<(Module, int)> seenTokens = new HashSet<(Module, int)>();

            public bool Full => methods.Count >= limit;

            public CallFollower(List<MethodBase> methods)
            {
                this.methods = methods;
                limit = methods.Count + MaxFollowed;
                depths = new List<int>(limit);
                foreach (var m in methods) { seen.Add(m.MethodHandle.Value); depths.Add(0); }
                if (oneByteOps[OpCodes.Ret.Value].Size == 0) LoadOps();
            }

            public void Follow(int index)
            {
                int depth = depths[index] + 1;
                if (depth > MaxDepth || Full) return;
                var m = methods[index];
                try
                {
                    var il = m.GetMethodBody()?.GetILAsByteArray();
                    if (il != null) Read(m, il, depth);
                }
                catch (Exception) { }   // unreadable body: its calls compile on first use
            }

            private void Read(MethodBase m, byte[] il, int depth)
            {
                var typeArgs = m.DeclaringType != null && m.DeclaringType.IsGenericType ? m.DeclaringType.GetGenericArguments() : null;
                var methodArgs = m.IsGenericMethod ? m.GetGenericArguments() : null;
                bool generic = typeArgs != null || methodArgs != null;

                int at = 0;
                while (at < il.Length)
                {
                    var op = il[at] == 0xFE ? twoByteOps[il[at + 1]] : oneByteOps[il[at]];
                    if (op.Size == 0) return;
                    at += op.Size;
                    if (op.OperandType == OperandType.InlineMethod)
                    {
                        int token = BitConverter.ToInt32(il, at);
                        // The same token means something else in each generic version
                        if (generic || seenTokens.Add((m.Module, token))) Add(Resolve(m.Module, token, typeArgs, methodArgs), depth);
                    }
                    at += op.OperandType == OperandType.InlineSwitch ? 4 + 4 * BitConverter.ToInt32(il, at) : OperandSize(op.OperandType);
                }
            }

            private static MethodBase Resolve(Module module, int token, Type[] typeArgs, Type[] methodArgs)
            {
                try { return module.ResolveMethod(token, typeArgs, methodArgs); }
                catch (Exception) { return null; }
            }

            private void Add(MethodBase m, int depth)
            {
                if (m == null || Full || !seen.Add(m.MethodHandle.Value) || !Wants(m)) return;
                if (CanCompile(m)) { methods.Add(m); depths.Add(depth); }
                AddComparer(m.DeclaringType, depth);
            }

            // Dictionaries and sorts reach these through overrides, so they are looked up instead
            private void AddComparer(Type type, int depth)
            {
                if (!type.IsGenericType) return;
                var open = type.GetGenericTypeDefinition();
                if (open != typeof(EqualityComparer<>) && open != typeof(Comparer<>)) return;

                var comparer = type.GetProperty("Default", BindingFlags.Public | BindingFlags.Static)?.GetValue(null);
                if (comparer != null) AddCompares(comparer.GetType(), depth);
                var compared = type.GetGenericArguments()[0];
                if (compared.IsValueType) AddCompares(compared, depth);
            }

            private void AddCompares(Type type, int depth)
            {
                foreach (var m in type.GetMethods(BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.Instance))
                    if (m.Name == "Equals" || m.Name == "GetHashCode" || m.Name == "Compare" || m.Name == "CompareTo") Add(m, depth);
            }

            // Generic versions from anywhere but the editor; other methods only from .NET and the engine
            private static bool Wants(MethodBase m)
            {
                var type = m.DeclaringType;
                if (type == null || type.IsArray) return false;
                string space = type.Namespace ?? "";
                // Runtime internals the compiler swaps out itself
                if (space.StartsWith("System.Runtime", StringComparison.Ordinal) || space.StartsWith("Internal", StringComparison.Ordinal)) return false;
                string assembly = type.Assembly.GetName().Name;
                if (assembly.StartsWith("UnityEditor", StringComparison.Ordinal) || assembly.EndsWith(".Editor", StringComparison.Ordinal)) return false;
                if (type.IsGenericType || m.IsGenericMethod) return true;
                return assembly == "mscorlib" || assembly.StartsWith("System", StringComparison.Ordinal) || assembly.StartsWith("UnityEngine", StringComparison.Ordinal);
            }

            private static void LoadOps()
            {
                foreach (var f in typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static))
                {
                    if (!(f.GetValue(null) is OpCode op)) continue;
                    (op.Size == 1 ? oneByteOps : twoByteOps)[op.Value & 0xFF] = op;
                }
            }

            private static int OperandSize(OperandType type)
            {
                switch (type)
                {
                    case OperandType.InlineNone: return 0;
                    case OperandType.ShortInlineBrTarget:
                    case OperandType.ShortInlineI:
                    case OperandType.ShortInlineVar: return 1;
                    case OperandType.InlineVar: return 2;
                    case OperandType.InlineI8:
                    case OperandType.InlineR: return 8;
                    default: return 4;
                }
            }
        }
    }
}
#endif

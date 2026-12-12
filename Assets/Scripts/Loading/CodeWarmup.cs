#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace Combat.Loading
{
    // Editor only: compiles the game's methods behind the loading screen, so the first fight doesn't wait on Mono.
    public static class CodeWarmup
    {
        private const string PrefKey = "FPS0.CompileCode";
        // Bar share until the methods are counted
        private const int RoughCount = 10000;

        private static readonly string[] AssemblyNames =
        {
            "Assembly-CSharp",
            "CrashKonijn.Agent.Core", "CrashKonijn.Agent.Runtime",
            "CrashKonijn.Goap.Core", "CrashKonijn.Goap.Resolver", "CrashKonijn.Goap.Runtime",
            "Unity.TextMeshPro", "UnityEngine.UI"
        };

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
            int failed = 0;
            return new WarmupPlan.Step
            {
                Label = "Compiling code",
                Cost = 0.4f,
                Total = RoughCount,
                Prepare = s =>
                {
                    methods = Collect();
                    s.Total = methods.Count;
                },
                Make = i =>
                {
                    // Asking for the address makes Mono compile the method
                    try { methods[i].MethodHandle.GetFunctionPointer(); }
                    catch (Exception) { failed++; }

                    if (i < methods.Count - 1) return;
                    done = true;
                    if (failed > 0) Debug.Log($"[Warmup] {failed} of {methods.Count} methods didn't compile ahead; they compile on first use.");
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
    }
}
#endif

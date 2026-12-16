using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

namespace Combat.Loading.EditorTools
{
    // Build step: leaves out every shader variant that turns on a keyword from the ShaderVariantStrippingList asset,
    // then writes a log of what was left out next to the built game. Runs after URP's own stripping.
    // A variant named in the warm-up variant list is still left out if it uses a listed keyword.
    public class ShaderVariantStripping : IPreprocessBuildWithReport, IPostprocessBuildWithReport, IPreprocessShaders, IPreprocessComputeShaders
    {
        public const string LogFileName = "StrippedShaderVariants.txt";

        public int callbackOrder => 1000;

        // One build's state. Shader compiling can run on other threads, so the counts are locked.
        private static readonly object Gate = new object();
        private static ShaderVariantStrippingList list;
        private static bool active;
        private static int variantsSeen;
        private static int variantsStripped;
        // "shader | pass | stage" -> keyword -> variants left out
        private static readonly SortedDictionary<string, SortedDictionary<string, int>> stripped = new SortedDictionary<string, SortedDictionary<string, int>>();
        private static readonly Dictionary<Shader, ShaderKeyword[]> shaderKeywords = new Dictionary<Shader, ShaderKeyword[]>();
        private static readonly Dictionary<ComputeShader, ShaderKeyword[]> computeKeywords = new Dictionary<ComputeShader, ShaderKeyword[]>();

        public void OnPreprocessBuild(BuildReport report)
        {
            lock (Gate)
            {
                list = FindList();
                active = list != null && list.stripListedKeywords && list.keywords.Any(k => !string.IsNullOrWhiteSpace(k));
                variantsSeen = 0;
                variantsStripped = 0;
                stripped.Clear();
                shaderKeywords.Clear();
                computeKeywords.Clear();
            }
            if (list == null)
                Debug.LogWarning("Shader variant stripping: no ShaderVariantStrippingList asset in the project, so no keywords are stripped.");
            else if (!active)
                Debug.Log("Shader variant stripping is turned off in " + AssetDatabase.GetAssetPath(list) + ".");
        }

        public void OnProcessShader(Shader shader, ShaderSnippetData snippet, IList<ShaderCompilerData> data)
        {
            if (!active) return;
            ShaderKeyword[] denied;
            lock (Gate)
            {
                if (!shaderKeywords.TryGetValue(shader, out denied))
                {
                    denied = Names().Select(n => new ShaderKeyword(shader, n)).Where(k => k.IsValid()).ToArray();
                    shaderKeywords[shader] = denied;
                }
            }
            string where = shader.name + " | " + snippet.passName + " | " + snippet.shaderType;
            Strip(data, denied, where);
        }

        public void OnProcessComputeShader(ComputeShader shader, string kernelName, IList<ShaderCompilerData> data)
        {
            if (!active) return;
            ShaderKeyword[] denied;
            lock (Gate)
            {
                if (!computeKeywords.TryGetValue(shader, out denied))
                {
                    denied = Names().Select(n => new ShaderKeyword(shader, n)).Where(k => k.IsValid()).ToArray();
                    computeKeywords[shader] = denied;
                }
            }
            Strip(data, denied, shader.name + " | kernel " + kernelName + " | compute");
        }

        public void OnPostprocessBuild(BuildReport report)
        {
            if (list == null || !active) return;
            int seen, left, passes;
            string log;
            lock (Gate)
            {
                seen = variantsSeen;
                left = variantsStripped;
                passes = stripped.Count;
                log = BuildLog(report);
            }
            string summary = $"Shader variant stripping: left out {left} of {seen} variants that reached this step ({passes} shader passes affected).";
            if (seen == 0) summary += " No shaders reached this step, so the build may have reused compiled shaders.";
            Debug.Log(summary);

            if (!list.writeStrippedLog) return;
            string folder = Path.GetDirectoryName(report.summary.outputPath);
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return;
            string path = Path.Combine(folder, LogFileName);
            File.WriteAllText(path, summary + "\n\n" + log);
            Debug.Log("Shader variant stripping log: " + path);
        }

        private static void Strip(IList<ShaderCompilerData> data, ShaderKeyword[] denied, string where)
        {
            int before = data.Count;
            if (denied.Length == 0)
            {
                lock (Gate) variantsSeen += before;
                return;
            }

            Dictionary<string, int> hits = null;
            for (int i = data.Count - 1; i >= 0; i--)
            {
                ShaderKeywordSet set = data[i].shaderKeywordSet;
                for (int k = 0; k < denied.Length; k++)
                {
                    if (!set.IsEnabled(denied[k])) continue;
                    hits ??= new Dictionary<string, int>();
                    string name = denied[k].name;
                    hits[name] = hits.TryGetValue(name, out int n) ? n + 1 : 1;
                    data.RemoveAt(i);
                    break;
                }
            }

            lock (Gate)
            {
                variantsSeen += before;
                if (hits == null) return;
                variantsStripped += before - data.Count;
                if (!stripped.TryGetValue(where, out var byKeyword))
                    stripped[where] = byKeyword = new SortedDictionary<string, int>();
                foreach (var hit in hits)
                    byKeyword[hit.Key] = byKeyword.TryGetValue(hit.Key, out int n) ? n + hit.Value : hit.Value;
            }
        }

        private static IEnumerable<string> Names() =>
            list.keywords.Where(k => !string.IsNullOrWhiteSpace(k)).Select(k => k.Trim()).Distinct();

        private static string BuildLog(BuildReport report)
        {
            var text = new StringBuilder();
            text.AppendLine("Build: " + report.summary.outputPath);
            text.AppendLine("Target: " + report.summary.platform);
            text.AppendLine("Listed keywords: " + string.Join(" ", Names()));
            text.AppendLine("List asset: " + AssetDatabase.GetAssetPath(list));
            text.AppendLine();
            text.AppendLine("Each line: shader | pass | stage, then the keyword that caused a variant to be left out and how many.");
            text.AppendLine("If something renders pink or wrong, look for its shader here and take that keyword off the list.");
            text.AppendLine();
            foreach (var entry in stripped)
                text.AppendLine(entry.Key + ": " + string.Join(", ", entry.Value.Select(h => h.Key + " x" + h.Value)));
            return text.ToString();
        }

        private static ShaderVariantStrippingList FindList()
        {
            string[] guids = AssetDatabase.FindAssets("t:" + nameof(ShaderVariantStrippingList));
            if (guids.Length == 0) return null;
            if (guids.Length > 1)
                Debug.LogWarning("Shader variant stripping: more than one ShaderVariantStrippingList asset found, using " + AssetDatabase.GUIDToAssetPath(guids[0]) + ".");
            return AssetDatabase.LoadAssetAtPath<ShaderVariantStrippingList>(AssetDatabase.GUIDToAssetPath(guids[0]));
        }
    }
}

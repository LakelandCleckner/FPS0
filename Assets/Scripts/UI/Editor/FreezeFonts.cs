using System.Text;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace Combat.UI.EditorTools
{
    // Bakes Extended ASCII into every dynamic TextMeshPro font and makes it static, so play sessions stop rewriting font assets.
    public static class FreezeFonts
    {
        // Whole TMP folder, so the default fallback in Resources is frozen too
        private const string FontDir = "Assets/TextMesh Pro";
        private const string Tag = "[FreezeFonts] ";

        [MenuItem("FPS0/UI/Freeze UI Fonts", priority = 710)]
        public static void Run()
        {
            string chars = Charset();
            int frozen = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:TMP_FontAsset", new[] { FontDir }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
                if (font == null) continue;
                bool wasStatic = font.atlasPopulationMode == AtlasPopulationMode.Static;
                // Static fonts that already hold every character are done
                if (wasStatic && font.HasCharacters(chars)) continue;
                // Adding only works while dynamic, so a static font missing characters is opened briefly
                if (!OpenDynamic(font)) { Debug.LogWarning(Tag + "No source font on " + path + "; skipped."); continue; }
                font.TryAddCharacters(chars, out string missing);
                font.atlasPopulationMode = AtlasPopulationMode.Static;
                EditorUtility.SetDirty(font);
                if (font.atlasTextures != null)
                    foreach (var tex in font.atlasTextures) if (tex != null) EditorUtility.SetDirty(tex);
                if (font.material != null) EditorUtility.SetDirty(font.material);
                frozen++;

                int miss = string.IsNullOrEmpty(missing) ? 0 : missing.Length;
                Debug.Log(Tag + (wasStatic ? "Topped up: " : "Static: ") + path + (miss > 0 ? " (" + miss + " characters not in the font or atlas full)" : ""));
            }
            AssetDatabase.SaveAssets();
            Debug.Log(Tag + (frozen > 0 ? "Done, " + frozen + " fonts updated." : "Every font is static and complete."));
        }

        // Static fonts drop their source font reference; restore it from the stored GUID, then switch to dynamic
        private static bool OpenDynamic(TMP_FontAsset font)
        {
            var src = font.sourceFontFile;
            if (src == null)
            {
                string fontGuid = font.creationSettings.sourceFontFileGUID;
                if (!string.IsNullOrEmpty(fontGuid)) src = AssetDatabase.LoadAssetAtPath<Font>(AssetDatabase.GUIDToAssetPath(fontGuid));
            }
            if (src == null) return false;

            var so = new SerializedObject(font);
            so.FindProperty("m_SourceFontFile").objectReferenceValue = src;
            so.FindProperty("m_AtlasPopulationMode").intValue = (int)AtlasPopulationMode.Dynamic;
            so.ApplyModifiedPropertiesWithoutUndo();
            return true;
        }

        // Printable ASCII, Latin-1, common punctuation (dashes, curly quotes, bullet, ellipsis) and the infinity sign (ammo).
        private static string Charset()
        {
            var sb = new StringBuilder();
            for (int c = 32; c <= 126; c++) sb.Append((char)c);
            for (int c = 160; c <= 255; c++) sb.Append((char)c);
            sb.Append("\u2013\u2014\u2018\u2019\u201C\u201D\u2022\u2026\u221E");
            return sb.ToString();
        }
    }
}

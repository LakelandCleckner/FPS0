using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Combat.Stats.EditorTools;

namespace Combat.UI.EditorTools
{
    // Makes the main menu scene, puts it first in the build, and takes the picture behind the menu. Safe to run again.
    public static class MainMenuSetup
    {
        private const string ScenePath = "Assets/Scenes/MainMenu.unity";
        private const string OldFirstScene = "Assets/Scenes/SampleScene.unity";
        // Kit art, so it is committed in the art repository
        private const string PictureFolder = "Assets/Imports/Kits/FPS0/UI";
        private const string PicturePath = PictureFolder + "/MainMenuPicture.png";
        private const int PictureWidth = 3840;
        private const int PictureHeight = 2160;
        private const int UILayer = 5;

        [MenuItem("FPS0/UI/Setup Main Menu", priority = 704)]
        private static void Setup()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var log = new List<string>();
            UpdateScene(log);
            PutFirstInBuild(log);
            if (log.Count == 0) log.Add("Nothing to do.");
            Debug.Log("[MainMenuSetup] Done.\n" + string.Join("\n", log));
        }

        // The Scene view as it is framed now, without screen effects: the menu's camera adds those.
        [MenuItem("FPS0/UI/Take Main Menu Picture", priority = 705)]
        private static void TakePicture()
        {
            var view = SceneView.lastActiveSceneView;
            if (view == null) { Debug.LogWarning("[MainMenuSetup] Open a Scene view and frame the picture in it first."); return; }
            if (!AssetDatabase.IsValidFolder("Assets/Imports/Kits/FPS0")) { Debug.LogWarning("[MainMenuSetup] The art repository isn't at Assets/Imports/Kits."); return; }
            if (File.Exists(PicturePath) && !EditorUtility.DisplayDialog("Main menu picture", "Replace the picture there is now?", "Replace", "Cancel")) return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            BootstrapScenes.EnsureFolder(PictureFolder);
            File.WriteAllBytes(PicturePath, Draw(view.camera));
            AssetDatabase.ImportAsset(PicturePath);
            var importer = (TextureImporter)AssetImporter.GetAtPath(PicturePath);
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.mipmapEnabled = false;
            importer.maxTextureSize = 4096;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();

            var log = new List<string> { "Saved " + PicturePath + "." };
            UpdateScene(log);
            Debug.Log("[MainMenuSetup] Picture taken.\n" + string.Join("\n", log));
        }

        private static byte[] Draw(Camera from)
        {
            var go = new GameObject("Main Menu Picture Camera") { hideFlags = HideFlags.HideAndDontSave };
            var target = new RenderTexture(PictureWidth, PictureHeight, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 8 };
            var picture = new Texture2D(PictureWidth, PictureHeight, TextureFormat.RGB24, false);
            var active = RenderTexture.active;
            try
            {
                var camera = go.AddComponent<Camera>();
                camera.transform.SetPositionAndRotation(from.transform.position, from.transform.rotation);
                camera.fieldOfView = from.fieldOfView;
                camera.nearClipPlane = 0.1f;
                camera.farClipPlane = 2000f;
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                picture.ReadPixels(new Rect(0f, 0f, PictureWidth, PictureHeight), 0, 0);
                picture.Apply();
                return picture.EncodeToPNG();
            }
            finally
            {
                RenderTexture.active = active;
                Object.DestroyImmediate(go);
                Object.DestroyImmediate(target);
                Object.DestroyImmediate(picture);
            }
        }

        // ------------------------------------------------------------------ scene

        // Makes what is missing in the scene, and leaves the rest as it is.
        private static void UpdateScene(List<string> log)
        {
            var scene = SceneManager.GetSceneByPath(ScenePath);
            bool wasOpen = scene.isLoaded;
            bool made = !wasOpen && AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null;
            // Unity can't open a second scene next to one that was never saved
            bool alone = string.IsNullOrEmpty(SceneManager.GetActiveScene().path);
            if (made) scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, alone ? NewSceneMode.Single : NewSceneMode.Additive);
            else if (!wasOpen) scene = EditorSceneManager.OpenScene(ScenePath, alone ? OpenSceneMode.Single : OpenSceneMode.Additive);

            bool changed = Fill(scene, log) || made;
            if (made) log.Insert(0, "Created " + ScenePath + ".");
            if (changed) EditorSceneManager.SaveScene(scene, ScenePath);
            if (!wasOpen && !alone) EditorSceneManager.CloseScene(scene, true);
        }

        private static bool Fill(Scene scene, List<string> log)
        {
            int before = log.Count;

            var camera = First<Camera>(scene);
            if (camera == null)
            {
                camera = Make(scene, "Camera", log).AddComponent<Camera>();
                camera.tag = "MainCamera";
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.black;
                camera.cullingMask = 1 << UILayer;
                camera.gameObject.AddComponent<AudioListener>();
                // So the picture gets the brightness, contrast and color settings
                camera.gameObject.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing = true;
            }

            var picture = First<RawImage>(scene);
            if (picture == null)
            {
                var canvas = Make(scene, "Picture", log).AddComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = camera;
                canvas.planeDistance = 10f;
                picture = UIKit.Stretch(UIKit.Node(canvas.transform, "Image")).gameObject.AddComponent<RawImage>();
                picture.raycastTarget = false;
            }

            if (First<EventSystem>(scene) == null)
            {
                var events = Make(scene, "EventSystem", log);
                events.AddComponent<EventSystem>();
                events.AddComponent<InputSystemUIInputModule>();
            }
            if (First<PlayerInputRouter>(scene) == null) Make(scene, "Input", log).AddComponent<PlayerInputRouter>();

            var menu = First<MainMenu>(scene);
            if (menu == null) menu = Make(scene, "MainMenu", log).AddComponent<MainMenu>();
            var so = new SerializedObject(menu);
            if (so.FindProperty("style").objectReferenceValue == null) so.FindProperty("style").objectReferenceValue = Style();
            so.FindProperty("picture").objectReferenceValue = picture;
            if (so.ApplyModifiedPropertiesWithoutUndo()) log.Add("Connected the menu's style and picture.");

            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(PicturePath);
            if (texture != null && picture.texture != texture)
            {
                picture.texture = texture;
                EditorUtility.SetDirty(picture);
                log.Add("The menu shows " + PicturePath + ".");
            }
            return log.Count > before;
        }

        private static GameObject Make(Scene scene, string name, List<string> log)
        {
            var go = new GameObject(name) { layer = UILayer };
            SceneManager.MoveGameObjectToScene(go, scene);
            log.Add("Made " + name + ".");
            return go;
        }

        private static T First<T>(Scene scene) where T : Component
        {
            var all = BootstrapScenes.InScene<T>(scene);
            return all.Count > 0 ? all[0] : null;
        }

        private static UIStyleSO Style()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:" + nameof(UIStyleSO)))
                return AssetDatabase.LoadAssetAtPath<UIStyleSO>(AssetDatabase.GUIDToAssetPath(guid));
            Debug.LogWarning("[MainMenuSetup] No UI style in the project; set one on the MainMenu object.");
            return null;
        }

        // A build opens its first scene.
        private static void PutFirstInBuild(List<string> log)
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            if (scenes.Count > 0 && scenes[0].path == ScenePath && scenes[0].enabled) return;
            scenes.RemoveAll(s => s.path == ScenePath || s.path == OldFirstScene);
            scenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
            log.Add("A build now opens the main menu first, in place of SampleScene.");
        }
    }
}

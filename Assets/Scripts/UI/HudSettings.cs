using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Combat.UI
{
    // Puts the player's size, distance from the edges and opacity on the HUD of every scene.
    public static class HudSettings
    {
        // Same as the inventory, so the tier list covers the HUD
        private const int MenuOrder = 50;
        // Percent; the tier list fills the screen's width past this
        private const float LargestTierList = 115f;

        private static CanvasScaler scaler;
        private static Vector2 normalResolution;
        private static RectTransform display;
        private static CanvasGroup group;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Begin()
        {
            GameSettings.DisplaySize.Changed += Show;
            GameSettings.DisplayInset.Changed += Show;
            GameSettings.DisplayOpacity.Changed += Show;
            SceneManager.sceneLoaded += (_, _) => FindHud();
        }

        // Every HUD has the player's health bar.
        private static void FindHud()
        {
            foreach (var health in Object.FindObjectsByType<HealthBar>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var canvas = health.GetComponentInParent<Canvas>(true);
                if (canvas == null || !canvas.rootCanvas.TryGetComponent(out CanvasScaler found) || found == scaler) continue;
                scaler = found;
                normalResolution = found.referenceResolution;
                Wrap();
                Show();
            }
        }

        // Everything on the canvas goes under one node that can move in and fade.
        private static void Wrap()
        {
            var children = new List<Transform>();
            foreach (Transform child in scaler.transform) children.Add(child);
            display = UIKit.Stretch(UIKit.Node(scaler.transform, "Display"));
            group = display.gameObject.AddComponent<CanvasGroup>();
            foreach (var child in children)
                child.SetParent(child.GetComponent<TierPicker>() != null ? MenuCanvas() : display, false);
        }

        // The tier list is a menu that sits on the HUD's canvas, so it gets its own, which follows the menu size.
        private static Transform MenuCanvas()
        {
            var go = new GameObject("Menu Canvas");
            go.layer = scaler.gameObject.layer;
            SceneManager.MoveGameObjectToScene(go, scaler.gameObject.scene);
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = MenuOrder;
            var own = go.AddComponent<CanvasScaler>();
            own.uiScaleMode = scaler.uiScaleMode;
            own.referenceResolution = normalResolution;
            own.screenMatchMode = scaler.screenMatchMode;
            own.matchWidthOrHeight = scaler.matchWidthOrHeight;
            go.AddComponent<GraphicRaycaster>();
            MenuScale.Follow(own, LargestTierList);
            return go.transform;
        }

        private static void Show()
        {
            if (scaler == null) return;
            // Through the scaler, not a transform scale, so thin lines stay on whole pixels
            scaler.referenceResolution = normalResolution * (100f / GameSettings.DisplaySize.Value);
            float side = GameSettings.DisplayInset.Value / 100f;
            display.anchorMin = new Vector2(side, 0f);
            display.anchorMax = new Vector2(1f - side, 1f);
            group.alpha = GameSettings.DisplayOpacity.Value / 100f;
        }
    }
}

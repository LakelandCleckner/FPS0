using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Combat.Runs;

namespace Combat.UI
{
    // The pause menu: stops the game, sums up the run, and leads to settings, giving up and quitting. Made once and kept across scene loads.
    public class PauseMenu : MonoBehaviour
    {
        private const string PrefabPath = "Menus/PauseMenu";
        // Above every game panel, under the loading screen
        private const int SortingOrder = 1000;
        private const float Side = 120f;
        private const float Top = 200f;
        private const float ColumnWidth = 560f;

        [SerializeField] private UIStyleSO style;

        public static PauseMenu Active { get; private set; }
        public bool IsOpen { get; private set; }

        private readonly object owner = new object();
        private readonly List<UITile> buttons = new List<UITile>();
        private PlayerInputRouter input;
        private RectTransform root;
        private CanvasGroup page;
        private Image shade;
        private RectTransform hints;
        private readonly MenuDialog dialog = new MenuDialog();
        private readonly SettingsScreen settings = new SettingsScreen();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Create()
        {
            var prefab = Resources.Load<PauseMenu>(PrefabPath);
            if (prefab == null) { Debug.LogWarning($"[PauseMenu] No prefab at Resources/{PrefabPath}; there is no pause menu."); return; }
            var menu = Instantiate(prefab);
            menu.name = prefab.name;
            DontDestroyOnLoad(menu.gameObject);
        }

        private void Awake()
        {
            Active = this;
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = SortingOrder;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            MenuScale.Follow(scaler);
            gameObject.AddComponent<GraphicRaycaster>();
            ActiveDevice.Changed += FillHints;
            ActiveDevice.ControllerLost += PauseGame;
#if !UNITY_EDITOR
            GameSettings.RunInBackground.Changed += ApplyBackground;
            ApplyBackground();
#endif
        }

        private void OnDisable() => Close();

        private void OnDestroy()
        {
            if (Active == this) Active = null;
            ActiveDevice.Changed -= FillHints;
            ActiveDevice.ControllerLost -= PauseGame;
#if !UNITY_EDITOR
            GameSettings.RunInBackground.Changed -= ApplyBackground;
#endif
        }

        // Builds only: in the editor every click on another window would pause, and the background setting belongs to the project
#if !UNITY_EDITOR
        private static void ApplyBackground() => Application.runInBackground = GameSettings.RunInBackground.Value;

        private void OnApplicationFocus(bool focused)
        {
            if (!focused && GameSettings.PauseWhenUnfocused.Value) PauseGame();
        }
#endif

        // Not over another menu, which stops the player already.
        private void PauseGame()
        {
            if (input != null && !input.InUI && !SceneLoader.Busy) Open();
        }

        private void Update()
        {
            // Each scene has its own player
            if (input == null)
            {
                if (IsOpen) Close();
                input = PlayerInputRouter.Local;
            }
            if (input == null) return;

            if (!IsOpen)
            {
                if (!SceneLoader.Busy && input.Menu.Pause.WasPressedThisFrame()) Open();
                return;
            }

            // A failed run went back to the Hub behind the menu
            if (SceneLoader.Busy) { Close(); return; }
            if (settings.IsOpen) { settings.Tick(); return; }
            if (input.UI.Cancel.WasPressedThisFrame() || input.Menu.Pause.WasPressedThisFrame())
            {
                if (dialog.IsOpen) dialog.Close();
                else Close();
                return;
            }
            MenuParts.KeepFocus(input, dialog.IsOpen ? dialog.First : buttons[0]);
        }

        // ------------------------------------------------------------------ open and close

        public void Open()
        {
            if (IsOpen || style == null || input == null) return;
            IsOpen = true;
            GamePause.Push(owner);
            input.PushUI(owner);
            // Stays on here, so the pause key also closes this menu
            input.Menu.Pause.Enable();
            Build();
            MenuParts.Focus(buttons[0]);
        }

        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            settings.Close();
            dialog.Close();
            MenuParts.ClearFocus();
            buttons.Clear();
            if (root != null)
            {
                root.gameObject.SetActive(false);
                UIKit.Destroy(root.gameObject);
            }
            root = null;
            if (input != null) input.PopUI(owner);
            GamePause.Pop(owner);
        }

        // ------------------------------------------------------------------ actions

        private void OpenSettings(UITile from)
        {
            page.gameObject.SetActive(false);
            // The settings screen has its own, which clears for settings that change the picture
            shade.enabled = false;
            settings.Open(root, style, input, () =>
            {
                page.gameObject.SetActive(true);
                ColorShade();
                shade.enabled = true;
                MenuParts.Focus(from);
            });
        }

        private void AskGiveUp(UITile from)
        {
            var run = RunManager.Active;
            if (run == null || !run.InRun) return;
            Action giveUp = () => { Close(); run.GiveUp(); };
            if (!GameSettings.AskBeforeGivingUp.Value) { giveUp(); return; }
            dialog.Show(root, page, style, "Give up this run?",
                (run.Launched ? "It counts as a failed run and you go back to the Hub." : "It counts as a failed run.") + " You keep the items and Gold you picked up.",
                "Give up", style.negative, giveUp, from);
        }

        private void AskQuit(UITile from)
        {
            if (!GameSettings.AskBeforeQuitting.Value) { Quit(); return; }
            var run = RunManager.Active;
            bool inRun = run != null && run.InRun;
            dialog.Show(root, page, style, "Quit the game?",
                inRun ? "This run ends and can't be continued. You keep the items and Gold you picked up." : "Your progress is saved.",
                "Quit", style.negative, Quit, from);
        }

        private static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        // ------------------------------------------------------------------ building

        private void Build()
        {
            var s = style;
            var run = RunManager.Active;
            bool inRun = run != null && (run.InRun || run.AwaitingExit);

            root = UIKit.Stretch(UIKit.Node(transform, "Pause"));
            shade = UIKit.Solid(root, "Shade", Color.white);
            shade.raycastTarget = true;
            UIKit.Stretch(shade.rectTransform);
            ColorShade();

            var body = UIKit.Stretch(UIKit.Node(root, "Page"));
            page = body.gameObject.AddComponent<CanvasGroup>();

            var column = UIKit.Node(body, "Column");
            UIKit.Anchor(column, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(Side, -1000f), new Vector2(Side + ColumnWidth, -Top));
            UIKit.VStack(column, 0f);
            UIKit.Text(column, "Eyebrow", s, "Paused", MenuParts.SmallSize, s.accent, heading: true);
            UIKit.Text(column, "Title", s, inRun ? "Tier " + run.RunTier : SceneManager.GetActiveScene().name, MenuParts.TitleSize, s.text, role: TextRole.Title);
            UIKit.Size(UIKit.Node(column, "Gap"), height: 36f);

            Button(column, "Resume", null, _ => Close());
            Button(column, "Settings", null, OpenSettings);
            if (run != null && run.InRun) Button(column, "Give up run", run.Launched ? "Back to the Hub. You keep what you picked up." : "You keep what you picked up.", AskGiveUp);
            Button(column, "Quit game", null, AskQuit);

            if (inRun) Summary(body, run);

            hints = UIKit.Node(body, "Foot");
            UIKit.Anchor(hints, Vector2.zero, new Vector2(1f, 0f), new Vector2(Side, 32f), new Vector2(-Side, 68f));
            UIKit.HStack(hints, 34f);
            FillHints();
        }

        private void FillHints()
        {
            if (!IsOpen || hints == null) return;
            MenuParts.Clear(hints);
            MenuParts.Hint(hints, style, KeyNames.Of(input.UI.Cancel, "Escape"), "Resume");
        }

        private void ColorShade()
        {
            var dark = style.backdrop;
            bool solid = GameSettings.SolidMenuBackground.Value;
            UIKit.Gradient(shade, new Color(dark.r, dark.g, dark.b, solid ? 1f : 0.95f), new Color(dark.r, dark.g, dark.b, solid ? 1f : 0.72f), horizontal: true);
        }

        private void Button(Transform parent, string label, string note, Action<UITile> onClick)
        {
            var s = style;
            // White, so the tile can colour it; the gradient fades it out to the right
            var fill = UIKit.Solid(parent, "Button_" + label, Color.white);
            UIKit.Gradient(fill, Color.white, new Color(1f, 1f, 1f, 0f), horizontal: true);
            UIKit.VStack(fill, 0f, UIKit.Pad(22f, 22f, 12f, 12f));

            var text = UIKit.Text(fill.transform, "Label", s, label, MenuParts.ButtonSize, s.textMuted, role: TextRole.Title);
            if (note != null) UIKit.Text(fill.transform, "Note", s, note, MenuParts.SmallSize, s.textMuted);

            var mark = UIKit.Solid(fill.transform, "Mark", s.accent);
            UIKit.Anchor(mark.rectTransform, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, new Vector2(3f, 0f));
            UIKit.Ignore(mark);

            var a = s.accent;
            var tile = fill.gameObject.AddComponent<UITile>();
            tile.Setup(fill, null, mark, Color.clear, new Color(a.r, a.g, a.b, 0.18f), a, a);
            tile.navigation = new Navigation { mode = Navigation.Mode.Vertical };
            tile.HoverChanged += (t, on) =>
            {
                t.SetSelected(on);
                text.color = on ? s.text : s.textMuted;
                // The pointer takes the focus along, so only one button is ever lit
                if (on) MenuParts.Focus(t);
            };
            tile.LeftClick += onClick;
            buttons.Add(tile);
        }

        private void Summary(Transform parent, RunManager run)
        {
            var s = style;
            var box = UIKit.Box(parent, "Summary", s, s.panel, true, s.panelBorder);
            var rt = box.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = Vector2.one;
            rt.anchoredPosition = new Vector2(-Side, -Top);
            rt.sizeDelta = new Vector2(ColumnWidth, 0f);
            UIKit.VStack(box, 0f, UIKit.Pad(36f, 36f, 30f, 30f));
            box.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            UIKit.Text(rt, "Heading", s, "This run", MenuParts.SmallSize, s.accent, heading: true);
            int left = Mathf.CeilToInt(Mathf.Max(0f, run.TimeLeft));
            MenuParts.StatRow(rt, s, "Time left", $"{left / 60:00}:{left % 60:00}");
            MenuParts.StatRow(rt, s, "Progress", Progress(run));
            MenuParts.StatRow(rt, s, "Enemies killed", run.Kills.ToString());
            MenuParts.StatRow(rt, s, "Deaths", run.Deaths.ToString());
            if (run.Space is RunMaps maps && maps.Current != null) MenuParts.StatRow(rt, s, "Map", maps.Current.Map.Label);
            if (!run.InRun) return;
            UIKit.Size(UIKit.Node(rt, "Gap"), height: 18f);
            UIKit.Text(rt, "Note", s, "The timer is stopped while this menu is open.", MenuParts.SmallSize, s.textMuted, wrap: true);
        }

        private static string Progress(RunManager run)
        {
            if (run.AwaitingExit) return "Cleared";
            if (run.Current == RunManager.State.Boss) return "Boss fight";
            return $"{Mathf.FloorToInt(run.Progress)} / {Mathf.CeilToInt(run.ProgressTarget)}";
        }
    }
}

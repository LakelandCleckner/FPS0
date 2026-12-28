using UnityEngine;
using UnityEngine.UI;
using Combat.Runs;
using Combat.Saving;

namespace Combat.UI
{
    // The first screen of the game: continue with the last profile, all profiles, settings and quit. Lives in its own scene, over a picture the scene's camera draws.
    public class MainMenu : MonoBehaviour
    {
        private const string GameName = "FPS0";
        private const float Side = 120f;
        private const float Top = 150f;
        private const float ColumnWidth = 640f;
        private const float NameSize = 120f;
        // How dark the picture is behind the buttons, and on the far side
        private const float ShadeNear = 0.95f;
        private const float ShadeFar = 0.12f;

        [SerializeField] private UIStyleSO style;
        [Tooltip("Shows the picture behind the menu. Black while it has none.")]
        [SerializeField] private RawImage picture;

        private readonly object owner = new object();
        private readonly MenuDialog dialog = new MenuDialog();
        private readonly SettingsScreen settings = new SettingsScreen();
        private readonly ProfilesScreen profiles = new ProfilesScreen();
        private PlayerInputRouter input;
        private RectTransform root;
        private CanvasGroup page;
        private Image shade;
        private UITile first, profilesTile;
        // The profile Continue opens; 0 when there is none yet
        private int profile;

        private void Awake()
        {
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            MenuScale.Follow(scaler);
            gameObject.AddComponent<GraphicRaycaster>();
            if (picture != null) FitPicture();
        }

        private void Start()
        {
            input = PlayerInputRouter.Local;
            if (style == null || input == null)
            {
                Debug.LogWarning("[MainMenu] No style or no PlayerInputRouter; run FPS0/UI/Setup Main Menu.", this);
                return;
            }
            // Counts as paused, so the frame rate limit for menus is used
            GamePause.Push(owner);
            input.PushUI(owner);
            Build();
            MenuParts.Focus(first);
        }

        private void OnDisable()
        {
            settings.Close();
            profiles.Close();
            GamePause.Pop(owner);
        }

        private void Update()
        {
            if (root == null || SceneLoader.Busy) return;
            if (settings.IsOpen) { settings.Tick(); return; }
            if (profiles.IsOpen) { profiles.Tick(); return; }
            if (dialog.IsOpen && input.UI.Cancel.WasPressedThisFrame()) { dialog.Close(); return; }
            MenuParts.KeepFocus(input, dialog.IsOpen ? dialog.First : first);
        }

        // ------------------------------------------------------------------ actions

        private void Continue(UITile from)
        {
            if (SceneLoader.Busy) return;
            if (profile > 0) { Play(profile); return; }
            int slot = SaveFiles.NextNumber();
            SaveFiles.StartNew(slot, ProfileFacts.NameOf(slot));
            Play(slot);
        }

        private void Play(int slot)
        {
            if (SceneLoader.Busy) return;
            SaveFiles.ActiveSlot = slot;
            RunLaunch.Clear();
            // The next scene has to load at full speed and start unpaused
            if (SceneLoader.Travel(RunLaunch.HubScene)) GamePause.Pop(owner);
        }

        private void OpenProfiles(UITile from)
        {
            if (SceneLoader.Busy) return;
            page.gameObject.SetActive(false);
            // Built again, because the profile Continue opens may have changed
            profiles.Open(root, style, input, Play, () =>
            {
                if (!isActiveAndEnabled) return;
                UIKit.Destroy(page.gameObject);
                BuildPage();
                MenuParts.Focus(profilesTile);
            });
        }

        private void OpenSettings(UITile from)
        {
            if (SceneLoader.Busy) return;
            page.gameObject.SetActive(false);
            // The settings screen has its own, which clears for settings that change the picture
            shade.enabled = false;
            settings.Open(root, style, input, () =>
            {
                if (!isActiveAndEnabled) return;
                page.gameObject.SetActive(true);
                ColorShade();
                shade.enabled = true;
                MenuParts.Focus(from);
            });
        }

        private void AskQuit(UITile from)
        {
            if (SceneLoader.Busy) return;
            if (!GameSettings.AskBeforeQuitting.Value) { MenuParts.QuitGame(); return; }
            dialog.Show(root, page, style, "Quit the game?", "Your progress is saved.", "Quit", style.negative, MenuParts.QuitGame, from);
        }

        // ------------------------------------------------------------------ building

        private void Build()
        {
            root = UIKit.Stretch(UIKit.Node(transform, "Main Menu"));
            shade = UIKit.Solid(root, "Shade", Color.white);
            UIKit.Stretch(shade.rectTransform);
            ColorShade();
            BuildPage();
        }

        private void BuildPage()
        {
            var s = style;
            var body = UIKit.Stretch(UIKit.Node(root, "Page"));
            page = body.gameObject.AddComponent<CanvasGroup>();
            var column = UIKit.Node(body, "Column");
            UIKit.Anchor(column, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(Side, -1000f), new Vector2(Side + ColumnWidth, -Top));
            UIKit.VStack(column, 0f);
            UIKit.Text(column, "Name", s, GameName, NameSize, s.text, role: TextRole.Title);
            UIKit.Size(UIKit.Node(column, "Gap"), height: 60f);

            profile = SaveFiles.LastPlayed();
            var facts = profile > 0 ? ProfileList.Read(profile) : null;
            bool playable = facts == null || facts.Playable;
            string note = facts == null ? null : playable ? $"{facts.Name}, {char.ToLowerInvariant(facts.Progress[0])}{facts.Progress.Substring(1)}" : $"{facts.Name}: {facts.Progress}";
            var play = MenuParts.ListButton(column, s, profile > 0 ? "Continue" : "New game", note, Continue);
            play.interactable = playable;
            profilesTile = MenuParts.ListButton(column, s, "Profiles", null, OpenProfiles);
            MenuParts.ListButton(column, s, "Settings", null, OpenSettings);
            MenuParts.ListButton(column, s, "Quit", null, AskQuit);
            first = playable ? play : profilesTile;

            var version = UIKit.Text(body, "Version", s, "Version " + Application.version, MenuParts.SmallSize, s.textMuted);
            UIKit.Anchor(version.rectTransform, Vector2.zero, new Vector2(1f, 0f), new Vector2(Side + 22f, 32f), new Vector2(-Side, 68f));
        }

        // The solid background setting hides the picture
        private void ColorShade()
        {
            var dark = style.backdrop;
            bool solid = GameSettings.SolidMenuBackground.Value;
            UIKit.Gradient(shade, new Color(dark.r, dark.g, dark.b, solid ? 1f : ShadeNear), new Color(dark.r, dark.g, dark.b, solid ? 1f : ShadeFar), horizontal: true);
        }

        // Fills the screen whatever its shape, cutting off what doesn't fit.
        private void FitPicture()
        {
            picture.enabled = picture.texture != null;
            if (!picture.enabled) return;
            var fit = picture.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            fit.aspectRatio = (float)picture.texture.width / picture.texture.height;
        }
    }
}

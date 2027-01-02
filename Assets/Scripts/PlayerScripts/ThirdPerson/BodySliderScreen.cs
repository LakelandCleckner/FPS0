#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using UnityEngine;
using UnityEngine.InputSystem;

// Plain test screen with every body and face slider and the skin color. The body changes while a slider is dragged. Closing the screen
// makes it the profile's character.
// Not in release builds.
public class BodySliderScreen : MonoBehaviour
{
    private const float Wide = 640f, Tall = 1080f;    // panel, on a screen 1080 high
    private const float RowHeight = 31f;
    private const string HexField = "skin hex";
    private const float BodyView = 3f, FaceView = 0.6f;   // camera distance to start from (m)
    private static readonly string[] Pages = { "Body", "Face", "Nose and ears", "Eyes and mouth" };   // as the sliders name them

    private PlayerBody body;
    private Action<bool> show;      // true = from outside
    private PlayerInputRouter input;
    private BodyShape wanted;
    private int model, page;
    private bool outside, dirty, skinOnly;
    private float nextBuild;
    private string hex, message = "";
    private GUIStyle text, small, title, button, field;
    private Texture2D plain;

    public bool IsOpen { get; private set; }
    // Where the camera looks from; dragging beside the panel and the mouse wheel change it
    public float Turn { get; private set; }
    public float Tip { get; private set; }
    public float Distance { get; private set; }
    public float CloseUp { get; private set; }   // 1 = near, looking at the face

    public void Setup(PlayerBody of, Action<bool> view)
    {
        body = of;
        show = view;
    }

    public bool Open()
    {
        input = PlayerInputRouter.For(this);
        if (IsOpen || input == null || input.InUI) return false;
        model = body.Current;
        if (body.ModelName(model) == null)
        {
            model = -1;
            for (int i = 0; i < body.Count && model < 0; i++) if (body.ModelName(i) != null) model = i;
            if (model < 0) return false;
        }
        wanted = body.Picked ?? body.Natural(model);
        Turn = -20f;
        Tip = 6f;
        page = 0;
        Look(BodyView);
        message = "";
        nextBuild = 0f;
        dirty = body.Current != model || !body.Shape.HasValue;
        skinOnly = false;
        ReadHex();
        IsOpen = true;
        input.PushUI(this);
        // Typing a color must not press other keys
        input.Menu.Disable();
        input.Debug.Disable();
        outside = true;
        show(true);
        return true;
    }

    public void Close()
    {
        if (!IsOpen) return;
        if (dirty) Build();
        body.KeepCharacter();
        Leave();
    }

    private void Leave()
    {
        if (!IsOpen) return;
        IsOpen = false;
        show(false);
        if (input != null) input.PopUI(this);
    }

    private void OnDisable() => Leave();

    private void OnDestroy()
    {
        if (plain != null) Destroy(plain);
    }

    private void Update()
    {
        if (!IsOpen) return;
        var keys = Keyboard.current;
        if (keys != null && keys.escapeKey.wasPressedThisFrame) { Close(); return; }
        // Building takes a moment, so the game gets as much time in between
        if (dirty && Time.unscaledTime >= nextBuild) Build();
    }

    private void Build()
    {
        dirty = false;
        if (skinOnly && body.Current == model && body.SetSkin(wanted)) return;
        var time = System.Diagnostics.Stopwatch.StartNew();
        message = body.Use(model, wanted, true) ? "" : "No room for this body here. Walk somewhere more open.";
        nextBuild = Time.unscaledTime + (float)time.Elapsed.TotalSeconds * 2f;
        skinOnly = false;
    }

    private void Changed(bool skin)
    {
        skinOnly = skin && (skinOnly || !dirty);
        dirty = true;
    }

    private void ReadHex() => hex = "#" + ColorUtility.ToHtmlStringRGB(wanted.Skin);

    // ===== Drawing =====

    private void OnGUI()
    {
        if (!IsOpen) return;
        MakeStyles();
        float scale = Screen.height / Tall;
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
        var panel = new Rect(0f, 0f, Wide, Tall);
        Fill(panel, new Color(0.06f, 0.07f, 0.08f, 0.94f));

        float y = 18f;
        GUI.Label(new Rect(24f, y, 400f, 34f), "Body sliders", title);
        y += 44f;
        DrawModels(ref y);
        y += 8f;
        DrawPages(ref y);
        if (page > 0 && !body.HasFace(model))
        {
            GUI.Label(new Rect(24f, y, Wide - 48f, RowHeight), "This body has no face sliders yet. Pick Man or Woman.", text);
            y += RowHeight;
        }
        else foreach (var slider in BodyShape.All) if (slider.Page == Pages[page]) DrawSlider(slider, ref y);
        if (page == 0) DrawHex(ref y);

        y += 10f;
        if (GUI.Button(new Rect(24f, y, 140f, 40f), "Random", button))
        {
            wanted = BodyShape.Random(UnityEngine.Random.Range(1, 1000000));
            ReadHex();
            Changed(false);
        }
        if (GUI.Button(new Rect(172f, y, 140f, 40f), "Reset", button))
        {
            wanted = body.Natural(model);
            ReadHex();
            Changed(false);
        }
        if (GUI.Button(new Rect(320f, y, 156f, 40f), outside ? "See arms" : "See body", button)) show(outside = !outside);
        if (GUI.Button(new Rect(484f, y, 132f, 40f), "Done", button)) { Close(); return; }
        y += 50f;
        GUI.Label(new Rect(24f, y, Wide - 48f, 26f), message != "" ? message : "Drag beside the panel to turn, mouse wheel to zoom. Orange = made to fit the size limits.", small);

        DrawCamera(panel);
    }

    private void DrawModels(ref float y)
    {
        float x = 24f;
        for (int i = 0; i < body.Count; i++)
        {
            string name = body.ModelName(i);
            if (name == null) continue;
            GUI.backgroundColor = i == model ? new Color(0.5f, 0.9f, 1f) : Color.white;
            if (GUI.Button(new Rect(x, y, 140f, 34f), name.Replace("Body_", ""), button) && i != model)
            {
                model = i;
                Changed(false);
            }
            x += 148f;
        }
        GUI.backgroundColor = Color.white;
        y += 42f;
    }

    private void DrawPages(ref float y)
    {
        for (int i = 0; i < Pages.Length; i++)
        {
            GUI.backgroundColor = i == page ? new Color(0.5f, 0.9f, 1f) : Color.white;
            if (!GUI.Button(new Rect(24f + i * 148f, y, 140f, 34f), Pages[i], button) || i == page) continue;
            if ((i == 0) != (page == 0)) Look(i == 0 ? BodyView : FaceView);
            page = i;
        }
        GUI.backgroundColor = Color.white;
        y += 46f;
    }

    private void Look(float from)
    {
        Distance = from;
        CloseUp = Mathf.InverseLerp(2.6f, 0.7f, Distance);
    }

    private void DrawSlider(BodyShape.Slider slider, ref float y)
    {
        ref float value = ref slider.Of(ref wanted);
        bool skin = slider.Name.StartsWith("skin");
        GUI.Label(new Rect(24f, y, 170f, RowHeight), slider.Name, text);
        float next = GUI.HorizontalSlider(new Rect(200f, y + 9f, 240f, 18f), value, slider.Min, slider.Max);
        if (next != value)
        {
            value = next;
            if (skin) { wanted.OwnSkin = false; ReadHex(); }
            Changed(skin);
        }

        string digits = slider.Max < 0.5f ? "F3" : "F2";
        GUI.Label(new Rect(452f, y, 60f, RowHeight), value.ToString(digits), text);
        // The slider stays where it was put; this is what the body could take
        if (!skin && !dirty && message == "" && body.Shape.HasValue && body.Current == model)
        {
            var got = body.Shape.Value;
            float real = slider.Of(ref got);
            if (Mathf.Abs(real - value) > (slider.Max - slider.Min) * 0.01f)
            {
                GUI.color = new Color(1f, 0.68f, 0.3f);
                GUI.Label(new Rect(512f, y, 120f, RowHeight), "fits: " + real.ToString(digits), text);
                GUI.color = Color.white;
            }
        }
        y += RowHeight;
    }

    private void DrawHex(ref float y)
    {
        GUI.Label(new Rect(24f, y, 170f, RowHeight), "any skin color", text);
        GUI.SetNextControlName(HexField);
        string typed = GUI.TextField(new Rect(200f, y + 2f, 130f, RowHeight - 3f), hex, 7, field);
        if (typed != hex)
        {
            hex = typed;
            string digits = typed.Trim().TrimStart('#');
            if (digits.Length == 6 && ColorUtility.TryParseHtmlString("#" + digits, out var color))
            {
                wanted.OwnSkin = true;
                wanted.PickedSkin = color;
                Changed(true);
            }
        }
        Fill(new Rect(342f, y + 2f, 98f, RowHeight - 3f), wanted.Skin);
        y += RowHeight;
    }

    private void DrawCamera(Rect panel)
    {
        var e = Event.current;
        if (GUIUtility.hotControl != 0 || panel.Contains(e.mousePosition)) return;
        if (e.type == EventType.MouseDown) GUI.FocusControl(null);
        if (e.type == EventType.MouseDrag)
        {
            Turn += e.delta.x * 0.35f;
            Tip = Mathf.Clamp(Tip + e.delta.y * 0.2f, -20f, 60f);
        }
        else if (e.type == EventType.ScrollWheel)
        {
            Look(Mathf.Clamp(Distance + e.delta.y * 0.08f, 0.45f, 4.5f));
        }
    }

    private void Fill(Rect at, Color color)
    {
        GUI.color = color;
        GUI.DrawTexture(at, plain);
        GUI.color = Color.white;
    }

    private void MakeStyles()
    {
        if (plain != null) return;
        plain = new Texture2D(1, 1);
        plain.SetPixel(0, 0, Color.white);
        plain.Apply();
        text = new GUIStyle(GUI.skin.label) { fontSize = 17, alignment = TextAnchor.MiddleLeft };
        small = new GUIStyle(text) { fontSize = 14 };
        title = new GUIStyle(text) { fontSize = 26, fontStyle = FontStyle.Bold };
        button = new GUIStyle(GUI.skin.button) { fontSize = 17 };
        field = new GUIStyle(GUI.skin.textField) { fontSize = 17, alignment = TextAnchor.MiddleLeft };
    }
}
#endif

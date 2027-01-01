#if UNITY_EDITOR || DEVELOPMENT_BUILD
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;

// Test keys: F6 = next body, F7 = first person / behind / front. Not in release builds.
[DefaultExecutionOrder(2000)]
public class PlayerBodyTester : MonoBehaviour
{
    private enum View { FirstPerson, Behind, Front }

    private const float Distance = 2.8f;
    private const float LabelTime = 6f;

    private PlayerBody body;
    private Camera main;
    private Camera cam;
    private View view;
    private float labelUntil;
    private string label;

    private void Awake() => body = GetComponent<PlayerBody>();

    private void Start() => Say();

    private void OnDestroy()
    {
        if (cam != null) Destroy(cam.gameObject);
    }

    private void Update()
    {
        var keys = Keyboard.current;
        if (keys == null) return;
        if (keys.f6Key.wasPressedThisFrame) { if (body.Next()) Say(); else Say("No room for the next body here."); }
        if (keys.f7Key.wasPressedThisFrame) { Show((View)(((int)view + 1) % 3)); Say(); }
    }

    private void Show(View next)
    {
        if (main == null) main = Camera.main;
        if (main == null) return;
        view = next;
        bool first = view == View.FirstPerson;

        if (cam == null && !first)
        {
            cam = new GameObject("Body Test Camera").AddComponent<Camera>();
            cam.CopyFrom(main);
            cam.depth = main.depth + 10f;
            cam.fieldOfView = 60f;
            cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;
        }
        if (cam != null) cam.enabled = !first;
        if (body.Visibility != null) body.Visibility.SetMode(first ? BodyVisibility.Mode.FirstPerson : BodyVisibility.Mode.ThirdPerson);
    }

    private void LateUpdate()
    {
        if (cam == null || main == null || view == View.FirstPerson) return;
        Vector3 pivot = transform.position + Vector3.up * 0.3f;
        Quaternion turn = view == View.Behind
            ? main.transform.rotation
            : Quaternion.Euler(8f, transform.eulerAngles.y + 160f, 0f);
        Vector3 side = view == View.Behind ? turn * Vector3.right * 0.45f : Vector3.zero;
        Vector3 back = side - turn * Vector3.forward * Distance;

        // Stop at walls; the player's own layer is ignored
        float far = back.magnitude;
        int mask = Physics.DefaultRaycastLayers & ~(1 << gameObject.layer);
        if (Physics.SphereCast(pivot, 0.15f, back / far, out var hit, far, mask, QueryTriggerInteraction.Ignore)) far = hit.distance;
        cam.transform.SetPositionAndRotation(pivot + back.normalized * far, turn);
    }

    private void Say(string text = null)
    {
        label = text ?? $"F6 body: {body.CurrentName}    F7 view: {view}";
        labelUntil = Time.unscaledTime + LabelTime;
    }

    private void OnGUI()
    {
        if (Time.unscaledTime < labelUntil) GUI.Label(new Rect(20f, 20f, 600f, 30f), label);
    }
}
#endif

#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;

// Test keys: F6 = next body, F7 = first person / behind / front, F9 = body sliders, F10 = next random body (with Shift the one before),
// F11 = check 200 random bodies with the gun in hand. Not in release builds.
[DefaultExecutionOrder(2000)]
public class PlayerBodyTester : MonoBehaviour
{
    private enum View { FirstPerson, Behind, Front }

    private const float Distance = 2.8f;
    private const float LabelTime = 6f;
    private const string NumberKey = "FPS0.TestBodyNumber";
    private const int CheckCount = 200;
    private const float HandLimit = 0.02f, DeepLimit = 0.05f;   // worse than this is listed by the check (m)

    private PlayerBody body;
    private Camera main;
    private Camera cam;
    private View view;
    private float labelUntil;
    private string label;
    private int number;
    private Coroutine check;
    private string holdLine = "";
    private float holdUntil, worstLeft, worstRight, deepNow;
    private bool held, readDeep;
    private GunInBody inBody;
    private SkinnedMeshRenderer inBodyOf;
    private float buildTime;
    private BodySliderScreen sliders;
    private bool ownShape;      // from the sliders, not from a number

    private void Awake()
    {
        body = GetComponent<PlayerBody>();
        sliders = gameObject.AddComponent<BodySliderScreen>();
        sliders.Setup(body, Show);
    }

    private void Start()
    {
        number = PlayerPrefs.GetInt(NumberKey, 0);
        ownShape = body.Shape.HasValue;
        Say();
    }

    private void OnDestroy()
    {
        if (cam != null) Destroy(cam.gameObject);
        inBody?.Destroy();
    }

    private void Update()
    {
        var keys = Keyboard.current;
        if (keys == null) return;
        if (keys.f9Key.wasPressedThisFrame && check == null)
        {
            if (sliders.IsOpen) sliders.Close();
            else if (sliders.Open()) ownShape = true;
        }
        if (sliders.IsOpen) return;
        if (keys.f10Key.wasPressedThisFrame && check == null)
        {
            int next = !keys.shiftKey.isPressed ? number + 1 : body.Shape.HasValue ? number - 1 : number;
            next = Mathf.Max(1, next);
            if (Random(next, true)) { number = next; PlayerPrefs.SetInt(NumberKey, number); }
            else Say($"No room for random body {next} here.");
        }
        if (keys.f11Key.wasPressedThisFrame)
        {
            if (check == null) check = StartCoroutine(CheckAll());
            else { StopCoroutine(check); check = null; Say("Check stopped."); }
        }
        if (check != null) return;
        if (keys.f6Key.wasPressedThisFrame) { if (body.Next()) Say(); else Say("No room for the next body here."); }
        if (keys.f7Key.wasPressedThisFrame) { Show((View)(((int)view + 1) % 3)); Say(); }
    }

    private void Show(bool outside) => Show(outside ? View.Front : View.FirstPerson);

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
        ReadHold();
        if (cam == null || main == null || view == View.FirstPerson) return;
        Vector3 pivot = transform.position + Vector3.up * 0.3f;
        Quaternion turn = view == View.Behind
            ? main.transform.rotation
            : Quaternion.Euler(8f, transform.eulerAngles.y + 160f, 0f);
        Vector3 side = view == View.Behind ? turn * Vector3.right * 0.45f : Vector3.zero;
        float away = Distance;
        if (sliders.IsOpen)
        {
            turn = Quaternion.Euler(sliders.Tip, transform.eulerAngles.y + 180f + sliders.Turn, 0f);
            away = sliders.Distance;
            side = turn * Vector3.left * (0.34f * away);   // the panel covers the left
            pivot = transform.position;
            pivot.y = Mathf.Lerp(pivot.y, main.transform.position.y, sliders.CloseUp);
        }
        Vector3 back = side - turn * Vector3.forward * away;

        // Stop at walls; the player's own layer is ignored
        float far = back.magnitude;
        int mask = Physics.DefaultRaycastLayers & ~(1 << gameObject.layer);
        if (Physics.SphereCast(pivot, 0.15f, back / far, out var hit, far, mask, QueryTriggerInteraction.Ignore)) far = hit.distance;
        cam.transform.SetPositionAndRotation(pivot + back.normalized * far, turn);
    }

    // ===== Random bodies =====

    private bool Random(int n, bool log)
    {
        var time = System.Diagnostics.Stopwatch.StartNew();
        if (!body.UseRandom(n)) return false;
        buildTime = (float)time.Elapsed.TotalMilliseconds;
        if (log)
        {
            Debug.Log($"[Body] random {n} on {body.CurrentName}: {body.Shape}\nface: {body.Shape?.FaceText}\nmeasured: {body.Fit}\nbuilt in {buildTime:F0} ms");
            Say();
        }
        ownShape = false;
        return true;
    }

    private ThirdPersonWeapon Gun
        => body.Visibility != null && body.Visibility.TryGetComponent<ThirdPersonWeapon>(out var gun) ? gun : null;

    // Worst hands of the last half second and the gun's depth at its end, read after everything has moved
    private void ReadHold()
    {
        var gun = Gun;
        if (gun != null && gun.CheckHold(out float left, out float right))
        {
            held = true;
            worstLeft = Mathf.Max(worstLeft, left);
            worstRight = Mathf.Max(worstRight, right);
            if (readDeep) { deepNow = Deep(gun); readDeep = false; }
        }
        if (Time.unscaledTime < holdUntil || check != null) return;
        holdLine = held && body.Shape.HasValue
            ? $"{gun.HeldName}: hands off the gun: left {worstLeft * 100f:F1} cm, right {worstRight * 100f:F1} cm    gun in the body: {Deep(gun) * 100f:F1} cm" : "";
        holdUntil = Time.unscaledTime + 0.5f;
        ClearHold();
    }

    private float Deep(ThirdPersonWeapon gun)
    {
        if (gun == null || gun.HeldShape == null || body.Skin == null) return 0f;
        if (inBody == null || inBodyOf != body.Skin)
        {
            inBody?.Destroy();
            inBody = new GunInBody(body.Skin);
            inBodyOf = body.Skin;
        }
        return inBody.Depth(body.Visibility.transform, gun.HeldRoot, gun.HeldShape);
    }

    private void ClearHold()
    {
        held = false;
        worstLeft = worstRight = 0f;
    }

    // Goes through the numbers in the pose the player holds: stand, crouch or aim while it runs. Ends when the gun changes
    private IEnumerator CheckAll()
    {
        int done = 0, noRoom = 0, unread = 0, bad = 0;
        float left = 0f, right = 0f, deep = 0f, slowest = 0f, total = 0f;
        int leftAt = 0, rightAt = 0, deepAt = 0;
        string gunName = null, ended = "";
        var list = new StringBuilder();

        for (int n = 1; n <= CheckCount; n++)
        {
            if (!Random(n, false)) { noRoom++; continue; }
            total += buildTime;
            slowest = Mathf.Max(slowest, buildTime);
            done++;
            Say($"Checking body {n} of {CheckCount}. Keep the same gun; F11 stops.");
            yield return new WaitForSeconds(0.5f);
            ClearHold();
            readDeep = true;
            yield return new WaitForSeconds(0.1f);
            for (int wait = 0; !held && wait < 15; wait++) yield return new WaitForSeconds(0.1f);
            readDeep = false;
            if (!held) { unread++; continue; }

            string now = Gun.HeldName;
            gunName ??= now;
            if (now != gunName)
            {
                done--;
                ended = $" STOPPED at body {n}: the gun changed to {now}.";
                break;
            }

            if (worstLeft > left) { left = worstLeft; leftAt = n; }
            if (worstRight > right) { right = worstRight; rightAt = n; }
            if (deepNow > deep) { deep = deepNow; deepAt = n; }
            if (worstLeft <= HandLimit && worstRight <= HandLimit && deepNow <= DeepLimit) continue;
            bad++;
            list.Append($"\n  {n} ({body.CurrentName}, {now}): left {worstLeft * 100f:F1}, right {worstRight * 100f:F1}, in the body {deepNow * 100f:F1} cm. {body.Shape}");
        }

        check = null;
        string text = $"{done} bodies with {gunName ?? "no gun"}: {bad} held badly. Worst: left hand {left * 100f:F1} cm off ({leftAt}), right {right * 100f:F1} cm ({rightAt}), gun {deep * 100f:F1} cm in the body ({deepAt}).{ended}";
        Debug.Log($"[Body check] {text} No room: {noRoom}. No gun in hand: {unread}. Built in {total / Mathf.Max(1, done):F0} ms, slowest {slowest:F0} ms.{list}");
        Say(text);
        labelUntil += 20f;
    }

    private void Say(string text = null)
    {
        label = text ?? $"F6 body: {body.CurrentName}    F7 view: {view}    F9 sliders    F10 random body    F11 check {CheckCount}";
        labelUntil = Time.unscaledTime + LabelTime;
    }

    private void OnGUI()
    {
        if (sliders.IsOpen) return;
        if (Time.unscaledTime < labelUntil) GUI.Label(new Rect(20f, 20f, 1200f, 30f), label);
        // The player's own character stays clear of test text
        if (!body.Shape.HasValue || (ownShape && Time.unscaledTime >= labelUntil)) return;
        if (check == null) GUI.Label(new Rect(20f, 45f, 1200f, 50f), $"{(ownShape ? "Your body" : $"Random body {number}")} on {body.CurrentName}: {body.Shape}");
        GUI.Label(new Rect(20f, 90f, 1200f, 30f), holdLine);
    }
}
#endif

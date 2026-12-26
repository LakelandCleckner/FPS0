using UnityEngine;
using Combat.Core;
using Combat.Weapons;

public class MouseLook : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private Transform playerBody;   // Yaw (left/right)
    [SerializeField] private Camera playerCamera;    // Pitch (up/down)

    [Header("Pitch Clamp")]
    [SerializeField] private float upDownRange = 85f;

    // Crosshair on an enemy: how far and how wide counts, and how fast the slowing comes and goes
    private const float SlowRange = 60f;
    private const float SlowRadius = 0.2f;
    private const float SlowPerSecond = 6f;

    private float verticalRotation;
    private Vector2 lookInput;
    private WeaponRecoil recoil;
    private PlayerInputRouter input;
    private float enemySlow = 1f;

    // Set every frame by PlayerAim (1 at hip). Follows the live FOV, so it's
    // correct mid-transition, not just at full ADS.
    public float SensitivityScale { get; set; } = 1f;

    // The same for the controller's stick
    public float StickScale { get; set; } = 1f;

    // Camera pitch in degrees including recoil, positive looks down
    public float Pitch => Mathf.Clamp(verticalRotation - (recoil != null ? recoil.Offset.x : 0f), -upDownRange, upDownRange);

    private void Awake()
    {
        recoil = GetComponent<WeaponRecoil>();
        if (recoil == null) recoil = gameObject.AddComponent<WeaponRecoil>();
    }

    // Moves the look itself (degrees up and right); recoil uses it to keep whatever didn't recentre.
    public void AddLook(float right, float up)
    {
        playerBody.Rotate(Vector3.up * right);
        verticalRotation = Mathf.Clamp(verticalRotation - up, -upDownRange, upDownRange);
    }

    /// <summary>
    /// Called by PlayerMovement when look input is received.
    /// </summary>
    public void SetLookInput(Vector2 input)
    {
        lookInput = input;
    }

    private void Update()
    {
        ApplyLook();
    }

    private void ApplyLook()
    {
        float sens = GameSettings.MouseSensitivity.Value * SensitivityScale;

        float mouseX = lookInput.x * sens;
        float mouseY = lookInput.y * sens * GameSettings.VerticalSensitivity.Value / 100f;
        if (GameSettings.InvertVerticalLook.Value) mouseY = -mouseY;

        Vector2 stick = StickLook();
        mouseX += stick.x;
        mouseY += stick.y;

        // Pulling against recoil counters it before it moves the look
        if (recoil != null) recoil.Absorb(ref mouseX, ref mouseY);

        // Horizontal rotation (yaw)
        playerBody.Rotate(Vector3.up * mouseX);

        // Vertical rotation (pitch)
        verticalRotation -= mouseY;
        verticalRotation = Mathf.Clamp(verticalRotation, -upDownRange, upDownRange);

        Vector2 kick = recoil != null ? recoil.Offset : Vector2.zero;
        playerCamera.transform.localRotation =
            Quaternion.Euler(Mathf.Clamp(verticalRotation - kick.x, -upDownRange, upDownRange), kick.y, 0f);
    }

    // Degrees this frame, right and up. The mouse reports how far it moved, but a stick only how far it is pushed.
    private Vector2 StickLook()
    {
        if (input == null) input = PlayerInputRouter.For(this);
        if (input == null || !input.Player.Look.enabled) return Vector2.zero;
        Vector2 stick = ControllerSticks.Look;
        if (stick == Vector2.zero) { enemySlow = 1f; return stick; }

        stick.x *= GameSettings.StickLookSpeed.Value;
        stick.y *= GameSettings.StickLookSpeedVertical.Value;
        return stick * (StickScale * EnemySlow() * Time.deltaTime);
    }

    private float EnemySlow()
    {
        float slow = GameSettings.SlowNearEnemies.Value / 100f;
        float goal = slow > 0f && EnemyAtCrosshair() ? 1f - slow : 1f;
        enemySlow = Mathf.MoveTowards(enemySlow, goal, SlowPerSecond * Time.deltaTime);
        return enemySlow;
    }

    private bool EnemyAtCrosshair()
    {
        var view = playerCamera.transform;
        int mask = PhysicsLayers.NoCorpses(PhysicsLayers.ShotMask(~(1 << playerBody.gameObject.layer)));
        return Physics.SphereCast(view.position, SlowRadius, view.forward, out var hit, SlowRange, mask, QueryTriggerInteraction.Ignore)
               && hit.collider.GetComponentInParent<EnemyHitbox>() != null;
    }
}

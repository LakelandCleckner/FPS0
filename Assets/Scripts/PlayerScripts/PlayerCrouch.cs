using UnityEngine;
using Combat.Stats;

// Crouch: shrinks the CharacterController from the top (feet stay planted), lowers
// CameraRoot by the same amount, and applies a move_speed modifier.
//
// Standing up is blocked while there's geometry above; the player stays crouched and
// stands the moment there's room. Crouching cancels a sprint; pressing sprint while
// crouched stands you up (if there's room) - a held crouch button must be re-pressed.
[RequireComponent(typeof(CharacterController))]
public class PlayerCrouch : MonoBehaviour, IStatSourceLabel
{
    public string StatSourceLabel => "Crouching";

    [Header("Refs")]
    [SerializeField] private PlayerMovement movement;
    [SerializeField] private Transform cameraRoot;

    [Header("Stats")]
    [SerializeField] private CombatantStats combatantStats;
    [SerializeField] private MovementStatKeys movementStatKeys;

    [Header("Tuning")]
    [SerializeField] private float crouchHeight = 1.2f;
    [Tooltip("Seconds to go fully down or fully up.")]
    [SerializeField] private float transitionTime = 0.15f;
    [Tooltip("move_speed multiplier while crouched.")]
    [SerializeField] private float crouchSpeedMultiplier = 0.55f;
    [Tooltip("What blocks standing up. The player's own layer is always excluded.")]
    [SerializeField] private LayerMask ceilingMask = ~0;

    public bool IsCrouched { get; private set; }
    public float Blend { get; private set; }     // 0 standing .. 1 fully crouched

    private CharacterController cc;
    private PlayerInputRouter input;
    private readonly InputLatch latch = new InputLatch();
    private ModifierHandle moveHandle = ModifierHandle.None;

    private float standHeight;
    private Vector3 standCenter;
    private float bottomY;          // local Y of the capsule's bottom - held fixed
    private float standCamY;
    private Vector2 eyes;           // camera above the feet, standing and crouched; zero = the prefab's camera

    private const float HeadRoom = 0.12f;   // camera stays this far under the top of the crouched capsule

    private void Awake()
    {
        Measure();
        input = PlayerInputRouter.For(this);
        if (movement == null) movement = GetComponent<PlayerMovement>();
        if (combatantStats == null) combatantStats = GetComponent<CombatantStats>();
    }

    // The prefab's own sizes; the body may be set before this component wakes up
    private void Measure()
    {
        if (cc != null) return;
        cc = GetComponent<CharacterController>();
        standHeight = cc.height;
        standCenter = cc.center;
        bottomY = standCenter.y - standHeight * 0.5f;
        if (cameraRoot != null) standCamY = cameraRoot.localPosition.y;
    }

    // Collision size and eye height of a body (m, feet stay where they are)
    public void SetBody(PlayerBodySO body)
    {
        bool awake = cc != null;
        Measure();
        standHeight = body.height;
        crouchHeight = body.crouchedHeight;
        cc.radius = body.radius;
        eyes = body.eyeHeight;

        // Too low here to stand: start crouched, and stand up when there's room
        if (awake && !IsCrouched && !CanStand())
        {
            IsCrouched = true;
            Blend = 1f;
            SetMovePenalty(true);
        }
        ApplyHeight();
    }

    // Is there room for this body here, at least crouched? Moves aside a little when only a wall is in the way.
    public bool MakeRoom(PlayerBodySO body)
    {
        Measure();
        if (Fits(Vector3.zero, body.radius, body.crouchedHeight)) return true;

        float grow = Mathf.Max(0f, body.radius - cc.radius) + 0.02f;
        for (int i = 0; i < 16; i++)
        {
            float a = i * Mathf.PI / 4f;
            Vector3 aside = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * (i < 8 ? grow : grow * 1.5f);
            if (!Fits(aside, body.radius, body.crouchedHeight)) continue;
            cc.enabled = false;
            transform.position += aside;
            Physics.SyncTransforms();
            cc.enabled = true;
            return true;
        }
        return false;
    }

    private void OnDisable()
    {
        SetMovePenalty(false);
        if (movement != null) movement.SprintBlocked = false;
    }

    private void Update()
    {
        if (input == null) input = PlayerInputRouter.For(this);
        bool crouchHeld = input != null && input.Player.Crouch.IsPressed();
        latch.Update(crouchHeld, (ActiveDevice.UsingController ? GameSettings.ButtonCrouchMode : GameSettings.CrouchMode).Value, GameSettings.HybridPressTime.Value);

        // Crouching drops a sprint.
        if (latch.PressedThisFrame && movement != null && movement.IsSprinting)
            movement.CancelSprint();

        // Sprint while crouched = stand up and go.
        if (IsCrouched && movement != null && movement.WantsToSprint && CanStand())
            latch.ForceOff();

        bool want = latch.Active;
        if (!want && IsCrouched && !CanStand()) want = true;   // no headroom

        if (want != IsCrouched)
        {
            IsCrouched = want;
            SetMovePenalty(want);
        }
        if (movement != null) movement.SprintBlocked = IsCrouched;

        float rate = 1f / Mathf.Max(0.01f, transitionTime);
        Blend = Mathf.MoveTowards(Blend, IsCrouched ? 1f : 0f, rate * Time.deltaTime);
        ApplyHeight();
    }

    private void ApplyHeight()
    {
        float h = Mathf.Lerp(standHeight, Mathf.Max(crouchHeight, cc.radius * 2f), Blend);
        cc.height = h;
        cc.center = new Vector3(standCenter.x, bottomY + h * 0.5f, standCenter.z);

        if (cameraRoot != null)
        {
            var p = cameraRoot.localPosition;
            p.y = eyes.x > 0f
                ? bottomY + Mathf.Lerp(eyes.x, Mathf.Min(eyes.y, crouchHeight - HeadRoom), Blend)
                : standCamY - (standHeight - h);
            cameraRoot.localPosition = p;
        }
    }

    // Would the full standing capsule fit here?
    private bool CanStand() => Fits(Vector3.zero, cc.radius, standHeight);

    private bool Fits(Vector3 aside, float r, float height)
    {
        Vector3 bottom = transform.TransformPoint(new Vector3(standCenter.x, bottomY, standCenter.z)) + aside;
        Vector3 up = transform.up;
        Vector3 p1 = bottom + up * (r + cc.skinWidth);
        Vector3 p2 = bottom + up * (height - r);
        int mask = Combat.Core.PhysicsLayers.NoCorpses(ceilingMask) & ~(1 << gameObject.layer);
        return !Physics.CheckCapsule(p1, p2, r * 0.95f, mask, QueryTriggerInteraction.Ignore);
    }

    private void SetMovePenalty(bool on)
    {
        var c = combatantStats != null ? combatantStats.Container : null;
        if (c == null || movementStatKeys == null || movementStatKeys.moveSpeed == null) return;

        if (moveHandle.IsValid)
        {
            c.RemoveModifier(moveHandle);
            moveHandle = ModifierHandle.None;
        }

        if (on && !Mathf.Approximately(crouchSpeedMultiplier, 1f))
            moveHandle = c.AddModifier(
                new StatModifier(movementStatKeys.moveSpeed, StatResolver.MULTIPLICATIVE, crouchSpeedMultiplier - 1f), this);
    }
}

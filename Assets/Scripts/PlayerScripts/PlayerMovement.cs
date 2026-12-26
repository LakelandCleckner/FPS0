using KBCore.Refs;
using UnityEngine;
using UnityEngine.InputSystem;
using Combat.Stats;
using Combat.Weapons;

[RequireComponent(typeof(CharacterController))]
public class PlayerMovement : MonoBehaviour
{
    [Header("Movement (tuning - pushed into the stat container as bases at Start)")]
    [SerializeField] private float baseWalkSpeed;
    [SerializeField] private float baseSprintMultiplier;

    [Header("Acceleration (tuning - pushed as bases)")]
    [SerializeField] private float groundAcceleration = 25f;
    [SerializeField] private float airAcceleration = 6f;

    [Header("Jump / Gravity (tuning - jumpForce + gravity pushed as bases)")]
    [SerializeField] private float jumpForce;
    [SerializeField] private float gravity;
    [SerializeField] private float jumpBufferTime = 0.1f;   // input feel - NOT a stat
    private float jumpBufferCounter;

    [Header("Sprint Rules (input feel - NOT stats)")]
    [SerializeField] private float sprintTakeoffGraceTime = 0.12f;
    [SerializeField] private float sprintForwardThreshold = 0.1f;

    [Header("Stats")]
    [Tooltip("The player's stat container (its CombatantStats). Movement stats live here.")]
    [SerializeField] private CombatantStats combatantStats;
    [Tooltip("References to the movement stat definitions.")]
    [SerializeField] private MovementStatKeys statKeys;

    // Seconds without shooting, aiming or reloading before Always sprint runs again
    private const float AutoSprintDelay = 1f;

    private readonly InputLatch sprintLatch = new InputLatch();
    private float autoSprintWait;
    private PlayerAim aim;
    private WeaponLoadout loadout;
    private float sprintGraceCounter;
    private bool wantsToSprint;
    private bool isSprinting;
    private bool airSprintAllowed;
    private bool wasGrounded;

    private Vector3 currentMovement = Vector3.zero;

    [SerializeField, Self] private CharacterController characterController;

    private PlayerInputRouter input;
    private Vector2 keyMove;

    [Header("New Input Actions")]
    [SerializeField] private Vector2 moveInput;

    [Header("References")]
    [SerializeField] private MouseLook mouseLook;

    private void OnValidate()
    {
        this.ValidateRefs();
    }

    private void Awake()
    {
        input = GetComponent<PlayerInputRouter>();
        if (input == null)
        {
            Debug.LogWarning("[PlayerMovement] No PlayerInputRouter on the player; adding one.");
            input = gameObject.AddComponent<PlayerInputRouter>();
        }

        if (combatantStats == null)
            combatantStats = GetComponent<CombatantStats>();
        aim = GetComponent<PlayerAim>();
        loadout = GetComponent<WeaponLoadout>();

        // The controller would be shoved out of any enemy that walks into it; BlockByBodies stops the player instead
        int blocker = LayerMask.NameToLayer(Combat.Core.PhysicsLayers.BodyBlocker);
        if (blocker >= 0) Physics.IgnoreLayerCollision(gameObject.layer, blocker, true);
    }

    private void Start()
    {
        // Push the serialized tuning values into the container as the stat BASES.
        // (Author on this component; the container is what movement actually reads,
        // so modifiers - slows, speed perks, low-grav - layer on top.)
        PushBases();
    }

    private void PushBases()
    {
        var c = combatantStats != null ? combatantStats.Container : null;
        if (c == null || statKeys == null) return;

        if (statKeys.moveSpeed != null) c.SetBase(statKeys.moveSpeed, baseWalkSpeed);
        if (statKeys.sprintMultiplier != null) c.SetBase(statKeys.sprintMultiplier, baseSprintMultiplier);
        if (statKeys.jumpForce != null) c.SetBase(statKeys.jumpForce, jumpForce);
        if (statKeys.groundAcceleration != null) c.SetBase(statKeys.groundAcceleration, groundAcceleration);
        if (statKeys.airAcceleration != null) c.SetBase(statKeys.airAcceleration, airAcceleration);
        if (statKeys.gravity != null) c.SetBase(statKeys.gravity, gravity);
    }

    // Resolve a movement stat live (cached). Falls back to the serialized tuning
    // value if the container isn't ready (defensive - no zero-speed race).
    private float Stat(StatDefinitionSO def, float fallback)
    {
        var c = combatantStats != null ? combatantStats.Container : null;
        if (c == null || def == null) return fallback;
        return c.Resolve(def);
    }

    private void Update()
    {
        ReadMove();
        ReadSprint();
        UpdateSprintState();

        HandleMovement();

        if (jumpBufferCounter > 0f)
        {
            jumpBufferCounter -= Time.deltaTime;
            if (jumpBufferCounter < 0f) jumpBufferCounter = 0f;
        }
    }

    private void OnEnable()
    {
        var p = input.Player;
        p.Move.performed += OnMove;
        p.Move.canceled += OnMove;
        p.Look.performed += OnLook;
        p.Look.canceled += OnLook;
        p.Jump.started += OnJump;
    }

    private void OnDisable()
    {
        if (input == null) return;
        var p = input.Player;
        p.Move.performed -= OnMove;
        p.Move.canceled -= OnMove;
        p.Look.performed -= OnLook;
        p.Look.canceled -= OnLook;
        p.Jump.started -= OnJump;

        moveInput = keyMove = Vector2.zero;
        sprintLatch.ForceOff();
        wantsToSprint = false;
        if (mouseLook != null) mouseLook.SetLookInput(Vector2.zero);
    }

    private void OnMove(InputAction.CallbackContext ctx) => keyMove = ctx.ReadValue<Vector2>();
    private void OnLook(InputAction.CallbackContext ctx) => mouseLook.SetLookInput(ctx.ReadValue<Vector2>());
    private void OnJump(InputAction.CallbackContext ctx) => jumpBufferCounter = jumpBufferTime;

    // Keys or stick, whichever is pushed further.
    private void ReadMove()
    {
        Vector2 stick = input.Player.Move.enabled ? ControllerSticks.Move : Vector2.zero;
        moveInput = stick.sqrMagnitude > keyMove.sqrMagnitude ? stick : keyMove;
    }

    private void ReadSprint()
    {
        bool held = input.Player.Run.IsPressed();
        bool forward = moveInput.y > sprintForwardThreshold;
        sprintLatch.Update(held, (ActiveDevice.UsingController ? GameSettings.ButtonSprintMode : GameSettings.SprintMode).Value, GameSettings.HybridPressTime.Value);

        if (GameSettings.AlwaysSprint.Value)
        {
            if (WeaponInUse()) autoSprintWait = AutoSprintDelay;
            else autoSprintWait = Mathf.Max(0f, autoSprintWait - Time.deltaTime);
            // Crouching has to hold, so it blocks this rather than being ended by it
            wantsToSprint = !sprintLatch.Active && forward && !SprintBlocked && autoSprintWait <= 0f;
            return;
        }

        // A toggled sprint ends when the player stops or crouches
        if (!held && (SprintBlocked || (isSprinting && !forward))) sprintLatch.ForceOff();
        wantsToSprint = sprintLatch.Active;
        if (wantsToSprint && sprintLatch.PressedThisFrame) sprintGraceCounter = sprintTakeoffGraceTime;
    }

    private bool WeaponInUse()
    {
        if (input.Player.Fire.IsPressed() || input.Player.Aim.IsPressed() || (aim != null && aim.IsAiming)) return true;
        var weapon = loadout != null ? loadout.Active : null;
        return weapon != null && weapon.TryGetComponent(out WeaponAmmo ammo) && ammo.IsReloading;
    }

    private void UpdateSprintState()
    {
        if (sprintGraceCounter > 0f)
        {
            sprintGraceCounter -= Time.deltaTime;
            if (sprintGraceCounter < 0f) sprintGraceCounter = 0f;
        }

        bool grounded = characterController.isGrounded;

        if (wasGrounded && !grounded)
        {
            bool hasForwardInput = moveInput.y > sprintForwardThreshold;
            bool sprintAtTakeoff = (wantsToSprint || sprintGraceCounter > 0f) && hasForwardInput;
            airSprintAllowed = sprintAtTakeoff;
        }

        if (!wasGrounded && grounded)
            airSprintAllowed = false;

        wasGrounded = grounded;
    }

    private void HandleMovement()
    {
        bool grounded = characterController.isGrounded;
        bool hasForwardInput = moveInput.y > sprintForwardThreshold;

        bool groundSprintAllowed = wantsToSprint && hasForwardInput && !SprintBlocked;
        bool isSprintingNow = grounded ? groundSprintAllowed : airSprintAllowed;
        isSprinting = isSprintingNow;


        // resolved movement stats (live - a slow/speed modifier applies immediately)
        float moveSpeed = Stat(statKeys != null ? statKeys.moveSpeed : null, baseWalkSpeed);
        float sprintMult = Stat(statKeys != null ? statKeys.sprintMultiplier : null, baseSprintMultiplier);

        float speedMultiplier = isSprintingNow ? sprintMult : 1f;

        float desiredForward = moveInput.y * moveSpeed * speedMultiplier;
        float desiredStrafe = moveInput.x * moveSpeed * speedMultiplier;

        Vector3 desiredHorizontal = new Vector3(desiredStrafe, 0f, desiredForward);
        desiredHorizontal = transform.rotation * desiredHorizontal;

        Vector3 currentHorizontal = new Vector3(currentMovement.x, 0f, currentMovement.z);

        float groundAccel = Stat(statKeys != null ? statKeys.groundAcceleration : null, groundAcceleration);
        float airAccel = Stat(statKeys != null ? statKeys.airAcceleration : null, airAcceleration);
        float accel = grounded ? groundAccel : airAccel;

        currentHorizontal = Vector3.MoveTowards(
            currentHorizontal,
            desiredHorizontal,
            accel * Time.deltaTime
        );

        currentMovement.x = currentHorizontal.x;
        currentMovement.z = currentHorizontal.z;

        HandleJump();
        HandleGravity();

        characterController.Move(BlockByBodies(currentMovement * Time.deltaTime));
    }

    private static readonly Collider[] bodies = new Collider[32];
    private const int BlockPasses = 3;

    // Takes out the part of a step that goes into an enemy. Only ever shortens or turns the step, so enemies can't move the player.
    private Vector3 BlockByBodies(Vector3 step)
    {
        Vector3 flat = new Vector3(step.x, 0f, step.z);
        if (flat.sqrMagnitude < 1e-10f) return step;

        Vector3 centre = transform.TransformPoint(characterController.center);
        float reach = characterController.radius + characterController.skinWidth;
        float halfHeight = characterController.height * 0.5f;
        Vector3 half = Vector3.up * Mathf.Max(0f, halfHeight - characterController.radius);
        int n = Physics.OverlapCapsuleNonAlloc(centre - half, centre + half, reach + flat.magnitude, bodies,
                                               Combat.Core.PhysicsLayers.BlockerMask, QueryTriggerInteraction.Ignore);
        if (n == 0) return step;

        for (int pass = 0; pass < BlockPasses; pass++)
        {
            bool clear = true;
            for (int i = 0; i < n; i++)
            {
                Bounds b = bodies[i].bounds;
                if (b.max.y < centre.y - halfHeight || b.min.y > centre.y + halfHeight) continue;

                Vector3 at = new Vector3(centre.x, b.center.y, centre.z);
                Vector3 away = at - bodies[i].ClosestPoint(at);
                away.y = 0f;
                float gap = away.magnitude;
                if (gap < 0.001f) { away = at - b.center; away.y = 0f; gap = 0f; }
                if (away.sqrMagnitude < 1e-6f) continue;
                away.Normalize();

                float tooFar = -Vector3.Dot(flat, away) - Mathf.Max(0f, gap - reach);
                if (tooFar <= 0.0001f) continue;
                flat += away * tooFar;
                clear = false;
            }
            if (clear) return new Vector3(flat.x, step.y, flat.z);
        }
        // Wedged between bodies
        return new Vector3(0f, step.y, 0f);
    }

    private void HandleJump()
    {
        if (!characterController.isGrounded)
            return;

        if (jumpBufferCounter > 0f)
        {
            currentMovement.y = Stat(statKeys != null ? statKeys.jumpForce : null, jumpForce);
            jumpBufferCounter = 0f;
        }
    }

    private void HandleGravity()
    {
        if (characterController.isGrounded && currentMovement.y < 0f)
        {
            currentMovement.y = -2f; // ground stick
        }
        else
        {
            float g = Stat(statKeys != null ? statKeys.gravity : null, gravity);
            currentMovement.y -= g * Time.deltaTime;
        }
    }

    // Called when the player tries to act while sprinting. Drops sprint intent
    // until the key is pressed again, rather than merely ignoring the action -
    // otherwise the fire input does nothing at all and the sprint-out never runs.
    public void CancelSprint()
    {
        // With Always sprint the key means walk, so it keeps its state
        if (GameSettings.AlwaysSprint.Value) autoSprintWait = AutoSprintDelay;
        else sprintLatch.ForceOff();
        wantsToSprint = false;
        sprintGraceCounter = 0f;
        airSprintAllowed = false;
    }


    // Drops all momentum, for teleports.
    public void ResetVelocity() => currentMovement = Vector3.zero;

    public float CurrentSpeed =>new Vector3(currentMovement.x, 0f, currentMovement.z).magnitude;
    public bool IsGrounded => characterController.isGrounded;

    // Raw sprint intent (key held), before forward-input and block rules. PlayerCrouch
    // reads this: pressing sprint while crouched means "stand up and sprint".
    public bool WantsToSprint => wantsToSprint;

    // Set by PlayerCrouch while crouched, so a crouched player can't sprint.
    public bool SprintBlocked { get; set; }

    // Resolved (live) walk speed and sprint multiplier, so presentation can
    // normalize CurrentSpeed into a 0..1 walk / 1..2 sprint blend value.
    public float WalkSpeed => Stat(statKeys != null ? statKeys.moveSpeed : null, baseWalkSpeed);
    public float SprintMultiplier => Stat(statKeys != null ? statKeys.sprintMultiplier : null, baseSprintMultiplier);

    // Sprint as the movement system actually resolved it, not the raw input -
    // it already accounts for the forward-input threshold and the airborne
    // takeoff rule, so a sideways "sprint" or a sprint-jump reads correctly.
    public bool IsSprinting => isSprinting;

    // Actual movement rather than input, so walking into a wall doesn't animate.
    // Same threshold family as Footsteps.minSpeedToStep.
    public bool IsMoving => CurrentSpeed > 0.2f && IsGrounded;

    // Horizontal velocity in local space (x strafe, z forward)
    public Vector3 LocalVelocity => transform.InverseTransformDirection(new Vector3(currentMovement.x, 0f, currentMovement.z));
    public float VerticalVelocity => currentMovement.y;
}
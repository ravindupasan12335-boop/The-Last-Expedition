using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class Cube_Player_Movement : MonoBehaviour
{
    [Header("Mouse Look (left/right; up/down is on the camera's ThirdPerson_Camera)")]
    public float mouseSensitivity = 2f;
    public bool lockCursorOnStart = true;

    [Header("Movement & Jump")]
    public float moveSpeed = 6f;
    public float sprintSpeedMultiplier = 2f;
    public float crouchMoveSpeed = 3f;
    public float jumpForce = 7f;
    public KeyCode crouchKey = KeyCode.C;
    public KeyCode altCrouchKey = KeyCode.LeftControl;
    public bool invertForwardBack = false;
    public bool invertLeftRight = false;

    [Header("Particle Effects")]
    public ParticleSystem landParticles;

    [Header("Mid-Air Control / Wall Slide")]
    [Range(0f, 1f)]
    public float airControllability = 0.25f;
    public float airAccelerationRate = 8f;
    public bool preventMidAirWallStick = true;
    public PhysicsMaterial lowFrictionColliderMaterial;
    public float wallProbeSkin = 0.08f;

    [Header("Ground Check")]
    [Tooltip("How far below the feet a downward probe looks for ground. Backs up the collision-based check, " +
             "which flickers off while walking (the animated body-part colliders keep touching/leaving the ground) " +
             "and would otherwise leave the player stuck in low air-control: locked direction and unable to stop.")]
    public float groundProbeDistance = 0.2f;
    private readonly RaycastHit[] groundProbeHits = new RaycastHit[16];

    [Header("Slopes / Stairs")]
    [Tooltip("Steepest ground (degrees) the player walks along. On anything up to this the player follows the surface " +
             "(no hopping when walking down stairs / ramps) and stands still instead of sliding when no key is held.")]
    [Range(5f, 80f)] public float maxWalkSlope = 50f;
    [Tooltip("Ledges / gaps between colliders up to this height (m) are stepped onto automatically while walking, " +
             "like a stair step, instead of blocking the player. 0 = off.")]
    [Range(0f, 0.8f)] public float maxStepHeight = 0.45f;
    [Tooltip("While walking, small drops (up to Max Step Height) keep the feet on the ground instead of a short fall.")]
    public bool snapDownToGround = true;
    private bool groundedLastStep;

    [Header("Crosshair Interaction (Press F to Grab)")]
    public KeyCode interactKey = KeyCode.F;
    [Tooltip("How far away (metres, measured from the camera) F works on things - and how far the white outline shows. " +
             "Blueprint pieces use Building Placer > Hint Range instead.")]
    [Min(0.5f)] public float interactRange = 12f;

    [Header("First-Person Item (axe): F (Interact Key) to pick up, G to put down")]
    [Tooltip("Puts the axe down. If it is the same key as the throw charge, it only drops the axe while nothing is held in the left hand.")]
    public KeyCode putDownItemKey = KeyCode.G;
    [Tooltip("On = only one item at a time, in the right hand: while the axe is out you can't grab a rock / torch / spear (put the axe down with G first). Off = the object goes in the left hand next to the axe.")]
    public bool rightHandOnly = true;
    [Tooltip("Off = pressing F again does nothing while an object is in your hand (like the axe); let go with G. On = F again drops it.")]
    public bool interactKeyDropsHandItem = false;

    [Header("Left-Hand Ray Lift (Crosshair Aim)")]
    public float holdDistance = 2.5f;
    public float minHoldDistanceFromPlayer = 1.1f;
    public float shoulderPivotHeight = 1.35f;
    public float minHoldHeightAbovePlayer = 0.25f;
    public float maxHoldHeightAbovePlayer = 3.2f;
    public LayerMask holdObstacleMask = ~0;

    [Header("Heavy Push / Pull (Right-Click Toggle)")]
    public float pushPullEngageRange = 4.5f;
    public float pushPullHoldGap = 2.1f;
    public float pushPullFaceYawOffset = 0f;

    [Header("Throw Charge Settings")]
    public KeyCode chargeThrowKey = KeyCode.G;
    [Tooltip("Stones / rocks: hold this to charge a throw, let go to throw (a quick click does nothing). G still drops them.")]
    public KeyCode stoneThrowKey = KeyCode.Mouse1;
    public float secondsToMaxCharge = 5f;
    public float minThrowForce = 5f;
    public float maxThrowForce = 22f;
    [Tooltip("A quick tap of the throw key (shorter than Tap Max Seconds) just drops the held object instead of throwing it.")]
    public bool tapToDrop = true;
    [Tooltip("Pressing the throw key shorter than this (seconds) counts as a tap = drop.")]
    public float tapMaxSeconds = 0.25f;

    [Header("Throw Charge Visual Bar")]
    [Tooltip("Show the charge bar at the bottom of the screen while holding G. Off = no UI (the object pulls back in your hand instead).")]
    public bool showThrowChargeBar = false;
    public float visualBarLength = 260f;
    public float visualBarHeight = 22f;
    public float barBottomMargin = 70f;
    public float maxChargeShakeAmplitude = 4f;
    public float maxChargeShakeFrequency = 28f;

    [Header("Safe Crouch Collider")]
    public float crouchColliderScaleY = 0.65f;
    public float crouchTransitionSpeed = 14f;

    [Header("Character Animator")]
    public Animator roboAnimator;
    public string crouchBoolParameter = "IsCrouching";

    [Header("Locomotion Animator (Humanoid clips)")]
    [Tooltip("Float: 0 = idle, 1 = walking, 2 = sprinting.")]
    public string speedFloatParameter = "Speed";
    [Tooltip("Float: -1 = turning left, 0 = straight, 1 = turning right.")]
    public string turnFloatParameter = "Turn";
    public string groundedBoolParameter = "IsGrounded";
    public string jumpTriggerParameter = "Jump";
    [Tooltip("Float used as the crouch state's speed: 0 holds the crouch pose, 1 plays crouch-walking.")]
    public string crouchSpeedFloatParameter = "CrouchSpeed";
    [Tooltip("Bool: true while swimming (the Swim state, added by Tools > The Last Expedition > Add Swim Animation).")]
    public string swimBoolParameter = "IsSwimming";
    [Tooltip("Mouse turn rate (degrees/second) that counts as a full turn animation.")]
    public float fullTurnDegreesPerSecond = 220f;
    [Tooltip("How much A/D input adds to the turn animation while walking.")]
    [Range(0f, 1f)] public float strafeTurnAmount = 0.6f;
    public float animatorDampTime = 0.12f;

    [Header("Hold / Lift Animation (2nd Layer)")]
    public string holdBoolParameter = "isHolding";
    public string holdLayerName = "ActionLayer";

    private Camera fpCamera;
    private float playerYaw = 0f;
    private float lookYawThisFrame = 0f;
    private float smoothedYawRate = 0f;
    private bool hasSpeedParam, hasTurnParam, hasGroundedParam, hasJumpParam, hasCrouchSpeedParam, hasSwimParam;
    private string resolvedSpeedParam = "", resolvedTurnParam = "", resolvedGroundedParam = "", resolvedJumpParam = "", resolvedCrouchSpeedParam = "", resolvedSwimParam = "";

    private Rigidbody rb;
    private PlayerSwimming swimming;
    /// <summary>True while the player swims in deep water (sea, lake, pond).</summary>
    public bool IsSwimming => swimming != null && swimming.IsSwimming;
    private BoxCollider boxCol;
    private bool isGrounded = true;
    private bool wasGrounded = true;
    private bool isCrouching = false;
    private bool isSprinting = false;
    private bool isMovingInput = false;
    private bool jumpQueued = false;
    private float lastJumpTime = -10f;
    private float lastCeilingLogTime = -10f;
    private Vector3 conveyorVelocity = Vector3.zero;
    private Vector3 lastWallNormal = Vector3.zero;
    private bool touchingVerticalWall = false;

    private LiftableObject heldObject = null;
    private float throwChargeStartTime;
    private LiftableObject pushedObject = null;
    private FirstPersonViewModel viewModel = null;
    private PlayerInventory inventory = null;

    [Header("Inventory")]
    [Tooltip("4-slot hotbar (keys 1-4) for hand items. Adds a PlayerInventory to this object if there is none.")]
    public bool useInventory = true;

    public bool IsPushingOrPullingObject => pushedObject != null && pushedObject.IsBeingPushed;
    public Transform PushedObjectTransform => pushedObject != null ? pushedObject.transform : null;
    public bool IsHoldingLiftable => heldObject != null;
    public Transform HeldObjectTransform => heldObject != null ? heldObject.transform : null;

    public bool IsGrounded => isGrounded;
    public bool IsCrouching => isCrouching;
    public bool IsSprinting => isSprinting;
    public bool IsMovingInput => isMovingInput;
    public bool IsChargingThrow => isChargingThrow;
    public float ThrowCharge01 => chargeNormalized;
    public event System.Action<int> KeyCollected;

    private bool isChargingThrow = false;
    private bool throwCancelled = false;
    private float chargeNormalized = 0f;

    private GameObject chargeHudRoot;
    private RectTransform hudContainerRect;
    private RectTransform barTrackRect;
    private RectTransform barFillRect;
    private Image barFillImage;
    private Text fireEmojiText;
    private Vector2 hudBaseAnchoredPos;

    private readonly HashSet<int> collectedKeys = new HashSet<int>();
    private readonly HashSet<Collider> groundColliders = new HashSet<Collider>();

    private Vector3 standingColliderSize;
    private Vector3 standingColliderCenter;

    private bool hasCrouchParam = false;
    private bool hasHoldParam = false;
    private string resolvedCrouchParam = "";
    private string resolvedHoldParam = "";
    private int holdLayerIndex = -1;

    private bool loggedNegativeScale = false;

    void Start()
    {
        if (GetComponent<InteractHighlighter>() == null) gameObject.AddComponent<InteractHighlighter>(); // white outline on what F would use

        if (useInventory)
        {
            inventory = GetComponent<PlayerInventory>();
            if (inventory == null) inventory = gameObject.AddComponent<PlayerInventory>();
        }

        rb = GetComponent<Rigidbody>();
        if (rb == null)
        {
            rb = GetComponentInParent<Rigidbody>();
        }

        boxCol = GetComponent<BoxCollider>();

        swimming = GetComponent<PlayerSwimming>();
        if (swimming == null) swimming = gameObject.AddComponent<PlayerSwimming>();
        // fall damage, breath under water, drinking from water / filling the canteen
        if (GetComponent<PlayerFallDamage>() == null) gameObject.AddComponent<PlayerFallDamage>();
        if (GetComponent<PlayerOxygen>() == null) gameObject.AddComponent<PlayerOxygen>();
        if (GetComponent<PlayerWaterUse>() == null) gameObject.AddComponent<PlayerWaterUse>();

        if (rb != null)
        {
            rb.isKinematic = false;
            rb.constraints = RigidbodyConstraints.FreezeRotation;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
        }
        else
        {
            Debug.LogError("Cube_Player_Movement: No Rigidbody found on this player!");
        }

        if (boxCol != null && lowFrictionColliderMaterial != null)
        {
            boxCol.sharedMaterial = lowFrictionColliderMaterial;
        }

        fpCamera = Camera.main;
        playerYaw = transform.eulerAngles.y;

        if (lockCursorOnStart)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        if (roboAnimator == null)
        {
            roboAnimator = GetComponentInChildren<Animator>();
        }

        ResolveAnimatorParameters();

        if (boxCol != null)
        {
            standingColliderSize = new Vector3(
                Mathf.Max(0.01f, Mathf.Abs(boxCol.size.x)),
                Mathf.Max(0.01f, Mathf.Abs(boxCol.size.y)),
                Mathf.Max(0.01f, Mathf.Abs(boxCol.size.z))
            );
            boxCol.size = standingColliderSize;
            standingColliderCenter = boxCol.center;
        }

        CheckForNegativeScale();
        EnsureThrowChargeUI();
        HideThrowChargeUI();
    }

    // Intentionally empty: having this method stops the Animator applying the clips' root motion,
    // so only this script moves the player.
    void OnAnimatorMove()
    {
    }

    void ResolveAnimatorParameters()
    {
        hasCrouchParam = false;
        hasHoldParam = false;
        holdLayerIndex = -1;

        if (roboAnimator == null) return;

        hasCrouchParam = TryResolveParameter(AnimatorControllerParameterType.Bool, out resolvedCrouchParam, crouchBoolParameter, "IsCrouching");
        hasHoldParam = TryResolveParameter(AnimatorControllerParameterType.Bool, out resolvedHoldParam, holdBoolParameter, "isHolding", "isGrabbing", "isLifting");

        hasSpeedParam = TryResolveParameter(AnimatorControllerParameterType.Float, out resolvedSpeedParam, speedFloatParameter, "Speed");
        hasTurnParam = TryResolveParameter(AnimatorControllerParameterType.Float, out resolvedTurnParam, turnFloatParameter, "Turn");
        hasGroundedParam = TryResolveParameter(AnimatorControllerParameterType.Bool, out resolvedGroundedParam, groundedBoolParameter, "IsGrounded");
        hasJumpParam = TryResolveParameter(AnimatorControllerParameterType.Trigger, out resolvedJumpParam, jumpTriggerParameter, "Jump");
        hasCrouchSpeedParam = TryResolveParameter(AnimatorControllerParameterType.Float, out resolvedCrouchSpeedParam, crouchSpeedFloatParameter, "CrouchSpeed");
        hasSwimParam = TryResolveParameter(AnimatorControllerParameterType.Bool, out resolvedSwimParam, swimBoolParameter, "IsSwimming");

        if (!string.IsNullOrEmpty(holdLayerName))
        {
            holdLayerIndex = roboAnimator.GetLayerIndex(holdLayerName);
            if (holdLayerIndex > 0 && roboAnimator.GetLayerWeight(holdLayerIndex) <= 0f)
            {
                roboAnimator.SetLayerWeight(holdLayerIndex, 1f);
            }
        }
    }

    bool TryResolveParameter(
        AnimatorControllerParameterType paramType,
        out string matchedName,
        params string[] candidates)
    {
        matchedName = "";
        if (roboAnimator == null) return false;

        foreach (string candidate in candidates)
        {
            if (string.IsNullOrEmpty(candidate)) continue;

            foreach (AnimatorControllerParameter param in roboAnimator.parameters)
            {
                if (param.type == paramType &&
                    string.Equals(param.name, candidate, StringComparison.OrdinalIgnoreCase))
                {
                    matchedName = param.name;
                    return true;
                }
            }
        }

        return false;
    }

    bool CheckForNegativeScale()
    {
        Vector3 worldScale = transform.lossyScale;
        bool hasNegative = worldScale.x < 0f || worldScale.y < 0f || worldScale.z < 0f;

        if (hasNegative && !loggedNegativeScale)
        {
            loggedNegativeScale = true;
            Transform culprit = FindNegativeScaleTransform(transform);
            Debug.LogError(
                $"Negative Scale detected on '{culprit.name}' (localScale = {culprit.localScale}). " +
                "BoxCollider cannot use negative scale. Set Scale X, Y, Z to positive values in the Inspector."
            );
        }

        return hasNegative;
    }

    Transform FindNegativeScaleTransform(Transform current)
    {
        Transform t = current;
        while (t != null)
        {
            if (t.localScale.x < 0f || t.localScale.y < 0f || t.localScale.z < 0f)
            {
                return t;
            }
            t = t.parent;
        }
        return current;
    }

    void OnValidate()
    {
        visualBarLength = Mathf.Max(40f, visualBarLength);
        visualBarHeight = Mathf.Max(8f, visualBarHeight);
        secondsToMaxCharge = Mathf.Max(0.1f, secondsToMaxCharge);
        minThrowForce = Mathf.Max(0f, minThrowForce);
        maxThrowForce = Mathf.Max(minThrowForce, maxThrowForce);
        maxChargeShakeAmplitude = Mathf.Max(0f, maxChargeShakeAmplitude);
        maxHoldHeightAbovePlayer = Mathf.Max(minHoldHeightAbovePlayer, maxHoldHeightAbovePlayer);
        holdDistance = Mathf.Max(minHoldDistanceFromPlayer, holdDistance);
        pushPullEngageRange = Mathf.Max(0.5f, pushPullEngageRange);
        pushPullHoldGap = Mathf.Max(0.8f, pushPullHoldGap);
        wallProbeSkin = Mathf.Max(0.01f, wallProbeSkin);
        airControllability = Mathf.Clamp01(airControllability);
        airAccelerationRate = Mathf.Max(0.1f, airAccelerationRate);

        if (Application.isPlaying && chargeHudRoot != null)
        {
            ApplyBarLayoutDimensions();
        }
    }

    void Update()
    {
        lookYawThisFrame = 0f;
        HandleFirstPersonLook();
        if (Time.deltaTime > 0f)
        {
            float yawRate = lookYawThisFrame / Time.deltaTime;
            smoothedYawRate = Mathf.Lerp(smoothedYawRate, yawRate, 1f - Mathf.Exp(-10f * Time.deltaTime));
        }

        groundColliders.RemoveWhere(c => c == null || !c.enabled);
        isGrounded = (groundColliders.Count > 0 || ProbeGround()) && (Time.time - lastJumpTime > 0.15f);

        if (!wasGrounded && isGrounded)
        {
            PlayLandParticles();
        }
        wasGrounded = isGrounded;

        // Inventory / crafting open: the mouse is for the UI, so the player stands still and ignores game keys.
        if (InventoryUI.AnyOpen)
        {
            isMovingInput = false;
            isSprinting = false;
            isCrouching = false;
            UpdateCrouchCollider();
            return;
        }

        float rawH = GameInput.GetAxisRaw("Horizontal");
        float rawV = GameInput.GetAxisRaw("Vertical");
        if (invertLeftRight) rawH = -rawH;
        if (invertForwardBack) rawV = -rawV;
        isMovingInput = Mathf.Abs(rawH) > 0.01f || Mathf.Abs(rawV) > 0.01f;

        bool crouchHeld =
            (crouchKey != KeyCode.None && GameInput.GetKey(crouchKey)) ||
            (altCrouchKey != KeyCode.None && GameInput.GetKey(altCrouchKey)) ||
            GameInput.GetKey(KeyCode.LeftControl) ||
            GameInput.GetKey(KeyCode.RightControl);

        isCrouching = crouchHeld && isGrounded && !IsSwimming;

        bool shiftHeld = GameInput.GetKey(KeyCode.LeftShift) || GameInput.GetKey(KeyCode.RightShift);
        isSprinting = shiftHeld && !isCrouching && pushedObject == null
                      && (SurvivalStats.Instance == null || SurvivalStats.Instance.CanSprint); // out of breath = walk

        if (GameInput.GetKeyDown(KeyCode.Space) && isGrounded && !isCrouching && !IsSwimming && pushedObject == null && !jumpQueued && rb != null
            && SurvivalStats.SpendJump())
        {
            jumpQueued = true;
            PlayerAudio.Jump();
        }

        if (GameInput.GetKeyDown(interactKey))
        {
            HandleInteractKeyDown();
        }

        if (GameInput.GetKeyDown(putDownItemKey) && !(putDownItemKey == CurrentChargeKey && heldObject != null))
        {
            if (heldObject != null && StoryItem.BlocksDrop(heldObject)) { } // story items (crafting book, camera) can't be dropped
            else
            // A spear throws with the right mouse, so G just drops it.
            if (heldObject != null && heldObject.holdInHand && !isChargingThrow) ReleaseHeldObject();
            else DropRightHandItem();
        }

        HandleRightClickPushPullOrCancel();
        HandleThrowCharging();
        UpdateCrouchCollider();
    }

    void HandleFirstPersonLook()
    {
        if (InventoryUI.AnyOpen) return;
        if (Cursor.lockState != CursorLockMode.Locked) return;

        // GameInput: the project uses the new Input System only, so UnityEngine.Input would throw.
        float mouseX = GameInput.GetAxis("Mouse X") * mouseSensitivity;

        playerYaw += mouseX;
        lookYawThisFrame += mouseX;
        Quaternion yawRot = Quaternion.Euler(0f, playerYaw, 0f);
        transform.rotation = yawRot;
        // The Rigidbody is interpolated, so physics owns the pose and ignores Transform-only changes:
        // without this the body (and the WASD direction) stays facing the old way while the camera turns.
        if (rb != null) rb.rotation = yawRot;
    }

    Camera GetActiveCamera()
    {
        if (fpCamera != null) return fpCamera;
        return Camera.main;
    }

    void PlayLandParticles()
    {
        if (landParticles != null)
        {
            landParticles.Play();
        }
    }

    void ReleaseHeldObject()
    {
        if (heldObject != null)
        {
            heldObject.Drop();
            heldObject = null;
        }

        isChargingThrow = false;
        throwCancelled = false;
        chargeNormalized = 0f;
        HideThrowChargeUI();

        if (roboAnimator != null && hasHoldParam)
        {
            roboAnimator.SetBool(resolvedHoldParam, false);
        }
    }

    void UpdateRoboAnimator(bool isMoving, bool isSprintingNow = false)
    {
        if (roboAnimator == null) return;

        if (hasCrouchParam)
        {
            roboAnimator.SetBool(resolvedCrouchParam, isCrouching && isGrounded);
        }

        if (hasHoldParam)
        {
            roboAnimator.SetBool(resolvedHoldParam, heldObject != null);
        }

        if (hasSpeedParam)
        {
            UpdateLocomotionParameters(isMoving, isSprintingNow);
        }
    }

    /// <summary>Feeds the humanoid locomotion Animator (idle / walk / sprint / turning / crouch / jump).</summary>
    void UpdateLocomotionParameters(bool isMoving, bool isSprintingNow)
    {
        float dt = Time.inFixedTimeStep ? Time.fixedDeltaTime : Time.deltaTime;
        roboAnimator.speed = 1f;

        // Speed: measured from the real horizontal velocity, so walls/slopes slow the animation too.
        Vector3 v = rb != null ? rb.linearVelocity : Vector3.zero;
        float horizontal = new Vector2(v.x, v.z).magnitude;
        float walk = Mathf.Max(0.01f, moveSpeed);
        float speed = isMoving ? Mathf.Clamp(horizontal / walk, 0f, 2f) : 0f;
        if (isMoving && isSprintingNow) speed = Mathf.Max(speed, 1.6f);
        if (isMoving && !isSprintingNow) speed = Mathf.Clamp(speed, 0.5f, 1f);
        if (isCrouching) speed = Mathf.Min(speed, 1f);
        roboAnimator.SetFloat(resolvedSpeedParam, speed, animatorDampTime, dt);

        // Turn: mouse turning plus a bit of A/D, only while actually moving.
        float turn = 0f;
        if (isMoving)
        {
            float h = GameInput.GetAxisRaw("Horizontal");
            if (invertLeftRight) h = -h;
            turn = Mathf.Clamp(smoothedYawRate / Mathf.Max(1f, fullTurnDegreesPerSecond) + h * strafeTurnAmount, -1f, 1f);
        }
        if (hasTurnParam) roboAnimator.SetFloat(resolvedTurnParam, turn, animatorDampTime * 1.5f, dt);

        if (hasGroundedParam) roboAnimator.SetBool(resolvedGroundedParam, isGrounded);
        if (hasSwimParam) roboAnimator.SetBool(resolvedSwimParam, IsSwimming);
        if (hasCrouchSpeedParam) roboAnimator.SetFloat(resolvedCrouchSpeedParam, isMoving ? 1f : 0f, animatorDampTime, dt);
    }

    SpearObject cachedSpear;
    LiftableObject cachedSpearOwner;

    /// <summary>The spear in hand, or null.</summary>
    SpearObject HeldSpear
    {
        get
        {
            if (heldObject != cachedSpearOwner)
            {
                cachedSpearOwner = heldObject;
                cachedSpear = heldObject != null ? heldObject.GetComponent<SpearObject>() : null;
            }
            return cachedSpear;
        }
    }

    /// <summary>Throw key for what is in hand: the spear uses its own (right mouse), stones Stone Throw Key, everything else Charge Throw Key.</summary>
    KeyCode CurrentChargeKey => HeldSpear != null ? HeldSpear.throwChargeKey : HeldStone ? stoneThrowKey : chargeThrowKey;

    LiftableObject cachedStoneOwner;
    bool cachedIsStone;

    /// <summary>A stone / rock is in hand (RockObject, or named Stone / Rock).</summary>
    bool HeldStone
    {
        get
        {
            if (heldObject != cachedStoneOwner)
            {
                cachedStoneOwner = heldObject;
                string n = heldObject != null ? heldObject.objectName.ToLowerInvariant() : "";
                cachedIsStone = heldObject != null && (heldObject.GetComponent<RockObject>() != null || n.Contains("stone") || n.Contains("rock"));
            }
            return cachedIsStone;
        }
    }

    void HandleRightClickPushPullOrCancel()
    {
        if (!GameInput.GetMouseButtonDown(1)) return;
        if (CurrentChargeKey == KeyCode.Mouse1) return; // right mouse is the spear's stab / throw

        if (isChargingThrow)
        {
            isChargingThrow = false;
            throwCancelled = true;
            chargeNormalized = 0f;
            HideThrowChargeUI();
            return;
        }

        // Right click with a meat / fish stick in hand: held over a campfire to cook (CookingSkewer does it).
        if (pushedObject == null && heldObject != null && heldObject.IsInHand && heldObject.GetComponent<CookingSkewer>() != null)
            return;

        // Right click with a coconut in hand: 1st = drink it, 2nd = eat the inside.
        if (pushedObject == null && heldObject != null && heldObject.IsInHand
            && heldObject.TryGetComponent(out CoconutObject coconut))
        {
            coconut.UseCarried();
            return;
        }

        if (pushedObject != null)
        {
            ReleasePushedObject();
            return;
        }

        LiftableObject candidate = FindHeavyPushCandidate();
        if (candidate != null)
        {
            if (heldObject != null)
            {
                ReleaseHeldObject();
            }

            candidate.BeginPushPull(gameObject);
            pushedObject = candidate;
            if (rb != null)
            {
                rb.linearVelocity = Vector3.zero;
            }
        }
    }

    LiftableObject FindHeavyPushCandidate()
    {
        Camera cam = GetActiveCamera();
        float maxCamDist = pushPullEngageRange + 6f;

        if (cam != null)
        {
            Ray camRay = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            RaycastHit[] camHits = Physics.RaycastAll(camRay, maxCamDist, ~0, QueryTriggerInteraction.Ignore);
            Array.Sort(camHits, (a, b) => a.distance.CompareTo(b.distance));

            for (int i = 0; i < camHits.Length; i++)
            {
                Transform hitTr = camHits[i].transform;
                if (hitTr == transform || hitTr.IsChildOf(transform)) continue;

                LiftableObject obj = hitTr.GetComponentInParent<LiftableObject>();
                if (obj != null)
                {
                    float distToPlayer = Vector3.Distance(transform.position, obj.transform.position);
                    if (obj.CanBePushedOrPulled() && distToPlayer <= pushPullEngageRange)
                    {
                        return obj;
                    }
                    break;
                }

                break;
            }
        }

        Vector3 origin = transform.position + Vector3.up * Mathf.Max(0.5f, shoulderPivotHeight * 0.75f);
        Vector3 flatForward = transform.forward;
        flatForward.y = 0f;
        if (flatForward.sqrMagnitude < 0.0001f) flatForward = Vector3.forward;
        flatForward.Normalize();

        Vector3[] candidateDirs = new Vector3[]
        {
            flatForward,
            -flatForward
        };

        for (int d = 0; d < candidateDirs.Length; d++)
        {
            Vector3 dir = candidateDirs[d];
            if (dir.sqrMagnitude < 0.0001f) continue;

            RaycastHit[] sphereHits = Physics.SphereCastAll(origin, 0.65f, dir, pushPullEngageRange, ~0, QueryTriggerInteraction.Ignore);
            Array.Sort(sphereHits, (a, b) => a.distance.CompareTo(b.distance));

            for (int i = 0; i < sphereHits.Length; i++)
            {
                Transform hitTr = sphereHits[i].transform;
                if (hitTr == transform || hitTr.IsChildOf(transform)) continue;

                LiftableObject obj = hitTr.GetComponentInParent<LiftableObject>();
                if (obj != null && obj.CanBePushedOrPulled())
                {
                    return obj;
                }
            }
        }

        Collider[] nearby = Physics.OverlapSphere(transform.position + Vector3.up * 0.8f, Mathf.Min(pushPullEngageRange, 3f), ~0, QueryTriggerInteraction.Ignore);
        LiftableObject closestHeavy = null;
        float bestDist = float.MaxValue;

        for (int i = 0; i < nearby.Length; i++)
        {
            Transform hitTr = nearby[i].transform;
            if (hitTr == transform || hitTr.IsChildOf(transform)) continue;

            LiftableObject obj = hitTr.GetComponentInParent<LiftableObject>();
            if (obj != null && obj.CanBePushedOrPulled())
            {
                float dist = Vector3.Distance(transform.position, obj.transform.position);
                if (dist < bestDist)
                {
                    bestDist = dist;
                    closestHeavy = obj;
                }
            }
        }

        return closestHeavy;
    }

    void ReleasePushedObject()
    {
        if (pushedObject != null)
        {
            pushedObject.EndPushPull();
            pushedObject = null;
        }
    }

    void HandleThrowCharging()
    {
        if (heldObject == null)
        {
            isChargingThrow = false;
            throwCancelled = false;
            chargeNormalized = 0f;
            HideThrowChargeUI();
            return;
        }

        KeyCode chargeKey = CurrentChargeKey;
        SpearObject spear = HeldSpear;

        // Spear: left click = stab (not while charging a throw, and not when the axe swings with left click).
        if (spear != null && !isChargingThrow && Cursor.lockState == CursorLockMode.Locked &&
            GameInput.GetKeyDown(spear.stabKey) && !(ViewModel != null && ViewModel.IsEquipped))
        {
            spear.TryStab(transform);
        }

        if (GameInput.GetKeyDown(chargeKey) && StoryItem.BlocksDrop(heldObject))
        {
            // story items (crafting book, camera) can't be thrown or dropped: no charging
        }
        else if (GameInput.GetKeyDown(chargeKey) && !(spear != null && spear.IsStabbing))
        {
            isChargingThrow = true;
            throwChargeStartTime = Time.time;
            throwCancelled = false;
            chargeNormalized = 0f;
            ShowThrowChargeUI();
        }

        if (isChargingThrow && GameInput.GetKey(chargeKey))
        {
            float chargeRate = 1f / Mathf.Max(0.1f, secondsToMaxCharge);
            chargeNormalized = Mathf.Clamp01(chargeNormalized + chargeRate * Time.deltaTime);
            UpdateThrowChargeUI(chargeNormalized);
        }
        heldObject.ThrowCharge = isChargingThrow ? chargeNormalized : 0f; // wind-up pose in the hand

        if (GameInput.GetKeyUp(chargeKey))
        {
            float releasePower = Mathf.Lerp(minThrowForce, maxThrowForce, chargeNormalized);
            if (spear != null && isChargingThrow && !throwCancelled && releasePower < spear.minForceToThrow)
            {
                // Quick click (not charged enough to throw): keep the spear in hand.
                isChargingThrow = false;
                chargeNormalized = 0f;
                heldObject.ThrowCharge = 0f;
                HideThrowChargeUI();
            }
            else if (isChargingThrow && !throwCancelled && Time.time - throwChargeStartTime < tapMaxSeconds && chargeKey != chargeThrowKey)
            {
                // quick right click with a stone: keep it in hand (G drops it)
                isChargingThrow = false;
                chargeNormalized = 0f;
                heldObject.ThrowCharge = 0f;
                HideThrowChargeUI();
            }
            else if (isChargingThrow && !throwCancelled && tapToDrop && Time.time - throwChargeStartTime < tapMaxSeconds)
            {
                ReleaseHeldObject(); // just a tap: let it fall
            }
            else if (isChargingThrow && !throwCancelled)
            {
                float power = Mathf.Lerp(minThrowForce, maxThrowForce, chargeNormalized);
                Vector3 throwDir = GetThrowDirection();
                LiftableObject toThrow = heldObject;
                heldObject = null;
                isChargingThrow = false;
                chargeNormalized = 0f;
                HideThrowChargeUI();
                toThrow.Throw(throwDir, power);
                SurvivalStats.SpendThrow();
            }
            else
            {
                isChargingThrow = false;
                throwCancelled = false;
                chargeNormalized = 0f;
                HideThrowChargeUI();
            }
        }
    }

    void EnsureThrowChargeUI()
    {
        if (chargeHudRoot != null) return;

        Canvas targetCanvas = FindFirstObjectByType<Canvas>();
        if (targetCanvas == null)
        {
            GameObject canvasObj = new GameObject("ThrowCharge_Canvas");
            targetCanvas = canvasObj.AddComponent<Canvas>();
            targetCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            targetCanvas.sortingOrder = 100;

            CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            canvasObj.AddComponent<GraphicRaycaster>();
        }

        chargeHudRoot = new GameObject("ThrowCharge_HUD");
        chargeHudRoot.transform.SetParent(targetCanvas.transform, false);

        hudContainerRect = chargeHudRoot.AddComponent<RectTransform>();
        hudContainerRect.anchorMin = new Vector2(0.5f, 0f);
        hudContainerRect.anchorMax = new Vector2(0.5f, 0f);
        hudContainerRect.pivot = new Vector2(0.5f, 0f);

        HorizontalLayoutGroup layout = chargeHudRoot.AddComponent<HorizontalLayoutGroup>();
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.spacing = 10f;
        layout.childControlWidth = false;
        layout.childControlHeight = false;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = false;

        GameObject emojiObj = new GameObject("FireEmoji_Left");
        emojiObj.transform.SetParent(hudContainerRect, false);
        fireEmojiText = emojiObj.AddComponent<Text>();
        fireEmojiText.text = "🔥";
        fireEmojiText.alignment = TextAnchor.MiddleCenter;
        fireEmojiText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (fireEmojiText.font == null)
        {
            fireEmojiText.font = Resources.GetBuiltinResource<Font>("Arial.ttf");
        }
        fireEmojiText.resizeTextForBestFit = true;
        fireEmojiText.resizeTextMinSize = 14;
        fireEmojiText.resizeTextMaxSize = 36;

        RectTransform emojiRect = emojiObj.GetComponent<RectTransform>();
        emojiRect.sizeDelta = new Vector2(36f, 36f);

        GameObject trackObj = new GameObject("ChargeBar_Track");
        trackObj.transform.SetParent(hudContainerRect, false);
        barTrackRect = trackObj.AddComponent<RectTransform>();

        Image trackBg = trackObj.AddComponent<Image>();
        trackBg.color = new Color(0.1f, 0.1f, 0.12f, 0.85f);

        GameObject fillObj = new GameObject("ChargeBar_Fill");
        fillObj.transform.SetParent(barTrackRect, false);
        barFillRect = fillObj.AddComponent<RectTransform>();
        barFillRect.anchorMin = new Vector2(0f, 0f);
        barFillRect.anchorMax = new Vector2(0f, 1f);
        barFillRect.pivot = new Vector2(0f, 0.5f);
        barFillRect.anchoredPosition = Vector2.zero;

        barFillImage = fillObj.AddComponent<Image>();
        barFillImage.color = new Color(1f, 0.55f, 0.1f, 1f);

        ApplyBarLayoutDimensions();
    }

    void ApplyBarLayoutDimensions()
    {
        if (hudContainerRect == null || barTrackRect == null || barFillRect == null) return;

        float emojiWidth = fireEmojiText != null ? fireEmojiText.rectTransform.sizeDelta.x + 10f : 0f;
        float totalWidth = visualBarLength + emojiWidth;
        float totalHeight = Mathf.Max(visualBarHeight, 36f);

        hudContainerRect.sizeDelta = new Vector2(totalWidth, totalHeight);
        hudBaseAnchoredPos = new Vector2(0f, barBottomMargin + HotbarHUD.TopIn(chargeHudRoot.GetComponentInParent<Canvas>()));   // above the hand slots
        hudContainerRect.anchoredPosition = hudBaseAnchoredPos;

        barTrackRect.sizeDelta = new Vector2(visualBarLength, visualBarHeight);
        barFillRect.sizeDelta = new Vector2(visualBarLength * chargeNormalized, visualBarHeight);
    }

    void ShowThrowChargeUI()
    {
        if (!showThrowChargeBar) { HideThrowChargeUI(); return; }
        EnsureThrowChargeUI();
        if (chargeHudRoot != null)
        {
            chargeHudRoot.SetActive(true);
            ApplyBarLayoutDimensions();
            UpdateThrowChargeUI(0f);
        }
    }

    void HideThrowChargeUI()
    {
        if (chargeHudRoot != null)
        {
            if (hudContainerRect != null)
            {
                hudContainerRect.anchoredPosition = hudBaseAnchoredPos;
            }
            chargeHudRoot.SetActive(false);
        }
    }

    void UpdateThrowChargeUI(float progress01)
    {
        if (chargeHudRoot == null || !chargeHudRoot.activeSelf) return;

        if (barFillRect != null)
        {
            barFillRect.sizeDelta = new Vector2(visualBarLength * progress01, visualBarHeight);
        }

        if (barFillImage != null)
        {
            Color lowColor = new Color(1f, 0.65f, 0.15f, 1f);
            Color maxColor = new Color(1f, 0.2f, 0.08f, 1f);
            barFillImage.color = Color.Lerp(lowColor, maxColor, progress01);
        }

        if (hudContainerRect != null)
        {
            float shakeOffsetX = 0f;
            if (progress01 >= 0.999f && maxChargeShakeAmplitude > 0f)
            {
                shakeOffsetX = Mathf.Sin(Time.time * maxChargeShakeFrequency) * maxChargeShakeAmplitude;
            }
            hudContainerRect.anchoredPosition = hudBaseAnchoredPos + new Vector2(shakeOffsetX, 0f);
        }
    }

    void HandleInteractKeyDown()
    {
        if (pushedObject != null)
        {
            ReleasePushedObject();
            return;
        }

        // F on a highlighted blueprint piece fills it, even while carrying something (a stick in hand is used up).
        {
            BuildingPlacer placer = BuildingPlacer.Instance;
            GhostSlot aimed = placer != null && !placer.IsPlacing ? placer.HoveredSlot : null;
            Camera aimCam = aimed == null ? GetActiveCamera() : null;
            if (aimCam != null)
                aimed = GhostSlot.FindAimed(aimCam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f)), placer != null ? placer.hintRange : 4f, transform);
            if (aimed != null) { aimed.Interact(this); return; }
        }

        // F while holding a coconut: put it in the inventory (Fresh / Empty Coconut).
        if (heldObject != null && inventory != null && heldObject.GetComponent<CoconutObject>() != null)
        {
            InventoryItemCounter counter = GetComponent<InventoryItemCounter>();
            if (counter == null) counter = FindAnyObjectByType<InventoryItemCounter>();
            if (inventory.MoveToBag(heldObject, counter)) return;
        }

        if (heldObject != null)
        {
            if (heldObject.holdInHand && !interactKeyDropsHandItem)
            {
                // like the axe: G lets go. With the inventory, F picks up another item (the held one is put away).
                if (inventory == null) return;
            }
            else
            {
                ReleaseHeldObject();
                return;
            }
        }

        Camera cam = GetActiveCamera();
        if (cam == null) return;

        IInteractable interactable = FindLookInteractable(cam, out bool found, out RaycastHit hit);
        if (interactable != null)
        {
            interactable.Interact(this);
            return;
        }

        // F on water in reach (nothing else targeted, or the water is in front of it): drink.
        PlayerWaterUse water = PlayerWaterUse.Instance;
        if (water != null)
        {
            Ray ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            bool waterFirst = WaterSource.Look(ray, water.reach, transform, out _, out float waterDist) != WaterSource.Kind.None
                              && (!found || waterDist <= hit.distance + 0.05f);
            if ((waterFirst || !found) && water.TryDrink()) return;
        }

        if (!found)
        {
            return;
        }

        KeyPickup key = hit.collider.GetComponentInParent<KeyPickup>();
        if (key != null && !key.IsCollected)
        {
            key.TryCollect(this);
            return;
        }

        DoorLockSlot lockSlot = hit.collider.GetComponentInParent<DoorLockSlot>();
        if (lockSlot != null && !lockSlot.IsUnlocked)
        {
            lockSlot.TryUnlockWithPlayer(this);
        }
    }

    /// <summary>What's under the crosshair: the nearest hit (found / hit) and the interactable F would use on it.</summary>
    IInteractable FindLookInteractable(Camera cam, out bool found, out RaycastHit hit)
    {
        Ray ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
        hit = default;
        found = false;
        float bestDist = float.MaxValue;
        foreach (RaycastHit h in Physics.RaycastAll(ray, interactRange, ~0, QueryTriggerInteraction.Collide))
        {
            if (h.collider.transform.IsChildOf(transform)) continue;
            if (h.collider.isTrigger && h.collider.GetComponent<SnapPoint>() != null) continue;   // a frame's roof aim target
            if (h.distance < bestDist) { bestDist = h.distance; hit = h; found = true; }
        }
        IInteractable interactable = found ? PreferredInteractable(hit.collider) : null;
        if (interactable == null)
        {
            // Thin things (an axe lying flat) are easy to miss with a single ray: also try a small sphere.
            interactable = FindInteractableNearRay(ray, found ? hit.distance + 0.5f : interactRange);
        }
        return interactable;
    }

    /// <summary>
    /// The object F would be used on right now (for the white highlight outline), or null.
    /// Same rules as pressing F; blueprint pieces have their own highlight and are left out.
    /// </summary>
    public GameObject LookTarget()
    {
        if (pushedObject != null) return null;
        if (heldObject != null && !(heldObject.holdInHand && !interactKeyDropsHandItem && inventory != null)) return null; // F would drop it
        Camera cam = GetActiveCamera();
        if (cam == null) return null;
        IInteractable interactable = FindLookInteractable(cam, out bool found, out RaycastHit hit);
        if (interactable is Component c && c != null) return c.gameObject;
        if (!found) return null;
        KeyPickup key = hit.collider.GetComponentInParent<KeyPickup>();
        if (key != null && !key.IsCollected) return key.gameObject;
        DoorLockSlot lockSlot = hit.collider.GetComponentInParent<DoorLockSlot>();
        if (lockSlot != null && !lockSlot.IsUnlocked) return lockSlot.gameObject;
        return null;
    }

    /// <summary>The camera the player looks through.</summary>
    public Camera ViewCamera => GetActiveCamera();

    /// <summary>
    /// What F does on this collider. An inventory item (food, ammo, nuts...) always goes into the inventory count,
    /// even if a Liftable Object was also added to it (that one would put it in the hand instead).
    /// </summary>
    static IInteractable PreferredInteractable(Collider c)
    {
        InventoryItemObject item = c.GetComponentInParent<InventoryItemObject>();
        if (item != null && item.isActiveAndEnabled) return item;
        // Rocks decide by size (small -> inventory, normal -> hand, big -> too big) before their Liftable Object.
        RockObject rock = c.GetComponentInParent<RockObject>();
        if (rock != null && rock.isActiveAndEnabled) return rock;
        // A walkie-talkie still locked by the radio quest answers F itself (shows why it can't be taken yet).
        WalkieTalkieItem walkie = c.GetComponentInParent<WalkieTalkieItem>();
        if (walkie != null && walkie.Locked) return walkie;
        return c.GetComponentInParent<IInteractable>();
    }

    IInteractable FindInteractableNearRay(Ray ray, float maxDistance)
    {
        RaycastHit[] hits = Physics.SphereCastAll(ray, 0.25f, Mathf.Min(maxDistance, interactRange), ~0, QueryTriggerInteraction.Collide);
        Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        foreach (RaycastHit h in hits)
        {
            if (h.collider.transform.IsChildOf(transform)) continue;
            IInteractable found = PreferredInteractable(h.collider);
            if (found != null) return found;
        }
        return null;
    }

    FirstPersonViewModel ViewModel
    {
        get
        {
            if (viewModel == null) viewModel = FindFirstObjectByType<FirstPersonViewModel>(FindObjectsInactive.Include);
            return viewModel;
        }
    }

    /// <summary>Picks up a world item (axe): it is shown in first-person view.</summary>
    public void EquipRightHand(HandHeldItem item)
    {
        if (item == null) return;
        if (ViewModel == null)
        {
            Debug.LogWarning("Cube_Player_Movement: no FirstPersonViewModel under the camera. Run Tools > The Last Expedition > Setup First-Person Axe.", this);
            return;
        }
        if (inventory != null)
        {
            if (heldObject != null && !heldObject.holdInHand) ReleaseHeldObject();
            inventory.TryPickUpAxe(item);
            return;
        }
        if (ViewModel.IsEquipped) return; // hands full: put down (G) first
        ViewModel.Equip(item);
    }

    // ---- used by PlayerInventory ----

    /// <summary>Picks a hand item up into the (empty) hand.</summary>
    public void TakeIntoHand(LiftableObject obj)
    {
        if (obj == null || heldObject != null) return;
        if (obj.CanBeLiftedByRay())
        {
            obj.PickUp(gameObject);
            heldObject = obj;
        }
    }

    /// <summary>Hides the item in hand: it stays held (on the camera) but disappears and the hand is free.</summary>
    public void StowHeldObject(LiftableObject obj)
    {
        if (obj == null) return;
        if (heldObject == obj)
        {
            heldObject = null;
            isChargingThrow = false;
            throwCancelled = false;
            chargeNormalized = 0f;
            obj.ThrowCharge = 0f;
            HideThrowChargeUI();
        }
        obj.gameObject.SetActive(false);
    }

    /// <summary>Shows a stowed item in hand again.</summary>
    public void TakeOutStowed(LiftableObject obj)
    {
        if (obj == null) return;
        if (heldObject != null && heldObject != obj) return;
        obj.gameObject.SetActive(true);
        heldObject = obj;
    }

    /// <summary>Drops the hand item currently held (used by the inventory window when an item is dragged out).</summary>
    public void DropHeldLiftable()
    {
        if (heldObject != null) ReleaseHeldObject();
    }

    /// <summary>Lets go of a box carried in front (not a hand item).</summary>
    public void ReleaseNonHandObject()
    {
        if (heldObject != null && !heldObject.holdInHand) ReleaseHeldObject();
    }

    public void DropRightHandItem()
    {
        if (ViewModel == null || !ViewModel.IsEquipped) return;
        ViewModel.Drop(rb != null ? rb.linearVelocity : Vector3.zero);
    }

    public void ToggleHoldObject(LiftableObject obj)
    {
        if (obj == null) return;

        if (pushedObject != null)
        {
            ReleasePushedObject();
        }

        if (heldObject == obj)
        {
            ReleaseHeldObject();
            return;
        }

        if (inventory != null && obj.holdInHand)
        {
            if (heldObject != null && !heldObject.holdInHand) ReleaseHeldObject();
            inventory.TryPickUp(obj);
            return;
        }

        if (heldObject != null)
        {
            // A box needs both hands: put the hand item away (it stays in the inventory) instead of dropping it.
            if (inventory != null && heldObject.holdInHand) inventory.PutAwayActive();
            else ReleaseHeldObject();
        }

        // One item at a time: the right hand already holds the axe.
        if (rightHandOnly && obj.holdInHand && ViewModel != null && ViewModel.IsEquipped) return;

        if (obj.CanBeLiftedByRay())
        {
            obj.PickUp(gameObject);
            heldObject = obj;
        }
    }

    Vector3 GetCrosshairHoldPoint()
    {
        Camera cam = GetActiveCamera();
        Vector3 playerPivot = cam != null ? cam.transform.position : transform.position + Vector3.up * shoulderPivotHeight;

        Vector3 aimDir;
        if (cam != null)
        {
            Ray camRay = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            Vector3 crosshairWorldTarget = camRay.origin + camRay.direction.normalized * (holdDistance + 3f);

            if (Physics.Raycast(camRay, out RaycastHit camHit, holdDistance + 5f, holdObstacleMask, QueryTriggerInteraction.Ignore))
            {
                if (camHit.transform != transform && !camHit.transform.IsChildOf(transform) &&
                    (heldObject == null || (camHit.transform != heldObject.transform && !camHit.transform.IsChildOf(heldObject.transform))))
                {
                    crosshairWorldTarget = camHit.point;
                }
            }

            aimDir = crosshairWorldTarget - playerPivot;
            if (aimDir.sqrMagnitude < 0.001f)
            {
                aimDir = camRay.direction;
            }
        }
        else
        {
            aimDir = transform.forward;
        }

        aimDir.Normalize();

        float maxReach = Mathf.Max(minHoldDistanceFromPlayer, holdDistance);
        float safeReach = maxReach;

        RaycastHit[] hits = Physics.RaycastAll(playerPivot, aimDir, maxReach, holdObstacleMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < hits.Length; i++)
        {
            Transform hitTr = hits[i].transform;
            if (hitTr == transform || hitTr.IsChildOf(transform)) continue;
            if (heldObject != null && (hitTr == heldObject.transform || hitTr.IsChildOf(heldObject.transform))) continue;

            float allowedDist = Mathf.Max(minHoldDistanceFromPlayer, hits[i].distance - 0.25f);
            if (allowedDist < safeReach)
            {
                safeReach = allowedDist;
            }
        }

        Vector3 point = playerPivot + aimDir * safeReach;

        float minY = transform.position.y + minHoldHeightAbovePlayer;
        float maxY = transform.position.y + maxHoldHeightAbovePlayer;
        point.y = Mathf.Clamp(point.y, minY, maxY);

        return point;
    }

    Vector3 GetThrowDirection()
    {
        Camera cam = GetActiveCamera();
        if (cam != null)
        {
            return cam.transform.forward.normalized;
        }
        return (transform.forward + Vector3.up * 0.12f).normalized;
    }

    public void CollectKey(int keyId)
    {
        bool isNew = collectedKeys.Add(keyId);
        if (isNew) KeyCollected?.Invoke(keyId);
    }

    public bool HasKey(int keyId)
    {
        return collectedKeys.Contains(keyId);
    }

    void UpdateCrouchCollider()
    {
        if (boxCol == null) return;
        if (CheckForNegativeScale()) return;

        float safeCrouchScale = Mathf.Clamp(Mathf.Abs(crouchColliderScaleY), 0.1f, 1f);
        float targetHeight = isCrouching
            ? standingColliderSize.y * safeCrouchScale
            : standingColliderSize.y;

        float bottomY = standingColliderCenter.y - (standingColliderSize.y * 0.5f);
        float targetCenterY = bottomY + (targetHeight * 0.5f);

        Vector3 targetSize = new Vector3(
            Mathf.Max(0.01f, standingColliderSize.x),
            Mathf.Max(0.01f, targetHeight),
            Mathf.Max(0.01f, standingColliderSize.z)
        );
        Vector3 targetCenter = new Vector3(standingColliderCenter.x, targetCenterY, standingColliderCenter.z);

        boxCol.size = Vector3.Lerp(boxCol.size, targetSize, Time.deltaTime * crouchTransitionSpeed);
        boxCol.center = Vector3.Lerp(boxCol.center, targetCenter, Time.deltaTime * crouchTransitionSpeed);
    }

    private Vector3 ApplyAirWallSlide(Vector3 desiredHorizontalDir)
    {
        if (!preventMidAirWallStick || isGrounded || desiredHorizontalDir.sqrMagnitude < 0.0001f)
        {
            return desiredHorizontalDir;
        }

        Vector3 flatDir = new Vector3(desiredHorizontalDir.x, 0f, desiredHorizontalDir.z);
        if (flatDir.sqrMagnitude < 0.0001f)
        {
            return Vector3.zero;
        }
        flatDir.Normalize();

        float castRadius = 0.25f;
        float castDist = wallProbeSkin + 0.15f;
        if (boxCol != null)
        {
            Vector3 worldExtents = Vector3.Scale(boxCol.size * 0.5f, transform.lossyScale);
            castRadius = Mathf.Max(0.1f, Mathf.Min(worldExtents.x, worldExtents.z) * 0.6f);
        }

        Vector3 origin = transform.position + Vector3.up * Mathf.Max(0.35f, shoulderPivotHeight * 0.65f);
        RaycastHit[] hits = Physics.SphereCastAll(origin, castRadius, flatDir, castDist, ~0, QueryTriggerInteraction.Ignore);

        for (int i = 0; i < hits.Length; i++)
        {
            Transform hitTr = hits[i].transform;
            if (hitTr == transform || hitTr.IsChildOf(transform)) continue;
            if (heldObject != null && (hitTr == heldObject.transform || hitTr.IsChildOf(heldObject.transform))) continue;

            Vector3 n = hits[i].normal;
            if (Mathf.Abs(n.y) < 0.35f)
            {
                Vector3 flatNormal = new Vector3(n.x, 0f, n.z);
                if (flatNormal.sqrMagnitude > 0.0001f)
                {
                    flatNormal.Normalize();
                    float intoWall = Vector3.Dot(flatDir, flatNormal);
                    if (intoWall < 0f)
                    {
                        Vector3 slid = Vector3.ProjectOnPlane(flatDir, flatNormal);
                        return slid.magnitude > 0.001f ? slid.normalized * flatDir.magnitude : Vector3.zero;
                    }
                }
            }
        }

        if (touchingVerticalWall && lastWallNormal.sqrMagnitude > 0.0001f)
        {
            float intoWall = Vector3.Dot(flatDir, lastWallNormal);
            if (intoWall < 0f)
            {
                Vector3 slid = Vector3.ProjectOnPlane(flatDir, lastWallNormal);
                return slid.magnitude > 0.001f ? slid.normalized * flatDir.magnitude : Vector3.zero;
            }
        }

        return desiredHorizontalDir;
    }

    private Vector3 ComputeHorizontalVelocity(Vector3 desiredHorizontalVel, float dt)
    {
        if (isGrounded)
        {
            return desiredHorizontalVel;
        }

        float control = Mathf.Clamp01(airControllability);
        Vector3 currentHorizontalVel = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z);

        if (control <= 0.0001f)
        {
            return currentHorizontalVel;
        }

        if (control >= 0.9999f)
        {
            return desiredHorizontalVel;
        }

        float effectiveRate = airAccelerationRate * control;
        return Vector3.MoveTowards(currentHorizontalVel, desiredHorizontalVel, effectiveRate * dt);
    }

    void FixedUpdate()
    {
        if (rb == null) return;

        // Re-check here too: collision callbacks from the last physics step may have dropped the ground contact.
        if (!isGrounded && !jumpQueued && Time.time - lastJumpTime > 0.15f && ProbeGround())
        {
            isGrounded = true;
        }

        float moveHorizontal = GameInput.GetAxisRaw("Horizontal");
        float moveVertical = GameInput.GetAxisRaw("Vertical");

        if (invertLeftRight) moveHorizontal = -moveHorizontal;
        if (invertForwardBack) moveVertical = -moveVertical;
        if (InventoryUI.AnyOpen) { moveHorizontal = 0f; moveVertical = 0f; }

        if (pushedObject != null)
        {
            if (!pushedObject.CanBePushedOrPulled() && !pushedObject.IsBeingPushed)
            {
                ReleasePushedObject();
            }
            else
            {
                rb.linearVelocity = new Vector3(0f, rb.linearVelocity.y, 0f);
                bool isPushMoving = Mathf.Abs(moveVertical) > 0.01f;
                pushedObject.StepPushPull(transform, moveVertical, moveHorizontal, pushPullHoldGap, pushPullFaceYawOffset, Time.fixedDeltaTime);
                UpdateRoboAnimator(isPushMoving, false);
                return;
            }
        }

        // Move relative to where the player is looking (mouse yaw), not the possibly stale physics pose.
        Quaternion lookYaw = Quaternion.Euler(0f, playerYaw, 0f);
        Vector3 forwardDir = lookYaw * Vector3.forward;
        Vector3 rightDir = lookYaw * Vector3.right;

        Vector3 moveDir = (forwardDir * moveVertical + rightDir * moveHorizontal).normalized;
        moveDir = ApplyAirWallSlide(moveDir);

        bool isMoving = moveDir.sqrMagnitude > 0.01f;
        bool isSprintingNow = isSprinting && isMoving;

        // Deep water: swimming takes over (no gravity, float at the surface, Space up, C/Ctrl dive).
        if (swimming != null)
        {
            bool menu = InventoryUI.AnyOpen;
            bool upHeld = !menu && GameInput.GetKey(KeyCode.Space);
            bool downHeld = !menu && ((crouchKey != KeyCode.None && GameInput.GetKey(crouchKey)) ||
                            (altCrouchKey != KeyCode.None && GameInput.GetKey(altCrouchKey)) ||
                            GameInput.GetKey(KeyCode.LeftControl) || GameInput.GetKey(KeyCode.RightControl));
            if (swimming.Step(moveDir, isSprintingNow, upHeld, downHeld, isGrounded, Time.fixedDeltaTime))
            {
                jumpQueued = false;
                rb.WakeUp();
                if (heldObject != null) heldObject.MoveTowardHoldPoint(GetCrosshairHoldPoint());
                UpdateRoboAnimator(isMoving, false);
                return;
            }
        }

        float currentSpeed;
        if (isCrouching)
        {
            currentSpeed = crouchMoveSpeed;
        }
        else if (isSprintingNow)
        {
            currentSpeed = moveSpeed * sprintSpeedMultiplier;
        }
        else
        {
            currentSpeed = moveSpeed;
        }

        float nextYVelocity = rb.linearVelocity.y;

        if (jumpQueued)
        {
            jumpQueued = false;
            lastJumpTime = Time.time;
            groundColliders.Clear();
            isGrounded = false;
            wasGrounded = false;
            isCrouching = false;

            rb.WakeUp();
            nextYVelocity = jumpForce;

            if (roboAnimator != null && hasJumpParam)
            {
                roboAnimator.SetTrigger(resolvedJumpParam);
            }
        }
        else if (isMoving)
        {
            rb.WakeUp();
        }

        Vector3 desiredHorizontalVel = new Vector3(moveDir.x * currentSpeed, 0f, moveDir.z * currentSpeed);
        Vector3 finalHorizontalVel = ComputeHorizontalVelocity(desiredHorizontalVel, Time.fixedDeltaTime);

        Vector3 newVelocity = new Vector3(finalHorizontalVel.x, nextYVelocity, finalHorizontalVel.z);

        // Slopes / stair ramps: walk along the surface instead of into it, and don't slide down when standing still.
        bool onSlope = false;
        if (isGrounded && Time.time - lastJumpTime > 0.2f && TryGetGroundNormal(out Vector3 groundNormal))
        {
            float slopeAngle = Vector3.Angle(groundNormal, Vector3.up);
            if (slopeAngle > 2f && slopeAngle <= maxWalkSlope)
            {
                onSlope = true;
                if (isMoving)
                {
                    Vector3 along = Vector3.ProjectOnPlane(finalHorizontalVel, groundNormal);
                    newVelocity = along.sqrMagnitude > 1e-6f ? along.normalized * finalHorizontalVel.magnitude : Vector3.zero;
                }
                else
                {
                    newVelocity = Vector3.zero;
                }
            }
        }
        // Step over small ledges / seams between colliders (stair-step style), and stay on the ground over small drops.
        bool recentlyJumped = Time.time - lastJumpTime < 0.3f;
        if (isMoving && !recentlyJumped && maxStepHeight > 0f)
        {
            if (isGrounded && TryStepUp(new Vector3(finalHorizontalVel.x, 0f, finalHorizontalVel.z), out float stepUp))
            {
                rb.position += Vector3.up * stepUp;
                if (newVelocity.y < 0f) newVelocity.y = 0f;
                isGrounded = true;
            }
            else if (snapDownToGround && !isGrounded && groundedLastStep && rb.linearVelocity.y <= 0.5f &&
                     TrySnapDown(out float drop))
            {
                rb.position += Vector3.down * drop;
                if (newVelocity.y < 0f) newVelocity.y = 0f;
                isGrounded = true;
            }
        }
        groundedLastStep = isGrounded;

        rb.linearVelocity = newVelocity;
        if (onSlope && rb.useGravity) rb.AddForce(-Physics.gravity, ForceMode.Acceleration); // gravity is what slides you down

        if (conveyorVelocity.sqrMagnitude > 0.0001f)
        {
            rb.linearVelocity += new Vector3(conveyorVelocity.x, 0f, conveyorVelocity.z);
            conveyorVelocity = Vector3.zero;
        }

        if (heldObject != null)
        {
            Vector3 desiredHoldPos = GetCrosshairHoldPoint();
            heldObject.MoveTowardHoldPoint(desiredHoldPos);
        }

        UpdateRoboAnimator(isMoving, isSprintingNow);
    }

    public void ApplyConveyorPush(Vector3 pushVelocity)
    {
        conveyorVelocity += new Vector3(pushVelocity.x, 0f, pushVelocity.z);
    }

    /// <summary>Sphere-casts down from the bottom of the body collider; true if walkable ground is just below the feet.</summary>
    bool ProbeGround()
    {
        float radius;
        Vector3 bottom;
        if (boxCol != null)
        {
            Vector3 scale = transform.lossyScale;
            Vector3 size = Vector3.Scale(boxCol.size, new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z)));
            radius = Mathf.Clamp(Mathf.Min(size.x, size.z) * 0.4f, 0.05f, 0.4f);
            bottom = transform.TransformPoint(boxCol.center - Vector3.up * (boxCol.size.y * 0.5f));
        }
        else
        {
            radius = 0.2f;
            bottom = transform.position;
        }

        const float lift = 0.1f;
        Vector3 origin = bottom + Vector3.up * (radius + lift);
        int count = Physics.SphereCastNonAlloc(origin, radius, Vector3.down, groundProbeHits,
            lift + groundProbeDistance, ~0, QueryTriggerInteraction.Ignore);

        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = groundProbeHits[i];
            Transform t = hit.collider.transform;
            if (t == transform || t.IsChildOf(transform)) continue;
            if (heldObject != null && (t == heldObject.transform || t.IsChildOf(heldObject.transform))) continue;
            if (hit.collider.attachedRigidbody == rb) continue;

            // distance 0 = the sphere already overlaps something at the feet: count it as standing on it.
            if (hit.distance <= 0f || hit.normal.y > 0.5f) return true;
        }
        return false;
    }

    /// <summary>Normal of the ground right under the feet (ray first, then the sphere probe's hit). False in the air.</summary>
    bool TryGetGroundNormal(out Vector3 normal)
    {
        normal = Vector3.up;
        Vector3 bottom = boxCol != null
            ? transform.TransformPoint(boxCol.center - Vector3.up * (boxCol.size.y * 0.5f))
            : transform.position;
        Vector3 origin = bottom + Vector3.up * 0.3f;
        int count = Physics.RaycastNonAlloc(origin, Vector3.down, groundProbeHits, 0.3f + groundProbeDistance + 0.35f,
            ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = groundProbeHits[i];
            Transform t = hit.collider.transform;
            if (t == transform || t.IsChildOf(transform)) continue;
            if (heldObject != null && (t == heldObject.transform || t.IsChildOf(heldObject.transform))) continue;
            if (hit.collider.attachedRigidbody == rb) continue;
            if (hit.distance < best && hit.normal.y > 0.17f) { best = hit.distance; normal = hit.normal; }
        }
        return best < float.MaxValue;
    }

    bool IsOwnCollider(Collider c)
    {
        if (c == null) return true;
        Transform t = c.transform;
        if (t == transform || t.IsChildOf(transform)) return true;
        if (heldObject != null && (t == heldObject.transform || t.IsChildOf(heldObject.transform))) return true;
        return c.attachedRigidbody == rb;
    }

    /// <summary>Body box in world space: feet point, half extents (x, z) and rotation.</summary>
    bool GetBodyBox(out Vector3 feet, out Vector3 half, out Quaternion rot)
    {
        rot = transform.rotation;
        if (boxCol == null) { feet = transform.position; half = new Vector3(0.3f, 0.9f, 0.3f); return false; }
        Vector3 s = transform.lossyScale;
        half = Vector3.Scale(boxCol.size * 0.5f, new Vector3(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z)));
        feet = transform.TransformPoint(boxCol.center - Vector3.up * (boxCol.size.y * 0.5f));
        return true;
    }

    readonly RaycastHit[] stepHits = new RaycastHit[16];
    readonly Collider[] stepOverlaps = new Collider[16];

    /// <summary>
    /// A ledge (or the edge of the next collider) up to Max Step Height in front of the feet, with a walkable top and
    /// room for the body above it: returns how far to lift the player.
    /// </summary>
    bool TryStepUp(Vector3 horizontalVel, out float lift)
    {
        lift = 0f;
        if (!GetBodyBox(out Vector3 feet, out Vector3 half, out Quaternion rot)) return false;
        float speed = horizontalVel.magnitude;
        if (speed < 0.05f) return false;
        Vector3 dir = horizontalVel / speed;
        float minWalkNormalY = Mathf.Cos(maxWalkSlope * Mathf.Deg2Rad);
        float castDist = speed * Time.fixedDeltaTime + 0.08f;

        // 1) something blocks the lower legs (not a walkable ramp)
        const float floorSkin = 0.008f; // low enough to catch 1-2 cm seams between colliders
        float lowH = (maxStepHeight - floorSkin) * 0.5f;
        Vector3 lowCenter = feet + Vector3.up * (floorSkin + lowH) - dir * 0.02f;
        Vector3 lowHalf = new Vector3(half.x * 0.9f, lowH, half.z * 0.9f);
        int n = Physics.BoxCastNonAlloc(lowCenter, lowHalf, dir, stepHits, rot, castDist, ~0, QueryTriggerInteraction.Ignore);
        bool blocked = false; Vector3 blockPoint = Vector3.zero; float blockDist = float.MaxValue;
        for (int i = 0; i < n; i++)
        {
            var h = stepHits[i];
            if (h.distance <= 0f || IsOwnCollider(h.collider)) continue;
            if (h.normal.y >= minWalkNormalY) continue; // a ramp / slope: the slope code walks along it
            if (h.distance < blockDist) { blockDist = h.distance; blockPoint = h.point; blocked = true; }
        }
        if (!blocked) return false;

        // 2) find the top of the step just past the blocking edge
        float best = float.MinValue;
        Vector3 probeXZ = blockPoint + dir * 0.06f;
        Vector3 rayOrigin = new Vector3(probeXZ.x, feet.y + maxStepHeight + 0.05f, probeXZ.z);
        n = Physics.RaycastNonAlloc(rayOrigin, Vector3.down, stepHits, maxStepHeight + 0.05f, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var h = stepHits[i];
            if (h.distance <= 0f || IsOwnCollider(h.collider) || h.normal.y < minWalkNormalY) continue;
            best = Mathf.Max(best, h.point.y);
        }
        if (best == float.MinValue) return false;
        float stepH = best - feet.y;
        if (stepH < 0.005f || stepH > maxStepHeight) return false;

        // 3) room for the whole body on top of the step
        Vector3 bodyCenter = feet + Vector3.up * (half.y + stepH + 0.02f) + dir * Mathf.Min(castDist, 0.1f);
        Vector3 bodyHalf = new Vector3(half.x * 0.9f, half.y - 0.03f, half.z * 0.9f);
        n = Physics.OverlapBoxNonAlloc(bodyCenter, bodyHalf, stepOverlaps, rot, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
            if (!IsOwnCollider(stepOverlaps[i])) return false;

        lift = stepH + 0.01f;
        return true;
    }

    /// <summary>Ground a little below the feet (walking off a small ledge / seam): returns how far to drop.</summary>
    bool TrySnapDown(out float drop)
    {
        drop = 0f;
        if (!GetBodyBox(out Vector3 feet, out Vector3 half, out Quaternion rot)) return false;
        float minWalkNormalY = Mathf.Cos(maxWalkSlope * Mathf.Deg2Rad);
        Vector3 center = feet + Vector3.up * 0.1f;
        Vector3 thin = new Vector3(half.x * 0.8f, 0.02f, half.z * 0.8f);
        int n = Physics.BoxCastNonAlloc(center, thin, Vector3.down, stepHits, rot, maxStepHeight + 0.1f, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        for (int i = 0; i < n; i++)
        {
            var h = stepHits[i];
            if (h.distance <= 0f || IsOwnCollider(h.collider) || h.normal.y < minWalkNormalY) continue;
            best = Mathf.Min(best, h.distance);
        }
        if (best == float.MaxValue) return false;
        drop = best - 0.08f + 0.005f; // box bottom starts 0.08 above the feet; stop just above the ground
        return drop > 0.02f && drop <= maxStepHeight;
    }

    void UpdateGroundContact(Collision collision)
    {
        bool touchingFloor = false;
        bool foundWall = false;
        Vector3 bestWallNormal = Vector3.zero;

        for (int i = 0; i < collision.contactCount; i++)
        {
            Vector3 normal = collision.GetContact(i).normal;
            float normalY = normal.y;

            if (normalY > 0.5f)
            {
                touchingFloor = true;
            }
            else if (Mathf.Abs(normalY) < 0.35f)
            {
                foundWall = true;
                Vector3 flatN = new Vector3(normal.x, 0f, normal.z);
                if (flatN.sqrMagnitude > 0.0001f)
                {
                    bestWallNormal = flatN.normalized;
                }
            }
            else if (normalY < -0.5f && Time.time - lastJumpTime < 0.35f && Time.time - lastCeilingLogTime > 0.5f)
            {
                lastCeilingLogTime = Time.time;
                Debug.LogWarning(
                    $"Jump blocked from above by '{collision.collider.name}'! " +
                    "Remove extra colliders on child body parts or move the overhead collider higher."
                );
            }
        }

        if (foundWall && !touchingFloor)
        {
            touchingVerticalWall = true;
            if (bestWallNormal.sqrMagnitude > 0.0001f)
            {
                lastWallNormal = bestWallNormal;
            }
        }
        else if (touchingFloor)
        {
            touchingVerticalWall = false;
        }

        if (Time.time - lastJumpTime <= 0.15f) return;

        if (touchingFloor)
        {
            groundColliders.Add(collision.collider);
            isGrounded = true;
        }
        else
        {
            groundColliders.Remove(collision.collider);
        }
    }

    void OnCollisionEnter(Collision collision)
    {
        UpdateGroundContact(collision);
    }

    void OnCollisionStay(Collision collision)
    {
        UpdateGroundContact(collision);
    }

    void OnCollisionExit(Collision collision)
    {
        groundColliders.Remove(collision.collider);
        touchingVerticalWall = false;
    }
}

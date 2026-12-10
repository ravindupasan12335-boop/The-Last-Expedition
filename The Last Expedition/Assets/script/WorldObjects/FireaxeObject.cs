using UnityEngine;

/// <summary>
/// BRANCH: a fire axe. A world object version of the main first-person axe (FirstPersonViewModel):
///   F picks it up into your hand, left click swings it (wind-up -> strike -> back), the strike chops trees /
///   hits WorldObjects and pushes rigidbodies, it bobs while walking / running, dips when crouching.
///   Tap G drops it, hold G throws it (Liftable Object).
/// All swing / bob numbers are the same as on the main axe (Main Camera > ViewModel > First Person View Model),
/// so you can copy values across. Hand position / angle / sway / grip are on the Liftable Object script.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(LiftableObject))]
public class FireaxeObject : WorldObject
{
    [Header("Fire Axe: Pose (only this axe, edit live in Play mode)")]
    [Tooltip("Where the fire axe sits in view (camera space: x right, y up, z forward). Only the fire axe uses this.")]
    public Vector3 holdPosition = new Vector3(0.2f, -0.17f, 0.55f);
    [Tooltip("Fire axe angle in view (degrees).")]
    public Vector3 holdEuler = new Vector3(30f, -10f, -35f);
    [Tooltip("Size in hand: 1 = normal, 2 = twice as big, 0.5 = half.")]
    [Min(0.01f)] public float handScale = 1f;
    [Tooltip("Shrink it in hand so its biggest side is at most this many metres (0 = keep its real size).")]
    [Min(0f)] public float maxSizeInHand = 0f;
    [Tooltip("Pulled back by this much at full throw charge (holding G), camera space.")]
    public Vector3 chargePullBack = new Vector3(0.06f, 0.08f, -0.18f);
    [Tooltip("Extra angle at full throw charge (degrees).")]
    public Vector3 chargePullBackEuler = new Vector3(-25f, 0f, 0f);
    [Tooltip("Where the character's wrist grabs the fire axe (metres from the axe's centre, in the axe's rotation).")]
    public Vector3 gripPosition = new Vector3(0.03f, -0.07f, -0.08f);
    [Tooltip("Hand rotation on the fire axe (degrees).")]
    public Vector3 gripRotation = new Vector3(0f, 0f, 90f);
    [Tooltip("Where the elbow points while holding the fire axe (camera space).")]
    public Vector3 elbowHint = new Vector3(0.45f, -0.45f, 0.05f);
    [Tooltip("Fist around the handle (degrees per joint: base, middle, tip).")]
    public Vector3 fingerCurl = new Vector3(60f, 80f, 55f);
    public Vector3 thumbCurl = new Vector3(15f, 30f, 35f);
    [Tooltip("How much the IK arm pose wins over the animation (1 = IK only).")]
    [Range(0f, 1f)] public float armIKWeight = 1f;

    [Header("Fire Axe: Swing (left mouse)")]
    public float swingDuration = 0.5f;
    [Tooltip("Keep swinging (and hitting) while the left mouse button is held. Let go = the current swing finishes and the arm comes back.")]
    public bool holdToKeepSwinging = true;
    [Tooltip("Pause between swings while holding (seconds). 0 = the next swing starts right away.")]
    [Min(0f)] public float delayBetweenSwings = 0f;
    [Tooltip("Fraction of the swing spent winding up (0-1).")]
    [Range(0.05f, 0.9f)] public float windUpPortion = 0.3f;
    [Tooltip("Fraction of the swing at which the strike ends (must be after the wind-up).")]
    [Range(0.1f, 0.95f)] public float strikeEndPortion = 0.5f;
    [Tooltip("Point during the strike (0-1) when the hit is checked.")]
    [Range(0f, 1f)] public float hitMoment = 0.6f;
    [Tooltip("Wind-up angle (degrees, in the axe's own space, like the main axe).")]
    public Vector3 windUpEuler = new Vector3(-35f, 15f, 10f);
    [Tooltip("Wind-up position offset (camera space).")]
    public Vector3 windUpOffset = new Vector3(0.05f, 0.08f, -0.05f);
    [Tooltip("Strike angle (degrees, in the axe's own space).")]
    public Vector3 strikeEuler = new Vector3(75f, -25f, -15f);
    [Tooltip("Strike position offset (camera space).")]
    public Vector3 strikeOffset = new Vector3(-0.12f, -0.12f, 0.15f);

    [Header("Fire Axe: Hit")]
    public float swingRange = 2.2f;
    public float swingHitRadius = 0.15f;
    [Tooltip("Push given to rigidbodies hit by the swing.")]
    public float swingForce = 6f;
    public LayerMask swingHitMask = ~0;
    [Tooltip("Hits dealt to a WorldObject per swing (a tree with Hits To Break 5 falls after 5 / this swings).")]
    [Min(1)] public int hitsPerSwing = 1;
    [Tooltip("Damage one swing does to a palm tree (random between min and max, both included). Only the fire axe chops palms.")]
    public int minTreeDamage = 40;
    public int maxTreeDamage = 50;
    [Tooltip("Played when the swing starts.")]
    public AudioClip swingSound;
    [Tooltip("Played when the swing hits something.")]
    public AudioClip swingHitSound;
    [Tooltip("Spawned where the swing hits (e.g. wood chips).")]
    public GameObject swingHitEffect;

    [Header("Fire Axe: Bob (moving)")]
    public float bobFrequency = 9f;
    public float bobHorizontal = 0.012f;
    public float bobVertical = 0.018f;
    public float sprintBobMultiplier = 1.6f;
    public float crouchBobMultiplier = 0.6f;
    public float bobSmooth = 10f;

    [Header("Fire Axe: Crouch / Air")]
    public float crouchDip = 0.03f;
    public float airLift = 0.02f;

    LiftableObject liftable;
    Cube_Player_Movement player;
    Camera cam;
    float swingT = -1f;
    bool hitDone;
    Vector3 bobOffset;
    float bobTime;

    public bool IsSwinging => swingT >= 0f;
    /// <summary>Goes up by one every time a swing starts (used to replay the swing animation on every swing).</summary>
    public int SwingCount { get; private set; }
    float lastSwingEnd = -10f;

    /// <summary>Click = swing; holding the button = keep swinging (after Delay Between Swings).</summary>
    bool WantsSwing()
    {
        if (GameInput.GetMouseButtonDown(0)) return true;
        return holdToKeepSwinging && GameInput.GetMouseButton(0) && Time.time - lastSwingEnd >= delayBetweenSwings;
    }
    /// <summary>0..1 through the current swing (0 when not swinging).</summary>
    public float SwingProgress => IsSwinging ? Mathf.Clamp01(swingT) : 0f;

    protected virtual void Reset()
    {
        displayName = "Fire Axe";
        breakable = false;
        hitShakeAngle = 0f;
        paintRandomTilt = 0f;
        paintScaleRange = Vector2.one;
        paintSpacing = 1.5f;
        if (TryGetComponent(out LiftableObject l))
        {
            l.weight = 2.5f;
            l.holdInHand = true;
            l.maxSizeInHand = 0f;                                  // real size in hand
            l.handPosition = new Vector3(0.2f, -0.17f, 0.55f);     // same rest pose as the main axe
            l.handEuler = new Vector3(30f, -10f, -35f);
        }
    }

    protected virtual void Awake()
    {
        liftable = GetComponent<LiftableObject>();
        ApplyPose();
    }

    protected virtual void OnValidate()
    {
        if (liftable == null) liftable = GetComponent<LiftableObject>();
        ApplyPose();
    }

    /// <summary>Copies this fire axe's own pose into its Liftable Object (so nothing shared is used or changed).</summary>
    void ApplyPose()
    {
        if (liftable == null) return;
        liftable.holdInHand = true;
        liftable.handPosition = holdPosition;
        liftable.handEuler = holdEuler;
        liftable.handScale = handScale;
        liftable.maxSizeInHand = maxSizeInHand;
        liftable.chargePullBack = chargePullBack;
        liftable.chargePullBackEuler = chargePullBackEuler;
        liftable.useOwnGrip = true;
        liftable.gripPositionOffset = gripPosition;
        liftable.gripRotationOffset = gripRotation;
        liftable.useOwnArmPose = true;
        liftable.ownElbowHint = elbowHint;
        liftable.ownFingerCurl = fingerCurl;
        liftable.ownThumbCurl = thumbCurl;
        liftable.ownArmIKWeight = armIKWeight;
    }

    protected virtual void Update()
    {
        bool inHand = liftable != null && liftable.IsInHand;
        if (!inHand)
        {
            swingT = -1f;
            bobOffset = Vector3.zero;
            bobTime = 0f;
            if (liftable != null) { liftable.AttackOffset = Vector3.zero; liftable.AttackEuler = Vector3.zero; }
            return;
        }
        if (player == null) player = FindFirstObjectByType<Cube_Player_Movement>();
        if (cam == null) cam = transform.GetComponentInParent<Camera>();
        if (cam == null) cam = Camera.main;
        float dt = Time.deltaTime;

        // Start a swing (not while flying into the hand or charging a throw).
        bool cursorLocked = Cursor.lockState == CursorLockMode.Locked;
        if (cursorLocked && !IsSwinging && liftable.IsSettledInHand && liftable.ThrowCharge <= 0f && WantsSwing() && (GetType() == typeof(FireaxeObject) ? SurvivalStats.SpendHeavyAttack() : SurvivalStats.SpendAttack()))
        {
            swingT = 0f;
            hitDone = false;
            SwingCount++;
            PlaySound(swingSound, transform.position);
            ToolAudio.Swing(this); // axe / machete whoosh (not hand tools)
            if (!(this is ToolObject)) PlayerAudio.Effort(); // axes and machetes grunt, hand tools don't
        }

        // Bob while moving on the ground (same as the main axe).
        bool grounded = player == null || player.IsGrounded;
        bool moving = player != null && player.IsMovingInput && grounded;
        Vector3 targetBob = Vector3.zero;
        if (moving)
        {
            float speed = player.IsSprinting ? sprintBobMultiplier : (player.IsCrouching ? crouchBobMultiplier : 1f);
            bobTime += dt * bobFrequency * speed;
            targetBob = new Vector3(Mathf.Sin(bobTime) * bobHorizontal * speed, -Mathf.Abs(Mathf.Cos(bobTime)) * bobVertical * speed, 0f);
        }
        else bobTime = 0f;
        if (player != null && player.IsCrouching) targetBob.y -= crouchDip;
        if (!grounded) targetBob.y += airLift;
        bobOffset = Vector3.Lerp(bobOffset, targetBob, 1f - Mathf.Exp(-bobSmooth * dt));

        // Swing: advance time, ask the motion for this moment's pose, hit once when it says so.
        Quaternion swingCam = Quaternion.identity;
        Vector3 swingOffset = Vector3.zero;
        if (IsSwinging)
        {
            swingT += dt / Mathf.Max(0.1f, swingDuration);
            if (swingT >= 1f) { swingT = -1f; lastSwingEnd = Time.time; }
            else
            {
                bool hitNow = EvaluateSwing(swingT, out swingCam, out swingOffset);
                if (hitNow && !hitDone) { hitDone = true; DoHit(); }
            }
        }
        liftable.AttackOffset = bobOffset + swingOffset;
        liftable.AttackEuler = swingCam.eulerAngles;
    }

    /// <summary>
    /// The swing motion at time t (0..1): rotation in camera space, position offset in camera space.
    /// Return true from the moment the hit should happen. Override for other motions (hammering, screwing...).
    /// Default: the main axe's chop (rest -> wind up -> strike -> back to rest).
    /// </summary>
    protected virtual bool EvaluateSwing(float t, out Quaternion cameraRotation, out Vector3 offset)
    {
        float windEnd = Mathf.Clamp(windUpPortion, 0.05f, 0.9f);
        float strikeEnd = Mathf.Clamp(strikeEndPortion, windEnd + 0.01f, 0.99f);
        Vector3 swingEuler;
        bool hit = false;
        if (t < windEnd)
        {
            float k = Smooth(t / windEnd);
            swingEuler = windUpEuler * k; offset = windUpOffset * k;
        }
        else if (t < strikeEnd)
        {
            float k = Smooth((t - windEnd) / (strikeEnd - windEnd));
            swingEuler = Vector3.Lerp(windUpEuler, strikeEuler, k); offset = Vector3.Lerp(windUpOffset, strikeOffset, k);
            hit = k >= hitMoment;
        }
        else
        {
            float k = Smooth((t - strikeEnd) / (1f - strikeEnd));
            swingEuler = Vector3.Lerp(strikeEuler, Vector3.zero, k); offset = Vector3.Lerp(strikeOffset, Vector3.zero, k);
            hit = true;
        }

        // Liftable Object applies AttackEuler in camera space before Hand Euler; the main axe's swing angles are in
        // the axe's own space (after its rest angle). Convert so the same numbers give the same motion.
        Quaternion hand = Quaternion.Euler(holdEuler);
        cameraRotation = hand * Quaternion.Euler(swingEuler) * Quaternion.Inverse(hand);
        return hit;
    }

    // Quintic "smootherstep" (same as the main axe): no snap between swing phases.
    protected static float Smooth(float x)
    {
        x = Mathf.Clamp01(x);
        return x * x * x * (x * (x * 6f - 15f) + 10f);
    }

    void DoHit()
    {
        // Through the crosshair: exactly what it points at, else the closest thing near it.
        Ray ray = WeaponAim.CrosshairRay(player, cam != null ? cam.transform : transform);
        RaycastHit[] hits = WeaponAim.Cast(ray, swingHitRadius, swingRange, swingHitMask, transform, player != null ? player.transform : null);
        foreach (RaycastHit h in hits)
        {
            if (player != null && h.transform.IsChildOf(player.transform)) continue;
            if (h.transform.IsChildOf(transform)) continue; // not the fire axe itself
            if (h.rigidbody != null && !h.rigidbody.isKinematic)
            {
                h.rigidbody.AddForceAtPosition(ray.direction * swingForce, h.point, ForceMode.Impulse);
            }

            PlaySound(swingHitSound, h.point);
            SpawnEffect(swingHitEffect, h.point, -h.normal);
            WoodChopFX.AxeHit(h, ray.origin, ray.direction); // wood chips and sawdust when it's a tree
            HitFX.MeleeHit(h, ray.origin, ray.direction); // blood, sparks or dust: what it hit
            ItemDurability.Wear(gameObject);   // one use (crafted tools break after their recipe's Durability)

            HarvestablePalmTree tree = ChopsPalmTrees ? h.collider.GetComponentInParent<HarvestablePalmTree>() : null;
            if (tree != null)
            {
                tree.TakeAxeDamage(Random.Range(minTreeDamage, maxTreeDamage + 1));
                break;
            }

            ItemDurability.BeginHit(gameObject);   // animals take this item's Attack Power
            WorldObject target = h.collider.GetComponentInParent<WorldObject>();
            WorldObject.SetHitSource(WorldObject.HitSource.Swing);
            if (target != null) target.Hit(h.point, -h.normal, hitsPerSwing);
            else h.collider.SendMessageUpwards("OnAxeHit", h, SendMessageOptions.DontRequireReceiver); // anything else that reacts to the axe
            break;
        }
    }

    /// <summary>Only the fire axe itself chops palm trees; tools and the machete built on this script don't.</summary>
    protected virtual bool ChopsPalmTrees => CanChopTrees;

    /// <summary>Damages trees: the fire axe and the machete (not the hammer / wrench / screwdriver... tools).</summary>
    public bool CanChopTrees => !(this is ToolObject);

    protected virtual void OnDisable()
    {
        if (liftable != null) { liftable.AttackOffset = Vector3.zero; liftable.AttackEuler = Vector3.zero; }
    }
}

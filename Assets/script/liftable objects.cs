using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class LiftableObject : MonoBehaviour, IInteractable
{
    [Header("Object")]
    [Tooltip("Name of this object (shown in the Inspector; kept the same as the Display Name on its object script).")]
    public string objectName = "Object";

    [Header("Item Stats (attack power + durability)")]
    [Tooltip("Damage this item does to animals per hit (swing, stab or throw). 0 = the animal's own default damage for that kind of hit.")]
    [Min(0f)] public float attackPower = 0f;
    [Tooltip("How many hits it lasts before it breaks (each swing / stab / thrown hit that lands uses one). 0 = never breaks.")]
    [Min(0)] public int maxDurability = 0;
    [Tooltip("Hits left. -1 = full (Max Durability) when it first appears. Shown on the item in the hotbar and the backpack.")]
    public int durability = -1;

    public bool HasDurability => maxDurability > 0;
    public float DurabilityFraction => HasDurability ? Mathf.Clamp01((float)durability / maxDurability) : 1f;
    public string DurabilityText => HasDurability ? $"{Mathf.Max(0, durability)}/{maxDurability}" : "";

    /// <summary>Sets a new durability (e.g. from a crafting recipe) and makes it full.</summary>
    public void SetDurability(int max) { maxDurability = Mathf.Max(0, max); durability = maxDurability; }

    [Header("Weight & Ray Lift Limit")]
    public float weight = 2f;
    public float maxRayLiftWeight = 12f;

    [Header("Hold & Throw Tuning")]
    [Tooltip("Higher = snappier follow. Automatically scaled down for heavier objects.")]
    public float baseFollowSpeed = 14f;
    public float minWeightFactor = 0.25f;

    [Header("Heavy Push / Pull Tuning")]
    [Tooltip("Base speed when pushing forward or pulling backward.")]
    public float pushPullSpeed = 4.5f;
    [Tooltip("Degrees per second when rotating around the box's Y axis.")]
    public float pushTurnSpeed = 85f;
    [Tooltip("Minimum multiplier applied to push/pull and turn speed for very heavy boxes.")]
    public float minHeavyMoveFactor = 0.35f;
    [Tooltip("Layers treated as walls/obstacles that block the player from orbiting into them.")]
    public LayerMask orbitObstacleMask = ~0;

    [Header("Hold In Hand (like the axe)")]
    [Tooltip("On = F brings the object into your hand in front of the camera (like the axe), G throws it from there. Off = it floats in front of you (old ray-lift).")]
    public bool holdInHand = false;
    [Tooltip("Where it sits in view, relative to the camera (x right, y up, z forward).")]
    public Vector3 handPosition = new Vector3(0.22f, -0.22f, 0.5f);
    [Tooltip("Where it sits while the axe is also equipped (left hand).")]
    public Vector3 handPositionWithAxe = new Vector3(-0.24f, -0.22f, 0.5f);
    [Tooltip("Angle in hand (degrees, relative to the camera).")]
    public Vector3 handEuler = new Vector3(10f, 20f, 0f);
    [Tooltip("Shrink it in hand so its biggest side is at most this many metres (0 = keep its size). Back to normal size when thrown/dropped.")]
    public float maxSizeInHand = 0.3f;
    [Tooltip("Scale in hand: 1 = normal, 2 = twice as big, 0.5 = half. Applied on top of Max Size In Hand. Changes live while held.")]
    [Min(0.01f)] public float handScale = 1f;
    [Tooltip("On = the character's hand grabs it with the grip below instead of the default on Firstperson Arm IK.")]
    public bool useOwnGrip = false;
    [Tooltip("Wrist position relative to the object's centre (metres, in its rotation). Right hand; left hand mirrors X.")]
    public Vector3 gripPositionOffset = new Vector3(0.03f, -0.07f, -0.08f);
    [Tooltip("Hand rotation relative to the object (degrees). Right hand; left hand mirrors it.")]
    public Vector3 gripRotationOffset = new Vector3(0f, 0f, 90f);
    [Tooltip("On = the arm uses this object's own elbow / finger / weight values below instead of the shared ones on Firstperson Arm IK.")]
    public bool useOwnArmPose = false;
    [Tooltip("Where the elbow points while holding this object (camera space). Right hand; left hand mirrors X.")]
    public Vector3 ownElbowHint = new Vector3(0.45f, -0.5f, 0.05f);
    [Tooltip("Finger curl around this object (degrees per joint: base, middle, tip).")]
    public Vector3 ownFingerCurl = new Vector3(35f, 45f, 30f);
    public Vector3 ownThumbCurl = new Vector3(10f, 20f, 20f);
    [Tooltip("How much the IK arm pose wins over the animation for this object (1 = IK only).")]
    [Range(0f, 1f)] public float ownArmIKWeight = 1f;
    [Tooltip("While charging a throw (holding G) the object is pulled back by this much at full charge (camera space).")]
    public Vector3 chargePullBack = new Vector3(0.06f, 0.08f, -0.18f);
    [Tooltip("Extra angle at full charge (degrees).")]
    public Vector3 chargePullBackEuler = new Vector3(-25f, 0f, 0f);
    [Header("Hand Sway (rock lags and swings when the camera turns)")]
    [Tooltip("Degrees the object tilts per (degree/second) of camera turn. 0 = no sway.")]
    public float swayRotation = 0.03f;
    [Tooltip("Metres the object lags per (degree/second) of camera turn.")]
    public float swayPosition = 0.0002f;
    [Tooltip("How much turning left/right also rolls the object.")]
    public float swayRoll = 0.6f;
    [Tooltip("Max sway angle (degrees).")]
    public float maxSwayAngle = 15f;
    [Tooltip("Max lag distance (metres).")]
    public float maxSwayDistance = 0.06f;
    [Tooltip("Spring strength pulling it back to the hand. Higher = snappier.")]
    public float swaySpring = 120f;
    [Tooltip("Spring damping. Low = it swings back and forth (overshoots) longer, high = no swinging.")]
    public float swayDamping = 9f;
    [Tooltip("Seconds it takes to fly from the ground into your hand.")]
    public float pickUpDuration = 0.25f;
    [Tooltip("Draw it with the axe's overlay camera (ViewModel layer) so it never pokes into walls.")]
    public bool drawOnViewModelLayer = true;
    [Tooltip("Use continuous collision for this long after a throw / drop so a fast object can't pass through thin ground or walls.")]
    public float continuousCollisionTime = 3f;
    [Tooltip("Layers the release point is checked against, so it is never let go inside the ground or a wall.")]
    public LayerMask releaseBlockMask = ~0;
    [Tooltip("Seconds after a throw before it can bump into the player again.")]
    public float ignorePlayerAfterThrow = 0.4f;

    [Header("Fall Rescue (never lose a dropped item)")]
    [Tooltip("If it falls through the ground (thin ground mesh, inside a wall...), put it back on the ground where it was let go.")]
    public bool rescueIfFallen = true;
    [Tooltip("Rescued once it is this many metres below where it was let go / last rested.")]
    [Min(1f)] public float fallRescueDistance = 15f;

    private Rigidbody rb;
    private bool isHeld = false;
    private bool isBeingPushed = false;

    private float originalDrag;
    private float originalAngularDrag;
    private bool originalUseGravity;
    private RigidbodyInterpolation originalInterpolation;
    private RigidbodyConstraints originalConstraints;

    private Collider[] itemColliders;
    private readonly List<Collider> ignoredPlayerColliders = new List<Collider>();
    private readonly Dictionary<Transform, Quaternion> playerInitialTilts = new Dictionary<Transform, Quaternion>();

    // hand-hold state
    private bool inHand;
    private Transform handCamera;
    private FirstPersonViewModel handViewModel;
    private float handT;
    private Vector3 handStartPos;
    private Quaternion handStartRot;
    private Vector3 originalScale;
    private Vector3 originalWorldScale;
    private Transform originalParent;
    private float fullSizeInHand; // biggest side at its real scale
    private bool originalKinematic;
    private CollisionDetectionMode originalDetection;
    private readonly Dictionary<GameObject, int> originalLayers = new Dictionary<GameObject, int>();
    private Coroutine restoreCollisionRoutine;
    private Vector3 lastSafePosition;
    private Quaternion lastSafeRotation;
    private int rescueCount;

    public bool IsHeld => isHeld;
    public bool IsInHand => inHand;
    /// <summary>Called just before it is picked up (e.g. a stuck spear frees itself).</summary>
    public event System.Action PickedUp;
    /// <summary>Called right after it is thrown, with the throw direction and the force used.</summary>
    public event System.Action<Vector3, float> Thrown;
    /// <summary>True while it sits in the LEFT hand (the axe is in the right one).</summary>
    public bool IsInLeftHand { get; private set; }
    /// <summary>0..1 throw charge, set by the player while G is held (pulls the object back).</summary>
    public float ThrowCharge { get; set; }
    /// <summary>Extra hand pose (camera space) for attacks, e.g. the spear stab. Set every frame by the attack script.</summary>
    public Vector3 AttackOffset { get; set; }
    public Vector3 AttackEuler { get; set; }
    /// <summary>True once it has finished flying into the hand after pick up.</summary>
    public bool IsSettledInHand => inHand && handT >= 1f;
    float chargeSmooth;
    Quaternion lastCamRot;
    Vector3 swayEuler, swayEulerVel, swayPos, swayPosVel;
    public bool IsBeingPushed => isBeingPushed;
    public float Weight => weight;

    void Awake()
    {
        if (durability < 0 || durability > maxDurability) durability = maxDurability;
        rb = GetComponent<Rigidbody>();
        itemColliders = GetComponentsInChildren<Collider>();
        rb.mass = Mathf.Max(0.1f, weight);

        originalDrag = rb.linearDamping;
        originalAngularDrag = rb.angularDamping;
        originalUseGravity = rb.useGravity;
        originalInterpolation = rb.interpolation;
        originalConstraints = rb.constraints;
        lastSafePosition = transform.position;
        lastSafeRotation = transform.rotation;
    }

    void FixedUpdate()
    {
        if (!rescueIfFallen || rb == null || isHeld || isBeingPushed || rb.isKinematic) return;

        // Remember where it last lay still: that is where it goes back to if it falls out of the world.
        if (rb.linearVelocity.sqrMagnitude < 0.01f && rb.angularVelocity.sqrMagnitude < 0.05f && rb.position.y > lastSafePosition.y - 1f)
        {
            lastSafePosition = rb.position;
            lastSafeRotation = rb.rotation;
            rescueCount = 0;
        }

        if (rb.position.y < lastSafePosition.y - fallRescueDistance) RescueFromFall();
    }

    /// <summary>It fell through the ground: put it back on top of the ground at its last safe spot.</summary>
    void RescueFromFall()
    {
        rescueCount++;
        Bounds b = RendererBounds();
        float halfHeight = Mathf.Max(0.05f, b.extents.y);
        Vector3 pivotToCenter = b.center - transform.position;
        Vector3 spot = lastSafePosition + pivotToCenter;
        // Sit it on the ground surface found from above (thin ground meshes only collide from the top).
        foreach (RaycastHit h in SortedHits(Physics.RaycastAll(spot + Vector3.up * 3f, Vector3.down, 10f, ~0, QueryTriggerInteraction.Ignore)))
        {
            if (h.collider.transform.IsChildOf(transform)) continue;
            spot.y = h.point.y + halfHeight + 0.05f;
            break;
        }
        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
        // Lying flat and slow it can't tunnel again; keep continuous collision on for good after a rescue.
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        rb.position = spot - pivotToCenter;
        rb.rotation = lastSafeRotation;
        transform.SetPositionAndRotation(rb.position, rb.rotation);
        Physics.SyncTransforms();
        if (rescueCount > 3) rb.isKinematic = true; // keeps falling through: just leave it lying there
        Debug.LogWarning($"{objectName} fell through the ground and was put back (rescue {rescueCount}).", this);
    }

    public bool CanBeLiftedByRay()
    {
        return !isHeld && !isBeingPushed && weight <= maxRayLiftWeight;
    }

    public bool CanBePushedOrPulled()
    {
        return !isHeld && weight > maxRayLiftWeight;
    }

    public void Interact(Cube_Player_Movement player)
    {
        if (player == null) return;
        player.ToggleHoldObject(this);
    }

    public void PickUp()
    {
        PickUp(null);
    }

    public void PickUp(GameObject playerObj)
    {
        if (isHeld || isBeingPushed || !CanBeLiftedByRay()) return;

        PickupFX.Pop(gameObject); // little glint + dust puff where it lay
        PickedUp?.Invoke();
        isHeld = true;
        rb.mass = Mathf.Max(0.1f, weight);
        rb.useGravity = false;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.linearDamping = 8f;
        rb.angularDamping = 8f;
        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;

        if (restoreCollisionRoutine != null) { StopCoroutine(restoreCollisionRoutine); restoreCollisionRoutine = null; }
        SetPlayerCollisionIgnore(null, false);
        SetPlayerCollisionIgnore(playerObj, true);

        if (holdInHand) EnterHand(playerObj);
    }

    void EnterHand(GameObject playerObj)
    {
        Camera cam = playerObj != null ? playerObj.GetComponentInChildren<Camera>() : null;
        if (cam == null) cam = Camera.main;
        if (cam == null) return;

        inHand = true;
        handCamera = cam.transform;
        handViewModel = cam.GetComponentInChildren<FirstPersonViewModel>(true);
        handT = 0f;
        lastCamRot = handCamera.rotation;
        swayEuler = swayEulerVel = swayPos = swayPosVel = Vector3.zero;
        originalScale = transform.localScale;
        originalWorldScale = transform.lossyScale;
        originalParent = transform.parent;
        originalKinematic = rb.isKinematic;

        originalDetection = rb.collisionDetectionMode;
        if (originalDetection == CollisionDetectionMode.Continuous || originalDetection == CollisionDetectionMode.ContinuousDynamic)
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative; // kinematic bodies can't use continuous
        rb.isKinematic = true;
        rb.interpolation = RigidbodyInterpolation.None;
        foreach (Collider c in itemColliders) if (c != null) c.enabled = false;

        // Ride on the camera like the axe does, so it never lags behind walking / running / jumping
        // (the camera moves late in the frame; a world-space follow would always be a frame behind).
        transform.SetParent(handCamera, true);
        handStartPos = transform.localPosition;
        handStartRot = transform.localRotation;

        Bounds b = RendererBounds();
        fullSizeInHand = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
        ApplyHandScale();

        int vmLayer = LayerMask.NameToLayer("ViewModel");
        if (drawOnViewModelLayer && vmLayer >= 0)
        {
            originalLayers.Clear();
            foreach (Transform t in GetComponentsInChildren<Transform>(true))
            {
                originalLayers[t.gameObject] = t.gameObject.layer;
                t.gameObject.layer = vmLayer;
            }
        }
    }

    void ExitHand()
    {
        if (!inHand) return;
        inHand = false;
        IsInLeftHand = false;
        ThrowCharge = 0f;
        chargeSmooth = 0f;

        // Back into the world, just in front of the camera at full size, then let physics take over.
        transform.SetParent(originalParent, true);
        transform.localScale = originalScale;
        if (handCamera != null)
        {
            transform.position = SafeReleasePoint();
        }
        foreach (var kv in originalLayers) if (kv.Key != null) kv.Key.layer = kv.Value;
        originalLayers.Clear();

        foreach (Collider c in itemColliders) if (c != null) c.enabled = true;
        // Disabling a collider can forget Physics.IgnoreCollision pairs: apply them again.
        foreach (Collider p in ignoredPlayerColliders)
            if (p != null) foreach (Collider c in itemColliders) if (c != null) Physics.IgnoreCollision(c, p, true);
        rb.isKinematic = originalKinematic;
        if (!rb.isKinematic) rb.collisionDetectionMode = originalDetection;
        rb.position = transform.position;
        rb.rotation = transform.rotation;
        lastSafePosition = transform.position; // if it falls through the ground, it comes back here
        lastSafeRotation = transform.rotation;
        rescueCount = 0;
        Physics.SyncTransforms(); // colliders at the new spot before the next physics step
        StartContinuousCollision();
        handCamera = null;
    }

    /// <summary>
    /// Called by <see cref="DropPlacement"/> after it was put back in the world somewhere else than where it left the hand
    /// (dropped from the inventory window, or let go while stowed/hidden): the fall rescue now brings it back to THIS spot,
    /// and it gets continuous collision for the fall. (While hidden, Drop() could not start that.)
    /// </summary>
    public void OnPlacedInWorld()
    {
        if (rb == null) rb = GetComponent<Rigidbody>();
        lastSafePosition = rb.position;
        lastSafeRotation = rb.rotation;
        rescueCount = 0;
        StartContinuousCollision();
    }

    void StartContinuousCollision()
    {
        if (continuousCollisionTime <= 0f || rb.isKinematic || !isActiveAndEnabled) return;
        if (continuousRoutine != null) StopCoroutine(continuousRoutine);
        continuousRoutine = StartCoroutine(ContinuousCollisionForAWhile());
    }

    Coroutine continuousRoutine;
    CollisionDetectionMode detectionBeforeThrow;

    /// <summary>Fast thrown objects use continuous collision (no tunnelling through the ground), then go back to normal.</summary>
    System.Collections.IEnumerator ContinuousCollisionForAWhile()
    {
        if (continuousRoutine == null) detectionBeforeThrow = rb.collisionDetectionMode;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        float t = 0f;
        while (t < continuousCollisionTime || (rb != null && rb.linearVelocity.sqrMagnitude > 4f))
        {
            if (isHeld) break;
            t += Time.deltaTime;
            yield return null;
        }
        // Never go back to plain Discrete: a thin item resting on a thin ground mesh can sink through it.
        if (rb != null && !rb.isKinematic)
            rb.collisionDetectionMode = detectionBeforeThrow == CollisionDetectionMode.Discrete ? CollisionDetectionMode.ContinuousSpeculative : detectionBeforeThrow;
        continuousRoutine = null;
    }

    /// <summary>
    /// Where the object is let go: a bit in front of the camera, but pulled back (and up) if that spot is inside
    /// the ground or a wall, so it can never start below the floor.
    /// </summary>
    Vector3 SafeReleasePoint()
    {
        Vector3 from = handCamera.position;
        Vector3 want = from + handCamera.forward * Mathf.Max(0.6f, handPosition.z + 0.2f) + handCamera.up * handPosition.y * 0.5f;

        // Object size at full scale (pivot may be at the bottom: keep the whole object above the hit).
        Bounds b = RendererBounds();
        float radius = Mathf.Max(0.05f, Mathf.Max(b.extents.x, Mathf.Max(b.extents.y, b.extents.z)));
        Vector3 pivotToCenter = b.center - transform.position;

        Vector3 dir = want - from;
        float dist = dir.magnitude;
        foreach (RaycastHit h in SortedHits(Physics.SphereCastAll(from, radius * 0.9f, dir / Mathf.Max(0.0001f, dist), dist, releaseBlockMask, QueryTriggerInteraction.Ignore)))
        {
            if (IsPlayerOrSelf(h.collider)) continue;
            // Stop just before the surface.
            Vector3 center = from + dir / Mathf.Max(0.0001f, dist) * Mathf.Max(0f, h.distance - 0.02f);
            return center - pivotToCenter;
        }
        // Also make sure the spot isn't below the ground straight underneath it.
        // (Ray from eye height, so under a roof it finds the floor, not the roof; terrain height also counts, because a spot
        // already under the terrain surface can't be seen by a ray and the item would start inside the ground.)
        Vector3 wantCenter = want + pivotToCenter;
        Cube_Player_Movement holder = handCamera.GetComponentInParent<Cube_Player_Movement>();
        Transform playerRoot = holder != null ? holder.transform : null;
        if (DropPlacement.TryGroundHeight(wantCenter, Mathf.Max(wantCenter.y, from.y) + 0.1f, transform, playerRoot, out float groundY)
            && wantCenter.y - radius < groundY)
        {
            wantCenter.y = groundY + radius + 0.02f;
        }
        return wantCenter - pivotToCenter;
    }

    static RaycastHit[] SortedHits(RaycastHit[] hits)
    {
        System.Array.Sort(hits, (a, c) => a.distance.CompareTo(c.distance));
        return hits;
    }

    bool IsPlayerOrSelf(Collider c)
    {
        if (c == null) return true;
        if (c.transform.IsChildOf(transform)) return true;
        if (ignoredPlayerColliders.Contains(c)) return true;
        return handCamera != null && handCamera.root != null && c.transform.IsChildOf(handCamera.root) && c.attachedRigidbody != rb;
    }

    void LateUpdate()
    {
        if (!inHand || handCamera == null) return;

        bool axeOut = handViewModel != null && handViewModel.IsEquipped;
        IsInLeftHand = axeOut;
        chargeSmooth = Mathf.Lerp(chargeSmooth, ThrowCharge, 1f - Mathf.Exp(-12f * Time.deltaTime));
        Vector3 pull = chargePullBack * chargeSmooth;
        if (axeOut) pull.x = -pull.x;
        UpdateSway(Time.deltaTime);
        // Local to the camera (the object is parented to it while in hand).
        Vector3 targetPos = (axeOut ? handPositionWithAxe : handPosition) + pull + swayPos + AttackOffset;
        Quaternion targetRot = Quaternion.Euler(AttackEuler) * Quaternion.Euler(swayEuler) * Quaternion.Euler(chargePullBackEuler * chargeSmooth) * Quaternion.Euler(handEuler);

        if (handT < 1f)
        {
            handT = Mathf.Min(1f, handT + Time.deltaTime / Mathf.Max(0.01f, pickUpDuration));
            float k = handT * handT * (3f - 2f * handT);
            targetPos = Vector3.Lerp(handStartPos, targetPos, k);
            targetRot = Quaternion.Slerp(handStartRot, targetRot, k);
        }
        if (transform.parent != handCamera) transform.SetParent(handCamera, true);
        transform.SetLocalPositionAndRotation(targetPos, targetRot);
        ApplyHandScale(); // follows Max Size In Hand / Hand Scale live
    }

    /// <summary>Camera turn speed drives a spring: the object lags behind the turn, then swings back into place.</summary>
    void UpdateSway(float dt)
    {
        if (dt <= 0f) return;
        Quaternion delta = Quaternion.Inverse(lastCamRot) * handCamera.rotation; // turn this frame, in camera space
        lastCamRot = handCamera.rotation;
        Vector3 d = delta.eulerAngles;
        float pitchVel = Mathf.DeltaAngle(0f, d.x) / dt; // + = looking down
        float yawVel = Mathf.DeltaAngle(0f, d.y) / dt;   // + = turning right

        Vector3 targetEuler = new Vector3(-pitchVel, -yawVel, yawVel * swayRoll) * swayRotation;
        targetEuler = Vector3.ClampMagnitude(targetEuler, maxSwayAngle);
        Vector3 targetPos = new Vector3(-yawVel, pitchVel, 0f) * swayPosition;
        targetPos = Vector3.ClampMagnitude(targetPos, maxSwayDistance);

        Spring(ref swayEuler, ref swayEulerVel, targetEuler, dt);
        Spring(ref swayPos, ref swayPosVel, targetPos, dt);
    }

    void Spring(ref Vector3 value, ref Vector3 velocity, Vector3 target, float dt)
    {
        dt = Mathf.Min(dt, 0.05f); // stay stable on frame spikes
        velocity += (target - value) * swaySpring * dt;
        velocity *= Mathf.Exp(-swayDamping * dt);
        value += velocity * dt;
    }

    void ApplyHandScale()
    {
        float k = maxSizeInHand > 0f && fullSizeInHand > maxSizeInHand ? maxSizeInHand / fullSizeInHand : 1f;
        Vector3 world = originalWorldScale * k * Mathf.Max(0.01f, handScale);
        Vector3 parent = transform.parent != null ? transform.parent.lossyScale : Vector3.one;
        transform.localScale = new Vector3(world.x / NonZero(parent.x), world.y / NonZero(parent.y), world.z / NonZero(parent.z));
    }

    static float NonZero(float v) => Mathf.Abs(v) < 1e-5f ? 1e-5f : v;

    Bounds RendererBounds()
    {
        Renderer[] rs = GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(transform.position, Vector3.zero);
        Bounds b = rs[0].bounds;
        for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
        return b;
    }

    public void MoveTowardHoldPoint(Vector3 holdWorldPos)
    {
        if (!isHeld || inHand) return;

        float weightScale = GetWeightScale();
        float effectiveSpeed = baseFollowSpeed * weightScale;

        Vector3 toTarget = holdWorldPos - rb.position;
        rb.linearVelocity = toTarget * effectiveSpeed;
    }

    public void Drop()
    {
        if (!isHeld) return;

        isHeld = false;
        bool wasInHand = inHand;
        ExitHand();
        rb.useGravity = originalUseGravity;
        rb.interpolation = originalInterpolation;
        rb.linearDamping = originalDrag;
        rb.angularDamping = originalAngularDrag;

        // Out of the hand it starts right in front of the player: don't let it bump them for a moment.
        if (wasInHand && ignorePlayerAfterThrow > 0f && isActiveAndEnabled)
            restoreCollisionRoutine = StartCoroutine(RestorePlayerCollisionLater());
        else
            SetPlayerCollisionIgnore(null, false);
    }

    System.Collections.IEnumerator RestorePlayerCollisionLater()
    {
        yield return new WaitForSeconds(ignorePlayerAfterThrow);
        // Still overlapping the player's body? Keep ignoring until it is clear, or physics would shove it away hard.
        float waited = 0f;
        while (OverlapsIgnoredPlayer() && waited < 5f && !isHeld)
        {
            waited += Time.fixedDeltaTime;
            yield return new WaitForFixedUpdate();
        }
        if (!isHeld) SetPlayerCollisionIgnore(null, false);
        restoreCollisionRoutine = null;
    }

    public void Throw(Vector3 direction, float chargedForce)
    {
        if (!isHeld) return;

        Drop();
        float weightScale = GetWeightScale();
        float finalForce = chargedForce * weightScale;
        rb.AddForce(direction.normalized * finalForce, ForceMode.Impulse);
        Thrown?.Invoke(direction.normalized, finalForce);
    }

    public void BeginPushPull(GameObject playerObj)
    {
        if (isHeld || isBeingPushed || !CanBePushedOrPulled()) return;

        isBeingPushed = true;
        rb.mass = Mathf.Max(0.1f, weight);
        rb.useGravity = true;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.linearDamping = 4f;
        rb.angularDamping = 6f;
        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
        rb.constraints = originalConstraints | RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;

        if (playerObj != null)
        {
            Transform pTr = playerObj.transform;
            if (!playerInitialTilts.ContainsKey(pTr))
            {
                float startY = pTr.eulerAngles.y;
                playerInitialTilts[pTr] = Quaternion.Inverse(Quaternion.Euler(0f, startY, 0f)) * pTr.rotation;
            }
        }

        SetPlayerCollisionIgnore(playerObj, true);
    }

    public void EndPushPull()
    {
        if (!isBeingPushed) return;

        isBeingPushed = false;
        rb.linearDamping = originalDrag;
        rb.angularDamping = originalAngularDrag;
        rb.interpolation = originalInterpolation;
        rb.constraints = originalConstraints;

        SetPlayerCollisionIgnore(null, false);
    }

    public void StepPushPull(Transform playerTransform, float forwardPullInput, float turnInput, float holdGap, float faceYawOffset, float fixedDelta)
    {
        if (!isBeingPushed || playerTransform == null) return;

        float heavyScale = GetHeavyMoveScale();
        float effectiveMoveSpeed = pushPullSpeed * heavyScale;
        float effectiveTurnSpeed = pushTurnSpeed * heavyScale;

        // Horizontal vector from box toward player defines the push/pull axis
        Vector3 boxToPlayerFlat = playerTransform.position - rb.position;
        boxToPlayerFlat.y = 0f;
        if (boxToPlayerFlat.sqrMagnitude < 0.0001f)
        {
            boxToPlayerFlat = -playerTransform.forward;
            boxToPlayerFlat.y = 0f;
        }
        boxToPlayerFlat.Normalize();

        // Forward input pushes box away from player; backward input pulls box toward player
        Vector3 slideDir = -boxToPlayerFlat * forwardPullInput;
        Vector3 desiredBoxVel = slideDir * effectiveMoveSpeed;
        rb.linearVelocity = new Vector3(desiredBoxVel.x, rb.linearVelocity.y, desiredBoxVel.z);

        // Rotate box around its Y axis and orbit player around box Y if not blocked by a wall
        if (Mathf.Abs(turnInput) > 0.01f)
        {
            float yawDelta = turnInput * effectiveTurnSpeed * fixedDelta;
            Quaternion yawRot = Quaternion.Euler(0f, yawDelta, 0f);

            Vector3 offsetFromBox = playerTransform.position - rb.position;
            offsetFromBox.y = 0f;
            Vector3 rotatedOffset = yawRot * offsetFromBox;
            Vector3 targetPlayerPos = new Vector3(
                rb.position.x + rotatedOffset.x,
                playerTransform.position.y,
                rb.position.z + rotatedOffset.z
            );

            if (!IsOrbitBlocked(playerTransform, targetPlayerPos))
            {
                rb.MoveRotation(rb.rotation * yawRot);
                playerTransform.position = targetPlayerPos;
                boxToPlayerFlat = (rotatedOffset.sqrMagnitude > 0.0001f) ? rotatedOffset.normalized : boxToPlayerFlat;
            }
        }

        // Maintain push/pull gap when not blocked by a wall (allows closer spacing than before)
        Vector3 desiredPlayerPos = rb.position + boxToPlayerFlat * Mathf.Max(0.4f, holdGap);
        desiredPlayerPos.y = playerTransform.position.y;
        if (!IsOrbitBlocked(playerTransform, desiredPlayerPos))
        {
            playerTransform.position = desiredPlayerPos;
        }

        // Keep player facing the box while preserving their starting upright tilt
        Vector3 toBoxFlat = rb.position - playerTransform.position;
        toBoxFlat.y = 0f;
        if (toBoxFlat.sqrMagnitude > 0.0001f)
        {
            float lookYaw = Quaternion.LookRotation(toBoxFlat.normalized, Vector3.up).eulerAngles.y;
            Quaternion initialTilt = Quaternion.identity;
            if (!playerInitialTilts.TryGetValue(playerTransform, out initialTilt))
            {
                float curY = playerTransform.eulerAngles.y;
                initialTilt = Quaternion.Inverse(Quaternion.Euler(0f, curY, 0f)) * playerTransform.rotation;
                playerInitialTilts[playerTransform] = initialTilt;
            }
            playerTransform.rotation = Quaternion.Euler(0f, lookYaw + faceYawOffset, 0f) * initialTilt;
        }
    }

    bool OverlapsIgnoredPlayer()
    {
        foreach (Collider p in ignoredPlayerColliders)
        {
            if (p == null || !p.enabled || p.isTrigger) continue;
            foreach (Collider c in itemColliders)
            {
                if (c == null || !c.enabled) continue;
                if (!c.bounds.Intersects(p.bounds)) continue;
                if (Physics.ComputePenetration(c, c.transform.position, c.transform.rotation,
                                               p, p.transform.position, p.transform.rotation, out _, out _))
                    return true;
            }
        }
        return false;
    }

    private bool IsOrbitBlocked(Transform playerTransform, Vector3 candidatePos)
    {
        float checkRadius = 0.42f;
        float halfHeight = 0.55f;
        Vector3 bottom = candidatePos + Vector3.up * (checkRadius + 0.1f);
        Vector3 top = candidatePos + Vector3.up * Mathf.Max(bottom.y + 0.1f, halfHeight * 2f);

        Collider[] overlaps = Physics.OverlapCapsule(bottom, top, checkRadius, orbitObstacleMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < overlaps.Length; i++)
        {
            Collider col = overlaps[i];
            if (col == null) continue;
            Transform tr = col.transform;
            if (tr == playerTransform || tr.IsChildOf(playerTransform)) continue;
            if (tr == transform || tr.IsChildOf(transform)) continue;
            if (ignoredPlayerColliders.Contains(col)) continue;
            return true;
        }

        return false;
    }

    private void SetPlayerCollisionIgnore(GameObject playerObj, bool ignore)
    {
        if (itemColliders == null || itemColliders.Length == 0) return;

        if (ignore && playerObj != null)
        {
            ignoredPlayerColliders.Clear();
            Collider[] playerCols = playerObj.GetComponentsInChildren<Collider>();
            for (int i = 0; i < playerCols.Length; i++)
            {
                if (playerCols[i] == null) continue;
                ignoredPlayerColliders.Add(playerCols[i]);
                for (int j = 0; j < itemColliders.Length; j++)
                {
                    if (itemColliders[j] != null)
                    {
                        Physics.IgnoreCollision(itemColliders[j], playerCols[i], true);
                    }
                }
            }
        }
        else if (!ignore)
        {
            for (int i = 0; i < ignoredPlayerColliders.Count; i++)
            {
                Collider pCol = ignoredPlayerColliders[i];
                if (pCol == null) continue;
                for (int j = 0; j < itemColliders.Length; j++)
                {
                    if (itemColliders[j] != null)
                    {
                        Physics.IgnoreCollision(itemColliders[j], pCol, false);
                    }
                }
            }
            ignoredPlayerColliders.Clear();
        }
    }

    private float GetWeightScale()
    {
        float ratio = 1f / Mathf.Max(1f, weight / 3f);
        return Mathf.Clamp(ratio, minWeightFactor, 1f);
    }

    private float GetHeavyMoveScale()
    {
        float excess = Mathf.Max(0f, weight - maxRayLiftWeight);
        float factor = 1f / (1f + excess * 0.04f);
        return Mathf.Clamp(factor, minHeavyMoveFactor, 1f);
    }
}
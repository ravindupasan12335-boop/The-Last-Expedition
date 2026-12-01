using UnityEngine;

/// <summary>
/// BRANCH: a spear. Grab it with F, hold G to charge, release G to throw.
/// Thrown, it flies tip-first like an arrow with its own bullet drop (Gravity Scale) and air drag,
/// sticks into what it hits if it lands tip-first and fast enough, and deals hits to WorldObjects (trees...).
/// F on a stuck spear pulls it out again.
/// Select the spear in the Scene view: a yellow line + sphere shows which end is the tip.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(LiftableObject))]   // grab with F, throw with G
public class SpearObject : WorldObject       // ": WorldObject" puts it in the dropdown
{
    [Header("Spear")]
    public float spearLength = 1f;            // your own variables, shown in the Inspector
    // Hit Sound / Break Sound are already on every object (WorldObject > Effects & Sounds), so they aren't repeated here.

    [Header("Spear: Tip")]
    [Tooltip("Find the tip automatically: the end of the model's longest side.")]
    public bool autoFindTip = true;
    [Tooltip("Tick if the auto-found tip is the wrong end (the yellow gizmo shows the tip).")]
    public bool tipAtOtherEnd = false;
    [Tooltip("Tip direction in the spear's local space (used when Auto Find Tip is off).")]
    public Vector3 tipLocalDirection = Vector3.forward;

    [Header("Spear: Flight (bullet drop)")]
    [Tooltip("A quick tap of G (not held) just lets the spear fall like other objects instead of throwing it.")]
    public bool tapToDrop = true;
    [Tooltip("Throws weaker than this force count as a tap (the player's Min Throw Force is 5 by default, Max 22).")]
    public float minForceToThrow = 7f;
    [Tooltip("Throw speed multiplier on top of the normal throw (1 = same as a rock).")]
    [Min(0f)] public float throwSpeedMultiplier = 1.5f;
    [Tooltip("Bullet drop. 0 = flies dead straight, 1 = normal gravity, 2 = drops twice as fast.")]
    [Min(0f)] public float gravityScale = 0.6f;
    [Tooltip("Air drag while flying: how fast it loses speed (per second). 0 = never slows down.")]
    [Min(0f)] public float airDrag = 0.05f;
    [Tooltip("Turn the tip to follow the flight path (arrow-like arc).")]
    public bool alignToFlight = true;
    [Tooltip("How fast it turns to follow its path. Higher = stiffer.")]
    [Min(0f)] public float alignSpeed = 20f;
    [Tooltip("Spin around its length while flying (degrees per second). 0 = no spin.")]
    public float spinSpeed = 0f;
    [Tooltip("Stop the special flight physics after this many seconds (normal physics again).")]
    public float maxFlightTime = 8f;

    [Header("Spear: Impact")]
    [Tooltip("Stick into surfaces when it hits tip-first.")]
    public bool stickIntoSurfaces = true;
    [Tooltip("Slower than this (m/s) = bounces off instead of sticking.")]
    public float minStickSpeed = 8f;
    [Tooltip("How far the tip goes in (metres).")]
    public float stickDepth = 0.15f;
    [Tooltip("Max angle between the tip and the flight direction to still stick (degrees). Bigger = sticks even when hitting sideways.")]
    [Range(0f, 90f)] public float maxStickAngle = 45f;
    [Tooltip("Extra position after sticking in (metres, in the spear's own axes). Edit live while it is stuck.")]
    public Vector3 stuckPositionOffset = Vector3.zero;
    [Tooltip("Extra rotation after sticking in (degrees), turned around the tip so the tip stays in the hole. Edit live while it is stuck.")]
    public Vector3 stuckRotationOffset = Vector3.zero;
    [Tooltip("Layers it can stick into.")]
    public LayerMask stickMask = ~0;
    [Tooltip("Hits dealt to a WorldObject (tree, rock...) when the spear hits it fast enough.")]
    public int impactHits = 2;
    [Tooltip("Push given to rigidbodies it hits.")]
    public float impactPush = 3f;
    [Tooltip("Played when thrown.")]
    public AudioClip throwSound;
    [Tooltip("Played when it sticks into something.")]
    public AudioClip stickSound;

    Rigidbody rb;
    LiftableObject liftable;
    Vector3 tipLocal = Vector3.forward;   // tip direction, local space (unit)
    Vector3 tipPointLocal;                // tip position, local space (for the gizmo)
    bool flying;
    float flightTime;
    Vector3 lastVelocity;
    bool stuck;
    // Pose right after sticking (in the parent's space if it rides on something), offsets are added on top.
    Vector3 stuckBasePos;
    Quaternion stuckBaseRot;

    public bool IsFlying => flying;
    public bool IsStuck => stuck;

    void Reset()                              // default values when the type is picked
    {
        displayName = "Spear";
        breakable = false;
        hitsToBreak = 5;
        hitShakeAngle = 0f;
        paintRandomTilt = 0f;
        paintScaleRange = Vector2.one;
        if (TryGetComponent(out LiftableObject l))
        {
            l.weight = 0.5f;
            l.holdInHand = true;
            l.maxSizeInHand = 0f;             // real size in hand
        }
    }

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        liftable = GetComponent<LiftableObject>();
        FindTip();
    }

    void OnEnable()
    {
        if (liftable == null) liftable = GetComponent<LiftableObject>();
        liftable.PickedUp += OnPickedUp;
        liftable.Thrown += OnThrown;
    }

    void OnDisable()
    {
        if (liftable == null) return;
        liftable.PickedUp -= OnPickedUp;
        liftable.Thrown -= OnThrown;
    }

    /// <summary>Tip = end of the longest side of the mesh (or Tip Local Direction).</summary>
    void FindTip()
    {
        tipLocal = tipLocalDirection.sqrMagnitude > 0.0001f ? tipLocalDirection.normalized : Vector3.forward;
        tipPointLocal = tipLocal * spearLength * 0.5f;
        if (!autoFindTip)
        {
            if (tipAtOtherEnd) { tipLocal = -tipLocal; tipPointLocal = -tipPointLocal; }
            return;
        }

        bool first = true;
        Bounds local = new Bounds();
        foreach (MeshFilter mf in GetComponentsInChildren<MeshFilter>())
        {
            if (mf.sharedMesh == null) continue;
            Bounds mb = mf.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 c = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                Vector3 p = transform.InverseTransformPoint(mf.transform.TransformPoint(c));
                if (first) { local = new Bounds(p, Vector3.zero); first = false; } else local.Encapsulate(p);
            }
        }
        if (first) return;

        Vector3 size = Vector3.Scale(local.size, transform.lossyScale);
        Vector3 axis = size.x >= size.y && size.x >= size.z ? Vector3.right : (size.y >= size.z ? Vector3.up : Vector3.forward);
        if (tipAtOtherEnd) axis = -axis;
        tipLocal = axis;
        tipPointLocal = local.center + Vector3.Scale(axis, local.extents);
    }

    Vector3 TipWorldDir => transform.TransformDirection(tipLocal).normalized;

    /// <summary>Rotation that points the tip along <paramref name="dir"/>.</summary>
    Quaternion RotationForTip(Vector3 dir, Quaternion current)
    {
        Quaternion delta = Quaternion.FromToRotation(current * tipLocal, dir);
        return delta * current;
    }

    void OnPickedUp()
    {
        flying = false;
        if (!stuck) return;
        // Pull it out.
        stuck = false;
        transform.SetParent(null, true);
        rb.isKinematic = false;
        rb.useGravity = true;
    }

    void OnThrown(Vector3 dir, float force)
    {
        stuck = false;
        if (tapToDrop && force < minForceToThrow)
        {
            // Just a tap: cancel the throw push and let it fall with normal physics.
            rb.AddForce(-dir * force, ForceMode.Impulse);
            flying = false;
            rb.useGravity = true;
            return;
        }

        flying = true;
        flightTime = 0f;
        rb.useGravity = false; // our own gravity (Gravity Scale) while flying
        rb.angularVelocity = Vector3.zero;

        // Point the tip where it's thrown, then add the extra speed.
        Quaternion r = RotationForTip(dir, rb.rotation);
        rb.rotation = r;
        transform.rotation = r;
        if (throwSpeedMultiplier != 1f) rb.AddForce(dir * force * (throwSpeedMultiplier - 1f), ForceMode.Impulse);
        PlaySound(throwSound, transform.position);
    }

    void LateUpdate()
    {
        if (stuck) ApplyStuckOffsets(); // live tuning of Stuck Position / Rotation Offset
    }

    /// <summary>Base stuck pose + Stuck Rotation Offset (around the tip) + Stuck Position Offset (spear axes).</summary>
    void ApplyStuckOffsets()
    {
        Transform parent = transform.parent;
        Quaternion baseRotW = parent != null ? parent.rotation * stuckBaseRot : stuckBaseRot;
        Vector3 basePosW = parent != null ? parent.TransformPoint(stuckBasePos) : stuckBasePos;

        // Tip position at the base pose (unscaled offset from the pivot).
        Vector3 tipOffset = baseRotW * Vector3.Scale(tipPointLocal, transform.lossyScale);
        Vector3 tipW = basePosW + tipOffset;

        Quaternion rotW = baseRotW * Quaternion.Euler(stuckRotationOffset);
        Vector3 posW = tipW - rotW * Vector3.Scale(tipPointLocal, transform.lossyScale); // keep the tip in place
        posW += rotW * stuckPositionOffset;

        transform.SetPositionAndRotation(posW, rotW);
        if (rb != null && rb.isKinematic) { rb.position = posW; rb.rotation = rotW; }
    }

    void FixedUpdate()
    {
        if (!flying || rb.isKinematic) return;
        float dt = Time.fixedDeltaTime;
        flightTime += dt;
        if (flightTime > maxFlightTime) { EndFlight(); return; }

        // Bullet drop + air drag.
        rb.AddForce(Physics.gravity * gravityScale, ForceMode.Acceleration);
        Vector3 v = rb.linearVelocity;
        if (airDrag > 0f) rb.linearVelocity = v * Mathf.Max(0f, 1f - airDrag * dt);
        lastVelocity = rb.linearVelocity;

        // Tip follows the arc.
        if (alignToFlight && v.sqrMagnitude > 1f)
        {
            Quaternion target = RotationForTip(v.normalized, rb.rotation);
            Quaternion next = Quaternion.Slerp(rb.rotation, target, 1f - Mathf.Exp(-alignSpeed * dt));
            if (spinSpeed != 0f) next = Quaternion.AngleAxis(spinSpeed * dt, v.normalized) * next;
            rb.MoveRotation(next);
            rb.angularVelocity = Vector3.zero;
        }
    }

    void EndFlight()
    {
        flying = false;
        if (!stuck) rb.useGravity = true;
    }

    void OnCollisionEnter(Collision collision)
    {
        if (!flying || (liftable != null && liftable.IsHeld)) return;

        Vector3 vel = lastVelocity.sqrMagnitude > 0.01f ? lastVelocity : -collision.relativeVelocity;
        float speed = vel.magnitude;
        Vector3 dir = vel / Mathf.Max(0.0001f, speed);
        ContactPoint contact = collision.GetContact(0);
        EndFlight();

        // Damage / push what it hit.
        if (speed >= minStickSpeed * 0.5f)
        {
            WorldObject target = collision.collider.GetComponentInParent<WorldObject>();
            if (target != null && target != this && impactHits > 0) target.Hit(contact.point, dir, impactHits);
            if (collision.rigidbody != null && !collision.rigidbody.isKinematic && impactPush > 0f)
                collision.rigidbody.AddForceAtPosition(dir * impactPush, contact.point, ForceMode.Impulse);
        }

        // Stick in if it hit tip-first, fast enough, on a stickable layer.
        bool layerOk = (stickMask.value & (1 << collision.collider.gameObject.layer)) != 0;
        bool tipFirst = Vector3.Angle(TipWorldDir, dir) <= maxStickAngle;
        if (stickIntoSurfaces && layerOk && tipFirst && speed >= minStickSpeed) Stick(collision, dir);
    }

    void Stick(Collision collision, Vector3 dir)
    {
        stuck = true;
        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative; // kinematic bodies can't use ContinuousDynamic
        rb.isKinematic = true;
        rb.useGravity = true;

        Quaternion rot = RotationForTip(dir, transform.rotation);
        transform.rotation = rot;
        transform.position += dir * stickDepth;
        rb.position = transform.position;
        rb.rotation = rot;

        // Ride along with moving things (a falling tree...). Static world: stay unparented (no scale skew).
        if (collision.rigidbody != null) transform.SetParent(collision.rigidbody.transform, true);

        stuckBasePos = transform.localPosition;
        stuckBaseRot = transform.localRotation;
        ApplyStuckOffsets();

        PlaySound(stickSound, collision.GetContact(0).point);
    }

    protected override void OnHit(Vector3 point, Vector3 direction)
    {
        // what happens when it's hit (axe, thrown rock...)
    }

    protected override void OnBreak(Vector3 point, Vector3 direction)
    {
        Shatter();                            // plays Break Sound + Break Effect, spawns pieces, removes it
    }

    void OnValidate()
    {
        FindTip();
    }

    void OnDrawGizmosSelected()
    {
        if (!Application.isPlaying) FindTip();
        Gizmos.color = Color.yellow;
        Vector3 tip = transform.TransformPoint(tipPointLocal);
        Gizmos.DrawLine(tip - TipWorldDir * 0.5f, tip);
        Gizmos.DrawWireSphere(tip, 0.04f);
    }
}

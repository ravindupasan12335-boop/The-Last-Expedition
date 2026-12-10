using UnityEngine;

/// <summary>
/// BRANCH: a rock. Look at it and press F to grab it, hold the RIGHT mouse button to charge a throw, let go to throw (Cube_Player_Movement > Stone Throw Key); G drops it.
/// (The grab / hold / throw itself is the existing LiftableObject + Cube_Player_Movement system;
/// this script feeds it the rock's settings and adds what happens when the rock hits something.)
///
/// Heavier than the LiftableObject "Max Ray Lift Weight" (12 by default) = too heavy to carry,
/// it can only be pushed/pulled (right click), like a boulder.
///
/// Shared settings (Resources/RockSettings): every rock uses the same hand position / grip / sway, and its SIZE
/// decides what F does: small = straight into the inventory as "Stone", normal = into your hand, big = too big.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(LiftableObject))]
public class RockObject : WorldObject, IInteractable
{
    [Header("Rock: Shared Settings")]
    [Tooltip("Use the one shared set of hand values + size rules (Assets/Resources/RockSettings) like every other rock. " +
             "Changing this rock's hand values on its Liftable Object changes them for every rock.")]
    public bool useSharedRockSettings = true;
    [Tooltip("On = this rock can always be picked up into the hand, even if it is bigger than the shared size limit.")]
    public bool canCarryAnySize = false;

    [Header("Rock: Grab & Throw")]
    [Tooltip("Weight in kg. Light rocks fly further. Above 12 it can't be carried, only pushed.")]
    public float weight = 2f;
    [Tooltip("How snappily the rock follows your hand while held (only when Hold In Hand is off).")]
    public float holdFollowSpeed = 14f;

    [Header("Rock: Physics")]
    [Range(0f, 1f)] public float bounciness = 0.1f;
    [Range(0f, 1f)] public float friction = 0.7f;
    [Tooltip("Painted rocks start asleep so hundreds of them don't jiggle at the start.")]
    public bool sleepOnStart = true;

    [Header("Rock: Impact (when it hits something)")]
    [Tooltip("Slower than this (m/s) = no impact (no sound, no damage).")]
    public float minImpactSpeed = 5f;
    [Tooltip("Hits dealt to a WorldObject it smashes into (a tree, another rock...).")]
    public int impactHits = 1;
    [Tooltip("Extra push given to rigidbodies it hits.")]
    public float impactPush = 1f;
    public AudioClip impactSound;
    public GameObject impactEffect;
    [Tooltip("A thrown rock hitting a hanging coconut at this speed (m/s) or faster knocks it off the palm tree.")]
    public float coconutKnockSpeed = 2f;
    [Tooltip("Breaks itself (if Breakable) when it hits something at this speed or faster. 0 = never.")]
    public float selfBreakSpeed = 0f;

    Rigidbody rb;
    LiftableObject liftable;

    public bool IsHeld => liftable != null && liftable.IsHeld;

    void Reset()
    {
        displayName = "Rock";
        breakable = false;
        hitsToBreak = 4;
        paintSpacing = 0.6f;
        paintRandomTilt = 25f;
        paintSinkDepth = 0.02f;
        hitShakeAngle = 0f;
        if (TryGetComponent(out LiftableObject l)) l.holdInHand = true; // hand position, sway, grip: edit them on Liftable Object
    }

    protected virtual void Awake()
    {
        rb = GetComponent<Rigidbody>();
        liftable = GetComponent<LiftableObject>();
        ApplySettings();
        if (useSharedRockSettings) ApplySharedSettings();

        var mat = new PhysicsMaterial(displayName + " (rock)")
        {
            bounciness = bounciness,
            dynamicFriction = friction,
            staticFriction = friction,
            bounceCombine = PhysicsMaterialCombine.Average,
            frictionCombine = PhysicsMaterialCombine.Average,
        };
        foreach (Collider c in GetComponentsInChildren<Collider>())
        {
            if (!c.isTrigger) c.sharedMaterial = mat;
        }
    }

    void Start()
    {
        if (sleepOnStart) rb.Sleep();
    }

    void OnValidate()
    {
        weight = Mathf.Max(0.1f, weight);
        if (rb == null) rb = GetComponent<Rigidbody>();
        if (liftable == null) liftable = GetComponent<LiftableObject>();
        ApplySettings();
        if (useSharedRockSettings) ApplySharedSettings();
    }

    /// <summary>Copies the shared hand values (RockSettings) onto this rock's Liftable Object.</summary>
    public void ApplySharedSettings()
    {
        if (liftable == null) liftable = GetComponent<LiftableObject>();
        RockSettings.Instance.hand.ApplyTo(liftable);
    }

    public enum RockSize { Small, Holdable, Big }

    /// <summary>Biggest side of the rock in the world (metres).</summary>
    public float Size
    {
        get
        {
            Bounds b = GetBounds();
            return Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
        }
    }

    public RockSize SizeClass
    {
        get
        {
            RockSettings s = RockSettings.Instance;
            float size = Size;
            if (size < s.referenceSize * s.smallBelow) return RockSize.Small;
            if (size > s.referenceSize * s.bigAbove) return RockSize.Big;
            return RockSize.Holdable;
        }
    }

    /// <summary>F on the rock: small -> inventory, normal -> hand, big -> can't carry.</summary>
    public void Interact(Cube_Player_Movement player)
    {
        if (!useSharedRockSettings) { if (liftable != null) liftable.Interact(player); return; }
        if (liftable != null && liftable.IsHeld) { liftable.Interact(player); return; }

        switch (SizeClass)
        {
            case RockSize.Small:
            {
                RockSettings s = RockSettings.Instance;
                InventoryItemCounter counter = player != null ? player.GetComponent<InventoryItemCounter>() : null;
                if (counter == null) counter = FindAnyObjectByType<InventoryItemCounter>();
                if (counter == null || counter.AddItem(s.smallRockItem, 1) <= 0) return;
                BuildingPlacer.ShowMessage($"{s.smallRockItem} +1  (you have {counter.GetCount(s.smallRockItem)})", 1.5f);
                Destroy(gameObject);
                break;
            }
            case RockSize.Big:
            {
                if (canCarryAnySize)
                {
                    if (liftable != null) liftable.Interact(player);
                    break;
                }
                RockSettings s = RockSettings.Instance;
                BuildingPlacer.ShowMessage($"Too big to carry ({Size:0.00} m, you can hold up to {s.referenceSize * s.bigAbove:0.00} m)", 2f);
                break;
            }
            default:
                if (liftable != null) liftable.Interact(player);
                break;
        }
    }

    /// <summary>Pushes this rock's numbers into the Rigidbody and the LiftableObject.</summary>
    void ApplySettings()
    {
        if (liftable != null)
        {
            liftable.weight = weight;
            liftable.baseFollowSpeed = holdFollowSpeed;
        }
        if (rb != null) rb.mass = weight;
    }

    void OnCollisionEnter(Collision collision)
    {
        if (IsHeld) return;
        float speed = collision.relativeVelocity.magnitude;

        // A thrown rock knocks a hanging coconut off its palm tree (only that coconut; the tree isn't damaged).
        if (speed >= coconutKnockSpeed)
        {
            HarvestablePalmTree palm = collision.collider.GetComponentInParent<HarvestablePalmTree>();
            if (palm != null && palm.TryKnockDownCoconut(collision.collider, -collision.relativeVelocity.normalized * 0.5f))
            {
                PlaySound(impactSound, collision.GetContact(0).point);
                return;
            }
        }

        if (speed < minImpactSpeed) return;

        ContactPoint contact = collision.GetContact(0);
        Vector3 dir = -collision.relativeVelocity.normalized;
        PlaySound(impactSound, contact.point);
        SpawnEffect(impactEffect, contact.point, dir);

        WorldObject target = collision.collider.GetComponentInParent<WorldObject>();
        WorldObject.SetHitSource(HitSource.Thrown);
        if (target != null && target != this && impactHits > 0) target.Hit(contact.point, dir, impactHits);

        if (collision.rigidbody != null && !collision.rigidbody.isKinematic && impactPush > 0f)
        {
            collision.rigidbody.AddForceAtPosition(dir * impactPush * weight, contact.point, ForceMode.Impulse);
        }

        if (breakable && selfBreakSpeed > 0f && speed >= selfBreakSpeed) Break(contact.point, dir);
    }
}

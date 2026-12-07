using UnityEngine;

/// <summary>
/// BRANCH: an inventory-only item (nuts, bolts, duct tape, screws...). It never goes into your hand:
/// look at it and press F and it is added to the inventory count (InventoryItemCounter, "Nut x3") and disappears.
/// Works while you are holding a tool too.
///
/// Item Name = the name it is counted under (all "Nut"s stack together). Empty = the Object Name.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class InventoryItemObject : WorldObject, IInteractable
{
    [Header("Inventory Item")]
    [Tooltip("Name it is counted under in the inventory (items with the same name stack). Empty = Object Name.")]
    public string itemName = "";
    [Tooltip("How many you get from picking this up (e.g. a box of 10 nuts).")]
    [Min(1)] public int amount = 1;
    [Tooltip("Played when picked up.")]
    public AudioClip pickupSound;
    [Tooltip("Spawned when picked up (optional effect).")]
    public GameObject pickupEffect;
    [Tooltip("Print a line in the Console when picked up.")]
    public bool logPickup = true;

    public string ItemName => string.IsNullOrWhiteSpace(itemName) ? displayName : itemName.Trim();

    bool collected;

    void Reset()
    {
        string n = gameObject.name.ToLowerInvariant();
        displayName = n.Contains("nut") ? "Nut" : n.Contains("bolt") ? "Bolt" : n.Contains("tape") ? "Duct Tape" : n.Contains("screw") ? "Screw" : gameObject.name;
        breakable = false;
        hitShakeAngle = 0f;
        paintRandomTilt = 30f;
        paintSpacing = 0.3f;
        paintScaleRange = Vector2.one;
        EnsureGrabbableColliders(gameObject);
    }

    // No colliders = it falls through the ground and F can't find it.
    void Awake() => EnsureGrabbableColliders(gameObject);

    /// <summary>F on the item: add it to the inventory and remove it from the world.</summary>
    public void Interact(Cube_Player_Movement player)
    {
        if (collected) return;
        InventoryItemCounter counter = player != null ? player.GetComponent<InventoryItemCounter>() : null;
        if (counter == null) counter = FindAnyObjectByType<InventoryItemCounter>();
        if (counter == null)
        {
            Debug.LogWarning($"InventoryItemObject: no InventoryItemCounter found, can't pick up {ItemName}.", this);
            return;
        }

        int added = counter.AddItem(ItemName, amount);
        if (added <= 0)
        {
            if (logPickup) Debug.Log($"[Inventory] Can't carry more {ItemName}.", this);
            return;
        }

        collected = true;
        PickupFX.Pop(gameObject); // little glint + dust puff where it lay
        PlaySound(pickupSound, transform.position);
        SpawnEffect(pickupEffect, transform.position, Vector3.up);
        if (logPickup) Debug.Log($"[Inventory] Picked up {ItemName} x{added} (now {counter.GetCount(ItemName)})", this);
        // Hidden, not destroyed: dragging it out of the inventory window drops this same object again.
        amount = added;
        gameObject.SetActive(false);
        counter.RegisterCarriedObject(ItemName, gameObject);
    }

    /// <summary>Puts a carried item back into the world (dropped from the inventory window).</summary>
    public void ReturnToWorld(Vector3 position, Quaternion rotation, Vector3 velocity)
    {
        collected = false;
        transform.SetPositionAndRotation(position, rotation);
        gameObject.SetActive(true);
        if (TryGetComponent(out Rigidbody body) && !body.isKinematic)
        {
            body.linearVelocity = velocity;
            body.angularVelocity = Vector3.zero;
        }
    }
}

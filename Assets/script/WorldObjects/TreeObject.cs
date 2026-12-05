using System.Collections;
using UnityEngine;

/// <summary>
/// BRANCH: a tree. Chop it with the axe (or hit it with thrown rocks): it shakes on every hit,
/// falls over after "Hits To Break", lies on the ground for "Time On Ground" seconds, then turns into "Wood Amount"
/// logs along its trunk plus its "Spawn On Break" pieces (sticks), and disappears. Pick the logs up with F (1 Wood each);
/// Wood and Stick are different items. No log prefab anywhere = the Wood goes straight into the inventory.
/// Not grabbable.
/// </summary>
public class TreeObject : WorldObject
{
    /// <summary>Only the stone axe, the fire axe and the machete damage trees (not rocks, spears or other tools).</summary>
    public override void Hit(Vector3 point, Vector3 direction, int amount = 1)
    {
        if (!ItemDurability.CanChopNow)
        {
            if (ItemDurability.HandHitNow) BuildingPlacer.ShowMessage("You need an axe or a machete to chop trees", 2f);
            return;
        }
        base.Hit(point, direction, amount);
    }

    [Header("Tree: Falling")]
    [Tooltip("Fall over before turning into logs. Off = break instantly.")]
    public bool fallWhenChopped = true;
    [Tooltip("Mass while falling (heavier = slower, heavier landing).")]
    public float fallMass = 150f;
    [Tooltip("Push that starts the fall, away from the hit.")]
    public float fallPush = 4f;
    [Tooltip("Seconds it lies on the ground (counted from when it lands) before it turns into logs.")]
    public float timeOnGround = 1f;
    public AudioClip fallSound;

    [Header("Tree: Wood")]
    [Tooltip("Inventory item the logs count as. Empty = no wood.")]
    public string woodItem = "Wood";
    [Tooltip("Logs left where the tree fell (random between X and Y), 1 Wood each.")]
    public Vector2Int woodAmount = new Vector2Int(3, 5);
    [Tooltip("The log pickup. Empty = the Wood item's World Prefab (Resources/Items/Wood). " +
             "None at all = the wood goes straight into the inventory when it comes down.")]
    public GameObject woodPrefab;

    bool falling;
    bool woodGiven;

    void Reset()
    {
        displayName = "Tree";
        breakable = true;
        hitsToBreak = 5;
        hitShakeAngle = 2f;
        paintSpacing = 3f;
        paintRandomTilt = 3f;
        paintAlignToSurface = false; // trees grow straight up, even on slopes
        paintSinkDepth = 0.1f;
    }

    protected override void OnBreak(Vector3 point, Vector3 direction)
    {
        if (LogPrefab() == null) GiveWood();   // no log model: straight into the inventory, like before
        if (!fallWhenChopped || falling)
        {
            DropLogs();
            Shatter();
            return;
        }
        StartCoroutine(Fall(direction));
    }

    /// <summary>Felled: the wood goes into the inventory (like gathering fiber), the sticks still fall as pickups.</summary>
    GameObject LogPrefab()
    {
        if (woodPrefab != null) return woodPrefab;
        if (string.IsNullOrWhiteSpace(woodItem)) return null;
        InventoryItemData data = InventoryItemData.Find(woodItem.Trim());
        return data != null ? data.worldPrefab : null;
    }

    /// <summary>The logs: laid along the trunk where the tree lies (or stands), to be picked up with F.</summary>
    void DropLogs()
    {
        GameObject log = LogPrefab();
        if (log == null || woodGiven) return;
        woodGiven = true;
        int count = Random.Range(Mathf.Min(woodAmount.x, woodAmount.y), Mathf.Max(woodAmount.x, woodAmount.y) + 1);
        if (count <= 0) return;
        Vector3 size = GetBounds().size;
        float height = Mathf.Max(2f, Mathf.Max(size.x, Mathf.Max(size.y, size.z)));   // the tree's length, standing or lying
        Vector3 along = transform.up;                                       // the trunk, standing or lying
        Vector3 across = Vector3.Cross(along, Vector3.up);
        if (across.sqrMagnitude < 0.01f) across = transform.right;
        across.Normalize();
        Vector3 flat = Vector3.ProjectOnPlane(along, Vector3.up);
        Quaternion lie = flat.sqrMagnitude > 0.01f ? Quaternion.LookRotation(flat.normalized, Vector3.up) : transform.rotation;
        for (int i = 0; i < count; i++)
        {
            float k = (i + 0.5f) / count;
            Vector3 p = transform.position + along * Mathf.Lerp(0.5f, height * 0.45f, k) + across * Random.Range(-0.3f, 0.3f) + Vector3.up * 0.35f;
            GameObject piece = Instantiate(log, p, lie * Quaternion.Euler(0f, Random.Range(-25f, 25f), 0f));
            piece.name = log.name;
        }
        Debug.Log($"[World] {displayName} came down: {count} logs of {woodItem}", this);
    }

    void GiveWood()
    {
        if (woodGiven || string.IsNullOrWhiteSpace(woodItem)) return;
        woodGiven = true;
        int want = Random.Range(Mathf.Min(woodAmount.x, woodAmount.y), Mathf.Max(woodAmount.x, woodAmount.y) + 1);
        if (want <= 0) return;
        InventoryItemCounter counter = FindAnyObjectByType<InventoryItemCounter>();
        if (counter == null) { Debug.LogWarning("TreeObject: no InventoryItemCounter in the scene, no wood given.", this); return; }

        string item = woodItem.Trim();
        int added = counter.AddItem(item, want);
        if (added > 0)
        {
            BuildingPlacer.ShowMessage($"+{added} {item}  ({counter.GetCount(item)})", 2f);
            Debug.Log($"[Inventory] {displayName} felled: {item} x{added}", this);
        }
        else BuildingPlacer.ShowMessage($"No room for {item}", 2f);
    }

    IEnumerator Fall(Vector3 direction)
    {
        falling = true;
        PlaySound(fallSound, transform.position);

        foreach (MeshCollider mc in GetComponentsInChildren<MeshCollider>()) mc.convex = true; // a moving body needs convex colliders
        if (!TryGetComponent(out Rigidbody rb)) rb = gameObject.AddComponent<Rigidbody>();
        rb.isKinematic = false;
        rb.mass = fallMass;
        rb.interpolation = RigidbodyInterpolation.Interpolate;

        Vector3 push = Vector3.ProjectOnPlane(direction, Vector3.up);
        if (push.sqrMagnitude < 0.0001f) push = transform.forward;
        Bounds b = GetBounds();
        rb.AddForceAtPosition(push.normalized * fallPush * fallMass, new Vector3(b.center.x, b.max.y, b.center.z), ForceMode.Impulse);

        // Let it come down first: "Time On Ground" counts from when it has landed (so 0 still shows the fall).
        for (float t = 0f; t < 6f && Vector3.Angle(transform.up, Vector3.up) < 60f; t += Time.deltaTime) yield return null;
        for (float t = 0f; t < 0.75f && rb != null && rb.linearVelocity.sqrMagnitude > 0.09f; t += Time.deltaTime) yield return null;
        yield return new WaitForSeconds(timeOnGround);
        DropLogs();
        Shatter();
    }
}

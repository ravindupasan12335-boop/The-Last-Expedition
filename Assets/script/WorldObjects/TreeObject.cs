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
    [Tooltip("Kept for old prefabs; the fall is a hinge around the stump now (tall trees fall slower by themselves).")]
    public float fallMass = 150f;
    [Tooltip("How hard the first push is (degrees per second added to the start of the fall), away from the hit.")]
    public float fallPush = 4f;
    [Tooltip("Small bounce when it hits the ground (degrees).")]
    public float landingBounce = 3f;
    public AudioClip landSound;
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

    [Header("Tree: Regrow")]
    [Tooltip("Grows back where it stood after being chopped down (like the palm trees).")]
    public bool regrows = true;
    [Tooltip("Minutes before it grows back, random between X and Y for every tree.")]
    public Vector2 regrowMinutes = new Vector2(50f, 60f);
    [Tooltip("Seconds the new tree takes to grow up to full size.")]
    public float regrowGrowSeconds = 2f;

    bool falling;
    bool woodGiven;

    // How the tree stood before it was chopped, to put it back exactly like that when it regrows.
    bool homeSaved, hadBody, bodyKinematic, bodyCollides;
    Vector3 homePos, homeScale;
    Quaternion homeRot, visualRot;
    GameObject[] homeDrops;
    Collider[] homeColliders;
    bool[] colliderOn;
    Renderer[] homeRenderers;
    bool[] rendererOn;

    protected virtual void Awake() => SaveHome();

    void SaveHome()
    {
        homePos = transform.position;
        homeRot = transform.rotation;
        homeScale = transform.localScale;
        if (transform.childCount > 0) visualRot = transform.GetChild(0).localRotation;
        homeDrops = spawnOnBreak != null ? (GameObject[])spawnOnBreak.Clone() : null;
        homeColliders = GetComponentsInChildren<Collider>(true);
        colliderOn = System.Array.ConvertAll(homeColliders, c => c.enabled);
        homeRenderers = GetComponentsInChildren<Renderer>(true);
        rendererOn = System.Array.ConvertAll(homeRenderers, r => r.enabled);
        hadBody = TryGetComponent(out Rigidbody rb);
        if (hadBody) { bodyKinematic = rb.isKinematic; bodyCollides = rb.detectCollisions; }
        homeSaved = true;
    }

    /// <summary>Chopped down: instead of being deleted, the tree hides and grows back later.</summary>
    protected override void RemoveAfterBreak()
    {
        if (!regrows || !homeSaved) { base.RemoveAfterBreak(); return; }
        foreach (Renderer r in homeRenderers) if (r != null) r.enabled = false;
        foreach (Collider c in homeColliders) if (c != null) c.enabled = false;
        StartCoroutine(RegrowLater());
    }

    IEnumerator RegrowLater()
    {
        float minutes = Random.Range(Mathf.Min(regrowMinutes.x, regrowMinutes.y), Mathf.Max(regrowMinutes.x, regrowMinutes.y));
        yield return new WaitForSeconds(Mathf.Max(0f, minutes * 60f));
        while (PlayerTooClose()) yield return new WaitForSeconds(5f);   // never grow up inside the player

        // Back to how it stood, unchopped.
        transform.SetPositionAndRotation(homePos, homeRot);
        if (transform.childCount > 0) transform.GetChild(0).localRotation = visualRot;
        HitsTaken = 0;
        IsBroken = false;
        falling = false;
        woodGiven = false;
        spawnOnBreak = homeDrops != null ? (GameObject[])homeDrops.Clone() : null;
        if (TryGetComponent(out Rigidbody rb))
        {
            if (!hadBody) Destroy(rb);   // the fall added it (fruit trees)
            else { rb.isKinematic = bodyKinematic; rb.detectCollisions = bodyCollides; }
        }

        // Grow up from the ground, then become solid again.
        for (int i = 0; i < homeRenderers.Length; i++) if (homeRenderers[i] != null) homeRenderers[i].enabled = rendererOn[i];
        for (float t = 0f; t < regrowGrowSeconds; t += Time.deltaTime)
        {
            transform.localScale = homeScale * Mathf.Lerp(0.05f, 1f, Mathf.SmoothStep(0f, 1f, t / regrowGrowSeconds));
            yield return null;
        }
        transform.localScale = homeScale;
        for (int i = 0; i < homeColliders.Length; i++) if (homeColliders[i] != null) homeColliders[i].enabled = colliderOn[i];
        Debug.Log($"[World] {displayName} grew back", this);
    }

    bool PlayerTooClose()
    {
        Camera cam = Camera.main;
        if (cam == null) return false;
        Vector3 d = cam.transform.position - homePos;
        d.y = 0f;
        return d.sqrMagnitude < 4f * 4f;
    }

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
            Debug.Log($"[Inventory] {displayName} felled: {item} x{added}", this);
        }
        else BuildingPlacer.ShowMessage($"No room for {item}", 2f);
    }

    /// <summary>
    /// The fall: a hinge around the stump, tipping away from the hit and speeding up like a real trunk
    /// (no rigidbody, so it can't spin like a top or roll away). It stops where the ground is, bounces a little,
    /// lies there for Time On Ground, then turns into logs.
    /// </summary>
    IEnumerator Fall(Vector3 direction)
    {
        falling = true;
        PlaySound(fallSound, transform.position);
        WoodChopFX.TreeFalls(gameObject); // leaves shower off the canopy as it falls
        if (TryGetComponent(out Rigidbody rb)) { rb.isKinematic = true; rb.detectCollisions = false; }
        foreach (Collider c in GetComponentsInChildren<Collider>()) c.enabled = false;   // don't shove the player around

        Vector3 dir = Vector3.ProjectOnPlane(direction, Vector3.up);
        if (dir.sqrMagnitude < 0.0001f) dir = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
        dir.Normalize();
        Vector3 axis = Vector3.Cross(Vector3.up, dir).normalized;
        Vector3 pivot = transform.position;
        Bounds b = GetBounds();
        float length = Mathf.Max(1f, b.max.y - pivot.y);
        float target = GroundAngle(pivot, dir, length, b);

        float angle = 0f;
        float speed = 6f + fallPush * 2f;                       // degrees / second
        float accel = 1.5f * 9.81f / length * Mathf.Rad2Deg;    // falling rod: alpha = 3g/2L * sin(angle)
        for (float t = 0f; angle < target && t < 12f; t += Time.deltaTime)
        {
            speed += accel * Mathf.Sin(Mathf.Max(angle, 2f) * Mathf.Deg2Rad) * Time.deltaTime;
            float step = Mathf.Min(speed * Time.deltaTime, target - angle);
            transform.RotateAround(pivot, axis, step);
            angle += step;
            yield return null;
        }
        PlaySound(landSound, pivot + dir * length * 0.6f);

        // Bounce: up a little and back down.
        float bounce = Mathf.Min(landingBounce, target * 0.1f);
        for (float t = 0f; t < 0.35f; t += Time.deltaTime)
        {
            float a = Mathf.Sin(t / 0.35f * Mathf.PI) * bounce;
            float delta = (target - a) - angle;
            transform.RotateAround(pivot, axis, delta);
            angle += delta;
            yield return null;
        }
        transform.RotateAround(pivot, axis, target - angle);

        yield return new WaitForSeconds(timeOnGround);
        DropLogs();
        Shatter();
    }

    /// <summary>How far it can tip (degrees from upright) before the trunk line meets the ground.</summary>
    float GroundAngle(Vector3 pivot, Vector3 dir, float length, Bounds b)
    {
        float best = 88f;
        int mask = ~0;
        for (int i = 1; i <= 4; i++)
        {
            float d = length * i / 4f;
            Vector3 from = pivot + dir * d + Vector3.up * (length + 5f);
            RaycastHit[] hits = Physics.RaycastAll(from, Vector3.down, length * 2f + 10f, mask, QueryTriggerInteraction.Ignore);
            System.Array.Sort(hits, (x, y) => x.distance.CompareTo(y.distance));
            foreach (RaycastHit hit in hits)
            {
                if (hit.collider.transform.IsChildOf(transform)) continue;
                if (hit.collider.attachedRigidbody != null && !hit.collider.attachedRigidbody.isKinematic) continue;
                float rise = hit.point.y - pivot.y;
                float a = Mathf.Atan2(d, Mathf.Max(rise, -d)) * Mathf.Rad2Deg;   // angle from upright to reach that point
                best = Mathf.Min(best, a);
                break;
            }
        }
        // The crown rests on its branches: stop a bit before the trunk line touches the ground.
        float crown = Mathf.Max(b.size.x, b.size.z) * 0.25f;
        best -= Mathf.Atan2(crown, length) * Mathf.Rad2Deg * 0.5f;
        return Mathf.Clamp(best, 45f, 100f);
    }
}

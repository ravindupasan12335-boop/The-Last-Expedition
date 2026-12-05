using System.Collections;
using UnityEngine;

/// <summary>
/// BRANCH: a plant you chop for a building material - bamboo (drops bamboo poles) and banana plants
/// (drop banana leaves, and a bunch of bananas when cut down).
/// Every axe hit shakes it and knocks "Per Hit" Harvest Prefabs loose: they fall to the ground and you pick them up
/// with F (nothing goes into the inventory by itself). After "Hits To Break" hits it's cut down: "On Cut Down" more
/// fall, plus the Bonus Prefab (the banana bunch), then it tips over and sinks away, its colliders switch off,
/// and it grows back after "Regrow Seconds".
/// No Harvest Prefab = the item goes straight into the inventory instead.
/// The colliders are only on the stems (capsules), so you bump into the stalks, not the leaves.
///
/// Made by Tools > The Last Expedition > World Objects > Setup Bamboo And Banana.
/// </summary>
public class HarvestPlantObject : WorldObject
{
    [Header("Harvest")]
    [Tooltip("Inventory item it gives (Bamboo, Banana Leaf...). Only used when there's no Harvest Prefab.")]
    public string harvestItem = "Bamboo";
    [Tooltip("Pickup that falls off (bamboo pole, banana leaf): picked up by hand with F.")]
    public GameObject harvestPrefab;
    [Tooltip("Dropped on every hit (random between X and Y).")]
    public Vector2Int perHit = new Vector2Int(1, 1);
    [Tooltip("Extra dropped by the last hit, when it comes down (random between X and Y).")]
    public Vector2Int onCutDown = new Vector2Int(1, 2);
    [Tooltip("Something else that falls when it comes down (the banana bunch). Optional.")]
    public GameObject bonusPrefab;
    public Vector2Int bonusOnCutDown = new Vector2Int(1, 1);
    [Tooltip("Height range (metres above its foot) the pickups fall from.")]
    public Vector2 dropHeight = new Vector2(1f, 2f);
    [Tooltip("Seconds until a cut plant has grown back. 0 = never (it's removed).")]
    public float regrowSeconds = 600f;
    [Tooltip("Seconds it takes to tip over and sink away when cut.")]
    public float collapseSeconds = 1.2f;
    public AudioClip harvestSound;

    Transform visual;
    Vector3 visualPos, visualScale;
    Quaternion visualRot;
    Collider[] colliders;

    void Reset()
    {
        displayName = "Bamboo";
        breakable = true;
        hitsToBreak = 4;
        hitShakeAngle = 3f;
        hitShakeDuration = 0.3f;
        paintSpacing = 3f;
        paintAlignToSurface = false;
        paintRandomTilt = 3f;
        paintSinkDepth = 0.05f;
    }

    void Awake()
    {
        visual = transform.childCount > 0 ? transform.GetChild(0) : null;
        if (visual != null) { visualPos = visual.localPosition; visualRot = visual.localRotation; visualScale = visual.localScale; }
        colliders = GetComponentsInChildren<Collider>(true);
    }

    protected override void OnHit(Vector3 point, Vector3 direction)
    {
        if (!IsBroken && HitsLeft > 0) Give(perHit, direction);
    }

    protected override void OnBreak(Vector3 point, Vector3 direction)
    {
        Give(onCutDown, direction);
        Drop(bonusPrefab, Roll(bonusOnCutDown), direction);
        StartCoroutine(Collapse(direction));
    }

    static int Roll(Vector2Int r) => Random.Range(Mathf.Min(r.x, r.y), Mathf.Max(r.x, r.y) + 1);

    /// <summary>Pickups fall out of the plant towards the player (the side the hit came from).</summary>
    void Drop(GameObject prefab, int count, Vector3 hitDirection)
    {
        if (prefab == null || count <= 0) return;
        Vector3 toward = -hitDirection; toward.y = 0f;
        toward = toward.sqrMagnitude > 0.0001f ? toward.normalized : transform.forward;
        float spread = 0.5f;
        foreach (Collider c in colliders)
            if (c != null) spread = Mathf.Max(spread, new Vector2(c.bounds.center.x - transform.position.x, c.bounds.center.z - transform.position.z).magnitude);
        for (int i = 0; i < count; i++)
        {
            Vector3 side = Vector3.Cross(Vector3.up, toward) * Random.Range(-0.6f, 0.6f);
            Vector3 p = transform.position + (toward * Random.Range(0.3f, 0.9f) + side) * spread
                        + Vector3.up * Random.Range(dropHeight.x, dropHeight.y);
            Quaternion rot = Quaternion.Euler(Random.Range(-20f, 20f), Random.Range(0f, 360f), Random.Range(-20f, 20f));
            GameObject piece = Instantiate(prefab, p, rot);
            piece.name = prefab.name;
            if (piece.TryGetComponent(out Rigidbody rb) && !rb.isKinematic)
            {
                rb.linearVelocity = toward * Random.Range(0.5f, 1.5f);
                rb.angularVelocity = Random.insideUnitSphere * 2f;
            }
        }
        PlaySound(harvestSound, transform.position);
    }

    void Give(Vector2Int range, Vector3 hitDirection)
    {
        int want = Roll(range);
        if (harvestPrefab != null) { Drop(harvestPrefab, want, hitDirection); return; }
        if (want <= 0 || string.IsNullOrWhiteSpace(harvestItem)) return;
        InventoryItemCounter counter = FindAnyObjectByType<InventoryItemCounter>();
        if (counter == null) { Debug.LogWarning($"{name}: no InventoryItemCounter in the scene.", this); return; }
        string item = harvestItem.Trim();
        int added = counter.AddItem(item, want);
        if (added > 0)
        {
            PlaySound(harvestSound, transform.position);
            BuildingPlacer.ShowMessage($"+{added} {item}  ({counter.GetCount(item)})", 1.5f);
            Debug.Log($"[Inventory] {displayName}: {item} x{added}", this);
        }
        else BuildingPlacer.ShowMessage($"No room for {item}", 1.5f);
    }

    IEnumerator Collapse(Vector3 direction)
    {
        foreach (Collider c in colliders) if (c != null) c.enabled = false;
        if (visual != null)
        {
            Vector3 away = direction; away.y = 0f;
            if (away.sqrMagnitude < 0.0001f) away = transform.forward;
            Vector3 axis = transform.InverseTransformDirection(Vector3.Cross(Vector3.up, away.normalized));
            float height = Mathf.Max(1f, GetBounds().size.y);
            for (float t = 0f; t < collapseSeconds; t += Time.deltaTime)
            {
                float k = t / collapseSeconds;
                visual.localRotation = Quaternion.AngleAxis(80f * k * k, axis) * visualRot;     // tips over, faster and faster
                visual.localPosition = visualPos + Vector3.down * height * 0.25f * k * k;    // and sinks into the undergrowth
                visual.localScale = visualScale * Mathf.Lerp(1f, 0.6f, k);
                yield return null;
            }
            visual.gameObject.SetActive(false);
        }
        PlaySound(breakSound, transform.position);
        SpawnEffect(breakEffect, transform.position + Vector3.up * 0.3f, Vector3.up);

        if (regrowSeconds <= 0f) { Destroy(gameObject); yield break; }
        yield return new WaitForSeconds(regrowSeconds);

        // grows back from small
        if (visual != null)
        {
            visual.localRotation = visualRot;
            visual.localPosition = visualPos;
            visual.localScale = visualScale * 0.2f;
            visual.gameObject.SetActive(true);
            for (float t = 0f; t < 3f; t += Time.deltaTime)
            {
                visual.localScale = visualScale * Mathf.Lerp(0.2f, 1f, Mathf.SmoothStep(0f, 1f, t / 3f));
                yield return null;
            }
            visual.localScale = visualScale;
        }
        foreach (Collider c in colliders) if (c != null) c.enabled = true;
        HitsTaken = 0;
        IsBroken = false;
    }
}

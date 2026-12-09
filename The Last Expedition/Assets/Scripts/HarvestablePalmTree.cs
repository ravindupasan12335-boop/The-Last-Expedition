using System.Collections.Generic;
using UnityEngine;

public class HarvestablePalmTree : MonoBehaviour
{
    [Header("Tree Health")]
    [SerializeField] private int maxHealth = 100;
    private int currentHealth;
    private bool isFelled = false;
    private bool isInteractable = true;

    [Header("Replacement & Drops")]
    [SerializeField] private GameObject stumpPrefab;
    [SerializeField] private GameObject woodPrefab;
    [SerializeField] private GameObject leafPrefab;

    [Tooltip("The log pickup (1 Wood each). Empty = the Wood item's World Prefab (Resources/Items/Wood), the same log other trees drop.")]
    [SerializeField] private GameObject logPrefab;

    [Header("Drop Amounts (random between X and Y)")]
    [SerializeField] private Vector2Int stickAmount = new Vector2Int(4, 6);
    [SerializeField] private Vector2Int leafAmountRange = new Vector2Int(4, 5);
    [SerializeField] private Vector2Int logAmount = new Vector2Int(3, 4);

    [Header("Spawn Heights & Spread")]
    [SerializeField] private Transform woodSpawnPoint;
    [SerializeField] private Transform leafSpawnPoint;
    [SerializeField] private float woodScatterRadius = 0.8f;
    [SerializeField] private float leafScatterRadius = 1.6f;

    [Header("Falling Tree Motion & Cleanup")]
    [Tooltip("Seconds before the felled tree is destroyed after being cut down.")]
    [SerializeField] private float fallDespawnDelay = 5f;
    [Tooltip("Starting tip speed in degrees/sec.")]
    [SerializeField] private float initialFallSpeed = 15f;
    [Tooltip("How fast the tipping speeds up (degrees/sec^2).")]
    [SerializeField] private float fallAcceleration = 95f;
    [Tooltip("Max angle in degrees before the tree stops tilting and drops straight through the terrain.")]
    [SerializeField] private float maxFallAngle = 100f;
    [Tooltip("Downward gravity acceleration once the tree nears horizontal so it falls through the terrain.")]
    [SerializeField] private float fallThroughGravity = 6f;

    [Header("Drop Friction & Anti-Roll")]
    [SerializeField] private float dropLinearDamping = 0.8f;
    [SerializeField] private float dropAngularDamping = 3.5f;

    [Header("Attached Canopy Coconuts")]
    [SerializeField] private List<Rigidbody> attachedCoconuts = new List<Rigidbody>();

    [Header("Coconuts: Drink / Eat (shared by every coconut from this tree)")]
    [Tooltip("Played when you drink a fresh coconut (right click while holding it).")]
    [SerializeField] private AudioClip coconutDrinkSound;
    [Tooltip("Played when you eat the inside of an empty coconut (second right click).")]
    [SerializeField] private AudioClip coconutEatSound;
    [Range(0f, 1f)] [SerializeField] private float coconutSoundVolume = 1f;
    [Range(0f, 100f)] [SerializeField] private float coconutWaterPercent = 25f;
    [Range(0f, 100f)] [SerializeField] private float coconutHungerPercent = 35f;
    [Tooltip("Weight of a fallen coconut when picked up (kg).")]
    [SerializeField] private float coconutWeight = 1f;
    [Tooltip("Biggest side of the coconut while held in the hand (metres).")]
    [SerializeField] private float coconutSizeInHand = 0.25f;

    private TreeRegrowAnchor regrowAnchor;
    private readonly List<Collider> treeColliders = new List<Collider>();

    private Vector3 fallPivot;
    private Vector3 fallTipAxis;
    private float currentFallAngle;
    private float currentAngularSpeed;
    private float currentDropSpeed;

    private static readonly List<Collider> activeWoodAndLeafColliders = new List<Collider>();
    private static PhysicsMaterial highFrictionMaterial;

    private void Awake()
    {
        currentHealth = maxHealth;

        // Lock all non-coconut Rigidbodies (root or child) so the tree never tips on slopes
        foreach (Rigidbody rb in GetComponentsInChildren<Rigidbody>())
        {
            if (IsPartOfAttachedCoconut(rb.transform))
            {
                rb.isKinematic = true;
            }
            else
            {
                rb.isKinematic = true;
                rb.useGravity = false;
                rb.interpolation = RigidbodyInterpolation.None;
                rb.constraints = RigidbodyConstraints.FreezeAll;
            }
        }

        foreach (Collider col in GetComponentsInChildren<Collider>())
        {
            if (col.enabled && !IsPartOfAttachedCoconut(col.transform))
            {
                treeColliders.Add(col);
            }
        }
    }

    private void Update()
    {
        if (!isFelled) return;

        // 1. Smoothly accelerate tipping over from the base pivot
        if (currentFallAngle < maxFallAngle)
        {
            currentAngularSpeed += fallAcceleration * Time.deltaTime;
            float angleStep = Mathf.Min(currentAngularSpeed * Time.deltaTime, maxFallAngle - currentFallAngle);
            transform.RotateAround(fallPivot, fallTipAxis, angleStep);
            currentFallAngle += angleStep;
        }

        // 2. Once near horizontal, drop straight down through the terrain
        if (currentFallAngle >= 80f)
        {
            currentDropSpeed += fallThroughGravity * Time.deltaTime;
            transform.position += Vector3.down * (currentDropSpeed * Time.deltaTime);
        }
    }

    /// <summary>
    /// How much bigger/smaller this tree is than its prefab (the Tree Brush's random size; 1 = normal).
    /// The tree prefabs have a root scale of 1, so this is simply the tree's world scale.
    /// </summary>
    private Vector3 SizeFactor
    {
        get
        {
            Vector3 s = transform.lossyScale;
            return new Vector3(Mathf.Max(0.01f, Mathf.Abs(s.x)), Mathf.Max(0.01f, Mathf.Abs(s.y)), Mathf.Max(0.01f, Mathf.Abs(s.z)));
        }
    }

    public void SetAnchor(TreeRegrowAnchor anchor)
    {
        regrowAnchor = anchor;
    }

    public void SetInteractable(bool interactable)
    {
        isInteractable = interactable;

        foreach (Collider col in treeColliders)
        {
            if (col != null)
            {
                col.enabled = interactable;
            }
        }
    }

    public void TakeAxeDamage(int damage)
    {
        if (isFelled || !isInteractable) return;

        currentHealth -= damage;
        NatureAudio.Chop(gameObject, transform.position + Vector3.up * 1.2f); // the palm's own chop sound
        Debug.Log($"{gameObject.name} took {damage} axe damage. Remaining HP: {Mathf.Max(0, currentHealth)}");

        if (currentHealth <= 0)
        {
            FellTree();
        }
    }

    private void FellTree()
    {
        isFelled = true;

        // Use the anchor's exact position/rotation if linked, otherwise use the tree's current base
        Vector3 anchorPos = regrowAnchor != null ? regrowAnchor.transform.position : transform.position;
        Quaternion anchorRot = regrowAnchor != null ? regrowAnchor.transform.rotation : transform.rotation;

        // Spawn points are children, so they already follow the tree's size; the fallback heights scale too.
        Vector3 size = SizeFactor;
        Vector3 baseWoodPos = woodSpawnPoint != null
            ? woodSpawnPoint.position
            : anchorPos + Vector3.up * (2f * size.y);
        Vector3 baseLeafPos = leafSpawnPoint != null
            ? leafSpawnPoint.position
            : anchorPos + Vector3.up * (6f * size.y);

        // 1. Detach hanging coconuts so they drop freely
        foreach (Rigidbody coconutRb in attachedCoconuts)
        {
            ReleaseCoconut(coconutRb, Random.insideUnitSphere * 1.2f);
        }
        attachedCoconuts.Clear();

        // 2. Disable all remaining tree colliders so the falling trunk collides with nothing
        foreach (Collider col in GetComponentsInChildren<Collider>())
        {
            col.enabled = false;
        }

        // 3. Pick a random fall direction around the base pivot
        fallPivot = anchorPos;
        Vector3 fallDir = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward;
        fallTipAxis = Vector3.Cross(Vector3.up, fallDir).normalized;
        currentFallAngle = 0f;
        currentAngularSpeed = initialFallSpeed;
        currentDropSpeed = 0f;
        WoodChopFX.TreeFalls(gameObject); // leaves shower off the canopy as it falls

        // 4. Spawn stump right on the anchor spot
        GameObject spawnedStump = null;
        if (stumpPrefab != null)
        {
            spawnedStump = Instantiate(stumpPrefab, anchorPos, anchorRot);
            // A bigger or smaller tree leaves a matching stump.
            spawnedStump.transform.localScale = Vector3.Scale(spawnedStump.transform.localScale, size);
        }

        // 5. Spawn wood sticks and palm leaves from their saved heights
        SpawnDrops(woodPrefab, Roll(stickAmount), baseWoodPos, woodScatterRadius);
        SpawnDrops(leafPrefab, Roll(leafAmountRange), baseLeafPos, leafScatterRadius);
        SpawnLogs(anchorPos, fallDir, size.y);

        // 6. Tell the stationary anchor to start the regrowth countdown
        if (regrowAnchor != null)
        {
            regrowAnchor.NotifyTreeChopped(spawnedStump);
        }

        // 7. Completely destroy this fallen tree after the fall delay
        Destroy(gameObject, fallDespawnDelay);
    }

    /// <summary>
    /// A thrown rock hit something on this tree: if it was a hanging coconut, that one coconut falls down.
    /// The tree itself (health, colliders, other coconuts) is not touched. Returns true if a coconut fell.
    /// </summary>
    public bool TryKnockDownCoconut(Collider hitCollider, Vector3 push)
    {
        if (isFelled || hitCollider == null) return false;

        for (int i = attachedCoconuts.Count - 1; i >= 0; i--)
        {
            Rigidbody coconutRb = attachedCoconuts[i];
            if (coconutRb == null) continue;
            Transform t = hitCollider.transform;
            if (t != coconutRb.transform && !t.IsChildOf(coconutRb.transform)) continue;

            attachedCoconuts.RemoveAt(i);
            ReleaseCoconut(coconutRb, push);
            return true;
        }
        return false;
    }

    /// <summary>Unhooks a coconut from the canopy, lets physics drop it, and makes it a pickable / drinkable coconut.</summary>
    private void ReleaseCoconut(Rigidbody coconutRb, Vector3 push)
    {
        if (coconutRb == null) return;
        Vector3 size = SizeFactor;
        coconutRb.transform.SetParent(null, true);
        // Coconuts keep their normal size even when the tree was planted bigger or smaller.
        Vector3 s = coconutRb.transform.localScale;
        coconutRb.transform.localScale = new Vector3(s.x / size.x, s.y / size.y, s.z / size.z);
        coconutRb.isKinematic = false;
        coconutRb.useGravity = true;
        coconutRb.interpolation = RigidbodyInterpolation.Interpolate;
        coconutRb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        MakeCoconutPickable(coconutRb.gameObject);
        coconutRb.WakeUp();
        if (push.sqrMagnitude > 0f) coconutRb.AddForce(push, ForceMode.Impulse);
    }

    /// <summary>Hanging coconuts can't be grabbed; once on the ground they become hand items (F) you can drink / eat.</summary>
    private void MakeCoconutPickable(GameObject coconut)
    {
        if (coconut.GetComponent<CoconutObject>() != null) return;
        CoconutObject c = coconut.AddComponent<CoconutObject>(); // also adds its Liftable Object
        c.Setup(coconutDrinkSound, coconutEatSound, coconutWaterPercent, coconutHungerPercent, coconutSoundVolume);

        LiftableObject l = coconut.GetComponent<LiftableObject>();
        l.objectName = c.CurrentName;
        l.weight = coconutWeight;
        l.holdInHand = true;
        l.maxSizeInHand = coconutSizeInHand;
        coconut.GetComponent<Rigidbody>().mass = Mathf.Max(0.1f, coconutWeight);
    }

    private bool IsPartOfAttachedCoconut(Transform target)
    {
        foreach (Rigidbody coconutRb in attachedCoconuts)
        {
            if (coconutRb == null) continue;
            if (target == coconutRb.transform || target.IsChildOf(coconutRb.transform))
            {
                return true;
            }
        }
        return false;
    }

    private static int Roll(Vector2Int r) => Random.Range(Mathf.Min(r.x, r.y), Mathf.Max(r.x, r.y) + 1);

    /// <summary>The logs: laid on the ground along the line the trunk falls, like the other trees' logs.</summary>
    private void SpawnLogs(Vector3 basePos, Vector3 fallDir, float height)
    {
        GameObject log = logPrefab;
        if (log == null)
        {
            InventoryItemData wood = InventoryItemData.Find("Wood");
            log = wood != null ? wood.worldPrefab : null;
        }
        int count = Roll(logAmount);
        if (log == null || count <= 0) return;

        Vector3 across = Vector3.Cross(Vector3.up, fallDir).normalized;
        Quaternion lie = Quaternion.LookRotation(fallDir, Vector3.up);
        for (int i = 0; i < count; i++)
        {
            float d = Mathf.Lerp(1.2f, 4.5f * Mathf.Max(0.6f, height), (i + 0.5f) / count);
            Vector3 p = basePos + fallDir * d + across * Random.Range(-0.4f, 0.4f);
            // sit on the ground under that spot (terrain or rocks), not inside a slope
            if (Physics.Raycast(p + Vector3.up * 6f, Vector3.down, out RaycastHit hit, 15f, ~0, QueryTriggerInteraction.Ignore)
                && !hit.transform.IsChildOf(transform))
                p.y = hit.point.y;
            GameObject piece = Instantiate(log, p + Vector3.up * 0.4f, lie * Quaternion.Euler(0f, Random.Range(-25f, 25f), 0f));
            piece.name = log.name;
            RegisterStickOrLeafDrop(piece);
        }
    }

    private void SpawnDrops(GameObject prefab, int count, Vector3 centerPos, float radius)
    {
        if (prefab == null) return;

        for (int i = 0; i < count; i++)
        {
            Vector2 circle = Random.insideUnitCircle * radius;
            Vector3 spawnPos = centerPos + new Vector3(circle.x, Random.Range(-0.25f, 0.35f), circle.y);
            Quaternion randomRot = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);

            GameObject drop = Instantiate(prefab, spawnPos, randomRot);
            RegisterStickOrLeafDrop(drop);

            if (drop.TryGetComponent(out Rigidbody rb))
            {
                rb.isKinematic = false;
                rb.useGravity = true;
                rb.linearDamping = dropLinearDamping;
                rb.angularDamping = dropAngularDamping;
                rb.AddForce(new Vector3(circle.x, 0.5f, circle.y), ForceMode.Impulse);
            }
        }
    }

    private void RegisterStickOrLeafDrop(GameObject dropObj)
    {
        if (dropObj == null) return;

        activeWoodAndLeafColliders.RemoveAll(c => c == null);

        Collider[] dropColliders = dropObj.GetComponentsInChildren<Collider>();
        ApplyHighFrictionMaterial(dropColliders);

        foreach (Collider dropCol in dropColliders)
        {
            if (dropCol == null || !dropCol.enabled) continue;

            foreach (Collider existingCol in activeWoodAndLeafColliders)
            {
                if (existingCol != null && existingCol.enabled)
                {
                    Physics.IgnoreCollision(dropCol, existingCol, true);
                }
            }

            activeWoodAndLeafColliders.Add(dropCol);
        }
    }

    private static PhysicsMaterial GetHighFrictionMaterial()
    {
        if (highFrictionMaterial == null)
        {
            highFrictionMaterial = new PhysicsMaterial("WoodHighFriction")
            {
                dynamicFriction = 0.95f,
                staticFriction = 0.95f,
                bounciness = 0f,
                frictionCombine = PhysicsMaterialCombine.Maximum,
                bounceCombine = PhysicsMaterialCombine.Minimum
            };
        }

        return highFrictionMaterial;
    }

    private static void ApplyHighFrictionMaterial(Collider[] colliders)
    {
        if (colliders == null) return;

        PhysicsMaterial mat = GetHighFrictionMaterial();
        foreach (Collider col in colliders)
        {
            if (col != null)
            {
                col.sharedMaterial = mat;
            }
        }
    }
}
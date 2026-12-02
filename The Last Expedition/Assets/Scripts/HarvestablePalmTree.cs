using System.Collections.Generic;
using UnityEngine;

public class HarvestablePalmTree : MonoBehaviour
{
    [Header("Tree Health")]
    [SerializeField] private int maxHealth = 50;
    private int currentHealth;
    private bool isFelled = false;
    private bool isInteractable = true;

    [Header("Replacement & Drops")]
    [SerializeField] private GameObject stumpPrefab;
    [SerializeField] private GameObject woodPrefab;
    [SerializeField] private GameObject leafPrefab;

    [Header("Drop Amounts")]
    [SerializeField] private int woodAmount = 10;
    [SerializeField] private int leafAmount = 5;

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

        Vector3 baseWoodPos = woodSpawnPoint != null
            ? woodSpawnPoint.position
            : anchorPos + Vector3.up * 2f;
        Vector3 baseLeafPos = leafSpawnPoint != null
            ? leafSpawnPoint.position
            : anchorPos + Vector3.up * 6f;

        // 1. Detach hanging coconuts so they drop freely
        foreach (Rigidbody coconutRb in attachedCoconuts)
        {
            if (coconutRb == null) continue;
            coconutRb.transform.SetParent(null, true);
            coconutRb.isKinematic = false;
            coconutRb.useGravity = true;
            coconutRb.AddForce(Random.insideUnitSphere * 1.2f, ForceMode.Impulse);
        }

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

        // 4. Spawn stump right on the anchor spot
        GameObject spawnedStump = null;
        if (stumpPrefab != null)
        {
            spawnedStump = Instantiate(stumpPrefab, anchorPos, anchorRot);
        }

        // 5. Spawn wood sticks and palm leaves from their saved heights
        SpawnDrops(woodPrefab, woodAmount, baseWoodPos, woodScatterRadius);
        SpawnDrops(leafPrefab, leafAmount, baseLeafPos, leafScatterRadius);

        // 6. Tell the stationary anchor to start the regrowth countdown
        if (regrowAnchor != null)
        {
            regrowAnchor.NotifyTreeChopped(spawnedStump);
        }

        // 7. Completely destroy this fallen tree after the fall delay
        Destroy(gameObject, fallDespawnDelay);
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
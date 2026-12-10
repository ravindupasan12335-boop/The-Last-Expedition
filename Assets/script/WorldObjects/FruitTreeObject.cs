using UnityEngine;

/// <summary>
/// BRANCH of the tree: a fruit tree (apricot, cherry). Chopped like any tree (TreeObject: shakes, falls,
/// Wood goes straight into the inventory, then it turns into its "Spawn On Break" pieces - sticks), and:
///   - every axe hit may shake a fruit loose ("Fruit Chance Per Hit") and knock a stick down ("Stick Chance Per Hit"),
///   - when it comes down, "Fruits On Break" fall out of the crown.
/// The fruit is a normal pickup (InventoryItemObject): F puts it in the inventory, and it can be eaten.
///
/// Made by Tools > The Last Expedition > World Objects > Setup Fruit Trees.
/// </summary>
public class FruitTreeObject : TreeObject
{
    [Header("Fruit Tree: Fruit")]
    [Tooltip("The fruit pickup that falls out of the tree.")]
    public GameObject fruitPrefab;
    [Tooltip("Fruit that falls when the tree comes down (random between X and Y).")]
    public Vector2Int fruitsOnBreak = new Vector2Int(4, 8);
    [Tooltip("Chance that a hit shakes one fruit loose (0 = never, 1 = every hit).")]
    [Range(0f, 1f)] public float fruitChancePerHit = 0.5f;
    [Tooltip("Chance that a hit knocks a stick (one of the Spawn On Break pieces) out of the crown.")]
    [Range(0f, 1f)] public float stickChancePerHit = 0.4f;

    [Header("Fruit Tree: Falling")]
    [Tooltip("Slows the falling tree's turning, so it tips over instead of spinning or rolling.")]
    public float fallAngularDamping = 3f;


    protected override void OnHit(Vector3 point, Vector3 direction)
    {
        base.OnHit(point, direction);
        if (IsBroken || HitsLeft <= 0) return;
        if (Random.value < fruitChancePerHit) DropFruit(1);
        if (Random.value < stickChancePerHit && spawnOnBreak != null && spawnOnBreak.Length > 0)
            DropFromCrown(spawnOnBreak[Random.Range(0, spawnOnBreak.Length)], 1);
    }

    protected override void OnBreak(Vector3 point, Vector3 direction)
    {
        DropFruit(Random.Range(Mathf.Min(fruitsOnBreak.x, fruitsOnBreak.y), Mathf.Max(fruitsOnBreak.x, fruitsOnBreak.y) + 1));
        // The sticks fall out of the crown now, while it's still up: the fallen crown has no collider and partly
        // sinks into the ground, so pieces spawned there at the end (WorldObject.Shatter) would drop through.
        if (spawnOnBreak != null && spawnOnBreak.Length > 0)
        {
            int sticks = Random.Range(Mathf.Min(spawnCount.x, spawnCount.y), Mathf.Max(spawnCount.x, spawnCount.y) + 1);
            for (int i = 0; i < sticks; i++) DropFromCrown(spawnOnBreak[Random.Range(0, spawnOnBreak.Length)], 1);
            spawnOnBreak = null;   // nothing more when it disappears
        }
        if (fallWhenChopped) PrepareFall();
        base.OnBreak(point, direction);   // falls, then sticks
    }

    /// <summary>
    /// The trunk capsule alone is a thin pole: pushed at the crown it spins like a top around its long axis and
    /// rolls once it's down. Instead of a collider for the leaves, the falling tree gets the turning weight of its
    /// whole crown (inertia of a box the size of the tree), and damping lets it tip over and settle.
    /// Only the trunk collides; the leaves pass through things.
    /// </summary>
    void PrepareFall()
    {
        Bounds b = GetBounds();
        if (!TryGetComponent(out Rigidbody rb)) rb = gameObject.AddComponent<Rigidbody>();
        rb.isKinematic = true;   // TreeObject's fall turns it on
        rb.mass = fallMass;
        rb.angularDamping = fallAngularDamping;
        Vector3 s = b.size;      // world size; the tree stands upright, so this is its local size too
        float k = fallMass / 12f;
        rb.inertiaTensor = new Vector3(k * (s.y * s.y + s.z * s.z), k * (s.x * s.x + s.z * s.z), k * (s.x * s.x + s.y * s.y));
        rb.inertiaTensorRotation = Quaternion.identity;
    }

    /// <summary>Fruit appears in the crown and falls to the ground.</summary>
    void DropFruit(int count) => DropFromCrown(fruitPrefab, count);

    /// <summary>Pickups appear in the crown and fall to the ground.</summary>
    void DropFromCrown(GameObject prefab, int count)
    {
        if (prefab == null || count <= 0) return;
        Bounds b = GetBounds();
        for (int i = 0; i < count; i++)
        {
            Vector3 p = new Vector3(
                b.center.x + Random.Range(-0.4f, 0.4f) * b.size.x,
                Mathf.Lerp(b.center.y, b.max.y, Random.Range(0.1f, 0.7f)),
                b.center.z + Random.Range(-0.4f, 0.4f) * b.size.z);
            GameObject fruit = Instantiate(prefab, p, Random.rotation);
            if (fruit.TryGetComponent(out Rigidbody rb)) rb.linearVelocity = Random.insideUnitSphere * 0.5f;
        }
    }
}

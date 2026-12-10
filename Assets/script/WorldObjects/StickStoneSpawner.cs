using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Keeps sticks and stones lying around the player, on dry and fairly flat ground of the terrain.
///
/// - At the start it fills the area around the player.
/// - Picked-up items (F, they go into the inventory) are forgotten by the spawner, so it never touches your inventory.
///   After "Respawn Delay" seconds a new one appears somewhere out of sight (further than "Min Spawn Distance").
/// - Items left far behind (further than "Despawn Distance") are removed and new ones appear near you instead,
///   so the whole map feels full while only a few dozen objects exist at a time.
/// - Items you drop from the inventory are yours: the spawner never removes them.
///
/// Every item is a normal pickup (InventoryItemObject): sticks count as "Stick", stones as "Stone" for building.
/// </summary>
public class StickStoneSpawner : MonoBehaviour
{
    [System.Serializable]
    public class Item
    {
        public GameObject prefab;
        [Tooltip("How often this one is picked compared with the others.")]
        [Min(0f)] public float weight = 1f;
        [Tooltip("Random size (x = smallest, y = biggest).")]
        public Vector2 scale = new Vector2(0.9f, 1.15f);
        [Tooltip("How far it is pushed into the ground (metres), so it does not float.")]
        public float sink = 0.02f;
    }

    [Header("What to spawn")]
    public Item[] items;

    [Header("How many and where")]
    [Tooltip("How many sticks and stones lie around the player at once.")]
    [Min(1)] public int itemsAroundPlayer = 70;
    [Tooltip("Items are placed up to this far from the player.")]
    [Min(5f)] public float spawnRadius = 70f;
    [Tooltip("New items (after the start) only appear further away than this, so you never see them pop in.")]
    [Min(0f)] public float minSpawnDistance = 30f;
    [Tooltip("Items further than this from the player are removed (and replaced closer to the player).")]
    [Min(10f)] public float despawnDistance = 110f;
    [Tooltip("Seconds before a picked-up item is replaced.")]
    [Min(0f)] public float respawnDelay = 45f;
    [Tooltip("Smallest distance between two spawned items (metres).")]
    [Min(0f)] public float minSpacing = 1.5f;

    [Header("Ground rules")]
    [Tooltip("Terrain to spawn on. Empty = the active terrain (if the scene has one).")]
    public Terrain terrain;
    [Tooltip("Other ground to spawn on, for scenes without a terrain (a floor Plane, ground meshes...). Terrain always counts as ground.")]
    public Collider[] groundColliders;
    [Tooltip("Nothing spawns lower than this height (water / beach level).")]
    public float minHeight = 14.5f;
    [Tooltip("Nothing spawns on slopes steeper than this (degrees).")]
    [Range(0f, 90f)] public float maxSlope = 28f;
    [Tooltip("Nothing spawns inside these areas (e.g. the temple, the camp). Use box or other colliders; they can be triggers.")]
    public Collider[] keepOutAreas;
    [Tooltip("Do not spawn where something else (a rock, a building, a tree trunk) is within this distance.")]
    [Min(0f)] public float clearance = 0.6f;

    [Header("Timing")]
    [Tooltip("How often the spawner checks (seconds).")]
    [Min(0.05f)] public float checkInterval = 0.5f;
    [Tooltip("Most items placed per check after the start (keeps it smooth).")]
    [Min(1)] public int maxSpawnsPerCheck = 6;

    readonly List<GameObject> alive = new List<GameObject>();
    readonly List<float> waiting = new List<float>();   // times when picked-up items may be replaced
    readonly Collider[] overlap = new Collider[16];
    Transform player;
    float nextCheck, totalWeight;
    Transform holder;

    public int AliveCount => alive.Count;
    public IReadOnlyList<GameObject> Alive => alive;

    void Start()
    {
        if (terrain == null) terrain = Terrain.activeTerrain;
        totalWeight = 0f;
        if (items != null) foreach (Item i in items) if (i.prefab != null) totalWeight += i.weight;
        holder = new GameObject("Spawned Sticks And Stones").transform;
        holder.SetParent(transform, false);
        FindPlayer();
        if (player != null) Fill(itemsAroundPlayer * 20, itemsAroundPlayer, 3f);
    }

    void FindPlayer()
    {
        var p = FindAnyObjectByType<Cube_Player_Movement>();
        if (p != null) player = p.transform;
    }

    void Update()
    {
        if (Time.time < nextCheck) return;
        nextCheck = Time.time + checkInterval;
        if (terrain == null) terrain = Terrain.activeTerrain;
        if (player == null) { FindPlayer(); if (player == null) return; if (alive.Count == 0) Fill(itemsAroundPlayer * 20, itemsAroundPlayer, 3f); }
        if (totalWeight <= 0f) return;

        Vector3 p = player.position;
        float far = despawnDistance * despawnDistance;
        for (int i = alive.Count - 1; i >= 0; i--)
        {
            GameObject g = alive[i];
            if (g == null) { alive.RemoveAt(i); continue; }
            // Hidden = picked up into the inventory: it belongs to the player now.
            if (!g.activeSelf || g.transform.parent != holder) { alive.RemoveAt(i); waiting.Add(Time.time + respawnDelay); continue; }
            Vector3 d = g.transform.position - p; d.y = 0f;
            if (d.sqrMagnitude > far) { Destroy(g); alive.RemoveAt(i); }
        }
        waiting.RemoveAll(t => t <= Time.time);

        int wanted = itemsAroundPlayer - waiting.Count - alive.Count;
        if (wanted > 0) Fill(maxSpawnsPerCheck * 12, Mathf.Min(wanted, maxSpawnsPerCheck), minSpawnDistance);
    }

    /// Tries up to "tries" random spots and places at most "count" items.
    void Fill(int tries, int count, float minDistance)
    {
        if (player == null || totalWeight <= 0f) return;
        int placed = 0;
        for (int t = 0; t < tries && placed < count; t++)
            if (TrySpawn(minDistance)) placed++;
    }

    bool TrySpawn(float minDistance)
    {
        // Random spot in the ring around the player (even spread over the area).
        float r = Mathf.Sqrt(Random.Range(minDistance * minDistance, spawnRadius * spawnRadius));
        float a = Random.Range(0f, Mathf.PI * 2f);
        Vector3 spot = player.position + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);

        // Look straight down: the first thing hit must be ground (terrain or one of the ground colliders),
        // not a roof, a rock or a tree.
        if (!Physics.Raycast(spot + Vector3.up * 40f, Vector3.down, out RaycastHit hit, 120f, ~0, QueryTriggerInteraction.Ignore)) return false;
        if (!IsGround(hit.collider)) return false;
        // On a terrain the hit must be the ground itself, not the top of a terrain tree.
        if (hit.collider is TerrainCollider tc && tc.TryGetComponent(out Terrain land)
            && Mathf.Abs(hit.point.y - (land.SampleHeight(hit.point) + land.transform.position.y)) > 0.3f) return false;
        if (hit.point.y < minHeight) return false;
        if (Vector3.Angle(hit.normal, Vector3.up) > maxSlope) return false;
        spot = hit.point;

        if (keepOutAreas != null) foreach (Collider c in keepOutAreas)
            if (c != null && c.bounds.Contains(new Vector3(spot.x, c.bounds.center.y, spot.z))) return false;

        if (clearance > 0f)
        {
            int n = Physics.OverlapSphereNonAlloc(spot + Vector3.up * (clearance + 0.05f), clearance, overlap, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++) if (!IsGround(overlap[i])) return false;
        }

        float spacing = minSpacing * minSpacing;
        foreach (GameObject g in alive)
            if (g != null && (g.transform.position - hit.point).sqrMagnitude < spacing) return false;

        Item item = Pick();
        if (item == null) return false;
        Quaternion rot = Quaternion.FromToRotation(Vector3.up, hit.normal) * Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
        GameObject made = Instantiate(item.prefab, hit.point - hit.normal * item.sink, rot, holder);
        made.transform.localScale = item.prefab.transform.localScale * Random.Range(item.scale.x, item.scale.y);
        if (made.TryGetComponent(out Rigidbody body)) body.Sleep();   // lies still until something touches it
        alive.Add(made);
        return true;
    }

    bool IsGround(Collider c)
    {
        if (c is TerrainCollider) return true;
        if (groundColliders != null) foreach (Collider g in groundColliders) if (g == c) return true;
        return false;
    }

    Item Pick()
    {
        float x = Random.value * totalWeight;
        foreach (Item i in items)
        {
            if (i.prefab == null) continue;
            x -= i.weight;
            if (x <= 0f) return i;
        }
        return null;
    }

    void OnDrawGizmosSelected()
    {
        Vector3 c = player != null ? player.position : transform.position;
        Gizmos.color = new Color(0.6f, 0.4f, 0.1f, 0.6f);
        Gizmos.DrawWireSphere(c, spawnRadius);
        Gizmos.color = new Color(1f, 0.8f, 0.2f, 0.4f);
        Gizmos.DrawWireSphere(c, minSpawnDistance);
    }
}

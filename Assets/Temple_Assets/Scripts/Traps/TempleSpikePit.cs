using UnityEngine;

/// <summary>
/// A floor packed with spikes, for the bottom of a drop. Falling into it kills the player instantly.
/// Set the Size and it fills the area with the trap pack's floor spikes (each on its base plate, mixed heights,
/// a little random so it doesn't look like a grid). The pivot is the centre of the floor.
/// The spikes are generated (not saved) and rebuilt whenever the scene opens or a setting changes.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(BoxCollider))]
[RequireComponent(typeof(TempleTrapHit))]
public class TempleSpikePit : MonoBehaviour
{
    [Header("Area")]
    [Tooltip("Width (X) and length (Z) of the spike floor (metres).")]
    public Vector2 size = new Vector2(4f, 4f);
    [Tooltip("Distance between spikes (metres).")]
    [Min(0.15f)] public float spacing = 0.45f;
    [Tooltip("How far each spike is shifted at random (share of the spacing).")]
    [Range(0f, 0.45f)] public float jitter = 0.2f;
    [Tooltip("Extra random height per spike (share of its height).")]
    [Range(0f, 0.6f)] public float heightVariation = 0.2f;
    [Tooltip("Base plate under every spike.")]
    public bool basePlates = true;
    [Tooltip("Solid floor under the spikes so nothing falls through.")]
    public bool solidFloor = true;
    [Tooltip("Change to reshuffle the spikes.")]
    public int seed = 1;

    [Header("Kill zone")]
    [Tooltip("How far above the spike tips the deadly zone reaches (metres).")]
    [Min(0f)] public float killZoneAbove = 0.6f;

    [Header("Models (filled in by the setup tool)")]
    public Mesh[] spikeMeshes;
    public Mesh baseMesh;
    public Material material;
    [Tooltip("Scale that turns the model's meshes into metres.")]
    public float meshScale = 0.01f;
    [Tooltip("Rotation the model's meshes need to stand upright.")]
    public Vector3 meshRotation = Vector3.zero;

    const string ContainerName = "Spikes";
    bool dirty = true;

    void OnValidate() => dirty = true;

    void OnEnable()
    {
        if (transform.Find(ContainerName) == null) Rebuild(); // also builds them in Play mode / in a build
    }

    void Update()
    {
        if (Application.isPlaying || !dirty) return;
        dirty = false;
        Rebuild();
    }

    /// <summary>Removes the generated spikes.</summary>
    public void Clear()
    {
        Transform old;
        while ((old = transform.Find(ContainerName)) != null)
        {
            if (Application.isPlaying) { old.SetParent(null); Destroy(old.gameObject); }
            else DestroyImmediate(old.gameObject);
        }
    }

    [ContextMenu("Rebuild")]
    public void Rebuild()
    {
        Clear();
        var hit = GetComponent<TempleTrapHit>();
        if (hit != null) hit.instantKill = true;

        var container = New(ContainerName, transform);
        Quaternion meshRot = Quaternion.Euler(meshRotation);
        float baseTop = 0f;
        if (basePlates && baseMesh != null) baseTop = Extent(baseMesh, meshRot).max.y - Extent(baseMesh, meshRot).min.y;

        float tallest = 0f;
        if (spikeMeshes != null && spikeMeshes.Length > 0)
        {
            var rng = new System.Random(seed);
            float R() => (float)rng.NextDouble();
            int nx = Mathf.Max(1, Mathf.FloorToInt(size.x / spacing)), nz = Mathf.Max(1, Mathf.FloorToInt(size.y / spacing));
            float sx = size.x / nx, sz = size.y / nz;
            for (int i = 0; i < nx; i++)
                for (int j = 0; j < nz; j++)
                {
                    Vector3 p = new Vector3(-size.x * 0.5f + (i + 0.5f) * sx + (R() - 0.5f) * 2f * jitter * sx, 0f,
                                            -size.y * 0.5f + (j + 0.5f) * sz + (R() - 0.5f) * 2f * jitter * sz);
                    float yaw = R() * 360f, hs = 1f + R() * heightVariation;
                    Mesh m = spikeMeshes[rng.Next(spikeMeshes.Length)];
                    if (m == null) continue;

                    var holder = New("Spike", container);
                    holder.localPosition = p;
                    holder.localRotation = Quaternion.Euler(0f, yaw, 0f);
                    float top = 0f;
                    if (basePlates && baseMesh != null) { Piece(holder, baseMesh, meshRot, 0f); top = baseTop; }
                    var stretch = New("Stretch", holder);
                    stretch.localPosition = new Vector3(0f, top, 0f);
                    stretch.localScale = new Vector3(1f, hs, 1f);
                    Piece(stretch, m, meshRot, 0f);
                    Bounds e = Extent(m, meshRot);
                    tallest = Mathf.Max(tallest, top + (e.max.y - e.min.y) * hs);
                }
        }

        if (solidFloor)
        {
            var floor = New("Floor", container);
            var fc = floor.gameObject.AddComponent<BoxCollider>();
            fc.center = new Vector3(0f, -0.05f, 0f);
            fc.size = new Vector3(size.x, 0.1f, size.y);
        }

        // deadly zone over the whole floor, from the floor to above the tips
        var box = GetComponent<BoxCollider>();
        box.isTrigger = true;
        float h = Mathf.Max(0.3f, tallest) + killZoneAbove;
        box.center = new Vector3(0f, h * 0.5f, 0f);
        box.size = new Vector3(size.x, h, size.y);
    }

    Transform New(string name, Transform parent)
    {
        var go = new GameObject(name) { hideFlags = HideFlags.DontSave };
        go.layer = gameObject.layer;
        go.transform.SetParent(parent, false);
        return go.transform;
    }

    // Bounds of the mesh once rotated upright and scaled to metres.
    Bounds Extent(Mesh mesh, Quaternion rot)
    {
        Bounds mb = mesh.bounds;
        var b = new Bounds(rot * Vector3.Scale(mb.min, Vector3.one * meshScale), Vector3.zero);
        for (int k = 0; k < 8; k++)
        {
            Vector3 c = new Vector3((k & 1) == 0 ? mb.min.x : mb.max.x, (k & 2) == 0 ? mb.min.y : mb.max.y, (k & 4) == 0 ? mb.min.z : mb.max.z);
            b.Encapsulate(rot * (c * meshScale));
        }
        return b;
    }

    // One mesh, centred on its parent and standing on y = lift.
    void Piece(Transform parent, Mesh mesh, Quaternion rot, float lift)
    {
        var t = New(mesh.name, parent);
        Bounds e = Extent(mesh, rot);
        t.localPosition = new Vector3(-e.center.x, lift - e.min.y, -e.center.z);
        t.localRotation = rot;
        t.localScale = Vector3.one * meshScale;
        t.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
        t.gameObject.AddComponent<MeshRenderer>().sharedMaterial = material;
    }

    void OnDrawGizmos()
    {
        Gizmos.color = new Color(1f, 0.1f, 0.1f, 0.6f);
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.DrawWireCube(new Vector3(0f, 0.01f, 0f), new Vector3(size.x, 0.02f, size.y));
    }
}

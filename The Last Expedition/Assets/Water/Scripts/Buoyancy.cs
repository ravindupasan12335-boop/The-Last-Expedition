using UnityEngine;

/// <summary>
/// Makes a Rigidbody float on the OceanSurface and ride its waves (and float in WaterBody puddles / swamps).
/// It pushes up at a few points (the corners of its collider by default), so the
/// object tilts with the waves instead of just bobbing straight up and down.
///
/// Buoyancy 2 = floats half under water. Higher floats higher, below 1 sinks.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class Buoyancy : MonoBehaviour
{
    [Tooltip("2 = half under water. Bigger floats higher. Below 1 it sinks (slowly).")]
    [Min(0f)] public float buoyancy = 2f;
    [Tooltip("How much the water slows the object down.")]
    [Min(0f)] public float waterDrag = 1.5f;
    [Tooltip("How much the water stops it spinning.")]
    [Min(0f)] public float waterAngularDrag = 1.5f;

    [Tooltip("Optional: your own float points (empty child objects). Leave empty to use the corners of the collider.")]
    public Transform[] floatPoints;

    Rigidbody rb;
    Collider col;
    Vector3[] localPoints;   // used when floatPoints is empty
    float objectHeight = 1f; // world height, for "how deep is this point"

    /// <summary>0 = out of the water, 1 = fully under.</summary>
    public float Submerged { get; private set; }

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        col = GetComponent<Collider>();
        BuildAutoPoints();
    }

    void BuildAutoPoints()
    {
        Bounds local = new Bounds(Vector3.zero, Vector3.one);
        if (TryGetComponent(out BoxCollider box)) local = new Bounds(box.center, box.size);
        else if (TryGetComponent(out SphereCollider sphere)) local = new Bounds(sphere.center, Vector3.one * sphere.radius * 2f);
        else if (TryGetComponent(out CapsuleCollider capsule))
        {
            Vector3 s = Vector3.one * capsule.radius * 2f;
            s[capsule.direction] = Mathf.Max(capsule.height, capsule.radius * 2f);
            local = new Bounds(capsule.center, s);
        }
        else if (TryGetComponent(out MeshFilter mf) && mf.sharedMesh != null) local = mf.sharedMesh.bounds;

        // 8 corners of the shape, pulled a bit inward so round shapes aren't pushed from empty air.
        // Corners work whichever way the object is turned (a log lying on its side, a tipped crate...).
        Vector3 c = local.center;
        Vector3 e = local.extents * 0.8f;
        localPoints = new Vector3[8];
        int n = 0;
        for (int x = -1; x <= 1; x += 2)
        for (int y = -1; y <= 1; y += 2)
        for (int z = -1; z <= 1; z += 2)
            localPoints[n++] = c + new Vector3(e.x * x, e.y * y, e.z * z);
    }

    void FixedUpdate()
    {
        OceanSurface ocean = OceanSurface.Instance;
        if (ocean == null && WaterBody.All.Count == 0) { Submerged = 0f; return; }

        // How tall the object is right now (changes as it tips over).
        objectHeight = col != null ? Mathf.Max(0.1f, col.bounds.size.y) : 1f;

        bool custom = floatPoints != null && floatPoints.Length > 0;
        int count = custom ? floatPoints.Length : localPoints.Length;
        Vector3 lift = -Physics.gravity * (buoyancy / count);
        float total = 0f;

        for (int i = 0; i < count; i++)
        {
            Vector3 p = custom
                ? (floatPoints[i] != null ? floatPoints[i].position : transform.position)
                : transform.TransformPoint(localPoints[i]);

            // Each point stands for a slice of the object: 0 = water below it, 1 = water well above it.
            if (!TryGetWaterHeight(p, ocean, out float waterHeight)) continue;
            float amount = Mathf.Clamp01((waterHeight - p.y) / objectHeight + 0.5f);
            if (amount <= 0f) continue;
            total += amount;
            rb.AddForceAtPosition(lift * amount, p, ForceMode.Acceleration);
        }

        Submerged = total / count;
        if (Submerged > 0f)
        {
            rb.AddForce(-rb.linearVelocity * (waterDrag * Submerged), ForceMode.Acceleration);
            rb.AddTorque(-rb.angularVelocity * (waterAngularDrag * Submerged), ForceMode.Acceleration);
        }
    }

    // Puddles / ponds / swamps (WaterBody) first, otherwise the ocean.
    bool TryGetWaterHeight(Vector3 p, OceanSurface ocean, out float height)
    {
        WaterBody body = WaterBody.FindAt(p, objectHeight);
        if (body != null) { height = body.SurfaceHeight; return true; }
        // Only over the ocean's square and above its bottom: no invisible sea past the edge.
        if (ocean != null && ocean.ContainsXZ(p) && p.y > ocean.SeaLevel - ocean.WorldDepth)
        {
            height = ocean.GetWaterHeight(p);
            return true;
        }
        height = 0f;
        return false;
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.cyan;
        if (floatPoints != null && floatPoints.Length > 0)
        {
            foreach (var t in floatPoints) if (t != null) Gizmos.DrawSphere(t.position, 0.08f);
        }
        else if (localPoints != null)
        {
            foreach (var p in localPoints) Gizmos.DrawSphere(transform.TransformPoint(p), 0.08f);
        }
    }
}

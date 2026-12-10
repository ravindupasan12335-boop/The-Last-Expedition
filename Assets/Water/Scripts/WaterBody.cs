using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Still water: puddles, ponds, bowls, swamps. No waves, but strong ripples when things
/// splash in or wade through it.
///
/// - Width / Length: size of each side. Shape: Rectangle or Round (round is good for bowls).
/// - Depth: how deep the water volume goes (and, with "Fake Depth Look", how deep it looks).
/// - Quality: Clean (drinkable) or Dirty (swamp look, NOT drinkable). Same material for both.
///
/// For later drinking code: WaterBody.FindAt(position) gives the water at a spot, and IsDrinkable says
/// if it's safe. Use the "Still Water" material (shader TheLastExpedition/StillWater).
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class WaterBody : MonoBehaviour
{
    public enum WaterShape { Rectangle, Round }
    public enum WaterQuality { Clean, Dirty }

    public const int MaxRipples = 16;

    static readonly List<WaterBody> all = new List<WaterBody>();
    /// <summary>Every active WaterBody in the loaded scenes.</summary>
    public static IReadOnlyList<WaterBody> All => all;

    [Header("Size")]
    public WaterShape shape = WaterShape.Rectangle;
    [Tooltip("Side to side (local X), in metres.")]
    [Min(0.05f)] public float width = 4f;
    [Tooltip("Front to back (local Z), in metres.")]
    [Min(0.05f)] public float length = 3f;
    [Tooltip("How deep the water goes below the surface, in metres.")]
    [Min(0.01f)] public float depth = 0.4f;
    [Tooltip("Also make the water LOOK this deep. Turn on when the water sits on flat ground (no real hole under it). " +
             "Turn off when there is a real dip, bowl or pond bed under it.")]
    public bool fakeDepthLook = true;

    [Header("Water")]
    [Tooltip("Clean = drinkable. Dirty = swamp look, not drinkable.")]
    public WaterQuality quality = WaterQuality.Clean;
    [Tooltip("How dirty Dirty water looks (1 = full swamp).")]
    [Range(0f, 1f)] public float dirtyLook = 1f;

    [Header("Under Water / Sides")]
    [Tooltip("How far you can see through clean water (under water or through the sides), in metres.")]
    [Min(0.05f)] public float cleanVisibility = 6f;
    [Tooltip("How far you can see through dirty water, in metres.")]
    [Min(0.02f)] public float dirtyVisibility = 0.35f;
    [Tooltip("Material for the body of water (shader TheLastExpedition/WaterVolume). Filled in automatically.")]
    public Material volumeMaterial;

    [Header("Ripples")]
    [Tooltip("Bigger = wider, slower rings. Already shrinks automatically for small water like bowls.")]
    [Range(0.1f, 3f)] public float rippleSize = 1f;
    [Tooltip("How fast something must hit the water (m/s) to splash a ripple.")]
    public float minImpactSpeed = 0.6f;
    [Tooltip("Make ripples behind things that move through the water (like the player walking in a puddle).")]
    public bool wakeRipples = true;
    [Tooltip("How much the water slows down things moving in it.")]
    public float waterDrag = 2f;

    /// <summary>Safe to drink?</summary>
    public bool IsDrinkable => quality == WaterQuality.Clean;

    /// <summary>World height of the water surface.</summary>
    public float SurfaceHeight => transform.position.y;

    static readonly int RipplesId = Shader.PropertyToID("_WaterRipples");
    static readonly int TimeId = Shader.PropertyToID("_WaterTime");
    static readonly int RippleScaleId = Shader.PropertyToID("_WaterRippleScale");
    static readonly int FakeDepthId = Shader.PropertyToID("_WaterFakeDepth");
    static readonly int DirtinessId = Shader.PropertyToID("_Dirtiness");

    readonly Vector4[] ripples = new Vector4[MaxRipples];
    int nextRipple;
    float waterTime;

    class Visitor { public bool touching; public Vector3 lastWakePos; }
    readonly Dictionary<Collider, Visitor> visitors = new Dictionary<Collider, Visitor>();
    Collider[] ownTriggers;

    Mesh mesh;
    MeshRenderer meshRenderer;
    MaterialPropertyBlock block;
    BoxCollider volume;
    bool dirty = true;

    // ------------------------------------------------------------------ Unity

    void OnEnable()
    {
        if (!all.Contains(this)) all.Add(this);
        gameObject.layer = 2; // "Ignore Raycast": the water volume won't block the player's raycasts
        dirty = true;
        Rebuild();
        ApplyLook();
#if UNITY_EDITOR
        WaterVolumeUtil.EditorAssignLater(this, () => volumeMaterial, m => { volumeMaterial = m; AssignMaterials(); });
#endif
    }

    void OnDisable()
    {
        all.Remove(this);
    }

    void OnDestroy()
    {
        if (mesh != null)
        {
            if (Application.isPlaying) Destroy(mesh);
            else DestroyImmediate(mesh);
        }
    }

    void OnValidate()
    {
        dirty = true;
    }

    void Update()
    {
        if (Application.isPlaying) waterTime += Time.deltaTime;
        if (dirty) Rebuild();
        ApplyLook();
    }

    // ------------------------------------------------------------------ Public API

    /// <summary>Rebuild the mesh and volume after changing size / shape / depth from code.</summary>
    public void Refresh()
    {
        dirty = true;
        Rebuild();
        ApplyLook();
    }

    /// <summary>Make it clean (drinkable) or dirty. Use this from game code, e.g. when filling a bowl.</summary>
    public void SetQuality(WaterQuality newQuality)
    {
        quality = newQuality;
        ApplyLook();
    }

    /// <summary>Is this x/z inside the water's shape? (ignores height)</summary>
    public bool ContainsXZ(Vector3 worldPosition)
    {
        Vector3 local = transform.InverseTransformPoint(worldPosition);
        float hx = width * 0.5f, hz = length * 0.5f;
        if (shape == WaterShape.Round)
        {
            float nx = local.x / hx, nz = local.z / hz;
            return nx * nx + nz * nz <= 1f;
        }
        return Mathf.Abs(local.x) <= hx && Mathf.Abs(local.z) <= hz;
    }

    /// <summary>Is this point in the water (between the surface and the bottom)?</summary>
    public bool Contains(Vector3 worldPosition, float extraAbove = 0f)
    {
        float bottom = SurfaceHeight - depth * Mathf.Abs(transform.lossyScale.y);
        return worldPosition.y <= SurfaceHeight + extraAbove && worldPosition.y >= bottom && ContainsXZ(worldPosition);
    }

    /// <summary>
    /// The water at this spot, or null. extraAbove lets you find water a bit below the point
    /// (e.g. from the player's hand or head when bending down to drink).
    /// </summary>
    public static WaterBody FindAt(Vector3 worldPosition, float extraAbove = 0f)
    {
        WaterBody best = null;
        for (int i = 0; i < all.Count; i++)
        {
            WaterBody w = all[i];
            if (w.Contains(worldPosition, extraAbove) && (best == null || w.SurfaceHeight > best.SurfaceHeight))
                best = w;
        }
        return best;
    }

    /// <summary>Start a ripple at this spot. Strength around 0.2 (drip) to 1.5 (big splash).</summary>
    public void AddRipple(Vector3 worldPosition, float strength = 1f)
    {
        for (int i = 0; i < MaxRipples; i++)
        {
            Vector4 r = ripples[i];
            if (r.w > 0f && waterTime - r.z < 0.08f &&
                new Vector2(r.x - worldPosition.x, r.y - worldPosition.z).sqrMagnitude < 0.05f * 0.05f)
                return;
        }
        ripples[nextRipple] = new Vector4(worldPosition.x, worldPosition.z, waterTime, Mathf.Clamp(strength, 0.05f, 2f));
        nextRipple = (nextRipple + 1) % MaxRipples;
    }

    // ------------------------------------------------------------------ Look

    float RippleScale()
    {
        Vector3 s = transform.lossyScale;
        float smallestSide = Mathf.Min(width * Mathf.Abs(s.x), length * Mathf.Abs(s.z));
        return Mathf.Clamp(smallestSide / 4f, 0.12f, 1f) * rippleSize;
    }

    void ApplyLook()
    {
        if (meshRenderer == null) meshRenderer = GetComponent<MeshRenderer>();
        if (block == null) block = new MaterialPropertyBlock();
        meshRenderer.GetPropertyBlock(block);
        block.SetVectorArray(RipplesId, ripples);
        block.SetFloat(TimeId, waterTime);
        block.SetFloat(RippleScaleId, RippleScale());
        block.SetFloat(FakeDepthId, fakeDepthLook ? depth * Mathf.Abs(transform.lossyScale.y) : 0f);
        float dirt = quality == WaterQuality.Dirty ? dirtyLook : 0f;
        block.SetFloat(DirtinessId, dirt);

        // Body of water: same colours as the surface material, clean or dirty
        Material surface = meshRenderer.sharedMaterial;
        Color shallow = new Color(0.4f, 0.65f, 0.65f), deep = new Color(0.05f, 0.2f, 0.22f);
        float deepAt = 1.5f;
        if (surface != null && surface.HasProperty("_CleanColor"))
        {
            shallow = Color.Lerp(surface.GetColor("_CleanColor"), surface.GetColor("_DirtyColor"), dirt);
            deep = Color.Lerp(surface.GetColor("_CleanDeepColor"), surface.GetColor("_DirtyDeepColor"), dirt);
            deepAt = surface.GetFloat("_DepthMaxDistance");
        }
        // Looking through water from the side shows mostly the deeper colour
        block.SetColor(WaterVolumeUtil.ColorId, Color.Lerp(shallow, deep, 0.45f));
        block.SetColor(WaterVolumeUtil.DeepColorId, deep);
        block.SetFloat(WaterVolumeUtil.DeepAtId, deepAt);
        block.SetFloat(WaterVolumeUtil.VisibilityId, Mathf.Lerp(cleanVisibility, dirtyVisibility, dirt));
        block.SetVector(WaterVolumeUtil.SizeId, new Vector4(width * 0.5f, depth, length * 0.5f, shape == WaterShape.Round ? 1f : 0f));
        block.SetFloat(WaterVolumeUtil.UseOceanFlagId, 0f);
        meshRenderer.SetPropertyBlock(block);
    }

    void AssignMaterials()
    {
        if (meshRenderer == null) meshRenderer = GetComponent<MeshRenderer>();
        Material surface = meshRenderer.sharedMaterial;
        if (volumeMaterial == null || surface == null) return;
        var mats = meshRenderer.sharedMaterials;
        if (mats.Length == 2 && mats[1] == volumeMaterial) return;
        meshRenderer.sharedMaterials = new[] { surface, volumeMaterial };
    }

    // ------------------------------------------------------------------ Mesh + volume

    void Rebuild()
    {
        dirty = false;
        if (mesh == null) mesh = new Mesh { name = "Still Water", hideFlags = HideFlags.DontSave };
        mesh.Clear();

        // Fine mesh so the ripples can really move it (about 8 cm cells, capped for huge swamps).
        const float cell = 0.08f;
        var verts = new List<Vector3>();
        var tris = new List<int>();

        if (shape == WaterShape.Rectangle)
        {
            int nx = Mathf.Clamp(Mathf.CeilToInt(width / cell), 2, 160);
            int nz = Mathf.Clamp(Mathf.CeilToInt(length / cell), 2, 160);
            for (int z = 0; z <= nz; z++)
            for (int x = 0; x <= nx; x++)
                verts.Add(new Vector3((x / (float)nx - 0.5f) * width, 0f, (z / (float)nz - 0.5f) * length));
            for (int z = 0; z < nz; z++)
            for (int x = 0; x < nx; x++)
            {
                int i = z * (nx + 1) + x;
                tris.Add(i); tris.Add(i + nx + 1); tris.Add(i + 1);
                tris.Add(i + 1); tris.Add(i + nx + 1); tris.Add(i + nx + 2);
            }
        }
        else
        {
            float radius = Mathf.Max(width, length) * 0.5f;
            int rings = Mathf.Clamp(Mathf.CeilToInt(radius / cell), 3, 80);
            int segments = Mathf.Clamp(Mathf.CeilToInt(2f * Mathf.PI * radius / cell), 24, 160);
            verts.Add(Vector3.zero);
            for (int r = 1; r <= rings; r++)
            {
                float t = r / (float)rings;
                for (int s = 0; s < segments; s++)
                {
                    float a = s / (float)segments * Mathf.PI * 2f;
                    verts.Add(new Vector3(Mathf.Cos(a) * width * 0.5f * t, 0f, Mathf.Sin(a) * length * 0.5f * t));
                }
            }
            for (int s = 0; s < segments; s++)
            {
                int s1 = (s + 1) % segments;
                tris.Add(0); tris.Add(1 + s1); tris.Add(1 + s);
            }
            for (int r = 1; r < rings; r++)
            {
                int inner = 1 + (r - 1) * segments;
                int outer = 1 + r * segments;
                for (int s = 0; s < segments; s++)
                {
                    int s1 = (s + 1) % segments;
                    tris.Add(inner + s); tris.Add(inner + s1); tris.Add(outer + s);
                    tris.Add(inner + s1); tris.Add(outer + s1); tris.Add(outer + s);
                }
            }
        }

        // Submesh 1: the body of water under the surface. Box for rectangle water, cylinder for round water.
        var volumeTris = new List<int>();
        if (shape == WaterShape.Rectangle) WaterVolumeUtil.AppendBox(verts, volumeTris, width * 0.5f, depth, length * 0.5f);
        else WaterVolumeUtil.AppendCylinder(verts, volumeTris, width * 0.5f, depth, length * 0.5f);

        mesh.indexFormat = verts.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
        mesh.SetVertices(verts);
        mesh.subMeshCount = 2;
        mesh.SetTriangles(tris, 0);
        mesh.SetTriangles(volumeTris, 1);
        var normals = new Vector3[verts.Count];
        for (int i = 0; i < normals.Length; i++) normals[i] = Vector3.up;
        mesh.normals = normals;
        mesh.bounds = new Bounds(new Vector3(0f, -depth * 0.5f, 0f), new Vector3(width * 1.1f + 0.2f, depth + 0.4f, length * 1.1f + 0.2f));
        GetComponent<MeshFilter>().sharedMesh = mesh;
        AssignMaterials();

        // Trigger volume: from a little above the surface down to the bottom.
        if (volume == null && !TryGetComponent(out volume))
            volume = gameObject.AddComponent<BoxCollider>();
        volume.isTrigger = true;
        const float above = 0.3f;
        volume.size = new Vector3(width, depth + above, length);
        volume.center = new Vector3(0f, (above - depth) * 0.5f, 0f);
    }

    // ------------------------------------------------------------------ Interaction

    void OnTriggerStay(Collider other)
    {
        if (!Application.isPlaying) return;
        // A resting (sleeping) body already known needs nothing this step.
        Rigidbody sleeper = other.attachedRigidbody;
        if (sleeper != null && sleeper.IsSleeping() && visitors.ContainsKey(other)) return;
        if (!visitors.ContainsKey(other) && OceanSurface.IsLivingAnimal(other))
        {
            // living animals: nothing to do in the water, stop the per-step calls for good (see OceanSurface)
            if (ownTriggers == null) ownTriggers = GetComponents<Collider>();
            OceanSurface.IgnorePair(ownTriggers, other);
            return;
        }

        Bounds b = other.bounds;
        if (!visitors.TryGetValue(other, out Visitor v))
        {
            v = new Visitor { lastWakePos = b.center };
            visitors[other] = v;
        }

        float h = SurfaceHeight;
        bool inShape = ContainsXZ(b.center);
        bool touching = inShape && b.min.y < h;
        bool wasTouching = v.touching;
        v.touching = touching;
        if (!touching) { v.lastWakePos = b.center; return; }

        Rigidbody rb = other.attachedRigidbody;
        Vector3 velocity = Vector3.zero;
        if (rb != null) velocity = rb.linearVelocity;
        else if (other is CharacterController cc) velocity = cc.velocity;

        float scale = RippleScale();
        Vector3 hitPoint = new Vector3(b.center.x, h, b.center.z);

        // Splash in
        if (!wasTouching)
        {
            float impact = Mathf.Max(-velocity.y, velocity.magnitude * 0.5f);
            if (impact >= minImpactSpeed)
            {
                float size = Mathf.Sqrt(Mathf.Max(0.01f, b.size.x * b.size.z));
                AddRipple(hitPoint, Mathf.Clamp(impact * 0.25f * (0.5f + size / scale), 0.3f, 2f));
            }
            v.lastWakePos = b.center;
        }

        // Wading through: a trail of small ripples (only while breaking the surface)
        Vector3 flatVel = new Vector3(velocity.x, 0f, velocity.z);
        if (wakeRipples && b.max.y > h && flatVel.magnitude > 0.3f)
        {
            float spacing = Mathf.Max(0.05f, 0.35f * scale);
            Vector3 moved = b.center - v.lastWakePos;
            moved.y = 0f;
            if (moved.magnitude >= spacing)
            {
                AddRipple(hitPoint, Mathf.Clamp(0.25f + flatVel.magnitude * 0.12f, 0.25f, 0.9f));
                v.lastWakePos = b.center;
            }
        }

        // Water slows things down (things with Buoyancy handle themselves)
        if (rb != null && !rb.isKinematic && !OceanSurface.IsResting(rb) && !rb.TryGetComponent<Buoyancy>(out _))
        {
            float submerged = Mathf.Clamp01((h - b.min.y) / Mathf.Max(0.05f, b.size.y));
            rb.AddForce(-rb.linearVelocity * (waterDrag * submerged), ForceMode.Acceleration);
            rb.AddTorque(-rb.angularVelocity * (waterDrag * 0.5f * submerged), ForceMode.Acceleration);
        }
    }

    void OnTriggerExit(Collider other)
    {
        visitors.Remove(other);
    }

    // ------------------------------------------------------------------ Gizmos (to fit it in your puddle)

    void OnDrawGizmosSelected()
    {
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.color = quality == WaterQuality.Clean ? new Color(0.3f, 0.8f, 1f, 0.9f) : new Color(0.6f, 0.5f, 0.2f, 0.9f);
        if (shape == WaterShape.Rectangle)
        {
            Gizmos.DrawWireCube(new Vector3(0f, -depth * 0.5f, 0f), new Vector3(width, depth, length));
        }
        else
        {
            const int seg = 48;
            for (int i = 0; i < seg; i++)
            {
                float a0 = i / (float)seg * Mathf.PI * 2f, a1 = (i + 1) / (float)seg * Mathf.PI * 2f;
                Vector3 p0 = new Vector3(Mathf.Cos(a0) * width * 0.5f, 0f, Mathf.Sin(a0) * length * 0.5f);
                Vector3 p1 = new Vector3(Mathf.Cos(a1) * width * 0.5f, 0f, Mathf.Sin(a1) * length * 0.5f);
                Gizmos.DrawLine(p0, p1);
                Gizmos.DrawLine(p0 + Vector3.down * depth, p1 + Vector3.down * depth);
                if (i % 12 == 0) Gizmos.DrawLine(p0, p0 + Vector3.down * depth);
            }
        }
    }
}

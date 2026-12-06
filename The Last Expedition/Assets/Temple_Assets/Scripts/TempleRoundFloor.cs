using System.Collections.Generic;
using UnityEngine;
using F = TempleStairs.F;
using Patches = TempleStairs.Patches;
using FacePatch = TempleStairs.FacePatch;
using MeshBuilder = TempleStairs.MeshBuilder;

/// <summary>
/// Big round temple floor paved with real stone slabs at a real-world size (stays detailed however big it is):
///  - a carved relief medallion in the centre,
///  - rings of carved rune stones between moulded trim stones (around the medallion and again further out),
///  - concentric rings of dressed / cracked slabs with staggered joints, crossed by rune "spokes",
///  - large kerb stones around the edge.
/// Slabs sit at slightly different heights, a few are cracked in two, a few are missing (earth shows through).
/// Uses the temple's Ceiling_Floor stone (with its normal map) and the Ruins_Floor_Round earth.
/// The pivot is the centre of the floor at the top surface.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class TempleRoundFloor : MonoBehaviour, IStoneSource
{
    [Header("Size")]
    [Tooltip("Radius of the floor (metres).")]
    [Min(2f)] public float radius = 12f;
    [Tooltip("How far the outer edge goes down (metres), to hide what is under the floor.")]
    [Min(0.1f)] public float edgeDepth = 0.6f;

    [Header("Pattern")]
    [Tooltip("Radius of the carved medallion in the centre (metres). 0 = none.")]
    [Min(0f)] public float medallionRadius = 1.4f;
    [Tooltip("Second circle of rune stones, as a fraction of the radius. 0 = none.")]
    [Range(0f, 0.9f)] public float outerRuneCircle = 0.6f;
    [Tooltip("Lines of rune stones running out from the centre. 0 = none.")]
    [Range(0, 24)] public int spokes = 8;
    [Tooltip("Average size of a paving slab (metres).")]
    [Min(0.3f)] public float slabSize = 0.9f;
    [Tooltip("Width of the edge kerb stones (metres).")]
    [Min(0.2f)] public float kerbWidth = 0.7f;

    [Header("Wear")]
    [Tooltip("Rounded edge of every slab, makes the joints (metres).")]
    [Range(0f, 0.05f)] public float bevel = 0.02f;
    [Tooltip("How uneven the slab heights are (metres).")]
    [Range(0f, 0.04f)] public float bumpiness = 0.012f;
    [Tooltip("Share of slabs cracked in two.")]
    [Range(0f, 0.5f)] public float cracked = 0.12f;
    [Tooltip("Share of slabs missing (earth shows in the hole).")]
    [Range(0f, 0.2f)] public float missing = 0.025f;
    [Tooltip("Change to reshuffle the slabs.")]
    public int seed = 1;

    [Header("Materials (temple materials are used when empty)")]
    [Tooltip("Stone. Default: Temple_Floor_Paving (Ceiling_Floor stone with its normal map).")]
    public Material stoneMaterial;
    [Tooltip("Earth in the holes. Default: Ruins_Floor_Round.")]
    public Material earthMaterial;

    [Header("Collision")]
    public bool addCollider = true;

    // ---------------------------------------------------------------- texture areas (Ceiling_Floor_BaseColor)
    static readonly Patches Slab = new Patches(0, 7f,
        new Rect(0.010f, 0.525f, 0.225f, 0.225f),   // big cracked slab
        new Rect(0.010f, 0.285f, 0.225f, 0.210f),   // cracked slab
        new Rect(0.405f, 0.285f, 0.085f, 0.450f),   // long plain slab
        new Rect(0.505f, 0.285f, 0.080f, 0.450f),   // long plain slab
        new Rect(0.255f, 0.925f, 0.230f, 0.065f),   // dressed slab row
        new Rect(0.760f, 0.925f, 0.230f, 0.065f));
    static readonly Patches Plain = new Patches(0, 7f,
        new Rect(0.015f, 0.925f, 0.215f, 0.060f),   // finely pitted stone
        new Rect(0.255f, 0.925f, 0.230f, 0.065f));
    static readonly Patches Runes = new Patches(0, 9f,
        new Rect(0.012f, 0.770f, 0.222f, 0.046f),
        new Rect(0.760f, 0.180f, 0.230f, 0.054f));
    static readonly Patches Trim = new Patches(0, 5f,
        new Rect(0.010f, 0.848f, 0.225f, 0.066f));  // moulded border lines
    static readonly Patches Earth = new Patches(1, 6f,
        new Rect(0.620f, 0.400f, 0.100f, 0.120f),
        new Rect(0.830f, 0.420f, 0.120f, 0.150f));
    // carved rose relief, used as a round medallion: centre and radius in UV
    static readonly Vector2 ReliefCentre = new Vector2(0.868f, 0.640f);
    const float ReliefRadius = 0.104f;

    const float SlabThickness = 0.15f;
    const float HoleDepth = 0.09f;
    public const string PavingMaterialPath = "Assets/Temple_Assets/Materials/Temple_Floor_Paving.mat";

#if UNITY_EDITOR
    const string CeilingFloorMaterialGuid = "2c20eeac21fecce4e9e225ea4f13ef60"; // Ceiling_Floor_BaseColor.mat
    const string EarthMaterialGuid = "619d409ad001466eb0085dc599557ec9";        // Ruins_Floor_Round__Ruins_Floor_Round.mat
    void FillDefaultMaterials()
    {
        if (stoneMaterial == null)
            stoneMaterial = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(PavingMaterialPath) ?? LoadMat(CeilingFloorMaterialGuid);
        if (earthMaterial == null) earthMaterial = LoadMat(EarthMaterialGuid);
    }
    static Material LoadMat(string guid) =>
        UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(UnityEditor.AssetDatabase.GUIDToAssetPath(guid));
    void Reset() { FillDefaultMaterials(); dirty = true; }
#endif

    Mesh visualMesh, collisionMesh;
    bool dirty;
    System.Random rng = new System.Random(1);

    void OnEnable() => Rebuild();
    void OnDisable() { DestroyMesh(ref visualMesh); DestroyMesh(ref collisionMesh); }
    void OnValidate() => dirty = true;
    void Update() { if (dirty) Rebuild(); }

    Rect IStoneSource.Window(Patches set, float u, float v) => TempleStairs.PickWindow(rng, set, u, v);
    Rect Window(Patches set, float u, float v) => TempleStairs.PickWindow(rng, set, u, v);
    float Rand(float a, float b) => a + (float)rng.NextDouble() * (b - a);
    bool Chance(float p) => rng.NextDouble() < p;

    [ContextMenu("Rebuild")]
    public void Rebuild()
    {
        dirty = false;
#if UNITY_EDITOR
        FillDefaultMaterials();
#endif
        rng = new System.Random(seed);
        var mb = new MeshBuilder(2);

        float r = 0f;
        if (medallionRadius > 0.2f && medallionRadius < radius - kerbWidth - 1f)
        {
            Medallion(mb, medallionRadius);
            r = medallionRadius;
        }
        else r = 0f;

        float kerbStart = radius - kerbWidth;
        // inner rune circle
        if (r > 0f) r = RuneCircle(mb, r, kerbStart);
        // paving out to the second rune circle (if any), then to the kerb
        float second = outerRuneCircle * radius;
        bool hasSecond = outerRuneCircle > 0f && second > r + 2f * slabSize && second + 1.2f < kerbStart - slabSize;
        if (hasSecond)
        {
            r = Paving(mb, r, second);
            r = RuneCircle(mb, r, kerbStart);
        }
        r = Paving(mb, r, kerbStart);
        Kerb(mb, r, radius);

        mb.warp = null;
        if (visualMesh == null) visualMesh = NewMesh("Temple Round Floor");
        mb.WriteTo(visualMesh);
        GetComponent<MeshFilter>().sharedMesh = visualMesh;
        GetComponent<MeshRenderer>().sharedMaterials = new[] { stoneMaterial, earthMaterial };

        BuildCollider();
    }

    // ---------------------------------------------------------------- rings
    // trim stones, rune stones, trim stones. Returns the outer radius.
    float RuneCircle(MeshBuilder mb, float r, float limit)
    {
        float trimW = 0.28f, runeW = 0.5f;
        if (r + 2f * trimW + runeW > limit) return r;
        r = Ring(mb, r, r + trimW, 1.4f, Trim, Plain, alongRing: true, damage: false);
        r = Ring(mb, r, r + runeW, 1.6f, Runes, Plain, alongRing: true, damage: false);
        r = Ring(mb, r, r + trimW, 1.4f, Trim, Plain, alongRing: true, damage: false);
        return r;
    }

    // Concentric rings of slabs between r0 and r1, crossed by spokes.
    float Paving(MeshBuilder mb, float r0, float r1)
    {
        if (r1 - r0 < 0.2f) return r0;
        int rings = Mathf.Max(1, Mathf.RoundToInt((r1 - r0) / slabSize));
        float w = (r1 - r0) / rings;
        for (int i = 0; i < rings; i++)
        {
            float a = r0 + i * w, b = a + w;
            // near the centre the joints would get too close: use fewer, wider slabs there
            Ring(mb, a, b, slabSize, Slab, Plain, alongRing: false, damage: true, withSpokes: true);
        }
        return r1;
    }

    void Kerb(MeshBuilder mb, float r0, float r1)
    {
        Ring(mb, r0, r1, 1.5f, Plain, Plain, alongRing: true, damage: false, bottom: -edgeDepth);
    }

    // One ring of stones from radius a to b, stones about 'length' long.
    // alongRing: the texture runs around the ring (bands), otherwise across it.
    float Ring(MeshBuilder mb, float a, float b, float length, Patches top, Patches sides, bool alongRing, bool damage,
               bool withSpokes = false, float bottom = -SlabThickness)
    {
        float mid = (a + b) * 0.5f, C = 2f * Mathf.PI * mid;
        Bend(mb, mid);
        float start = Rand(0f, C);

        // spokes: fixed-width rune stones running out from the centre
        var spokeParts = new List<(float, float)>();
        const float sw = 0.45f;
        if (withSpokes && spokes > 0 && sw * spokes < C * 0.5f)
        {
            start = sw * 0.5f; // start the ring just after spoke 0, so no spoke crosses the start
                for (int k = 0; k < spokes; k++)
                {
                    float c = start + Mathf.Repeat(k * C / spokes - start, C); // same angles in every ring
                    spokeParts.Add((c - sw * 0.5f, c + sw * 0.5f));
                }
        }
        spokeParts.Sort((p, q) => p.Item1.CompareTo(q.Item1));

        // pieces around the ring
        var pieces = new List<(float, float, bool)>(); // za, zb, isSpoke
        float z = start;
        void FillTo(float end)
        {
            while (end - z > 0.01f)
            {
                float len = length * Rand(0.7f, 1.3f);
                float e = z + len;
                if (end - e < length * 0.45f) e = end;
                pieces.Add((z, e, false));
                z = e;
            }
        }
        foreach (var (sa, sb) in spokeParts)
        {
            float sa2 = sa < start ? sa + C : sa, sb2 = sa2 + (sb - sa);
            if (sb2 > start + C + 0.001f) continue;
            sb2 = Mathf.Min(sb2, start + C);
            FillTo(sa2);
            pieces.Add((sa2, sb2, true));
            z = sb2;
        }
        FillTo(start + C);

        float bv = Mathf.Min(bevel, (b - a) * 0.2f);
        foreach (var (za, zb, isSpoke) in pieces)
        {
            if (isSpoke) { Stone(mb, a, b, za, zb, Runes, sides, alongRing: false, damage: false, bv, bottom); continue; }

            if (damage && Chance(missing)) { Hole(mb, a, b, za, zb); continue; }
            if (damage && zb - za > 0.5f && Chance(cracked))
            {
                // cracked in two: two halves at slightly different heights
                float cut = Mathf.Lerp(za, zb, Rand(0.35f, 0.65f));
                Stone(mb, a, b, za, cut, top, sides, alongRing, damage, bv * 0.5f, bottom);
                Stone(mb, a, b, cut, zb, top, sides, alongRing, damage, bv * 0.5f, bottom);
                continue;
            }
            Stone(mb, a, b, za, zb, top, sides, alongRing, damage, bv, bottom);
        }
        return b;
    }

    void Stone(MeshBuilder mb, float a, float b, float za, float zb, Patches top, Patches sides, bool alongRing, bool damage,
               float bv, float bottom)
    {
        float h = -Rand(0f, bumpiness);                          // most slabs sunk a little
        if (damage && Chance(0.08f)) h += bumpiness * 0.8f;      // a few lifted
        var faces = new FacePatch[6];
        faces[F.Up] = top;
        faces[F.Left] = faces[F.Right] = faces[F.Forward] = faces[F.Back] = sides;
        mb.swapTopUV = alongRing;
        mb.BevelBox(new Vector3(a, bottom, za), new Vector3(b, h, zb), bv, faces, this);
        mb.swapTopUV = false;
    }

    // Missing slab: earth at the bottom of the hole.
    void Hole(MeshBuilder mb, float a, float b, float za, float zb)
    {
        var faces = new FacePatch[6];
        faces[F.Up] = Earth;
        mb.BevelBox(new Vector3(a, -SlabThickness, za), new Vector3(b, -HoleDepth, zb), 0f, faces, this, skipHidden: true);
    }

    // Round carved stone in the centre, slightly raised, with a rounded edge.
    void Medallion(MeshBuilder mb, float r)
    {
        mb.warp = null;
        const int N = 72;
        float top = 0.03f, b = Mathf.Min(0.035f, r * 0.05f);
        var ring = new Vector3[N];
        var uv = new Vector2[N];
        for (int i = 0; i < N; i++)
        {
            float t = i * Mathf.PI * 2f / N;
            Vector2 d = new Vector2(Mathf.Cos(t), Mathf.Sin(t));
            ring[i] = new Vector3(d.x * (r - b), top, d.y * (r - b));
            uv[i] = ReliefCentre + d * ReliefRadius * (r - b) / r;
        }
        mb.Polygon(0, Vector3.up, ring, uv);

        Rect side = Window(Plain, 2f * Mathf.PI * r, top + SlabThickness);
        for (int i = 0; i < N; i++)
        {
            float t0 = i * Mathf.PI * 2f / N, t1 = (i + 1) * Mathf.PI * 2f / N;
            Vector3 d0 = new Vector3(Mathf.Cos(t0), 0f, Mathf.Sin(t0)), d1 = new Vector3(Mathf.Cos(t1), 0f, Mathf.Sin(t1));
            Vector3 dm = (d0 + d1).normalized;
            // rounded edge (relief edge texture)
            mb.Polygon(0, (dm + Vector3.up).normalized,
                new[] { d0 * (r - b) + Vector3.up * top, d1 * (r - b) + Vector3.up * top, d1 * r + Vector3.up * (top - b), d0 * r + Vector3.up * (top - b) },
                new[] { ReliefCentre + new Vector2(d0.x, d0.z) * ReliefRadius * (r - b) / r, ReliefCentre + new Vector2(d1.x, d1.z) * ReliefRadius * (r - b) / r,
                        ReliefCentre + new Vector2(d1.x, d1.z) * ReliefRadius, ReliefCentre + new Vector2(d0.x, d0.z) * ReliefRadius });
            // side
            float u0 = side.x + side.width * i / N, u1 = side.x + side.width * (i + 1) / N;
            mb.Polygon(0, dm,
                new[] { d0 * r + Vector3.up * (top - b), d1 * r + Vector3.up * (top - b), d1 * r + Vector3.down * SlabThickness, d0 * r + Vector3.down * SlabThickness },
                new[] { new Vector2(u0, side.yMax), new Vector2(u1, side.yMax), new Vector2(u1, side.y), new Vector2(u0, side.y) });
        }
    }

    // Lay stones out straight (x = distance from the centre, z = distance around at 'refRadius') and bend into the circle.
    static void Bend(MeshBuilder mb, float refRadius)
    {
        mb.warpMaxLength = Mathf.Clamp(refRadius * 0.1f, 0.15f, 0.8f);
        mb.warp = p =>
        {
            float a = p.z / refRadius;
            return new Vector3(p.x * Mathf.Cos(a), p.y, p.x * Mathf.Sin(a));
        };
        mb.warpNormal = (c, n) =>
        {
            float a = c.z / refRadius;
            var radial = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            var around = new Vector3(-Mathf.Sin(a), 0f, Mathf.Cos(a));
            return (n.x * radial + n.y * Vector3.up + n.z * (refRadius / Mathf.Max(Mathf.Abs(c.x), 0.01f)) * around).normalized;
        };
    }

    // ---------------------------------------------------------------- collider: a flat disc with the edge going down
    void BuildCollider()
    {
        var mc = GetComponent<MeshCollider>();
        if (!addCollider) { if (mc != null) mc.enabled = false; return; }

        var b = new MeshBuilder(1);
        const int N = 96;
        var top = new Vector3[N];
        for (int i = 0; i < N; i++)
        {
            float t = i * Mathf.PI * 2f / N;
            top[i] = new Vector3(Mathf.Cos(t) * radius, 0f, Mathf.Sin(t) * radius);
        }
        b.Polygon(0, Vector3.up, top, new Vector2[N]);
        for (int i = 0; i < N; i++)
        {
            Vector3 p0 = top[i], p1 = top[(i + 1) % N];
            b.Quad(p0, p1, p1 + Vector3.down * edgeDepth, p0 + Vector3.down * edgeDepth);
        }
        if (collisionMesh == null) collisionMesh = NewMesh("Temple Round Floor Collider");
        b.WriteTo(collisionMesh);
        if (mc == null) mc = gameObject.AddComponent<MeshCollider>();
        mc.enabled = true;
        mc.convex = false;
        mc.sharedMesh = null;
        mc.sharedMesh = collisionMesh;
    }

    static Mesh NewMesh(string name) => new Mesh { name = name, hideFlags = HideFlags.DontSave };

    static void DestroyMesh(ref Mesh m)
    {
        if (m == null) return;
        if (Application.isPlaying) Destroy(m); else DestroyImmediate(m);
        m = null;
    }
}

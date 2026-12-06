using System.Collections.Generic;
using UnityEngine;
using F = TempleStairs.F;
using Patches = TempleStairs.Patches;
using FacePatch = TempleStairs.FacePatch;
using MeshBuilder = TempleStairs.MeshBuilder;

/// <summary>
/// Square paved temple floor, the square twin of <see cref="TempleRoundFloor"/> (same stones, same textures):
///  - the carved round relief medallion in the centre, on a square base stone,
///  - square frames of carved rune stones between moulded trim stones (around the centre and again further out),
///  - square bands of dressed / cracked slabs with staggered joints, crossed by a rune cross along the axes,
///  - large kerb stones around the edge.
/// Slabs sit at slightly different heights, a few are cracked in two, a few are missing (earth shows through).
/// The pivot is the centre of the floor at the top surface.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class TempleSquareFloor : MonoBehaviour, IStoneSource
{
    [Header("Size")]
    [Tooltip("Size of the floor along a side (metres). 45.6 = the round floor's diameter.")]
    [Min(4f)] public float size = 45.6f;
    [Tooltip("How far the outer edge goes down (metres), to hide what is under the floor.")]
    [Min(0.1f)] public float edgeDepth = 0.6f;

    [Header("Pattern")]
    [Tooltip("Radius of the carved medallion in the centre (metres). 0 = none.")]
    [Min(0f)] public float medallionRadius = 1.4f;
    [Tooltip("Second frame of rune stones, as a fraction of the half size. 0 = none.")]
    [Range(0f, 0.9f)] public float outerRuneFrame = 0.6f;
    [Tooltip("Lines of rune stones along the two axes, through the paving.")]
    public bool runeCross = true;
    [Tooltip("Average size of a paving slab (metres).")]
    [Min(0.3f)] public float slabSize = 0.9f;
    [Tooltip("Width of the edge kerb stones (metres).")]
    [Min(0.2f)] public float kerbWidth = 0.7f;

    [Header("Wear")]
    [Range(0f, 0.05f)] public float bevel = 0.02f;
    [Range(0f, 0.04f)] public float bumpiness = 0.012f;
    [Range(0f, 0.5f)] public float cracked = 0.12f;
    [Range(0f, 0.2f)] public float missing = 0.025f;
    public int seed = 1;

    [Header("Materials (temple materials are used when empty)")]
    [Tooltip("Stone. Default: Temple_Floor_Paving (Ceiling_Floor stone with its normal map).")]
    public Material stoneMaterial;
    [Tooltip("Earth in the holes. Default: Ruins_Floor_Round.")]
    public Material earthMaterial;

    [Header("Collision")]
    public bool addCollider = true;

    // Same texture areas as the round floor (Ceiling_Floor_BaseColor).
    static readonly Patches Slab = new Patches(0, 7f,
        new Rect(0.010f, 0.525f, 0.225f, 0.225f),
        new Rect(0.010f, 0.285f, 0.225f, 0.210f),
        new Rect(0.405f, 0.285f, 0.085f, 0.450f),
        new Rect(0.505f, 0.285f, 0.080f, 0.450f),
        new Rect(0.255f, 0.925f, 0.230f, 0.065f),
        new Rect(0.760f, 0.925f, 0.230f, 0.065f));
    static readonly Patches Plain = new Patches(0, 7f,
        new Rect(0.015f, 0.925f, 0.215f, 0.060f),
        new Rect(0.255f, 0.925f, 0.230f, 0.065f));
    static readonly Patches Runes = new Patches(0, 9f,
        new Rect(0.012f, 0.770f, 0.222f, 0.046f),
        new Rect(0.760f, 0.180f, 0.230f, 0.054f));
    static readonly Patches Trim = new Patches(0, 5f,
        new Rect(0.010f, 0.848f, 0.225f, 0.066f));
    static readonly Patches Earth = new Patches(1, 6f,
        new Rect(0.620f, 0.400f, 0.100f, 0.120f),
        new Rect(0.830f, 0.420f, 0.120f, 0.150f));
    static readonly Vector2 ReliefCentre = new Vector2(0.868f, 0.640f);
    const float ReliefRadius = 0.104f;

    const float SlabThickness = 0.15f;
    const float HoleDepth = 0.09f;
    const float CrossWidth = 0.45f;

#if UNITY_EDITOR
    const string CeilingFloorMaterialGuid = "2c20eeac21fecce4e9e225ea4f13ef60";
    const string EarthMaterialGuid = "619d409ad001466eb0085dc599557ec9";
    void FillDefaultMaterials()
    {
        if (stoneMaterial == null)
        {
            stoneMaterial = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(TempleRoundFloor.PavingMaterialPath);
            if (stoneMaterial == null) stoneMaterial = LoadMat(CeilingFloorMaterialGuid);
        }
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

    float Half => size * 0.5f;

    [ContextMenu("Rebuild")]
    public void Rebuild()
    {
        dirty = false;
#if UNITY_EDITOR
        FillDefaultMaterials();
#endif
        rng = new System.Random(seed);
        var mb = new MeshBuilder(2);
        float H = Half, kerbStart = H - kerbWidth;

        // centre: a square base stone with the round carved medallion on it
        float r = 0f;
        if (medallionRadius > 0.2f && medallionRadius < kerbStart - 1f)
        {
            float m = medallionRadius + 0.15f;
            mb.warp = null;
            Stone(mb, -m, m, -m, m, Plain, Plain, false, false, Mathf.Min(bevel, 0.05f), -SlabThickness);
            Medallion(mb, medallionRadius);
            r = RuneFrame(mb, m, kerbStart);
        }

        float second = outerRuneFrame * H;
        bool hasSecond = outerRuneFrame > 0f && second > r + 2f * slabSize && second + 1.2f < kerbStart - slabSize;
        if (hasSecond)
        {
            r = Paving(mb, r, second);
            r = RuneFrame(mb, r, kerbStart);
        }
        r = Paving(mb, r, kerbStart);
        Band(mb, r, H, 1.5f, Plain, Plain, alongBand: true, damage: false, cross: false, bottom: -edgeDepth); // kerb

        mb.warp = null;
        if (visualMesh == null) visualMesh = NewMesh("Temple Square Floor");
        mb.WriteTo(visualMesh);
        GetComponent<MeshFilter>().sharedMesh = visualMesh;
        GetComponent<MeshRenderer>().sharedMaterials = new[] { stoneMaterial, earthMaterial };

        BuildCollider();
    }

    // trim stones, rune stones, trim stones. Returns the outer half size.
    float RuneFrame(MeshBuilder mb, float r, float limit)
    {
        float trimW = 0.28f, runeW = 0.5f;
        if (r + 2f * trimW + runeW > limit) return r;
        r = Band(mb, r, r + trimW, 1.4f, Trim, Plain, alongBand: true, damage: false, cross: false);
        r = Band(mb, r, r + runeW, 1.6f, Runes, Plain, alongBand: true, damage: false, cross: false);
        r = Band(mb, r, r + trimW, 1.4f, Trim, Plain, alongBand: true, damage: false, cross: false);
        return r;
    }

    // Rows of slabs between half sizes r0 and r1.
    float Paving(MeshBuilder mb, float r0, float r1)
    {
        if (r1 - r0 < 0.2f) return r0;
        int rows = Mathf.Max(1, Mathf.RoundToInt((r1 - r0) / slabSize));
        float w = (r1 - r0) / rows;
        for (int i = 0; i < rows; i++)
            Band(mb, r0 + i * w, r0 + (i + 1) * w, slabSize, Slab, Plain, alongBand: false, damage: true, cross: runeCross);
        return r1;
    }

    // One square band of stones between half sizes a and b, as four straight strips: the North and South strips run
    // the full width, East and West fit between them. Stones are about 'length' long along the strip.
    float Band(MeshBuilder mb, float a, float b, float length, Patches top, Patches sides, bool alongBand, bool damage,
               bool cross, float bottom = -SlabThickness)
    {
        float bv = Mathf.Min(bevel, (b - a) * 0.2f);
        for (int s = 0; s < 4; s++)
        {
            Frame(mb, s);
            float half = s % 2 == 0 ? b : a;   // North/South (0, 2) run past the corners
            if (half < 0.01f) continue;

            var pieces = new List<(float, float, bool)>();
            float z = -half;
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
            if (cross && half > CrossWidth)
            {
                FillTo(-CrossWidth * 0.5f);
                pieces.Add((-CrossWidth * 0.5f, CrossWidth * 0.5f, true));
                z = CrossWidth * 0.5f;
            }
            FillTo(half);

            foreach (var (za, zb, isCross) in pieces)
            {
                if (isCross) { Stone(mb, a, b, za, zb, Runes, sides, false, false, bv, bottom); continue; }
                if (damage && Chance(missing)) { Hole(mb, a, b, za, zb); continue; }
                if (damage && zb - za > 0.5f && Chance(cracked))
                {
                    float cut = Mathf.Lerp(za, zb, Rand(0.35f, 0.65f));
                    Stone(mb, a, b, za, cut, top, sides, alongBand, damage, bv * 0.5f, bottom);
                    Stone(mb, a, b, cut, zb, top, sides, alongBand, damage, bv * 0.5f, bottom);
                    continue;
                }
                Stone(mb, a, b, za, zb, top, sides, alongBand, damage, bv, bottom);
            }
        }
        return b;
    }

    void Stone(MeshBuilder mb, float a, float b, float za, float zb, Patches top, Patches sides, bool alongBand, bool damage,
               float bv, float bottom)
    {
        float h = -Rand(0f, bumpiness);
        if (damage && Chance(0.08f)) h += bumpiness * 0.8f;
        var faces = new FacePatch[6];
        faces[F.Up] = top;
        faces[F.Left] = faces[F.Right] = faces[F.Forward] = faces[F.Back] = sides;
        mb.swapTopUV = alongBand;
        mb.BevelBox(new Vector3(a, bottom, za), new Vector3(b, h, zb), bv, faces, this);
        mb.swapTopUV = false;
    }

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

        Rect side = Window(Plain, 2f * Mathf.PI * r, top + 0.05f);
        for (int i = 0; i < N; i++)
        {
            float t0 = i * Mathf.PI * 2f / N, t1 = (i + 1) * Mathf.PI * 2f / N;
            Vector3 d0 = new Vector3(Mathf.Cos(t0), 0f, Mathf.Sin(t0)), d1 = new Vector3(Mathf.Cos(t1), 0f, Mathf.Sin(t1));
            Vector3 dm = (d0 + d1).normalized;
            mb.Polygon(0, (dm + Vector3.up).normalized,
                new[] { d0 * (r - b) + Vector3.up * top, d1 * (r - b) + Vector3.up * top, d1 * r + Vector3.up * (top - b), d0 * r + Vector3.up * (top - b) },
                new[] { ReliefCentre + new Vector2(d0.x, d0.z) * ReliefRadius * (r - b) / r, ReliefCentre + new Vector2(d1.x, d1.z) * ReliefRadius * (r - b) / r,
                        ReliefCentre + new Vector2(d1.x, d1.z) * ReliefRadius, ReliefCentre + new Vector2(d0.x, d0.z) * ReliefRadius });
            // short side down into the base stone
            float u0 = side.x + side.width * i / N, u1 = side.x + side.width * (i + 1) / N;
            mb.Polygon(0, dm,
                new[] { d0 * r + Vector3.up * (top - b), d1 * r + Vector3.up * (top - b), d1 * r + Vector3.down * 0.05f, d0 * r + Vector3.down * 0.05f },
                new[] { new Vector2(u0, side.yMax), new Vector2(u1, side.yMax), new Vector2(u1, side.y), new Vector2(u0, side.y) });
        }
    }

    // Stones are laid out with x = distance from the centre, z = position along the strip; this turns them onto side s.
    static void Frame(MeshBuilder mb, int s)
    {
        Vector3 o = TempleSquareWall.Out((TempleSquareWall.Side)s), al = TempleSquareWall.Along((TempleSquareWall.Side)s);
        mb.warpMaxLength = 0f;
        mb.warp = p => p.x * o + p.y * Vector3.up + p.z * al;
        mb.warpNormal = (c, n) => (n.x * o + n.y * Vector3.up + n.z * al).normalized;
    }

    // Collider: one flat slab with the edge going down.
    void BuildCollider()
    {
        var mc = GetComponent<MeshCollider>();
        if (!addCollider) { if (mc != null) mc.enabled = false; return; }
        var b = new MeshBuilder(1);
        var all = new FacePatch[6];
        for (int i = 0; i < 6; i++) all[i] = Plain;
        b.BevelBox(new Vector3(-Half, -edgeDepth, -Half), new Vector3(Half, 0f, Half), 0f, all, this);
        if (collisionMesh == null) collisionMesh = NewMesh("Temple Square Floor Collider");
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

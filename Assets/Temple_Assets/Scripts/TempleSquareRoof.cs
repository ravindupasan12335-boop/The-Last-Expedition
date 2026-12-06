using UnityEngine;
using F = TempleStairs.F;
using Patches = TempleStairs.Patches;
using FacePatch = TempleStairs.FacePatch;
using MeshBuilder = TempleStairs.MeshBuilder;

/// <summary>
/// Square stone roof, the square twin of <see cref="TempleRoundRoof"/> (same materials): sits on top of the square wall.
/// Underneath (seen from inside) is a coffered ceiling: a grid of recessed carved panels (Ruins_CarvedWall_01) framed by
/// stone beams with carved rune borders (Ruins_CarvedWall_03). On top: cut stone (Ruins_Block_01) stepping up in
/// square tiers towards an open square hole in the centre that lets light in.
/// The pivot is the centre at the bottom of the beams: put it on top of the wall.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class TempleSquareRoof : MonoBehaviour, IStoneSource
{
    [Header("Size")]
    [Tooltip("Size of the roof along a side (metres). Same as the floor and the wall's outside.")]
    [Min(3f)] public float size = 45.6f;
    [Tooltip("Thickness of the roof slab above the beams (metres).")]
    [Min(0.1f)] public float thickness = 0.45f;
    [Tooltip("Open the middle ceiling panel, so light comes in.")]
    public bool openCentre = true;
    [Tooltip("Number of square tiers that step up towards the centre on top.")]
    [Range(0, 5)] public int topSteps = 3;
    [Tooltip("Height of each tier (metres).")]
    [Min(0.05f)] public float topStepHeight = 0.25f;

    [Header("Ceiling (seen from inside)")]
    [Tooltip("Size of one carved ceiling panel (metres). Rounded so a whole number of panels fits, with one in the middle.")]
    [Min(0.8f)] public float panelSize = 2.6f;
    [Tooltip("Width of the beams (metres).")]
    [Min(0.1f)] public float beamWidth = 0.38f;
    [Tooltip("How far the beams hang below the panels (metres).")]
    [Min(0.05f)] public float beamDepth = 0.35f;

    [Header("Stones")]
    [Range(0f, 0.08f)] public float bevel = 0.025f;
    public int seed = 1;

    [Header("Materials (temple materials are used when empty)")]
    [Tooltip("Top and beam undersides. Default: Ruins_Block_01.")]
    public Material stoneMaterial;
    [Tooltip("Ceiling panels. Default: Ruins_CarvedWall_01.")]
    public Material panelMaterial;
    [Tooltip("Rune borders on the beams and the rim. Default: Ruins_CarvedWall_03.")]
    public Material runeMaterial;

    [Header("Collision")]
    public bool addCollider = true;

    // Submeshes: 0 = stone, 1 = carved panels, 2 = rune borders.
    static readonly Patches Stone = new Patches(0, 10f, TempleStairs.BlockFace.rects);
    static readonly Patches Panel = new Patches(1, 4f, new Rect(0.02f, 0.08f, 0.96f, 0.86f));
    static readonly Patches Runes = new Patches(2, 10f, new Rect(0.02f, 0.955f, 0.96f, 0.04f));

#if UNITY_EDITOR
    const string StoneGuid = "5125f07b37c4b6847beef4c265302373";
    const string PanelGuid = "c568251a5124486bbab425e723fd88c9";
    const string RuneGuid = "c1a0d0a452e74b63a8d28c404274eb41";
    void FillDefaultMaterials()
    {
        if (stoneMaterial == null) stoneMaterial = LoadMat(StoneGuid);
        if (panelMaterial == null) panelMaterial = LoadMat(PanelGuid);
        if (runeMaterial == null) runeMaterial = LoadMat(RuneGuid);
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
    float Rand(float a, float b) => a + (float)rng.NextDouble() * (b - a);

    [ContextMenu("Rebuild")]
    public void Rebuild()
    {
        dirty = false;
#if UNITY_EDITOR
        FillDefaultMaterials();
#endif
        rng = new System.Random(seed);
        var mb = new MeshBuilder(3);

        float H = size * 0.5f;
        int n = Mathf.Max(1, Mathf.RoundToInt(size / panelSize));
        if (n % 2 == 0) n++;                       // odd, so one panel sits right in the middle
        float cell = size / n;
        int mid = n / 2;
        float yP = beamDepth, yT = beamDepth + thickness;
        float hw = Mathf.Min(beamWidth, cell * 0.4f) * 0.5f;
        bool Open(int i, int j) => openCentre && i == mid && j == mid;
        bool OpenOrOut(int i, int j) => i < 0 || j < 0 || i >= n || j >= n || Open(i, j);
        float Line(int k) => -H + k * cell;
        // the beam on grid line k: edges sit fully inside the roof
        (float lo, float hi) BeamAt(int k) => k == 0 ? (-H, -H + 2f * hw) : k == n ? (H - 2f * hw, H) : (Line(k) - hw, Line(k) + hw);

        // -------- slab over each panel
        for (int i = 0; i < n; i++)
            for (int j = 0; j < n; j++)
            {
                if (Open(i, j)) continue;
                var f = new FacePatch[6];
                f[F.Down] = Panel;
                f[F.Up] = Stone;
                f[F.Left] = OpenOrOut(i - 1, j) ? (FacePatch)Stone : null;
                f[F.Right] = OpenOrOut(i + 1, j) ? (FacePatch)Stone : null;
                f[F.Back] = OpenOrOut(i, j - 1) ? (FacePatch)Stone : null;
                f[F.Forward] = OpenOrOut(i, j + 1) ? (FacePatch)Stone : null;
                mb.BevelBox(new Vector3(Line(i), yP, Line(j)), new Vector3(Line(i + 1), yT, Line(j + 1)), 0f, f, this);
            }

        // -------- beams running along x (one per cell, on every z grid line), full length
        for (int k = 0; k <= n; k++)
        {
            var (lo, hi) = BeamAt(k);
            for (int i = 0; i < n; i++)
            {
                if (OpenOrOut(i, k - 1) && OpenOrOut(i, k)) continue;
                var f = new FacePatch[6];
                f[F.Down] = Stone;
                f[F.Forward] = f[F.Back] = Runes;
                f[F.Left] = i == 0 ? (FacePatch)Stone : null;
                f[F.Right] = i == n - 1 ? (FacePatch)Stone : null;
                mb.BevelBox(new Vector3(Line(i), 0f, lo), new Vector3(Line(i + 1), yP, hi), bevel, f, this);
            }
        }
        // -------- beams running along z, between the x beams
        for (int k = 0; k <= n; k++)
        {
            var (lo, hi) = BeamAt(k);
            for (int j = 0; j < n; j++)
            {
                if (OpenOrOut(k - 1, j) && OpenOrOut(k, j)) continue;
                float z0 = BeamAt(j).hi, z1 = BeamAt(j + 1).lo;
                if (z1 - z0 < 0.05f) continue;
                var f = new FacePatch[6];
                f[F.Down] = Stone;
                f[F.Left] = f[F.Right] = Runes;
                mb.BevelBox(new Vector3(lo, 0f, z0), new Vector3(hi, yP, z1), bevel, f, this);
            }
        }

        // -------- tiers stepping up towards the centre on top
        float hole = openCentre ? cell * 0.5f : 0f;
        float stepIn = (H - hole) / (topSteps + 2f);
        for (int s = 0; s < topSteps; s++)
        {
            float b = H - stepIn * (s + 1);
            float y0 = yT + s * topStepHeight, y1 = y0 + topStepHeight;
            Tier(mb, hole, b, y0, y1);
        }

        mb.warp = null;
        if (visualMesh == null) visualMesh = NewMesh("Temple Square Roof");
        mb.WriteTo(visualMesh);
        GetComponent<MeshFilter>().sharedMesh = visualMesh;
        GetComponent<MeshRenderer>().sharedMaterials = new[] { stoneMaterial, panelMaterial, runeMaterial };

        BuildCollider(H, hole, yT + topSteps * topStepHeight);
    }

    // One square tier from half size a (the hole) to b, as four strips of stones (North/South run past the corners).
    void Tier(MeshBuilder mb, float a, float b, float y0, float y1)
    {
        float bv = Mathf.Min(bevel * 1.5f, (y1 - y0) * 0.3f);
        for (int s = 0; s < 4; s++)
        {
            Frame(mb, s);
            float half = s % 2 == 0 ? b : a;
            if (half < 0.01f) continue;
            int pieces = Mathf.Max(2, Mathf.RoundToInt(2f * half / 1.8f));
            float len = 2f * half / pieces;
            for (int k = 0; k < pieces; k++)
            {
                var f = new FacePatch[6];
                f[F.Up] = f[F.Right] = f[F.Forward] = f[F.Back] = Stone;
                f[F.Left] = a > 0f ? (FacePatch)Stone : null;
                mb.BevelBox(new Vector3(a, y0, -half + k * len), new Vector3(b, y1, -half + (k + 1) * len), bv, f, this);
            }
        }
        mb.warp = null;
    }

    static void Frame(MeshBuilder mb, int s)
    {
        Vector3 o = TempleSquareWall.Out((TempleSquareWall.Side)s), al = TempleSquareWall.Along((TempleSquareWall.Side)s);
        mb.warpMaxLength = 0f;
        mb.warp = p => p.x * o + p.y * Vector3.up + p.z * al;
        mb.warpNormal = (c, n) => (n.x * o + n.y * Vector3.up + n.z * al).normalized;
    }

    // Collider: a flat square slab (with the hole) from the beam bottoms to the top.
    void BuildCollider(float H, float hole, float top)
    {
        var mc = GetComponent<MeshCollider>();
        if (!addCollider) { if (mc != null) mc.enabled = false; return; }
        var b = new MeshBuilder(1);
        var all = new FacePatch[6];
        for (int i = 0; i < 6; i++) all[i] = Stone;
        if (hole <= 0f) b.BevelBox(new Vector3(-H, 0f, -H), new Vector3(H, top, H), 0f, all, this);
        else
        {
            b.BevelBox(new Vector3(-H, 0f, hole), new Vector3(H, top, H), 0f, all, this);
            b.BevelBox(new Vector3(-H, 0f, -H), new Vector3(H, top, -hole), 0f, all, this);
            b.BevelBox(new Vector3(-H, 0f, -hole), new Vector3(-hole, top, hole), 0f, all, this);
            b.BevelBox(new Vector3(hole, 0f, -hole), new Vector3(H, top, hole), 0f, all, this);
        }
        if (collisionMesh == null) collisionMesh = NewMesh("Temple Square Roof Collider");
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

using UnityEngine;
using F = TempleStairs.F;

/// <summary>
/// Roof for a <see cref="TempleStairs"/>: an upside-down staircase that follows the stairs at a fixed headroom.
/// Put it on a child of the stairs. It reads the stairs' size and rebuilds whenever the stairs change,
/// so stairs + roof always act as one piece.
/// Looks different from the steps on purpose:
///  - underside (what you see walking up): the carved relief of Ruins_CarvedWall_01, spread over the
///    whole ceiling like one mural,
///  - the upside-down step edges and the front edge: the rune border of Ruins_CarvedWall_03,
///  - top and sides: plain cut stone.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class TempleStairsRoof : MonoBehaviour
{
    [Header("Shape")]
    [Tooltip("Free space between each step and the roof above it (metres).")]
    [Min(1f)] public float headroom = 2.8f;
    [Tooltip("Thickness of the roof stones (metres). Always at least a bit more than one step height.")]
    [Min(0.1f)] public float thickness = 0.6f;
    [Tooltip("How far the roof sticks out past the stairs at each side (metres).")]
    [Min(0f)] public float sideOverhang = 0.1f;
    [Tooltip("How far the roof sticks out at the front and back (metres).")]
    [Min(0f)] public float endOverhang = 0.3f;

    [Header("Materials (temple materials are used when empty)")]
    [Tooltip("Underside of the roof. Default: Ruins_CarvedWall_01.")]
    public Material ceilingMaterial;
    [Tooltip("Rune edges. Default: Ruins_CarvedWall_03.")]
    public Material runeEdgeMaterial;

    [Header("Collision")]
    public bool addCollider = true;

    // Texture areas. Submeshes: 0 = cut stone (stairs' stone material), 1 = ceiling relief, 2 = rune edge.
    static readonly TempleStairs.Patches Stone = new TempleStairs.Patches(0, TempleStairs.BlockFace.metresPerUV, TempleStairs.BlockFace.rects);
    static readonly TempleStairs.Patches Mural = new TempleStairs.Patches(1, 1f, new Rect(0.02f, 0.08f, 0.96f, 0.86f));
    static readonly TempleStairs.Patches Runes = new TempleStairs.Patches(2, 1f, new Rect(0.02f, 0.955f, 0.96f, 0.04f));

#if UNITY_EDITOR
    const string CeilingMaterialGuid = "c568251a5124486bbab425e723fd88c9"; // Ruins_CarvedWall_01__Ruins_CarvedWall_01.mat
    const string RuneMaterialGuid = "c1a0d0a452e74b63a8d28c404274eb41";    // Ruins_CarvedWall_03__Ruins_CarvedWall_03.mat
    void FillDefaultMaterials()
    {
        if (ceilingMaterial == null) ceilingMaterial = LoadMat(CeilingMaterialGuid);
        if (runeEdgeMaterial == null) runeEdgeMaterial = LoadMat(RuneMaterialGuid);
    }
    static Material LoadMat(string guid) =>
        UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(UnityEditor.AssetDatabase.GUIDToAssetPath(guid));
#endif

    Mesh mesh;
    bool dirty;

    void OnEnable() => Rebuild();
    void OnDisable()
    {
        if (mesh == null) return;
        if (Application.isPlaying) Destroy(mesh); else DestroyImmediate(mesh);
        mesh = null;
    }
    void OnValidate() => dirty = true;
    void Update() { if (dirty) Rebuild(); }

    [ContextMenu("Rebuild")]
    public void Rebuild()
    {
        dirty = false;
        TempleStairs s = GetComponentInParent<TempleStairs>();
        if (s == null) return;
        if (s.gameObject == gameObject) { Debug.LogWarning("TempleStairsRoof must be on a CHILD of the stairs.", this); return; }
#if UNITY_EDITOR
        FillDefaultMaterials();
#endif

        s.Reseed(s.seed * 7919 + 101);
        var mb = new TempleStairs.MeshBuilder(3);
        Build(s, mb);

        if (mesh == null) mesh = new Mesh { name = "Temple Stairs Roof", hideFlags = HideFlags.DontSave };
        mb.WriteTo(mesh);
        GetComponent<MeshFilter>().sharedMesh = mesh;
        GetComponent<MeshRenderer>().sharedMaterials = new[] { s.stoneMaterial, ceilingMaterial, runeEdgeMaterial };

        var mc = GetComponent<MeshCollider>();
        if (addCollider)
        {
            if (mc == null) mc = gameObject.AddComponent<MeshCollider>();
            mc.enabled = true;
            mc.convex = false;
            mc.sharedMesh = null;
            mc.sharedMesh = mesh;
        }
        else if (mc != null) mc.enabled = false;
    }

    // One stone per step, each sitting 'headroom' above its step: together an upside-down staircase.
    // Neighbouring stones only touch face to face (no overlapping surfaces), so nothing flickers.
    void Build(TempleStairs s, TempleStairs.MeshBuilder mb)
    {
        int n = s.stepCount;
        float h = s.StepHeight, d = s.stepDepth, D = s.TotalDepth;
        float T = Mathf.Max(thickness, h + 0.1f);
        float xw = s.width * 0.5f + (s.sideWalls ? s.sideWallThickness : 0f) + sideOverhang;
        float W = 2f * xw;
        float bv = Mathf.Min(Mathf.Max(0.01f, s.bevel), h * 0.3f);
        float zStart = -endOverhang, zEnd = D + endOverhang;

        for (int i = 0; i < n; i++)
        {
            bool first = i == 0, last = i == n - 1;
            float za = first ? zStart : i * d;
            float zb = last ? zEnd : (i + 1) * d;
            float y0 = (i + 1) * h + headroom;

            var faces = new TempleStairs.FacePatch[6];
            faces[F.Up] = faces[F.Left] = faces[F.Right] = Stone;
            faces[F.Down] = Mural;
            faces[F.Back] = first ? Runes : Stone;      // front edge of the roof
            faces[F.Forward] = last ? Stone : Runes;    // upside-down step edge (or back of the roof)

            var win = new Rect?[6];
            // ceiling relief: each stone shows its own slice, so the whole carving runs over the ceiling
            Rect m = Mural.rects[0];
            float v0 = m.y + m.height * (za - zStart) / (zEnd - zStart);
            float v1 = m.y + m.height * (zb - zStart) / (zEnd - zStart);
            win[F.Down] = new Rect(m.x, v0, m.width, v1 - v0);
            // rune edge under the roof: only the lowest 'h' of the face shows, put the runes there
            if (!last) win[F.Forward] = RuneWindow(s, W, h, T / h, mirror: true);
            if (first) win[F.Back] = RuneWindow(s, W, T, 1f, mirror: false);

            mb.BevelBox(new Vector3(-xw, y0, za), new Vector3(xw, y0 + T, zb), bv, faces, s, false, win);
        }
    }

    // A strip of the rune border that keeps the letters' shape for a face 'width' x 'height' metres.
    // 'stretch' > 1 makes the band cover only the bottom 1/stretch of the face.
    static Rect RuneWindow(TempleStairs s, float width, float height, float stretch, bool mirror)
    {
        Rect r = Runes.rects[0];
        float uw = Mathf.Min(r.width, width / height * r.height);
        float u = r.x + s.Rand(0f, 1f) * (r.width - uw);
        float vh = r.height * stretch;
        return mirror ? new Rect(u + uw, r.y, -uw, vh) : new Rect(u, r.y, uw, vh);
    }

}

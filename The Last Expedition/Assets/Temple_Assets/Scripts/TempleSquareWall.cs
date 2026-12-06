using System.Collections.Generic;
using UnityEngine;
using F = TempleStairs.F;
using Patches = TempleStairs.Patches;
using FacePatch = TempleStairs.FacePatch;
using MeshBuilder = TempleStairs.MeshBuilder;

/// <summary>
/// Square stone wall, the square twin of <see cref="TempleCircularWall"/>: same staggered block courses, plinth,
/// carved serpent frieze and capping, same Ruins_Wall_01 texture. Four straight sides; the blocks interlock at
/// the corners (long and short sides swap every course, like real masonry).
/// Openings sit on a side (North = blue Z arrow, East = red X arrow ...) with an offset along it.
/// The pivot is the centre of the square, at the bottom of the wall.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class TempleSquareWall : MonoBehaviour, IStoneSource
{
    public enum Side { North, East, South, West }

    [System.Serializable]
    public class Opening
    {
        [Tooltip("Which side of the square. North = the object's blue (Z) arrow, East = red (X) arrow.")]
        public Side side = Side.South;
        [Tooltip("Slide the opening along its side (metres from the middle of the side).")]
        public float offset;
        [Tooltip("Width of the opening (metres).")]
        [Min(0.3f)] public float width = 8f;
        [Tooltip("Height of the opening (metres). As high as the wall (or more) = a full gap with no lintel.")]
        [Min(0.3f)] public float height = 6.6f;
        public Opening() { }
        public Opening(Side side, float offset, float width, float height) { this.side = side; this.offset = offset; this.width = width; this.height = height; }
    }

    [Header("Square")]
    [Tooltip("Outside size of the square (metres), corner to corner along a side. 45.6 = the round wall's outside diameter.")]
    [Min(3f)] public float size = 45.6f;
    [Tooltip("Total height of the wall (metres).")]
    [Min(1f)] public float height = 9f;
    [Tooltip("Thickness of the wall (metres).")]
    [Min(0.2f)] public float thickness = 0.8f;

    [Header("Openings (doorways)")]
    public List<Opening> openings = new List<Opening>
    {
        new Opening(Side.South, 0f, 8f, 6.6f),
        new Opening(Side.North, 0f, 8f, 6.6f),
    };
    [Tooltip("How far the stone lintel over a doorway reaches past each side of it (metres).")]
    [Min(0f)] public float lintelOverhang = 0.35f;

    [Header("Stones")]
    [Tooltip("Height of one course (row) of blocks (metres).")]
    [Min(0.2f)] public float courseHeight = 0.55f;
    [Tooltip("Average length of a block (metres).")]
    [Min(0.3f)] public float blockLength = 1.3f;
    [Tooltip("Wider base course at the bottom.")]
    public bool plinth = true;
    [Tooltip("Course of carved serpent stones just under the top.")]
    public bool carvedFrieze = true;
    [Tooltip("Wider capping stones on top.")]
    public bool coping = true;
    [Tooltip("Rounded edge size of every stone (metres).")]
    [Range(0f, 0.08f)] public float bevel = 0.03f;
    [Tooltip("How uneven the blocks are.")]
    [Range(0f, 1f)] public float wear = 0.5f;
    [Tooltip("Change to reshuffle the blocks and their textures.")]
    public int seed = 1;

    [Header("Material (Ruins_Wall_01 material is used when empty)")]
    public Material wallMaterial;

    [Header("Collision")]
    public bool addCollider = true;

    // Same texture areas as the round wall (Ruins_Wall_01).
    static readonly Patches Stone = new Patches(0, 14f,
        new Rect(0.090f, 0.520f, 0.150f, 0.150f),
        new Rect(0.660f, 0.840f, 0.170f, 0.090f),
        new Rect(0.600f, 0.590f, 0.100f, 0.070f));
    static readonly Patches Plain = new Patches(0, 14f,
        new Rect(0.660f, 0.840f, 0.170f, 0.090f));
    static readonly Patches Serpent = new Patches(0, 6f,
        new Rect(0.590f, 0.718f, 0.175f, 0.075f));

    /// <summary>Half the outside size.</summary>
    public float OuterHalf => size * 0.5f;
    /// <summary>Half the inside size (centre to the inside face).</summary>
    public float InnerHalf => Mathf.Max(0.5f, size * 0.5f - thickness);

#if UNITY_EDITOR
    const string WallMaterialGuid = "8cef2e31b573402ab19ec58cbc2152a8"; // Ruins_Wall_01__Material_003.mat
    void FillDefaultMaterial()
    {
        if (wallMaterial == null)
            wallMaterial = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(UnityEditor.AssetDatabase.GUIDToAssetPath(WallMaterialGuid));
    }
    void Reset() { FillDefaultMaterial(); dirty = true; }
#endif

    Mesh visualMesh, collisionMesh;
    bool dirty;
    System.Random rng = new System.Random(1);

    void OnEnable() => Rebuild();
    void OnDisable() { DestroyMesh(ref visualMesh); DestroyMesh(ref collisionMesh); }
    void OnValidate() => dirty = true;
    void Update() { if (dirty) Rebuild(); }
    public void MarkDirty() => dirty = true;

    Rect IStoneSource.Window(Patches set, float u, float v) => TempleStairs.PickWindow(rng, set, u, v);
    float Rand(float a, float b) => a + (float)rng.NextDouble() * (b - a);

    [ContextMenu("Rebuild")]
    public void Rebuild()
    {
        dirty = false;
#if UNITY_EDITOR
        FillDefaultMaterial();
#endif
        rng = new System.Random(seed);
        var mb = new MeshBuilder(1);
        var cb = new MeshBuilder(1);
        var courses = Courses();

        for (int s = 0; s < 4; s++)
        {
            var side = (Side)s;
            Frame(mb, side); Frame(cb, side);
            bool longSide = s % 2 == 0; // North/South run past the corners on even courses, East/West on odd ones
            foreach (var c in courses)
            {
                bool runsPast = (c.index % 2 == 0) == longSide;
                // outside corner: out to the outer face (plus overhang); inside: stop at the other sides' inner face
                float half = runsPast ? c.x1 : c.x0;
                var spans = Spans(c, side, -half, half, out var lintels);
                foreach (var (za, zb) in spans)
                {
                    if (addCollider)
                        cb.BevelBox(new Vector3(c.x0, c.y0, za), new Vector3(c.x1, c.y1, zb), 0f, AllFaces(Plain), this);
                    foreach (var (ba, bb) in Blocks(za, zb, lintels, c.index))
                        AddBlock(mb, c, ba, bb);
                }
            }
        }

        mb.warp = null; cb.warp = null;
        if (visualMesh == null) visualMesh = NewMesh("Temple Square Wall");
        mb.WriteTo(visualMesh);
        GetComponent<MeshFilter>().sharedMesh = visualMesh;
        GetComponent<MeshRenderer>().sharedMaterials = new[] { wallMaterial };

        var mc = GetComponent<MeshCollider>();
        if (addCollider)
        {
            if (collisionMesh == null) collisionMesh = NewMesh("Temple Square Wall Collider");
            cb.WriteTo(collisionMesh);
            if (mc == null) mc = gameObject.AddComponent<MeshCollider>();
            mc.enabled = true;
            mc.convex = false;
            mc.sharedMesh = null;
            mc.sharedMesh = collisionMesh;
        }
        else if (mc != null) mc.enabled = false;
    }

    // ------------------------------------------------------------------ courses
    enum Kind { Plinth, Body, Frieze, Coping }
    struct Course { public Kind kind; public int index; public float y0, y1, x0, x1; }

    // x0/x1 = distance from the centre to the inside / outside face of the course.
    List<Course> Courses()
    {
        var list = new List<Course>();
        float plinthH = plinth ? Mathf.Min(0.45f, height * 0.15f) : 0f;
        float copingH = coping ? Mathf.Min(0.28f, height * 0.1f) : 0f;
        float friezeH = carvedFrieze ? Mathf.Min(0.5f, height * 0.15f) : 0f;
        float bodyTop = height - copingH - friezeH;
        int bodyN = Mathf.Max(1, Mathf.RoundToInt((bodyTop - plinthH) / courseHeight));
        float bodyH = (bodyTop - plinthH) / bodyN;

        void Add(Kind k, float y0, float y1, float overhang)
        {
            list.Add(new Course { kind = k, index = list.Count, y0 = y0, y1 = y1, x0 = InnerHalf - overhang, x1 = OuterHalf + overhang });
        }
        if (plinth) Add(Kind.Plinth, 0f, plinthH, 0.08f);
        for (int j = 0; j < bodyN; j++) Add(Kind.Body, plinthH + j * bodyH, plinthH + (j + 1) * bodyH, 0f);
        if (carvedFrieze) Add(Kind.Frieze, bodyTop, bodyTop + friezeH, 0.03f);
        if (coping) Add(Kind.Coping, height - copingH, height, 0.12f);
        return list;
    }

    /// <summary>Where an opening's middle is along its side (kept inside the side, clear of the corners).</summary>
    public float OpeningCentre(Opening o)
    {
        float room = Mathf.Max(0f, InnerHalf - OpeningWidth(o) * 0.5f - 0.3f);
        return Mathf.Clamp(o.offset, -room, room);
    }
    /// <summary>Width of an opening (no wider than the inside of its side).</summary>
    public float OpeningWidth(Opening o) => Mathf.Min(o.width, InnerHalf * 2f - 0.6f);

    // Parts of a course on one side that are wall (not opening), from lo to hi along the side.
    List<(float, float)> Spans(Course c, Side side, float lo, float hi, out List<(float, float)> lintels)
    {
        var cuts = new List<(float, float)>();
        lintels = new List<(float, float)>();
        foreach (var o in openings)
        {
            if (o == null || o.side != side) continue;
            float w = OpeningWidth(o), mid = OpeningCentre(o);
            if (c.y0 < o.height - 0.05f) cuts.Add((mid - w * 0.5f, mid + w * 0.5f));
            else if (IsLintelCourse(c, o)) lintels.Add((mid - w * 0.5f - lintelOverhang, mid + w * 0.5f + lintelOverhang));
        }
        cuts = Merge(cuts);
        lintels = Merge(lintels);

        var spans = new List<(float, float)>();
        float z = lo;
        foreach (var (a, b) in cuts)
        {
            if (a - z > 0.15f) spans.Add((z, a));
            z = Mathf.Max(z, b);
        }
        if (hi - z > 0.15f) spans.Add((z, hi));
        return spans;
    }

    bool IsLintelCourse(Course c, Opening o)
    {
        foreach (var other in Courses())
            if (other.y0 >= o.height - 0.05f) return other.index == c.index;
        return false;
    }

    static List<(float, float)> Merge(List<(float, float)> list)
    {
        list.Sort((p, q) => p.Item1.CompareTo(q.Item1));
        var o = new List<(float, float)>();
        foreach (var s in list)
        {
            if (o.Count > 0 && s.Item1 <= o[o.Count - 1].Item2) o[o.Count - 1] = (o[o.Count - 1].Item1, Mathf.Max(o[o.Count - 1].Item2, s.Item2));
            else o.Add(s);
        }
        return o;
    }

    // Splits a span into blocks of about blockLength; lintels stay one long stone.
    List<(float, float)> Blocks(float za, float zb, List<(float, float)> lintels, int course)
    {
        var fixedParts = new List<(float, float)>();
        foreach (var (a, b) in lintels)
        {
            float a2 = Mathf.Max(a, za), b2 = Mathf.Min(b, zb);
            if (b2 - a2 > 0.1f) fixedParts.Add((a2, b2));
        }
        var result = new List<(float, float)>();
        float z = za;
        bool first = true;
        foreach (var (a, b) in fixedParts)
        {
            Fill(result, z, a, first && course % 2 == 1);
            first = false;
            result.Add((a, b));
            z = b;
        }
        Fill(result, z, zb, first && course % 2 == 1);
        return result;
    }

    // halfFirst: start with a half block, so the joints of one course sit over the middle of the blocks below
    void Fill(List<(float, float)> result, float a, float b, bool halfFirst)
    {
        float min = blockLength * 0.4f;
        if (b - a < 0.02f) return;
        if (b - a < min * 2f) { result.Add((a, b)); return; }
        float z = a;
        bool firstBlock = true;
        while (b - z > 0.001f)
        {
            float len = blockLength * Rand(0.75f, 1.25f) * (firstBlock && halfFirst ? 0.5f : 1f);
            firstBlock = false;
            float e = z + Mathf.Max(len, min);
            if (b - e < min) e = b; // no slivers at the end
            result.Add((z, e));
            z = e;
        }
    }

    // ------------------------------------------------------------------ blocks
    void AddBlock(MeshBuilder mb, Course c, float za, float zb)
    {
        var faces = new FacePatch[6];
        faces[F.Up] = faces[F.Forward] = faces[F.Back] = c.kind == Kind.Coping ? Plain : Stone;
        faces[F.Down] = c.y0 > 0.001f ? (FacePatch)Stone : null;
        faces[F.Left] = faces[F.Right] = c.kind == Kind.Frieze ? Serpent : Stone;

        float bulge = c.kind == Kind.Body ? wear * Rand(0f, 0.02f) : 0f;
        float sink = c.kind == Kind.Coping ? wear * Rand(0f, 0.015f) : 0f;
        float bv = Mathf.Min(bevel, (c.y1 - c.y0) * 0.3f, (zb - za) * 0.3f);
        mb.BevelBox(new Vector3(c.x0 - bulge, c.y0, za), new Vector3(c.x1 + bulge, c.y1 - sink, zb), bv, faces, this);
    }

    static FacePatch[] AllFaces(Patches p)
    {
        var f = new FacePatch[6];
        for (int i = 0; i < 6; i++) f[i] = p;
        return f;
    }

    /// <summary>Outward direction of a side (local space).</summary>
    public static Vector3 Out(Side s)
    {
        switch (s)
        {
            case Side.North: return Vector3.forward;
            case Side.East: return Vector3.right;
            case Side.South: return Vector3.back;
            default: return Vector3.left;
        }
    }
    /// <summary>Direction along a side that 'offset' measures (local space).</summary>
    public static Vector3 Along(Side s) { var o = Out(s); return new Vector3(-o.z, 0f, o.x); }

    // Blocks are laid out with x = distance from the centre, z = position along the side; this turns them onto the side.
    static void Frame(MeshBuilder mb, Side side)
    {
        Vector3 o = Out(side), a = Along(side);
        mb.warpMaxLength = 0f;
        mb.warp = p => p.x * o + p.y * Vector3.up + p.z * a;
        mb.warpNormal = (c, n) => (n.x * o + n.y * Vector3.up + n.z * a).normalized;
    }

    /// <summary>Real top of an opening: it ends at the bottom of the first course above its height.</summary>
    public float OpeningTop(Opening o)
    {
        foreach (var c in Courses())
            if (c.y0 >= o.height - 0.05f) return c.y0;
        return height;
    }

    /// <summary>Local position of an opening's middle (in the middle of the wall's thickness), at height y.</summary>
    public Vector3 OpeningPoint(Opening o, float y)
    {
        float mid = (InnerHalf + OuterHalf) * 0.5f;
        return Out(o.side) * mid + Along(o.side) * OpeningCentre(o) + Vector3.up * y;
    }

    static Mesh NewMesh(string name) => new Mesh { name = name, hideFlags = HideFlags.DontSave };

    static void DestroyMesh(ref Mesh m)
    {
        if (m == null) return;
        if (Application.isPlaying) Destroy(m); else DestroyImmediate(m);
        m = null;
    }
}

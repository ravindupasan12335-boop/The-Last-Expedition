using System.Collections.Generic;
using UnityEngine;
using F = TempleStairs.F;
using Patches = TempleStairs.Patches;
using FacePatch = TempleStairs.FacePatch;
using MeshBuilder = TempleStairs.MeshBuilder;

/// <summary>
/// A round stone wall (always a full ring) built from staggered courses of cut blocks, using the
/// Ruins_Wall_01 texture: a base plinth, block courses, a carved serpent frieze and a capping course on top.
/// Add as many openings (doorways) as you like anywhere around the ring: each one has an angle, a width and a
/// height. Lower than the wall = a doorway with a stone lintel above it; as high as the wall = a full gap.
/// Select the wall and drag the round handles in the Scene view to slide the openings around the ring.
/// The pivot is the centre of the ring, at the bottom of the wall.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class TempleCircularWall : MonoBehaviour, IStoneSource
{
    [System.Serializable]
    public class Opening
    {
        [Tooltip("Where the opening is around the ring (degrees). 0 = the object's red (X) arrow, 90 = blue (Z) arrow.")]
        [Range(-180f, 180f)] public float angle;
        [Tooltip("Width of the opening (metres).")]
        [Min(0.3f)] public float width = 2.4f;
        [Tooltip("Height of the opening (metres). As high as the wall (or more) = a full gap with no lintel.")]
        [Min(0.3f)] public float height = 3.2f;
        public Opening() { }
        public Opening(float angle, float width, float height) { this.angle = angle; this.width = width; this.height = height; }
    }

    [Header("Ring")]
    [Tooltip("Inner radius of the wall (metres): the distance from the centre to the inside face.")]
    [Min(1f)] public float radius = 8f;
    [Tooltip("Total height of the wall (metres).")]
    [Min(1f)] public float height = 4.5f;
    [Tooltip("Thickness of the wall (metres).")]
    [Min(0.2f)] public float thickness = 0.8f;

    [Header("Openings (doorways)")]
    public List<Opening> openings = new List<Opening> { new Opening(-90f, 2.4f, 3.2f) };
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

    // Areas of Ruins_Wall_01's texture (Unity UV space).
    static readonly Patches Stone = new Patches(0, 14f,
        new Rect(0.090f, 0.520f, 0.150f, 0.150f),   // cracked cut blocks
        new Rect(0.660f, 0.840f, 0.170f, 0.090f),   // light dressed stone
        new Rect(0.600f, 0.590f, 0.100f, 0.070f));  // broken blocks
    static readonly Patches Plain = new Patches(0, 14f,
        new Rect(0.660f, 0.840f, 0.170f, 0.090f));
    static readonly Patches Serpent = new Patches(0, 6f,
        new Rect(0.590f, 0.718f, 0.175f, 0.075f));   // carved serpent band

    public float MidRadius => radius + thickness * 0.5f;
    public float Circumference => 2f * Mathf.PI * MidRadius;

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
        var courses = Courses();
        var mb = new MeshBuilder(1);
        var cb = new MeshBuilder(1);
        Bend(mb); Bend(cb);

        foreach (var c in courses)
        {
            var spans = Spans(c, out var lintels);
            foreach (var (za, zb) in spans)
            {
                if (addCollider)
                    cb.BevelBox(new Vector3(c.x0, c.y0, za), new Vector3(c.x1, c.y1, zb), 0f, AllFaces(Plain), this);
                foreach (var (ba, bb) in Blocks(za, zb, lintels))
                    AddBlock(mb, c, ba, bb);
            }
        }

        mb.warp = null; cb.warp = null;
        if (visualMesh == null) visualMesh = NewMesh("Temple Circular Wall");
        mb.WriteTo(visualMesh);
        GetComponent<MeshFilter>().sharedMesh = visualMesh;
        GetComponent<MeshRenderer>().sharedMaterials = new[] { wallMaterial };

        var mc = GetComponent<MeshCollider>();
        if (addCollider)
        {
            if (collisionMesh == null) collisionMesh = NewMesh("Temple Circular Wall Collider");
            cb.WriteTo(collisionMesh);
            if (mc == null) mc = gameObject.AddComponent<MeshCollider>();
            mc.enabled = true;
            mc.convex = false;
            mc.sharedMesh = null;
            mc.sharedMesh = collisionMesh;
        }
        else if (mc != null) mc.enabled = false;

        // doors and levers follow their openings
        foreach (var d in GetComponentsInChildren<TempleRingDoor>(true)) d.Rebuild();
        foreach (var d in GetComponentsInChildren<TempleRingDoubleDoor>(true)) d.Rebuild();
        foreach (var l in GetComponentsInChildren<TempleLever>(true)) l.Place();
    }

    // ------------------------------------------------------------------ courses
    enum Kind { Plinth, Body, Frieze, Coping }
    struct Course { public Kind kind; public int index; public float y0, y1, x0, x1, seam; }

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
            int i = list.Count;
            list.Add(new Course
            {
                kind = k, index = i, y0 = y0, y1 = y1,
                x0 = radius - overhang, x1 = radius + thickness + overhang,
                seam = (i % 2) * 0.5f * blockLength + i * 0.137f * blockLength, // stagger the joints
            });
        }
        if (plinth) Add(Kind.Plinth, 0f, plinthH, 0.08f);
        for (int j = 0; j < bodyN; j++) Add(Kind.Body, plinthH + j * bodyH, plinthH + (j + 1) * bodyH, 0f);
        if (carvedFrieze) Add(Kind.Frieze, bodyTop, bodyTop + friezeH, 0.03f);
        if (coping) Add(Kind.Coping, height - copingH, height, 0.12f);
        return list;
    }

    // Parts of a course that are wall (not opening), in distance-around-the-ring units starting at the course's seam.
    List<(float, float)> Spans(Course c, out List<(float, float)> lintels)
    {
        float C = Circumference;
        var cuts = new List<(float, float)>();
        lintels = new List<(float, float)>();
        foreach (var o in openings)
        {
            if (o == null) continue;
            float w = Mathf.Min(o.width, C * 0.95f);
            float mid = o.angle * Mathf.Deg2Rad * MidRadius;
            if (c.y0 < o.height - 0.05f) AddWrapped(cuts, mid - w * 0.5f, mid + w * 0.5f, c.seam, C);
            else if (IsLintelCourse(c, o)) AddWrapped(lintels, mid - w * 0.5f - lintelOverhang, mid + w * 0.5f + lintelOverhang, c.seam, C);
        }
        cuts = Merge(cuts);
        lintels = Merge(lintels);

        var spans = new List<(float, float)>();
        float z = c.seam;
        foreach (var (a, b) in cuts)
        {
            if (a - z > 0.15f) spans.Add((z, a));
            z = Mathf.Max(z, b);
        }
        if (c.seam + C - z > 0.15f) spans.Add((z, c.seam + C));
        return spans;
    }

    // The course directly above a doorway's top carries its lintel.
    bool IsLintelCourse(Course c, Opening o)
    {
        foreach (var other in Courses())
            if (other.y0 >= o.height - 0.05f) return other.index == c.index;
        return false;
    }

    static void AddWrapped(List<(float, float)> list, float a, float b, float start, float C)
    {
        float a2 = start + Mathf.Repeat(a - start, C), b2 = a2 + (b - a);
        if (b2 <= start + C) list.Add((a2, b2));
        else { list.Add((a2, start + C)); list.Add((start, b2 - C)); }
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
    List<(float, float)> Blocks(float za, float zb, List<(float, float)> lintels)
    {
        var fixedParts = new List<(float, float)>();
        foreach (var (a, b) in lintels)
        {
            float a2 = Mathf.Max(a, za), b2 = Mathf.Min(b, zb);
            if (b2 - a2 > 0.1f) fixedParts.Add((a2, b2));
        }
        var result = new List<(float, float)>();
        float z = za;
        foreach (var (a, b) in fixedParts)
        {
            Fill(result, z, a);
            result.Add((a, b));
            z = b;
        }
        Fill(result, z, zb);
        return result;
    }

    void Fill(List<(float, float)> result, float a, float b)
    {
        float min = blockLength * 0.4f;
        if (b - a < 0.02f) return;
        if (b - a < min * 2f) { result.Add((a, b)); return; }
        float z = a;
        while (b - z > 0.001f)
        {
            float len = blockLength * Rand(0.75f, 1.25f);
            float e = z + len;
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

        float bulge = c.kind == Kind.Body ? wear * Rand(0f, 0.02f) : 0f;   // blocks stick out a little, unevenly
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

    // Lay blocks out straight (x = distance from centre, z = distance around the ring at the middle of the wall)
    // and bend them into the ring.
    void Bend(MeshBuilder mb)
    {
        float r = MidRadius;
        mb.warpMaxLength = Mathf.Clamp(r * 0.08f, 0.3f, 1f); // long stones (lintels) still follow the curve
        mb.warp = p =>
        {
            float a = p.z / r;
            return new Vector3(p.x * Mathf.Cos(a), p.y, p.x * Mathf.Sin(a));
        };
        mb.warpNormal = (c, n) =>
        {
            float a = c.z / r;
            var radial = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            var around = new Vector3(-Mathf.Sin(a), 0f, Mathf.Cos(a));
            return (n.x * radial + n.y * Vector3.up + n.z * (r / Mathf.Max(Mathf.Abs(c.x), 0.01f)) * around).normalized;
        };
    }

    /// <summary>Real top of an opening: it is cut course by course, so it ends at the bottom of the first course above its height.</summary>
    public float OpeningTop(Opening o)
    {
        foreach (var c in Courses())
            if (c.y0 >= o.height - 0.05f) return c.y0;
        return height;
    }
    /// <summary>Width of an opening around the ring (measured at the middle of the wall).</summary>
    public float OpeningWidth(Opening o) => Mathf.Min(o.width, Circumference * 0.95f);
    /// <summary>Distance around the ring (at the middle of the wall) of an angle.</summary>
    public float ArcAt(float angleDeg) => angleDeg * Mathf.Deg2Rad * MidRadius;

    /// <summary>Local position on the ring (middle of the wall) at an angle, at height y.</summary>
    public Vector3 PointAt(float angleDeg, float y)
    {
        float a = angleDeg * Mathf.Deg2Rad;
        return new Vector3(MidRadius * Mathf.Cos(a), y, MidRadius * Mathf.Sin(a));
    }

    static Mesh NewMesh(string name) => new Mesh { name = name, hideFlags = HideFlags.DontSave };

    static void DestroyMesh(ref Mesh m)
    {
        if (m == null) return;
        if (Application.isPlaying) Destroy(m); else DestroyImmediate(m);
        m = null;
    }
}

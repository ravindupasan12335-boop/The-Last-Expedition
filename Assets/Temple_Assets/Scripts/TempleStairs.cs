using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Adjustable stone staircase for the temple. Change the values in the Inspector and the stairs rebuild instantly.
/// Built from separate bevelled stones: each step is a row of slabs (cracked floor stone on top, carved rune band
/// on the front) and the side walls are staggered courses of cut blocks. Every stone shows a different patch of the
/// temple textures, so nothing repeats. Change "Seed" to reshuffle the stones.
/// The pivot is the bottom-front-centre of the first step; the stairs climb towards the object's blue (Z) arrow.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class TempleStairs : MonoBehaviour, IStoneSource
{
    public enum ColliderMode { SmoothRamp, ExactSteps, None }

    [Header("Size")]
    [Tooltip("Number of steps.")]
    [Range(1, 100)] public int stepCount = 10;
    [Tooltip("Total height from the ground to the top step (metres).")]
    [Min(0.05f)] public float totalHeight = 3f;
    [Tooltip("How deep each step is, front to back (metres).")]
    [Min(0.1f)] public float stepDepth = 0.45f;
    [Tooltip("How wide the stairs are, left to right (metres).")]
    [Min(0.3f)] public float width = 4f;
    [Tooltip("Extra flat platform at the top (metres). 0 = none.")]
    [Min(0f)] public float topLanding = 0f;

    [Header("Side walls")]
    public bool sideWalls = true;
    [Min(0.1f)] public float sideWallThickness = 0.6f;
    [Tooltip("How far the side walls rise above the steps (metres).")]
    [Min(0f)] public float sideWallHeight = 0.6f;
    [Tooltip("Height of one row of wall blocks (metres).")]
    [Min(0.15f)] public float wallBlockHeight = 0.45f;
    [Tooltip("Average length of a wall block (metres).")]
    [Min(0.2f)] public float wallBlockLength = 1.1f;

    [Header("Stones")]
    [Tooltip("Average width of one step slab (metres). Each step is split into slabs of about this size.")]
    [Min(0.2f)] public float slabWidth = 1.3f;
    [Tooltip("Rounded edge size of every stone (metres).")]
    [Range(0f, 0.08f)] public float bevel = 0.025f;
    [Tooltip("Carved rune band on the front of each step.")]
    public bool carvedRisers = true;
    [Tooltip("How uneven the stones are (small random height / position changes).")]
    [Range(0f, 1f)] public float wear = 0.5f;
    [Tooltip("Change to reshuffle which stone texture each piece gets.")]
    public int seed = 1;

    [Header("Materials (temple materials are used when empty)")]
    [Tooltip("Top of the steps. Default: Ruins_Floor_Tile material.")]
    public Material treadMaterial;
    [Tooltip("Step fronts, sides and wall blocks. Default: Ruins_Block_01 material.")]
    public Material stoneMaterial;

    [Header("Collision")]
    [Tooltip("SmoothRamp: a slope the player walks up smoothly (best for the Rigidbody player).\nExactSteps: collider matches every stone.")]
    public ColliderMode colliderMode = ColliderMode.SmoothRamp;

    public float StepHeight => totalHeight / stepCount;
    public float TotalDepth => stepCount * stepDepth + topLanding;

    // ------------------------------------------------------------------ texture patches
    // Clean areas of the temple texture atlases (Unity UV space: x,y = bottom-left, then width,height).
    internal class Patches
    {
        public int submesh; public float metresPerUV; public Rect[] rects;
        public Patches(int sub, float mpu, params Rect[] r) { submesh = sub; metresPerUV = mpu; rects = r; }
    }
    // Ruins_Floor_Tile_BaseColor: large cracked stone slabs.
    internal static readonly Patches TreadTop = new Patches(0, 8f,
        new Rect(0.800f, 0.200f, 0.170f, 0.130f),
        new Rect(0.800f, 0.500f, 0.170f, 0.070f),
        new Rect(0.690f, 0.200f, 0.065f, 0.130f),
        new Rect(0.480f, 0.100f, 0.120f, 0.100f));
    // Ruins_Block_01 diffuse: carved rune bands.
    internal static readonly Patches RuneBand = new Patches(1, 15f,
        new Rect(0.505f, 0.840f, 0.100f, 0.020f),
        new Rect(0.840f, 0.470f, 0.080f, 0.025f),
        new Rect(0.805f, 0.525f, 0.090f, 0.027f),
        new Rect(0.440f, 0.700f, 0.130f, 0.028f));
    // Ruins_Block_01 diffuse: plain cut stone block faces.
    internal static readonly Patches BlockFace = new Patches(1, 10f,
        new Rect(0.720f, 0.310f, 0.070f, 0.120f),
        new Rect(0.815f, 0.395f, 0.060f, 0.050f),
        new Rect(0.820f, 0.310f, 0.060f, 0.070f),
        new Rect(0.360f, 0.775f, 0.240f, 0.060f),
        new Rect(0.760f, 0.570f, 0.120f, 0.075f));

#if UNITY_EDITOR
    const string TreadMaterialGuid = "9f2db255070d4c02960a2d476249d500"; // Ruins_Floor_Tile__Ruins_Floor_Tile.mat
    const string StoneMaterialGuid = "5125f07b37c4b6847beef4c265302373"; // Ruins_Block_01.fbm/Materials/texture_diffuse.mat
    void FillDefaultMaterials()
    {
        if (treadMaterial == null) treadMaterial = LoadMat(TreadMaterialGuid);
        if (stoneMaterial == null) stoneMaterial = LoadMat(StoneMaterialGuid);
    }
    static Material LoadMat(string guid) =>
        UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(UnityEditor.AssetDatabase.GUIDToAssetPath(guid));
    void Reset() { FillDefaultMaterials(); dirty = true; }
#endif

    Mesh visualMesh, collisionMesh;
    bool dirty;
    System.Random rng;
    internal void Reseed(int s) => rng = new System.Random(s);

    void OnEnable() => Rebuild();
    void OnDisable() { DestroyMesh(ref visualMesh); DestroyMesh(ref collisionMesh); }
    void OnValidate() => dirty = true; // rebuilding inside OnValidate is not allowed for colliders, do it next frame
    void Update() { if (dirty) Rebuild(); }

    [ContextMenu("Rebuild")]
    public void Rebuild()
    {
        dirty = false;
#if UNITY_EDITOR
        FillDefaultMaterials();
#endif
        BuildVisual();
        BuildCollider();
        foreach (var roof in GetComponentsInChildren<TempleStairsRoof>(true)) roof.Rebuild();
    }

    // Side wall courses: count, height, and where course j starts (front z). Shared with the roof.
    internal int WallCourses => Mathf.Max(1, Mathf.RoundToInt((totalHeight + sideWallHeight) / wallBlockHeight));
    internal float WallCourseHeight => (totalHeight + sideWallHeight) / WallCourses;
    internal float WallCourseFront(int j)
    {
        float h = StepHeight, d = stepDepth, D = TotalDepth, yb = (j + 1) * WallCourseHeight;
        float zFront = Mathf.Clamp((yb - sideWallHeight - h) * d / h, 0f, Mathf.Max(0f, D - 0.2f));
        zFront = Mathf.Round(zFront / d) * d;                               // line up with a step front
        return Mathf.Min(zFront, D - Mathf.Min(D, 0.3f));
    }
    /// <summary>Height of the top of the side wall at distance z from the front.</summary>
    internal float SideWallTopAt(float z)
    {
        if (!sideWalls) return 0f;
        float top = 0f;
        for (int j = 0; j < WallCourses; j++)
            if (WallCourseFront(j) <= z + 1e-4f) top = (j + 1) * WallCourseHeight;
        return top;
    }

    internal float Rand(float a, float b) => a + (float)rng.NextDouble() * (b - a);

    // ------------------------------------------------------------------ visual
    void BuildVisual()
    {
        rng = new System.Random(seed);
        var mb = new MeshBuilder(2);
        float h = StepHeight, d = stepDepth, hw = width * 0.5f, D = TotalDepth;
        float bv = Mathf.Min(bevel, h * 0.3f, d * 0.3f);

        for (int i = 0; i < stepCount; i++)
        {
            float y0 = i * h, y1 = (i + 1) * h;
            float z0 = i * d;
            bool top = i == stepCount - 1;
            float zEnd = top ? D : (i + 1) * d;

            // Visible stones of this step. The top step / landing is split into rows of about one metre.
            int rows = top ? Mathf.Max(1, Mathf.RoundToInt((zEnd - z0) / Mathf.Max(d, 1f))) : 1;
            for (int r = 0; r < rows; r++)
            {
                float za = Mathf.Lerp(z0, zEnd, (float)r / rows), zb = Mathf.Lerp(z0, zEnd, (float)(r + 1) / rows);
                foreach (var (xa, xb) in SplitWidth(-hw, hw))
                {
                    float sink = wear * Rand(0f, 0.012f);                       // slightly uneven tops
                    float push = r == 0 ? -wear * Rand(0f, 0.015f) : 0f;       // slightly uneven fronts (only forward, never leaving a gap)
                    var faces = new FacePatch[6];
                    faces[F.Up] = TreadTop;
                    faces[F.Back] = r == 0 && carvedRisers ? RuneBand : BlockFace;
                    faces[F.Left] = faces[F.Right] = faces[F.Forward] = BlockFace;
                    mb.BevelBox(new Vector3(xa, y0, za + push), new Vector3(xb, y1 - sink, zb), bv, faces, this);
                }
            }

            // Hidden fill under the next steps; only its back and sides can be seen.
            if (!top)
            {
                var fill = new FacePatch[6];
                fill[F.Forward] = fill[F.Back] = fill[F.Left] = fill[F.Right] = BlockFace;
                mb.BevelBox(new Vector3(-hw, y0, zEnd), new Vector3(hw, y1, D), 0f, fill, this, skipHidden: true);
            }
        }

        if (sideWalls)
        {
            AddSideWall(mb, -hw - sideWallThickness, -hw);
            AddSideWall(mb, hw, hw + sideWallThickness);
        }

        if (visualMesh == null) visualMesh = NewMesh("Temple Stairs");
        mb.WriteTo(visualMesh);
        GetComponent<MeshFilter>().sharedMesh = visualMesh;
        GetComponent<MeshRenderer>().sharedMaterials = new[] { treadMaterial, stoneMaterial };
    }

    // Splits a step into slabs of roughly slabWidth with random joints.
    List<(float, float)> SplitWidth(float a, float b)
    {
        var list = new List<(float, float)>();
        int n = Mathf.Max(1, Mathf.RoundToInt((b - a) / slabWidth));
        float step = (b - a) / n, x = a;
        for (int k = 0; k < n; k++)
        {
            float next = k == n - 1 ? b : a + (k + 1) * step + Rand(-0.3f, 0.3f) * step;
            list.Add((x, next));
            x = next;
        }
        return list;
    }

    // Side wall: courses of staggered blocks. Each course starts where the steps rise above it,
    // giving the classic stepped temple cheek-wall.
    void AddSideWall(MeshBuilder mb, float x0, float x1)
    {
        float D = TotalDepth;
        int courses = WallCourses;
        float ch = WallCourseHeight;
        float bv = Mathf.Min(bevel * 1.2f, ch * 0.3f);

        for (int j = 0; j < courses; j++)
        {
            float ya = j * ch, yb = (j + 1) * ch;
            // where the line "sideWallHeight above the step fronts" reaches this course's top
            float z = WallCourseFront(j);
            float offset = (j % 2 == 0 ? 0.5f : 0f) * wallBlockLength;      // stagger the joints
            bool first = true;
            while (z < D - 0.001f)
            {
                float len = wallBlockLength * Rand(0.75f, 1.25f);
                if (first) { len = Mathf.Max(0.3f, len - offset); first = false; }
                float zb = z + len;
                if (D - zb < wallBlockLength * 0.4f) zb = D;                // no slivers at the back
                float bulge = wear * Rand(0f, 0.012f);
                var faces = new FacePatch[6];
                faces[F.Left] = faces[F.Right] = faces[F.Up] = faces[F.Back] = faces[F.Forward] = BlockFace;
                mb.BevelBox(new Vector3(x0 - bulge, ya, z), new Vector3(x1 + bulge, yb, zb), bv, faces, this);
                z = zb;
            }
        }
    }

    // ------------------------------------------------------------------ collider
    void BuildCollider()
    {
        var mc = GetComponent<MeshCollider>();
        if (colliderMode == ColliderMode.None)
        {
            if (mc != null) mc.enabled = false;
            return;
        }
        if (mc == null) mc = gameObject.AddComponent<MeshCollider>();
        mc.enabled = true;
        mc.convex = false;

        if (colliderMode == ColliderMode.ExactSteps)
        {
            mc.sharedMesh = null;
            mc.sharedMesh = visualMesh;
            return;
        }

        // Smooth ramp through the front edge of every step (so feet never sink into a step), starting on the
        // ground one step-depth in front of the stairs, then flat across the top step / landing.
        rng = new System.Random(seed);
        var b = new MeshBuilder(1);
        float hw = width * 0.5f, H = totalHeight, D = TotalDepth;
        float zTop = (stepCount - 1) * stepDepth, zStart = -stepDepth;
        b.Quad(new Vector3(-hw, 0, zStart), new Vector3(-hw, H, zTop), new Vector3(hw, H, zTop), new Vector3(hw, 0, zStart));
        b.Quad(new Vector3(-hw, H, zTop), new Vector3(-hw, H, D), new Vector3(hw, H, D), new Vector3(hw, H, zTop));
        b.Quad(new Vector3(hw, 0, D), new Vector3(hw, H, D), new Vector3(-hw, H, D), new Vector3(-hw, 0, D));
        b.Quad(new Vector3(-hw, 0, D), new Vector3(-hw, H, D), new Vector3(-hw, H, zTop), new Vector3(-hw, 0, zStart));
        b.Quad(new Vector3(hw, 0, zStart), new Vector3(hw, H, zTop), new Vector3(hw, H, D), new Vector3(hw, 0, D));
        if (sideWalls)
        {
            AddSideWall(b, -hw - sideWallThickness, -hw);
            AddSideWall(b, hw, hw + sideWallThickness);
        }
        if (collisionMesh == null) collisionMesh = NewMesh("Temple Stairs Collider");
        b.WriteTo(collisionMesh);
        mc.sharedMesh = null;
        mc.sharedMesh = collisionMesh;
    }

    // ------------------------------------------------------------------ helpers
    static Mesh NewMesh(string name) => new Mesh { name = name, hideFlags = HideFlags.DontSave };

    static void DestroyMesh(ref Mesh m)
    {
        if (m == null) return;
        if (Application.isPlaying) Destroy(m); else DestroyImmediate(m);
        m = null;
    }

    // Face indices of a box.
    internal static class F { public const int Right = 0, Left = 1, Up = 2, Down = 3, Forward = 4, Back = 5; }

    // Which patch set a face uses (null = face not drawn).
    internal class FacePatch
    {
        public readonly Patches p;
        FacePatch(Patches p) { this.p = p; }
        public static implicit operator FacePatch(Patches p) => p == null ? null : new FacePatch(p);
    }

    // Picks a random window inside one of the patches, sized so a metre of stone keeps a sensible texture size.
    internal Rect Window(Patches set, float metresU, float metresV) => PickWindow(rng, set, metresU, metresV);
    Rect IStoneSource.Window(Patches set, float metresU, float metresV) => Window(set, metresU, metresV);

    internal static Rect PickWindow(System.Random rng, Patches set, float metresU, float metresV)
    {
        Rect r = set.rects[rng.Next(set.rects.Length)];
        float wu = Mathf.Max(metresU, 0.01f) / set.metresPerUV, wv = Mathf.Max(metresV, 0.01f) / set.metresPerUV;
        float s = Mathf.Min(1f, r.width / wu, r.height / wv);
        wu *= s; wv *= s;
        float x = r.x + (float)rng.NextDouble() * (r.width - wu), y = r.y + (float)rng.NextDouble() * (r.height - wv);
        return rng.Next(2) == 0 ? new Rect(x, y, wu, wv) : new Rect(x + wu, y, -wu, wv); // random mirror
    }

    internal class MeshBuilder
    {
        readonly List<Vector3> v = new List<Vector3>();
        readonly List<Vector3> n = new List<Vector3>();
        readonly List<Vector2> uv = new List<Vector2>();
        readonly List<int>[] tris;

        // Optional bend applied to everything added after it is set (used by the spiral stairs):
        // warp maps a point, warpNormal maps a normal given the polygon's centre (both in unbent space).
        public System.Func<Vector3, Vector3> warp;
        public System.Func<Vector3, Vector3, Vector3> warpNormal;
        // When bending, faces longer than this along z are cut into strips so they follow the curve. 0 = never.
        public float warpMaxLength;

        public MeshBuilder(int submeshes)
        {
            tris = new List<int>[submeshes];
            for (int i = 0; i < submeshes; i++) tris[i] = new List<int>();
        }

        // Plain quad for collision meshes (normal from winding).
        // Top/bottom faces normally run the texture across x; set this to run it along z instead.
        public bool swapTopUV;
        int[] AxesFor(int face) => swapTopUV && Axis(face) == 1 ? new[] { 2, 0 } : UvAxes[Axis(face)];

        // Any flat polygon with its own UVs.
        public void Polygon(int sub, Vector3 normal, Vector3[] p, Vector2[] uv) => Poly(sub, normal, p, uv);

        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            Vector3 nrm = Vector3.Cross(b - a, c - a).normalized;
            Poly(0, nrm, new[] { a, b, c, d }, new Vector2[4]);
        }

        // Adds a polygon (fan), fixing the winding so it faces 'normal'.
        void Poly(int sub, Vector3 normal, Vector3[] p, Vector2[] t)
        {
            if (sub >= tris.Length) sub = 0;
            if (warp != null && warpMaxLength > 0f && p.Length == 4)
            {
                // Long quads would stay flat when bent: cut them into strips along z first.
                float dzA = Mathf.Max(Mathf.Abs(p[1].z - p[0].z), Mathf.Abs(p[2].z - p[3].z));
                float dzB = Mathf.Max(Mathf.Abs(p[3].z - p[0].z), Mathf.Abs(p[2].z - p[1].z));
                float dz = Mathf.Max(dzA, dzB);
                if (dz > warpMaxLength)
                {
                    int k = Mathf.CeilToInt(dz / warpMaxLength);
                    // edges e0: a0->a1 and e1: b0->b1 run along z; strips go between them
                    int a0, a1, b0, b1;
                    if (dzA >= dzB) { a0 = 0; a1 = 1; b0 = 3; b1 = 2; } else { a0 = 0; a1 = 3; b0 = 1; b1 = 2; }
                    for (int s = 0; s < k; s++)
                    {
                        float f0 = (float)s / k, f1 = (float)(s + 1) / k;
                        var pp = new[] { Vector3.Lerp(p[a0], p[a1], f0), Vector3.Lerp(p[a0], p[a1], f1), Vector3.Lerp(p[b0], p[b1], f1), Vector3.Lerp(p[b0], p[b1], f0) };
                        var tt = new[] { Vector2.Lerp(t[a0], t[a1], f0), Vector2.Lerp(t[a0], t[a1], f1), Vector2.Lerp(t[b0], t[b1], f1), Vector2.Lerp(t[b0], t[b1], f0) };
                        float keep = warpMaxLength;
                        warpMaxLength = 0f;          // strips are short enough now
                        Poly(sub, normal, pp, tt);
                        warpMaxLength = keep;
                    }
                    return;
                }
            }
            if (warp != null)
            {
                Vector3 c = Vector3.zero;
                foreach (var q in p) c += q;
                c /= p.Length;
                normal = warpNormal(c, normal);
                var w = new Vector3[p.Length];
                for (int i = 0; i < p.Length; i++) w[i] = warp(p[i]);
                p = w;
            }
            // polygon normal (Newell's method: robust for slightly bent or partly collapsed quads)
            Vector3 pn = Vector3.zero;
            for (int i = 0; i < p.Length; i++)
            {
                Vector3 a = p[i], b = p[(i + 1) % p.Length];
                pn += new Vector3((a.y - b.y) * (a.z + b.z), (a.z - b.z) * (a.x + b.x), (a.x - b.x) * (a.y + b.y));
            }
            if (pn.sqrMagnitude < 1e-14f) return; // collapsed to nothing
            bool flip = Vector3.Dot(pn, normal) < 0f; // pn points like Cross(b-a, c-a)
            int start = v.Count;
            for (int i = 0; i < p.Length; i++) { v.Add(p[i]); n.Add(normal); uv.Add(t[i]); }
            for (int i = 1; i < p.Length - 1; i++)
            {
                if (flip) tris[sub].AddRange(new[] { start, start + i + 1, start + i });
                else tris[sub].AddRange(new[] { start, start + i, start + i + 1 });
            }
        }

        static readonly Vector3[] Normals = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
        static int Axis(int face) => face / 2;               // 0=x 1=y 2=z
        static int Sign(int face) => face % 2 == 0 ? 1 : -1;
        // texture axes per face axis: u, v
        static readonly int[][] UvAxes = { new[] { 2, 1 }, new[] { 0, 2 }, new[] { 0, 1 } };
        // which face's texture a bevel strip / corner borrows: top first, then front/back, then sides
        static readonly int[] Priority = { F.Up, F.Back, F.Forward, F.Right, F.Left, F.Down };

        // Box with bevelled edges. faces[i] == null -> that face is not drawn (strips touching it still are,
        // unless skipHidden, which drops bevels entirely and only draws the listed faces).
        public void BevelBox(Vector3 min, Vector3 max, float bevel, FacePatch[] faces, IStoneSource owner, bool skipHidden = false, Rect?[] fixedWindows = null)
        {
            Vector3 size = max - min;
            float b = Mathf.Clamp(bevel, 0f, 0.45f * Mathf.Min(size.x, Mathf.Min(size.y, size.z)));
            if (skipHidden) b = 0f;
            Vector3 imin = min + Vector3.one * b, imax = max - Vector3.one * b;

            // texture window + submesh per face
            var win = new Rect[6]; var sub = new int[6]; var has = new bool[6];
            for (int f = 0; f < 6; f++)
            {
                if (faces[f] == null) continue;
                int[] ax = AxesFor(f);
                win[f] = fixedWindows != null && fixedWindows[f].HasValue ? fixedWindows[f].Value : owner.Window(faces[f].p, size[ax[0]], size[ax[1]]);
                sub[f] = faces[f].p.submesh;
                has[f] = true;
            }
            int texFace(int fa, int fb = -1, int fc = -1)
            {
                foreach (int f in Priority) if ((f == fa || f == fb || f == fc) && has[f]) return f;
                return -1;
            }
            Vector2 UV(int f, Vector3 p)
            {
                if (f < 0) return Vector2.zero;
                int[] ax = AxesFor(f);
                float u = (p[ax[0]] - min[ax[0]]) / Mathf.Max(size[ax[0]], 1e-4f);
                float w = (p[ax[1]] - min[ax[1]]) / Mathf.Max(size[ax[1]], 1e-4f);
                return new Vector2(win[f].x + u * win[f].width, win[f].y + w * win[f].height);
            }
            Vector3 Pt(int ax0, float v0, int ax1, float v1, int ax2, float v2)
            {
                var p = new Vector3(); p[ax0] = v0; p[ax1] = v1; p[ax2] = v2; return p;
            }
            void Emit(int texF, Vector3 normal, Vector3[] pts)
            {
                if (texF < 0) return;
                var t = new Vector2[pts.Length];
                for (int i = 0; i < pts.Length; i++) t[i] = UV(texF, pts[i]);
                Poly(sub[texF], normal.normalized, pts, t);
            }

            // main faces
            for (int f = 0; f < 6; f++)
            {
                if (!has[f]) continue;
                int a = Axis(f), a1 = (a + 1) % 3, a2 = (a + 2) % 3;
                float plane = Sign(f) > 0 ? max[a] : min[a];
                Emit(f, Normals[f], new[]
                {
                    Pt(a, plane, a1, imin[a1], a2, imin[a2]), Pt(a, plane, a1, imax[a1], a2, imin[a2]),
                    Pt(a, plane, a1, imax[a1], a2, imax[a2]), Pt(a, plane, a1, imin[a1], a2, imax[a2]),
                });
            }
            if (b <= 0f) return;

            // edge strips: between face (axis i, sign si) and face (axis j, sign sj), running along axis k
            for (int i = 0; i < 3; i++)
                for (int j = i + 1; j < 3; j++)
                {
                    int k = 3 - i - j;
                    for (int si = -1; si <= 1; si += 2)
                        for (int sj = -1; sj <= 1; sj += 2)
                        {
                            int fi = i * 2 + (si > 0 ? 0 : 1), fj = j * 2 + (sj > 0 ? 0 : 1);
                            if (!has[fi] && !has[fj]) continue;
                            float oi = si > 0 ? max[i] : min[i], ii = si > 0 ? imax[i] : imin[i];
                            float oj = sj > 0 ? max[j] : min[j], ij = sj > 0 ? imax[j] : imin[j];
                            Emit(texFace(fi, fj), Normals[fi] + Normals[fj], new[]
                            {
                                Pt(i, oi, j, ij, k, imin[k]), Pt(i, oi, j, ij, k, imax[k]),
                                Pt(i, ii, j, oj, k, imax[k]), Pt(i, ii, j, oj, k, imin[k]),
                            });
                        }
                }

            // corner triangles
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sy = -1; sy <= 1; sy += 2)
                    for (int sz = -1; sz <= 1; sz += 2)
                    {
                        int fx = sx > 0 ? F.Right : F.Left, fy = sy > 0 ? F.Up : F.Down, fz = sz > 0 ? F.Forward : F.Back;
                        if (!has[fx] && !has[fy] && !has[fz]) continue;
                        float ox = sx > 0 ? max.x : min.x, ix = sx > 0 ? imax.x : imin.x;
                        float oy = sy > 0 ? max.y : min.y, iy = sy > 0 ? imax.y : imin.y;
                        float oz = sz > 0 ? max.z : min.z, iz = sz > 0 ? imax.z : imin.z;
                        Emit(texFace(fx, fy, fz), new Vector3(sx, sy, sz), new[]
                        {
                            new Vector3(ox, iy, iz), new Vector3(ix, oy, iz), new Vector3(ix, iy, oz),
                        });
                    }
        }

        public void WriteTo(Mesh mesh)
        {
            mesh.Clear();
            mesh.indexFormat = v.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv);
            mesh.subMeshCount = tris.Length;
            for (int s = 0; s < tris.Length; s++) mesh.SetTriangles(tris[s], s);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
        }
    }
}

/// <summary>Anything that hands out texture windows for <see cref="TempleStairs.MeshBuilder.BevelBox"/> stones.</summary>
internal interface IStoneSource
{
    Rect Window(TempleStairs.Patches set, float metresU, float metresV);
}

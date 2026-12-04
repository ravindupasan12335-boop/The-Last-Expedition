using UnityEngine;
using F = TempleStairs.F;
using Patches = TempleStairs.Patches;
using FacePatch = TempleStairs.FacePatch;
using MeshBuilder = TempleStairs.MeshBuilder;

/// <summary>
/// Adjustable circular (spiral) stone staircase for the temple. Change the values in the Inspector and it rebuilds.
/// Wedge-shaped steps wind around a fluted stone column, each step a separate bevelled stone (cracked floor stone
/// on top, carved rune band on the front), with an optional stepped outer wall of cut blocks. Uses the same temple
/// textures as <see cref="TempleStairs"/>; change "Seed" to reshuffle the stones.
/// The pivot is the centre of the column on the ground. The first step starts on the object's red (X) arrow side
/// and the stairs climb towards the blue (Z) arrow, turning around the column.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class TempleSpiralStairs : MonoBehaviour, IStoneSource
{
    [Header("Size")]
    [Tooltip("Number of steps.")]
    [Range(2, 200)] public int stepCount = 24;
    [Tooltip("Total height from the ground to the top step (metres).")]
    [Min(0.1f)] public float totalHeight = 4.5f;
    [Tooltip("Steps in one full turn. Fewer = steeper turn, more = wider, gentler turn.")]
    [Range(6, 40)] public int stepsPerTurn = 16;
    [Tooltip("Length of each step from the column to the outside (metres).")]
    [Min(0.3f)] public float stepWidth = 1.6f;
    [Tooltip("Thickness of each step stone (metres). Thicker steps rest on the one below.")]
    [Min(0.05f)] public float stepThickness = 0.35f;
    [Tooltip("Flat landing at the top, measured as an angle around the column (degrees). 0 = none.")]
    [Range(0f, 270f)] public float topLanding = 45f;
    [Tooltip("Turn clockwise (seen from above) instead of anticlockwise.")]
    public bool clockwise = false;

    [Header("Central column")]
    [Min(0.15f)] public float columnRadius = 0.45f;
    [Tooltip("How far the column rises above the top step (metres).")]
    [Min(0f)] public float columnAboveTop = 1f;
    [Tooltip("Height of one stone drum of the column (metres).")]
    [Min(0.15f)] public float drumHeight = 0.5f;
    [Tooltip("Number of carved grooves around the column.")]
    [Range(8, 32)] public int flutes = 12;

    [Header("Outer wall")]
    public bool outerWall = true;
    [Min(0.1f)] public float wallThickness = 0.3f;
    [Tooltip("How far the outer wall rises above the steps (metres).")]
    [Min(0f)] public float wallHeight = 0.8f;

    [Header("Stones")]
    [Tooltip("Rounded edge size of every stone (metres).")]
    [Range(0f, 0.08f)] public float bevel = 0.025f;
    [Tooltip("Carved rune band on the front of each step.")]
    public bool carvedRisers = true;
    [Tooltip("How uneven the stones are (small random height changes).")]
    [Range(0f, 1f)] public float wear = 0.5f;
    [Tooltip("Change to reshuffle which stone texture each piece gets.")]
    public int seed = 1;

    [Header("Materials (temple materials are used when empty)")]
    [Tooltip("Top of the steps. Default: Ruins_Floor_Tile material.")]
    public Material treadMaterial;
    [Tooltip("Step fronts, column and wall. Default: Ruins_Block_01 material.")]
    public Material stoneMaterial;

    [Header("Collision")]
    [Tooltip("SmoothRamp: a smooth spiral slope the player walks up (best for the Rigidbody player).\nExactSteps: collider matches every stone.")]
    public TempleStairs.ColliderMode colliderMode = TempleStairs.ColliderMode.SmoothRamp;

    public float StepHeight => totalHeight / stepCount;
    public float DegreesPerStep => 360f / stepsPerTurn;
    /// <summary>Free height between a step and the step one turn above it.</summary>
    public float Headroom => stepsPerTurn * StepHeight - Thickness;

    float Thickness => Mathf.Max(stepThickness, StepHeight + 0.02f); // always rest on the step below
    float InnerR => columnRadius * 0.85f;                             // steps go a little into the column
    float OuterR => columnRadius + stepWidth;
    float MidR => columnRadius + stepWidth * 0.5f;
    float StepArc => DegreesPerStep * Mathf.Deg2Rad * MidR;            // length of one step, measured at mid width
    float LandingArc => topLanding * Mathf.Deg2Rad * MidR;
    float ColumnTop => totalHeight + columnAboveTop;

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
    System.Random rng = new System.Random(1);

    void OnEnable() => Rebuild();
    void OnDisable() { DestroyMesh(ref visualMesh); DestroyMesh(ref collisionMesh); }
    void OnValidate() => dirty = true;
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
    }

    Rect IStoneSource.Window(Patches set, float metresU, float metresV) => TempleStairs.PickWindow(rng, set, metresU, metresV);
    Rect Window(Patches set, float metresU, float metresV) => TempleStairs.PickWindow(rng, set, metresU, metresV);
    float Rand(float a, float b) => a + (float)rng.NextDouble() * (b - a);

    // ------------------------------------------------------------------ bending
    // Stones are laid out straight (x = distance from the centre, y = height, z = distance around the column,
    // measured at radius 'refRadius') and then bent around the column.
    void Bend(MeshBuilder mb, float refRadius)
    {
        float dir = clockwise ? -1f : 1f;
        mb.warp = p =>
        {
            float a = p.z / refRadius;
            return new Vector3(p.x * Mathf.Cos(a), p.y, dir * p.x * Mathf.Sin(a));
        };
        mb.warpNormal = (c, n) =>
        {
            float a = c.z / refRadius;
            var radial = new Vector3(Mathf.Cos(a), 0f, dir * Mathf.Sin(a));
            var around = new Vector3(-Mathf.Sin(a), 0f, dir * Mathf.Cos(a));
            float stretch = refRadius / Mathf.Max(Mathf.Abs(c.x), 0.01f);
            return (n.x * radial + n.y * Vector3.up + n.z * stretch * around).normalized;
        };
    }

    // One step (and the landing) split into pieces no longer than one step, so curves stay round.
    struct Piece { public int step; public float za, zb, y0, y1; public bool firstOfStep, lastOfStep; }

    System.Collections.Generic.List<Piece> Pieces()
    {
        var list = new System.Collections.Generic.List<Piece>();
        float h = StepHeight, T = Thickness, arc = StepArc;
        for (int i = 0; i < stepCount; i++)
        {
            bool top = i == stepCount - 1;
            float z0 = i * arc, z1 = (i + 1) * arc + (top ? LandingArc : 0f);
            int n = top ? Mathf.Max(1, Mathf.CeilToInt((z1 - z0) / arc - 0.01f)) : 1;
            float y1 = (i + 1) * h, y0 = Mathf.Max(0f, y1 - T);
            for (int p = 0; p < n; p++)
                list.Add(new Piece
                {
                    step = i, y0 = y0, y1 = y1,
                    za = Mathf.Lerp(z0, z1, (float)p / n), zb = Mathf.Lerp(z0, z1, (float)(p + 1) / n),
                    firstOfStep = p == 0, lastOfStep = p == n - 1,
                });
        }
        return list;
    }

    // ------------------------------------------------------------------ visual
    void BuildVisual()
    {
        rng = new System.Random(seed);
        var mb = new MeshBuilder(2);
        float h = StepHeight, r0 = InnerR, r1 = OuterR;
        float bv = Mathf.Min(bevel, h * 0.3f, StepArc * 0.3f);

        Bend(mb, MidR);
        foreach (Piece p in Pieces())
        {
            // step stone
            float sink = wear * Rand(0f, 0.012f);
            var faces = new FacePatch[6];
            var win = new Rect?[6];
            faces[F.Up] = TempleStairs.TreadTop;
            faces[F.Down] = p.y0 > 0.001f ? TempleStairs.BlockFace : null;
            faces[F.Right] = outerWall ? null : TempleStairs.BlockFace;     // outer end (hidden by the wall)
            faces[F.Left] = null;                                            // inner end is inside the column
            faces[F.Forward] = TempleStairs.BlockFace;
            bool riser = p.firstOfStep && carvedRisers;
            faces[F.Back] = riser ? TempleStairs.RuneBand : TempleStairs.BlockFace;
            if (riser) win[F.Back] = RiserWindow(r1 - r0, p.y1 - sink - p.y0, h);
            mb.BevelBox(new Vector3(r0, p.y0, p.za), new Vector3(r1, p.y1 - sink, p.zb), bv, faces, this, false, win);

            // outer wall block beside it, rising 'wallHeight' above the step
            if (outerWall)
            {
                var wf = new FacePatch[6];
                wf[F.Left] = wf[F.Right] = wf[F.Up] = wf[F.Forward] = wf[F.Back] = TempleStairs.BlockFace;
                wf[F.Down] = p.y0 > 0.001f ? TempleStairs.BlockFace : null;
                float top = p.y1 + wallHeight;
                mb.BevelBox(new Vector3(r1, p.y0, p.za), new Vector3(r1 + wallThickness, top, p.zb),
                    Mathf.Min(bevel * 1.2f, (top - p.y0) * 0.3f), wf, this);
            }
        }

        AddColumn(mb);

        if (visualMesh == null) visualMesh = NewMesh("Temple Spiral Stairs");
        mb.warp = null; mb.warpNormal = null;
        mb.WriteTo(visualMesh);
        GetComponent<MeshFilter>().sharedMesh = visualMesh;
        GetComponent<MeshRenderer>().sharedMaterials = new[] { treadMaterial, stoneMaterial };
    }

    // Rune band on the visible top 'visible' metres of a riser that is 'faceHeight' tall.
    Rect RiserWindow(float faceWidth, float faceHeight, float visible)
    {
        Rect w = Window(TempleStairs.RuneBand, faceWidth, visible);
        float stretch = Mathf.Max(1f, faceHeight / Mathf.Max(visible, 0.01f));
        return new Rect(w.x, w.y + w.height * (1f - stretch), w.width, w.height * stretch);
    }

    // Fluted column of stacked stone drums with a wider cap stone on top.
    void AddColumn(MeshBuilder mb)
    {
        float rc = columnRadius, top = ColumnTop;
        Bend(mb, rc);
        int drums = Mathf.Max(1, Mathf.RoundToInt(top / drumHeight));
        float dh = top / drums, circ = 2f * Mathf.PI * rc, fl = circ / flutes;
        float cb = Mathf.Min(bevel, dh * 0.3f, fl * 0.2f);
        for (int j = 0; j < drums; j++)
        {
            Rect w = Window(TempleStairs.BlockFace, circ, dh);  // one texture window wrapped around the whole drum
            float turn = (j % 2) * 0.5f * fl;                    // drums don't line up perfectly
            for (int k = 0; k < flutes; k++)
            {
                var faces = new FacePatch[6];
                faces[F.Right] = TempleStairs.BlockFace;
                var win = new Rect?[6];
                win[F.Right] = new Rect(w.x + w.width * k / flutes, w.y, w.width / flutes, w.height);
                mb.BevelBox(new Vector3(0f, j * dh, turn + k * fl), new Vector3(rc, (j + 1) * dh, turn + (k + 1) * fl), cb, faces, this, false, win);
            }
        }

        // cap stone
        float capR = rc + 0.1f, capH = Mathf.Min(0.25f, dh);
        Bend(mb, capR);
        float capFl = 2f * Mathf.PI * capR / flutes;
        for (int k = 0; k < flutes; k++)
        {
            var faces = new FacePatch[6];
            faces[F.Right] = faces[F.Up] = faces[F.Down] = TempleStairs.BlockFace;
            mb.BevelBox(new Vector3(0f, top, k * capFl), new Vector3(capR, top + capH, (k + 1) * capFl), 0f, faces, this);
        }
    }

    // ------------------------------------------------------------------ collider
    void BuildCollider()
    {
        var mc = GetComponent<MeshCollider>();
        if (colliderMode == TempleStairs.ColliderMode.None)
        {
            if (mc != null) mc.enabled = false;
            return;
        }
        if (mc == null) mc = gameObject.AddComponent<MeshCollider>();
        mc.enabled = true;
        mc.convex = false;

        if (colliderMode == TempleStairs.ColliderMode.ExactSteps)
        {
            mc.sharedMesh = null;
            mc.sharedMesh = visualMesh;
            return;
        }

        // Smooth spiral slope through the front edge of every step (starting on the ground one step before
        // the first one), then flat over the top step / landing. The slope is a solid slab as thick as the steps,
        // so you can't walk through it from below either.
        var b = new MeshBuilder(1);
        float H = totalHeight, T = Thickness, arc = StepArc;
        float r0 = InnerR, r1 = OuterR;
        float zS = -arc, zT = (stepCount - 1) * arc, zE = stepCount * arc + LandingArc;
        Bend(b, MidR);

        int rampSegs = stepCount * 2;
        for (int s = 0; s < rampSegs; s++)
        {
            float za = Mathf.Lerp(zS, zT, (float)s / rampSegs), zb = Mathf.Lerp(zS, zT, (float)(s + 1) / rampSegs);
            Slab(b, r0, r1, za, zb, H * (za - zS) / (zT - zS), H * (zb - zS) / (zT - zS), T);
        }
        int flatSegs = Mathf.Max(1, Mathf.CeilToInt((zE - zT) / arc - 0.01f));
        for (int s = 0; s < flatSegs; s++)
            Slab(b, r0, r1, Mathf.Lerp(zT, zE, (float)s / flatSegs), Mathf.Lerp(zT, zE, (float)(s + 1) / flatSegs), H, H, T);
        // end of the landing
        b.Quad(new Vector3(r0, H - T, zE), new Vector3(r0, H, zE), new Vector3(r1, H, zE), new Vector3(r1, H - T, zE));

        if (outerWall)
        {
            var all = new FacePatch[6];
            for (int f = 0; f < 6; f++) all[f] = TempleStairs.BlockFace;
            foreach (Piece p in Pieces())
                b.BevelBox(new Vector3(r1, p.y0, p.za), new Vector3(r1 + wallThickness, p.y1 + wallHeight, p.zb), 0f, all, this);
        }

        // column (plain prism)
        Bend(b, columnRadius);
        float fl = 2f * Mathf.PI * columnRadius / flutes;
        var side = new FacePatch[6];
        side[F.Right] = side[F.Up] = TempleStairs.BlockFace;
        for (int k = 0; k < flutes; k++)
            b.BevelBox(new Vector3(0f, 0f, k * fl), new Vector3(columnRadius, ColumnTop, (k + 1) * fl), 0f, side, this);

        b.warp = null; b.warpNormal = null;
        if (collisionMesh == null) collisionMesh = NewMesh("Temple Spiral Stairs Collider");
        b.WriteTo(collisionMesh);
        mc.sharedMesh = null;
        mc.sharedMesh = collisionMesh;
    }

    // A piece of sloped slab: top from y0 (at za) to y1 (at zb), 'thick' deep, between radius r0 and r1.
    static void Slab(MeshBuilder b, float r0, float r1, float za, float zb, float y0, float y1, float thick)
    {
        float b0 = Mathf.Max(0f, y0 - thick), b1 = Mathf.Max(0f, y1 - thick);
        b.Quad(new Vector3(r0, y0, za), new Vector3(r0, y1, zb), new Vector3(r1, y1, zb), new Vector3(r1, y0, za)); // top
        b.Quad(new Vector3(r0, b0, za), new Vector3(r1, b0, za), new Vector3(r1, b1, zb), new Vector3(r0, b1, zb)); // bottom
        b.Quad(new Vector3(r1, b0, za), new Vector3(r1, y0, za), new Vector3(r1, y1, zb), new Vector3(r1, b1, zb)); // outside
        b.Quad(new Vector3(r0, b0, za), new Vector3(r0, b1, zb), new Vector3(r0, y1, zb), new Vector3(r0, y0, za)); // inside
    }

    // ------------------------------------------------------------------ helpers
    static Mesh NewMesh(string name) => new Mesh { name = name, hideFlags = HideFlags.DontSave };

    static void DestroyMesh(ref Mesh m)
    {
        if (m == null) return;
        if (Application.isPlaying) Destroy(m); else DestroyImmediate(m);
        m = null;
    }

    void OnDrawGizmosSelected()
    {
        // shows the headroom under the next turn so you can check the player fits
        Gizmos.color = Headroom < 2f ? Color.red : new Color(0.3f, 1f, 0.4f);
        Gizmos.matrix = transform.localToWorldMatrix;
        Vector3 p = new Vector3(MidR, StepHeight, 0f);
        Gizmos.DrawLine(p, p + Vector3.up * Headroom);
    }
}

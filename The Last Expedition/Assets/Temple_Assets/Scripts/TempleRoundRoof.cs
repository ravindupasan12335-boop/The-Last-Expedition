using System.Collections.Generic;
using UnityEngine;
using F = TempleStairs.F;
using Patches = TempleStairs.Patches;
using FacePatch = TempleStairs.FacePatch;
using MeshBuilder = TempleStairs.MeshBuilder;

/// <summary>
/// Round stone roof to match a <see cref="TempleRoundFloor"/>: same radius, sits on top of the circular wall.
/// Underneath (what you see from inside) is a coffered ceiling: rings of recessed panels with carved relief
/// (Ruins_CarvedWall_01), framed by stone beams with carved rune borders (Ruins_CarvedWall_03).
/// On top: cut stone (Ruins_Block_01) rising in rings towards an open oculus in the centre that lets light in.
/// The pivot is the centre at the bottom of the beams: put it on top of the wall.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class TempleRoundRoof : MonoBehaviour, IStoneSource
{
    [Header("Size")]
    [Tooltip("Radius of the roof (metres). Same as the floor.")]
    [Min(2f)] public float radius = 12f;
    [Tooltip("Thickness of the roof slab above the beams (metres).")]
    [Min(0.1f)] public float thickness = 0.45f;
    [Tooltip("Open hole in the middle that lets light in (radius, metres). 0 = closed.")]
    [Min(0f)] public float oculusRadius = 1.5f;
    [Tooltip("Number of rings that rise towards the centre on top.")]
    [Range(0, 5)] public int topSteps = 3;
    [Tooltip("Height of each of those rings (metres).")]
    [Min(0.05f)] public float topStepHeight = 0.25f;

    [Header("Ceiling (seen from inside)")]
    [Tooltip("Size of one carved ceiling panel (metres).")]
    [Min(0.8f)] public float panelSize = 2.6f;
    [Tooltip("Number of beams running out from the centre (doubles further out to keep panels square).")]
    [Range(4, 32)] public int beams = 12;
    [Tooltip("Width of the beams (metres).")]
    [Min(0.1f)] public float beamWidth = 0.38f;
    [Tooltip("How far the beams hang below the panels (metres).")]
    [Min(0.05f)] public float beamDepth = 0.35f;

    [Header("Stones")]
    [Range(0f, 0.08f)] public float bevel = 0.025f;
    [Tooltip("Change to reshuffle textures.")]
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
    const string StoneGuid = "5125f07b37c4b6847beef4c265302373"; // Ruins_Block_01 texture_diffuse.mat
    const string PanelGuid = "c568251a5124486bbab425e723fd88c9"; // Ruins_CarvedWall_01
    const string RuneGuid = "c1a0d0a452e74b63a8d28c404274eb41";  // Ruins_CarvedWall_03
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

    float Inner => oculusRadius > 0.2f ? Mathf.Min(oculusRadius, radius * 0.5f) : 0f;

    [ContextMenu("Rebuild")]
    public void Rebuild()
    {
        dirty = false;
#if UNITY_EDITOR
        FillDefaultMaterials();
#endif
        rng = new System.Random(seed);
        var mb = new MeshBuilder(3);

        float r0 = Inner, R = radius;
        float yP = beamDepth, yT = beamDepth + thickness; // panel underside, top of slab
        float hw = beamWidth * 0.5f;

        // ring boundaries (where ring beams go)
        int rings = Mathf.Max(1, Mathf.RoundToInt((R - r0) / panelSize));
        var bounds = new List<float>();
        for (int i = 0; i <= rings; i++) bounds.Add(Mathf.Lerp(r0, R, (float)i / rings));
        // radial extent of each ring beam: the first and last sit fully inside the roof
        (float lo, float hi) RingBeam(int i) =>
            i == 0 ? (bounds[0], bounds[0] + beamWidth) : i == rings ? (R - beamWidth, R) : (bounds[i] - hw, bounds[i] + hw);

        // -------- ceiling panels + slab, ring by ring
        for (int i = 0; i < rings; i++)
        {
            float a = bounds[i], b = bounds[i + 1], mid = (a + b) * 0.5f;
            Bend(mb, mid);
            float C = 2f * Mathf.PI * mid;
            // beam count doubles outwards so panels stay roughly square
            int n = beams;
            while (C / n > panelSize * 1.5f) n *= 2;
            float cell = C / n;

            for (int k = 0; k < n; k++)
            {
                float za = k * cell, zb = (k + 1) * cell;
                // slab block over this panel
                var faces = new FacePatch[6];
                faces[F.Down] = Panel;
                faces[F.Up] = Stone;
                faces[F.Forward] = faces[F.Back] = Stone;
                faces[F.Left] = i == 0 ? (FacePatch)Stone : null;            // oculus edge
                faces[F.Right] = i == rings - 1 ? (FacePatch)Stone : null;   // outer rim
                mb.BevelBox(new Vector3(a, yP, za), new Vector3(b, yT, zb), 0f, faces, this);

                // radial beam on this panel's start edge, between the ring beams
                float lo = RingBeam(i).hi, hi = RingBeam(i + 1).lo;
                if (hi - lo > 0.05f)
                {
                    float w = beamWidth;
                    var bf = new FacePatch[6];
                    bf[F.Down] = Stone;
                    bf[F.Forward] = bf[F.Back] = Runes;
                    bf[F.Left] = bf[F.Right] = Stone;
                    mb.BevelBox(new Vector3(lo, 0f, za - w * 0.5f), new Vector3(hi, yP, za + w * 0.5f), bevel, bf, this);
                }
            }
        }

        // -------- ring beams (with the rune frieze on the outside rim)
        for (int i = 0; i <= rings; i++)
        {
            var (lo, hi) = RingBeam(i);
            float mid = (lo + hi) * 0.5f;
            if (mid < 0.05f) continue;
            Bend(mb, mid);
            float C = 2f * Mathf.PI * mid;
            int pieces = Mathf.Max(6, Mathf.RoundToInt(C / 1.6f));
            for (int k = 0; k < pieces; k++)
            {
                var f = new FacePatch[6];
                f[F.Down] = Stone;
                f[F.Forward] = f[F.Back] = Stone;
                f[F.Left] = Runes;
                f[F.Right] = Runes;
                mb.BevelBox(new Vector3(lo, 0f, k * C / pieces), new Vector3(hi, yP, (k + 1) * C / pieces), bevel, f, this);
            }
        }

        // -------- rings rising towards the oculus on top
        float stepIn = (R - r0) / (topSteps + 2f);
        for (int s = 0; s < topSteps; s++)
        {
            float a = r0, b = R - stepIn * (s + 1);
            float y0 = yT + s * topStepHeight, y1 = y0 + topStepHeight;
            float mid = (a + b) * 0.5f;
            Bend(mb, mid);
            float C = 2f * Mathf.PI * mid;
            int pieces = Mathf.Max(6, Mathf.RoundToInt(C / 1.8f));
            float start = Rand(0f, C / pieces);
            for (int k = 0; k < pieces; k++)
            {
                var f = new FacePatch[6];
                f[F.Up] = f[F.Right] = f[F.Forward] = f[F.Back] = Stone;
                f[F.Left] = r0 > 0f ? (FacePatch)Stone : null;
                mb.BevelBox(new Vector3(a, y0, start + k * C / pieces), new Vector3(b, y1, start + (k + 1) * C / pieces),
                    Mathf.Min(bevel * 1.5f, topStepHeight * 0.3f), f, this);
            }
        }

        mb.warp = null;
        if (visualMesh == null) visualMesh = NewMesh("Temple Round Roof");
        mb.WriteTo(visualMesh);
        GetComponent<MeshFilter>().sharedMesh = visualMesh;
        GetComponent<MeshRenderer>().sharedMaterials = new[] { stoneMaterial, panelMaterial, runeMaterial };

        BuildCollider(r0, R, yT + topSteps * topStepHeight);
    }

    // Lay stones out straight (x = distance from the centre, z = distance around at 'refRadius') and bend them.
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

    // Collider: a flat ring (or disc) from the beam bottoms to the top.
    void BuildCollider(float r0, float R, float top)
    {
        var mc = GetComponent<MeshCollider>();
        if (!addCollider) { if (mc != null) mc.enabled = false; return; }
        var b = new MeshBuilder(1);
        const int N = 96;
        for (int i = 0; i < N; i++)
        {
            float t0 = i * Mathf.PI * 2f / N, t1 = (i + 1) * Mathf.PI * 2f / N;
            Vector3 d0 = new Vector3(Mathf.Cos(t0), 0f, Mathf.Sin(t0)), d1 = new Vector3(Mathf.Cos(t1), 0f, Mathf.Sin(t1));
            Vector3 up = Vector3.up * top;
            b.Quad(d0 * r0 + up, d1 * r0 + up, d1 * R + up, d0 * R + up);              // top
            b.Quad(d0 * r0, d0 * R, d1 * R, d1 * r0);                                    // bottom
            b.Quad(d0 * R, d0 * R + up, d1 * R + up, d1 * R);                            // outside
            if (r0 > 0f) b.Quad(d0 * r0, d1 * r0, d1 * r0 + up, d0 * r0 + up);           // oculus
        }
        if (collisionMesh == null) collisionMesh = NewMesh("Temple Round Roof Collider");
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

using UnityEngine;
using F = TempleStairs.F;
using Patches = TempleStairs.Patches;
using FacePatch = TempleStairs.FacePatch;
using MeshBuilder = TempleStairs.MeshBuilder;

/// <summary>
/// Curved stone door that fills one opening of a <see cref="TempleCircularWall"/> exactly.
/// Put it on a child of the wall and pick the opening: its shape is read from the wall, so it follows the ring's
/// curve and fits the opening's width and height (and moves with it when you move or resize the opening).
/// Open() slides it straight up at a constant speed until the doorway is clear; Close() lowers it again.
/// Usually opened by a <see cref="TempleLever"/>.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class TempleRingDoor : MonoBehaviour, IStoneSource
{
    [Header("Which opening")]
    [Tooltip("Index in the wall's Openings list (0 = first).")]
    [Min(0)] public int openingIndex;

    [Header("Movement")]
    [Tooltip("How fast the door moves up and down (metres per second). Always the same speed.")]
    [Min(0.01f)] public float speed = 0.5f;
    [Tooltip("How high the door rises (metres). 0 = exactly the opening's height, so the doorway is fully clear.")]
    [Min(0f)] public float openHeight = 0f;
    [Tooltip("Start the game with the door open.")]
    public bool startOpen = false;

    [Header("Look")]
    [Tooltip("Thickness of the door (metres).")]
    [Min(0.05f)] public float thickness = 0.3f;
    [Tooltip("Width of the stone frame around the carved panel (metres).")]
    [Min(0.05f)] public float frameWidth = 0.2f;
    [Tooltip("Gap between the door and the sides of the opening (metres).")]
    [Range(0f, 0.05f)] public float gap = 0.01f;
    [Range(0f, 0.05f)] public float bevel = 0.025f;
    public int seed = 1;

    [Header("Materials (temple materials are used when empty)")]
    [Tooltip("Frame. Default: Ruins_Block_01.")]
    public Material stoneMaterial;
    [Tooltip("Carved panel. Default: Ruins_CarvedWall_02 (the round seal).")]
    public Material panelMaterial;
    [Tooltip("Rune border on the top and bottom of the frame. Default: Ruins_CarvedWall_03.")]
    public Material runeMaterial;

    [Header("Custom model (optional)")]
    [Tooltip("Drag a model (FBX or prefab) here to use it as the door instead of the built stone door. " +
             "It is stood upright in the opening, stretched to fit and bent along the wall. The collider stays the opening's shape.")]
    public GameObject customModel;
    [Tooltip("How much bigger than the opening the model is made (0.25 = 25%), so round edges tuck into the wall and floor and no corners show.")]
    [Range(0f, 0.6f)] public float modelOverscan = 0.25f;
    [Tooltip("Turn the model round, so its other face looks out of the ring.")]
    public bool flipModel = false;

    [Header("Sound (optional)")]
    [Tooltip("Plays (looping) while the door moves.")]
    public AudioClip moveSound;
    [Tooltip("Plays once when the door stops.")]
    public AudioClip stopSound;
    [Tooltip("On: Move Sound loops while the door moves. Off: it plays once (a clip as long as the move).")]
    public bool loopMoveSound = true;

    static readonly Patches Stone = new Patches(0, 10f, TempleStairs.BlockFace.rects);
    static readonly Patches Seal = new Patches(1, 1f, new Rect(0f, 0f, 1f, 1f));
    static readonly Patches Runes = new Patches(2, 10f, new Rect(0.02f, 0.955f, 0.96f, 0.04f));
    // Round seal of Ruins_CarvedWall_02: centre, and how much UV one metre of seal takes across / up
    // (the texture is stretched 2:1, the seal is only round when shown that way).
    static readonly Vector2 SealCentre = new Vector2(0.500f, 0.505f);
    static readonly Vector2 SealUVPerDiameter = new Vector2(0.31f, 0.60f);

#if UNITY_EDITOR
    const string StoneGuid = "5125f07b37c4b6847beef4c265302373"; // Ruins_Block_01 texture_diffuse.mat
    const string PanelGuid = "979a42626715435f947bc8b27402c83b"; // Ruins_CarvedWall_02
    const string RuneGuid = "c1a0d0a452e74b63a8d28c404274eb41";  // Ruins_CarvedWall_03
    void FillDefaultMaterials()
    {
        if (stoneMaterial == null) stoneMaterial = LoadMat(StoneGuid);
        if (panelMaterial == null) panelMaterial = LoadMat(PanelGuid);
        if (runeMaterial == null) runeMaterial = LoadMat(RuneGuid);
    }
    static Material LoadMat(string guid) =>
        UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(UnityEditor.AssetDatabase.GUIDToAssetPath(guid));
#endif

    public TempleCircularWall Wall => transform.parent != null ? transform.parent.GetComponent<TempleCircularWall>() : null;
    public TempleCircularWall.Opening Opening
    {
        get
        {
            var w = Wall;
            return w != null && openingIndex < w.openings.Count ? w.openings[openingIndex] : null;
        }
    }

    /// <summary>True when the door is open or opening.</summary>
    public bool IsOpen => targetOpen;
    public bool IsMoving => Application.isPlaying && !Mathf.Approximately(lift, targetOpen ? Rise : 0f);

    Mesh visualMesh, collisionMesh;
    bool dirty, targetOpen;
    float lift, rise;
    Rigidbody body;
    AudioSource audioSource;
    System.Random rng = new System.Random(1);

    public float Rise => openHeight > 0f ? openHeight : rise;

    Rect IStoneSource.Window(Patches set, float u, float v) => TempleStairs.PickWindow(rng, set, u, v);

    void OnEnable()
    {
        Rebuild();
        targetOpen = startOpen;
        lift = startOpen ? Rise : 0f;
        ApplyLift(true);
    }
    void OnDisable() { DestroyMesh(ref visualMesh); DestroyMesh(ref collisionMesh); }
    void OnValidate() => dirty = true;

    void Update()
    {
        if (dirty) Rebuild();
        if (!Application.isPlaying)
        {
            lift = startOpen ? Rise : 0f; // in the editor show it closed (or open if it starts open)
            ApplyLift(true);
        }
    }

    void FixedUpdate()
    {
        if (!Application.isPlaying) return;
        float target = targetOpen ? Rise : 0f;
        if (Mathf.Approximately(lift, target)) return;
        lift = Mathf.MoveTowards(lift, target, speed * Time.fixedDeltaTime); // constant speed
        ApplyLift(false);
        if (Mathf.Approximately(lift, target)) OnStopped();
    }

    public void Open() => SetOpen(true);
    public void Close() => SetOpen(false);
    public void Toggle() => SetOpen(!targetOpen);

    public void SetOpen(bool open)
    {
        if (open == targetOpen) return;
        targetOpen = open;
        if (moveSound != null && Application.isPlaying && !loopMoveSound)
        {
            // one sound for the whole move, at the doorway (this object sits in the middle of the round wall)
            TempleAudio.PlayAt(moveSound, TempleAudio.DoorPoint(this), 1f);
        }
        else if (moveSound != null && Application.isPlaying)
        {
            Audio().clip = moveSound;
            Audio().loop = loopMoveSound;
            Audio().Play();
        }
    }

    void OnStopped()
    {
        if (audioSource != null && audioSource.loop) audioSource.Stop(); // a one-shot move sound plays to its end
        if (stopSound != null) Audio().PlayOneShot(stopSound);
    }

    AudioSource Audio()
    {
        if (audioSource == null)
        {
            audioSource = GetComponent<AudioSource>();
            if (audioSource == null) audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.spatialBlend = 1f;
            audioSource.playOnAwake = false;
        }
        return audioSource;
    }

    void ApplyLift(bool teleport)
    {
        Vector3 local = new Vector3(0f, lift, 0f);
        if (!teleport && body != null && transform.parent != null)
            body.MovePosition(transform.parent.TransformPoint(local)); // moving collider pushes things properly
        else
            transform.localPosition = local;
        transform.localRotation = Quaternion.identity;
    }

    [ContextMenu("Rebuild")]
    public void Rebuild()
    {
        dirty = false;
#if UNITY_EDITOR
        FillDefaultMaterials();
#endif
        var wall = Wall;
        var o = Opening;
        var mf = GetComponent<MeshFilter>();
        var mc = GetComponent<MeshCollider>();
        if (wall == null || o == null)
        {
            mf.sharedMesh = null;
            if (mc != null) mc.enabled = false;
            if (wall == null) Debug.LogWarning("TempleRingDoor must be a child of a TempleCircularWall.", this);
            return;
        }
        rng = new System.Random(seed);

        // Opening in the wall's straight layout (x = distance from centre, z = distance around at the wall's middle).
        float R = wall.MidRadius;
        float w = wall.OpeningWidth(o);
        float zc = wall.ArcAt(o.angle);
        float top = wall.OpeningTop(o);
        bool lintel = top < wall.height - 0.01f;
        rise = top;
        float hidden = lintel ? Mathf.Min(0.2f, wall.height - top) : 0f; // goes up behind the lintel, so no gap shows
        float H = top + hidden;
        float t = Mathf.Min(thickness, wall.thickness * 0.8f);
        float x0 = R - t * 0.5f, x1 = R + t * 0.5f;
        float za = zc - w * 0.5f + gap, zb = zc + w * 0.5f - gap;
        float y0 = 0.005f;
        float fw = Mathf.Min(frameWidth, (zb - za) * 0.25f, H * 0.2f);
        float fx = 0.03f; // frame stands out from the panel

        if (customModel != null && BuildCustom(mf, R, x0, x1, za, zb, y0, H, top, lintel))
        {
            BuildCollider(mc, R, x0 - fx, x1 + fx, y0, H, za, zb);
            return;
        }

        var mb = new MeshBuilder(3);
        Bend(mb, R);

        // stiles (left / right) over the full height
        var stile = new FacePatch[6];
        stile[F.Left] = stile[F.Right] = stile[F.Up] = stile[F.Down] = stile[F.Forward] = stile[F.Back] = Stone;
        mb.BevelBox(new Vector3(x0 - fx, y0, za), new Vector3(x1 + fx, H, za + fw), bevel, stile, this);
        mb.BevelBox(new Vector3(x0 - fx, y0, zb - fw), new Vector3(x1 + fx, H, zb), bevel, stile, this);
        // rails (bottom / top) between the stiles, carved with runes
        var rail = new FacePatch[6];
        rail[F.Left] = rail[F.Right] = Runes;
        rail[F.Up] = rail[F.Down] = rail[F.Forward] = rail[F.Back] = Stone;
        float topRail = H - hidden - fw;
        mb.BevelBox(new Vector3(x0 - fx, y0, za + fw), new Vector3(x1 + fx, y0 + fw, zb - fw), bevel, rail, this);
        mb.BevelBox(new Vector3(x0 - fx, topRail, za + fw), new Vector3(x1 + fx, H, zb - fw), bevel, rail, this);
        // carved panel with the round seal on both faces
        float pz0 = za + fw, pz1 = zb - fw, py0 = y0 + fw, py1 = topRail;
        var panel = new FacePatch[6];
        panel[F.Left] = panel[F.Right] = Seal;
        var win = new Rect?[6];
        // seal diameter fills the panel's width (or height, if the panel is wider than tall); seal in the middle
        float seal = Mathf.Min(pz1 - pz0, py1 - py0) * 0.95f;
        Vector2 perM = SealUVPerDiameter / Mathf.Max(seal, 0.01f);
        float uw = (pz1 - pz0) * perM.x, vh = (py1 - py0) * perM.y;
        var sealRect = new Rect(SealCentre.x - uw * 0.5f, SealCentre.y - vh * 0.5f, uw, vh);
        win[F.Right] = sealRect;                                                              // outside
        win[F.Left] = new Rect(sealRect.xMax, sealRect.y, -sealRect.width, sealRect.height);  // inside (mirrored so it reads the same)
        mb.BevelBox(new Vector3(x0, py0, pz0), new Vector3(x1, py1, pz1), 0f, panel, this, false, win);

        mb.warp = null;
        if (visualMesh == null) visualMesh = NewMesh("Temple Ring Door");
        mb.WriteTo(visualMesh);
        mf.sharedMesh = visualMesh;
        GetComponent<MeshRenderer>().sharedMaterials = new[] { stoneMaterial, panelMaterial, runeMaterial };

        BuildCollider(mc, R, x0 - fx, x1 + fx, y0, H, za, zb);
    }

    // collider: the door's outline, bent
    void BuildCollider(MeshCollider mc, float R, float x0, float x1, float y0, float H, float za, float zb)
    {
        var cb = new MeshBuilder(1);
        Bend(cb, R);
        var all = new FacePatch[6];
        for (int i = 0; i < 6; i++) all[i] = Stone;
        cb.BevelBox(new Vector3(x0, y0, za), new Vector3(x1, H, zb), 0f, all, this);
        cb.warp = null;
        if (collisionMesh == null) collisionMesh = NewMesh("Temple Ring Door Collider");
        cb.WriteTo(collisionMesh);
        if (mc == null) mc = gameObject.AddComponent<MeshCollider>();
        mc.enabled = true;
        mc.convex = false;
        mc.sharedMesh = null;
        mc.sharedMesh = collisionMesh;

        // kinematic body so the moving door collides properly
        body = GetComponent<Rigidbody>();
        if (body == null) body = gameObject.AddComponent<Rigidbody>();
        body.isKinematic = true;
        body.useGravity = false;
        body.interpolation = RigidbodyInterpolation.Interpolate;
    }

    /// <summary>
    /// Bakes customModel's meshes into the door mesh: thinnest side of the model becomes the door's thickness,
    /// the other two are stretched over the opening (plus modelOverscan), then bent along the ring.
    /// </summary>
    bool BuildCustom(MeshFilter mf, float R, float x0, float x1, float za, float zb, float y0, float H, float top, bool lintel)
    {
        var root = customModel.transform;
        var verts = new System.Collections.Generic.List<Vector3>();
        var norms = new System.Collections.Generic.List<Vector3>();
        var uvs = new System.Collections.Generic.List<Vector2>();
        var tris = new System.Collections.Generic.List<int[]>();
        var mats = new System.Collections.Generic.List<Material>();
        foreach (var f in customModel.GetComponentsInChildren<MeshFilter>(true))
        {
            var m = f.sharedMesh;
            if (m == null) continue;
            if (!m.isReadable && Application.isPlaying && !Application.isEditor)
            {
                Debug.LogWarning($"TempleRingDoor: turn on Read/Write in the import settings of '{m.name}'.", this);
                continue;
            }
            var toRoot = root.worldToLocalMatrix * f.transform.localToWorldMatrix;
            var normalToRoot = toRoot.inverse.transpose;
            int start = verts.Count;
            var v = m.vertices; var n = m.normals; var uv = m.uv;
            for (int i = 0; i < v.Length; i++)
            {
                verts.Add(toRoot.MultiplyPoint3x4(v[i]));
                norms.Add(n.Length == v.Length ? normalToRoot.MultiplyVector(n[i]) : Vector3.up);
                uvs.Add(uv.Length == v.Length ? uv[i] : Vector2.zero);
            }
            var r = f.GetComponent<MeshRenderer>();
            for (int s = 0; s < m.subMeshCount; s++)
            {
                var t = m.GetTriangles(s);
                for (int i = 0; i < t.Length; i++) t[i] += start;
                tris.Add(t);
                mats.Add(r != null && s < r.sharedMaterials.Length ? r.sharedMaterials[s] : stoneMaterial);
            }
        }
        if (verts.Count == 0) return false;

        var b = new Bounds(verts[0], Vector3.zero);
        foreach (var p in verts) b.Encapsulate(p);
        Vector3 size = Vector3.Max(b.size, Vector3.one * 1e-4f);

        // thinnest axis = depth; of the other two, the longer goes along the opening's longer side
        int td = size.x <= size.y && size.x <= size.z ? 0 : size.y <= size.z ? 1 : 2;
        int a1 = (td + 1) % 3, a2 = (td + 2) % 3;
        float W = (zb - za) * (1f + modelOverscan);
        float ex = (H - y0) * modelOverscan * 0.5f;            // extra height top and bottom
        float yBot = y0 - ex, yTop = H + (lintel ? ex : 0f);  // only tuck into the top if there is stone above
        float Ht = yTop - yBot;
        bool longIsWide = size[a1] >= size[a2];
        int th = (W >= Ht) == longIsWide ? a1 : a2;   // source axis that goes across the opening
        int tv = th == a1 ? a2 : a1;                   // source axis that goes up
        float sx = flipModel ? -1f : 1f, sy = 1f;
        // keep the mapping a rotation (not a mirror) so faces don't turn inside out
        int[] perm = { td, tv, th };
        int inversions = (perm[0] > perm[1] ? 1 : 0) + (perm[0] > perm[2] ? 1 : 0) + (perm[1] > perm[2] ? 1 : 0);
        float sz = (inversions % 2 == 0 ? 1f : -1f) * sx * sy;

        Vector3 k = new Vector3((x1 - x0) / size[td], Ht / size[tv], W / size[th]);
        float xc = (x0 + x1) * 0.5f, yc = (yBot + yTop) * 0.5f, zc = (za + zb) * 0.5f;
        var outV = new Vector3[verts.Count];
        var outN = new Vector3[verts.Count];
        for (int i = 0; i < verts.Count; i++)
        {
            Vector3 p = verts[i] - b.center, n = norms[i];
            var lp = new Vector3(xc + sx * p[td] * k.x, yc + sy * p[tv] * k.y, zc + sz * p[th] * k.z);
            var ln = new Vector3(sx * n[td] / k.x, sy * n[tv] / k.y, sz * n[th] / k.z);
            float a = lp.z / R;
            var radial = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            var around = new Vector3(-Mathf.Sin(a), 0f, Mathf.Cos(a));
            outV[i] = new Vector3(lp.x * radial.x, lp.y, lp.x * radial.z);
            outN[i] = (ln.x * radial + ln.y * Vector3.up + ln.z * (R / Mathf.Max(Mathf.Abs(lp.x), 0.01f)) * around).normalized;
        }

        rise = top - yBot; // the part tucked under the floor has to clear the doorway too

        if (visualMesh == null) visualMesh = NewMesh("Temple Ring Door (custom)");
        visualMesh.Clear();
        visualMesh.name = "Temple Ring Door (" + customModel.name + ")";
        visualMesh.indexFormat = verts.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
        visualMesh.vertices = outV;
        visualMesh.normals = outN;
        visualMesh.SetUVs(0, uvs);
        visualMesh.subMeshCount = tris.Count;
        for (int s = 0; s < tris.Count; s++) visualMesh.SetTriangles(tris[s], s);
        visualMesh.RecalculateBounds();
        visualMesh.RecalculateTangents();
        mf.sharedMesh = visualMesh;
        GetComponent<MeshRenderer>().sharedMaterials = mats.ToArray();
        return true;
    }

    static void Bend(MeshBuilder mb, float refRadius)
    {
        mb.warpMaxLength = Mathf.Clamp(refRadius * 0.05f, 0.15f, 0.5f);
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

    static Mesh NewMesh(string name) => new Mesh { name = name, hideFlags = HideFlags.DontSave };

    static void DestroyMesh(ref Mesh m)
    {
        if (m == null) return;
        if (Application.isPlaying) Destroy(m); else DestroyImmediate(m);
        m = null;
    }
}

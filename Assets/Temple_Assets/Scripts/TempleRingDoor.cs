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

    [Header("Sound (optional)")]
    [Tooltip("Plays (looping) while the door moves.")]
    public AudioClip moveSound;
    [Tooltip("Plays once when the door stops.")]
    public AudioClip stopSound;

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

    float Rise => openHeight > 0f ? openHeight : rise;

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
        if (moveSound != null && Application.isPlaying)
        {
            Audio().clip = moveSound;
            Audio().loop = true;
            Audio().Play();
        }
    }

    void OnStopped()
    {
        if (audioSource != null && audioSource.loop) audioSource.Stop();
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

        // collider: the door's outline, bent
        var cb = new MeshBuilder(1);
        Bend(cb, R);
        var all = new FacePatch[6];
        for (int i = 0; i < 6; i++) all[i] = Stone;
        cb.BevelBox(new Vector3(x0 - fx, y0, za), new Vector3(x1 + fx, H, zb), 0f, all, this);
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

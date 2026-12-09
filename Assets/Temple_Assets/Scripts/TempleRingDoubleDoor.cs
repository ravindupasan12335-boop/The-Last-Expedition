using UnityEngine;
using Panel = TempleDoorMeshes.Panel;

/// <summary>
/// Carved double door that fills one opening of a <see cref="TempleCircularWall"/>: the same carved door as the
/// Ruins gate, bent to follow the ring's curve. Two solid leaves, hinged at the sides of the opening.
/// The carving is never squashed: it keeps its proportions and is cropped to the opening's height (Crop Position picks
/// which part shows). Put it on a child of the wall and pick the opening; it follows the opening when you move or
/// resize it. Open() / Close() / Toggle() swing the leaves (hook them to a pressure plate's On Pressed, a lever...).
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
public class TempleRingDoubleDoor : MonoBehaviour
{
    public enum Facing { Outside, Inside }
    public enum OpenWay { IntoTheRoom, OutOfTheRoom }

    [Header("Which opening")]
    [Tooltip("Index in the wall's Openings list (0 = first, 1 = second...).")]
    [Min(0)] public int openingIndex = 1;

    [Header("Fit")]
    [Tooltip("Gap between the door and the sides of the opening (metres).")]
    [Range(0f, 0.2f)] public float sideGap = 0.02f;
    [Tooltip("Gap under the top of the opening (metres).")]
    [Range(0f, 0.2f)] public float topGap = 0.02f;
    [Tooltip("Gap between the two leaves in the middle (metres).")]
    [Range(0f, 0.2f)] public float gapBetweenLeaves = 0.02f;
    [Tooltip("Where the door sits in the wall's thickness: 0 = flush with the inside face, 1 = flush with the outside face.")]
    [Range(0f, 1f)] public float depthInWall = 0.5f;

    [Header("Look")]
    [Tooltip("Thickness of each leaf behind the carving (metres).")]
    [Min(0.02f)] public float thickness = 0.12f;
    [Tooltip("Which side of the ring the carved face looks at.")]
    public Facing carvedSideFaces = Facing.Outside;
    [Tooltip("The back looks like the front (same carving). Off: the back is a plain colour.")]
    public bool carvedBack = true;
    [Tooltip("The carving keeps its proportions and is cropped to fit the opening: which part of it to keep " +
             "(0 = the bottom of the gate door, 1 = the top).")]
    [Range(0f, 1f)] public float cropPosition = 0f;

    [Header("Opening")]
    public OpenWay opensTowards = OpenWay.IntoTheRoom;
    [Tooltip("How far each leaf swings open (degrees).")]
    [Range(0f, 170f)] public float openAngle = 95f;
    [Tooltip("Swing speed (degrees per second).")]
    [Min(1f)] public float openSpeed = 45f;
    [Tooltip("0 = closed, 1 = fully open. Set it to preview in the editor or to start the game partly open.")]
    [Range(0f, 1f)] public float openAmount = 0f;
    public AudioClip openSound;
    public AudioClip closeSound;
    [Range(0f, 1f)] public float volume = 1f;
    [Tooltip("Opening: one leaf swings open, then the other (timed by First Leaf / Second Leaf instead of Open Speed), " +
             "to match an opening sound that has the two doors one after the other.")]
    public bool leavesOneByOne = false;
    [Tooltip("Seconds after the opening starts when the first leaf starts and finishes moving.")]
    public Vector2 firstLeaf = new Vector2(0.1f, 4.3f);
    [Tooltip("Seconds after the opening starts when the second leaf starts and finishes moving.")]
    public Vector2 secondLeaf = new Vector2(6.1f, 10.6f);

    [Header("Source (filled in automatically)")]
    [Tooltip("The carving on its own (made by Tools > Temple > Fix Ruins Gate Door).")]
    public Mesh carvedPanel;
    [Tooltip("The gate door's material.")]
    public Material doorMaterial;

    public TempleCircularWall Wall => transform.parent != null ? transform.parent.GetComponent<TempleCircularWall>() : null;
    public TempleCircularWall.Opening Opening
    {
        get
        {
            var w = Wall;
            return w != null && openingIndex < w.openings.Count ? w.openings[openingIndex] : null;
        }
    }
    public bool IsOpen => (target < 0f ? openAmount : target) > 0.5f;

    readonly Transform[] leaves = new Transform[2];
    readonly Mesh[] meshes = new Mesh[2];
    readonly Quaternion[] baseRot = { Quaternion.identity, Quaternion.identity };
    readonly float[] swing = { 1f, 1f };
    float target = -1f;
    bool dirty = true;
    static readonly string[] LeafNames = { "Door_Right", "Door_Left" };   // as seen from the carved side

#if UNITY_EDITOR
    const string PanelPath = "Assets/Temple_Assets/Doors/Temple_CarvedDoorPanel.asset";
    const string MaterialGuid = "05ced7e602ee4f17a7ab3b559853b086";   // Ruins_Gate_Unity__Material_low
    void FillDefaults()
    {
        if (carvedPanel == null) carvedPanel = UnityEditor.AssetDatabase.LoadAssetAtPath<Mesh>(PanelPath);
        if (doorMaterial == null)
            doorMaterial = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(UnityEditor.AssetDatabase.GUIDToAssetPath(MaterialGuid));
    }
#endif

    public void Open() => SetTarget(1f, openSound);
    public void Close() => SetTarget(0f, closeSound);
    public void Toggle() { if (IsOpen) Close(); else Open(); }

    void SetTarget(float t, AudioClip clip)
    {
        if (Mathf.Approximately(target < 0f ? openAmount : target, t)) return;
        target = t;
        // at the doorway (this object sits in the middle of the round wall, far from its opening)
        if (clip != null && Application.isPlaying) TempleAudio.PlayAt(clip, TempleAudio.DoorPoint(this), volume);
        if (Application.isPlaying && leavesOneByOne && t > 0.5f && openAmount < 0.01f) openStarted = Time.time;   // timed opening
        else openStarted = -1f;
    }

    float openStarted = -1f;

    // How far each leaf is open (0..1): together, or one after the other while a timed opening runs
    float LeafAmount(int i)
    {
        if (openStarted < 0f) return openAmount;
        Vector2 w = i == 0 ? firstLeaf : secondLeaf;
        float k = Mathf.Clamp01((Time.time - openStarted - w.x) / Mathf.Max(0.05f, w.y - w.x));
        return Mathf.SmoothStep(0f, 1f, k);
    }

    void OnEnable() { target = -1f; Rebuild(); }
    void OnValidate() => dirty = true;

    void OnDisable()
    {
        for (int i = 0; i < 2; i++)
            if (meshes[i] != null) { if (Application.isPlaying) Destroy(meshes[i]); else DestroyImmediate(meshes[i]); meshes[i] = null; }
    }

    void Update()
    {
        if (dirty) Rebuild();
        if (Application.isPlaying && openStarted >= 0f)
        {
            openAmount = Mathf.Min(LeafAmount(0), LeafAmount(1));                 // timed opening, one leaf then the other
            if (openAmount >= 1f) openStarted = -1f;
        }
        else if (Application.isPlaying && target >= 0f)
            openAmount = Mathf.MoveTowards(openAmount, target, openSpeed / Mathf.Max(1f, openAngle) * Time.deltaTime);
        ApplySwing();
    }

    void ApplySwing()
    {
        for (int i = 0; i < 2; i++)
            if (leaves[i] != null)
                leaves[i].localRotation = Quaternion.AngleAxis(swing[i] * openAngle * LeafAmount(i), Vector3.up) * baseRot[i];
    }

    [ContextMenu("Rebuild")]
    public void Rebuild()
    {
        dirty = false;
#if UNITY_EDITOR
        FillDefaults();
#endif
        var wall = Wall;
        var o = Opening;
        if (wall == null || o == null)
        {
            SetLeavesActive(false);
            if (wall == null) Debug.LogWarning("TempleRingDoubleDoor must be a child of a TempleCircularWall.", this);
            return;
        }
        if (carvedPanel == null || !carvedPanel.isReadable)
        {
            SetLeavesActive(false);
            Debug.LogWarning("TempleRingDoubleDoor: no carved panel. Run Tools > Temple > Fix Ruins Gate Door once (it makes " +
                             "Temple_Assets/Doors/Temple_CarvedDoorPanel), or press Add Carved Double Door on the wall.", this);
            return;
        }
        transform.localPosition = Vector3.zero;
        transform.localRotation = Quaternion.identity;
        transform.localScale = Vector3.one;

        Panel src = TempleDoorMeshes.FromFlatMesh(carvedPanel);
        var L = TempleDoorMeshes.Analyse(src);

        // the opening, in the wall's straight layout (radial distance, height, distance around at the wall's middle)
        float R = wall.MidRadius;
        float W = Mathf.Max(0.2f, wall.OpeningWidth(o) - 2f * sideGap);
        float H = Mathf.Max(0.2f, wall.OpeningTop(o) - topGap - 0.005f);
        float zc = wall.ArcAt(o.angle);
        float leafW = Mathf.Max(0.05f, (W - gapBetweenLeaves) * 0.5f);
        float rc = wall.radius + wall.thickness * depthInWall;
        bool outward = carvedSideFaces == Facing.Outside;
        float dirS = outward ? -1f : 1f;   // flat +x runs this way round the ring (so the carving never reads mirrored)
        float dirR = outward ? 1f : -1f;   // flat +z (out of the carving) points this way radially

        // one scale for both leaves (so the carving's rows line up); crop the height rather than squash
        float wsA = Mathf.Max(0.01f, L.seam - L.carvedMin), wsB = Mathf.Max(0.01f, L.carvedMax - L.seam);
        float fullH = Mathf.Max(0.01f, L.top - L.bottom);
        float s = 0.5f * (leafW / wsA + leafW / wsB);
        float cropH = H / s;
        if (cropH > fullH) { s = H / fullH; cropH = fullH; }
        float y0 = L.bottom + cropPosition * (fullH - cropH);
        float zCentre = (L.front + L.back) * 0.5f;

        Vector3 Bend(float radial, float y, float arc)
        {
            float a = arc / R;
            return new Vector3(radial * Mathf.Cos(a), y, radial * Mathf.Sin(a));
        }
        float ArcOf(float d) => zc + dirS * (d - W * 0.5f);   // d = 0..W across the door in flat +x order

        for (int i = 0; i < 2; i++)
        {
            float xs0 = i == 0 ? L.carvedMin : L.seam, xs1 = i == 0 ? L.seam : L.carvedMax;
            float dOff = i == 0 ? 0f : leafW + gapBetweenLeaves;
            float sx = leafW / (xs1 - xs0);
            float dHinge = i == 0 ? 0f : W, dFree = i == 0 ? leafW : leafW + gapBetweenLeaves;

            Panel part = TempleDoorMeshes.Clip(src, xs0, xs1, y0, y0 + cropH);
            TempleDoorMeshes.Map(part, new Vector3(-xs0, -y0, -zCentre), new Vector3(sx, s, s));
            var solid = TempleDoorMeshes.Solidify(part, thickness, carvedBack);

            Vector3 hinge = Bend(rc, 0.005f, ArcOf(dHinge));
            Vector3 chord = Bend(rc, 0.005f, ArcOf(dFree)) - hinge; chord.y = 0f;
            chord = chord.sqrMagnitude > 1e-6f ? chord.normalized : Vector3.right;
            baseRot[i] = Quaternion.LookRotation(Vector3.Cross(chord, Vector3.up), Vector3.up);
            Quaternion inv = Quaternion.Inverse(baseRot[i]);

            Vector3 Pos(Vector3 f)
            {
                float arc = ArcOf(f.x + dOff);
                return inv * (Bend(rc + dirR * (f.z + thickness * 0.5f), 0.005f + f.y, arc) - hinge);
            }
            Vector3 Nrm(Vector3 f, Vector3 n)
            {
                float a = ArcOf(f.x + dOff) / R;
                Vector3 tangent = new Vector3(-Mathf.Sin(a), 0f, Mathf.Cos(a)), radial = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                return inv * (n.x * dirS * tangent + n.y * Vector3.up + n.z * dirR * radial);
            }
            meshes[i] = TempleDoorMeshes.ToMesh(solid, Pos, Nrm, meshes[i], "Ring Double Door " + LeafNames[i]);

            // swing: which way the free edge goes for a positive turn, compared with "into the room" (towards the centre)
            Vector3 inward = -new Vector3(hinge.x, 0f, hinge.z).normalized;
            float sgn = Vector3.Dot(Vector3.Cross(Vector3.up, chord), inward) >= 0f ? 1f : -1f;
            swing[i] = opensTowards == OpenWay.IntoTheRoom ? sgn : -sgn;

            leaves[i] = Leaf(LeafNames[i], meshes[i], hinge);
        }
        ApplySwing();
    }

    Transform Leaf(string name, Mesh mesh, Vector3 hinge)
    {
        Transform t = transform.Find(name);
        if (t == null)
        {
            var go = new GameObject(name) { hideFlags = HideFlags.DontSave };
            t = go.transform;
            t.SetParent(transform, false);
            go.AddComponent<MeshFilter>();
            go.AddComponent<MeshRenderer>();
            go.AddComponent<BoxCollider>();
        }
        t.gameObject.SetActive(true);
        t.gameObject.layer = gameObject.layer;
        t.localPosition = hinge;
        t.localScale = Vector3.one;
        t.GetComponent<MeshFilter>().sharedMesh = mesh;
        var mr = t.GetComponent<MeshRenderer>();
        var mats = new Material[mesh.subMeshCount];
        for (int i = 0; i < mats.Length; i++) mats[i] = doorMaterial;
        mr.sharedMaterials = mats;
        var box = t.GetComponent<BoxCollider>();
        box.center = mesh.bounds.center;
        box.size = mesh.bounds.size;
        return t;
    }

    void SetLeavesActive(bool on)
    {
        foreach (var n in LeafNames)
        {
            var t = transform.Find(n);
            if (t != null) t.gameObject.SetActive(on);
        }
    }
}

using UnityEngine;

/// <summary>
/// Opens a temple gate when the player comes close: the two leaves swing open on their hinges.
///  - Stay Open on (back door): once it opens it stays open.
///  - Stay Open off (front door): it closes again when the player walks away.
/// Works with a <see cref="TempleDoubleDoor"/> under the gate (Ruins_Gate_Unity), or with two leaf objects that it swings
/// itself (Ruins_DoubleDoor_Gate: Door_L and Door_R are found by name). Put it on the gate's root.
/// </summary>
[DisallowMultipleComponent]
public class TempleGateOpener : MonoBehaviour
{
    public enum OpenWay { AwayFromPlayer, OneWay, OtherWay }

    [Header("When")]
    [Tooltip("Opens when the player is this close to the middle of the gate (metres, on the ground).")]
    [Min(0.5f)] public float openDistance = 8f;
    [Tooltip("Closes when the player is further than this (metres). Ignored when Stay Open is on.")]
    [Min(0.5f)] public float closeDistance = 11f;
    [Tooltip("On: once open it stays open (back door). Off: closes when the player walks away (front door).")]
    public bool stayOpen = false;

    [Header("Swing (for gates without a Temple Double Door)")]
    [Tooltip("Left leaf (found by itself: a child called Door_L / Door_Left).")]
    public Transform leftLeaf;
    [Tooltip("Right leaf (found by itself: a child called Door_R / Door_Right).")]
    public Transform rightLeaf;
    [Tooltip("Which way the leaves swing. Away From Player = pushed open, away from where the player is.")]
    public OpenWay opensTowards = OpenWay.AwayFromPlayer;
    [Range(0f, 170f)] public float openAngle = 95f;
    [Tooltip("Swing speed (degrees per second).")]
    [Min(1f)] public float openSpeed = 45f;
    public AudioClip openSound;
    public AudioClip closeSound;
    [Range(0f, 1f)] public float volume = 1f;

    [Header("Found by itself")]
    [Tooltip("The gate's Temple Double Door, if it has one (it does the swinging then, with its own angle and speed).")]
    public TempleDoubleDoor door;

    Transform player;
    bool open;
    float amount, side = 1f;

    // per leaf: closed pose and hinge, in the leaf's parent space
    struct Leaf { public Transform t; public Vector3 pos, hinge, axis; public Quaternion rot; public float sign; }
    Leaf left, right;
    bool hasLeaves;
    Vector3 swingLocal; // the way the free edges go for a positive swing (gate space)

    void Reset() => FindParts();

    void Awake()
    {
        FindParts();
        if (door == null) SetUpLeaves();
    }

    void FindParts()
    {
        if (door == null) door = GetComponentInChildren<TempleDoubleDoor>(true);
        if (door != null) return;
        if (leftLeaf == null) leftLeaf = FindChild("Door_L", "Door_Left");
        if (rightLeaf == null) rightLeaf = FindChild("Door_R", "Door_Right");
    }

    Transform FindChild(params string[] names)
    {
        foreach (var t in GetComponentsInChildren<Transform>(true))
            foreach (var n in names)
                if (string.Equals(t.name, n, System.StringComparison.OrdinalIgnoreCase)) return t;
        return null;
    }

    // Each leaf swings about the vertical line at its outer edge (the edge furthest from the other leaf).
    void SetUpLeaves()
    {
        if (leftLeaf == null || rightLeaf == null) return;
        Vector3 cl = Centre(leftLeaf), cr = Centre(rightLeaf);
        Vector3 width = Vector3.ProjectOnPlane(cr - cl, Vector3.up);
        if (width.sqrMagnitude < 1e-6f) return;
        width.Normalize();
        left = MakeLeaf(leftLeaf, -width, 1f);
        right = MakeLeaf(rightLeaf, width, -1f);
        swingLocal = transform.InverseTransformDirection(Vector3.Cross(Vector3.up, width));
        hasLeaves = true;
    }

    Leaf MakeLeaf(Transform t, Vector3 outward, float sign)
    {
        // hinge = the leaf's furthest point outward (from its mesh box), at the leaf's middle height
        Vector3 c = Centre(t), hinge = c;
        float best = float.MinValue;
        foreach (var p in Corners(t))
        {
            float d = Vector3.Dot(p - c, outward);
            if (d > best) { best = d; hinge = c + outward * d; }
        }
        Transform parent = t.parent;
        Vector3 axis = Vector3.up;
        return new Leaf
        {
            t = t, pos = t.localPosition, rot = t.localRotation, sign = sign,
            hinge = parent != null ? parent.InverseTransformPoint(hinge) : hinge,
            axis = parent != null ? parent.InverseTransformDirection(axis).normalized : axis,
        };
    }

    static Vector3 Centre(Transform t)
    {
        var mf = t.GetComponent<MeshFilter>();
        if (mf != null && mf.sharedMesh != null) return t.TransformPoint(mf.sharedMesh.bounds.center);
        var r = t.GetComponentInChildren<Renderer>();
        return r != null ? r.bounds.center : t.position;
    }

    static Vector3[] Corners(Transform t)
    {
        var mf = t.GetComponent<MeshFilter>();
        Bounds b;
        if (mf != null && mf.sharedMesh != null) b = mf.sharedMesh.bounds;
        else { var r = t.GetComponentInChildren<Renderer>(); return r != null ? new[] { r.bounds.min, r.bounds.max } : new[] { t.position }; }
        var list = new Vector3[8];
        for (int i = 0; i < 8; i++)
            list[i] = t.TransformPoint(new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z));
        return list;
    }

    Vector3 GateCentre()
    {
        if (hasLeaves) return (left.t.parent != null ? left.t.parent.TransformPoint((left.hinge + right.hinge) * 0.5f) : (left.hinge + right.hinge) * 0.5f);
        if (door != null)
        {
            var r = door.GetComponentInChildren<Renderer>();
            if (r != null) return r.bounds.center;
            return door.transform.position;
        }
        return transform.position;
    }

    void Update()
    {
        if (player == null)
        {
            var p = FindAnyObjectByType<Cube_Player_Movement>();
            if (p == null) return;
            player = p.transform;
        }

        Vector3 centre = GateCentre();
        Vector3 d = player.position - centre; d.y = 0f;
        float dist = d.magnitude;

        if (!open && dist <= openDistance) SetOpen(true, d);
        else if (open && !stayOpen && dist >= Mathf.Max(closeDistance, openDistance + 0.5f)) SetOpen(false, d);

        if (hasLeaves) Swing();
    }

    void SetOpen(bool on, Vector3 toPlayer)
    {
        open = on;
        if (door != null)
        {
            // choose the way only when it's shut, so it never flips mid-swing
            if (on && opensTowards == OpenWay.AwayFromPlayer && door.openAmount < 0.01f)
            {
                Vector3 front = door.transform.TransformDirection(door.frontAxis);
                door.opensTowards = Vector3.Dot(toPlayer, front) >= 0f ? TempleDoubleDoor.OpenWay.AwayFromCarvedSide : TempleDoubleDoor.OpenWay.TowardsCarvedSide;
            }
            if (on) door.Open(); else door.Close();
            return;
        }
        if (!hasLeaves) return;
        if (on && amount < 0.01f)
        {
            Vector3 sw = transform.TransformDirection(swingLocal);
            switch (opensTowards)
            {
                case OpenWay.AwayFromPlayer: side = Vector3.Dot(toPlayer, sw) > 0f ? -1f : 1f; break;
                case OpenWay.OneWay: side = 1f; break;
                default: side = -1f; break;
            }
        }
        var clip = on ? openSound : closeSound;
        if (clip != null) AudioSource.PlayClipAtPoint(clip, GateCentre(), volume);
    }

    void Swing()
    {
        amount = Mathf.MoveTowards(amount, open ? 1f : 0f, openSpeed / Mathf.Max(1f, openAngle) * Time.deltaTime);
        float a = openAngle * Mathf.SmoothStep(0f, 1f, amount) * side;
        Pose(left, a);
        Pose(right, a);
    }

    static void Pose(Leaf l, float angle)
    {
        if (l.t == null) return;
        Quaternion q = Quaternion.AngleAxis(angle * l.sign, l.axis);
        l.t.localPosition = l.hinge + q * (l.pos - l.hinge);
        l.t.localRotation = q * l.rot;
    }

    void OnDrawGizmosSelected()
    {
        Vector3 c = Application.isPlaying ? GateCentre() : EditorCentre();
        DrawCircle(c, openDistance, new Color(0.3f, 1f, 0.4f, 0.9f));
        if (!stayOpen) DrawCircle(c, Mathf.Max(closeDistance, openDistance + 0.5f), new Color(1f, 0.5f, 0.2f, 0.9f));
    }

    Vector3 EditorCentre()
    {
        var rs = GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return transform.position;
        Bounds b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return new Vector3(b.center.x, b.min.y, b.center.z);
    }

    static void DrawCircle(Vector3 c, float r, Color col)
    {
        Gizmos.color = col;
        const int N = 48;
        for (int i = 0; i < N; i++)
        {
            float a0 = i * Mathf.PI * 2f / N, a1 = (i + 1) * Mathf.PI * 2f / N;
            Gizmos.DrawLine(c + new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)) * r, c + new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1)) * r);
        }
    }
}

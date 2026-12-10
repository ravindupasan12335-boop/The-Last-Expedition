using UnityEngine;

/// <summary>
/// Simple wall lever: look at it and press the interact key (F) to open / close its <see cref="TempleRingDoor"/>.
/// The handle points up while the door is closed and swings down while it is open, so several levers on the
/// same door (outside and inside) always agree.
/// Put it on a child of the circular wall: it places itself on the wall beside its door's opening
/// (and follows the opening if you move it). Turn off "Stick To Wall" to place it by hand.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
public class TempleLever : MonoBehaviour, IInteractable
{
    public enum Side { Outside, Inside }

    [Header("Door")]
    public TempleRingDoor door;

    [Header("Placement")]
    [Tooltip("Place itself on the wall next to the door's opening. Switches off by itself when you move the lever by hand.")]
    public bool stickToWall = true;
    public Side side = Side.Outside;
    [Tooltip("On the right of the opening (as you face the wall). Off = left.")]
    public bool rightOfOpening = true;
    [Tooltip("Distance from the side of the opening (metres).")]
    [Min(0.2f)] public float distanceFromOpening = 0.6f;
    [Tooltip("Height of the lever above the bottom of the wall (metres).")]
    [Min(0.3f)] public float height = 1.1f;

    [Header("Handle")]
    [Tooltip("Handle angle while the door is closed (degrees, 0 = straight up, 90 = straight out).")]
    [Range(0f, 90f)] public float closedAngle = 30f;
    [Tooltip("Handle angle while the door is open.")]
    [Range(90f, 180f)] public float openAngle = 150f;
    [Tooltip("How long the handle takes to swing (seconds).")]
    [Min(0.05f)] public float pullTime = 0.4f;
    public Transform handlePivot;

    [Header("Sound (optional)")]
    [Tooltip("Pulled down (opens the door).")]
    public AudioClip pullSound;
    [Tooltip("Pushed back up (closes the door). Empty = Pull Sound.")]
    public AudioClip pullBackSound;

    float angle = -1f;

    public void Interact(Cube_Player_Movement player)
    {
        if (door == null) return;
        door.Toggle();
        AudioClip clip = door.IsOpen || pullBackSound == null ? pullSound : pullBackSound;
        if (clip != null) AudioSource.PlayClipAtPoint(clip, transform.position);
    }

    bool dirty;
    // where Place() last put the lever: if it is somewhere else now, you moved it by hand
    [SerializeField, HideInInspector] bool placed;
    [SerializeField, HideInInspector] Vector3 placedPosition;
    [SerializeField, HideInInspector] Quaternion placedRotation;

    void OnEnable()
    {
        if (Application.isPlaying) return;
        if (!placed) Remember();   // levers from before this was tracked: keep them where they are
        else Place();
    }

    void Remember()
    {
        placed = true;
        placedPosition = transform.localPosition;
        placedRotation = transform.localRotation;
    }
    void OnValidate() => dirty = true;

    void Update()
    {
        if (!Application.isPlaying)
        {
            // Moved by hand in the editor? Then stay there (stop following the opening).
            if (stickToWall && placed &&
                ((transform.localPosition - placedPosition).sqrMagnitude > 1e-6f || Quaternion.Angle(transform.localRotation, placedRotation) > 0.01f))
            {
                stickToWall = false;
#if UNITY_EDITOR
                UnityEditor.EditorUtility.SetDirty(this);
#endif
            }
            if (dirty) { dirty = false; Place(); }
        }
        if (handlePivot == null) return;
        float target = door != null && door.IsOpen ? openAngle : closedAngle;
        if (angle < 0f || !Application.isPlaying) angle = target;
        else angle = Mathf.MoveTowards(angle, target, Mathf.Abs(openAngle - closedAngle) / pullTime * Time.deltaTime);
        handlePivot.localRotation = Quaternion.Euler(angle, 0f, 0f);
    }

    /// <summary>Moves the lever onto the wall beside its door's opening.</summary>
    public void Place()
    {
        if (!stickToWall || door == null || Application.isPlaying) return;
        var wall = door.Wall;
        var o = door.Opening;
        if (wall == null || o == null || transform.parent != wall.transform) return;

        bool outside = side == Side.Outside;
        float face = outside ? wall.radius + wall.thickness + 0.02f : wall.radius - 0.02f;
        // from outside, "right" is further round the ring; from inside it is the other way
        float sign = outside == rightOfOpening ? 1f : -1f;
        float a = o.angle * Mathf.Deg2Rad
                  + sign * (wall.OpeningWidth(o) * 0.5f / wall.MidRadius + distanceFromOpening / face);
        Vector3 radial = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
        transform.localPosition = radial * face + Vector3.up * height;
        transform.localRotation = Quaternion.LookRotation(outside ? radial : -radial, Vector3.up);
        Remember();
    }

    /// <summary>Builds the lever's parts (stone back plate, iron handle with a knob) and its interact collider.</summary>
    public void BuildParts(Material stone, Material iron)
    {
        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            var c = transform.GetChild(i).gameObject;
            if (Application.isPlaying) Destroy(c); else DestroyImmediate(c);
        }

        Part(PrimitiveType.Cube, "Plate", transform, new Vector3(0f, 0f, 0.04f), Vector3.zero, new Vector3(0.26f, 0.42f, 0.08f), stone);
        Part(PrimitiveType.Cube, "Slot", transform, new Vector3(0f, 0f, 0.085f), Vector3.zero, new Vector3(0.07f, 0.3f, 0.01f), iron);

        var pivot = new GameObject("Handle Pivot").transform;
        pivot.SetParent(transform, false);
        pivot.localPosition = new Vector3(0f, 0f, 0.1f);
        handlePivot = pivot;
        Part(PrimitiveType.Cylinder, "Hub", pivot, Vector3.zero, new Vector3(0f, 0f, 90f), new Vector3(0.09f, 0.08f, 0.09f), iron);
        Part(PrimitiveType.Cylinder, "Handle", pivot, new Vector3(0f, 0.26f, 0f), Vector3.zero, new Vector3(0.045f, 0.26f, 0.045f), iron);
        Part(PrimitiveType.Sphere, "Knob", pivot, new Vector3(0f, 0.53f, 0f), Vector3.zero, new Vector3(0.1f, 0.1f, 0.1f), iron);

        var box = GetComponent<BoxCollider>();
        if (box == null) box = gameObject.AddComponent<BoxCollider>();
        box.isTrigger = true; // easy to aim at, never in the way
        box.center = new Vector3(0f, 0.05f, 0.3f);
        box.size = new Vector3(0.45f, 1.25f, 0.65f);
        angle = -1f;
        Update();
    }

    static void Part(PrimitiveType type, string name, Transform parent, Vector3 pos, Vector3 euler, Vector3 scale, Material mat)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        var col = go.GetComponent<Collider>();
        if (Application.isPlaying) Destroy(col); else DestroyImmediate(col);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localEulerAngles = euler;
        go.transform.localScale = scale;
        if (mat != null) go.GetComponent<MeshRenderer>().sharedMaterial = mat;
    }
}

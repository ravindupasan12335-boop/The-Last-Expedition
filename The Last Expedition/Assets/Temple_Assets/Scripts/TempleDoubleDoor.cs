using UnityEngine;

/// <summary>
/// A real double door: two solid leaves (Door_Left, Door_Right), each hinged on its outer edge.
/// Made by Tools > Temple > Fix Ruins Gate Door from the gate's flat door panel: the carved front is kept, a back side and
/// edges are added (so it has thickness and can't be seen through) and it is split down the middle.
/// Change Thickness / Gap and press "Rebuild Door" (best inside the prefab, so every gate gets it).
/// Open() / Close() / Toggle() swing the leaves (hook them to a lever or a pressure plate's On Pressed).
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
public class TempleDoubleDoor : MonoBehaviour
{
    [Header("Leaves")]
    public Transform leftDoor;
    public Transform rightDoor;

    [Header("Shape (press Rebuild Door after changing)")]
    [Tooltip("How thick each door leaf is (metres at the gate's own size; the door is about 14 m wide), on top of the carving.")]
    [Min(0.005f)] public float thickness = 0.6f;
    [Tooltip("Gap between the two leaves in the middle (metres).")]
    [Min(0f)] public float gapBetweenLeaves = 0.02f;
    [Tooltip("Find the split by itself: the groove down the middle of the carving (not simply the middle of the model).")]
    public bool autoSplit = true;
    [Tooltip("Where the door is split, from Door_Left's hinge (0) to Door_Right's hinge (1). Set by itself while Auto Split " +
             "is on; untick Auto Split to choose it yourself. The cyan line in the Scene view shows it.")]
    [Range(0.2f, 0.8f)] public float splitAt = 0.5f;
    [Tooltip("The back looks like the front (same carving and texture). Off: the back is the plain edge colour.")]
    public bool carvedBack = true;

    public enum OpenWay { AwayFromCarvedSide, TowardsCarvedSide }

    [Header("Opening")]
    [Tooltip("Which way the leaves swing.")]
    public OpenWay opensTowards = OpenWay.AwayFromCarvedSide;
    [Tooltip("How far each leaf swings open (degrees).")]
    [Range(0f, 170f)] public float openAngle = 95f;
    [Tooltip("Swing speed (degrees per second).")]
    [Min(1f)] public float openSpeed = 45f;
    [Tooltip("0 = closed, 1 = fully open. Set it to preview in the editor or to start the game partly open.")]
    [Range(0f, 1f)] public float openAmount = 0f;
    public AudioClip openSound;
    public AudioClip closeSound;
    [Range(0f, 1f)] public float volume = 1f;

    [Header("Made by the tool (don't change)")]
    public Mesh sourceMesh;
    public Vector3 hingeAxis = Vector3.up;      // in this object's space
    public Vector3 widthAxis = Vector3.right;   // from the left hinge towards the right hinge
    public Vector3 frontAxis = Vector3.forward; // out of the carved side
    [HideInInspector] public Vector3 seamBottom, seamTop;  // the split line (this object's space), for the Scene view

    void OnDrawGizmosSelected()
    {
        if (seamBottom == seamTop) return;
        Gizmos.color = Color.cyan;
        Gizmos.DrawLine(transform.TransformPoint(seamBottom), transform.TransformPoint(seamTop));
    }

    float target = -1f;

    public bool IsOpen => (target < 0f ? openAmount : target) > 0.5f;

    public void Open() => SetTarget(1f, openSound);
    public void Close() => SetTarget(0f, closeSound);
    public void Toggle() { if (IsOpen) Close(); else Open(); }

    void SetTarget(float t, AudioClip clip)
    {
        if (Mathf.Approximately(target < 0f ? openAmount : target, t)) return;
        target = t;
        if (clip != null && Application.isPlaying) AudioSource.PlayClipAtPoint(clip, transform.position, volume);
    }

    void OnEnable() { target = -1f; Apply(); }

    void Update()
    {
        if (Application.isPlaying && target >= 0f)
            openAmount = Mathf.MoveTowards(openAmount, target, openSpeed / Mathf.Max(1f, openAngle) * Time.deltaTime);
        Apply();
    }

    void Apply()
    {
        // positive rotation about the hinge moves the left leaf's free edge this way:
        Vector3 swing = Vector3.Cross(hingeAxis, widthAxis);
        float side = Vector3.Dot(swing, frontAxis) >= 0f ? 1f : -1f;
        if (opensTowards == OpenWay.AwayFromCarvedSide) side = -side;
        float a = openAngle * openAmount * side;
        if (leftDoor != null) leftDoor.localRotation = Quaternion.AngleAxis(a, hingeAxis);
        if (rightDoor != null) rightDoor.localRotation = Quaternion.AngleAxis(-a, hingeAxis);
    }
}

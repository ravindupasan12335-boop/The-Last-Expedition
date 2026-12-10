using UnityEngine;

/// <summary>
/// Spins the rings and orb of the armillary-sphere artifact in real time (Assets/3d-mesh/temple/Artifact/Artifact.fbx).
/// Just place the artifact in a scene and press Play: this script attaches itself automatically.
/// (You can also add it by hand to the artifact's root to change the settings.)
///   Artifact_RingOuter - turns around the artifact's up axis
///   Artifact_RingInner - turns the other way around its side axis
///   Artifact_Core      - the orb, spins fast and bobs gently
/// "Up" is measured from the pedestal's base to the sphere's centre, so it is right however the FBX was converted.
/// Speed scales everything; Spinning (or SetSpinning / Toggle from another script or UnityEvent) starts and stops it smoothly.
/// </summary>
public class ArtifactSpin : MonoBehaviour
{
    public enum Axis { Up, Side, Forward }

    [System.Serializable]
    public class Part
    {
        public Transform target;
        public Axis axis = Axis.Up;
        [Tooltip("Degrees per second (negative = other way).")]
        public float degreesPerSecond = 36f;
    }

    public Part[] parts = new Part[0];
    [Tooltip("The pedestal (used to work out which way is up).")]
    public Transform pedestal;

    [Tooltip("Multiplies every part's speed. 0 = stopped.")]
    public float speed = 1f;
    [Tooltip("Seconds to speed up / slow down when switching on or off.")]
    [Min(0f)] public float rampTime = 1.5f;
    public bool spinning = true;

    [Header("Orb bob (optional)")]
    public Transform bobTarget;
    [Min(0f)] public float bobHeight = 0.03f;
    [Min(0.01f)] public float bobPeriod = 3f;

    float current;          // 0..1 ramp
    Vector3 bobStartLocal;

    void Reset()
    {
        parts = new[]
        {
            Make("Artifact_RingOuter", Axis.Up, 36f),
            Make("Artifact_RingInner", Axis.Side, -36f),
            Make("Artifact_Core", Axis.Up, -72f),
        };
        pedestal = Find("Artifact_Pedestal");
        bobTarget = Find("Artifact_Core");
    }

    Part Make(string name, Axis axis, float dps) => new Part { target = Find(name), axis = axis, degreesPerSecond = dps };

    Transform Find(string name)
    {
        foreach (Transform t in GetComponentsInChildren<Transform>(true))
            if (t.name == name || t.name.StartsWith(name)) return t;
        return null;
    }

    /// <summary>On Play, any artifact placed in the scene without this script gets it automatically.</summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AutoAttach()
    {
        SceneBoot.Every(AutoAttach);   // also for the map loaded from the main menu
        foreach (Transform t in FindObjectsByType<Transform>(FindObjectsInactive.Exclude))
        {
            if (!t.name.StartsWith("Artifact_RingOuter") || t.parent == null) continue;
            if (t.GetComponentInParent<ArtifactSpin>() != null) continue;
            t.parent.gameObject.AddComponent<ArtifactSpin>();
        }
    }

    void Awake()
    {
        if (parts == null || parts.Length == 0) Reset();
        // The FBX also carries the same spin as an animation clip; don't let an Animator fight this script.
        foreach (Animator a in GetComponentsInChildren<Animator>(true)) a.enabled = false;
        if (bobTarget != null) bobStartLocal = bobTarget.localPosition;
        current = spinning ? 1f : 0f;
    }

    public void SetSpinning(bool on) => spinning = on;
    public void Toggle() => spinning = !spinning;

    Vector3 SphereCentre()
    {
        foreach (Part p in parts) if (p != null && p.target != null) return p.target.position;
        return transform.position;
    }

    void Axes(out Vector3 up, out Vector3 side, out Vector3 fwd)
    {
        up = Vector3.up;
        if (pedestal != null)
        {
            Vector3 d = SphereCentre() - pedestal.position;
            if (d.sqrMagnitude > 1e-6f) up = d.normalized;
        }
        side = Vector3.ProjectOnPlane(transform.right, up);
        if (side.sqrMagnitude < 1e-6f) side = Vector3.ProjectOnPlane(transform.forward, up);
        side.Normalize();
        fwd = Vector3.Cross(side, up);
    }

    void Update()
    {
        float goal = spinning ? 1f : 0f;
        current = rampTime > 0f ? Mathf.MoveTowards(current, goal, Time.deltaTime / rampTime) : goal;
        float k = speed * Mathf.SmoothStep(0f, 1f, current);
        if (k == 0f) return;

        Axes(out Vector3 up, out Vector3 side, out Vector3 fwd);
        foreach (Part p in parts)
        {
            if (p == null || p.target == null) continue;
            Vector3 ax = p.axis == Axis.Up ? up : p.axis == Axis.Side ? side : fwd;
            p.target.rotation = Quaternion.AngleAxis(p.degreesPerSecond * k * Time.deltaTime, ax) * p.target.rotation;
        }

        if (bobTarget != null && bobHeight > 0f && bobTarget.parent != null)
        {
            Vector3 upLocal = bobTarget.parent.InverseTransformDirection(up);
            bobTarget.localPosition = bobStartLocal + upLocal * (Mathf.Sin(Time.time * Mathf.PI * 2f / bobPeriod) * bobHeight * current);
        }
    }
}

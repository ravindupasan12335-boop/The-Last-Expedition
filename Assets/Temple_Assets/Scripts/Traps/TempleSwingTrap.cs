using System.Linq;
using UnityEngine;

/// <summary>
/// Pendulum trap hanging from the ceiling (swinging hammer, spiked ball). The object's position is the hinge.
///   Arm    - chain + weight, swings back and forth.
///   Mount  - the ceiling hook, stays still.
/// Hitting the player takes 30% of their health and knocks them the way the weight is swinging
/// (see the Arm's TempleTrapHit). Chain Length makes the chain longer or shorter (the weight hangs at its end),
/// Chain Thickness makes the links thicker or thinner.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
public class TempleSwingTrap : MonoBehaviour, ITempleTrap
{
    public enum Axis { X, Z }

    [Header("Parts")]
    public Transform arm;
    public Transform weight;
    public Transform[] chainLinks;
    [SerializeField, HideInInspector] Vector3[] linkBaseScales;

    [Header("Swing")]
    [Tooltip("How far it swings to each side (degrees).")]
    [Range(5f, 85f)] public float swingAngle = 55f;
    [Tooltip("Seconds for one full swing (there and back).")]
    [Min(0.3f)] public float period = 2.4f;
    [Tooltip("Shifts the timing (0..1) so neighbouring swings aren't in step.")]
    [Range(0f, 1f)] public float phase = 0f;
    [Tooltip("Axis it swings around (it swings across the other one).")]
    public Axis swingAxis = Axis.X;

    [Header("Chain")]
    [Tooltip("Length of the chain, from the hinge down to the last link (metres). Links are added or removed and " +
             "the weight hangs at the end. 0 = as modelled.")]
    [Min(0f)] public float chainLength = 0f;
    [Tooltip("Thickness of the chain links (1 = as modelled).")]
    [Range(0.2f, 4f)] public float chainThickness = 1f;
    [SerializeField, HideInInspector] Vector3[] linkBasePositions;
    [SerializeField, HideInInspector] Vector3 weightBasePosition;
    [SerializeField, HideInInspector] bool chainCaptured;

    [Header("Sound (optional)")]
    [Tooltip("Plays every time the weight rushes through the bottom of its swing.")]
    public AudioClip swooshSound;
    [Tooltip("Loops all the time (creaking chain).")]
    public AudioClip chainLoop;
    [Range(0f, 1f)] public float volume = 1f;
    [Min(1f)] public float soundRange = 25f;

    Rigidbody body;
    AudioSource swooshSource;
    float lastAngle;
    bool dirty = true;
    bool running = true;
    float runStart = float.NegativeInfinity;    // when it was switched on (the swing builds up from hanging still)

    Vector3 AxisLocal => swingAxis == Axis.X ? Vector3.right : Vector3.forward;
    float Clock(float t) => float.IsNegativeInfinity(runStart) ? t : t - runStart;
    float Build(float t) => float.IsNegativeInfinity(runStart) ? 1f : Mathf.SmoothStep(0f, 1f, (t - runStart) / (period * 0.75f));
    float Angle(float t) => swingAngle * Build(t) * Mathf.Sin((Clock(t) / period + phase) * Mathf.PI * 2f);
    float AngularSpeed(float t) => swingAngle * Build(t) * Mathf.PI * 2f / period * Mathf.Cos((Clock(t) / period + phase) * Mathf.PI * 2f);

    public bool IsRunning => running;

    /// <summary>Off: hangs still (used by Hidden Trap). On: starts swinging, building up to its full swing.</summary>
    public void SetRunning(bool on)
    {
        if (on == running) return;
        running = on;
        if (on) { runStart = Time.time; lastAngle = 0f; }
    }

    /// <summary>Remembers the chain as modelled: link sizes and positions, where the weight hangs
    /// (used by the setup tool after building the trap; the links must be direct children of the Arm).</summary>
    public void CaptureChain()
    {
        if (chainLinks == null || arm == null) return;
        int n = chainLinks.Length;
        linkBaseScales = new Vector3[n];
        linkBasePositions = new Vector3[n];
        for (int i = 0; i < n; i++)
        {
            linkBaseScales[i] = chainLinks[i] != null ? chainLinks[i].localScale : Vector3.one;
            linkBasePositions[i] = chainLinks[i] != null ? arm.InverseTransformPoint(chainLinks[i].position) : Vector3.zero;
        }
        weightBasePosition = weight != null ? arm.InverseTransformPoint(weight.position) : Vector3.zero;
        chainCaptured = true;
    }

    /// <summary>Chain length as modelled (metres, hinge to last link).</summary>
    public float ModelledChainLength
    {
        get
        {
            if (!chainCaptured || linkBasePositions == null || linkBasePositions.Length == 0) return 0f;
            Vector3 last = linkBasePositions[linkBasePositions.Length - 1];
            return Vector3.Dot(last, ChainDirection());
        }
    }

    Vector3 ChainDirection()
    {
        int n = linkBasePositions.Length;
        Vector3 d = n > 1 ? linkBasePositions[n - 1] - linkBasePositions[0] : Vector3.zero;
        return d.sqrMagnitude > 1e-6f ? d.normalized : Vector3.down;
    }

    void OnValidate() => dirty = true;

    void OnEnable()
    {
        dirty = true;
        if (!Application.isPlaying || arm == null) return;
        body = arm.GetComponent<Rigidbody>();
        if (body == null) body = arm.gameObject.AddComponent<Rigidbody>();
        body.isKinematic = true;
        body.useGravity = false;
        body.interpolation = RigidbodyInterpolation.Interpolate;

        var hit = arm.GetComponent<TempleTrapHit>();
        if (hit != null) hit.pushDirection = Push;

        if (chainLoop != null) MakeSource(chainLoop, true).Play();
        if (swooshSound != null) swooshSource = MakeSource(swooshSound, false);
        lastAngle = Angle(Time.time);
    }

    AudioSource MakeSource(AudioClip clip, bool loop)
    {
        var host = weight != null ? weight.gameObject : arm.gameObject;
        var s = host.AddComponent<AudioSource>();
        s.clip = clip; s.loop = loop; s.spatialBlend = 1f; s.volume = volume; s.maxDistance = soundRange;
        s.rolloffMode = AudioRolloffMode.Linear; s.playOnAwake = false;
        return s;
    }

    void Update()
    {
        if (!Application.isPlaying && arm != null) arm.localRotation = Quaternion.identity; // hangs straight in the editor
        if (dirty) { dirty = false; ApplyChain(); }
    }

    const string ExtraLinkName = "Link+ ";

    // Lays the chain out at the chosen length (extra links are generated copies, not saved), sets the link
    // thickness and hangs the weight at the end of the chain.
    void ApplyChain()
    {
        if (arm == null || chainLinks == null || chainLinks.Length == 0 || chainLinks.Any(l => l == null)) return;
        int n = chainLinks.Length;
        if (!chainCaptured || linkBasePositions == null || linkBasePositions.Length != n || linkBaseScales == null || linkBaseScales.Length != n)
        {
            if (Application.isPlaying) return;
            CaptureChain();
        }

        // remove generated links from last time
        for (int i = arm.childCount - 1; i >= 0; i--)
        {
            Transform c = arm.GetChild(i);
            if (c.name.StartsWith(ExtraLinkName) && (c.gameObject.hideFlags & HideFlags.DontSave) != 0) DestroyImmediate(c.gameObject);
        }

        Vector3 first = linkBasePositions[0], last = linkBasePositions[n - 1];
        Vector3 dir = ChainDirection();
        float spacing = n > 1 ? Mathf.Max(0.01f, (last - first).magnitude / (n - 1)) : 0.1f;
        float modelled = ModelledChainLength;
        float target = chainLength > 0f ? chainLength : modelled;
        float span = Mathf.Max(0f, Vector3.Dot(last - first, dir) + (target - modelled));
        int count = Mathf.Max(1, Mathf.RoundToInt(span / spacing) + 1);
        float step = count > 1 ? span / (count - 1) : 0f;

        for (int k = 0; k < Mathf.Max(count, n); k++)
        {
            if (k >= count) { chainLinks[k].gameObject.SetActive(false); continue; } // chain shorter than modelled
            int src = k < n ? k : (n > 1 ? k % 2 : 0);                              // copies alternate like real links
            Transform link;
            if (k < n) { link = chainLinks[k]; link.gameObject.SetActive(true); }
            else
            {
                link = Instantiate(chainLinks[src].gameObject, arm).transform;
                link.name = ExtraLinkName + (k + 1);
                foreach (Transform t in link.GetComponentsInChildren<Transform>(true)) t.gameObject.hideFlags = HideFlags.DontSave;
                link.localRotation = chainLinks[src].localRotation;
            }
            link.position = arm.TransformPoint(first + dir * (step * k));
            Vector3 s = linkBaseScales[src];
            link.localScale = new Vector3(s.x * chainThickness, s.y, s.z * chainThickness);
        }

        if (weight != null) weight.position = arm.TransformPoint(weightBasePosition + (first + dir * span - last));
    }

    void FixedUpdate()
    {
        if (!Application.isPlaying || arm == null) return;
        if (TempleTrapHit.FarFromPlayer(arm.position)) return;   // swings by the clock: picks up in the right place
        float a = running ? Angle(Time.time) : 0f;
        Quaternion world = transform.rotation * Quaternion.AngleAxis(a, AxisLocal);
        if (body != null) body.MoveRotation(world); else arm.rotation = world;

        // through the bottom of the swing: swoosh
        if (swooshSource != null && Mathf.Sign(a) != Mathf.Sign(lastAngle)) swooshSource.Play();
        // Heavy whoosh + chain rattle (TempleAudio), timed so the loudest part of the whoosh lands exactly as the
        // weight rushes through the bottom. Where the swing is: angle = A sin(phase), speed = A w cos(phase).
        if (running)
        {
            float w = Mathf.PI * 2f / period;
            float c = AngularSpeed(Time.time) / w;
            float amplitude = Mathf.Sqrt(a * a + c * c);
            float phase = Mathf.Atan2(a, c);
            float toBottom = (phase > 0f ? Mathf.PI - phase : -phase) / w;    // seconds until it next passes the bottom
            TempleAudio.Swing(this, weight != null ? weight : arm, toBottom, amplitude, volume, soundRange);
        }
        lastAngle = a;
    }

    // Pushed the way the weight is moving.
    Vector3 Push(Vector3 playerPos)
    {
        Vector3 hinge = transform.position;
        Vector3 w = (weight != null ? weight.position : arm.position) - hinge;
        Vector3 axisWorld = transform.rotation * AxisLocal;
        Vector3 v = running ? Vector3.Cross(axisWorld, w) * AngularSpeed(Time.time) : Vector3.zero;
        v.y = 0f;
        Vector3 away = playerPos - (weight != null ? weight.position : arm.position); away.y = 0f;
        if (v.sqrMagnitude < 0.25f) return away;               // nearly still at the end of a swing
        return v.normalized + (away.sqrMagnitude > 1e-4f ? away.normalized * 0.3f : Vector3.zero);
    }

    void OnDrawGizmosSelected()
    {
        if (arm == null) return;
        Vector3 hinge = transform.position;
        Vector3 w = (weight != null ? weight.position : arm.position) - hinge;
        Gizmos.color = new Color(1f, 0.3f, 0.2f);
        Vector3 axisWorld = transform.rotation * AxisLocal;
        Vector3 prev = hinge + Quaternion.AngleAxis(-swingAngle, axisWorld) * w;
        for (int i = 1; i <= 24; i++)
        {
            Vector3 p = hinge + Quaternion.AngleAxis(Mathf.Lerp(-swingAngle, swingAngle, i / 24f), axisWorld) * w;
            Gizmos.DrawLine(prev, p);
            prev = p;
        }
    }
}

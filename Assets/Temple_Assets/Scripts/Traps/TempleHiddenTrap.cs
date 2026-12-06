using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>A trap that can be switched on and off by script (spinning traps, swinging traps, fire traps).</summary>
public interface ITempleTrap
{
    /// <summary>On: the trap works normally. Off: it stands still and harmless-looking (no movement, no fire).</summary>
    void SetRunning(bool on);
}

/// <summary>
/// Hidden trap: put it on any trap (spinning log / pillar, swinging hammer / spiked ball, lion fire wall).
/// In Play mode the trap waits switched off at its hiding spot (e.g. just outside the wall). When a pressure plate that
/// lists it is stepped on, it slides from the hiding spot to the place you put it in the scene, then starts working.
/// Place the trap where it should work; drag the yellow handle in the Scene view to set the hiding spot.
/// </summary>
[DisallowMultipleComponent]
public class TempleHiddenTrap : MonoBehaviour
{
    public enum Stage { Hidden, Coming, Working }

    [Header("Hiding spot")]
    [Tooltip("Where the trap waits until the plate is stepped on: an offset from where you placed it, in metres along the " +
             "trap's own axes (X = its right, Y = up, Z = its front), so it turns with the trap. Drag the yellow handle " +
             "in the Scene view to set it.")]
    public Vector3 hiddenOffset = new Vector3(-5f, 0f, 0f);
    [Tooltip("Also make the trap invisible while it waits (use it if the hiding spot can be seen from the room).")]
    public bool invisibleWhileHidden = false;

    [Header("Coming out")]
    [Tooltip("Wait after the plate is stepped on before this trap starts to move (seconds). Give each trap a different " +
             "value to make them come out one after another.")]
    [Min(0f)] public float revealDelay = 0f;
    [Tooltip("How long it takes to slide from the hiding spot to its place (seconds).")]
    [Min(0.05f)] public float moveDuration = 1.5f;
    [Tooltip("Speed over the slide: left = start, right = arrival. The default eases in and out.")]
    public AnimationCurve motion = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
    [Tooltip("Rumble while it slides, like heavy stone grinding (metres, 0 = smooth).")]
    [Range(0f, 0.05f)] public float shake = 0.01f;
    [Tooltip("Pause after arriving before it starts working (seconds).")]
    [Min(0f)] public float startAfterArriving = 0.3f;

    [Header("Sound (optional)")]
    [Tooltip("Loops while it slides out (stone grinding, chains).")]
    public AudioClip moveLoop;
    [Tooltip("Plays when it reaches its place (heavy clunk).")]
    public AudioClip arriveSound;
    [Range(0f, 1f)] public float volume = 1f;
    [Min(1f)] public float soundRange = 30f;

    public Stage CurrentStage { get; private set; } = Stage.Working;

    Vector3 home, hidden;       // world positions (Play mode)
    readonly List<Renderer> hiddenRenderers = new List<Renderer>();
    bool started;
    readonly List<(Rigidbody body, RigidbodyInterpolation interp)> bodies = new List<(Rigidbody, RigidbodyInterpolation)>();

    // Moves the whole trap, children with their own Rigidbody included.
    void MoveTo(Vector3 worldPos)
    {
        transform.position = worldPos;
        foreach (var (b, _) in bodies)
        {
            if (b == null) continue;
            b.position = b.transform.position;
            b.rotation = b.transform.rotation;
        }
    }

    /// <summary>World position of the hiding spot, for a trap standing at homeWorld.</summary>
    public Vector3 HiddenWorldPosition(Vector3 homeWorld) => homeWorld + transform.rotation * hiddenOffset;

    /// <summary>Sets the hiding spot from a world position (editor handle).</summary>
    public void SetHiddenWorldPosition(Vector3 homeWorld, Vector3 hiddenWorld)
    {
        hiddenOffset = Quaternion.Inverse(transform.rotation) * (hiddenWorld - homeWorld);
    }

    void Start()
    {
        if (started) return;
        started = true;
        home = transform.position;
        hidden = HiddenWorldPosition(home);
        foreach (var t in GetComponentsInChildren<ITempleTrap>(true)) t.SetRunning(false);

        // Moving parts with their own (kinematic, interpolated) Rigidbody, like a spinning trap's Mover, don't follow
        // their parent when it is moved: interpolation keeps putting them back where their body was. Switch it off
        // until the trap has arrived, and move the bodies along explicitly.
        bodies.Clear();
        foreach (var b in GetComponentsInChildren<Rigidbody>(true))
        {
            bodies.Add((b, b.interpolation));
            b.interpolation = RigidbodyInterpolation.None;
        }
        MoveTo(hidden);
        CurrentStage = Stage.Hidden;
        if (invisibleWhileHidden)
            foreach (var r in GetComponentsInChildren<Renderer>(true))
                if (r.enabled) { r.enabled = false; hiddenRenderers.Add(r); }
    }

    void Awake()
    {
        // switch the traps off right away, before their first physics step
        foreach (var t in GetComponentsInChildren<ITempleTrap>(true)) t.SetRunning(false);
    }

    /// <summary>Slide out to its place and start working (called by the pressure plate). Only works once.</summary>
    public void Reveal()
    {
        if (!Application.isPlaying) return;
        if (!started) Start();
        if (CurrentStage != Stage.Hidden || !isActiveAndEnabled) return;
        CurrentStage = Stage.Coming;
        StartCoroutine(RevealRoutine());
    }

    IEnumerator RevealRoutine()
    {
        if (revealDelay > 0f) yield return new WaitForSeconds(revealDelay);

        foreach (var r in hiddenRenderers) if (r != null) r.enabled = true;
        hiddenRenderers.Clear();

        AudioSource loop = null;
        if (moveLoop != null)
        {
            loop = gameObject.AddComponent<AudioSource>();
            loop.clip = moveLoop; loop.loop = true; loop.spatialBlend = 1f; loop.volume = volume;
            loop.maxDistance = soundRange; loop.rolloffMode = AudioRolloffMode.Linear; loop.playOnAwake = false;
            loop.Play();
        }

        float t = 0f;
        while (t < 1f)
        {
            t = Mathf.Min(1f, t + Time.deltaTime / moveDuration);
            Vector3 p = Vector3.LerpUnclamped(hidden, home, motion != null ? motion.Evaluate(t) : t);
            if (shake > 0f && t < 1f) p += Random.insideUnitSphere * shake;
            MoveTo(p);
            yield return null;
        }
        MoveTo(home);

        if (loop != null) Destroy(loop);
        if (arriveSound != null) AudioSource.PlayClipAtPoint(arriveSound, transform.position, volume);
        foreach (var (b, interp) in bodies) if (b != null) b.interpolation = interp;
        bodies.Clear();

        if (startAfterArriving > 0f) yield return new WaitForSeconds(startAfterArriving);
        foreach (var trap in GetComponentsInChildren<ITempleTrap>(true)) trap.SetRunning(true);
        CurrentStage = Stage.Working;
    }

    void OnDrawGizmosSelected()
    {
        if (Application.isPlaying && CurrentStage != Stage.Working) return;
        Vector3 home = transform.position, hidden = HiddenWorldPosition(home), d = hidden - home;
        Gizmos.color = new Color(1f, 0.85f, 0.2f, 0.9f);
        Gizmos.DrawLine(home, hidden);
        bool any = false;
        Bounds b = default;
        foreach (var r in GetComponentsInChildren<Renderer>())
        {
            if (r is ParticleSystemRenderer) continue;
            if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
        }
        if (any) Gizmos.DrawWireCube(b.center + d, b.size);
        else Gizmos.DrawWireSphere(hidden, 0.3f);
    }
}

using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Spinning spiked trap that travels along a path you lay out (spiked log, spiked pillar).
///   Path    - its child points (Point 1, Point 2, ...) are the route. Move them, add more (Inspector button
///             "Add Path Point"), the trap visits them in order.
///   Mover   - the whole trap, slides from point to point at a constant speed.
///   Spinner - the spiked part, keeps spinning while it moves.
/// Hitting the player takes 25% of their health and knocks them away (see the Mover's TempleTrapHit).
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
public class TempleSpinningTrap : MonoBehaviour, ITempleTrap
{
    public enum PathMode { PingPong, Loop, Once }

    [Header("Parts")]
    public Transform pathRoot;
    public Transform mover;
    public Transform spinner;

    [Header("Path")]
    [Tooltip("PingPong: back and forth. Loop: last point back to the first. Once: stops at the last point.")]
    public PathMode pathMode = PathMode.PingPong;
    [Tooltip("Travel speed (metres per second).")]
    [Min(0f)] public float moveSpeed = 2f;
    [Tooltip("Pause at each point (seconds).")]
    [Min(0f)] public float waitAtPoints = 0.4f;
    [Tooltip("Wait before it starts moving (seconds), to offset several traps.")]
    [Min(0f)] public float startDelay = 0f;

    [Header("Spin")]
    [Tooltip("Spin speed (degrees per second, negative = other way).")]
    public float spinSpeed = 360f;

    [Header("Sound (optional)")]
    [Tooltip("Loops while the trap spins (whirring blades).")]
    public AudioClip spinLoop;
    [Tooltip("Loops while it travels (grinding / rolling).")]
    public AudioClip moveLoop;
    [Tooltip("Plays when it reaches a point (clunk).")]
    public AudioClip arriveSound;
    [Range(0f, 1f)] public float volume = 1f;
    [Min(1f)] public float soundRange = 25f;

    readonly List<Transform> points = new List<Transform>();
    int target = 1, dir = 1;
    float waitUntil;
    bool finished;
    Rigidbody body;
    AudioSource spinSource, moveSource;
    Vector3 velocity;
    bool running = true;

    public bool IsRunning => running;

    /// <summary>Off: stands still at its first point, not spinning (used by Hidden Trap). On: starts from there.</summary>
    public void SetRunning(bool on)
    {
        if (on == running) return;
        running = on;
        velocity = Vector3.zero;
        if (on && Application.isPlaying)
        {
            Gather();
            target = points.Count > 1 ? 1 : 0; dir = 1; finished = false;
            waitUntil = Time.time + startDelay;
        }
    }

    public IReadOnlyList<Transform> Points { get { Gather(); return points; } }

    void Gather()
    {
        points.Clear();
        if (pathRoot == null) return;
        foreach (Transform p in pathRoot) points.Add(p);
    }

    void OnEnable()
    {
        Gather();
        if (mover != null && points.Count > 0) mover.position = points[0].position;
        target = points.Count > 1 ? 1 : 0; dir = 1; finished = false;
        waitUntil = Application.isPlaying ? Time.time + startDelay : 0f;
        if (!Application.isPlaying || mover == null) return;

        body = mover.GetComponent<Rigidbody>();
        if (body == null) body = mover.gameObject.AddComponent<Rigidbody>();
        body.isKinematic = true;
        body.useGravity = false;
        body.interpolation = RigidbodyInterpolation.Interpolate;

        var hit = mover.GetComponent<TempleTrapHit>();
        if (hit != null) hit.pushDirection = Push;

        spinSource = Loop(spinLoop);
        moveSource = Loop(moveLoop);
    }

    AudioSource Loop(AudioClip clip)
    {
        if (clip == null || mover == null) return null;
        var s = mover.gameObject.AddComponent<AudioSource>();
        s.clip = clip; s.loop = true; s.spatialBlend = 1f; s.volume = volume; s.maxDistance = soundRange;
        s.rolloffMode = AudioRolloffMode.Linear; s.playOnAwake = false;
        s.Play();
        return s;
    }

    void Update()
    {
        if (!Application.isPlaying)
        {
            // editor: sit on the first point
            Gather();
            if (mover != null && points.Count > 0) mover.position = points[0].position;
            return;
        }
        // sounds given after OnEnable (TempleAudio fills them in when the scene has loaded)
        if (spinSource == null && spinLoop != null) spinSource = Loop(spinLoop);
        if (moveSource == null && moveLoop != null) moveSource = Loop(moveLoop);
        bool far = mover != null && TempleTrapHit.FarFromPlayer(mover.position);   // nobody near: no spin loop or blade turning
        if (spinSource != null)
        {
            if (running && !far && !spinSource.isPlaying) spinSource.Play();
            else if ((!running || far) && spinSource.isPlaying) spinSource.Pause();
        }
        if (!running || far) return;
        if (spinner != null) spinner.Rotate(0f, spinSpeed * Time.deltaTime, 0f, Space.Self);
    }

    void FixedUpdate()
    {
        if (!Application.isPlaying || mover == null) return;
        if (TempleTrapHit.FarFromPlayer(mover.position)) { velocity = Vector3.zero; if (moveSource != null && moveSource.isPlaying) moveSource.Pause(); return; }
        Gather();
        velocity = Vector3.zero;
        if (!running || points.Count < 2 || finished || Time.time < waitUntil)
        {
            if (moveSource != null && moveSource.isPlaying) moveSource.Pause();
            return;
        }
        if (moveSource != null && !moveSource.isPlaying) moveSource.UnPause();

        target = Mathf.Clamp(target, 0, points.Count - 1);
        Vector3 from = body != null ? body.position : mover.position;
        Vector3 to = points[target].position;
        Vector3 next = Vector3.MoveTowards(from, to, moveSpeed * Time.fixedDeltaTime); // constant speed
        velocity = (next - from) / Time.fixedDeltaTime;
        if (body != null) body.MovePosition(next); else mover.position = next;

        if ((next - to).sqrMagnitude < 1e-6f) Arrived();
    }

    void Arrived()
    {
        if (arriveSound != null) AudioSource.PlayClipAtPoint(arriveSound, mover.position, volume);
        waitUntil = Time.time + waitAtPoints;
        int n = points.Count;
        switch (pathMode)
        {
            case PathMode.Loop: target = (target + 1) % n; break;
            case PathMode.Once: if (target >= n - 1) finished = true; else target++; break;
            default:
                if (target + dir >= n || target + dir < 0) dir = -dir;
                target += dir;
                break;
        }
    }

    // Pushed away from the spinning axis, and along the way the trap is travelling.
    Vector3 Push(Vector3 playerPos)
    {
        Vector3 axis = spinner != null ? spinner.position : mover.position;
        Vector3 away = playerPos - axis; away.y = 0f;
        Vector3 travel = velocity; travel.y = 0f;
        if (away.sqrMagnitude > 1e-4f) away.Normalize();
        if (travel.sqrMagnitude > 1e-4f) travel.Normalize();
        return away + travel * 0.5f;
    }

    void OnDrawGizmos()
    {
        Gather();
        if (points.Count == 0) return;
        Gizmos.color = new Color(1f, 0.45f, 0.1f);
        for (int i = 0; i < points.Count; i++)
        {
            Gizmos.DrawWireSphere(points[i].position, 0.2f);
            if (i + 1 < points.Count) Gizmos.DrawLine(points[i].position, points[i + 1].position);
        }
        if (pathMode == PathMode.Loop && points.Count > 2) Gizmos.DrawLine(points[points.Count - 1].position, points[0].position);
    }
}

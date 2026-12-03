using UnityEngine;

/// <summary>
/// Moves one part of a booby trap. Put it on the object that should move; it moves relative to where it starts.
///   Pendulum - swings back and forth around Axis (spiked ball, swinging hammer). Put it on an object whose
///              position is the hinge point.
///   Spin     - turns around Axis at a steady speed (spinning column, blade bars).
///   Piston   - waits retracted, shoots out along Axis by Distance, holds, pulls back (floor spikes, crushers).
///   Blink    - switches its renderers and colliders on and off (laser beams).
/// Phase (0..1) shifts the timing so several traps of the same kind don't move in sync.
/// </summary>
public class TrapMotion : MonoBehaviour
{
    public enum Mode { Pendulum, Spin, Piston, Blink }

    public Mode mode = Mode.Pendulum;
    [Tooltip("Local axis to swing / spin / move along.")]
    public Vector3 axis = Vector3.right;

    [Header("Pendulum")]
    [Tooltip("Largest swing angle each side, in degrees.")]
    public float swingAngle = 55f;

    [Header("Spin")]
    [Tooltip("Degrees per second (negative = other way).")]
    public float spinSpeed = 180f;

    [Header("Piston")]
    [Tooltip("How far it moves out along Axis.")]
    public float distance = 0.5f;
    [Tooltip("Fraction of the cycle spent out (dangerous).")]
    [Range(0.05f, 0.9f)] public float outFraction = 0.35f;
    [Tooltip("Fraction of the cycle spent moving (out + back).")]
    [Range(0.02f, 0.5f)] public float moveFraction = 0.1f;

    [Header("Blink")]
    [Tooltip("Fraction of the cycle it is on (dangerous).")]
    [Range(0.05f, 0.95f)] public float onFraction = 0.5f;

    [Header("Timing")]
    [Tooltip("Seconds for one full cycle (swing there and back / out and back / on and off).")]
    [Min(0.1f)] public float period = 2.5f;
    [Range(0f, 1f)] public float phase = 0f;

    Vector3 startPos;
    Quaternion startRot;
    Renderer[] renderers;
    Collider[] colliders;
    bool blinkOn = true;

    void Awake()
    {
        startPos = transform.localPosition;
        startRot = transform.localRotation;
        renderers = GetComponentsInChildren<Renderer>(true);
        colliders = GetComponentsInChildren<Collider>(true);
    }

    float Cycle => Mathf.Repeat(Time.time / period + phase, 1f);

    void Update()
    {
        Vector3 ax = axis.sqrMagnitude > 0f ? axis.normalized : Vector3.right;
        switch (mode)
        {
            case Mode.Pendulum:
                float a = swingAngle * Mathf.Sin(Cycle * Mathf.PI * 2f);
                transform.localRotation = startRot * Quaternion.AngleAxis(a, ax);
                break;

            case Mode.Spin:
                transform.localRotation *= Quaternion.AngleAxis(spinSpeed * Time.deltaTime, ax);
                break;

            case Mode.Piston:
                transform.localPosition = startPos + startRot * ax * (distance * PistonAmount(Cycle));
                break;

            case Mode.Blink:
                bool on = Cycle < onFraction;
                if (on != blinkOn)
                {
                    blinkOn = on;
                    foreach (Renderer r in renderers) if (r) r.enabled = on;
                    foreach (Collider c in colliders) if (c) c.enabled = on;
                }
                break;
        }
    }

    /// <summary>0 = retracted, 1 = fully out. Fast out, hold, fast back, wait.</summary>
    float PistonAmount(float t)
    {
        float m = moveFraction * 0.5f;
        if (t < m) return t / m;                              // shooting out
        if (t < m + outFraction) return 1f;                   // holding out
        if (t < 2f * m + outFraction) return 1f - (t - m - outFraction) / m; // pulling back
        return 0f;                                            // waiting
    }
}

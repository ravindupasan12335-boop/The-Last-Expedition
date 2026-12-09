using UnityEngine;

/// <summary>
/// Added to a tree by WoodChopFX when it starts to fall (you never add this yourself).
/// Leaves shake off the canopy at the start, keep coming off while it swings down (more the faster it moves),
/// and burst out in a big shower when the canopy hits the ground. Then it removes itself.
/// </summary>
[DisallowMultipleComponent]
public class FallingTreeLeaves : MonoBehaviour
{
    Vector3 localCanopy;      // canopy centre in the tree's own space, so it follows the tree as it falls
    float radius;
    Color leafColor;
    Vector3 lastPos;
    Vector3 velocity;
    float startTime, trickle, landedTime = -1f, maxSpeed;
    bool started;

    const float StartBurstPerMetre = 14f;   // leaves shaken off when it starts to go (per metre of canopy radius)
    const float FallingPerSecond = 22f;     // while swinging down at full speed
    const float ImpactPerMetre = 34f;       // the shower when the canopy hits the ground
    const float GiveUpAfter = 8f;           // never landed (fell off a cliff, got removed...): stop anyway

    public void Begin(Vector3 canopyCentre, float canopyRadius, Color leaves)
    {
        localCanopy = transform.InverseTransformPoint(canopyCentre);
        radius = canopyRadius;
        leafColor = leaves;
        lastPos = canopyCentre;
        velocity = Vector3.zero;
        startTime = Time.time;
        landedTime = -1f;
        maxSpeed = 0f;
        trickle = 0f;
        started = true;
        WoodChopFX.Leaves(canopyCentre, radius, leafColor, Mathf.RoundToInt(StartBurstPerMetre * radius), Vector3.zero, 0.25f);
    }

    void Update()
    {
        if (!started) return;
        if (landedTime >= 0f)
        {
            if (Time.time - landedTime > 0.5f) Destroy(this);
            return;
        }

        float dt = Mathf.Max(Time.deltaTime, 1e-4f);
        Vector3 pos = transform.TransformPoint(localCanopy);
        Vector3 v = (pos - lastPos) / dt;
        velocity = Vector3.Lerp(velocity, v, 0.5f);
        lastPos = pos;
        float speed = velocity.magnitude;
        maxSpeed = Mathf.Max(maxSpeed, speed);

        // Leaves torn off by the air while it swings down
        trickle += FallingPerSecond * Mathf.Clamp01(speed / 6f) * Mathf.Clamp(radius / 2f, 0.5f, 1.5f) * dt;
        int n = Mathf.FloorToInt(trickle);
        if (n > 0)
        {
            trickle -= n;
            WoodChopFX.Leaves(pos, radius, leafColor, n, velocity, 0f);
        }

        // Landed: the canopy reached the ground, or it was falling fast and suddenly stopped
        bool nearGround = GroundBelow(pos, out float groundY) && pos.y - groundY < radius * 0.55f && velocity.y < -0.5f;
        bool stopped = maxSpeed > 3f && speed < maxSpeed * 0.3f;
        bool tooLong = Time.time - startTime > GiveUpAfter;
        if (nearGround || stopped || tooLong)
        {
            if (!tooLong)
            {
                Vector3 at = nearGround ? new Vector3(pos.x, Mathf.Max(groundY + radius * 0.35f, pos.y), pos.z) : pos;
                WoodChopFX.Leaves(at, radius * 1.1f, leafColor, Mathf.RoundToInt(ImpactPerMetre * radius), velocity * 0.15f, 1f);
            }
            landedTime = Time.time;
        }
    }

    // The ground under the canopy (not this tree, not triggers)
    bool GroundBelow(Vector3 pos, out float y)
    {
        y = 0f;
        var hits = Physics.RaycastAll(pos + Vector3.up * 1f, Vector3.down, 60f, ~(1 << 2), QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        foreach (var h in hits)
        {
            if (h.transform.IsChildOf(transform)) continue;
            if (h.rigidbody != null && !h.rigidbody.isKinematic) continue; // loose things (logs, coconuts)
            if (h.distance < best) { best = h.distance; y = h.point.y; }
        }
        return best < float.MaxValue;
    }
}

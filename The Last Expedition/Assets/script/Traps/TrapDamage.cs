using UnityEngine;

/// <summary>
/// Hurts the player (SurvivalStats health) when they touch one of this trap's trigger colliders, and knocks them back.
/// Put it on the trap's root next to a kinematic Rigidbody; the dangerous parts get trigger colliders.
/// Parts switched off by TrapMotion (lasers off, spikes retracted under the floor) can't hit.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class TrapDamage : MonoBehaviour
{
    public enum Kind { Physical, Fire, Electric, Poison }
    [Tooltip("Fire / Electric / Poison: the hit also leaves that effect for Effect Seconds (HUD icon, health keeps dropping).")]
    public Kind kind = Kind.Physical;
    [Min(0f)] public float effectSeconds = 3f;
    [Tooltip("Health taken per hit.")]
    [Min(0f)] public float damage = 20f;
    [Tooltip("Seconds before this trap can hurt the player again.")]
    [Min(0f)] public float hitCooldown = 1f;
    [Tooltip("Push away from the trap on hit (0 = none).")]
    [Min(0f)] public float knockback = 6f;

    float nextHit;

    void Reset()
    {
        var rb = GetComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.useGravity = false;
    }

    void Awake()
    {
        var rb = GetComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.useGravity = false;
    }

    void OnTriggerEnter(Collider other) => TryHit(other);
    void OnTriggerStay(Collider other) => TryHit(other);

    void TryHit(Collider other)
    {
        if (Time.time < nextHit) return;
        var player = other.GetComponentInParent<Cube_Player_Movement>();
        if (player == null) return;

        SurvivalStats stats = SurvivalStats.Instance != null ? SurvivalStats.Instance
                                                             : player.GetComponentInParent<SurvivalStats>();
        if (stats == null) stats = FindAnyObjectByType<SurvivalStats>();
        if (stats == null || stats.IsDead) return;

        nextHit = Time.time + hitCooldown;
        stats.Damage(damage);
        if (kind == Kind.Fire) stats.Burn(effectSeconds);
        else if (kind == Kind.Electric) stats.Shock(effectSeconds);
        else if (kind == Kind.Poison) stats.Poison(effectSeconds);

        if (knockback > 0f)
        {
            Rigidbody body = other.attachedRigidbody != null ? other.attachedRigidbody : player.GetComponentInParent<Rigidbody>();
            if (body != null && !body.isKinematic)
            {
                Vector3 away = player.transform.position - transform.position;
                away.y = 0f;
                if (away.sqrMagnitude < 0.0001f) away = -player.transform.forward;
                body.AddForce((away.normalized + Vector3.up * 0.3f) * knockback, ForceMode.VelocityChange);
            }
        }
    }
}

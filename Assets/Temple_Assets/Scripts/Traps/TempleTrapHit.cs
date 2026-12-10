using UnityEngine;

/// <summary>
/// What happens when a temple trap touches the player: takes a share of their max health (or kills them
/// outright) and shoves them away, with a hit sound. Put it on the trap object that has the Rigidbody (or the
/// trigger collider); the trap's dangerous parts carry trigger colliders.
/// After a hit the trap can't hurt again for "Cooldown" seconds, but it keeps pushing the player out of it,
/// so you can't walk through a spinning or swinging trap.
/// </summary>
public class TempleTrapHit : MonoBehaviour
{
    [Header("Damage")]
    [Tooltip("Kill the player instantly (spike pits).")]
    public bool instantKill = false;
    [Tooltip("Share of the player's MAX health taken per hit (%).")]
    [Range(0f, 100f)] public float damagePercent = 25f;
    [Tooltip("Seconds before this trap can hurt the player again.")]
    [Min(0f)] public float cooldown = 0.8f;

    [Header("Push")]
    [Tooltip("How hard the player is shoved away (metres per second).")]
    [Min(0f)] public float knockback = 7f;
    [Tooltip("How much the shove lifts the player (metres per second).")]
    [Min(0f)] public float knockUp = 2.5f;

    [Header("Sound")]
    [Tooltip("One of these plays (at random) when the trap hits the player.")]
    public AudioClip[] hitSounds;
    [Tooltip("Plays when this trap kills the player.")]
    public AudioClip killSound;
    [Range(0f, 1f)] public float volume = 1f;

    /// <summary>Set by the trap: which way a player at this position gets pushed (horizontal).</summary>
    public System.Func<Vector3, Vector3> pushDirection;

    float nextHit;

    void OnTriggerEnter(Collider other) => Touch(other);
    void OnTriggerStay(Collider other) => Touch(other);

    /// <summary>
    /// The player (camera) is far from this trap: moving traps pause (nobody can see or hear them) so their kinematic
    /// bodies sleep and stop sending trigger events against the temple walls every physics step.
    /// </summary>
    public static bool FarFromPlayer(Vector3 p, float range = 80f)
    {
        Camera cam = Camera.main;
        return cam != null && (cam.transform.position - p).sqrMagnitude > range * range;
    }

    void Touch(Collider other)
    {
        if (other.attachedRigidbody == null) return;   // walls / floors (the player always has a Rigidbody)
        var player = other.GetComponentInParent<Cube_Player_Movement>();
        if (player == null) return;
        SurvivalStats stats = StatsOf(player);
        if (stats != null && stats.IsDead) return;

        Vector3 dir = Direction(player.transform.position);

        if (Time.time < nextHit)
        {
            // still overlapping after a hit: keep pushing out, no more damage
            if (!instantKill && knockback > 0f) player.ApplyKnockback(dir * knockback * 0.6f, 0f, 0.15f);
            return;
        }
        nextHit = Time.time + cooldown;

        if (instantKill)
        {
            if (stats != null) stats.Damage(stats.maxHealth * 10f);
            Play(killSound != null ? killSound : RandomHit(), player.transform.position);
            return;
        }

        if (stats != null) stats.Damage(stats.maxHealth * damagePercent / 100f);
        if (knockback > 0f || knockUp > 0f) player.ApplyKnockback(dir * knockback, knockUp, 0.35f);
        Play(RandomHit(), player.transform.position);
    }

    /// <summary>The player's health (shared by all temple traps).</summary>
    public static SurvivalStats StatsOf(Cube_Player_Movement player)
    {
        if (SurvivalStats.Instance != null) return SurvivalStats.Instance;
        SurvivalStats s = player != null ? player.GetComponentInParent<SurvivalStats>() : null;
        return s != null ? s : FindAnyObjectByType<SurvivalStats>();
    }

    Vector3 Direction(Vector3 playerPos)
    {
        Vector3 d = pushDirection != null ? pushDirection(playerPos) : playerPos - transform.position;
        d.y = 0f;
        if (d.sqrMagnitude < 1e-4f) { d = playerPos - transform.position; d.y = 0f; }
        if (d.sqrMagnitude < 1e-4f) d = transform.forward;
        return d.normalized;
    }

    AudioClip RandomHit() => hitSounds != null && hitSounds.Length > 0 ? hitSounds[Random.Range(0, hitSounds.Length)] : null;

    void Play(AudioClip clip, Vector3 at)
    {
        if (clip != null) AudioSource.PlayClipAtPoint(clip, at, volume);
    }
}

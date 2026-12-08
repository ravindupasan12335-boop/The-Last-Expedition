using UnityEngine;

/// <summary>
/// Fall damage for the player (added automatically by Cube_Player_Movement).
/// The fall height comes from the fastest downward speed reached in the air (so teleports never hurt):
///   up to Safe Fall Height          nothing (normal jumps, small ledges)
///   Safe .. Deadly Fall Height      health lost grows from 0 up to the whole health bar
/// Landing in deep water (swimming) never hurts. Plus the shared red "Damage" screen flash (PlayerVignette).
/// </summary>
[DisallowMultipleComponent]
public class PlayerFallDamage : MonoBehaviour
{
    [Tooltip("Falls up to this many metres do no damage.")]
    [Min(0f)] public float safeFallHeight = 4f;
    [Tooltip("A fall from this many metres (or more) takes the whole health bar.")]
    [Min(0.5f)] public float deadlyFallHeight = 18f;
    [Tooltip("Style name in Resources/PlayerVignetteSettings.")]
    public string vignetteStyle = "Damage";
    public AudioClip landHurtSound;
    [Range(0f, 1f)] public float volume = 0.8f;
    [Tooltip("No fall damage for this many seconds after the scene starts (spawning above the ground).")]
    [Min(0f)] public float graceAtStart = 3f;

    /// <summary>Height of the last fall that hurt (metres), for testing.</summary>
    public float LastFallHeight { get; private set; }

    Cube_Player_Movement player;
    PlayerSwimming swimming;
    Rigidbody rb;
    float peakDownSpeed;
    bool wasGrounded = true;

    void Awake()
    {
        player = GetComponent<Cube_Player_Movement>();
        swimming = GetComponent<PlayerSwimming>();
        rb = GetComponent<Rigidbody>();
        if (rb == null) rb = GetComponentInParent<Rigidbody>();
    }

    void FixedUpdate()
    {
        if (player == null || rb == null) return;
        if (swimming == null) swimming = GetComponent<PlayerSwimming>();
        bool grounded = player.IsGrounded;
        bool inWater = swimming != null && (swimming.IsSwimming || swimming.IsUnderwater);

        if (inWater || rb.isKinematic) { peakDownSpeed = 0f; wasGrounded = grounded; return; }

        if (!grounded) peakDownSpeed = Mathf.Max(peakDownSpeed, -rb.linearVelocity.y);
        else if (!wasGrounded) Land();
        if (grounded) peakDownSpeed = 0f;
        wasGrounded = grounded;
    }

    void Land()
    {
        float g = Mathf.Max(0.1f, -Physics.gravity.y);
        float height = peakDownSpeed * peakDownSpeed / (2f * g);
        peakDownSpeed = 0f;
        if (height <= safeFallHeight || Time.timeSinceLevelLoad < graceAtStart) return;

        SurvivalStats stats = SurvivalStats.Instance;
        float max = stats != null ? stats.maxHealth : 100f;
        float k = Mathf.Clamp01((height - safeFallHeight) / Mathf.Max(0.1f, deadlyFallHeight - safeFallHeight));
        float damage = Mathf.Max(1f, k * max);
        LastFallHeight = height;
        if (stats != null) stats.Damage(damage);
        PlayerVignette.Play(vignetteStyle);
        if (landHurtSound != null) AudioSource.PlayClipAtPoint(landHurtSound, transform.position, volume);
        if (stats == null || !stats.IsDead)
            BuildingPlacer.ShowMessage(k > 0.5f ? "That was a bad fall!" : "Ouch! You hurt yourself in the fall", 2f);
    }
}

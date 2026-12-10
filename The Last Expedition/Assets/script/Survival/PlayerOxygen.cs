using UnityEngine;

/// <summary>
/// Breath under water (added automatically by Cube_Player_Movement).
///   Head under the surface (sea, pond, river, swamp)  the oxygen bar drains over Seconds Of Air
///   Head above the water                             it refills over Refill Seconds
///   Bar empty                                        drowning: health drops (Drown Damage Per Second) with a dark
///                                                    screen-edge pulse (PlayerVignette "Drowning") until you surface
/// The HUD shows an oxygen pop-up icon (next to the poison / fire / electricity ones, PlayerHUDBridge) while you are
/// in the water or the bar isn't full yet; its ring = the air left.
/// </summary>
[DisallowMultipleComponent]
public class PlayerOxygen : MonoBehaviour
{
    [Tooltip("Seconds you can stay under water on a full breath.")]
    [Min(1f)] public float secondsOfAir = 45f;   // balance spec: -2.2 / sec underwater
    [Tooltip("Seconds for an empty bar to refill once your head is out of the water.")]
    [Min(0.1f)] public float refillSeconds = 6.7f;   // spec: +15 / sec on surfacing
    [Tooltip("Health lost per second while the bar is empty and you are still under water.")]
    [Min(0f)] public float drownDamagePerSecond = 10f;   // spec: -10 HP / sec
    [Tooltip("Warn when this much air is left (0-1).")]
    [Range(0f, 1f)] public float warnAt = 0.3f;
    [Tooltip("Style name in Resources/PlayerVignetteSettings.")]
    public string vignetteStyle = "Drowning";
    public AudioClip gaspSound;
    [Range(0f, 1f)] public float volume = 0.8f;

    [Header("Now (change live to test)")]
    [Range(0f, 1f)] public float oxygen = 1f;

    public static PlayerOxygen Instance { get; private set; }
    /// <summary>The head (camera) is under the water surface.</summary>
    public bool HeadUnderwater { get; private set; }
    public bool InWater { get; private set; }
    public bool IsDrowning => HeadUnderwater && oxygen <= 0f;
    /// <summary>Show the HUD oxygen pop-up.</summary>
    public bool ShowOnHud => InWater || HeadUnderwater || oxygen < 0.999f;

    PlayerSwimming swimming;
    bool warned, drownWarned;
    float nextPulse;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => Instance = null;

    void Awake()
    {
        Instance = this;
        swimming = GetComponent<PlayerSwimming>();
    }

    void OnDestroy() { if (Instance == this) Instance = null; }

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        if (swimming == null) swimming = GetComponent<PlayerSwimming>();

        Camera cam = Camera.main;
        Vector3 head = cam != null ? cam.transform.position : transform.position + Vector3.up * 1.6f;
        HeadUnderwater = PlayerSwimming.TryGetSurface(head, out float surface) && head.y < surface - 0.02f;
        InWater = HeadUnderwater || (swimming != null && (swimming.IsSwimming || swimming.InWater));

        SurvivalStats stats = SurvivalStats.Instance;
        bool dead = stats != null && stats.IsDead;

        if (HeadUnderwater && !dead)
        {
            oxygen = Mathf.Max(0f, oxygen - dt / secondsOfAir);
            if (!warned && oxygen <= warnAt && oxygen > 0f)
            {
                warned = true;
                BuildingPlacer.ShowMessage("Running out of air! Swim up (Space)", 2f);
            }
            if (oxygen <= 0f)
            {
                if (stats != null) stats.Damage(drownDamagePerSecond * dt);
                if (!drownWarned) { drownWarned = true; BuildingPlacer.ShowMessage("You're drowning! Swim up (Space)", 2.5f); }
                if (Time.time >= nextPulse) { nextPulse = Time.time + 1.1f; PlayerVignette.Play(vignetteStyle); }
            }
        }
        else
        {
            if (drownWarned && gaspSound != null) AudioSource.PlayClipAtPoint(gaspSound, head, volume);   // first breath
            oxygen = Mathf.Min(1f, oxygen + dt / refillSeconds);
            if (oxygen > warnAt) warned = false;
            drownWarned = false;
        }
    }
}

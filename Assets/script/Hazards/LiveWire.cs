using UnityEngine;

/// <summary>
/// A live wire: its bare ends spark, and touching one electrocutes the player.
///
///   Power     dead until the generator is started (RadioQuest.GeneratorStarted), then live for good.
///             Untick "Needs Generator" for a wire that is always live.
///   Ends      each end Transform (made by Tools > The Last Expedition > Hazards > Make Selected Wires Live) holds
///             the spark ParticleSystem and a small flickering Light. Move the end objects to adjust them.
///   Touch     when the player's collider comes within Touch Radius of a live end:
///               SurvivalStats.Shock (health drops for a few seconds + the HUD electricity icon),
///               an instant hit, the shared "Electric" vignette flash (PlayerVignette), a burst of sparks and a zap sound.
///             Then nothing again for Cooldown seconds, so standing in it keeps zapping at that pace.
/// </summary>
public class LiveWire : MonoBehaviour
{
    [Tooltip("The bare ends. Each one sparks and shocks.")]
    public Transform[] ends = new Transform[0];
    [Tooltip("Live only after the radio-quest generator is started.")]
    public bool needsGenerator = true;

    [Header("Shock")]
    [Tooltip("Distance from an end (metres) at which the player's collider gets shocked.")]
    [Min(0.05f)] public float touchRadius = 0.35f;
    [Tooltip("Health lost at once on touch.")]
    [Min(0f)] public float hitDamage = 8f;
    [Tooltip("Seconds of 'Electrocuted' (health keeps dropping, HUD icon). See SurvivalStats > Electrocuted.")]
    [Min(0f)] public float shockSeconds = 3f;
    [Tooltip("Seconds before the same wire can shock again.")]
    [Min(0.1f)] public float cooldown = 1.5f;
    [Tooltip("Style name in Resources/PlayerVignetteSettings.")]
    public string vignetteStyle = "Electric";

    [Header("Feedback")]
    [Tooltip("Sparks emitted at the touched end on a shock.")]
    [Min(0)] public int sparkBurst = 40;
    public AudioClip zapSound;
    [Tooltip("Optional looping hum, played at the ends while live.")]
    public AudioClip humSound;
    [Range(0f, 1f)] public float volume = 0.8f;

    bool live;
    float nextShock, nextCheck;
    Collider[] playerColliders;
    Transform player;
    AudioSource[] hums = new AudioSource[0];

    public bool IsLive => live;

    void Start()
    {
        if (humSound != null)
        {
            hums = new AudioSource[ends.Length];
            for (int i = 0; i < ends.Length; i++)
            {
                if (ends[i] == null) continue;
                var a = ends[i].gameObject.AddComponent<AudioSource>();
                a.clip = humSound; a.loop = true; a.spatialBlend = 1f; a.volume = volume * 0.4f; a.maxDistance = 8f;
                a.rolloffMode = AudioRolloffMode.Linear; a.playOnAwake = false;
                hums[i] = a;
            }
        }

        if (!needsGenerator || RadioQuest.IsDone(RadioQuest.GeneratorStarted)) SetLive(true);
        else { SetLive(false); RadioQuest.Progress += OnProgress; }
    }

    void OnDestroy() => RadioQuest.Progress -= OnProgress;

    void OnProgress(string key)
    {
        if (key != RadioQuest.GeneratorStarted) return;
        RadioQuest.Progress -= OnProgress;
        SetLive(true);
    }

    /// <summary>Switches the sparks, lights and hum on or off (also usable from other scripts, e.g. a breaker).</summary>
    public void SetLive(bool on)
    {
        live = on;
        foreach (Transform e in ends)
        {
            if (e == null) continue;
            foreach (ParticleSystem ps in e.GetComponentsInChildren<ParticleSystem>(true))
            {
                if (on) ps.Play(true);
                else ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
            foreach (Light l in e.GetComponentsInChildren<Light>(true)) l.enabled = on;
            foreach (FlickeringLight f in e.GetComponentsInChildren<FlickeringLight>(true)) f.enabled = on;
        }
        foreach (AudioSource a in hums) if (a != null) { if (on) a.Play(); else a.Stop(); }
    }

    void Update()
    {
        if (!live || Time.time < nextCheck) return;
        nextCheck = Time.time + 0.05f;
        if (Time.time < nextShock) return;
        if (!FindPlayer()) return;

        foreach (Transform e in ends)
        {
            if (e == null) continue;
            Vector3 p = e.position;
            foreach (Collider c in playerColliders)
            {
                if (c == null || !c.enabled || c.isTrigger) continue;
                if ((c.ClosestPoint(p) - p).sqrMagnitude <= touchRadius * touchRadius) { Zap(e); return; }
            }
        }
    }

    bool FindPlayer()
    {
        if (player != null && playerColliders != null) return true;
        var mover = FindAnyObjectByType<Cube_Player_Movement>();
        if (mover == null) return false;
        player = mover.transform;
        playerColliders = mover.GetComponentsInChildren<Collider>();
        return playerColliders.Length > 0;
    }

    /// <summary>Shocks the player as if they touched this end.</summary>
    public void Zap(Transform end)
    {
        nextShock = Time.time + cooldown;
        var stats = SurvivalStats.Instance;
        if (stats != null)
        {
            stats.Damage(hitDamage);
            stats.Shock(shockSeconds);
        }
        PlayerVignette.Play(vignetteStyle);
        if (end != null)
        {
            foreach (ParticleSystem ps in end.GetComponentsInChildren<ParticleSystem>()) ps.Emit(sparkBurst);
            if (zapSound != null) AudioSource.PlayClipAtPoint(zapSound, end.position, volume);
        }
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.4f, 0.8f, 1f, 0.6f);
        foreach (Transform e in ends) if (e != null) Gizmos.DrawWireSphere(e.position, touchRadius);
    }
}

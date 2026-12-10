using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>What hurt the player: picks the hurt sound (and lets effects tell the kinds apart).</summary>
public enum DamageKind { Normal, Fall, Fire, Poison, Drown }

/// <summary>
/// The player's own sounds. Every situation has its own folder in Resources/Audio/Player, and a random clip
/// from it plays each time (never the same one twice in a row):
///
///   Footsteps/(Dirt, Grass, Sand, Mud, Rock, Wood, Metal, Concrete)   each foot set down, matching the ground (from PlayerFootsteps)
///   Pickup                                                 picking up an item / loot
///   Idle                                                   standing still 30 s: a cough, yawn, hum, whistle, spit (every 30 s)
///   Jump, Effort                                           jumping; swinging an axe / machete / spear (not hand tools)
///   Hurt/(Light, Heavy, Fall, Fire, Poison)                taking damage (Light above 50% health, Heavy below)
///   Heart                                                  heartbeat under 10% health, on the beat of the red border
///   Breath                                                 heavy breathing loop while stamina is low
///   Cold/Shiver                                            shivering while the rain soaks you (not at night alone), no fire close by
///   Eat, Drink                                             eating / drinking (from ConsumeFX)
///   Drown/(Struggle, Escape)                               drowning; coughing for air after making it to the surface
///
/// It starts by itself. From other code:
///   survivalStats.Damage(10f, DamageKind.Fall);     hurt sound of that kind (plain Damage(10f) = normal hit)
///   PlayerAudio.SetDrowning(true / false);           struggling under water / made it up (coughs if still alive)
///   PlayerAudio.Effort();  PlayerAudio.Jump();  PlayerAudio.Eat();  PlayerAudio.Drink();
/// </summary>
[DefaultExecutionOrder(61)]
public class PlayerAudio : MonoBehaviour
{
    public static bool Enabled = true;
    /// <summary>Everything below is multiplied by this.</summary>
    public static float Volume = 1f;
    public static float FootstepVolume = 0.75f;
    public static float VoiceVolume = 0.8f;     // jump, effort, hurt, drowning, shivering
    public static float BodyVolume = 0.8f;      // heartbeat, breathing, eating, drinking

    /// <summary>Heartbeat plays below this health share (the red border starts at 20%).</summary>
    public static float HeartbeatBelow = 0.1f;
    /// <summary>Heavy breathing fades in below this stamina share (fully at a quarter of it, or when out of breath).</summary>
    public static float BreathingBelow = 0.3f;
    /// <summary>A lit campfire within this many metres keeps the player from shivering.</summary>
    public static float FireWarmth = 8f;

    // For the status menu
    public static string LastSurface { get; private set; } = "-";
    public static float BreathingLevel => instance != null ? instance.breathVol : 0f;
    public static bool Drowning => instance != null && instance.drowning;
    public static float ColdLevel { get; private set; }
    public static bool FireNearby { get; private set; }

    const string F = "Player/";

    static PlayerAudio instance;
    static bool hooked;

    AudioSource breath;
    float breathVol;
    float duck = 1f, duckUntil;

    // One voice at a time: while a grunt or a cry plays, the panting drops away and comes back after it.
    void DuckBreath(AudioSource voice)
    {
        if (voice != null && voice.clip != null) duckUntil = Mathf.Max(duckUntil, Time.time + voice.clip.length / Mathf.Max(0.5f, voice.pitch));
    }

    bool drowning;
    AudioSource drownSrc;
    float nextShiver, nextFireCheck, lastHurt = -10f, lastEffort = -10f, lastJump = -10f, lastStep = -10f;
    readonly List<CampfireObject> fires = new List<CampfireObject>();
    readonly List<TorchObject> torches = new List<TorchObject>();
    RainExposure rainFx;
    float nextBreathFxSearch;
    readonly Dictionary<Collider, SurfaceSound> meshSurfaces = new Dictionary<Collider, SurfaceSound>();

    enum SurfaceSound { Dirt, Grass, Sand, Mud, Rock, Wood, Metal, Concrete }

    // ------------------------------------------------------------------ Calls

    /// <summary>The player took damage. Tiny per-frame amounts (starving, thirst) make no sound.</summary>
    public static void Hurt(float amount, float healthShareLeft, DamageKind kind = DamageKind.Normal)
    {
        if (!Ok() || Talking || amount < 1f || kind == DamageKind.Drown) return;   // drowning has its own sounds
        float now = Time.time;
        float gap = kind == DamageKind.Fire || kind == DamageKind.Poison ? 0.9f : 0.35f;  // burns / poison tick: not every tick
        if (now - instance.lastHurt < gap) return;
        instance.lastHurt = now;

        string folder;
        switch (kind)
        {
            case DamageKind.Fall: folder = "Hurt/Fall"; break;
            case DamageKind.Fire: folder = "Hurt/Fire"; break;
            case DamageKind.Poison: folder = "Hurt/Poison"; break;
            default: folder = healthShareLeft >= 0.5f ? "Hurt/Light" : "Hurt/Heavy"; break;
        }
        float big = Mathf.Clamp01(amount / 30f);
        instance.DuckBreath(Sfx.Play2D(F + folder, Volume * VoiceVolume * Mathf.Lerp(0.8f, 1f, big), 1f, 0.05f));
    }

    /// <summary>A grunt for swinging an axe / machete / spear, or throwing a weapon.</summary>
    public static void Effort()
    {
        if (!Ok() || Talking || Time.time - instance.lastEffort < 0.45f) return;
        if (Random.value > 0.8f) return;                                   // now and then a swing without a grunt
        instance.lastEffort = Time.time;
        instance.DuckBreath(Sfx.Play2D(F + "Effort", Volume * VoiceVolume * 0.75f, 1f, 0.05f));
    }

    public static void Jump()
    {
        if (!Ok() || Talking || Time.time - instance.lastJump < 0.3f) return;
        instance.lastJump = Time.time;
        if (instance.breathVol > 0.1f) return;                             // out of breath: the panting is his voice, no grunt on top
        if (Random.value > 0.7f) return;                                   // not every single jump
        Sfx.Play2D(F + "Jump", Volume * VoiceVolume * 0.6f, 1f, 0.05f);
    }

    /// <summary>Picking up an item / loot (the "+1 item" pop-up and hand-slot pick-ups call this).</summary>
    public static void Pickup(string item)
    {
        StoryVoice.PickedUp(item);   // "An axe... that might come in handy." etc.
        Pickup();
    }

    public static void Pickup()
    {
        if (!Ok() || Talking || Time.unscaledTime - instance.lastPickup < 0.15f) return;   // one sound when two systems report the same pick-up
        if (Time.unscaledTime < pickupMutedUntil) return;   // this gain has its own sound (a bush being picked...)
        instance.lastPickup = Time.unscaledTime;
        Sfx.Play2D(F + "Pickup", Volume * 0.7f, 1f, 0.06f);
    }
    float lastPickup = -10f;
    static float pickupMutedUntil = -10f;

    /// <summary>Call right before adding items that already make their own sound (harvesting a bush): no pick-up sound for a moment.</summary>
    public static void MutePickup(float seconds = 0.3f) => pickupMutedUntil = Time.unscaledTime + seconds;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetPickupMute() => pickupMutedUntil = -10f;

    public static void Eat() { if (Ok() && !Talking) Sfx.Play2D(F + "Eat", Volume * BodyVolume * 0.8f, 1f, 0.04f); }
    public static void Drink() { if (Ok() && !Talking) Sfx.Play2D(F + "Drink", Volume * BodyVolume * 0.8f, 1f, 0.04f); }

    /// <summary>
    /// true = the player is drowning (struggling sounds, one after another). false = it's over: if the player is still
    /// alive they made it to the surface and cough and gasp for air.
    /// </summary>
    public static void SetDrowning(bool on)
    {
        if (!Ok() || instance.drowning == on) return;
        instance.drowning = on;
        if (on) return;                                                    // Update starts the struggle
        if (instance.drownSrc != null) { Sfx.StopAfter(instance.drownSrc, 0f, 0.3f); instance.drownSrc = null; }
        if (!Dead()) DrownEscape();
    }

    /// <summary>Coughing and gasping for air after almost drowning.</summary>
    public static void DrownEscape()
    {
        if (Ok() && !Talking) Sfx.Play2D(F + "Drown/Escape", Volume * VoiceVolume, 1f, 0.03f);
    }

    /// <summary>Make sure it is running.</summary>
    public static void Ensure() { if (Application.isPlaying) Ready(); }

    static bool Ok()
    {
        if (!Enabled || !Application.isPlaying) return false;
        Ready();
        return instance != null;
    }

    static bool Dead() => SurvivalStats.Instance != null && SurvivalStats.Instance.IsDead;

    /// <summary>A voice line is playing (PlayerVoice): his other sounds keep quiet until it ends.</summary>
    static bool Talking => PlayerVoice.Speaking;

    static float HealthShare()
    {
        if (DamageFX.TestHealth >= 0f) return DamageFX.TestHealth;
        var s = SurvivalStats.Instance;
        if (s == null || s.IsDead || s.maxHealth <= 0f) return -1f;
        return s.health / s.maxHealth;
    }

    // ------------------------------------------------------------------ Setup

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { instance = null; LastSurface = "-"; ColdLevel = 0f; FireNearby = false; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        Ready();
        if (hooked) return;
        hooked = true;
        SceneManager.sceneLoaded += (s, m) => { if (Application.isPlaying) Ready(); };
    }

    static void Ready()
    {
        if (instance != null || !Application.isPlaying) return;
        Sfx.Ensure();
        var go = new GameObject("Player Audio");
        instance = go.AddComponent<PlayerAudio>();
    }

    void Awake()
    {
        breath = gameObject.AddComponent<AudioSource>();
        breath.playOnAwake = false;
        breath.loop = true;
        breath.spatialBlend = 0f;
        breath.volume = 0f;
        nextShiver = Time.time + Random.Range(4f, 8f);
    }

    void OnEnable()
    {
        PlayerFootsteps.Stepped += OnStep;
        DamageFX.Beat += OnBeat;
    }

    void OnDisable()
    {
        PlayerFootsteps.Stepped -= OnStep;
        DamageFX.Beat -= OnBeat;
    }

    void OnDestroy() { if (instance == this) instance = null; }

    // ------------------------------------------------------------------ Every frame

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        bool dead = Dead();
        bool under = WaterAudio.HeadUnder;

        // ---- Heavy breathing while stamina is low (not under water, not while drowning)
        float target = 0f;
        var s = SurvivalStats.Instance;
        if (Enabled && s != null && !dead && !under && !drowning && s.maxStamina > 0f)
        {
            float share = s.stamina / s.maxStamina;
            target = 1f - Mathf.InverseLerp(BreathingBelow * 0.25f, BreathingBelow, share);
            if (!s.CanSprint) target = 1f;                                 // out of breath
        }
        breathVol = Mathf.MoveTowards(breathVol, target, dt * (target > breathVol ? 0.8f : 0.35f));
        if (breathVol > 0.001f)
        {
            if (!breath.isPlaying)
            {
                breath.clip = SoundBank.Pick(F + "Breath");
                if (breath.clip != null)
                {
                    breath.time = Random.Range(0f, breath.clip.length * 0.9f);
                    breath.Play();
                }
            }
            bool hush = Time.time < duckUntil || Talking;                  // a grunt / cry, or a voice line
            duck = Mathf.MoveTowards(duck, hush ? 0.12f : 1f, dt * (hush ? 8f : 1.5f));
            breath.volume = breathVol * duck * Volume * BodyVolume * 0.7f * Sfx.MasterVolume;
        }
        else if (breath.isPlaying) breath.Stop();

        // ---- Drowning: struggle sounds back to back
        if (drowning && (dead || !Enabled)) { drowning = false; if (drownSrc != null) Sfx.StopAfter(drownSrc, 0f, 0.3f); drownSrc = null; }
        if (drowning && (drownSrc == null || !drownSrc.isPlaying))
            drownSrc = Sfx.Play2D(F + "Drown/Struggle", Volume * VoiceVolume, 1f, 0.04f);

        // ---- Footsteps the feet missed (slow walking, sliding animations, no Humanoid feet...)
        if (Enabled && !dead) BackupSteps(dt);

        // ---- Shivering in the cold with no fire close by
        if (Time.time >= nextFireCheck) { nextFireCheck = Time.time + 1f; FireNearby = WarmFire(); }
        ColdLevel = Cold();
        if (Time.time >= nextShiver)
        {
            if (Enabled && !dead && !under && !drowning && !Talking && ColdLevel > 0.6f && !FireNearby)
            {
                Sfx.Play2D(F + "Cold/Shiver", Volume * VoiceVolume * Mathf.Lerp(0.45f, 0.75f, ColdLevel), 1f, 0.04f);
                nextShiver = Time.time + Random.Range(9f, 16f);
            }
            else nextShiver = Time.time + 2f;
        }

        // ---- Idle: standing in the same place for 30 s -> a cough, a yawn, humming, whistling... (again every 30 s)
        Idle(dead, under);
    }

    // ------------------------------------------------------------------ Idle

    /// <summary>Seconds standing still before an idle sound, and between idle sounds while still standing.</summary>
    public static float IdleSeconds = 30f;
    /// <summary>Metres the player may shuffle around and still count as standing in the same place.</summary>
    public static float IdleRadius = 0.6f;
    public static float IdleStill => instance != null ? Time.time - instance.idleSince : 0f;

    Vector3 idleSpot;
    float idleSince;
    bool idleHasSpot;

    void Idle(bool dead, bool under)
    {
        Transform p = mover != null ? mover.transform : null;
        // Not idling: dead, swimming / under water, drowning, a menu or the backpack open, paused
        bool busy = p == null || dead || under || drowning || !Enabled || MenuHud.Covering || Time.timeScale < 0.01f;
        if (busy || !idleHasSpot || (p.position - idleSpot).sqrMagnitude > IdleRadius * IdleRadius)
        {
            if (p != null) { idleSpot = p.position; idleHasSpot = true; }
            idleSince = Time.time;
            return;
        }
        if (Time.time - idleSince < IdleSeconds || Talking) return;
        idleSince = Time.time;                                             // the next one 30 s later if still standing
        Sfx.Play2D(F + "Idle", Volume * VoiceVolume * 0.7f, 1f, 0.03f);
    }

    // ------------------------------------------------------------------ Heartbeat

    // One beat (lub-dub) on each beat of the red low-health border, so the sound and the flash match.
    void OnBeat()
    {
        if (!Enabled) return;
        float share = HealthShare();
        if (share < 0f || share >= HeartbeatBelow) return;
        float deep = 1f - share / Mathf.Max(0.01f, HeartbeatBelow);
        Sfx.Play2D(F + "Heart", Volume * BodyVolume * Mathf.Lerp(0.7f, 1f, deep), 1f, 0.01f);
    }

    // ------------------------------------------------------------------ Cold

    /// <summary>
    /// How cold the player is, for shivering: only the rain does it (a cold night alone does not). 0 unless rain is
    /// falling on them right now (not under a roof); then it rises as they get wet (full after about a minute of rain).
    /// </summary>
    float Cold()
    {
        if (rainFx == null && Time.time >= nextBreathFxSearch)
        {
            Transform p = Player();
            rainFx = p != null ? p.GetComponentInParent<RainExposure>() : null;
            if (rainFx == null) rainFx = FindAnyObjectByType<RainExposure>();
            nextBreathFxSearch = Time.time + 5f;
        }
        if (rainFx == null || !rainFx.isActiveAndEnabled || !rainFx.IsInRain) return 0f;
        return Mathf.Clamp01(rainFx.wetness / 60f);
    }

    bool WarmFire()
    {
        Transform p = Player();
        if (p == null) return false;
        if (fires.Count == 0 || Random.value < 0.1f)                       // new campfires get built: look again now and then
        {
            fires.Clear(); fires.AddRange(FindObjectsByType<CampfireObject>(FindObjectsSortMode.None));
            torches.Clear(); torches.AddRange(FindObjectsByType<TorchObject>(FindObjectsSortMode.None));
        }
        float r2 = FireWarmth * FireWarmth;
        foreach (var f in fires)
            if (f != null && f.IsLit && (f.transform.position - p.position).sqrMagnitude < r2) return true;
        foreach (var t in torches)                                         // a burning torch in hand (or right by you) warms too
            if (t != null && t.IsLit && (t.transform.position - p.position).sqrMagnitude < 4f) return true;
        return false;
    }

    static Transform Player()
    {
        if (SurvivalStats.Instance != null) return SurvivalStats.Instance.transform;
        return Camera.main != null ? Camera.main.transform : null;
    }

    // ------------------------------------------------------------------ Footsteps

    /// <summary>Seconds between steps: walking .. sprinting. Missed steps are filled in so they never go quiet for longer.</summary>
    public static Vector2 StepInterval = new Vector2(0.48f, 0.27f);

    Cube_Player_Movement mover;
    PlayerFootsteps feet;
    float nextMoverSearch;
    Vector3 lastPos;
    bool hasLastPos;
    readonly RaycastHit[] groundHits = new RaycastHit[8];

    void BackupSteps(float dt)
    {
        if (mover == null && Time.time >= nextMoverSearch)
        {
            mover = FindAnyObjectByType<Cube_Player_Movement>();
            if (mover != null) feet = mover.GetComponentInChildren<PlayerFootsteps>();
            nextMoverSearch = Time.time + 3f;
        }
        if (mover == null) return;

        Vector3 pos = mover.transform.position;
        Vector3 d = pos - lastPos; d.y = 0f;
        float speed = hasLastPos ? d.magnitude / dt : 0f;
        lastPos = pos; hasLastPos = true;
        if (!mover.IsGrounded || speed < 1f || WaterAudio.HeadUnder) return;

        float interval = Mathf.Lerp(StepInterval.x, StepInterval.y, Mathf.InverseLerp(2f, 11f, speed));
        if (Time.time - lastStep < interval * 1.1f) return;

        // Find the ground under the player (not the player's own colliders)
        int n = Physics.RaycastNonAlloc(pos + Vector3.up * 0.6f, Vector3.down, groundHits, 1.6f, ~(1 << 2), QueryTriggerInteraction.Ignore);
        int best = -1;
        for (int i = 0; i < n; i++)
        {
            if (groundHits[i].collider.transform.IsChildOf(mover.transform)) continue;
            if (best < 0 || groundHits[i].distance < groundHits[best].distance) best = i;
        }
        if (best < 0) { lastStep = Time.time; return; }
        RaycastHit hit = groundHits[best];
        if (ParticleFX.InWater(hit.point + Vector3.up * 0.03f, out _)) { lastStep = Time.time; return; }   // wading: the water steps play

        SurfaceType type = feet != null ? feet.CurrentSurface : SurfaceType.Unknown;
        if (type == SurfaceType.Unknown && hit.collider is TerrainCollider) type = SurfaceType.Dirt;
        // Same ground as the last real step: keep its sound (it knows about grass and mud)
        if (hit.collider == lastStepGround && Time.time - lastRealStep < 4f) OnStepKind(hit.point, lastStepKind, speed, false, 0f);
        else OnStep(hit.point, hit.collider, type, speed, false, 0f);
    }

    Collider lastStepGround;
    SurfaceSound lastStepKind;
    float lastRealStep = -10f;

    void OnStep(Vector3 at, Collider ground, SurfaceType type, float speed, bool landing, float fallHeight)
    {
        if (!Enabled) return;
        if (!landing && Time.time - lastStep < 0.08f) return;              // both feet in one moment = one step
        SurfaceSound kind = Resolve(ground, type);
        lastStepGround = ground;
        lastStepKind = kind;
        lastRealStep = Time.time;
        OnStepKind(at, kind, speed, landing, fallHeight);
    }

    void OnStepKind(Vector3 at, SurfaceSound kind, float speed, bool landing, float fallHeight)
    {
        lastStep = Time.time;
        LastSurface = kind.ToString();

        float vol;
        switch (kind)
        {
            case SurfaceSound.Grass: vol = 0.6f; break;
            case SurfaceSound.Sand: vol = 0.65f; break;
            case SurfaceSound.Dirt: vol = 0.7f; break;
            case SurfaceSound.Mud: vol = 0.75f; break;
            case SurfaceSound.Rock: vol = 0.7f; break;
            case SurfaceSound.Wood: vol = 0.75f; break;
            case SurfaceSound.Concrete: vol = 0.7f; break;
            default: vol = 0.65f; break;                                   // metal rings out: a bit softer
        }
        float pitch;
        if (landing)
        {
            float k = Mathf.Clamp01(fallHeight / 4f);
            vol *= Mathf.Lerp(0.75f, 1.1f, k);
            pitch = Mathf.Lerp(0.97f, 0.88f, k);                           // heavier thud from higher
        }
        else
        {
            float pace = Mathf.InverseLerp(0.4f, 7f, speed);               // softer sneaking along, louder running
            vol *= Mathf.Lerp(0.45f, 1f, pace);
            pitch = Mathf.Lerp(0.97f, 1.04f, pace);
        }
        // The Sand clips are only a breathy hiss with no foot in them: on their own they sound like the
        // player sniffing his nose. Sand uses the dirt steps instead, deeper and softer (a soft, sinking step).
        string folder = kind.ToString();
        if (kind == SurfaceSound.Sand) { folder = "Dirt"; pitch *= 0.88f; vol *= 0.85f; }
        Sfx.Play(F + "Footsteps/" + folder, at, Mathf.Min(1f, vol * Volume * FootstepVolume), pitch, 0.07f, 1.5f, 25f, 0.4f);
        if (landing && fallHeight > 1.2f)                                  // both feet hit the ground
            Sfx.Play(F + "Footsteps/" + folder, at, Mathf.Min(1f, vol * 0.6f * Volume * FootstepVolume), pitch * 0.95f, 0.07f, 1.5f, 25f, 0.4f);
    }

    SurfaceSound Resolve(Collider ground, SurfaceType type)
    {
        // Terrain: the painted layers already say what it is
        if (ground == null || ground is TerrainCollider) return FromType(type, SurfaceSound.Dirt);

        // Objects: wood / metal / stone from their names, materials and what they were built from (remembered per object)
        if (meshSurfaces.TryGetValue(ground, out SurfaceSound known)) return known;
        SurfaceSound found = FromObject(ground, type);
        meshSurfaces[ground] = found;
        return found;
    }

    static SurfaceSound FromType(SurfaceType type, SurfaceSound otherwise)
    {
        switch (type)
        {
            case SurfaceType.Sand: return SurfaceSound.Sand;
            case SurfaceType.Dirt: return SurfaceSound.Dirt;
            case SurfaceType.Mud: return SurfaceSound.Mud;
            case SurfaceType.Grass: return SurfaceSound.Grass;
            case SurfaceType.Stone: return SurfaceSound.Rock;
            default: return otherwise;
        }
    }

    // Matched against the start of each word in the names ("RustyIronPlate" = rusty, iron, plate), so "Environment"
    // is not iron and "Interactable" is not a table.
    static readonly string[] MetalWords = { "metal", "iron", "steel", "tin", "copper", "brass", "alumin", "ship", "wreck", "container", "pipe", "grate", "hatch", "hull", "fuselage" };
    static readonly string[] WoodWords = { "wood", "wooden", "plank", "log", "timber", "deck", "bamboo", "raft", "crate", "hut", "board", "bridge", "table", "barrel", "dock", "pier", "ladder", "shelter", "palm", "trunk" };
    static readonly string[] RockWords = { "rock", "stone", "temple", "ruin", "stair", "step", "brick", "tile", "wall", "pillar", "statue", "cliff", "boulder", "marble" };
    static readonly string[] ConcreteWords = { "concrete", "cement", "asphalt", "pavement", "road", "floor", "facility", "research", "station", "bunker", "lab", "corridor", "building" };

    static SurfaceSound FromObject(Collider c, SurfaceType type)
    {
        // Built pieces know what they're made of
        var built = c.GetComponentInParent<BuiltFrom>();
        if (built != null && built.Count > 0)
        {
            int wood = 0, stone = 0;
            for (int i = 0; i < built.Count; i++)
            {
                if (built.StuffAt(i) == BuildFX.Stuff.Wood) wood += Mathf.Max(1, built.AmountAt(i));
                else if (built.StuffAt(i) == BuildFX.Stuff.Stone) stone += Mathf.Max(1, built.AmountAt(i));
            }
            if (wood > 0 || stone > 0) return stone > wood ? SurfaceSound.Rock : SurfaceSound.Wood;
        }

        var words = new System.Text.StringBuilder();
        for (Transform t = c.transform; t != null; t = t.parent) words.Append(t.name).Append(' ');
        var r = c.GetComponentInParent<Renderer>();
        if (r != null) foreach (var m in r.sharedMaterials) if (m != null) words.Append(m.name).Append(' ');
        if (c.sharedMaterial != null) words.Append(c.sharedMaterial.name);
        List<string> tokens = Words(words.ToString());

        if (Has(tokens, MetalWords)) return SurfaceSound.Metal;
        if (Has(tokens, WoodWords)) return SurfaceSound.Wood;
        if (type != SurfaceType.Unknown) return FromType(type, SurfaceSound.Dirt);
        // The research facility's floors, paths and buildings: concrete (by name, or any built ground inside the facility)
        if (!Has(tokens, RockWords) || Has(tokens, ConcreteWords))
            if (Has(tokens, ConcreteWords) || AreaAudio.Inside(AreaAudio.Area.Facility, c.bounds.center) > 0.5f) return SurfaceSound.Concrete;
        if (Has(tokens, RockWords)) return SurfaceSound.Rock;
        return SurfaceSound.Dirt;
    }

    // "Old_WoodenPlank (2)" -> old, wooden, plank
    static List<string> Words(string s)
    {
        var list = new List<string>();
        var cur = new System.Text.StringBuilder();
        for (int i = 0; i < s.Length; i++)
        {
            char ch = s[i];
            bool letter = char.IsLetter(ch);
            bool newWord = !letter || (char.IsUpper(ch) && i > 0 && char.IsLower(s[i - 1]));
            if (newWord && cur.Length > 0) { list.Add(cur.ToString()); cur.Clear(); }
            if (letter) cur.Append(char.ToLowerInvariant(ch));
        }
        if (cur.Length > 0) list.Add(cur.ToString());
        return list;
    }

    static bool Has(List<string> tokens, string[] words)
    {
        foreach (var t in tokens)
            foreach (var w in words)
                if (t.StartsWith(w, System.StringComparison.Ordinal)) return true;
        return false;
    }
}

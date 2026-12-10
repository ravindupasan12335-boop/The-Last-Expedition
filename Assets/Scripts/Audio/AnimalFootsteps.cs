using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Soft footsteps for the walking animals (deer, capybara, leopard, crocodile, ostrich), played from the same
/// ground sounds as the player (Resources/Audio/Player/Footsteps/&lt;Surface&gt;).
///
/// Every step is taken from the animation itself: each foot bone is watched, and a sound plays the moment that foot
/// comes down. A deer trotting gives four hits per stride, the ostrich two, and a gallop or a slow walk stays in step
/// on its own. When the animal is off screen (the Animator may stop moving its bones) the steps carry on at the
/// rhythm it had while you could see it.
///
/// Added to every animal by itself when a scene loads; snakes, perched birds, fish, crabs and frogs get none
/// (crabs already scuttle in AnimalVoice).
/// </summary>
[DisallowMultipleComponent]
public class AnimalFootsteps : MonoBehaviour
{
    /// <summary>Volume of every animal footstep.</summary>
    public static float Volume = 1f;

    public enum Species { None, Deer, Capybara, Leopard, Crocodile, Ostrich }

    struct Profile
    {
        public float volume, pitch, maxDist, runSpeed;
        public Profile(float volume, float pitch, float maxDist, float runSpeed)
        { this.volume = volume; this.pitch = pitch; this.maxDist = maxDist; this.runSpeed = runSpeed; }
    }

    // Quiet on purpose: four feet = twice the steps of the player, and none of these are heavy animals.
    static readonly Dictionary<Species, Profile> Profiles = new Dictionary<Species, Profile>
    {
        { Species.Deer,      new Profile(0.30f, 1.10f, 18f, 7f) },
        { Species.Capybara,  new Profile(0.20f, 1.25f, 12f, 4f) },
        { Species.Leopard,   new Profile(0.17f, 1.05f, 16f, 7f) },   // soft paws: you mostly hear it when it runs
        { Species.Crocodile, new Profile(0.30f, 0.80f, 18f, 3.4f) }, // low, draggy claws
        { Species.Ostrich,   new Profile(0.32f, 0.95f, 18f, 8f) },
    };

    // Foot bones by rig (exact names, any case). Front feet first.
    static readonly string[][] FootNames =
    {
        new[] { "FLd", "FRd", "HLd", "HRd" },                                     // deer, capybara
        new[] { "bip01_l_hand", "bip01_r_hand", "bip01_l_foot", "bip01_r_foot" }, // leopard
        new[] { "bip_hand_l", "bip_hand_r", "bip_foot_l", "bip_foot_r" },         // crocodile
        new[] { "Foot_L", "Foot_R" },                                             // ostrich
    };

    const string Folder = "Player/Footsteps/";

    public Species species;

    class Foot
    {
        public Transform bone;
        public float lo, hi, lastStep = -10f;
        public bool armed, started;
    }

    Profile profile;
    readonly List<Foot> feet = new List<Foot>();
    Animator animator;
    Renderer[] renderers;
    Vector3 lastPos;
    float lastYaw, speed, turnRate;
    float metresPerStep = -1f, secondsPerStep = -1f, lastAnyStep = -10f, distSinceStep, nextSurfaceRead;
    string surface = "Dirt";

    float Size => Mathf.Max(0.05f, transform.lossyScale.y);

    // ------------------------------------------------------------------ boot

    static bool hooked;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { hooked = false; rules = null; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        AttachAll();
        if (hooked) return;
        hooked = true;
        SceneManager.sceneLoaded += (s, m) => { if (Application.isPlaying) AttachAll(); };
    }

    static void AttachAll()
    {
        foreach (var a in Object.FindObjectsByType<PreyAI>(FindObjectsInactive.Include)) Of(a);
        foreach (var a in Object.FindObjectsByType<LeopardAI>(FindObjectsInactive.Include)) Of(a);
        foreach (var a in Object.FindObjectsByType<AlligatorAI>(FindObjectsInactive.Include)) Of(a);
        foreach (var a in Object.FindObjectsByType<OstrichAI>(FindObjectsInactive.Include)) Of(a);
    }

    /// <summary>Footsteps for this animal (added if it walks and has none yet). Call for animals spawned later.</summary>
    public static AnimalFootsteps Of(Component ai)
    {
        if (ai == null || !Application.isPlaying) return null;
        if (ai.TryGetComponent(out AnimalFootsteps f)) return f;
        Species s = SpeciesOf(ai);
        if (s == Species.None) return null;
        f = ai.gameObject.AddComponent<AnimalFootsteps>();
        f.species = s;
        return f;
    }

    static Species SpeciesOf(Component ai)
    {
        switch (ai)
        {
            case LeopardAI _: return Species.Leopard;
            case AlligatorAI _: return Species.Crocodile;
            case OstrichAI _: return Species.Ostrich;
            case PreyAI p:
                if (p.hops || p.sideways) return Species.None;   // frogs hop, crabs scuttle (AnimalVoice)
                foreach (Transform t in p.GetComponentsInChildren<Transform>(true))
                {
                    string n = t.name.ToLowerInvariant();
                    if (n.Contains("capybara")) return Species.Capybara;
                    if (n.Contains("deer")) return Species.Deer;
                    if (n.Contains("frog") || n.Contains("crab")) return Species.None;
                }
                return Species.Deer;
        }
        return Species.None;
    }

    // ------------------------------------------------------------------ setup

    void Start()
    {
        if (!Profiles.TryGetValue(species, out profile)) { enabled = false; return; }
        animator = GetComponentInChildren<Animator>();
        renderers = GetComponentsInChildren<Renderer>();
        FindFeet();
        if (feet.Count == 0) { enabled = false; return; }
        lastPos = transform.position;
        lastYaw = transform.eulerAngles.y;
    }

    void FindFeet()
    {
        var byName = new Dictionary<string, Transform>(System.StringComparer.OrdinalIgnoreCase);
        foreach (Transform t in GetComponentsInChildren<Transform>(true))
            if (!byName.ContainsKey(t.name)) byName[t.name] = t;
        foreach (string[] rig in FootNames)
        {
            var found = new List<Transform>();
            foreach (string n in rig) if (byName.TryGetValue(n, out Transform t)) found.Add(t);
            if (found.Count != rig.Length) continue;
            foreach (Transform t in found) feet.Add(new Foot { bone = t });
            return;
        }
        // Some other rig: anything called foot / hoof / paw (not toes or twist bones), at most four.
        foreach (Transform t in byName.Values)
        {
            string n = t.name.ToLowerInvariant();
            if ((n.Contains("foot") || n.Contains("hoof") || n.Contains("paw")) && !n.Contains("toe") && !n.Contains("twist"))
                feet.Add(new Foot { bone = t });
            if (feet.Count == 4) break;
        }
    }

    // ------------------------------------------------------------------ stepping

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        Vector3 pos = transform.position;
        Vector3 moved = pos - lastPos; moved.y = 0f;
        float yaw = transform.eulerAngles.y;
        speed = Mathf.Lerp(speed, moved.magnitude / dt, 1f - Mathf.Exp(-10f * dt));
        turnRate = Mathf.Lerp(turnRate, Mathf.Abs(Mathf.DeltaAngle(lastYaw, yaw)) / dt, 1f - Mathf.Exp(-10f * dt));
        lastPos = pos;
        lastYaw = yaw;
        distSinceStep += moved.magnitude;

        // Out of earshot: nothing to do.
        Camera cam = Camera.main;
        if (cam == null || (cam.transform.position - pos).sqrMagnitude > (profile.maxDist + 4f) * (profile.maxDist + 4f)) return;

        bool moving = speed > 0.12f * Size || turnRate > 25f;
        bool bonesMove = animator == null || animator.cullingMode == AnimatorCullingMode.AlwaysAnimate || Visible();

        if (bonesMove) WatchFeet(dt, moving);
        else if (moving) KeepRhythm();
    }

    bool Visible()
    {
        foreach (Renderer r in renderers) if (r != null && r.isVisible) return true;
        return false;
    }

    /// Each foot: a step the moment it comes back down to the bottom of its swing.
    void WatchFeet(float dt, bool moving)
    {
        float relax = 0.25f * Size * dt;          // forget old extremes slowly (so a new gait is learnt)
        float minLift = 0.025f * Size;            // idle shuffles and breathing are not steps
        float rootY = transform.position.y;
        foreach (Foot f in feet)
        {
            if (f.bone == null) continue;
            float h = f.bone.position.y - rootY;
            if (!f.started) { f.lo = f.hi = h; f.started = true; continue; }
            f.lo = Mathf.Min(f.lo + relax, h);
            f.hi = Mathf.Max(f.hi - relax, h);
            float range = f.hi - f.lo;
            if (range < minLift) { f.armed = false; continue; }
            if (h > f.lo + range * 0.5f) f.armed = true;                      // lifted
            else if (f.armed && h <= f.lo + range * 0.18f)                    // and planted again
            {
                f.armed = false;
                if (!moving || Time.time - f.lastStep < 0.1f) continue;
                f.lastStep = Time.time;
                Step(f.bone.position, true);
            }
        }
    }

    /// Off screen: keep the rhythm learnt from the real steps.
    void KeepRhythm()
    {
        float perStep = metresPerStep > 0f ? metresPerStep : 0.35f * Size;
        bool due = speed > 0.12f * Size ? distSinceStep >= perStep
                                        : Time.time - lastAnyStep >= (secondsPerStep > 0f ? secondsPerStep : 0.4f);
        if (due) Step(transform.position, false);
    }

    void Step(Vector3 at, bool real)
    {
        if (real && distSinceStep > 0.01f)
        {
            float gap = Time.time - lastAnyStep;
            if (gap < 2f)
            {
                metresPerStep = metresPerStep < 0f ? distSinceStep : Mathf.Lerp(metresPerStep, distSinceStep, 0.2f);
                secondsPerStep = secondsPerStep < 0f ? gap : Mathf.Lerp(secondsPerStep, gap, 0.2f);
            }
        }
        distSinceStep = 0f;
        lastAnyStep = Time.time;

        if (!Ground(at, out RaycastHit hit)) return;
        if (ParticleFX.InWater(hit.point + Vector3.up * 0.03f, out _)) return;   // swimming / wading: the water makes the sound
        if (Time.time >= nextSurfaceRead) { surface = SurfaceOf(hit); nextSurfaceRead = Time.time + 0.6f; }

        float pace = Mathf.InverseLerp(0.3f, profile.runSpeed * Size, speed);
        float vol = profile.volume * Mathf.Lerp(0.55f, 1f, pace) * Volume;
        float pitch = profile.pitch * Mathf.Lerp(0.97f, 1.05f, pace) / Mathf.Clamp(Mathf.Sqrt(Size), 0.8f, 1.25f);
        Sfx.Play(Folder + surface, hit.point, Mathf.Min(1f, vol), pitch, 0.08f, 1f, profile.maxDist, 1f);
    }

    readonly RaycastHit[] hits = new RaycastHit[8];

    bool Ground(Vector3 at, out RaycastHit ground)
    {
        ground = default;
        float up = 0.6f * Size;
        int n = Physics.RaycastNonAlloc(at + Vector3.up * up, Vector3.down, hits, up + 1.5f * Size, ~(1 << 2), QueryTriggerInteraction.Ignore);
        int best = -1;
        for (int i = 0; i < n; i++)
        {
            Transform t = hits[i].collider.transform;
            if (t.IsChildOf(transform)) continue;
            if (hits[i].rigidbody != null && !hits[i].rigidbody.isKinematic) continue;
            if (t.GetComponentInParent<Cube_Player_Movement>() != null) continue;
            if (best < 0 || hits[i].distance < hits[best].distance) best = i;
        }
        if (best < 0) return false;
        ground = hits[best];
        return true;
    }

    // ------------------------------------------------------------------ what it walks on

    static GroundSurface.Rule[] rules;
    static readonly GroundSurface.Sample sample = new GroundSurface.Sample();

    static string SurfaceOf(RaycastHit hit)
    {
        if (rules == null) rules = GroundSurface.DefaultRules;
        GroundSurface.Read(hit, rules, null, sample);
        switch (sample.Main)
        {
            case SurfaceType.Sand: return "Dirt";   // the Sand clips are breathy hiss that sounds like sniffing
            case SurfaceType.Mud: return "Mud";
            case SurfaceType.Grass: return "Grass";
            case SurfaceType.Stone: return "Rock";
            case SurfaceType.Dirt: return sample.grass > 0.4f ? "Grass" : "Dirt";
        }
        if (hit.collider is TerrainCollider) return "Dirt";
        string n = (hit.collider.name + " " + (hit.collider.transform.parent != null ? hit.collider.transform.parent.name : "")).ToLowerInvariant();
        if (n.Contains("wood") || n.Contains("plank") || n.Contains("bridge") || n.Contains("log") || n.Contains("bamboo")) return "Wood";
        if (n.Contains("metal") || n.Contains("iron") || n.Contains("steel")) return "Metal";
        if (n.Contains("concrete") || n.Contains("floor") || n.Contains("facility")) return "Concrete";
        if (n.Contains("rock") || n.Contains("stone") || n.Contains("temple") || n.Contains("stair")) return "Rock";
        return "Dirt";
    }
}

using UnityEngine;

/// <summary>
/// Drinking from the water in the world, and filling the canteen (added to the player automatically).
///
///   Drink    look at the water close by (or stand in it, looking down) and press F (the interact key):
///              fresh water (pond / lake / river)  water bar +Fresh Water Per Sip
///              swamp water (WaterBody Quality = Dirty) a little water, but you are POISONED
///              the sea                            too salty: nothing happens, only a message
///   Canteen  "Empty Canteen" in the inventory + standing in or next to fresh water: Use (Fill) it in the inventory
///            and it becomes a full "Canteen". Drinking a full Canteen gives back an Empty Canteen.
///            Swamp and sea water won't fill it.
/// </summary>
[DisallowMultipleComponent]
public class PlayerWaterUse : MonoBehaviour
{
    public const string FullCanteen = "Canteen";
    public const string EmptyCanteen = "Empty Canteen";

    [Header("Drinking (F on the water)")]
    [Tooltip("How far away (metres, from the eyes) the water can be.")]
    [Min(0.5f)] public float reach = 2.6f;
    [Tooltip("Water bar gained per sip of fresh water.")]
    [Min(0f)] public float freshWaterPerSip = 20f;
    [Tooltip("Water bar gained per sip of swamp water (it still poisons you).")]
    [Min(0f)] public float swampWaterPerSip = 8f;
    [Tooltip("Seconds of poison from one sip of swamp water (adds up). See SurvivalStats > Poison.")]
    [Min(0f)] public float swampPoisonSeconds = 240f;   // balance spec: poison tier 1, 4 minutes
    [Tooltip("Seconds between sips.")]
    [Min(0f)] public float sipCooldown = 0.8f;
    public AudioClip drinkSound;
    public AudioClip fillSound;
    [Range(0f, 1f)] public float volume = 0.8f;

    [Header("Canteen")]
    [Tooltip("How close to the water's edge (metres) you must be to fill the canteen.")]
    [Min(0.5f)] public float fillDistance = 3f;

    [Header("Hint")]
    [Tooltip("Show 'F: Drink' when looking at water in reach.")]
    public bool showHint = true;

    public static PlayerWaterUse Instance { get; private set; }

    Cube_Player_Movement player;
    float nextSip;
    WaterSource.Kind hintShownFor = WaterSource.Kind.None;
    float nextHintCheck;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => Instance = null;

    void Awake()
    {
        Instance = this;
        player = GetComponent<Cube_Player_Movement>();
    }

    void OnDestroy() { if (Instance == this) Instance = null; }

    Camera Eyes => Camera.main;
    Vector3 Feet
    {
        get
        {
            var c = GetComponent<Collider>();
            return c != null ? new Vector3(transform.position.x, c.bounds.min.y, transform.position.z) : transform.position;
        }
    }

    /// <summary>The water F would drink right now (looked at in reach, or the water you stand in while looking down).</summary>
    public WaterSource.Kind LookedWater()
    {
        Camera cam = Eyes;
        if (cam == null) return WaterSource.Kind.None;
        Ray ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
        WaterSource.Kind k = WaterSource.Look(ray, reach, transform, out _, out _);
        if (k != WaterSource.Kind.None) return k;
        // standing / swimming in it and looking down a bit
        if (ray.direction.y < -0.3f) return WaterSource.Near(Feet, 0.3f);
        return WaterSource.Kind.None;
    }

    /// <summary>Called by the player's F key when nothing else is targeted. True = F was used for the water.</summary>
    public bool TryDrink()
    {
        WaterSource.Kind k = LookedWater();
        if (k == WaterSource.Kind.None) return false;
        if (Time.time < nextSip) return true;
        nextSip = Time.time + sipCooldown;
        Drink(k);
        return true;
    }

    public void Drink(WaterSource.Kind k)
    {
        SurvivalStats stats = SurvivalStats.Instance;
        switch (k)
        {
            case WaterSource.Kind.Sea:
                BuildingPlacer.ShowMessage("Sea water is too salty to drink", 2f);
                return;
            case WaterSource.Kind.Swamp:
                if (stats != null) stats.Restore(0f, swampWaterPerSip, 0f, 0f);
                Play(drinkSound);
                if (stats != null) stats.Poison(swampPoisonSeconds, true, 1.5f, 3f);   // tier 1: -1.5 HP / min, -3 water / min
                BuildingPlacer.ShowMessage($"The swamp water tastes foul... you've been poisoned!   Water +{swampWaterPerSip:0}", 3f);
                return;
            case WaterSource.Kind.Fresh:
                if (stats != null && stats.water >= stats.maxWater - 0.5f) { BuildingPlacer.ShowMessage("You're not thirsty", 1.5f); return; }
                if (stats != null) stats.Restore(0f, freshWaterPerSip, 0f, 0f);
                Play(drinkSound);
                BuildingPlacer.ShowMessage($"Drank fresh water   Water +{freshWaterPerSip:0}", 1.5f);
                return;
        }
    }

    /// <summary>
    /// Inventory "Fill" on an Empty Canteen: needs fresh water next to you. Returns true when it was filled.
    /// </summary>
    public bool TryFillCanteen(InventoryItemCounter counter)
    {
        if (counter == null || counter.GetResourceCount(EmptyCanteen) <= 0) return false;
        WaterSource.Kind k = WaterSource.Near(Feet, fillDistance);
        if (k == WaterSource.Kind.None) { BuildingPlacer.ShowMessage("Go to fresh water (a pond or river) to fill the canteen", 2.5f); return false; }
        if (k == WaterSource.Kind.Sea) { BuildingPlacer.ShowMessage("Sea water is too salty - find fresh water to fill the canteen", 2.5f); return false; }
        if (k == WaterSource.Kind.Swamp) { BuildingPlacer.ShowMessage("This swamp water is too dirty for the canteen - find fresh water", 2.5f); return false; }

        if (!InventoryActions.RemoveOne(counter, EmptyCanteen)) return false;
        counter.AddItem(FullCanteen, 1);
        Play(fillSound != null ? fillSound : drinkSound);
        BuildingPlacer.ShowMessage("Filled the canteen with fresh water", 2f);
        return true;
    }

    void Play(AudioClip c)
    {
        if (c == null) return;
        Camera cam = Eyes;
        AudioSource.PlayClipAtPoint(c, cam != null ? cam.transform.position : transform.position, volume);
    }

    void Update()
    {
        if (!showHint || Time.time < nextHintCheck) return;
        nextHintCheck = Time.time + 0.25f;
        if (InventoryUI.AnyOpen) return;
        WaterSource.Kind k = LookedWater();
        if (k == hintShownFor) return;
        hintShownFor = k;
        if (k == WaterSource.Kind.Fresh) BuildingPlacer.ShowMessage("F: Drink fresh water", 1.5f);
        else if (k == WaterSource.Kind.Swamp) BuildingPlacer.ShowMessage("F: Drink swamp water (it will poison you)", 1.5f);
        else if (k == WaterSource.Kind.Sea) BuildingPlacer.ShowMessage("Sea water - too salty to drink", 1.5f);
    }
}

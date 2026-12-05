using UnityEngine;

/// <summary>
/// Cooking on a campfire (added to every CampfireObject by itself).
///   Craft a cooking stick first (crafting book: Meat Stick = Stick + Raw Meat, Fish Stick = Stick + Fresh Fish) -
///   loose raw food can't go on the fire.
///   F on a burning fire while you carry a stick: it is hung over the flames (up to Spots sticks).
///   (Or hold it yourself: right mouse at the fire - see CookingSkewer.)
///   It cooks while the fire burns:  Raw -> Cooked after Cook Seconds -> Burnt after Burn Seconds more.
///   The food darkens as it cooks; a message tells you when it is done.
///   F on a stick takes it off: Cooked / Burnt food into your bag (the stick is used up), or the stick
///   back if it wasn't cooked yet (it keeps what it cooked so far).
/// F on the fire when you carry no stick (or the fire is out) lights / puts out the fire as before,
/// except a fire with food on it isn't put out (take it off first).
/// The food's looks are the items' World Prefabs (Tools > The Last Expedition > Food > Setup Cooking).
/// </summary>
[DisallowMultipleComponent]
public class CookingFire : MonoBehaviour
{
    [Header("Items")]
    [Tooltip("Cooking stick items that can be hung over the fire (each stick's prefab says what it cooks into).")]
    public string[] stickItems = { "Raw Meat Stick", "Raw Fish Stick" };

    [Header("Timing (seconds, while the fire burns)")]
    [Tooltip("Raw -> Cooked.")]
    [Min(1f)] public float cookSeconds = 25f;
    [Tooltip("Cooked -> Burnt (how long you have to take it off).")]
    [Min(1f)] public float burnSeconds = 20f;

    [Header("Where the meat goes")]
    [Min(1)] public int spots = 3;
    [Tooltip("Work out Spot Radius / Height from the size of the fire's model (meat at its edge, where you can see it).")]
    public bool fitToFire = true;
    [Tooltip("With Fit To Fire: distance from the middle as a part of the fire's radius, and height as a part of its height.")]
    public Vector2 fitRadiusHeight = new Vector2(0.8f, 0.3f);
    [Tooltip("Distance of the pieces from the middle of the fire (metres).")]
    [Min(0f)] public float spotRadius = 0.16f;
    [Tooltip("Height of the pieces above the bottom of the fire (metres).")]
    [Min(0f)] public float spotHeight = 0.32f;
    [Tooltip("Show a stick holding each piece.")]
    public bool showSticks = true;
    public Color stickColor = new Color(0.36f, 0.24f, 0.14f);

    [Header("Look")]
    [Tooltip("Tint of raw meat just before it turns cooked.")]
    public Color almostCookedTint = new Color(0.85f, 0.62f, 0.5f);
    [Tooltip("Tint of cooked meat just before it burns.")]
    public Color almostBurntTint = new Color(0.3f, 0.22f, 0.18f);

    [Header("Sounds (optional)")]
    public AudioClip putOnSound;
    public AudioClip cookedSound;
    public AudioClip burntSound;
    [Tooltip("Looping sizzle at each piece while it cooks.")]
    public AudioClip sizzleLoop;
    [Range(0f, 1f)] public float soundVolume = 1f;

    CampfireObject fire;
    CookingMeat[] pieces;

    public bool IsLit => fire != null && fire.IsLit;

    /// <summary>Any meat on the fire right now.</summary>
    public bool HasMeat
    {
        get
        {
            if (pieces != null) foreach (CookingMeat p in pieces) if (p != null) return true;
            return false;
        }
    }

    void Awake()
    {
        fire = GetComponent<CampfireObject>();
        pieces = new CookingMeat[Mathf.Max(1, spots)];
    }

    /// <summary>
    /// F on the fire: hangs a carried cooking stick over the flames. Returns false when there is nothing to
    /// do here (fire out, no stick or raw food) so the fire's normal F (light / put out) happens instead.
    /// </summary>
    public bool TryPutMeatOn(Cube_Player_Movement player)
    {
        if (!IsLit) return false;
        PlayerInventory inv = player != null ? player.GetComponent<PlayerInventory>() : null;
        if (inv == null) inv = FindAnyObjectByType<PlayerInventory>();
        LiftableObject stick = CarriedStick(inv);
        if (stick == null)
        {
            // Only loose raw food: tell them to make a stick.
            InventoryItemCounter counter = Counter(player);
            foreach (string name in stickItems)
            {
                CookingSkewer kind = CookingSkewer.PrefabOf(name);
                if (kind == null || counter == null || counter.GetCount(kind.food.rawItem) <= 0) continue;
                BuildingPlacer.ShowMessage($"Put it on a stick first - craft a {kind.food.RecipeName} (Stick + {kind.food.rawItem})", 2.5f);
                return true;
            }
            return false;
        }

        if (fitToFire && !fitted) FitToFire();
        int spot = FreeSpot();
        if (spot < 0)
        {
            BuildingPlacer.ShowMessage("No room on the fire - take something off first", 2f);
            return true;
        }

        CookingSkewer skewer = stick.GetComponent<CookingSkewer>();
        SkewerFood food = skewer.food;
        float startCooked = ProgressToSeconds(skewer.progress);
        if (!inv.TryConsume(o => o == stick)) return false;

        Vector3 centre = transform.TransformPoint(fire.flameAnchor);
        float angle = (spot + 0.5f) * Mathf.PI * 2f / pieces.Length;
        Vector3 outward = transform.rotation * new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
        Vector3 at = centre + outward * spotRadius + Vector3.up * spotHeight;

        var go = new GameObject($"Cooking {food.rawItem}");
        go.transform.SetPositionAndRotation(at, Quaternion.LookRotation(-outward, Vector3.up));
        CookingMeat piece = go.AddComponent<CookingMeat>();
        piece.Init(this, centre, outward, food, startCooked);
        pieces[spot] = piece;

        Play(putOnSound, at);
        BuildingPlacer.ShowMessage($"{food.RecipeName} hung over the fire... take it off (F) when it's done, before it burns", 2.5f);
        return true;
    }

    /// <summary>A carried cooking stick: the one in hand first, then the hotbar, then the bag.</summary>
    LiftableObject CarriedStick(PlayerInventory inv)
    {
        if (inv == null) return null;
        LiftableObject inHand = inv.GetSlotItem(inv.ActiveSlot);
        if (inHand != null && inv.IsSlotInHand(inv.ActiveSlot) && IsStick(inHand)) return inHand;
        foreach (string name in stickItems)
        {
            LiftableObject l = inv.FindCarriedByName(name);
            if (l != null && IsStick(l)) return l;
        }
        return null;
    }

    bool IsStick(LiftableObject l)
    {
        if (l == null || !l.TryGetComponent(out CookingSkewer _)) return false;
        foreach (string name in stickItems) if (string.Equals(l.objectName, name, System.StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    /// <summary>Stick progress (0-1 raw, 1-2 cooked) <-> seconds over this fire.</summary>
    public float ProgressToSeconds(float p) => p < 1f ? p * cookSeconds : cookSeconds + (p - 1f) * burnSeconds;
    public float SecondsToProgress(float s) => s < cookSeconds ? s / cookSeconds : 1f + (s - cookSeconds) / burnSeconds;

    /// <summary>F on a piece: into the bag as whatever it is now (a raw one goes back on its stick).</summary>
    public void TakeOff(CookingMeat piece, Cube_Player_Movement player)
    {
        SkewerFood food = piece.food;
        if (piece.CurrentStage == CookingMeat.Stage.Raw)
        {
            CookingSkewer.GiveStick(food.stickItem, SecondsToProgress(piece.cookedFor), player);
            BuildingPlacer.ShowMessage($"Took the {food.RecipeName} off - it isn't cooked yet", 2f);
        }
        else
        {
            InventoryItemCounter counter = Counter(player);
            if (counter == null) return;
            string item = food.ItemFor(piece.CurrentStage);
            if (counter.AddItem(item, 1) <= 0)
            {
                BuildingPlacer.ShowMessage($"Can't carry more {item}", 1.5f);
                return;
            }
            BuildingPlacer.ShowMessage(piece.CurrentStage == CookingMeat.Stage.Burnt ? $"Took the {item} off - it's burnt"
                                     : $"Took the {item} off the fire", 2f);
        }
        Forget(piece);
        Destroy(piece.gameObject);
    }

    internal void Forget(CookingMeat piece)
    {
        if (pieces == null) return;
        for (int i = 0; i < pieces.Length; i++) if (pieces[i] == piece) pieces[i] = null;
    }

    internal void Play(AudioClip clip, Vector3 at)
    {
        if (clip != null) AudioSource.PlayClipAtPoint(clip, at, soundVolume);
    }

    bool fitted;

    /// <summary>Spot radius / height from the fire model's size (wood + stones, not the flames).</summary>
    void FitToFire()
    {
        fitted = true;
        Vector3 bottom = transform.TransformPoint(fire.flameAnchor);
        float radius = 0f, height = 0f;
        foreach (Renderer r in GetComponentsInChildren<Renderer>())
        {
            if (r is ParticleSystemRenderer || r.GetComponentInParent<CookingMeat>() != null) continue;
            if (fire.flamesRoot != null && r.transform.IsChildOf(fire.flamesRoot)) continue;
            if (r.name.StartsWith("fire_part")) continue;
            Bounds b = r.bounds;
            Vector3 d = b.center - bottom; d.y = 0f;
            radius = Mathf.Max(radius, d.magnitude + Mathf.Max(b.extents.x, b.extents.z));
            height = Mathf.Max(height, b.max.y - bottom.y);
        }
        if (radius <= 0.01f || height <= 0.01f) return;
        spotRadius = radius * fitRadiusHeight.x;
        spotHeight = height * fitRadiusHeight.y;
    }

    int FreeSpot()
    {
        if (pieces == null || pieces.Length != Mathf.Max(1, spots))
        {
            var bigger = new CookingMeat[Mathf.Max(1, spots)];
            if (pieces != null) for (int i = 0; i < Mathf.Min(pieces.Length, bigger.Length); i++) bigger[i] = pieces[i];
            pieces = bigger;
        }
        for (int i = 0; i < pieces.Length; i++) if (pieces[i] == null) return i;
        return -1;
    }

    static InventoryItemCounter Counter(Cube_Player_Movement player)
    {
        InventoryItemCounter c = player != null ? player.GetComponent<InventoryItemCounter>() : null;
        return c != null ? c : FindAnyObjectByType<InventoryItemCounter>();
    }

    void OnDestroy()
    {
        // The fire is gone (destroyed / rebuilt): the meat goes with it.
        if (pieces == null) return;
        foreach (CookingMeat p in pieces) if (p != null) Destroy(p.gameObject);
    }

    void OnDrawGizmosSelected()
    {
        CampfireObject f = fire != null ? fire : GetComponent<CampfireObject>();
        if (f == null) return;
        Vector3 centre = transform.TransformPoint(f.flameAnchor);
        Gizmos.color = new Color(0.8f, 0.3f, 0.2f);
        int n = Mathf.Max(1, spots);
        for (int i = 0; i < n; i++)
        {
            float a = (i + 0.5f) * Mathf.PI * 2f / n;
            Vector3 o = transform.rotation * new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            Gizmos.DrawWireCube(centre + o * spotRadius + Vector3.up * spotHeight, Vector3.one * 0.08f);
        }
    }
}

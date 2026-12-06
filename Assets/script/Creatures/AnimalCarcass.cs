using UnityEngine;

/// <summary>
/// A dead animal you can butcher. Big animals: chop the body with an axe (stone axe, fire axe or machete),
/// each chop gives Meat Per Chop until the meat runs out, then the body is gone.
/// Small animals (crab, frog): look at the body and press F to take its meat.
/// Added to an animal by its AI when it dies (PreyAI, OstrichAI, PerchedBirdAI, LeopardAI, AlligatorAI, SnakeAI),
/// so every animal works without setup. Put one on an animal's prefab yourself to choose its meat amount / sound.
/// While it can be harvested the body stays (the AI's Remove After waits) until Lasts Seconds runs out.
/// Cook the meat on a lit campfire (CookingFire) - eaten raw it will probably make you sick.
/// </summary>
[DisallowMultipleComponent]
public class AnimalCarcass : MonoBehaviour, IInteractable
{
    [Tooltip("Raw meat you get from this animal. 0 = worked out from its kind / size.")]
    [Min(0)] public int meat = 0;
    [Tooltip("Inventory item it gives.")]
    public string meatItem = "Raw Meat";
    [Tooltip("The body disappears this long after death if you don't harvest it (seconds). 0 = never.")]
    [Min(0f)] public float lastsSeconds = 180f;
    [Tooltip("Auto = crab and frog are taken with F, every other animal is chopped with an axe.")]
    public HarvestMode harvestBy = HarvestMode.Auto;
    [Tooltip("Meat each axe chop gives.")]
    [Min(1)] public int meatPerChop = 1;
    public AudioClip harvestSound;
    [Range(0f, 1f)] public float soundVolume = 1f;

    public enum HarvestMode { Auto, Axe, Hand }

    public bool IsHarvestable { get; private set; }

    /// <summary>Taken with F (small animals) instead of chopped with an axe.</summary>
    public bool ByHand
    {
        get
        {
            if (harvestBy != HarvestMode.Auto) return harvestBy == HarvestMode.Hand;
            string n = gameObject.name.ToLowerInvariant();
            return n.Contains("crab") || n.Contains("frog");
        }
    }

    float diedAt;
    static bool hintShown;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => hintShown = false;

    /// <summary>Called by an animal's AI when it dies: the body can now be harvested.</summary>
    public static AnimalCarcass OnAnimalDied(GameObject animal)
    {
        if (animal == null) return null;
        AnimalCarcass c = animal.GetComponent<AnimalCarcass>();
        if (c == null) c = animal.AddComponent<AnimalCarcass>();
        c.MakeHarvestable();
        return c;
    }

    /// <summary>True while the body is waiting to be harvested (the AI must not remove it yet).</summary>
    public static bool KeepsBody(GameObject animal)
        => animal != null && animal.TryGetComponent(out AnimalCarcass c) && c.isActiveAndEnabled && c.IsHarvestable;

    public void MakeHarvestable()
    {
        if (IsHarvestable) return;
        IsHarvestable = true;
        diedAt = Time.time;
        if (meat <= 0) meat = GuessMeat();
        if (!hintShown && NearPlayer(25f))
        {
            hintShown = true;
            BuildingPlacer.ShowMessage(ByHand ? "Look at the body and press F to take its meat"
                                              : "Chop the body with an axe to butcher it", 3f);
        }
    }

    void Update()
    {
        if (IsHarvestable && lastsSeconds > 0f && Time.time - diedAt > lastsSeconds) Destroy(gameObject);
    }

    public void Interact(Cube_Player_Movement player)
    {
        if (!IsHarvestable) return; // still alive
        if (!ByHand) { BuildingPlacer.ShowMessage("Chop it with an axe or machete to butcher it", 2f); return; }
        Give(player, Mathf.Max(1, meat));
    }

    /// <summary>Sent by the stone axe, fire axe, machete and other swung tools. Only the cutting ones butcher.</summary>
    void OnAxeHit(RaycastHit hit)
    {
        if (!IsHarvestable || ByHand || meat <= 0) return;   // meat <= 0: already emptied, going away this frame
        if (!ItemDurability.CanChopNow) { BuildingPlacer.ShowMessage("You need an axe or machete to butcher it", 1.5f); return; }
        Give(FindAnyObjectByType<Cube_Player_Movement>(), Mathf.Min(meatPerChop, Mathf.Max(1, meat)));
    }

    void Give(Cube_Player_Movement player, int amount)
    {
        InventoryItemCounter counter = player != null ? player.GetComponent<InventoryItemCounter>() : null;
        if (counter == null) counter = FindAnyObjectByType<InventoryItemCounter>();
        if (counter == null) { Debug.LogWarning("AnimalCarcass: no InventoryItemCounter, can't harvest.", this); return; }

        int added = counter.AddItem(meatItem, amount);
        if (added <= 0) { BuildingPlacer.ShowMessage($"Can't carry more {meatItem}", 1.5f); return; }

        if (harvestSound != null) AudioSource.PlayClipAtPoint(harvestSound, transform.position, soundVolume);
        BuildingPlacer.ShowMessage("Cook it on a fire before eating", 2f);   // the +N pop-up shows what you got
        meat -= added;
        if (meat <= 0) Destroy(gameObject); // all taken: the body is gone
    }

    bool NearPlayer(float distance)
    {
        var p = FindAnyObjectByType<Cube_Player_Movement>();
        return p != null && (p.transform.position - transform.position).sqrMagnitude < distance * distance;
    }

    /// <summary>Meat for this kind of animal (by name), else by the size of its body.</summary>
    int GuessMeat()
    {
        string n = gameObject.name.ToLowerInvariant();
        (string key, int amount)[] known =
        {
            ("alligator", 5), ("crocodile", 5), ("deer", 4), ("ostrich", 4), ("leopard", 4), ("capybara", 3),
            ("condor", 2), ("eagle", 2), ("goose", 2), ("falcon", 1), ("mallard", 1), ("duck", 1),
            ("crab", 1), ("frog", 1), ("snake", 1), ("serpent", 6),
        };
        foreach (var k in known) if (n.Contains(k.key)) return k.amount;

        Renderer[] rs = GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return 2;
        Bounds b = rs[0].bounds;
        foreach (Renderer r in rs) b.Encapsulate(r.bounds);
        float volume = b.size.x * b.size.y * b.size.z; // m3
        return Mathf.Clamp(Mathf.RoundToInt(volume * 6f), 1, 6);
    }
}

using System.Collections;
using UnityEngine;

/// <summary>
/// One piece of a ghost blueprint (one stick, one stone, one log...). See-through until filled.
/// Look at it and press F: one Required Item is taken from the inventory (InventoryItemCounter) and the piece
/// turns solid. When every piece of the GhostBuilding is filled, the final structure appears.
/// Needs a collider (a trigger is fine, so you can walk through the blueprint).
/// </summary>
public class GhostSlot : MonoBehaviour, IInteractable
{
    [Tooltip("Inventory item this piece needs (the Item Name of an InventoryItemObject, e.g. \"Stick\", \"Stone\").")]
    public string requiredItemID = "Stick";
    [Tooltip("What it looks like once filled.")]
    public Material solidMaterial;
    [Tooltip("Only for pieces made of several materials (e.g. wood + rope): one per material, in order. Empty = use Solid Material.")]
    public Material[] solidMaterials;
    [Tooltip("Played when the piece is filled.")]
    public AudioClip placeSound;
    [Range(0f, 1f)] public float placeVolume = 1f;

    public bool isFilled { get; private set; }

    MeshRenderer meshRenderer;
    GhostBuilding parentBuilding;
    bool hovered;

    void Awake()
    {
        meshRenderer = GetComponent<MeshRenderer>();
        parentBuilding = GetComponentInParent<GhostBuilding>();
        if (meshRenderer != null && !isFilled) PaintAll(BuildMaterials.Ghost);
    }

    /// <summary>Fills the piece if the item matches (the item is NOT taken from the inventory here).</summary>
    public bool TryInsertItem(string heldItemID)
    {
        if (isFilled || !SameItem(heldItemID, requiredItemID)) return false;

        isFilled = true;
        if (meshRenderer != null)
        {
            if (solidMaterials != null && solidMaterials.Length > 0) meshRenderer.sharedMaterials = solidMaterials;
            else if (solidMaterial != null) meshRenderer.sharedMaterial = solidMaterial;
            meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        }
        if (placeSound != null) AudioSource.PlayClipAtPoint(placeSound, transform.position, placeVolume);
        if (isActiveAndEnabled) StartCoroutine(Pop());
        if (parentBuilding != null) parentBuilding.CheckCompletion();
        return true;
    }

    /// <summary>
    /// F on the piece: use one matching item to fill it - a stackable one from the inventory (Stick, Stone...) first,
    /// otherwise a hand item you carry (e.g. a rock you grabbed: "Stone_10" counts as a Stone).
    /// </summary>
    public void Interact(Cube_Player_Movement player)
    {
        if (isFilled) return;
        if (!TakeOne(requiredItemID, player))
        {
            BuildingPlacer.ShowMessage($"You need a {requiredItemID}");
            return;
        }
        TryInsertItem(requiredItemID);
        SurvivalStats.SpendWork(); // building is work
    }

    // ---------------------------------------------------------------- item matching (shared with the menu / HUD)

    // Other names that count as the same building material.
    static readonly string[][] Aliases =
    {
        new[] { "stone", "rock", "pebble" },
        new[] { "stick", "branch", "twig" },
        new[] { "log", "wood" },
        new[] { "rope", "liana", "vine" },
        new[] { "leaf", "leaves", "palm" },
    };

    /// <summary>"Stone_10" -> "stone", "Small Rock 2" -> "smallrock".</summary>
    static string Clean(string n)
    {
        var sb = new System.Text.StringBuilder();
        foreach (char c in (n ?? "").ToLowerInvariant()) if (char.IsLetter(c)) sb.Append(c);
        return sb.ToString();
    }

    /// <summary>Does this carried hand item count as the building material itemID?</summary>
    public static bool Matches(LiftableObject item, string itemID)
    {
        if (item == null) return false;
        string id = Clean(itemID);
        if (id.Length == 0) return false;
        string have = Clean(item.objectName);
        foreach (string[] group in Aliases)
        {
            if (System.Array.IndexOf(group, id) < 0) continue;
            foreach (string word in group) if (have.Contains(word)) return true;
            if ((id == "stone" || id == "rock") && item.GetComponent<RockObject>() != null) return true;
            return false;
        }
        return have.Contains(id);
    }

    /// <summary>How many of this building material the player can use (inventory resources + carried hand items).</summary>
    public static int CountAvailable(string itemID)
    {
        var counter = FindAnyObjectByType<InventoryItemCounter>();
        var inv = FindAnyObjectByType<PlayerInventory>();
        int n = counter != null ? counter.GetResourceCount(itemID) : 0;
        if (inv != null) n += inv.CountMatching(o => Matches(o, itemID)) + inv.StackCountInSlots(itemID);   // + sticks... stacked in hand slots
        return n;
    }

    /// <summary>Uses up one of this material from the player. False if they have none.</summary>
    public static bool TakeOne(string itemID, Cube_Player_Movement player = null)
    {
        InventoryItemCounter counter = player != null ? player.GetComponent<InventoryItemCounter>() : null;
        if (counter == null) counter = FindAnyObjectByType<InventoryItemCounter>();
        PlayerInventory inv = player != null ? player.GetComponent<PlayerInventory>() : null;
        if (inv == null) inv = FindAnyObjectByType<PlayerInventory>();
        int stacked = inv != null ? inv.StackCountInSlots(itemID) : 0;   // sticks... stacked in hand slots
        if (counter != null && counter.GetResourceCount(itemID) + stacked > 0 && counter.RemoveItem(itemID, 1)) return true;
        return inv != null && inv.TryConsume(o => Matches(o, itemID));
    }

    /// <summary>Highlight while the player looks at it (set by BuildingPlacer).</summary>
    public void SetHovered(bool on)
    {
        if (hovered == on || isFilled || meshRenderer == null) return;
        hovered = on;
        PaintAll(on ? BuildMaterials.GhostHover : BuildMaterials.Ghost);
    }

    /// Every material slot of the piece gets the same (ghost / highlight) material.
    void PaintAll(Material m)
    {
        int n = Mathf.Max(1, meshRenderer.sharedMaterials.Length);
        if (n == 1) { meshRenderer.sharedMaterial = m; return; }
        var mats = new Material[n];
        for (int i = 0; i < n; i++) mats[i] = m;
        meshRenderer.sharedMaterials = mats;
    }

    static bool SameItem(string a, string b) =>
        string.Equals((a ?? "").Trim(), (b ?? "").Trim(), System.StringComparison.OrdinalIgnoreCase);

    IEnumerator Pop()
    {
        Vector3 s = transform.localScale;
        for (float t = 0f; t < 0.15f; t += Time.deltaTime)
        {
            transform.localScale = s * (1f + 0.15f * Mathf.Sin(t / 0.15f * Mathf.PI));
            yield return null;
        }
        transform.localScale = s;
    }
}

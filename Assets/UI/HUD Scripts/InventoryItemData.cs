using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Name, icon and description of an inventory item, shown in the inventory's details panel - and, for food,
/// drinks and medicine, what using it does (Hunger / Water / Health / Stamina Restore).
///
/// Item Name must match the name the item is counted under (the Item Name of its InventoryItemObject,
/// or the Object Name of a hand item, e.g. "Fried Fish", "Stick", "Stone_10").
/// Put the assets in Assets/Resources/Items so the inventory finds them by themselves.
/// </summary>
[CreateAssetMenu(fileName = "NewInventoryItem", menuName = "Inventory/Item Data")]
public class InventoryItemData : ScriptableObject
{
    public string itemName = "The Item";
    public Sprite icon;
    [Tooltip("Pencil drawing of the item shown in the crafting book (empty = the normal icon).")]
    public Sprite sketch;

    /// <summary>The crafting-book picture: the sketch if there is one, else the icon.</summary>
    public Sprite BookIcon => sketch != null ? sketch : icon;

    [TextArea(3, 6)]
    public string description = "This item can do this or that";

    [Header("Use (food / drink / medicine)")]
    [Tooltip("Can be eaten / drunk / used from the inventory (one is used up).")]
    public bool consumable;
    [Tooltip("Word on the use hint: Eat, Drink, Use...")]
    public string useVerb = "Eat";
    [Tooltip("How much hunger (food) one gives back (the bar is 0-100). Negative = makes you hungrier.")]
    public float hungerRestore;
    [Tooltip("How much water one gives back (0-100).")]
    public float waterRestore;
    [Tooltip("How much health one gives back (medicine). Negative = hurts (raw / spoiled food).")]
    public float healthRestore;
    [Tooltip("How much stamina one gives back.")]
    public float staminaRestore;
    [Tooltip("Chance (0-1) that eating one makes you sick (raw meat, raw fish...).")]
    [Range(0f, 1f)] public float sicknessChance;
    [Tooltip("How long that sickness lasts (seconds).")]
    [Min(0f)] public float sicknessSeconds = 90f;
    [Tooltip("Health lost per minute while that sickness lasts (-1 = the player's default). Spec: raw fish 1.5, raw meat 4.")]
    public float sicknessHealthPerMinute = -1f;
    [Tooltip("Extra water lost per minute while that sickness lasts (-1 = the player's default). Spec: raw fish 3, raw meat 5.")]
    public float sicknessWaterPerMinute = -1f;
    [Tooltip("Random +/- part on hunger / water / health restore (spec: 0.1-0.15).")]
    [Range(0f, 0.5f)] public float restoreVariance = 0.12f;
    [Tooltip("Using one ends poison and food sickness (Antibiotics, Painkillers).")]
    public bool curesSickness;
    public AudioClip useSound;

    [Header("Dropping")]
    [Tooltip("Spawned when this item is dragged out of the inventory and there is no picked-up object to drop " +
             "(e.g. wood from chopped trees). Empty = such items can't be dropped.")]
    public GameObject worldPrefab;

    /// <summary>One line describing what using it does, e.g. "Hunger +30  Water +5".</summary>
    public string EffectsText
    {
        get
        {
            var parts = new List<string>();
            void Add(string label, float v) { if (Mathf.Abs(v) > 0.01f) parts.Add($"{label} {(v > 0 ? "+" : "")}{v:0}"); }
            Add("Hunger", hungerRestore);
            Add("Water", waterRestore);
            Add("Health", healthRestore);
            Add("Stamina", staminaRestore);
            if (sicknessChance > 0.001f) parts.Add($"Sickness {sicknessChance * 100f:0}%");
            if (curesSickness) parts.Add("Cures sickness");
            return string.Join("   ", parts);
        }
    }

    // ---------------------------------------------------------------- lookup by name

    static Dictionary<string, InventoryItemData> byName;

    static string Key(string n)
    {
        var sb = new System.Text.StringBuilder();
        foreach (char c in (n ?? "").ToLowerInvariant()) if (char.IsLetterOrDigit(c)) sb.Append(c);
        return sb.ToString();
    }

    /// <summary>The item data for this counted name (from Resources/Items), or null.</summary>
    public static InventoryItemData Find(string itemName)
    {
        var map = byName;
        if (map == null)
        {
            // Built in a local first: loading the assets can run OnValidate, which clears byName half-way.
            map = new Dictionary<string, InventoryItemData>();
            foreach (InventoryItemData d in Resources.LoadAll<InventoryItemData>("Items"))
                if (d != null && !string.IsNullOrEmpty(d.itemName)) map[Key(d.itemName)] = d;
            byName = map;
        }
        if (map.TryGetValue(Key(itemName), out InventoryItemData found)) return found;
        // "Stone_10" -> try without trailing numbers too.
        string k = Key(itemName).TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9');
        return map.TryGetValue(k, out found) ? found : null;
    }

    /// <summary>The item data, or a plain one made on the fly (name only) so every item can be shown.</summary>
    public static InventoryItemData FindOrMake(string itemName)
    {
        InventoryItemData d = Find(itemName);
        if (d != null) return d;
        d = CreateInstance<InventoryItemData>();
        d.name = itemName;
        d.itemName = itemName;
        d.description = "";
        if (byName == null) Find(itemName);
        if (byName != null) byName[Key(itemName)] = d;
        return d;
    }

    void OnValidate() => byName = null; // edits / new assets are picked up

    /// <summary>Forget the name lookup (items were renamed / added). Also done at every Play.</summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    public static void ClearLookup() => byName = null;
}

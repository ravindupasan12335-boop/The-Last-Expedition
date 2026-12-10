using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Marks an object as a STORY ITEM (the crafting book, the video camera...).
///   - Once the player has it, it is listed under STORY ITEMS in the inventory (Tab). Click it to read about it,
///     double click (or the Inspect button) to look at it up close in 3D (drag to turn it, scroll to zoom).
///   - It can't be dropped or thrown (G, dragging it out of the inventory...).
/// Add it next to the object's own script. A Liftable Object counts as "found" the first time it is held;
/// other objects call MarkCollected() when picked up (the Crafting Book does).
/// </summary>
[DisallowMultipleComponent]
public class StoryItem : MonoBehaviour
{
    [Tooltip("Name shown in the inventory. Empty = the object's Display Name.")]
    public string storyName = "";
    [Tooltip("Text shown in the inventory and in the Inspect view.")]
    [TextArea(3, 8)] public string description = "";
    [Tooltip("Off = it can't be dropped or thrown (the point of a story item).")]
    public bool canBeDropped = false;
    [Tooltip("How the item is turned when the Inspect view opens and for its inventory picture (degrees).")]
    public Vector3 inspectEuler = new Vector3(20f, 150f, 0f);
    [Tooltip("Order in the STORY ITEMS row (lower = further left).")]
    public int order = 0;
    [Tooltip("Kept in the crafting book (the MISSING PAGES bookmark) instead of the inventory. Notes set this.")]
    public bool inJournal = false;

    static readonly List<StoryItem> all = new List<StoryItem>();
    /// <summary>Every story item in the loaded scenes.</summary>
    public static IReadOnlyList<StoryItem> All => all;
    /// <summary>Raised when a story item is found.</summary>
    public static event System.Action Changed;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { all.Clear(); Changed = null; }

    public bool Collected { get; private set; }
    public string Title
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(storyName)) return storyName.Trim();
            var w = GetComponent<WorldObject>();
            if (w != null && !string.IsNullOrWhiteSpace(w.displayName)) return w.displayName;
            var l = GetComponent<LiftableObject>();
            return l != null && !string.IsNullOrWhiteSpace(l.objectName) ? l.objectName : name;
        }
    }
    /// <summary>Inventory picture (made from the model the first time the inventory shows it).</summary>
    public Sprite Icon { get; set; }

    LiftableObject liftable;

    void Awake()
    {
        liftable = GetComponent<LiftableObject>();
        if (!all.Contains(this)) all.Add(this);
    }

    void OnDestroy() => all.Remove(this);

    void Update()
    {
        if (!Collected && liftable != null && liftable.IsHeld) MarkCollected();
    }

    /// <summary>The player has it now (it shows up under STORY ITEMS).</summary>
    public void MarkCollected()
    {
        if (!all.Contains(this)) all.Add(this);   // also when the object was hidden before its Awake ran
        if (Collected) return;
        Collected = true;
        Changed?.Invoke();
    }

    /// <summary>Story items the player has, in row order (for the inventory: not the pages kept in the crafting book).</summary>
    public static List<StoryItem> Owned() => Collect(false);

    /// <summary>Collected pages kept in the crafting book's MISSING PAGES bookmark (the notes), in order.</summary>
    public static List<StoryItem> JournalPages() => Collect(true);

    static List<StoryItem> Collect(bool journal)
    {
        var list = new List<StoryItem>();
        var titles = new HashSet<string>();
        foreach (StoryItem s in all)
        {
            if (s == null || !s.Collected || s.inJournal != journal) continue;
            if (!journal && !titles.Add(s.Title)) continue;   // two copies of the same item (e.g. two backpacks in the map): list it once
            list.Add(s);
        }
        list.Sort((a, b) => a.order != b.order ? a.order.CompareTo(b.order) : string.CompareOrdinal(a.Title, b.Title));
        return list;
    }

    /// <summary>True if this object is a story item that can't be dropped / thrown. Shows a message when it says so.</summary>
    public static bool BlocksDrop(Component obj, bool showMessage = true)
    {
        if (obj == null) return false;
        StoryItem s = obj.GetComponentInParent<StoryItem>(true);
        if (s == null || s.canBeDropped) return false;
        if (showMessage) BuildingPlacer.ShowMessage($"You can't drop the {s.Title} - you need it", 2f);
        return true;
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Counts the player's items BY NAME, e.g. "Rock x2, Axe x1, Wood x12", and tells the UI when anything changes.
///
/// Two sources are added together:
///   1. The 4-slot hotbar (PlayerInventory): every slot's item counts as 1 of its Object Name.
///   2. Stackable resources you add from code: AddItem("Wood", 3), RemoveItem("Wood", 1)...
///      (for things that don't need a hand slot: wood from trees, stones, berries...)
///      Without the backpack there is no bag: AddItem puts them in a hand slot instead (0 added = slots full).
///
/// Read:   GetCount("Rock"), HasItem("Wood", 5), Counts (all names -> amounts), ItemNames
/// Listen: onInventoryChanged (Inspector UnityEvent) or the InventoryChanged C# event.
///
/// Put it on the player (next to PlayerInventory). InventoryUI finds it automatically.
/// </summary>
[DisallowMultipleComponent]
public class InventoryItemCounter : MonoBehaviour
{
    [Serializable]
    public class ItemStack
    {
        public string itemName = "Wood";
        [Min(0)] public int amount = 1;
    }

    [Header("Sources")]
    [Tooltip("The hotbar. Empty = found on this object / in the scene.")]
    public PlayerInventory hotbar;
    [Tooltip("Count the hotbar's items (each slot = 1 of its name).")]
    public bool countHotbarItems = true;

    [Header("Stackable resources (wood, stone...)")]
    [Tooltip("Items you start with / that are added from code with AddItem().")]
    public List<ItemStack> resources = new List<ItemStack>();
    [Tooltip("Max amount of one resource (0 = no limit).")]
    [Min(0)] public int maxStack = 0;

    [Header("Names")]
    [Tooltip("Treat 'rock', 'Rock' and 'ROCK' as the same item.")]
    public bool ignoreCase = true;

    [Header("Events")]
    [Tooltip("Called whenever any count changes (hook your UI refresh here).")]
    public UnityEvent onInventoryChanged;
    /// <summary>C# version of onInventoryChanged.</summary>
    public event Action InventoryChanged;
    /// <summary>Called with (item name, new count) for every item whose count changed.</summary>
    public event Action<string, int> ItemCountChanged;

    [Header("Debug")]
    public bool logChanges = false;

    readonly Dictionary<string, int> counts = new Dictionary<string, int>();
    readonly Dictionary<string, string> displayNames = new Dictionary<string, string>(); // key -> name as first seen

    /// <summary>All item names (as shown) and how many of each.</summary>
    public IReadOnlyDictionary<string, int> Counts
    {
        get
        {
            var shown = new Dictionary<string, int>();
            foreach (var kv in counts) shown[displayNames[kv.Key]] = kv.Value;
            return shown;
        }
    }
    /// <summary>Item names currently owned (count above 0), in a stable order.</summary>
    public List<string> ItemNames
    {
        get
        {
            var list = new List<string>();
            foreach (var kv in counts) if (kv.Value > 0) list.Add(displayNames[kv.Key]);
            list.Sort(StringComparer.OrdinalIgnoreCase);
            return list;
        }
    }
    public int TotalItems
    {
        get { int t = 0; foreach (var kv in counts) t += kv.Value; return t; }
    }

    void Awake()
    {
        if (hotbar == null) hotbar = GetComponent<PlayerInventory>();
        if (hotbar == null) hotbar = FindAnyObjectByType<PlayerInventory>();
    }

    PlayerInventory subscribed;

    void OnEnable()
    {
        Subscribe();
        Recount();
    }

    void Start()
    {
        // The player may add its PlayerInventory after this woke up: connect now.
        if (hotbar == null) hotbar = GetComponent<PlayerInventory>();
        if (hotbar == null) hotbar = FindAnyObjectByType<PlayerInventory>();
        Subscribe();
        Recount();
    }

    void Subscribe()
    {
        if (hotbar == subscribed) return;
        if (subscribed != null) subscribed.Changed -= Recount;
        subscribed = hotbar;
        if (subscribed != null) subscribed.Changed += Recount;
    }

    void OnDisable()
    {
        if (subscribed != null) subscribed.Changed -= Recount;
        subscribed = null;
    }

    // ---------------------------------------------------------------- reading

    /// <summary>How many of this item the player has (hotbar + resources).</summary>
    public int GetCount(string itemName)
    {
        return counts.TryGetValue(Key(itemName), out int n) ? n : 0;
    }

    public bool HasItem(string itemName, int amount = 1) => GetCount(itemName) >= amount;

    /// <summary>Only the stackable resources (sticks, stones, nuts...), not the hand items in the hotbar.</summary>
    public int GetResourceCount(string itemName)
    {
        ItemStack stack = FindResource(itemName);
        return stack != null ? stack.amount : 0;
    }

    // ---------------------------------------------------------------- stackable resources

    /// <summary>Adds a stackable resource (e.g. AddItem("Wood", 3) when a tree is chopped). Returns how many were added.</summary>
    public int AddItem(string itemName, int amount = 1)
    {
        if (string.IsNullOrWhiteSpace(itemName) || amount <= 0) return 0;
        // No backpack = no bag: it has to fit in a hand slot (stacks with the same item, or an empty slot).
        if (hotbar != null && !hotbar.HasBackpack) return hotbar.AddStackToSlots(itemName, amount);
        ItemStack stack = FindResource(itemName);
        if (stack == null) { stack = new ItemStack { itemName = itemName.Trim(), amount = 0 }; resources.Add(stack); }
        int before = stack.amount;
        stack.amount += amount;
        if (maxStack > 0) stack.amount = Mathf.Min(stack.amount, maxStack);
        Recount();
        return stack.amount - before;
    }

    /// <summary>
    /// Removes a stackable resource: from the bag first, then from stacks sitting in the hand slots
    /// (e.g. palm leaves dragged into slot 3). Returns false (and removes nothing) if there isn't enough.
    /// </summary>
    public bool RemoveItem(string itemName, int amount = 1)
    {
        if (amount <= 0) return true;
        ItemStack stack = FindResource(itemName);
        int inBag = stack != null ? stack.amount : 0;
        int inSlots = hotbar != null ? hotbar.StackCountInSlots(itemName) : 0;
        if (inBag + inSlots < amount) return false;

        int fromBag = Mathf.Min(inBag, amount);
        if (stack != null)
        {
            stack.amount -= fromBag;
            if (stack.amount <= 0) resources.Remove(stack);
        }
        if (amount - fromBag > 0) hotbar.TakeStackFromSlots(itemName, amount - fromBag);
        Recount();
        return true;
    }

    /// <summary>Items in the bag only (the inventory grid), not the ones in the 4 hand slots. Stable order.</summary>
    public List<string> BagItemNames
    {
        get
        {
            var list = new List<string>();
            foreach (ItemStack s in resources)
                if (s != null && s.amount > 0 && !list.Exists(n => Key(n) == Key(s.itemName))) list.Add(s.itemName.Trim());
            list.Sort(StringComparer.OrdinalIgnoreCase);
            return list;
        }
    }

    /// <summary>Sets a resource to an exact amount (0 removes it).</summary>
    public void SetItem(string itemName, int amount)
    {
        ItemStack stack = FindResource(itemName);
        if (amount <= 0) { if (stack != null) resources.Remove(stack); }
        else
        {
            if (stack == null) { stack = new ItemStack { itemName = itemName.Trim() }; resources.Add(stack); }
            stack.amount = maxStack > 0 ? Mathf.Min(amount, maxStack) : amount;
        }
        Recount();
    }

    // ---------------------------------------------------------------- picked-up world objects (for dropping again)

    // Inventory-only pickups (nuts, food...) are hidden instead of destroyed, so they can be dropped back into the world.
    readonly Dictionary<string, List<GameObject>> carriedObjects = new Dictionary<string, List<GameObject>>();

    /// <summary>Remembers the (now hidden) world object a resource came from.</summary>
    public void RegisterCarriedObject(string itemName, GameObject obj)
    {
        if (obj == null || string.IsNullOrWhiteSpace(itemName)) return;
        if (hotbar != null && !hotbar.HasBackpack && hotbar.AttachToStack(itemName, obj)) return;   // it went into a hand slot
        string key = Key(itemName);
        if (!carriedObjects.TryGetValue(key, out List<GameObject> list)) carriedObjects[key] = list = new List<GameObject>();
        list.Add(obj);
    }

    /// <summary>Every hidden world object kept in the bag (for saving the tools in it).</summary>
    public IEnumerable<GameObject> AllCarriedObjects()
    {
        foreach (List<GameObject> list in carriedObjects.Values)
            foreach (GameObject g in list) if (g != null) yield return g;
    }

    /// <summary>Takes back one hidden world object of this item (null if none were kept).</summary>
    public GameObject TakeCarriedObject(string itemName)
    {
        if (!carriedObjects.TryGetValue(Key(itemName), out List<GameObject> list)) return null;
        list.RemoveAll(o => o == null);
        if (list.Count == 0) return null;
        GameObject obj = list[list.Count - 1];
        list.RemoveAt(list.Count - 1);
        return obj;
    }

    ItemStack FindResource(string itemName)
    {
        string key = Key(itemName);
        foreach (ItemStack s in resources) if (s != null && Key(s.itemName) == key) return s;
        return null;
    }

    // ---------------------------------------------------------------- counting

    /// <summary>Rebuilds every count from the hotbar + resources and fires the events if anything changed.</summary>
    public void Recount()
    {
        var fresh = new Dictionary<string, int>();
        var freshNames = new Dictionary<string, string>();

        void Add(string name, int n)
        {
            if (string.IsNullOrWhiteSpace(name) || name == "-" || n <= 0) return;
            string key = Key(name);
            fresh[key] = (fresh.TryGetValue(key, out int c) ? c : 0) + n;
            if (!freshNames.ContainsKey(key)) freshNames[key] = name.Trim();
        }

        if (countHotbarItems && hotbar != null)
        {
            for (int i = 0; i < PlayerInventory.SlotCount; i++)
                if (!hotbar.IsSlotEmpty(i)) Add(hotbar.GetSlotName(i), hotbar.GetSlotCount(i));
            foreach (LiftableObject extra in hotbar.StoredItems) if (extra != null) Add(extra.objectName, 1); // extra copies in the bag
        }
        foreach (ItemStack s in resources) if (s != null) Add(s.itemName, s.amount);

        // What changed?
        var changed = new List<string>();
        foreach (var kv in fresh)
            if (!counts.TryGetValue(kv.Key, out int old) || old != kv.Value) changed.Add(kv.Key);
        foreach (var kv in counts)
            if (!fresh.ContainsKey(kv.Key)) changed.Add(kv.Key);

        // Remember names of items that just dropped to 0, for the event.
        var oldNames = new Dictionary<string, string>(displayNames);

        counts.Clear(); displayNames.Clear();
        foreach (var kv in fresh) { counts[kv.Key] = kv.Value; displayNames[kv.Key] = freshNames[kv.Key]; }

        if (changed.Count == 0) return;
        foreach (string key in changed)
        {
            string shown = displayNames.TryGetValue(key, out string n) ? n : (oldNames.TryGetValue(key, out string o) ? o : key);
            int count = counts.TryGetValue(key, out int c) ? c : 0;
            if (logChanges) Debug.Log($"[Inventory] {shown}: {count}", this);
            ItemCountChanged?.Invoke(shown, count);
        }
        InventoryChanged?.Invoke();
        onInventoryChanged?.Invoke();
    }

    string Key(string name) => name == null ? "" : (ignoreCase ? name.Trim().ToLowerInvariant() : name.Trim());

    void OnValidate()
    {
        // Edits to the Resources list in the Inspector (also in Play mode) update the counts.
        if (Application.isPlaying && isActiveAndEnabled) Recount();
    }
}

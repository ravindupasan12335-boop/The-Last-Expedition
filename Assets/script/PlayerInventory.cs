using UnityEngine;

/// <summary>
/// 4-slot hotbar for hand items (rock, spear, torch... any LiftableObject with "Hold In Hand" on, plus the axe).
///
/// - F on a hand item while already holding one: the held item is put away (it disappears) and the new one goes in hand.
/// - 1 / 2 / 3 / 4: take out the item in that slot (the current one is put away). Pressing the slot already in hand does nothing.
/// - G drop / throw: the item leaves its slot.
/// - All 4 slots full: picking up is refused.
/// - Picking up something you already have in a slot (a second rock, a second hammer...) doesn't take a new slot:
///   it goes into the inventory (Tab shows "Stone_10  x2"). Throw / drop the one in hand and the next one comes out.
/// Every change is printed to the Console.
///
/// Added automatically to the player by Cube_Player_Movement (or add it yourself to tune it).
/// </summary>
[DisallowMultipleComponent]
public class PlayerInventory : MonoBehaviour
{
    public const int SlotCount = 4;

    [Header("Keys")]
    public KeyCode[] slotKeys = { KeyCode.Alpha1, KeyCode.Alpha2, KeyCode.Alpha3, KeyCode.Alpha4 };

    [Header("Inventory window (Tab)")]
    [Tooltip("Add the item counter (InventoryItemCounter) and the Tab inventory window (InventoryUI) automatically if they aren't in the scene.")]
    public bool addInventoryWindow = true;

    [Header("Debug / HUD")]
    [Tooltip("Print every inventory change to the Console.")]
    public bool logToConsole = true;
    [Tooltip("Draw a simple 4-slot bar at the bottom of the screen.")]
    public bool showHud = true;

    class Slot
    {
        public LiftableObject item; // rock, spear, torch...
        public bool isAxe;          // the first-person view-model axe
        public bool IsEmpty => item == null && !isAxe;
        public string Name => isAxe ? "Axe" : (item != null ? item.objectName : "-");
        public void Clear() { item = null; isAxe = false; }
    }

    readonly Slot[] slots = new Slot[SlotCount];
    int activeSlot = 0;
    bool activeOut = false; // is the active slot's item in hand (true) or put away (false)

    Cube_Player_Movement player;
    FirstPersonViewModel viewModel;

    public int ActiveSlot => activeSlot;

    // Extra copies of items already in a slot (hidden, carried in the inventory).
    readonly System.Collections.Generic.List<LiftableObject> stored = new System.Collections.Generic.List<LiftableObject>();
    /// <summary>Extra copies carried in the inventory (not in a slot).</summary>
    public System.Collections.Generic.IReadOnlyList<LiftableObject> StoredItems => stored;

    // ---------------------------------------------------------------- read-only view (for InventoryItemCounter / UI)

    /// <summary>Fired whenever an item is picked up, dropped / thrown, or another slot is taken out.</summary>
    public event System.Action Changed;
    void NotifyChanged() => Changed?.Invoke();

    /// <summary>Name in that slot ("-" when empty).</summary>
    public string GetSlotName(int index) => index >= 0 && index < SlotCount ? slots[index].Name : "-";
    public bool IsSlotEmpty(int index) => index < 0 || index >= SlotCount || slots[index].IsEmpty;
    /// <summary>Is that slot's item currently in hand (not put away)?</summary>
    public bool IsSlotInHand(int index) => index == activeSlot && activeOut && !IsSlotEmpty(index);
    /// <summary>The world object in that slot (null for the axe or an empty slot).</summary>
    public LiftableObject GetSlotItem(int index) => index >= 0 && index < SlotCount ? slots[index].item : null;

    void Awake()
    {
        for (int i = 0; i < SlotCount; i++) slots[i] = new Slot();
        player = GetComponent<Cube_Player_Movement>();

        if (addInventoryWindow)
        {
            if (GetComponent<InventoryItemCounter>() == null) gameObject.AddComponent<InventoryItemCounter>();
            if (FindAnyObjectByType<InventoryUI>(FindObjectsInactive.Include) == null) gameObject.AddComponent<InventoryUI>();
        }
    }

    void Start()
    {
        // The axe may start in hand.
        if (ViewModel != null && ViewModel.IsEquipped)
        {
            slots[0].isAxe = true;
            activeSlot = 0;
            activeOut = true;
            Log("Start: Axe in slot 1");
        }
    }

    FirstPersonViewModel ViewModel
    {
        get
        {
            if (viewModel == null) viewModel = FindFirstObjectByType<FirstPersonViewModel>(FindObjectsInactive.Include);
            return viewModel;
        }
    }

    void Update()
    {
        RemoveItemsThatLeftTheHand();

        for (int i = 0; i < SlotCount && i < slotKeys.Length; i++)
        {
            if (GameInput.GetKeyDown(slotKeys[i])) SelectSlot(i);
        }
    }

    // ---------------------------------------------------------------- picking up

    /// <summary>F on a hand item (rock, spear, torch). Returns false when the inventory is full.</summary>
    public bool TryPickUp(LiftableObject obj)
    {
        if (obj == null || !obj.CanBeLiftedByRay()) return false;
        if (IndexOf(obj) >= 0 || stored.Contains(obj)) return false;

        // Already have one of these in a slot: carry this one in the inventory instead of using a new slot.
        if (IndexOfName(obj.objectName) >= 0)
        {
            Store(obj);
            Log($"Picked up {obj.objectName} -> inventory (you have {CountByName(obj.objectName)})");
            NotifyChanged();
            return true;
        }

        int target = FindSlotForNewItem();
        if (target < 0)
        {
            Log($"Inventory FULL - can't pick up {obj.objectName}. Drop something with G first.");
            return false;
        }

        PutAwayActive();
        player.TakeIntoHand(obj);
        if (!obj.IsHeld) { Log($"Could not pick up {obj.objectName}"); return false; }

        slots[target].item = obj;
        activeSlot = target;
        activeOut = true;
        Log($"Picked up {obj.objectName} -> slot {target + 1}");
        NotifyChanged();
        return true;
    }

    /// <summary>F on the axe lying in the world.</summary>
    public bool TryPickUpAxe(HandHeldItem worldAxe)
    {
        if (worldAxe == null || ViewModel == null) return false;
        if (IndexOfAxe() >= 0)
        {
            Log("You already carry an axe.");
            return false;
        }

        int target = FindSlotForNewItem();
        if (target < 0)
        {
            Log("Inventory FULL - can't pick up Axe. Drop something with G first.");
            return false;
        }

        PutAwayActive();
        ViewModel.Equip(worldAxe);

        slots[target].isAxe = true;
        activeSlot = target;
        activeOut = true;
        Log($"Picked up Axe -> slot {target + 1}");
        NotifyChanged();
        return true;
    }

    /// <summary>Puts the item in hand away (it disappears but stays in its slot). Hands become free.</summary>
    public void PutAwayActive()
    {
        if (!activeOut) return;
        Slot s = slots[activeSlot];
        if (s.isAxe && ViewModel != null) ViewModel.Stow();
        else if (s.item != null) player.StowHeldObject(s.item);
        activeOut = false;
    }

    // ---------------------------------------------------------------- 1 2 3 4

    public void SelectSlot(int index)
    {
        if (index < 0 || index >= SlotCount) return;
        if (player != null && player.IsPushingOrPullingObject) return;

        // Same number again while that item is already in hand: keep holding it.
        if (index == activeSlot && activeOut) return;

        player.ReleaseNonHandObject(); // carrying a box with both hands? let it go first
        PutAwayActive();
        activeSlot = index;

        Slot s = slots[index];
        if (s.IsEmpty)
        {
            Log($"Slot {index + 1} is empty - hands empty");
        }
        else
        {
            if (s.isAxe) ViewModel.TakeOut();
            else player.TakeOutStowed(s.item);
            activeOut = true;
            Log($"Took out {s.Name} (slot {index + 1})");
        }
        LogContents();
        NotifyChanged();
    }

    // ---------------------------------------------------------------- bookkeeping

    /// <summary>G drop / throw / destroyed: the item is no longer ours, so free its slot.</summary>
    void RemoveItemsThatLeftTheHand()
    {
        stored.RemoveAll(o => o == null);
        for (int i = 0; i < SlotCount; i++)
        {
            Slot s = slots[i];
            if (s.IsEmpty) continue;

            bool stillOurs;
            if (s.isAxe) stillOurs = ViewModel != null && (ViewModel.IsEquipped || ViewModel.IsStowed);
            else stillOurs = s.item != null && s.item.IsHeld; // stowed items stay "held" (just hidden)

            if (!stillOurs)
            {
                string name = s.Name;
                bool wasInHand = i == activeSlot && activeOut;
                s.Clear();
                if (i == activeSlot) activeOut = false;
                Log($"{name} left slot {i + 1} (dropped / thrown)");
                // Another one in the inventory? It takes the free slot (and comes into the hand if that one was in hand).
                LiftableObject next = TakeStored(name);
                if (next != null) RefillSlot(i, next, wasInHand);
                LogContents();
                NotifyChanged();
            }
        }
    }

    // ---------------------------------------------------------------- carried copies

    void Store(LiftableObject obj)
    {
        obj.gameObject.SetActive(false); // hidden: it is in the bag
        stored.Add(obj);
    }

    /// <summary>Takes one carried copy with this name out of the bag (still hidden). Null if none.</summary>
    LiftableObject TakeStored(string itemName)
    {
        for (int i = 0; i < stored.Count; i++)
        {
            LiftableObject o = stored[i];
            if (o != null && SameName(o.objectName, itemName)) { stored.RemoveAt(i); return o; }
        }
        return null;
    }

    void RefillSlot(int index, LiftableObject obj, bool intoHand)
    {
        Transform cam = player != null && player.GetComponentInChildren<Camera>() != null ? player.GetComponentInChildren<Camera>().transform : Camera.main != null ? Camera.main.transform : transform;
        obj.transform.position = cam.position + cam.forward * 0.5f - cam.up * 0.3f; // flies into the hand from here
        obj.gameObject.SetActive(true);
        if (intoHand && player != null && !player.IsHoldingLiftable)
        {
            player.TakeIntoHand(obj);
            if (obj.IsHeld)
            {
                slots[index].item = obj;
                activeSlot = index;
                activeOut = true;
                Log($"Took the next {obj.objectName} from the inventory -> slot {index + 1}");
                return;
            }
        }
        // Not into the hand: keep it in the bag.
        Store(obj);
    }

    /// <summary>How many items with this name you carry (slots + inventory).</summary>
    public int CountByName(string itemName)
    {
        int n = 0;
        for (int i = 0; i < SlotCount; i++) if (!slots[i].IsEmpty && SameName(slots[i].Name, itemName)) n++;
        foreach (LiftableObject o in stored) if (o != null && SameName(o.objectName, itemName)) n++;
        return n;
    }

    /// <summary>How many carried items (slots + inventory) match.</summary>
    public int CountMatching(System.Func<LiftableObject, bool> match)
    {
        int n = 0;
        for (int i = 0; i < SlotCount; i++) if (slots[i].item != null && match(slots[i].item)) n++;
        foreach (LiftableObject o in stored) if (o != null && match(o)) n++;
        return n;
    }

    /// <summary>
    /// Uses up one carried item that matches (e.g. a rock put into a campfire blueprint): the inventory copies are
    /// used first, then a slot that isn't in hand, then the one in hand. The item is destroyed. False if none.
    /// </summary>
    public bool TryConsume(System.Func<LiftableObject, bool> match)
    {
        for (int i = 0; i < stored.Count; i++)
        {
            LiftableObject o = stored[i];
            if (o == null || !match(o)) continue;
            stored.RemoveAt(i);
            Destroy(o.gameObject);
            NotifyChanged();
            return true;
        }
        int pick = -1;
        for (int i = 0; i < SlotCount; i++)
        {
            if (slots[i].item == null || !match(slots[i].item)) continue;
            if (pick < 0 || (IsSlotInHand(pick) && !IsSlotInHand(i))) pick = i;
        }
        if (pick < 0) return false;
        LiftableObject item = slots[pick].item;
        if (IsSlotInHand(pick)) { player.StowHeldObject(item); activeOut = false; }
        slots[pick].Clear();
        Destroy(item.gameObject);
        Log($"Used {item.objectName} from slot {pick + 1}");
        NotifyChanged();
        return true;
    }

    int IndexOfName(string itemName)
    {
        for (int i = 0; i < SlotCount; i++) if (slots[i].item != null && SameName(slots[i].item.objectName, itemName)) return i;
        return -1;
    }

    static bool SameName(string a, string b) =>
        string.Equals((a ?? "").Trim(), (b ?? "").Trim(), System.StringComparison.OrdinalIgnoreCase);

    /// <summary>The active slot if it is empty, otherwise the first empty one. -1 = full.</summary>
    int FindSlotForNewItem()
    {
        if (slots[activeSlot].IsEmpty) return activeSlot;
        for (int i = 0; i < SlotCount; i++) if (slots[i].IsEmpty) return i;
        return -1;
    }

    int IndexOf(LiftableObject obj)
    {
        for (int i = 0; i < SlotCount; i++) if (slots[i].item == obj) return i;
        return -1;
    }

    int IndexOfAxe()
    {
        for (int i = 0; i < SlotCount; i++) if (slots[i].isAxe) return i;
        return -1;
    }

    void Log(string msg)
    {
        if (logToConsole) Debug.Log($"[Inventory] {msg}", this);
    }

    void LogContents()
    {
        if (!logToConsole) return;
        var sb = new System.Text.StringBuilder("[Inventory] ");
        for (int i = 0; i < SlotCount; i++)
        {
            bool inHand = i == activeSlot && activeOut;
            sb.Append(i == activeSlot ? "[" : " ").Append(i + 1).Append(": ").Append(slots[i].Name);
            if (inHand) sb.Append(" (in hand)");
            sb.Append(i == activeSlot ? "]" : " ").Append("  ");
        }
        Debug.Log(sb.ToString(), this);
    }

    void OnGUI()
    {
        if (!showHud) return;
        const float w = 110f, h = 34f, gap = 6f;
        float total = SlotCount * w + (SlotCount - 1) * gap;
        float x = (Screen.width - total) * 0.5f;
        float y = Screen.height - h - 20f;
        for (int i = 0; i < SlotCount; i++)
        {
            Rect r = new Rect(x + i * (w + gap), y, w, h);
            bool sel = i == activeSlot;
            GUI.color = sel ? (activeOut ? new Color(1f, 0.85f, 0.3f) : new Color(0.8f, 0.8f, 0.8f)) : new Color(1f, 1f, 1f, 0.6f);
            GUI.Box(r, $"{i + 1}  {slots[i].Name}");
        }
        GUI.color = Color.white;
    }
}

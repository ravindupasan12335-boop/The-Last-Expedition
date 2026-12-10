using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The 4 hand slots (hotbar), shown at the bottom of the screen and above the item picture in the inventory window.
///
/// - A slot holds either a HAND item (rock, coconut, spear, torch, the axe...) or a STACK of anything else
///   (palm leaves, sticks... put there by dragging in the inventory window). Only hand items can be held:
///   pressing the number of a slot with a stack in it does nothing.
/// - Hand items can only be held from one of these slots.
/// - F on a hand item: it goes into a free slot and into your hand. Already have one in a slot, or all 4 slots full:
///   it goes into the bag (the inventory grid) instead.
/// - NO BACKPACK (BackpackObject not found yet): there is no bag. Everything has to fit in the 4 slots: small items
///   (sticks, nuts, batteries...) stack in a slot ("Stick x5"), and when all 4 slots are full nothing more can be
///   picked up. Finding the backpack unlocks the bag (the inventory grid).
/// - 1 / 2 / 3 / 4: take out the item in that slot (the current one is put away).
/// - G drop / throw: the item leaves its slot (the next one of the same kind comes out of the bag).
/// - F while holding a coconut: it is put in the bag.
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
        public LiftableObject item;   // rock, coconut, spear, torch...
        public bool isAxe;            // the first-person view-model axe
        public string resName;        // a stack of a non-holdable item (palm leaves...)
        public int resCount;
        public List<GameObject> resObjects = new List<GameObject>(); // their hidden world objects (for dropping)

        public bool IsResource => item == null && !isAxe && resCount > 0;
        public bool IsHoldable => item != null || isAxe;
        public bool IsEmpty => !IsHoldable && !IsResource;
        public string Name => isAxe ? "Axe" : item != null ? item.objectName : IsResource ? resName : "-";
        public int Count => IsResource ? resCount : IsEmpty ? 0 : 1;
        public void Clear() { item = null; isAxe = false; resName = null; resCount = 0; resObjects = new List<GameObject>(); }
    }

    Slot[] slots = new Slot[SlotCount];
    int activeSlot = 0;
    bool activeOut = false; // is the active slot's item in hand (true) or put away (false)

    Cube_Player_Movement player;
    FirstPersonViewModel viewModel;
    InventoryItemCounter counter;

    public int ActiveSlot => activeSlot;

    /// <summary>Has the player found the backpack? Without it there is no bag, only the 4 slots.</summary>
    public bool HasBackpack => BackpackObject.Unlocked;

    /// <summary>Called by BackpackObject when the backpack is picked up (or a save game changes it).</summary>
    public void OnBackpackChanged()
    {
        Log(HasBackpack ? "Backpack found: the bag (inventory grid) is unlocked" : "No backpack: only the 4 hand slots");
        NotifyChanged();
    }

    static void ShowSlotsFull() => BuildingPlacer.ShowMessage("Hand slots full - find a backpack to carry more", 2f);

    /// <summary>
    /// No backpack: a stackable item (stick, nut...) goes into a hand slot instead of the bag. Joins a slot that
    /// already has that item, otherwise takes an empty slot (not the one in hand if another is free).
    /// Returns how many were added (0 = all slots full).
    /// </summary>
    public int AddStackToSlots(string itemName, int amount)
    {
        if (string.IsNullOrWhiteSpace(itemName) || amount <= 0) return 0;
        int target = -1;
        for (int i = 0; i < SlotCount && target < 0; i++)
            if (slots[i].IsResource && SameName(slots[i].resName, itemName)) target = i;
        for (int i = 0; i < SlotCount && target < 0; i++)
            if (i != activeSlot && slots[i].IsEmpty) target = i;
        if (target < 0 && slots[activeSlot].IsEmpty) target = activeSlot;
        if (target < 0) { ShowSlotsFull(); Log($"Hand slots full - can't pick up {itemName}"); return 0; }

        Slot s = slots[target];
        if (!s.IsResource) { s.resName = itemName.Trim(); s.resCount = 0; s.resObjects = new List<GameObject>(); }
        s.resCount += amount;
        Log($"{itemName} x{amount} -> slot {target + 1} (now {s.resCount})");
        NotifyChanged();
        return amount;
    }

    /// <summary>No backpack: remembers the hidden world object of a stack in a slot (so it can be dropped again).</summary>
    public bool AttachToStack(string itemName, GameObject obj)
    {
        if (obj == null) return false;
        foreach (Slot s in slots)
        {
            if (!s.IsResource || !SameName(s.resName, itemName)) continue;
            s.resObjects.Add(obj);
            return true;
        }
        return false;
    }

    // Old "spare copies" list. New spares go into the bag (InventoryItemCounter) instead; kept for compatibility.
    readonly List<LiftableObject> stored = new List<LiftableObject>();
    /// <summary>Extra copies carried outside the slots (old system, normally empty).</summary>
    public IReadOnlyList<LiftableObject> StoredItems => stored;

    // ---------------------------------------------------------------- read-only view (for InventoryItemCounter / UI)

    /// <summary>Fired whenever an item is picked up, dropped / thrown, moved, or another slot is taken out.</summary>
    public event System.Action Changed;
    void NotifyChanged() => Changed?.Invoke();
    /// <summary>Tell the inventory window something changed (e.g. a carried item's name changed).</summary>
    public void NotifyItemsChanged() => NotifyChanged();

    /// <summary>Name in that slot ("-" when empty).</summary>
    public string GetSlotName(int index) => Valid(index) ? slots[index].Name : "-";
    /// <summary>How many are in that slot (a stack can be more than 1).</summary>
    public int GetSlotCount(int index) => Valid(index) ? slots[index].Count : 0;
    public bool IsSlotEmpty(int index) => !Valid(index) || slots[index].IsEmpty;
    /// <summary>Can the item in that slot be held in the hand?</summary>
    public bool IsSlotHoldable(int index) => Valid(index) && slots[index].IsHoldable;
    /// <summary>Is that slot's item currently in hand (not put away)?</summary>
    public bool IsSlotInHand(int index) => index == activeSlot && activeOut && IsSlotHoldable(index);
    /// <summary>The world object in that slot (null for the axe, a stack or an empty slot).</summary>
    public LiftableObject GetSlotItem(int index) => Valid(index) ? slots[index].item : null;

    static bool Valid(int index) => index >= 0 && index < SlotCount;

    /// <summary>
    /// The inventory counter belongs on the player. A copy sitting on some other object in the scene (e.g. one
    /// added to a prop by mistake) splits the inventory in two: pickups go to the player's counter while the HUD
    /// "+1 item" pop-up, the bag window, crafting etc. may read the other one and never see them. Remove those.
    /// Done immediately (not Destroy) so nothing finds the stray one in its Start this frame.
    /// </summary>
    void RemoveStrayCounters()
    {
        foreach (InventoryItemCounter c in FindObjectsByType<InventoryItemCounter>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (c == null || c.gameObject == gameObject) continue;
            if (c.GetComponent<PlayerInventory>() != null) continue;
            Debug.LogWarning($"PlayerInventory: removed a stray InventoryItemCounter on '{c.gameObject.name}' - the player's counter is the only inventory. Remove it from that object in the scene.", c.gameObject);
            DestroyImmediate(c);
        }
    }

    void Awake()
    {
        for (int i = 0; i < SlotCount; i++) slots[i] = new Slot();
        player = GetComponent<Cube_Player_Movement>();

        RemoveStrayCounters();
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

    /// <summary>The bag (the inventory grid's item counts).</summary>
    InventoryItemCounter Bag
    {
        get
        {
            if (counter == null) counter = GetComponent<InventoryItemCounter>();
            if (counter == null) counter = FindAnyObjectByType<InventoryItemCounter>();
            return counter;
        }
    }

    void Update()
    {
        RemoveItemsThatLeftTheHand();

        if (InventoryUI.AnyOpen) return; // number keys don't switch items while a menu is open
        for (int i = 0; i < SlotCount && i < slotKeys.Length; i++)
        {
            if (GameInput.GetKeyDown(slotKeys[i])) SelectSlot(i);
        }
    }

    // ---------------------------------------------------------------- picking up

    /// <summary>F on a hand item (rock, coconut, spear, torch). Returns false if it couldn't be taken.</summary>
    public bool TryPickUp(LiftableObject obj)
    {
        if (obj == null || !obj.CanBeLiftedByRay()) return false;
        if (IndexOf(obj) >= 0 || stored.Contains(obj)) return false;

        int target = FindSlotForNewItem();
        if (!HasBackpack && target < 0) { ShowSlotsFull(); Log($"Hand slots full - can't pick up {obj.objectName}"); return false; }

        // Already have one of these in a slot, or no free slot: it goes into the bag (only with the backpack).
        if (HasBackpack && (IndexOfName(obj.objectName) >= 0 || target < 0))
        {
            if (!PutInBag(obj)) { Log($"Can't pick up {obj.objectName}"); return false; }
            Log($"Picked up {obj.objectName} -> bag (you have {CountByName(obj.objectName)})"); PlayerAudio.Pickup(obj.objectName);
            BuildingPlacer.ShowMessage($"{obj.objectName} -> inventory", 1.5f);
            return true;
        }

        PutAwayActive();
        player.TakeIntoHand(obj);
        if (!obj.IsHeld) { Log($"Could not pick up {obj.objectName}"); return false; }

        slots[target].item = obj;
        activeSlot = target;
        activeOut = true;
        Log($"Picked up {obj.objectName} -> slot {target + 1}"); PlayerAudio.Pickup(obj.objectName);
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
            Log("Hand slots FULL - can't pick up Axe. Free a slot first.");
            BuildingPlacer.ShowMessage("Hand slots full - free one for the axe", 2f);
            return false;
        }

        PutAwayActive();
        ViewModel.Equip(worldAxe);

        slots[target].isAxe = true;
        activeSlot = target;
        activeOut = true;
        Log($"Picked up Axe -> slot {target + 1}"); PlayerAudio.Pickup("Axe");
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
        if (!Valid(index)) return;
        if (player != null && player.IsPushingOrPullingObject) return;

        // Same number again while that item is already in hand: keep holding it.
        if (index == activeSlot && activeOut) return;

        Slot s = slots[index];
        if (s.IsResource)
        {
            // Palm leaves etc. can sit in a slot but can't be held.
            BuildingPlacer.ShowMessage($"{s.resName} can't be held", 1.5f);
            Log($"Slot {index + 1}: {s.resName} can't be held");
            return;
        }

        player.ReleaseNonHandObject(); // carrying a box with both hands? let it go first
        PutAwayActive();
        activeSlot = index;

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
            if (!s.IsHoldable) continue;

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
                // Another one in the bag? It takes the free slot (and comes into the hand if that one was in hand).
                LiftableObject next = TakeSpare(name);
                if (next != null) RefillSlot(i, next, wasInHand);
                LogContents();
                NotifyChanged();
            }
        }
    }

    // ---------------------------------------------------------------- the bag

    /// <summary>Hides a hand item and counts it in the bag (the inventory grid).</summary>
    bool PutInBag(LiftableObject obj)
    {
        InventoryItemCounter bag = Bag;
        if (bag == null || obj == null || !HasBackpack) return false;
        obj.gameObject.SetActive(false);
        bag.AddItem(obj.objectName, 1);
        bag.RegisterCarriedObject(obj.objectName, obj.gameObject);
        return true;
    }

    /// <summary>Takes one hand item with this name out of the bag (still hidden). Null if none.</summary>
    LiftableObject TakeSpare(string itemName)
    {
        for (int i = 0; i < stored.Count; i++)
        {
            LiftableObject o = stored[i];
            if (o != null && SameName(o.objectName, itemName)) { stored.RemoveAt(i); return o; }
        }

        InventoryItemCounter bag = Bag;
        if (bag == null || bag.GetResourceCount(itemName) <= 0) return null;
        GameObject go = bag.TakeCarriedObject(itemName);
        LiftableObject l = go != null ? go.GetComponent<LiftableObject>() : null;
        if (l == null)
        {
            if (go != null) bag.RegisterCarriedObject(itemName, go);
            return null;
        }
        bag.RemoveItem(itemName, 1);
        return l;
    }

    void RefillSlot(int index, LiftableObject obj, bool intoHand)
    {
        Transform cam = CameraTransform();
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
                Log($"Took the next {obj.objectName} from the bag -> slot {index + 1}");
                return;
            }
        }
        // Not into the hand: put it in the slot, put away.
        if (!PutInSlotStowed(index, obj)) PutInBag(obj);
    }

    Transform CameraTransform()
    {
        Camera c = player != null ? player.GetComponentInChildren<Camera>() : null;
        if (c == null) c = Camera.main;
        return c != null ? c.transform : transform;
    }

    /// <summary>Makes a (hidden) hand item a put-away item in this slot without touching what is in the hand now.</summary>
    bool PutInSlotStowed(int index, LiftableObject obj)
    {
        if (!Valid(index) || !slots[index].IsEmpty || obj == null || !obj.holdInHand) return false;
        Transform cam = CameraTransform();
        obj.transform.position = cam.position + cam.forward * 0.5f - cam.up * 0.3f;
        obj.gameObject.SetActive(true);
        obj.PickUp(player != null ? player.gameObject : null);
        if (!obj.IsHeld) { obj.gameObject.SetActive(false); return false; }
        player.StowHeldObject(obj); // hidden, still "held": comes out with its number key
        slots[index].item = obj;
        return true;
    }

    // ---------------------------------------------------------------- moving between the bag and the slots (inventory window)

    /// <summary>
    /// Drag from the bag onto slot <paramref name="index"/>. A hand item (coconut, rock...) moves ONE into the slot,
    /// anything else moves its whole stack. Whatever was in the slot goes back to the bag.
    /// </summary>
    public bool MoveBagToSlot(string itemName, int index)
    {
        InventoryItemCounter bag = Bag;
        if (!Valid(index) || bag == null || bag.GetResourceCount(itemName) <= 0) return false;
        if (!slots[index].IsEmpty && !MoveSlotToBag(index)) return false;

        GameObject first = bag.TakeCarriedObject(itemName);
        LiftableObject hand = first != null ? first.GetComponent<LiftableObject>() : null;

        if (hand != null && hand.holdInHand)
        {
            if (!bag.RemoveItem(itemName, 1)) { bag.RegisterCarriedObject(itemName, first); return false; }
            if (!PutInSlotStowed(index, hand)) { PutInBag(hand); return false; }
            Log($"{itemName}: bag -> slot {index + 1}");
        }
        else
        {
            // A stack: every one of them (and their hidden objects) moves into the slot.
            var objects = new List<GameObject>();
            if (first != null) objects.Add(first);
            GameObject more;
            while ((more = bag.TakeCarriedObject(itemName)) != null) objects.Add(more);
            int count = bag.GetResourceCount(itemName);
            if (!bag.RemoveItem(itemName, count))
            {
                foreach (GameObject o in objects) bag.RegisterCarriedObject(itemName, o);
                return false;
            }
            Slot s = slots[index];
            s.resName = itemName;
            s.resCount = count;
            s.resObjects = objects;
            Log($"{itemName} x{count}: bag -> slot {index + 1}");
        }
        LogContents();
        NotifyChanged();
        return true;
    }

    /// <summary>Drag a slot back into the bag (also F on a held coconut). The axe can't go in the bag.</summary>
    public bool MoveSlotToBag(int index)
    {
        if (!Valid(index)) return false;
        Slot s = slots[index];
        if (s.IsEmpty) return true;
        if (!HasBackpack) { BuildingPlacer.ShowMessage("No bag yet - find a backpack", 1.5f); return false; }
        if (s.isAxe)
        {
            BuildingPlacer.ShowMessage("The axe stays in a hand slot", 1.5f);
            return false;
        }
        if (s.item != null) return MoveToBag(s.item, Bag);

        InventoryItemCounter bag = Bag;
        if (bag == null) return false;
        string n = s.resName;
        int c = s.resCount;
        List<GameObject> objects = s.resObjects;
        s.Clear();
        bag.AddItem(n, c);
        foreach (GameObject o in objects) if (o != null) bag.RegisterCarriedObject(n, o);
        Log($"{n} x{c}: slot {index + 1} -> bag");
        NotifyChanged();
        return true;
    }

    /// <summary>Moves a hand item out of its slot into the bag (hidden, counted by name).</summary>
    public bool MoveToBag(LiftableObject obj, InventoryItemCounter bag)
    {
        if (obj == null || bag == null) return false;
        if (!HasBackpack) { BuildingPlacer.ShowMessage("No bag yet - find a backpack", 1.5f); return false; }
        int idx = IndexOf(obj);
        if (idx >= 0)
        {
            if (IsSlotInHand(idx)) { player.StowHeldObject(obj); activeOut = false; }
            slots[idx].Clear();
        }
        else if (!stored.Remove(obj)) return false;

        obj.gameObject.SetActive(false);
        obj.Drop(); // no longer held: back to a normal world object (still hidden)
        obj.gameObject.SetActive(false);
        bag.AddItem(obj.objectName, 1);
        bag.RegisterCarriedObject(obj.objectName, obj.gameObject);
        Log($"Put {obj.objectName} in the bag");
        LogContents();
        NotifyChanged();
        return true;
    }

    // ---------------------------------------------------------------- part of a stack (backpack shortcuts: split, shift-click)

    /// <summary>Is that slot a stack of a non-holdable item (sticks, leaves...)?</summary>
    public bool IsSlotStack(int index) => Valid(index) && slots[index].IsResource;

    /// <summary>
    /// Takes <paramref name="amount"/> out of a stack slot, with their hidden world objects (split exactly, see
    /// InventoryActions.TakeObjects). The slot empties when nothing is left. Returns how many were taken.
    /// </summary>
    public int TakeFromStack(int index, int amount, List<GameObject> objectsOut)
    {
        if (!IsSlotStack(index) || amount <= 0) return 0;
        Slot s = slots[index];
        int take = Mathf.Min(amount, s.resCount);
        InventoryActions.TakeObjects(s.resObjects, take, objectsOut);
        s.resCount -= take;
        string n = s.resName;
        if (s.resCount <= 0)
        {
            foreach (GameObject o in s.resObjects) if (o != null) objectsOut.Add(o);   // nothing may be left behind
            s.Clear();
        }
        Log($"{n} x{take}: taken from slot {index + 1}");
        NotifyChanged();
        return take;
    }

    /// <summary>Puts a stack into a slot that is empty or already holds the same stack. False if the slot holds something else.</summary>
    public bool PutStack(int index, string itemName, int amount, List<GameObject> objects)
    {
        if (!Valid(index) || amount <= 0 || string.IsNullOrWhiteSpace(itemName)) return false;
        Slot s = slots[index];
        if (s.IsEmpty) { s.Clear(); s.resName = itemName.Trim(); }
        else if (!s.IsResource || !SameName(s.resName, itemName)) return false;
        s.resCount += amount;
        if (objects != null) foreach (GameObject o in objects) if (o != null) s.resObjects.Add(o);
        Log($"{itemName} x{amount} -> slot {index + 1} (now {s.resCount})");
        NotifyChanged();
        return true;
    }

    /// <summary>Drag one slot onto another: they swap. What was in hand stays in hand.</summary>
    public void SwapSlots(int a, int b)
    {
        if (!Valid(a) || !Valid(b) || a == b) return;
        Slot t = slots[a]; slots[a] = slots[b]; slots[b] = t;
        if (activeSlot == a) activeSlot = b;
        else if (activeSlot == b) activeSlot = a;
        Log($"Swapped slot {a + 1} and slot {b + 1}");
        LogContents();
        NotifyChanged();
    }

    /// <summary>Stack items (palm leaves...) of this name sitting in the slots.</summary>
    public int StackCountInSlots(string itemName)
    {
        int n = 0;
        foreach (Slot s in slots) if (s.IsResource && SameName(s.resName, itemName)) n += s.resCount;
        return n;
    }

    /// <summary>Uses up stack items from the slots (crafting). Returns how many were taken.</summary>
    public int TakeStackFromSlots(string itemName, int amount)
    {
        int taken = 0;
        foreach (Slot s in slots)
        {
            if (taken >= amount) break;
            if (!s.IsResource || !SameName(s.resName, itemName)) continue;
            int take = Mathf.Min(amount - taken, s.resCount);
            s.resCount -= take;
            taken += take;
            while (s.resObjects.Count > s.resCount)
            {
                GameObject o = s.resObjects[s.resObjects.Count - 1];
                s.resObjects.RemoveAt(s.resObjects.Count - 1);
                if (o != null) Destroy(o);
            }
            if (s.resCount <= 0) s.Clear();
        }
        if (taken > 0) NotifyChanged();
        return taken;
    }

    /// <summary>How many items with this name you carry in the slots (hand items + stacks).</summary>
    public int CountByName(string itemName)
    {
        int n = 0;
        for (int i = 0; i < SlotCount; i++) if (!slots[i].IsEmpty && SameName(slots[i].Name, itemName)) n += slots[i].Count;
        foreach (LiftableObject o in stored) if (o != null && SameName(o.objectName, itemName)) n++;
        if (Bag != null) n += Bag.GetResourceCount(itemName);
        return n;
    }

    /// <summary>How many carried hand items (slots + old spares) match.</summary>
    public int CountMatching(System.Func<LiftableObject, bool> match)
    {
        int n = 0;
        for (int i = 0; i < SlotCount; i++) if (slots[i].item != null && match(slots[i].item)) n++;
        foreach (LiftableObject o in stored) if (o != null && match(o)) n++;
        return n;
    }

    /// <summary>
    /// Uses up one carried hand item that matches (e.g. a rock put into a campfire blueprint, an eaten coconut):
    /// old spares first, then a slot that isn't in hand, then the one in hand. The item is destroyed. False if none.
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

    /// <summary>A carried hand item with this name (slots first, then old spares). Null if none.</summary>
    public LiftableObject FindCarriedByName(string itemName)
    {
        for (int i = 0; i < SlotCount; i++)
            if (slots[i].item != null && SameName(slots[i].item.objectName, itemName)) return slots[i].item;
        foreach (LiftableObject o in stored)
            if (o != null && SameName(o.objectName, itemName)) return o;
        return null;
    }

    // ---------------------------------------------------------------- dropping from the inventory window

    /// <summary>
    /// Drops everything in this slot on the ground (dragged out of the inventory window).
    /// <paramref name="positionFor"/> gives the spot for the n-th dropped object. Returns how many were dropped.
    /// </summary>
    public int DropSlot(int index, System.Func<int, Vector3> positionFor, Vector3 velocity)
    {
        if (!Valid(index)) return 0;
        Slot s = slots[index];
        if (s.IsEmpty) return 0;

        if (s.IsResource)
        {
            int dropped = 0, n = 0;
            foreach (GameObject o in s.resObjects)
            {
                if (o == null) continue;
                InventoryItemObject pickup = o.GetComponent<InventoryItemObject>();
                int amount = pickup != null ? Mathf.Max(1, pickup.amount) : 1;
                if (pickup != null) pickup.ReturnToWorld(positionFor(n), Quaternion.identity, velocity, player != null ? player.transform : transform);
                else PlaceInWorld(o, positionFor(n), velocity);
                dropped += amount;
                n++;
            }
            s.resObjects = new List<GameObject>();
            s.resCount -= dropped;
            string name = s.resName;
            if (s.resCount <= 0) s.Clear();
            else Log($"{s.resCount} {name} had nothing to drop and stay in slot {index + 1}");
            NotifyChanged();
            return dropped;
        }

        return DropFromSlot(index, positionFor(0), velocity) ? 1 : 0;
    }

    /// <summary>Drops one hand item with this name (old spares first, then a slot that isn't in hand). False if none.</summary>
    public bool DropOneByName(string itemName, Vector3 position, Vector3 velocity)
    {
        for (int i = 0; i < stored.Count; i++)
        {
            LiftableObject o = stored[i];
            if (o == null || !SameName(o.objectName, itemName) || StoryItem.BlocksDrop(o, false)) continue;
            stored.RemoveAt(i);
            PlaceInWorld(o.gameObject, position, velocity);
            NotifyChanged();
            return true;
        }
        int pick = -1;
        for (int i = 0; i < SlotCount; i++)
        {
            if (!slots[i].IsHoldable || !SameName(slots[i].Name, itemName) || StoryItem.BlocksDrop(slots[i].item, false)) continue;
            if (pick < 0 || (IsSlotInHand(pick) && !IsSlotInHand(i))) pick = i;
        }
        return pick >= 0 && DropFromSlot(pick, position, velocity);
    }

    bool DropFromSlot(int index, Vector3 position, Vector3 velocity)
    {
        Slot s = slots[index];
        if (s.item != null && StoryItem.BlocksDrop(s.item)) return false;   // story items stay with the player
        bool inHand = IsSlotInHand(index);
        string itemName = s.Name;
        if (s.isAxe)
        {
            if (ViewModel == null) return false;
            if (!inHand) ViewModel.TakeOut();
            player.DropRightHandItem();
            s.Clear();
            if (index == activeSlot) activeOut = false;
        }
        else if (s.item != null)
        {
            LiftableObject item = s.item;
            if (inHand) player.DropHeldLiftable();
            s.Clear();
            if (index == activeSlot) activeOut = false;
            item.Drop();
            PlaceInWorld(item.gameObject, position, velocity);
        }
        else return false;

        Log($"Dropped {itemName} from slot {index + 1}");
        LogContents();
        NotifyChanged();
        return true;
    }

    /// <summary>Puts a dropped object in the world near this spot, on top of the ground (never inside a slope / rock / wall).</summary>
    void PlaceInWorld(GameObject obj, Vector3 position, Vector3 velocity)
    {
        Camera c = Camera.main;
        Transform playerRoot = player != null ? player.transform : transform;
        DropPlacement.Place(obj, position, obj.transform.rotation, velocity,
                            c != null ? c.transform.position : (Vector3?)null, playerRoot);
    }

    // ---------------------------------------------------------------- helpers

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
            sb.Append(i == activeSlot ? "[" : " ").Append(i + 1).Append(": ").Append(SlotLabel(i));
            if (inHand) sb.Append(" (in hand)");
            sb.Append(i == activeSlot ? "]" : " ").Append("  ");
        }
        Debug.Log(sb.ToString(), this);
    }

    string SlotLabel(int i) => slots[i].IsResource ? $"{slots[i].resName} x{slots[i].resCount}" : slots[i].Name;

    void OnGUI()
    {
        if (!showHud || MenuHud.HideHud) return;   // the menu's blurred background shows it instead
        const float w = 110f, h = 34f, gap = 6f;
        float total = SlotCount * w + (SlotCount - 1) * gap;
        float x = (Screen.width - total) * 0.5f;
        float y = Screen.height - h - 20f;
        for (int i = 0; i < SlotCount; i++)
        {
            Rect r = new Rect(x + i * (w + gap), y, w, h);
            bool sel = i == activeSlot;
            GUI.color = sel ? (activeOut ? new Color(1f, 0.85f, 0.3f) : new Color(0.8f, 0.8f, 0.8f)) : new Color(1f, 1f, 1f, 0.6f);
            GUI.Box(r, $"{i + 1}  {SlotLabel(i)}");
            LiftableObject it = slots[i].item;
            if (it != null && it.HasDurability)
            {
                // durability bar along the bottom of the slot (green -> red)
                float f = it.DurabilityFraction;
                Rect bar = new Rect(r.x + 6f, r.yMax - 7f, r.width - 12f, 3f);
                GUI.color = new Color(0f, 0f, 0f, 0.6f);
                GUI.DrawTexture(bar, Texture2D.whiteTexture);
                GUI.color = Color.Lerp(new Color(0.9f, 0.25f, 0.15f), new Color(0.35f, 0.85f, 0.3f), f);
                GUI.DrawTexture(new Rect(bar.x, bar.y, bar.width * f, bar.height), Texture2D.whiteTexture);
            }
        }
        GUI.color = Color.white;
    }
}

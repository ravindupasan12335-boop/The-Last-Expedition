using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// The inventory window (Tab).
///   Left: the BAG grid (everything you carry that isn't in a hand slot), one slot per item with its count.
///         Only once the BACKPACK is found: before that the grid is hidden and everything goes in the hand slots.
///   Right: the 4 HAND SLOTS (the same 4 slots shown at the bottom of the screen while playing), above the item
///          picture / details. Only hand items (rock, coconut, axe...) in these slots can be held (keys 1-4).
/// Click a slot to see its name, picture and description (from its InventoryItemData in Resources/Items).
/// While it is open the mouse cursor is free and the player stands still.
/// Drag (hold left click) to move items:
///   bag -> bag: move / swap.   bag -> hand slot: a hand item moves one, anything else moves its whole stack.
///   hand slot -> bag: back into the bag.   hand slot -> hand slot: swap.
///   let go away from all slots: drop it on the ground in front of the player.
/// Food / drink / medicine in the bag: double click (or right click) the slot, or press the Use Key.
/// Coconuts are drunk / eaten only from the hand (right click while holding one).
/// The Crafting button (or B) opens the crafting menu.
/// STORY ITEMS (under the item picture): the crafting book, the video camera... (objects with a Story Item script)
/// once found. Click one to read about it, double click (or Inspect) to look at it in 3D. They can't be dropped.
/// </summary>
public class InventoryUIController : MonoBehaviour
{
    [Header("Grid Setup")]
    [SerializeField] private InventorySlotUI slotPrefab;
    [SerializeField] private Transform gridContainer;
    [SerializeField] private int totalSlots = 24;

    [Header("Details Panel References")]
    [SerializeField] private TextMeshProUGUI itemNameText;
    [SerializeField] private Image itemPreviewIcon;
    [SerializeField] private TextMeshProUGUI itemDescriptionText;

    [Header("Starting Items (only shown when there is no player inventory, e.g. a UI test scene)")]
    [SerializeField] private List<InventoryItemData> items = new List<InventoryItemData>();

    [Header("Tab Toggle Settings")]
    [SerializeField] private GameObject panelContent;
    [SerializeField] private GameObject mainHudContainer;
    [SerializeField] private bool startClosed = true;

    [Header("Using items")]
    [Tooltip("Eat / drink / use the selected bag item while the inventory is open.")]
    [SerializeField] private KeyCode useKey = KeyCode.E;

    [Header("Hand slots (above the item picture)")]
    [Tooltip("Size of each of the 4 hand slots (pixels, before canvas scaling).")]
    [SerializeField] private float handSlotSize = 120f;
    [SerializeField] private float handSlotGap = 14f;
    [Tooltip("Space between the hand slots and the details panel below them.")]
    [SerializeField] private float handSlotsAboveDetails = 24f;

    [Header("Drag & drop")]
    [Tooltip("Letting go of a dragged item further than this (pixels) from every slot drops it on the ground.")]
    [SerializeField] private float dropOutsideMargin = 24f;
    [Tooltip("How far in front of the player dropped items land.")]
    [SerializeField] private float dropForwardDistance = 1.2f;
    [Tooltip("Size of the item picture that follows the mouse while dragging.")]
    [SerializeField] private float dragIconSize = 110f;

    [Header("Crafting")]
    [Tooltip("Button that opens the crafting menu. Empty = one is made in the top-right of the panel.")]
    [SerializeField] private Button craftingButton;

    [Header("Story items (below the item picture)")]
    [SerializeField] private int storySlotCount = 4;
    [SerializeField] private float storySlotSize = 100f;
    [SerializeField] private float storySlotGap = 12f;
    [Tooltip("Space between the details panel and the story item row below it.")]
    [SerializeField] private float storyRowBelowDetails = 48f;

    // Bag slots are indices 0 .. totalSlots-1, the 4 hand slots come after them.
    private readonly List<InventorySlotUI> spawnedSlots = new List<InventorySlotUI>(); // bag
    private readonly List<InventorySlotUI> handSlots = new List<InventorySlotUI>();
    private readonly List<InventorySlotUI> allSlots = new List<InventorySlotUI>();
    // Which item name sits in which bag slot (null = empty). Kept between refreshes so items stay where you put them.
    private string[] slotAssignment;
    private int selectedSlotIndex = 0;
    // Story items: their slots are numbered StoryBase + i (they don't take part in drag & drop).
    const int StoryBase = 1000;
    private readonly List<InventorySlotUI> storySlots = new List<InventorySlotUI>();
    private List<StoryItem> storyOwned = new List<StoryItem>();
    private readonly Dictionary<StoryItem, InventoryItemData> storyData = new Dictionary<StoryItem, InventoryItemData>();
    private int selectedStory = -1;
    private Button inspectButton;
    private int hoveredSlotIndex = -1;
    private bool isOpen;
    private GameObject bagLockedLabel;
    private InventoryItemCounter counter;
    private PlayerInventory hotbar;

    // Dragging
    private int dragFromIndex = -1;
    private RectTransform dragIcon;
    private Canvas rootCanvas;

    public bool IsOpen => isOpen;

    bool IsHand(int index) => index >= totalSlots && index < totalSlots + PlayerInventory.SlotCount;
    int HandIndex(int index) => index - totalSlots;

    private void Awake()
    {
        BuildGrid();
    }

    private void Start()
    {
        BuildHandSlots();
        BuildStoryRow();
        StoryItem.Changed += RefreshInventoryUI;
        HookCounter();
        MakeCraftingButton();
        RefreshInventoryUI();
        SelectSlot(0);
        SetInventoryOpen(!startClosed);
    }

    private void OnDestroy()
    {
        if (counter != null) counter.InventoryChanged -= RefreshInventoryUI;
        if (hotbar != null) hotbar.Changed -= RefreshInventoryUI;
        StoryItem.Changed -= RefreshInventoryUI;
        StoryItemInspector.Close();
        if (isOpen) InventoryUI.OtherMenuOpen = false;
    }

    void HookCounter()
    {
        if (counter == null)
        {
            counter = FindAnyObjectByType<InventoryItemCounter>();
            if (counter != null) counter.InventoryChanged += RefreshInventoryUI;
        }
        if (hotbar == null)
        {
            hotbar = counter != null && counter.hotbar != null ? counter.hotbar : FindAnyObjectByType<PlayerInventory>();
            if (hotbar != null) hotbar.Changed += RefreshInventoryUI; // swaps don't change any count
        }
    }

    private void Update()
    {
        if (WasTabPressedThisFrame())
        {
            SetInventoryOpen(!isOpen);
        }
        if (!isOpen) return;

        // Keep the mouse free while the window is open, even if another script tries to lock it.
        if (Cursor.lockState != CursorLockMode.None || !Cursor.visible)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        if (useKey != KeyCode.None && GameInput.GetKeyDown(useKey) && !StoryItemInspector.IsOpen) UseSlot(selectedSlotIndex);
    }

    private bool WasTabPressedThisFrame()
    {
#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current != null && Keyboard.current.tabKey.wasPressedThisFrame)
        {
            return true;
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(KeyCode.Tab))
        {
            return true;
        }
#endif
        return false;
    }

    public void SetInventoryOpen(bool open)
    {
        if (open)
        {
            CraftingMenu menu = FindAnyObjectByType<CraftingMenu>();
            if (menu != null && menu.IsOpen) menu.Close();
        }
        else
        {
            CancelDrag();
            StoryItemInspector.Close();
        }
        isOpen = open;
        InventoryUI.OtherMenuOpen = isOpen; // the player and camera ignore the mouse / keys while this is open

        if (panelContent != null)
        {
            panelContent.SetActive(isOpen);
        }

        if (mainHudContainer != null)
        {
            mainHudContainer.SetActive(!isOpen);
        }

        if (isOpen)
        {
            HookCounter();
            RefreshInventoryUI();
            SelectSlot(selectedSlotIndex);
        }

        // Free the mouse to click the slots; lock it again for looking around when closed.
        Cursor.visible = isOpen;
        Cursor.lockState = isOpen ? CursorLockMode.None : CursorLockMode.Locked;
    }

    /// <summary>Closes the inventory and opens the crafting menu.</summary>
    public void OpenCrafting()
    {
        SetInventoryOpen(false);
        CraftingMenu menu = FindAnyObjectByType<CraftingMenu>();
        if (menu != null) menu.Open();
    }

    // ---------------------------------------------------------------- building the slots

    private void BuildGrid()
    {
        slotAssignment = new string[totalSlots];
        for (int i = 0; i < totalSlots; i++)
        {
            InventorySlotUI slot = Instantiate(slotPrefab, gridContainer);
            slot.name = $"Inventory_Slot_{i:00}";
            HookSlot(slot, i);
            spawnedSlots.Add(slot);
            allSlots.Add(slot);
        }
    }

    void HookSlot(InventorySlotUI slot, int index)
    {
        slot.Initialize(index, SelectSlot, UseSlot);
        slot.BeginDragCallback = OnSlotBeginDrag;
        slot.DragCallback = OnSlotDrag;
        slot.EndDragCallback = OnSlotEndDrag;
        slot.HoverCallback = OnSlotHover;
    }

    /// <summary>The 4 hand slots, in a row just above the details panel (item picture).</summary>
    void BuildHandSlots()
    {
        if (handSlots.Count > 0) return;
        RectTransform details = itemNameText != null ? itemNameText.transform.parent as RectTransform : null;
        Transform parent = details != null && details.parent != null ? details.parent
                         : panelContent != null ? panelContent.transform : gridContainer;

        var rowGo = new GameObject("Hand_Slots", typeof(RectTransform));
        var row = (RectTransform)rowGo.transform;
        row.SetParent(parent, false);
        int n = PlayerInventory.SlotCount;
        float width = n * handSlotSize + (n - 1) * handSlotGap;
        row.sizeDelta = new Vector2(width, handSlotSize);
        row.pivot = new Vector2(0.5f, 0f);

        if (details != null)
        {
            // Sit centred on top of the details panel.
            row.anchorMin = details.anchorMin;
            row.anchorMax = details.anchorMin;
            Vector2 size = details.rect.size;
            Vector2 p = details.pivot;
            row.anchoredPosition = details.anchoredPosition
                                 + new Vector2((0.5f - p.x) * size.x, (1f - p.y) * size.y + handSlotsAboveDetails);
        }
        else
        {
            row.anchorMin = row.anchorMax = new Vector2(0.5f, 1f);
            row.anchoredPosition = new Vector2(0f, -200f);
        }

        var title = new GameObject("Title", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
        title.transform.SetParent(row, false);
        title.text = "HAND SLOTS (1-4)";
        title.fontSize = 22;
        title.alignment = TextAlignmentOptions.Bottom;
        title.color = new Color(1f, 1f, 1f, 0.8f);
        title.raycastTarget = false;
        title.rectTransform.anchorMin = new Vector2(0f, 1f);
        title.rectTransform.anchorMax = new Vector2(1f, 1f);
        title.rectTransform.pivot = new Vector2(0.5f, 0f);
        title.rectTransform.anchoredPosition = new Vector2(0f, 6f);
        title.rectTransform.sizeDelta = new Vector2(0f, 30f);

        for (int i = 0; i < n; i++)
        {
            InventorySlotUI slot = Instantiate(slotPrefab, row);
            slot.name = $"Hand_Slot_{i + 1}";
            var rt = (RectTransform)slot.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 0.5f);
            rt.pivot = new Vector2(0f, 0.5f);
            rt.sizeDelta = new Vector2(handSlotSize, handSlotSize);
            rt.anchoredPosition = new Vector2(i * (handSlotSize + handSlotGap), 0f);
            HookSlot(slot, totalSlots + i);
            slot.SetCornerLabel((i + 1).ToString(), Color.white);
            handSlots.Add(slot);
            allSlots.Add(slot);
        }
    }

    // ---------------------------------------------------------------- showing the items

    static bool SameName(string a, string b) =>
        string.Equals((a ?? "").Trim(), (b ?? "").Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>Puts every bag item in a slot: items keep the slot they had, new ones take the first free slot.</summary>
    void UpdateSlotAssignment(List<string> owned)
    {
        for (int i = 0; i < slotAssignment.Length; i++)
        {
            if (slotAssignment[i] == null) continue;
            string current = slotAssignment[i];
            string match = owned.Find(n => SameName(n, current));
            // Drop duplicates too (the same item can only be shown once).
            if (match != null && Array.FindIndex(slotAssignment, 0, i, s => SameName(s, current)) >= 0) match = null;
            slotAssignment[i] = match;
        }
        foreach (string n in owned)
        {
            if (Array.FindIndex(slotAssignment, s => SameName(s, n)) >= 0) continue;
            int free = Array.IndexOf(slotAssignment, null);
            if (free < 0) break; // more item kinds than slots
            slotAssignment[free] = n;
        }
    }

    /// <summary>No backpack: the bag grid is hidden and a note says to find one.</summary>
    void UpdateBagLock()
    {
        if (gridContainer == null) return;
        bool hasBag = hotbar == null || hotbar.HasBackpack;   // no player (UI test scene): show the bag
        if (gridContainer.gameObject.activeSelf != hasBag) gridContainer.gameObject.SetActive(hasBag);
        if (!hasBag && bagLockedLabel == null) MakeBagLockedLabel();
        if (bagLockedLabel != null && bagLockedLabel.activeSelf == hasBag) bagLockedLabel.SetActive(!hasBag);
        if (!hasBag && !IsHand(selectedSlotIndex)) selectedSlotIndex = totalSlots;   // select hand slot 1 instead
    }

    void MakeBagLockedLabel()
    {
        var grid = (RectTransform)gridContainer;
        var label = new GameObject("Bag_Locked", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
        var rt = label.rectTransform;
        rt.SetParent(grid.parent, false);
        rt.anchorMin = grid.anchorMin; rt.anchorMax = grid.anchorMax; rt.pivot = grid.pivot;
        rt.anchoredPosition = grid.anchoredPosition; rt.sizeDelta = grid.sizeDelta;
        rt.SetSiblingIndex(grid.GetSiblingIndex() + 1);
        label.text = "NO BAG\n\n<size=70%>Find a backpack to carry more.\nUntil then everything has to fit in your 4 hand slots.</size>";
        label.fontSize = 34;
        label.alignment = TextAlignmentOptions.Center;
        label.textWrappingMode = TextWrappingModes.Normal;
        label.color = new Color(1f, 1f, 1f, 0.75f);
        label.raycastTarget = false;
        bagLockedLabel = label.gameObject;
    }

    public void RefreshInventoryUI()
    {
        UpdateBagLock();
        var owned = new List<string>();
        if (counter != null) owned.AddRange(counter.BagItemNames);
        else foreach (InventoryItemData d in items) if (d != null) owned.Add(d.itemName);
        UpdateSlotAssignment(owned);

        for (int i = 0; i < spawnedSlots.Count; i++)
        {
            string n = slotAssignment[i];
            if (n != null)
            {
                InventoryItemData data = counter != null ? InventoryItemData.FindOrMake(n) : items.Find(d => d != null && SameName(d.itemName, n));
                int count = counter != null ? counter.GetResourceCount(n) : 1;
                spawnedSlots[i].SetItem(data, count);
            }
            else spawnedSlots[i].SetItem(null, 0);
        }

        for (int i = 0; i < handSlots.Count; i++)
        {
            bool empty = hotbar == null || hotbar.IsSlotEmpty(i);
            if (empty) handSlots[i].SetItem(null, 0);
            else handSlots[i].SetItem(InventoryItemData.FindOrMake(hotbar.GetSlotName(i)), hotbar.GetSlotCount(i));
            bool inHand = hotbar != null && hotbar.IsSlotInHand(i);
            handSlots[i].SetCornerLabel(inHand ? $"{i + 1}  in hand" : (i + 1).ToString(),
                                        inHand ? new Color(1f, 0.85f, 0.3f) : Color.white);
        }

        for (int i = 0; i < allSlots.Count; i++)
        {
            allSlots[i].SetDragging(i == dragFromIndex);
            allSlots[i].SetSelected(i == selectedSlotIndex);
            allSlots[i].SetHovered(i == hoveredSlotIndex, i == selectedSlotIndex);
        }
        if (selectedSlotIndex >= 0 && selectedSlotIndex < allSlots.Count)
            UpdateDetailsPanel(allSlots[selectedSlotIndex].CurrentItem, allSlots[selectedSlotIndex].CurrentCount, IsHand(selectedSlotIndex));
        RefreshStory();
    }

    public void SelectSlot(int index)
    {
        if (index < 0 || index >= allSlots.Count) return;

        selectedSlotIndex = index;
        selectedStory = -1;
        RefreshStory();

        for (int i = 0; i < allSlots.Count; i++)
        {
            allSlots[i].SetSelected(i == selectedSlotIndex);
            allSlots[i].SetHovered(i == hoveredSlotIndex, i == selectedSlotIndex);
        }

        UpdateDetailsPanel(allSlots[index].CurrentItem, allSlots[index].CurrentCount, IsHand(index));
    }

    void OnSlotHover(int index, bool entered)
    {
        if (entered) hoveredSlotIndex = index;
        else if (hoveredSlotIndex == index) hoveredSlotIndex = -1;
        if (index >= 0 && index < allSlots.Count)
            allSlots[index].SetHovered(entered, index == selectedSlotIndex);
    }

    // ---------------------------------------------------------------- drag & drop

    bool HasItem(int index)
    {
        if (IsHand(index)) return hotbar != null && !hotbar.IsSlotEmpty(HandIndex(index));
        return index >= 0 && index < slotAssignment.Length && slotAssignment[index] != null;
    }

    void OnSlotBeginDrag(int index, PointerEventData e)
    {
        if (!isOpen || index < 0 || index >= allSlots.Count || !HasItem(index)) return;
        dragFromIndex = index;
        SelectSlot(index);
        allSlots[index].SetDragging(true);
        CreateDragIcon(allSlots[index]);
        MoveDragIcon(e);
    }

    void OnSlotDrag(int index, PointerEventData e)
    {
        if (dragFromIndex != index) return;
        MoveDragIcon(e);
    }

    void OnSlotEndDrag(int index, PointerEventData e)
    {
        if (dragFromIndex != index) return;
        int from = dragFromIndex;
        CancelDrag();

        InventorySlotUI target = SlotUnderPointer(e);
        if (target != null)
        {
            int to = target.SlotIndex;
            if (to != from) MoveItem(from, to);
            return;
        }

        if (IsAwayFromSlots(e.position, e.pressEventCamera) && !IsOverDetailsOrButtons(e))
        {
            if (IsHand(from)) DropHandSlot(HandIndex(from));
            else DropSlotItem(from);
        }
        // Otherwise (released between slots or on the details panel): nothing happens, it snaps back.
        RefreshInventoryUI();
    }

    void MoveItem(int from, int to)
    {
        bool fromHand = IsHand(from), toHand = IsHand(to);
        if (!fromHand && !toHand)
        {
            // Bag -> bag: move into an empty slot, or swap with the item that is there.
            string moving = slotAssignment[from];
            slotAssignment[from] = slotAssignment[to];
            slotAssignment[to] = moving;
        }
        else if (!fromHand && toHand)
        {
            if (hotbar != null) hotbar.MoveBagToSlot(slotAssignment[from], HandIndex(to));
        }
        else if (fromHand && !toHand)
        {
            if (hotbar != null)
            {
                // Show it in the bag slot it was dropped on (if that slot is free).
                string n = hotbar.GetSlotName(HandIndex(from));
                if (slotAssignment[to] == null && Array.FindIndex(slotAssignment, s => SameName(s, n)) < 0) slotAssignment[to] = n;
                hotbar.MoveSlotToBag(HandIndex(from));
            }
        }
        else if (hotbar != null)
        {
            hotbar.SwapSlots(HandIndex(from), HandIndex(to));
        }
        selectedSlotIndex = to;
        RefreshInventoryUI();
        SelectSlot(to);
    }

    void CancelDrag()
    {
        if (dragFromIndex >= 0 && dragFromIndex < allSlots.Count) allSlots[dragFromIndex].SetDragging(false);
        dragFromIndex = -1;
        if (dragIcon != null) Destroy(dragIcon.gameObject);
        dragIcon = null;
    }

    InventorySlotUI SlotUnderPointer(PointerEventData e)
    {
        GameObject hit = e.pointerCurrentRaycast.gameObject;
        InventorySlotUI slot = hit != null ? hit.GetComponentInParent<InventorySlotUI>() : null;
        if (slot != null && allSlots.Contains(slot)) return slot;

        // Fallback: test the slot rectangles directly (not the hidden bag grid).
        foreach (InventorySlotUI s in allSlots)
        {
            if (!s.gameObject.activeInHierarchy) continue;
            if (RectTransformUtility.RectangleContainsScreenPoint((RectTransform)s.transform, e.position, e.pressEventCamera))
                return s;
        }
        return null;
    }

    /// <summary>True if the point is outside both the bag grid and the hand-slot row (plus a small margin).</summary>
    bool IsAwayFromSlots(Vector2 screenPos, Camera cam)
    {
        float m = dropOutsideMargin * (rootCanvas != null ? rootCanvas.scaleFactor : 1f);
        bool inBag = AreaOf(spawnedSlots, cam, m, out Rect bag) && bag.Contains(screenPos);
        bool inHand = AreaOf(handSlots, cam, m, out Rect hand) && hand.Contains(screenPos);
        return !inBag && !inHand;
    }

    static bool AreaOf(List<InventorySlotUI> slots, Camera cam, float margin, out Rect area)
    {
        area = default;
        bool any = false;
        var corners = new Vector3[4];
        foreach (InventorySlotUI s in slots)
        {
            if (!s.gameObject.activeInHierarchy) continue;
            ((RectTransform)s.transform).GetWorldCorners(corners);
            Vector2 a = RectTransformUtility.WorldToScreenPoint(cam, corners[0]);
            Vector2 b = RectTransformUtility.WorldToScreenPoint(cam, corners[2]);
            Rect r = Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
            if (!any) { area = r; any = true; }
            else area = Rect.MinMaxRect(Mathf.Min(area.xMin, r.xMin), Mathf.Min(area.yMin, r.yMin), Mathf.Max(area.xMax, r.xMax), Mathf.Max(area.yMax, r.yMax));
        }
        if (any) area = Rect.MinMaxRect(area.xMin - margin, area.yMin - margin, area.xMax + margin, area.yMax + margin);
        return any;
    }

    bool IsOverDetailsOrButtons(PointerEventData e)
    {
        GameObject hit = e.pointerCurrentRaycast.gameObject;
        if (hit == null) return false;
        if (hit.GetComponentInParent<Selectable>() != null) return true; // crafting button etc.
        Transform details = itemNameText != null ? itemNameText.transform.parent : null;
        return details != null && (panelContent == null || details != panelContent.transform) && hit.transform.IsChildOf(details);
    }

    void CreateDragIcon(InventorySlotUI from)
    {
        if (rootCanvas == null)
        {
            Canvas c = gridContainer != null ? gridContainer.GetComponentInParent<Canvas>() : GetComponentInParent<Canvas>();
            rootCanvas = c != null ? c.rootCanvas : null;
        }
        if (rootCanvas == null) return;

        var go = new GameObject("Drag_Icon", typeof(RectTransform), typeof(CanvasGroup));
        dragIcon = (RectTransform)go.transform;
        dragIcon.SetParent(rootCanvas.transform, false);
        dragIcon.SetAsLastSibling();
        dragIcon.sizeDelta = new Vector2(dragIconSize, dragIconSize);
        var group = go.GetComponent<CanvasGroup>();
        group.blocksRaycasts = false; // so the slot under the mouse can be found
        group.interactable = false;
        group.alpha = 0.9f;

        Sprite icon = from.IconSprite;
        if (icon != null)
        {
            var img = go.AddComponent<Image>();
            img.sprite = icon;
            img.preserveAspect = true;
            img.raycastTarget = false;
        }
        else
        {
            var bg = go.AddComponent<Image>();
            bg.color = new Color(0.2f, 0.2f, 0.2f, 0.85f);
            bg.raycastTarget = false;
            var label = new GameObject("Text", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
            label.transform.SetParent(dragIcon, false);
            label.text = from.CurrentItem != null ? from.CurrentItem.itemName : "";
            label.fontSize = 16;
            label.alignment = TextAlignmentOptions.Center;
            label.textWrappingMode = TextWrappingModes.Normal;
            label.color = Color.white;
            label.raycastTarget = false;
            label.rectTransform.anchorMin = Vector2.zero;
            label.rectTransform.anchorMax = Vector2.one;
            label.rectTransform.offsetMin = new Vector2(6f, 6f);
            label.rectTransform.offsetMax = new Vector2(-6f, -6f);
        }
    }

    void MoveDragIcon(PointerEventData e)
    {
        if (dragIcon == null || rootCanvas == null) return;
        Camera cam = rootCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : rootCanvas.worldCamera;
        if (RectTransformUtility.ScreenPointToWorldPointInRectangle((RectTransform)rootCanvas.transform, e.position, cam, out Vector3 world))
            dragIcon.position = world;
    }

    // ---------------------------------------------------------------- dropping on the ground

    /// <summary>Drops everything in this bag slot on the ground in front of the player.</summary>
    void DropSlotItem(int index)
    {
        if (index < 0 || index >= slotAssignment.Length || slotAssignment[index] == null || counter == null) return;
        string itemName = slotAssignment[index];
        int total = counter.GetResourceCount(itemName);
        int dropped = 0;
        for (int i = 0; i < total; i++)
        {
            if (!DropOne(itemName, dropped)) break;
            dropped++;
        }

        if (dropped > 0) BuildingPlacer.ShowMessage(dropped > 1 ? $"Dropped {itemName} x{dropped}" : $"Dropped {itemName}", 1.5f);
        else BuildingPlacer.ShowMessage($"{itemName} can't be dropped");
        RefreshInventoryUI();
    }

    void DropHandSlot(int hand)
    {
        if (hotbar == null || hotbar.IsSlotEmpty(hand)) return;
        string itemName = hotbar.GetSlotName(hand);
        int dropped = hotbar.DropSlot(hand, n => { GetDropPoint(n, out Vector3 p, out _, out _); return p; }, DropVelocity());
        if (dropped > 0) BuildingPlacer.ShowMessage(dropped > 1 ? $"Dropped {itemName} x{dropped}" : $"Dropped {itemName}", 1.5f);
        else BuildingPlacer.ShowMessage($"{itemName} can't be dropped");
    }

    /// <summary>Drops one bag item (the same object that was picked up, or its World Prefab).</summary>
    bool DropOne(string itemName, int n)
    {
        if (counter.GetResourceCount(itemName) <= 0) return false;
        GetDropPoint(n, out Vector3 pos, out Quaternion rot, out Vector3 vel);

        GameObject kept = counter.TakeCarriedObject(itemName);
        if (kept != null && StoryItem.BlocksDrop(kept.transform)) { counter.RegisterCarriedObject(itemName, kept); return false; }   // story items stay
        if (kept != null)
        {
            int amount = 1;
            InventoryItemObject pickup = kept.GetComponent<InventoryItemObject>();
            if (pickup != null) amount = Mathf.Max(1, pickup.amount);
            amount = Mathf.Min(amount, counter.GetResourceCount(itemName));
            if (!counter.RemoveItem(itemName, amount)) { counter.RegisterCarriedObject(itemName, kept); return false; }
            if (pickup != null) { pickup.amount = amount; pickup.ReturnToWorld(pos, rot, vel); }
            else
            {
                kept.transform.SetPositionAndRotation(pos, rot);
                kept.SetActive(true);
                if (kept.TryGetComponent(out Rigidbody body) && !body.isKinematic) body.linearVelocity = vel;
            }
            return true;
        }

        // Nothing was kept (e.g. wood from a chopped tree): spawn the item's World Prefab if it has one.
        InventoryItemData data = InventoryItemData.Find(itemName);
        if (data != null && data.worldPrefab != null && counter.RemoveItem(itemName, 1))
        {
            GameObject spawned = Instantiate(data.worldPrefab, pos, rot);
            if (spawned.TryGetComponent(out Rigidbody body) && !body.isKinematic) body.linearVelocity = vel;
            return true;
        }
        return false;
    }

    Vector3 DropVelocity()
    {
        GetDropPoint(0, out _, out _, out Vector3 v);
        return v;
    }

    void GetDropPoint(int n, out Vector3 pos, out Quaternion rot, out Vector3 vel)
    {
        Transform player = counter != null ? counter.transform : transform;
        Transform view = Camera.main != null ? Camera.main.transform : player;
        Vector3 fwd = Vector3.ProjectOnPlane(view.forward, Vector3.up);
        if (fwd.sqrMagnitude < 0.0001f) fwd = player.forward;
        fwd.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, fwd);

        // Spread several dropped items a little so they don't spawn inside each other.
        float side = ((n % 5) - 2) * 0.25f;
        float back = (n / 5) * 0.3f;
        pos = player.position + Vector3.up * 1.0f + fwd * (dropForwardDistance + back) + right * side;
        rot = Quaternion.LookRotation(fwd, Vector3.up);
        vel = fwd * 1.5f;
    }

    // ---------------------------------------------------------------- using

    /// <summary>Eat / drink / use one of the bag item in this slot (if it is food, drink or medicine).</summary>
    public void UseSlot(int index)
    {
        if (IsHand(index))
        {
            BuildingPlacer.ShowMessage("Take it in your hand (1-4) to use it", 1.5f);
            return;
        }
        if (index < 0 || index >= spawnedSlots.Count || slotAssignment[index] == null) return;
        InventoryItemData data = spawnedSlots[index].CurrentItem;
        if (data == null) return;
        if (!data.consumable)
        {
            BuildingPlacer.ShowMessage($"{data.itemName} can't be used like that");
            return;
        }
        string itemName = slotAssignment[index];
        if (!RemoveOne(itemName)) return;

        SurvivalStats stats = SurvivalStats.Instance;
        if (stats != null) stats.Restore(data.hungerRestore, data.waterRestore, data.healthRestore, data.staminaRestore);
        if (data.useSound != null && Camera.main != null) AudioSource.PlayClipAtPoint(data.useSound, Camera.main.transform.position);
        BuildingPlacer.ShowMessage($"{data.useVerb} {data.itemName}   {data.EffectsText}", 2f);
        RefreshInventoryUI();
    }

    /// <summary>Takes one of this item out of the bag (it is used up).</summary>
    bool RemoveOne(string itemName)
    {
        if (counter == null || counter.GetResourceCount(itemName) <= 0) return false;
        if (!counter.RemoveItem(itemName, 1)) return false;
        GameObject kept = counter.TakeCarriedObject(itemName);
        if (kept != null) Destroy(kept);
        return true;
    }

    private void UpdateDetailsPanel(InventoryItemData item, int count, bool inHandSlot)
    {
        if (item != null)
        {
            itemNameText.text = count > 1 ? $"{item.itemName}  x{count}" : item.itemName;
            string text = item.description;
            if (item.consumable && !inHandSlot)
            {
                string effects = item.EffectsText;
                if (!string.IsNullOrEmpty(effects)) text += (string.IsNullOrEmpty(text) ? "" : "\n\n") + effects;
                text += $"\n\n[{useKey}] or double click: {item.useVerb}";
            }
            itemDescriptionText.text = text;

            if (item.icon != null)
            {
                itemPreviewIcon.sprite = item.icon;
                itemPreviewIcon.enabled = true;
            }
            else
            {
                itemPreviewIcon.enabled = false;
            }
        }
        else
        {
            itemNameText.text = string.Empty;
            itemDescriptionText.text = string.Empty;
            itemPreviewIcon.sprite = null;
            itemPreviewIcon.enabled = false;
        }
    }

    // ---------------------------------------------------------------- story items

    /// <summary>The STORY ITEMS row just below the details panel (item picture), with an Inspect button under it.</summary>
    void BuildStoryRow()
    {
        if (storySlots.Count > 0 || storySlotCount <= 0) return;
        RectTransform details = itemNameText != null ? itemNameText.transform.parent as RectTransform : null;
        Transform parent = details != null && details.parent != null ? details.parent
                         : panelContent != null ? panelContent.transform : gridContainer;

        var row = (RectTransform)new GameObject("Story_Items", typeof(RectTransform)).transform;
        row.SetParent(parent, false);
        int n = storySlotCount;
        row.sizeDelta = new Vector2(n * storySlotSize + (n - 1) * storySlotGap, storySlotSize);
        row.pivot = new Vector2(0.5f, 1f);
        if (details != null)
        {
            // centred under the details panel
            row.anchorMin = row.anchorMax = details.anchorMin;
            Vector2 size = details.rect.size, p = details.pivot;
            row.anchoredPosition = details.anchoredPosition + new Vector2((0.5f - p.x) * size.x, -p.y * size.y - storyRowBelowDetails);
        }
        else
        {
            row.anchorMin = row.anchorMax = new Vector2(0.5f, 0f);
            row.anchoredPosition = new Vector2(0f, 300f);
        }

        var title = new GameObject("Title", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
        title.transform.SetParent(row, false);
        title.text = "STORY ITEMS";
        title.fontSize = 22;
        title.alignment = TextAlignmentOptions.Bottom;
        title.color = new Color(0.95f, 0.75f, 0.35f, 0.9f);
        title.raycastTarget = false;
        title.rectTransform.anchorMin = new Vector2(0f, 1f);
        title.rectTransform.anchorMax = new Vector2(1f, 1f);
        title.rectTransform.pivot = new Vector2(0.5f, 0f);
        title.rectTransform.anchoredPosition = new Vector2(0f, 6f);
        title.rectTransform.sizeDelta = new Vector2(0f, 30f);

        storyRow = row;
        for (int i = 0; i < n; i++) AddStorySlot();
        LayoutStorySlots();

        var go = new GameObject("Inspect_Button", typeof(RectTransform), typeof(Image), typeof(Button));
        var brt = (RectTransform)go.transform;
        brt.SetParent(row, false);
        brt.anchorMin = brt.anchorMax = new Vector2(0.5f, 0f);
        brt.pivot = new Vector2(0.5f, 1f);
        brt.anchoredPosition = new Vector2(0f, -12f);
        brt.sizeDelta = new Vector2(200f, 44f);
        go.GetComponent<Image>().color = new Color32(80, 80, 80, 255);
        var label = new GameObject("Text", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
        label.transform.SetParent(brt, false);
        label.text = "Inspect";
        label.fontSize = 22;
        label.alignment = TextAlignmentOptions.Center;
        label.color = Color.white;
        label.raycastTarget = false;
        label.rectTransform.anchorMin = Vector2.zero;
        label.rectTransform.anchorMax = Vector2.one;
        label.rectTransform.offsetMin = label.rectTransform.offsetMax = Vector2.zero;
        inspectButton = go.GetComponent<Button>();
        inspectButton.onClick.AddListener(() => InspectStory(StoryBase + selectedStory));
        go.SetActive(false);
    }

    RectTransform storyRow;

    void AddStorySlot()
    {
        int i = storySlots.Count;
        InventorySlotUI slot = Instantiate(slotPrefab, storyRow);
        slot.name = $"Story_Slot_{i + 1}";
        var rt = (RectTransform)slot.transform;
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 0.5f);
        rt.pivot = new Vector2(0f, 0.5f);
        slot.Initialize(StoryBase + i, SelectStory, InspectStory);
        storySlots.Add(slot);
    }

    /// <summary>More story items than slots (many notes): the slots get smaller so they all fit in the row.</summary>
    void LayoutStorySlots()
    {
        int n = storySlots.Count;
        if (n == 0 || storyRow == null) return;
        float width = storyRow.sizeDelta.x;
        float size = Mathf.Min(storySlotSize, (width - (n - 1) * storySlotGap) / n);
        float used = n * size + (n - 1) * storySlotGap;
        for (int i = 0; i < n; i++)
        {
            var rt = (RectTransform)storySlots[i].transform;
            rt.sizeDelta = new Vector2(size, size);
            rt.anchoredPosition = new Vector2((width - used) * 0.5f + i * (size + storySlotGap), 0f);
        }
    }

    void RefreshStory()
    {
        if (storySlots.Count == 0) return;
        storyOwned = StoryItem.Owned();
        if (storyOwned.Count > storySlots.Count)
        {
            while (storySlots.Count < storyOwned.Count) AddStorySlot();
            LayoutStorySlots();
        }
        if (selectedStory >= storyOwned.Count) selectedStory = -1;
        for (int i = 0; i < storySlots.Count; i++)
        {
            storySlots[i].SetItem(i < storyOwned.Count ? StoryData(storyOwned[i]) : null, i < storyOwned.Count ? 1 : 0);
            storySlots[i].SetSelected(i == selectedStory);
        }
        if (inspectButton != null) inspectButton.gameObject.SetActive(selectedStory >= 0);
        if (selectedStory >= 0) UpdateDetailsPanel(StoryData(storyOwned[selectedStory]), 1, false);
    }

    /// <summary>The details-panel data of a story item (name, text, picture of its model).</summary>
    InventoryItemData StoryData(StoryItem s)
    {
        if (!storyData.TryGetValue(s, out InventoryItemData d) || d == null)
        {
            d = ScriptableObject.CreateInstance<InventoryItemData>();
            storyData[s] = d;
        }
        d.name = d.itemName = s.Title;
        // The details panel is small: only the first sentence here (the full text is in the Inspect view).
        string text = string.IsNullOrWhiteSpace(s.description) ? "" : s.description.Trim().Split('\n')[0];
        int dot = text.IndexOf(". ");
        if (dot > 0) text = text.Substring(0, dot + 1);
        d.description = (text.Length > 0 ? text + "\n" : "") + "Double click or Inspect to look at it.";
        d.consumable = false;
        if (d.icon == null) d.icon = StoryItemInspector.GetIcon(s);
        return d;
    }

    void SelectStory(int slotIndex)
    {
        int i = slotIndex - StoryBase;
        if (i < 0 || i >= storyOwned.Count) return;
        selectedStory = i;
        selectedSlotIndex = -1;
        for (int k = 0; k < allSlots.Count; k++)
        {
            allSlots[k].SetSelected(false);
            allSlots[k].SetHovered(k == hoveredSlotIndex, false);
        }
        RefreshStory();
    }

    void InspectStory(int slotIndex)
    {
        SelectStory(slotIndex);
        if (selectedStory < 0 || selectedStory >= storyOwned.Count) return;
        Canvas c = gridContainer != null ? gridContainer.GetComponentInParent<Canvas>() : GetComponentInParent<Canvas>();
        StoryItemInspector.Open(storyOwned[selectedStory], c);
    }

    /// <summary>A simple "Crafting (B)" button in the panel's top-right corner, if none is assigned.</summary>
    void MakeCraftingButton()
    {
        if (craftingButton == null && panelContent != null)
        {
            var go = new GameObject("Crafting_Button", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(panelContent.transform, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1f, 1f);
            rt.anchoredPosition = new Vector2(-20f, -20f);
            rt.sizeDelta = new Vector2(170f, 44f);
            go.GetComponent<Image>().color = new Color32(80, 80, 80, 255);

            var label = new GameObject("Text", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
            label.transform.SetParent(go.transform, false);
            label.text = "Crafting  (B)";
            label.fontSize = 22;
            label.alignment = TextAlignmentOptions.Center;
            label.color = Color.white;
            label.raycastTarget = false;
            var lrt = label.rectTransform;
            lrt.anchorMin = Vector2.zero;
            lrt.anchorMax = Vector2.one;
            lrt.offsetMin = lrt.offsetMax = Vector2.zero;
            craftingButton = go.GetComponent<Button>();
        }
        if (craftingButton != null) craftingButton.onClick.AddListener(OpenCrafting);
    }
}

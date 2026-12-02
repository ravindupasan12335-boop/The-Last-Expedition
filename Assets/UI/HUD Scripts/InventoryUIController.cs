using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// The inventory window (Tab). Shows everything the player carries (InventoryItemCounter: pickups like sticks,
/// stones, food, plus the hand items in the hotbar), one slot per item with its count. Click a slot to see its
/// name, picture and description (from its InventoryItemData in Resources/Items).
/// Food / drink / medicine: double click (or right click) the slot, or press the Use Key, to eat / drink / use one.
/// The Crafting button (or B) opens the crafting menu.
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
    [SerializeField] private bool unlockCursorWhenOpen = true;

    [Header("Using items")]
    [Tooltip("Eat / drink / use the selected item while the inventory is open.")]
    [SerializeField] private KeyCode useKey = KeyCode.E;

    [Header("Crafting")]
    [Tooltip("Button that opens the crafting menu. Empty = one is made in the top-right of the panel.")]
    [SerializeField] private Button craftingButton;

    private readonly List<InventorySlotUI> spawnedSlots = new List<InventorySlotUI>();
    private readonly List<string> slotNames = new List<string>();
    private int selectedSlotIndex = 0;
    private bool isOpen;
    private InventoryItemCounter counter;

    public bool IsOpen => isOpen;

    private void Awake()
    {
        BuildGrid();
    }

    private void Start()
    {
        HookCounter();
        MakeCraftingButton();
        RefreshInventoryUI();
        SelectSlot(0);
        SetInventoryOpen(!startClosed);
    }

    private void OnDestroy()
    {
        if (counter != null) counter.InventoryChanged -= RefreshInventoryUI;
        if (isOpen) InventoryUI.OtherMenuOpen = false;
    }

    void HookCounter()
    {
        if (counter != null) return;
        counter = FindAnyObjectByType<InventoryItemCounter>();
        if (counter != null) counter.InventoryChanged += RefreshInventoryUI;
    }

    private void Update()
    {
        if (WasTabPressedThisFrame())
        {
            SetInventoryOpen(!isOpen);
        }
        if (isOpen && useKey != KeyCode.None && GameInput.GetKeyDown(useKey)) UseSlot(selectedSlotIndex);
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
        isOpen = open;
        InventoryUI.OtherMenuOpen = isOpen; // the camera leaves the mouse alone while this is open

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

        if (unlockCursorWhenOpen)
        {
            Cursor.visible = isOpen;
            Cursor.lockState = isOpen ? CursorLockMode.None : CursorLockMode.Locked;
        }
    }

    /// <summary>Closes the inventory and opens the crafting menu.</summary>
    public void OpenCrafting()
    {
        SetInventoryOpen(false);
        CraftingMenu menu = FindAnyObjectByType<CraftingMenu>();
        if (menu != null) menu.Open();
    }

    private void BuildGrid()
    {
        for (int i = 0; i < totalSlots; i++)
        {
            InventorySlotUI slot = Instantiate(slotPrefab, gridContainer);
            slot.name = $"Inventory_Slot_{i:00}";
            slot.Initialize(i, SelectSlot, UseSlot);
            spawnedSlots.Add(slot);
        }
    }

    public void RefreshInventoryUI()
    {
        slotNames.Clear();
        if (counter != null)
        {
            foreach (string n in counter.ItemNames) slotNames.Add(n);
        }
        else
        {
            foreach (InventoryItemData d in items) if (d != null) slotNames.Add(d.itemName);
        }

        for (int i = 0; i < spawnedSlots.Count; i++)
        {
            if (i < slotNames.Count)
            {
                InventoryItemData data = counter != null ? InventoryItemData.FindOrMake(slotNames[i]) : items[i];
                int count = counter != null ? counter.GetCount(slotNames[i]) : 1;
                spawnedSlots[i].SetItem(data, count);
            }
            else spawnedSlots[i].SetItem(null, 0);
        }
        if (selectedSlotIndex >= 0 && selectedSlotIndex < spawnedSlots.Count)
            UpdateDetailsPanel(spawnedSlots[selectedSlotIndex].CurrentItem, spawnedSlots[selectedSlotIndex].CurrentCount);
    }

    public void SelectSlot(int index)
    {
        if (index < 0 || index >= spawnedSlots.Count) return;

        selectedSlotIndex = index;

        for (int i = 0; i < spawnedSlots.Count; i++)
        {
            spawnedSlots[i].SetSelected(i == selectedSlotIndex);
        }

        UpdateDetailsPanel(spawnedSlots[selectedSlotIndex].CurrentItem, spawnedSlots[selectedSlotIndex].CurrentCount);
    }

    /// <summary>Eat / drink / use one of the item in this slot (if it is food, drink or medicine).</summary>
    public void UseSlot(int index)
    {
        if (index < 0 || index >= spawnedSlots.Count || index >= slotNames.Count) return;
        InventoryItemData data = spawnedSlots[index].CurrentItem;
        if (data == null) return;
        if (!data.consumable)
        {
            BuildingPlacer.ShowMessage($"{data.itemName} can't be used like that");
            return;
        }
        string itemName = slotNames[index];
        if (!RemoveOne(itemName)) return;

        SurvivalStats stats = SurvivalStats.Instance;
        if (stats != null) stats.Restore(data.hungerRestore, data.waterRestore, data.healthRestore, data.staminaRestore);
        if (data.useSound != null && Camera.main != null) AudioSource.PlayClipAtPoint(data.useSound, Camera.main.transform.position);
        BuildingPlacer.ShowMessage($"{data.useVerb} {data.itemName}   {data.EffectsText}", 2f);
        RefreshInventoryUI();
    }

    /// <summary>Takes one of this item from the player (a stackable pickup, or a carried hand item).</summary>
    bool RemoveOne(string itemName)
    {
        if (counter == null) return false;
        if (counter.GetResourceCount(itemName) > 0 && counter.RemoveItem(itemName, 1)) return true;
        PlayerInventory inv = FindAnyObjectByType<PlayerInventory>();
        return inv != null && inv.TryConsume(o => string.Equals(o.objectName.Trim(), itemName.Trim(), System.StringComparison.OrdinalIgnoreCase));
    }

    private void UpdateDetailsPanel(InventoryItemData item, int count)
    {
        if (item != null)
        {
            itemNameText.text = count > 1 ? $"{item.itemName}  x{count}" : item.itemName;
            string text = item.description;
            if (item.consumable)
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

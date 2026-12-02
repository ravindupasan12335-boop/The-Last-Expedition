using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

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

    [Header("Starting Items")]
    [SerializeField] private List<InventoryItemData> items = new List<InventoryItemData>();

    [Header("Tab Toggle Settings")]
    [SerializeField] private GameObject panelContent;
    [SerializeField] private GameObject mainHudContainer;
    [SerializeField] private bool startClosed = true;
    [SerializeField] private bool unlockCursorWhenOpen = true;

    private readonly List<InventorySlotUI> spawnedSlots = new List<InventorySlotUI>();
    private int selectedSlotIndex = 0;
    private bool isOpen;

    private void Awake()
    {
        BuildGrid();
    }

    private void Start()
    {
        RefreshInventoryUI();
        SelectSlot(0);
        SetInventoryOpen(!startClosed);
    }

    private void Update()
    {
        if (WasTabPressedThisFrame())
        {
            SetInventoryOpen(!isOpen);
        }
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
        isOpen = open;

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
            SelectSlot(selectedSlotIndex);
        }

        if (unlockCursorWhenOpen)
        {
            Cursor.visible = isOpen;
            Cursor.lockState = isOpen ? CursorLockMode.None : CursorLockMode.Locked;
        }
    }

    private void BuildGrid()
    {
        for (int i = 0; i < totalSlots; i++)
        {
            InventorySlotUI slot = Instantiate(slotPrefab, gridContainer);
            slot.name = $"Inventory_Slot_{i:00}";
            slot.Initialize(i, SelectSlot);
            spawnedSlots.Add(slot);
        }
    }

    public void RefreshInventoryUI()
    {
        for (int i = 0; i < spawnedSlots.Count; i++)
        {
            InventoryItemData item = (i < items.Count) ? items[i] : null;
            spawnedSlots[i].SetItem(item);
        }
    }

    public void SelectSlot(int index)
    {
        if (index < 0 || index >= spawnedSlots.Count) return;

        selectedSlotIndex = index;

        for (int i = 0; i < spawnedSlots.Count; i++)
        {
            spawnedSlots[i].SetSelected(i == selectedSlotIndex);
        }

        UpdateDetailsPanel(spawnedSlots[selectedSlotIndex].CurrentItem);
    }

    private void UpdateDetailsPanel(InventoryItemData item)
    {
        if (item != null)
        {
            itemNameText.text = item.itemName;
            itemDescriptionText.text = item.description;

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
}
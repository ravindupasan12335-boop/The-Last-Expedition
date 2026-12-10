using System;
using UnityEngine;
using UnityEngine.UI;

[Serializable]
public class HandToolSlot
{
    public string toolName = "Empty";
    public Sprite icon;
    [Range(0f, 100f)] public float currentDurability = 100f;
    public float maxDurability = 100f;
}

public class EquippedToolHUD : MonoBehaviour
{
    [Header("1. UI References")]
    public Image toolIconImage;
    public GameObject durabilityBarContainer;
    public Image durabilityFillImage;

    [Header("2. Handtools (Slots 1 - 4)")]
    public HandToolSlot[] handToolSlots = new HandToolSlot[4];

    [Header("3. Equipped State & Testing")]
    [Tooltip("-1 = Unarmed / Holstered, 0-3 = Slots 1-4")]
    [Range(-1, 3)] public int equippedSlotIndex = 0;
    public bool allowHolsterOnRePress = true;
    public bool enableKeyboardHotkeys = true;

    private void Start()
    {
        RefreshHUD();
    }

    private void Update()
    {
        if (enableKeyboardHotkeys)
        {
            if (Input.GetKeyDown(KeyCode.Alpha1)) SelectSlot(0);
            if (Input.GetKeyDown(KeyCode.Alpha2)) SelectSlot(1);
            if (Input.GetKeyDown(KeyCode.Alpha3)) SelectSlot(2);
            if (Input.GetKeyDown(KeyCode.Alpha4)) SelectSlot(3);
        }

        RefreshHUD();
    }

    private void OnValidate()
    {
        if (handToolSlots == null || handToolSlots.Length != 4)
        {
            Array.Resize(ref handToolSlots, 4);
        }
        RefreshHUD();
    }

    public void SelectSlot(int slotIndex)
    {
        if (slotIndex < 0 || slotIndex >= handToolSlots.Length) return;

        // Optional: pressing the already-equipped key holsters the tool
        if (allowHolsterOnRePress && equippedSlotIndex == slotIndex)
        {
            equippedSlotIndex = -1;
        }
        else
        {
            equippedSlotIndex = slotIndex;
        }

        RefreshHUD();
    }

    public void RefreshHUD()
    {
        // Check if unarmed or slot has no tool assigned
        bool hasTool = equippedSlotIndex >= 0
                       && equippedSlotIndex < handToolSlots.Length
                       && handToolSlots[equippedSlotIndex] != null
                       && handToolSlots[equippedSlotIndex].icon != null;

        if (toolIconImage != null)
        {
            toolIconImage.enabled = hasTool;
            if (hasTool)
            {
                toolIconImage.sprite = handToolSlots[equippedSlotIndex].icon;
            }
        }

        if (durabilityBarContainer != null)
        {
            durabilityBarContainer.SetActive(hasTool);
        }

        if (hasTool && durabilityFillImage != null)
        {
            HandToolSlot activeTool = handToolSlots[equippedSlotIndex];
            float ratio = activeTool.maxDurability > 0f
                ? activeTool.currentDurability / activeTool.maxDurability
                : 0f;
            durabilityFillImage.fillAmount = Mathf.Clamp01(ratio);
        }
    }

    // --- INSPECTOR TEST ACTIONS (Click '⋮' on component) ---

    [ContextMenu("Test: Drain 15 Durability on Equipped Tool")]
    public void TestDrainDurability()
    {
        if (equippedSlotIndex < 0 || equippedSlotIndex >= handToolSlots.Length) return;
        HandToolSlot active = handToolSlots[equippedSlotIndex];
        active.currentDurability = Mathf.Clamp(active.currentDurability - 15f, 0f, active.maxDurability);
        RefreshHUD();
    }

    // --- PUBLIC API FOR YOUR INVENTORY & TOOL SCRIPTS ---

    /// <summary>
    /// Call this from your Inventory Tab whenever a player drags/assigns a tool into slots 0-3.
    /// </summary>
    public void SetInventorySlotData(int slotIndex, string name, Sprite icon, float currentDurability, float maxDurability)
    {
        if (slotIndex < 0 || slotIndex >= handToolSlots.Length) return;

        handToolSlots[slotIndex].toolName = name;
        handToolSlots[slotIndex].icon = icon;
        handToolSlots[slotIndex].currentDurability = currentDurability;
        handToolSlots[slotIndex].maxDurability = maxDurability;
        RefreshHUD();
    }

    /// <summary>
    /// Call this whenever the player swings/uses the currently equipped tool.
    /// </summary>
    public void UpdateEquippedDurability(float currentDurability, float maxDurability)
    {
        if (equippedSlotIndex < 0 || equippedSlotIndex >= handToolSlots.Length) return;

        handToolSlots[equippedSlotIndex].currentDurability = currentDurability;
        handToolSlots[equippedSlotIndex].maxDurability = maxDurability;
        RefreshHUD();
    }
}
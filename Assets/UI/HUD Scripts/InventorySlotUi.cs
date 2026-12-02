using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class InventorySlotUI : MonoBehaviour, IPointerClickHandler, ISelectHandler
{
    [Header("Slot Visual References")]
    [SerializeField] private Image innerFillImage;
    [SerializeField] private Image itemIconImage;

    [Header("State Colors")]
    [SerializeField] private Color normalFillColor = new Color32(51, 51, 51, 255);    // #333333
    [SerializeField] private Color selectedFillColor = new Color32(102, 102, 102, 255); // #666666

    private int slotIndex;
    private InventoryItemData currentItem;
    private Action<int> onSlotSelectedCallback;

    public InventoryItemData CurrentItem => currentItem;

    public void Initialize(int index, Action<int> onSelected)
    {
        slotIndex = index;
        onSlotSelectedCallback = onSelected;
        SetSelected(false);
    }

    public void SetItem(InventoryItemData item)
    {
        currentItem = item;

        if (currentItem != null && currentItem.icon != null)
        {
            itemIconImage.sprite = currentItem.icon;
            itemIconImage.enabled = true;
        }
        else
        {
            itemIconImage.sprite = null;
            itemIconImage.enabled = false;
        }
    }

    public void SetSelected(bool isSelected)
    {
        if (innerFillImage != null)
        {
            innerFillImage.color = isSelected ? selectedFillColor : normalFillColor;
        }
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        onSlotSelectedCallback?.Invoke(slotIndex);
    }

    public void OnSelect(BaseEventData eventData)
    {
        onSlotSelectedCallback?.Invoke(slotIndex);
    }
}
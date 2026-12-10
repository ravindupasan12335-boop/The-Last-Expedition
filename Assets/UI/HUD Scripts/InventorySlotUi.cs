using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class InventorySlotUI : MonoBehaviour, IPointerClickHandler, ISelectHandler,
    IPointerEnterHandler, IPointerExitHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
{
    /// <summary>Drag callbacks, set by the inventory window (slot index, pointer data).</summary>
    public Action<int, PointerEventData> BeginDragCallback, DragCallback, EndDragCallback;
    public Action<int, bool> HoverCallback;

    public int SlotIndex => slotIndex;

    [Header("Slot Visual References")]
    [SerializeField] private Image innerFillImage;
    [SerializeField] private Image itemIconImage;
    [Tooltip("Shows how many you have (\"x3\"). Empty = one is created in the bottom-right corner.")]
    [SerializeField] private TextMeshProUGUI countText;
    [Tooltip("Shows the item name when it has no icon. Empty = one is created.")]
    [SerializeField] private TextMeshProUGUI nameText;

    [Header("State Colors")]
    [SerializeField] private Color normalFillColor = new Color32(51, 51, 51, 255);    // #333333
    [SerializeField] private Color selectedFillColor = new Color32(102, 102, 102, 255); // #666666

    private int slotIndex;
    private InventoryItemData currentItem;
    private int currentCount;
    private Action<int> onSlotSelectedCallback;
    private Action<int> onSlotUsedCallback;

    public InventoryItemData CurrentItem => currentItem;
    public int CurrentCount => currentCount;

    public void Initialize(int index, Action<int> onSelected) => Initialize(index, onSelected, null);

    /// <summary>onUsed = double click on the slot (eat / drink / use).</summary>
    public void Initialize(int index, Action<int> onSelected, Action<int> onUsed)
    {
        slotIndex = index;
        onSlotSelectedCallback = onSelected;
        onSlotUsedCallback = onUsed;
        SetSelected(false);
    }

    public void SetItem(InventoryItemData item) => SetItem(item, item != null ? 1 : 0);

    public void SetItem(InventoryItemData item, int count)
    {
        currentItem = item;
        currentCount = item != null ? count : 0;

        if (itemIconImage != null)
        {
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

        TextMeshProUGUI c = CountText();
        if (c != null) c.text = currentCount > 1 ? "x" + currentCount : "";
        TextMeshProUGUI n = NameText();
        if (n != null) n.text = currentItem != null && currentItem.icon == null ? currentItem.itemName : "";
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
        if (eventData.clickCount >= 2 || eventData.button == PointerEventData.InputButton.Right)
            onSlotUsedCallback?.Invoke(slotIndex);
    }

    public void OnSelect(BaseEventData eventData)
    {
        onSlotSelectedCallback?.Invoke(slotIndex);
    }

    public void OnPointerEnter(PointerEventData eventData) => HoverCallback?.Invoke(slotIndex, true);
    public void OnPointerExit(PointerEventData eventData) => HoverCallback?.Invoke(slotIndex, false);

    public void OnBeginDrag(PointerEventData eventData)
    {
        if (eventData.button != PointerEventData.InputButton.Left) return;
        BeginDragCallback?.Invoke(slotIndex, eventData);
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (eventData.button != PointerEventData.InputButton.Left) return;
        DragCallback?.Invoke(slotIndex, eventData);
    }

    public void OnEndDrag(PointerEventData eventData)
    {
        if (eventData.button != PointerEventData.InputButton.Left) return;
        EndDragCallback?.Invoke(slotIndex, eventData);
    }

    /// <summary>Hover highlight (on top of the selected colour).</summary>
    public void SetHovered(bool hovered, bool isSelected)
    {
        if (innerFillImage == null) return;
        Color baseColor = isSelected ? selectedFillColor : normalFillColor;
        innerFillImage.color = hovered ? Color.Lerp(baseColor, Color.white, 0.18f) : baseColor;
    }

    /// <summary>Dims the icon while this slot's item is being dragged.</summary>
    public void SetDragging(bool dragging)
    {
        if (itemIconImage != null) itemIconImage.color = dragging ? new Color(1f, 1f, 1f, 0.35f) : Color.white;
        if (nameText != null) nameText.alpha = dragging ? 0.35f : 1f;
    }

    public Sprite IconSprite => currentItem != null ? currentItem.icon : null;

    private TextMeshProUGUI cornerText;

    /// <summary>Small label in the top-left corner (the hand slots show their key number, 1-4).</summary>
    public void SetCornerLabel(string text, Color color)
    {
        if (cornerText == null)
            cornerText = MakeText("Key", TextAlignmentOptions.TopLeft, 18, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(8f, -6f), new Vector2(120f, 24f));
        cornerText.text = text;
        cornerText.color = color;
    }

    // ---------------------------------------------------------------- texts made on the fly

    TextMeshProUGUI CountText()
    {
        if (countText == null)
            countText = MakeText("Count", TextAlignmentOptions.BottomRight, 18, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-6f, 4f), new Vector2(60f, 24f));
        return countText;
    }

    TextMeshProUGUI NameText()
    {
        if (nameText == null)
        {
            nameText = MakeText("Name", TextAlignmentOptions.Center, 13, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            nameText.textWrappingMode = TextWrappingModes.Normal;
            nameText.rectTransform.offsetMin = new Vector2(4f, 4f);
            nameText.rectTransform.offsetMax = new Vector2(-4f, -4f);
        }
        return nameText;
    }

    TextMeshProUGUI MakeText(string name, TextAlignmentOptions align, float size, Vector2 anchorMin, Vector2 anchorMax, Vector2 pos, Vector2 sizeDelta)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(transform, false);
        var t = go.AddComponent<TextMeshProUGUI>();
        t.alignment = align;
        t.fontSize = size;
        t.color = Color.white;
        t.raycastTarget = false;
        var rt = t.rectTransform;
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = anchorMin == anchorMax ? anchorMin : new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = sizeDelta;
        return t;
    }
}

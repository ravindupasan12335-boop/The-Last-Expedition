using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LastExpedition.UI.Inventory
{
    /// <summary>
    /// Single slot cell inside the 9-slot pocket grid window.
    /// </summary>
    public class InventorySlotUI : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        [SerializeField] private Button button;
        [SerializeField] private Image backgroundImage;
        [SerializeField] private Image borderImage;
        [SerializeField] private Image iconImage;
        [SerializeField] private TMP_Text quantityText;
        [SerializeField] private GameObject selectedBrackets;

        private static readonly Color NormalBgColor = new Color(0.075f, 0.086f, 0.098f, 0.88f);
        private static readonly Color HoverBgColor = new Color(0.135f, 0.155f, 0.175f, 0.94f);
        private static readonly Color SelectedBgColor = new Color(0.145f, 0.125f, 0.105f, 0.95f);
        private static readonly Color NormalBorderColor = new Color(0.28f, 0.31f, 0.34f, 0.85f);
        private static readonly Color HoverBorderColor = new Color(0.55f, 0.58f, 0.62f, 0.95f);
        private static readonly Color SelectedBorderColor = new Color(0.949f, 0.549f, 0.157f, 1f);

        private int _slotIndex;
        private bool _isSelected;
        private bool _hasItem;
        private Action<int> _onClicked;

        public void Initialize(Button btn, Image bg, Image border, Image icon, TMP_Text qty, GameObject brackets)
        {
            button = btn;
            backgroundImage = bg;
            borderImage = border;
            iconImage = icon;
            quantityText = qty;
            selectedBrackets = brackets;
        }

        public void Bind(InventorySlotData data, int slotIndex, bool isSelected, Action<int> onClicked)
        {
            _slotIndex = slotIndex;
            _isSelected = isSelected;
            _onClicked = onClicked;
            _hasItem = data != null && !data.IsEmpty;

            if (button != null)
            {
                button.onClick.RemoveAllListeners();
                button.onClick.AddListener(HandleClick);
            }

            if (iconImage != null)
            {
                if (_hasItem && data.item.ItemIcon != null)
                {
                    iconImage.sprite = data.item.ItemIcon;
                    iconImage.enabled = true;
                    iconImage.preserveAspect = true;
                }
                else
                {
                    iconImage.sprite = null;
                    iconImage.enabled = false;
                }
            }

            if (quantityText != null)
            {
                if (_hasItem)
                {
                    quantityText.text = data.quantity.ToString();
                    quantityText.enabled = true;
                }
                else
                {
                    quantityText.text = string.Empty;
                    quantityText.enabled = false;
                }
            }

            if (selectedBrackets != null)
            {
                selectedBrackets.SetActive(isSelected && _hasItem);
            }

            ApplyVisualState(hovered: false);
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            ApplyVisualState(hovered: true);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            ApplyVisualState(hovered: false);
        }

        private void ApplyVisualState(bool hovered)
        {
            bool activeSelection = _isSelected && _hasItem;
            if (backgroundImage != null)
            {
                backgroundImage.color = activeSelection ? SelectedBgColor : (hovered ? HoverBgColor : NormalBgColor);
            }
            if (borderImage != null)
            {
                borderImage.color = activeSelection ? SelectedBorderColor : (hovered ? HoverBorderColor : NormalBorderColor);
            }
        }

        private void HandleClick()
        {
            _onClicked?.Invoke(_slotIndex);
        }
    }
}

using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LastExpedition.UI.Inventory
{
    /// <summary>
    /// Interactive pocket region over the backpack image.
    /// Shows subtle outline when unselected, and orange corner brackets + label when selected.
    /// </summary>
    public class InventoryPocketButtonUI : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        [SerializeField] private InventoryPocketType pocketType;
        [SerializeField] private Button button;
        [SerializeField] private Image outlineImage;
        [SerializeField] private GameObject selectedBrackets;
        [SerializeField] private TMP_Text labelText;
        [SerializeField] private TMP_Text countText;

        private static readonly Color NormalOutlineColor = new Color(1f, 1f, 1f, 0.35f);
        private static readonly Color HoverOutlineColor = new Color(1f, 1f, 1f, 0.72f);
        private static readonly Color NormalLabelColor = new Color(0.92f, 0.93f, 0.95f, 1f);
        private static readonly Color SelectedAccentColor = new Color(0.949f, 0.549f, 0.157f, 1f); // #F28C28
        private static readonly Color SubLabelColor = new Color(0.68f, 0.71f, 0.75f, 1f);

        private bool _isSelected;
        private Action<InventoryPocketType> _onClicked;

        public InventoryPocketType PocketType => pocketType;

        public void Initialize(InventoryPocketType type, Button btn, Image outline, GameObject brackets, TMP_Text label, TMP_Text count)
        {
            pocketType = type;
            button = btn;
            outlineImage = outline;
            selectedBrackets = brackets;
            labelText = label;
            countText = count;
        }

        public void Bind(Action<InventoryPocketType> onClicked)
        {
            _onClicked = onClicked;
            if (button != null)
            {
                button.onClick.RemoveAllListeners();
                button.onClick.AddListener(HandleClick);
            }
        }

        public void SetSelected(bool selected)
        {
            _isSelected = selected;
            if (selectedBrackets != null)
            {
                selectedBrackets.SetActive(selected);
            }
            if (outlineImage != null)
            {
                outlineImage.gameObject.SetActive(!selected);
                outlineImage.color = NormalOutlineColor;
            }
            if (labelText != null)
            {
                labelText.color = selected ? SelectedAccentColor : NormalLabelColor;
            }
            if (countText != null)
            {
                countText.color = selected ? SelectedAccentColor : SubLabelColor;
            }
        }

        public void SetLabel(string label)
        {
            if (labelText != null && !string.IsNullOrEmpty(label) && labelText.text != label)
            {
                labelText.text = label;
            }
        }

        public void SetItemCount(int usedSlots, int maxSlots)
        {
            if (countText != null)
            {
                countText.text = $"({usedSlots} / {maxSlots} slots)";
            }
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (!_isSelected && outlineImage != null)
            {
                outlineImage.color = HoverOutlineColor;
            }
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            if (!_isSelected && outlineImage != null)
            {
                outlineImage.color = NormalOutlineColor;
            }
        }

        private void HandleClick()
        {
            _onClicked?.Invoke(pocketType);
        }
    }
}

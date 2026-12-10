using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LastExpedition.UI.Crafting
{
    // Inside the namespace so these types win over the older global inventory classes of the same name
    // (InventoryItemData, InventorySlotUI, InventoryUIController in Assets/UI/HUD Scripts).
    using LastExpedition.UI.Inventory;

    /// <summary>
    /// One material line on a crafting journal page: icon, name, required amount and owned amount.
    /// </summary>
    public class CraftingIngredientRowUI : MonoBehaviour
    {
        [SerializeField] private Image iconImage;
        [SerializeField] private TMP_Text nameText;
        [SerializeField] private TMP_Text amountText;
        [SerializeField] private TMP_Text ownedText;

        private static readonly Color InkColor = new Color(0.19f, 0.14f, 0.10f, 1f);
        private static readonly Color EnoughColor = new Color(0.24f, 0.38f, 0.19f, 1f);
        private static readonly Color MissingColor = new Color(0.55f, 0.16f, 0.10f, 1f);

        public void Initialize(Image icon, TMP_Text nameLabel, TMP_Text requiredLabel, TMP_Text ownedLabel)
        {
            iconImage = icon;
            nameText = nameLabel;
            amountText = requiredLabel;
            ownedText = ownedLabel;
        }

        public void Bind(CraftingIngredient ingredient, int owned)
        {
            var item = ingredient.Item;
            bool enough = owned >= ingredient.Amount;

            gameObject.SetActive(true);

            if (iconImage != null)
            {
                iconImage.sprite = item != null ? item.ItemIcon : null;
                iconImage.enabled = iconImage.sprite != null;
                iconImage.preserveAspect = true;
            }

            if (nameText != null)
            {
                nameText.text = item != null ? item.ItemName.ToUpperInvariant() : "UNKNOWN MATERIAL";
                nameText.color = InkColor;
            }

            if (amountText != null)
            {
                amountText.text = $"x{ingredient.Amount}";
                amountText.color = enough ? EnoughColor : MissingColor;
            }

            if (ownedText != null)
            {
                ownedText.text = $"{owned} owned";
                ownedText.color = enough ? EnoughColor : MissingColor;
            }
        }

        public void Hide()
        {
            gameObject.SetActive(false);
        }
    }
}

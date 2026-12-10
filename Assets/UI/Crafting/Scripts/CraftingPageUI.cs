using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LastExpedition.UI.Crafting
{
    // Inside the namespace so these types win over the older global inventory classes of the same name
    // (InventoryItemData, InventorySlotUI, InventoryUIController in Assets/UI/HUD Scripts).
    using LastExpedition.UI.Inventory;

    /// <summary>
    /// One physical page of the journal. Displays a single recipe: name, icon, short
    /// description, required materials with amounts and a craft button.
    /// </summary>
    public class CraftingPageUI : MonoBehaviour
    {
        [Header("Layout")]
        [SerializeField] private CanvasGroup contentGroup;
        [SerializeField] private RectTransform contentRect;
        [SerializeField] private GameObject contentRoot;
        [SerializeField] private GameObject emptyStateRoot;
        [SerializeField] private TMP_Text emptyStateText;

        [Header("Recipe header")]
        [SerializeField] private Image itemIcon;
        [SerializeField] private TMP_Text itemNameText;
        [SerializeField] private TMP_Text descriptionText;
        [SerializeField] private TMP_Text resultAmountText;

        [Header("Materials")]
        [SerializeField] private List<CraftingIngredientRowUI> ingredientRows = new List<CraftingIngredientRowUI>();

        [Header("Craft")]
        [SerializeField] private Button craftButton;
        [SerializeField] private TMP_Text craftButtonLabel;
        [SerializeField] private TMP_Text pageNumberText;

        private CraftingRecipeData _recipe;
        private Action<CraftingRecipeData> _craftRequested;

        public CanvasGroup ContentGroup => contentGroup;
        public RectTransform ContentRect => contentRect;

        private void Awake()
        {
            WireCraftButton();
        }

        private void WireCraftButton()
        {
            if (craftButton == null) return;
            craftButton.onClick.RemoveAllListeners();
            craftButton.onClick.AddListener(HandleCraftClicked);
        }

        public void Initialize(
            CanvasGroup group,
            RectTransform rect,
            GameObject content,
            GameObject emptyRoot,
            TMP_Text emptyLabel,
            Image icon,
            TMP_Text nameLabel,
            TMP_Text descriptionLabel,
            TMP_Text amountLabel,
            List<CraftingIngredientRowUI> rows,
            Button craftBtn,
            TMP_Text craftLabel,
            TMP_Text pageLabel)
        {
            contentGroup = group;
            contentRect = rect;
            contentRoot = content;
            emptyStateRoot = emptyRoot;
            emptyStateText = emptyLabel;
            itemIcon = icon;
            itemNameText = nameLabel;
            descriptionText = descriptionLabel;
            resultAmountText = amountLabel;
            ingredientRows = rows;
            craftButton = craftBtn;
            craftButtonLabel = craftLabel;
            pageNumberText = pageLabel;

            WireCraftButton();
        }

        public void Bind(CraftingRecipeData recipe, Func<InventoryItemData, int> getOwned, Action<CraftingRecipeData> craftRequested, int pageNumber)
        {
            _recipe = recipe;
            _craftRequested = craftRequested;

            if (pageNumberText != null)
            {
                pageNumberText.text = pageNumber > 0 ? pageNumber.ToString() : string.Empty;
            }

            if (recipe == null || recipe.ResultItem == null)
            {
                ShowEmpty();
                return;
            }

            if (contentRoot != null) contentRoot.SetActive(true);
            if (emptyStateRoot != null) emptyStateRoot.SetActive(false);

            bool enoughForAll = true;

            if (itemIcon != null)
            {
                itemIcon.sprite = recipe.PageIcon;
                itemIcon.enabled = itemIcon.sprite != null;
                itemIcon.preserveAspect = true;
            }

            if (itemNameText != null)
            {
                itemNameText.text = recipe.ResultItem.ItemName.ToUpperInvariant();
            }

            if (descriptionText != null)
            {
                descriptionText.text = recipe.Description;
            }

            if (resultAmountText != null)
            {
                resultAmountText.text = recipe.ResultAmount > 1 ? $"CRAFTS x{recipe.ResultAmount}" : string.Empty;
            }

            int ingredientCount = recipe.Ingredients != null ? recipe.Ingredients.Count : 0;
            for (int i = 0; i < ingredientRows.Count; i++)
            {
                if (ingredientRows[i] == null) continue;

                if (i < ingredientCount && recipe.Ingredients[i].Item != null)
                {
                    int owned = getOwned != null ? getOwned(recipe.Ingredients[i].Item) : 0;
                    if (owned < recipe.Ingredients[i].Amount) enoughForAll = false;
                    ingredientRows[i].Bind(recipe.Ingredients[i], owned);
                }
                else
                {
                    ingredientRows[i].Hide();
                }
            }

            if (craftButton != null)
            {
                craftButton.interactable = enoughForAll || recipe.AllowWithoutMaterials;
            }

            if (craftButtonLabel != null)
            {
                craftButtonLabel.text = enoughForAll || recipe.AllowWithoutMaterials ? recipe.ActionLabel : "MISSING MATERIALS";
            }
        }

        public void ShowEmpty()
        {
            _recipe = null;
            if (contentRoot != null) contentRoot.SetActive(false);
            if (emptyStateRoot != null) emptyStateRoot.SetActive(true);
            if (emptyStateText != null)
            {
                emptyStateText.text = "This page is blank.\nNew recipes are discovered on future expeditions.";
            }
        }

        public void SetAlpha(float alpha)
        {
            if (contentGroup != null) contentGroup.alpha = alpha;
        }

        public void SetInteractable(bool interactable)
        {
            if (contentGroup != null)
            {
                contentGroup.interactable = interactable;
                contentGroup.blocksRaycasts = interactable;
            }
        }

        private void HandleCraftClicked()
        {
            if (_recipe != null) _craftRequested?.Invoke(_recipe);
        }
    }
}

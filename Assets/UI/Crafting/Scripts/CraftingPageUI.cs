using System;
using System.Collections.Generic;
using LastExpedition.UI.Inventory;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LastExpedition.UI.Crafting
{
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

        private bool _layoutCaptured;
        private bool _guideLayoutActive;
        private Vector2 _recipeNamePosition;
        private Vector2 _recipeNameSize;
        private TextAlignmentOptions _recipeNameAlignment;
        private bool _recipeNameAutoSizing;
        private float _recipeNameFontSizeMin;
        private float _recipeNameFontSizeMax;
        private Vector2 _recipeDescriptionPosition;
        private Vector2 _recipeDescriptionSize;
        private TextOverflowModes _recipeOverflowMode;
        private TextWrappingModes _recipeWrappingMode;
        private TextAlignmentOptions _recipeDescriptionAlignment;
        private bool _recipeDescriptionAutoSizing;
        private float _recipeDescriptionFontSizeMin;
        private float _recipeDescriptionFontSizeMax;
        private float _recipeDescriptionLineSpacing;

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

            RestoreRecipeLayout();
            SetRecipeElementsActive(true);

            bool enoughForAll = true;

            if (itemIcon != null)
            {
                itemIcon.enabled = false;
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
                craftButton.interactable = enoughForAll;
            }

            if (craftButtonLabel != null)
            {
                craftButtonLabel.text = enoughForAll ? "CRAFT" : "MISSING MATERIALS";
            }
        }

        /// <summary>
        /// Displays one hand-written guidebook page: the title sits in the header and the
        /// body fills the page. All recipe-only elements (icon frame, materials, craft
        /// button) are hidden for the lifetime of the page.
        /// </summary>
        public void BindGuide(GuidePageContent content, int pageNumber)
        {
            BindGuide(content.title, content.body, pageNumber);
        }

        /// <summary>
        /// Displays one hand-written guidebook page: the title sits in the header and the
        /// body fills the page. All recipe-only elements (icon frame, materials, craft
        /// button) are hidden for the lifetime of the page.
        /// </summary>
        public void BindGuide(string title, string body, int pageNumber)
        {
            _recipe = null;
            _craftRequested = null;

            if (pageNumberText != null)
            {
                pageNumberText.text = pageNumber > 0 ? pageNumber.ToString() : string.Empty;
            }

            if (contentRoot != null) contentRoot.SetActive(true);
            if (emptyStateRoot != null) emptyStateRoot.SetActive(false);

            ApplyGuideLayout();
            SetRecipeElementsActive(false);

            if (itemIcon != null)
            {
                itemIcon.sprite = null;
                itemIcon.enabled = false;
            }

            if (itemNameText != null)
            {
                itemNameText.text = string.IsNullOrWhiteSpace(title) ? string.Empty : title.ToUpperInvariant();
            }

            if (descriptionText != null)
            {
                descriptionText.text = body ?? string.Empty;
            }

            if (resultAmountText != null)
            {
                resultAmountText.text = string.Empty;
            }

            if (craftButton != null)
            {
                craftButton.gameObject.SetActive(false);
            }

            if (ingredientRows != null)
            {
                foreach (var row in ingredientRows)
                {
                    if (row != null) row.Hide();
                }
            }
        }

        private void CaptureRecipeLayout()
        {
            if (_layoutCaptured) return;
            _layoutCaptured = true;

            if (itemNameText != null)
            {
                _recipeNamePosition = itemNameText.rectTransform.anchoredPosition;
                _recipeNameSize = itemNameText.rectTransform.sizeDelta;
                _recipeNameAlignment = itemNameText.alignment;
                _recipeNameAutoSizing = itemNameText.enableAutoSizing;
                _recipeNameFontSizeMin = itemNameText.fontSizeMin;
                _recipeNameFontSizeMax = itemNameText.fontSizeMax;
            }

            if (descriptionText != null)
            {
                _recipeDescriptionPosition = descriptionText.rectTransform.anchoredPosition;
                _recipeDescriptionSize = descriptionText.rectTransform.sizeDelta;
                _recipeOverflowMode = descriptionText.overflowMode;
                _recipeWrappingMode = descriptionText.textWrappingMode;
                _recipeDescriptionAlignment = descriptionText.alignment;
                _recipeDescriptionAutoSizing = descriptionText.enableAutoSizing;
                _recipeDescriptionFontSizeMin = descriptionText.fontSizeMin;
                _recipeDescriptionFontSizeMax = descriptionText.fontSizeMax;
                _recipeDescriptionLineSpacing = descriptionText.lineSpacing;
            }
        }

        private void ApplyGuideLayout()
        {
            if (contentRect == null) return;

            CaptureRecipeLayout();
            _guideLayoutActive = true;

            if (itemNameText != null)
            {
                var rect = itemNameText.rectTransform;
                rect.anchorMin = new Vector2(0f, 1f);
                rect.anchorMax = new Vector2(0f, 1f);
                rect.pivot = new Vector2(0f, 1f);
                rect.anchoredPosition = new Vector2(0f, -4f);
                rect.sizeDelta = new Vector2(636f, 56f);
                itemNameText.alignment = TextAlignmentOptions.Left;
                itemNameText.enableAutoSizing = true;
                itemNameText.fontSizeMin = 20f;
                itemNameText.fontSizeMax = 33f;
            }

            if (descriptionText != null)
            {
                var rect = descriptionText.rectTransform;
                rect.anchorMin = new Vector2(0f, 1f);
                rect.anchorMax = new Vector2(0f, 1f);
                rect.pivot = new Vector2(0f, 1f);
                rect.anchoredPosition = new Vector2(0f, -76f);
                rect.sizeDelta = new Vector2(636f, 606f);
                descriptionText.alignment = TextAlignmentOptions.TopLeft;
                descriptionText.overflowMode = TextOverflowModes.Overflow;
                descriptionText.textWrappingMode = TextWrappingModes.Normal;
                descriptionText.enableAutoSizing = true;
                descriptionText.fontSizeMin = 14f;
                descriptionText.fontSizeMax = 22f;
                descriptionText.lineSpacing = 4f;
            }
        }

        private void RestoreRecipeLayout()
        {
            if (!_guideLayoutActive) return;
            _guideLayoutActive = false;

            if (itemNameText != null)
            {
                itemNameText.rectTransform.anchoredPosition = _recipeNamePosition;
                itemNameText.rectTransform.sizeDelta = _recipeNameSize;
                itemNameText.alignment = _recipeNameAlignment;
                itemNameText.enableAutoSizing = _recipeNameAutoSizing;
                itemNameText.fontSizeMin = _recipeNameFontSizeMin;
                itemNameText.fontSizeMax = _recipeNameFontSizeMax;
            }

            if (descriptionText != null)
            {
                descriptionText.rectTransform.anchoredPosition = _recipeDescriptionPosition;
                descriptionText.rectTransform.sizeDelta = _recipeDescriptionSize;
                descriptionText.overflowMode = _recipeOverflowMode;
                descriptionText.textWrappingMode = _recipeWrappingMode;
                descriptionText.alignment = _recipeDescriptionAlignment;
                descriptionText.enableAutoSizing = _recipeDescriptionAutoSizing;
                descriptionText.fontSizeMin = _recipeDescriptionFontSizeMin;
                descriptionText.fontSizeMax = _recipeDescriptionFontSizeMax;
                descriptionText.lineSpacing = _recipeDescriptionLineSpacing;
            }
        }

        private void SetRecipeElementsActive(bool active)
        {
            if (contentRect == null) return;

            SetChildActive("IconFrame", active);
            SetChildActive("ResultAmount", active);
            SetChildActive("Divider", active);
            SetChildActive("DividerDiamond", active);
            SetChildActive("MaterialsLabel", active);
            SetChildActive("IngredientRows", active);
            SetChildActive("CraftButton", active);
        }

        private void SetChildActive(string childName, bool active)
        {
            var child = contentRect.Find(childName);
            if (child != null)
            {
                child.gameObject.SetActive(active);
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

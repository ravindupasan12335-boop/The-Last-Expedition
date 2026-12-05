using System.Collections.Generic;
using LastExpedition.UI.Inventory;
using UnityEngine;

namespace LastExpedition.UI.Crafting
{
    /// <summary>
    /// A single journal page: one craftable item, its short description and required materials.
    /// </summary>
    [CreateAssetMenu(fileName = "NewCraftingRecipe", menuName = "The Last Expedition/Crafting Recipe")]
    public class CraftingRecipeData : ScriptableObject
    {
        [Header("Result")]
        [SerializeField] private string recipeId;
        [SerializeField] private InventoryItemData resultItem;
        [SerializeField, Min(1)] private int resultAmount = 1;

        [Header("Journal Page")]
        [SerializeField] private Sprite pageIcon;
        [TextArea(2, 5)]
        [SerializeField] private string description;

        [Header("Required Materials")]
        [SerializeField] private List<CraftingIngredient> ingredients = new List<CraftingIngredient>();

        public string RecipeId => string.IsNullOrEmpty(recipeId) ? name : recipeId;
        public InventoryItemData ResultItem => resultItem;
        public int ResultAmount => Mathf.Max(1, resultAmount);
        public Sprite PageIcon => pageIcon != null ? pageIcon : (resultItem != null ? resultItem.ItemIcon : null);

        public string Description
        {
            get
            {
                if (!string.IsNullOrWhiteSpace(description)) return description;
                return resultItem != null ? resultItem.Description : string.Empty;
            }
        }

        public IReadOnlyList<CraftingIngredient> Ingredients => ingredients;

        /// <summary>Editor/build helper for generating the recipe assets.</summary>
        public void Configure(
            string id,
            InventoryItemData result,
            int amount,
            string pageDescription,
            Sprite icon,
            List<CraftingIngredient> requiredMaterials)
        {
            recipeId = id;
            resultItem = result;
            resultAmount = Mathf.Max(1, amount);
            description = pageDescription;
            pageIcon = icon;
            ingredients = requiredMaterials ?? new List<CraftingIngredient>();
        }
    }
}

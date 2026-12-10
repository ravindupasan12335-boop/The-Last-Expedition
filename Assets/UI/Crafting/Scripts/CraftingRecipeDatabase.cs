using System.Collections.Generic;
using UnityEngine;

namespace LastExpedition.UI.Crafting
{
    /// <summary>
    /// Ordered list of recipes shown as pages in the crafting journal.
    /// </summary>
    [CreateAssetMenu(fileName = "CraftingRecipeDatabase", menuName = "The Last Expedition/Crafting Recipe Database")]
    public class CraftingRecipeDatabase : ScriptableObject
    {
        [SerializeField] private List<CraftingRecipeData> recipes = new List<CraftingRecipeData>();

        public IReadOnlyList<CraftingRecipeData> Recipes => recipes;

        /// <summary>Replaces the pages (e.g. recipes made at runtime by CraftingJournalBridge).</summary>
        public void SetRecipes(List<CraftingRecipeData> pages)
        {
            recipes = pages ?? new List<CraftingRecipeData>();
        }

        public CraftingRecipeData GetRecipe(int index)
        {
            if (index < 0 || index >= recipes.Count) return null;
            return recipes[index];
        }
    }
}

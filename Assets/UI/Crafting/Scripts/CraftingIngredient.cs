using System;
using LastExpedition.UI.Inventory;
using UnityEngine;

namespace LastExpedition.UI.Crafting
{
    /// <summary>
    /// One required material entry on a crafting recipe page.
    /// </summary>
    [Serializable]
    public struct CraftingIngredient
    {
        [SerializeField] private InventoryItemData item;
        [SerializeField, Min(1)] private int amount;

        public InventoryItemData Item => item;
        public int Amount => Mathf.Max(1, amount);

        public CraftingIngredient(InventoryItemData item, int amount)
        {
            this.item = item;
            this.amount = Mathf.Max(1, amount);
        }
    }
}

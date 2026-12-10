using System;
using UnityEngine;

namespace LastExpedition.UI.Crafting
{
    // Inside the namespace so these types win over the older global inventory classes of the same name
    // (InventoryItemData, InventorySlotUI, InventoryUIController in Assets/UI/HUD Scripts).
    using LastExpedition.UI.Inventory;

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

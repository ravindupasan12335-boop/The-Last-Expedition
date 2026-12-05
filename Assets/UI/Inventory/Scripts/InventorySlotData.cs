using System;

namespace LastExpedition.UI.Inventory
{
    /// <summary>
    /// Runtime data for a single slot inside a backpack pocket.
    /// </summary>
    [Serializable]
    public class InventorySlotData
    {
        public InventoryItemData item;
        public int quantity;

        public bool IsEmpty => item == null || quantity <= 0;

        public void Clear()
        {
            item = null;
            quantity = 0;
        }
    }
}

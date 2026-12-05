using UnityEngine;

namespace LastExpedition.UI.Inventory
{
    /// <summary>
    /// ScriptableObject defining an inventory item's display info and pocket placement.
    /// </summary>
    [CreateAssetMenu(fileName = "NewInventoryItem", menuName = "The Last Expedition/Inventory Item")]
    public class InventoryItemData : ScriptableObject
    {
        [Header("Identity")]
        [SerializeField] private string itemId;
        [SerializeField] private string itemName;
        [SerializeField] private Sprite itemIcon;

        [Header("Description")]
        [TextArea(3, 6)]
        [SerializeField] private string description;

        [Header("Storage")]
        [SerializeField] private InventoryPocketType defaultPocket = InventoryPocketType.MainCompartment;
        [SerializeField] private bool isStackable = true;
        [SerializeField] private int maxStackSize = 99;

        public string ItemId => string.IsNullOrEmpty(itemId) ? name : itemId;
        public string ItemName => string.IsNullOrEmpty(itemName) ? name : itemName;
        public Sprite ItemIcon => itemIcon;
        public string Description => description;
        public InventoryPocketType DefaultPocket => defaultPocket;
        public bool IsStackable => isStackable;
        public int MaxStackSize => Mathf.Max(1, maxStackSize);

        /// <summary>
        /// Makes an item at runtime (not saved as an asset). Used when another inventory feeds this UI
        /// (the player's own inventory shows its items here through BackpackInventoryBridge).
        /// </summary>
        public static InventoryItemData CreateRuntime(string id, string displayName, Sprite icon, string text)
        {
            var item = CreateInstance<InventoryItemData>();
            item.itemId = id;
            item.name = displayName;
            item.SetRuntimeData(displayName, icon, text);
            return item;
        }

        /// <summary>Updates the name, picture and text of a runtime item.</summary>
        public void SetRuntimeData(string displayName, Sprite icon, string text)
        {
            itemName = displayName;
            itemIcon = icon;
            description = text;
        }
    }
}

using UnityEngine;

[CreateAssetMenu(fileName = "NewInventoryItem", menuName = "Inventory/Item Data")]
public class InventoryItemData : ScriptableObject
{
    public string itemName = "The Item";
    public Sprite icon;

    [TextArea(3, 6)]
    public string description = "This item can do this or that";
}
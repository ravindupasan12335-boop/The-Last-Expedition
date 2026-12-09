using System;
using UnityEngine;

/// <summary>
/// One entry of the crafting menu (B, or the Crafting button in the inventory). Two kinds:
///
/// ITEM (tools, weapons...: axe, spear, torch): "Craft" takes the Needs from your inventory, waits Craft Time
///   seconds (progress bar) and gives you the Result Prefab (into your hand / hotbar / inventory, like pressing F on it).
///   Add one: select the prefab and use Tools > The Last Expedition > Building > Make Crafting Recipe From Selected Prefab,
///   or right click in the Project window > Create > The Last Expedition > Build Recipe and set Kind = Item.
///
/// STRUCTURE (campfire, shelter...): placed in the world. Three prefabs, like Green Hell:
///   Preview = visual only, follows your aim (green = can place, red = can't).
///   Ghost   = placed with left click: see-through pieces (GhostSlot), fill each one with F using the item it needs.
///   Final   = spawned when every piece is filled.
/// Recipes in a "Resources/Building/Recipes" folder show up in the menu by themselves.
/// Create one: right click in the Project window > Create > The Last Expedition > Build Recipe.
/// </summary>
[CreateAssetMenu(menuName = "The Last Expedition/Build Recipe", fileName = "New Build Recipe")]
public class BuildRecipe : ScriptableObject
{
    [Serializable]
    public class Requirement
    {
        public string itemName = "Stick";
        [Min(1)] public int amount = 1;
        [Tooltip("Optional other way to pay this need (e.g. 5 Stick OR 1 Wood). Empty = no other way.")]
        public string orItemName = "";
        [Min(0)] public int orAmount = 0;

        public bool HasAlternative => !string.IsNullOrWhiteSpace(orItemName) && orAmount > 0;

        /// <summary>The way the player pays now: the main item if they have enough, else the other one if they
        /// have enough of that, else the main one (so "missing" shows the main item).</summary>
        public void Pick(out string item, out int count)
        {
            item = itemName; count = amount;
            if (!HasAlternative || GhostSlot.CountAvailable(itemName) >= amount) return;
            if (GhostSlot.CountAvailable(orItemName) >= orAmount) { item = orItemName; count = orAmount; }
        }

        public bool Affordable { get { Pick(out string i, out int n); return GhostSlot.CountAvailable(i) >= n; } }

        /// <summary>"5 Stick" or "5 Stick or 1 Wood".</summary>
        public string Label => HasAlternative ? $"{amount} {itemName} or {orAmount} {orItemName}" : $"{amount} {itemName}";
    }

    public enum Kind { Structure, Item }

    [Tooltip("Item = crafted in your hands (no placing). Structure = placed in the world as a blueprint you fill.")]
    public Kind kind = Kind.Structure;

    [Header("Menu")]
    public string recipeName = "Campfire";
    [TextArea(2, 4)] public string description;
    [Tooltip("Tab in the menu (Fire, Shelter, Storage...).")]
    public string category = "Fire";
    [Tooltip("Optional picture in the menu.")]
    public Texture2D icon;

    [Header("Item (Kind = Item)")]
    [Tooltip("What you get (a tool / weapon / item prefab you can pick up with F).")]
    public GameObject resultPrefab;
    [Tooltip("How many you get.")]
    [Min(1)] public int resultAmount = 1;
    [Tooltip("Seconds it takes to craft.")]
    [Min(0f)] public float craftTime = 5f;
    [Tooltip("Tools / weapons: how many hits it lasts before it breaks. 0 = never breaks.")]
    [Min(0)] public int durability = 0;

    [Header("Structure prefabs (Kind = Structure)")]
    public GameObject previewPrefab;
    public GameObject ghostPrefab;
    public GameObject finalPrefab;

    [Header("Placement")]
    [Tooltip("None = placed on the ground. Wall / Roof / Floor = snaps onto a matching Snap Point of a built structure.")]
    public SnapType snapType = SnapType.None;
    [Tooltip("Half size of the space that must be free of other objects (metres).")]
    public Vector3 clearanceHalfSize = new Vector3(0.6f, 0.4f, 0.6f);
    [Tooltip("Steepest ground it can stand on (degrees).")]
    [Range(0f, 90f)] public float maxSlope = 30f;
    [Tooltip("Furthest you can place it from the camera (metres).")]
    public float maxPlaceDistance = 6f;

    [Header("Needs (change the amounts freely)")]
    [Tooltip("Item: taken from your inventory when crafting. Structure: what the blueprint needs " +
             "(the campfire's blueprint pieces are rebuilt to match when you change these).")]
    public Requirement[] requirements = new Requirement[0];
}

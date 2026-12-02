using System;
using UnityEngine;

/// <summary>
/// One buildable structure (campfire, shelter frame, wall...) for the crafting menu (B).
/// Three prefabs, like Green Hell:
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
    }

    [Header("Menu")]
    public string recipeName = "Campfire";
    [TextArea(2, 4)] public string description;
    [Tooltip("Tab in the menu (Fire, Shelter, Storage...).")]
    public string category = "Fire";
    [Tooltip("Optional picture in the menu.")]
    public Texture2D icon;

    [Header("Prefabs")]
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

    [Header("Needs (shown in the menu; the ghost's pieces decide what is really used)")]
    public Requirement[] requirements = new Requirement[0];
}

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Turns on the new inventory screens for the player (lives in Assets/Resources/NewInventoryUI.asset):
///   - the BACKPACK inventory (Tab): Nandun's 5-pocket backpack window showing the player's own inventory
///     (hand slots, bag, food, story items, notes) - see BackpackInventoryBridge.
///   - the CRAFTING JOURNAL (B): the illustrated book showing our Build Recipes - see CraftingJournalBridge.
/// In every scene with the player, the two prefabs are added at Play by themselves (if the scene doesn't
/// already have them). Untick a box to go back to the old window for that one.
/// </summary>
[CreateAssetMenu(menuName = "The Last Expedition/New Inventory UI Settings", fileName = "NewInventoryUI")]
public class NewInventoryUISettings : ScriptableObject
{
    [Serializable]
    public class MaterialIcon
    {
        [Tooltip("Words in the item name that use this picture, separated by commas (e.g. stick, log, wood).")]
        public string keywords = "wood";
        public Sprite icon;
    }

    [Header("Backpack inventory (Tab)")]
    public bool useBackpackInventory = true;
    public GameObject backpackInventoryPrefab;
    [Header("Pocket sizes: slots shown (grows past this if you carry more) and slots per row")]
    [Tooltip("Bag (main compartment): how many slots it shows.")]
    [Min(1)] public int bagSlots = 12;
    [Min(1)] public int bagColumns = 4;
    [Tooltip("Food & Medicine (left pouch).")]
    [Min(1)] public int foodSlots = 6;
    [Min(1)] public int foodColumns = 3;
    [Tooltip("Story Items (right pouch).")]
    [Min(1)] public int storySlots = 4;
    [Min(1)] public int storyColumns = 2;
    [Tooltip("Hand slots (top flap): always the 4 hotbar slots; this is only how many per row.")]
    [Min(1)] public int handColumns = 4;

    [Header("Crafting journal (B)")]
    public bool useCraftingJournal = true;
    public GameObject craftingJournalPrefab;

    [Header("Pictures for items that have none")]
    [Tooltip("Items without an icon in their Inventory Item Data use the first picture whose keyword is in their name.")]
    public List<MaterialIcon> materialIcons = new List<MaterialIcon>();

    static NewInventoryUISettings cached;

    public static NewInventoryUISettings Load()
    {
        if (cached == null) cached = Resources.Load<NewInventoryUISettings>("NewInventoryUI");
        return cached;
    }

    /// <summary>A stand-in picture for an item without an icon (wood, stone, rope...), or null.</summary>
    public static Sprite MaterialIconFor(string itemName)
    {
        NewInventoryUISettings s = Load();
        if (s == null || string.IsNullOrEmpty(itemName)) return null;
        string n = itemName.ToLowerInvariant();
        foreach (MaterialIcon m in s.materialIcons)
        {
            if (m == null || m.icon == null || string.IsNullOrEmpty(m.keywords)) continue;
            foreach (string k in m.keywords.Split(','))
            {
                string key = k.Trim().ToLowerInvariant();
                if (key.Length > 0 && n.Contains(key)) return m.icon;
            }
        }
        return null;
    }

    // ---------------------------------------------------------------- adding the screens at Play

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { cached = null; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        SetUpScene();
    }

    static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => SetUpScene();

    /// <summary>Adds the backpack and the journal (with their bridges) if this scene has the player.</summary>
    public static void SetUpScene()
    {
        if (FindAnyObjectByType<Cube_Player_Movement>() == null) return;   // no player: e.g. a UI test scene
        NewInventoryUISettings s = Load();
        if (s == null) return;

        if (s.useBackpackInventory)
        {
            var ui = FindAnyObjectByType<LastExpedition.UI.Inventory.InventoryUIController>(FindObjectsInactive.Include);
            if (ui == null && s.backpackInventoryPrefab != null)
            {
                GameObject go = Instantiate(s.backpackInventoryPrefab);
                go.name = s.backpackInventoryPrefab.name;
                ui = go.GetComponentInChildren<LastExpedition.UI.Inventory.InventoryUIController>(true);
            }
            if (ui != null && ui.GetComponent<BackpackInventoryBridge>() == null) ui.gameObject.AddComponent<BackpackInventoryBridge>();
        }

        if (s.useCraftingJournal)
        {
            var journal = FindAnyObjectByType<LastExpedition.UI.Crafting.CraftingJournalUIController>(FindObjectsInactive.Include);
            if (journal == null && s.craftingJournalPrefab != null)
            {
                GameObject go = Instantiate(s.craftingJournalPrefab);
                go.name = s.craftingJournalPrefab.name;
                journal = go.GetComponentInChildren<LastExpedition.UI.Crafting.CraftingJournalUIController>(true);
            }
            if (journal != null && journal.GetComponent<CraftingJournalBridge>() == null) journal.gameObject.AddComponent<CraftingJournalBridge>();
        }

        if (FindAnyObjectByType<UnityEngine.EventSystems.EventSystem>() == null)
            new GameObject("EventSystem", typeof(UnityEngine.EventSystems.EventSystem),
                typeof(UnityEngine.InputSystem.UI.InputSystemUIInputModule));
    }
}

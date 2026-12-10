using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Hooks the new player UI (made in Assets/Scenes/final.unity) up to the game:
///   1. Tools > The Last Expedition > UI > Copy Final Scene UI Into Open Scene
///      copies HUD_Canvas, Inventory (and the EventSystem if missing) into the open scene (the one with the player).
///      Runs by itself once for a scene that has the player but no HUD yet.
///   2. Tools > The Last Expedition > UI > Make Item Descriptions
///      makes an InventoryItemData (name, description, and for food / drinks / medicine what they restore) for every
///      item in the game, in Assets/Resources/Items. Runs by itself; items you already have are never overwritten,
///      so edit them freely (e.g. how much hunger a Fried Fish gives back).
/// </summary>
[InitializeOnLoad]
public static class SurvivalUISetup
{
    const string FinalScene = "Assets/Scenes/final.unity";
    const string ItemDir = "Assets/Resources/Items";

    static SurvivalUISetup()
    {
        EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            MakeItemDescriptions(false);

            Scene scene = SceneManager.GetActiveScene();
            string key = "TLE.FinalUICopied." + scene.path;
            if (!scene.IsValid() || string.IsNullOrEmpty(scene.path) || scene.path == FinalScene || EditorPrefs.GetBool(key, false)) return;
            if (Object.FindAnyObjectByType<Cube_Player_Movement>() == null) return;
            if (Object.FindAnyObjectByType<PlayerStatusHUD>(FindObjectsInactive.Include) != null) { EditorPrefs.SetBool(key, true); return; }
            if (CopyFinalUI()) EditorPrefs.SetBool(key, true);
        };
    }

    [MenuItem("Tools/The Last Expedition/UI/Copy Final Scene UI Into Open Scene")]
    static void CopyMenu() => CopyFinalUI();

    static bool CopyFinalUI()
    {
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(FinalScene) == null) { Debug.LogWarning("No " + FinalScene); return false; }
        Scene target = SceneManager.GetActiveScene();
        if (target.path == FinalScene) { Debug.LogWarning("Open the scene with the player first (not final.unity)."); return false; }

        Scene final = SceneManager.GetSceneByPath(FinalScene);
        bool openedHere = !final.isLoaded;
        if (openedHere) final = EditorSceneManager.OpenScene(FinalScene, OpenSceneMode.Additive);

        bool hasEventSystem = false;
        foreach (GameObject r in target.GetRootGameObjects())
            if (r.GetComponentInChildren<UnityEngine.EventSystems.EventSystem>(true) != null) hasEventSystem = true;
        int copied = 0;
        foreach (GameObject root in final.GetRootGameObjects())
        {
            bool ui = root.GetComponentInChildren<Canvas>(true) != null && root.GetComponentInChildren<Camera>(true) == null;
            bool events = root.GetComponent<UnityEngine.EventSystems.EventSystem>() != null;
            if (!ui && !(events && !hasEventSystem)) continue;
            GameObject copy = Object.Instantiate(root);
            copy.name = root.name;
            SceneManager.MoveGameObjectToScene(copy, target);
            Undo.RegisterCreatedObjectUndo(copy, "Copy Final UI");
            copied++;
        }
        if (openedHere) EditorSceneManager.CloseScene(final, true);
        EditorSceneManager.MarkSceneDirty(target);
        Debug.Log($"Copied {copied} UI object(s) from final.unity into {target.name} (HUD bars + inventory window). Save the scene to keep them.");
        return copied > 0;
    }

    // ---------------------------------------------------------------- item descriptions

    [MenuItem("Tools/The Last Expedition/UI/Make Item Descriptions")]
    static void MakeMenu() => MakeItemDescriptions(true);

    static void MakeItemDescriptions(bool log)
    {
        if (!AssetDatabase.IsValidFolder("Assets/Resources")) AssetDatabase.CreateFolder("Assets", "Resources");
        if (!AssetDatabase.IsValidFolder(ItemDir)) AssetDatabase.CreateFolder("Assets/Resources", "Items");
        int made = 0;

        // Food:                         hunger water health stamina
        made += Food("Fresh Fish",  "A raw fish. Better cooked - eating it raw can make you sick.", 15, 3, -5, 0);
        made += Food("Fried Fish",  "Fish cooked over a fire. Filling and safe.", 35, 0, 3, 5);
        made += Food("Raw Meat",    "Raw meat from an animal. Cook it on a lit campfire first - eaten raw it will probably make you sick.", 10, 0, 0, 0);
        made += Food("Cooked Meat", "Meat cooked over a campfire. Filling and safe.", 45, 0, 5, 10);
        made += Food("Ham",         "A piece of ham. Salty: it makes you thirsty.", 25, -5, 0, 0);
        made += Food("Fried Ham",   "Ham fried over a fire.", 40, -5, 3, 5);
        made += Food("Canned Food", "A tin of preserved food. Keeps forever.", 30, 5, 0, 0);
        made += Food("Food",        "Something to eat.", 25, 0, 0, 0);
        // Drinks
        made += Drink("Milk",       "A carton of milk.", 10, 25);
        made += Drink("Canteen",    "A canteen of clean water.", 0, 40);
        // Medicine
        made += Medicine("Medical Supplies", "Bandages and disinfectant. Treats wounds.", 35);
        made += Medicine("Splint",  "Holds a broken bone in place so it can heal.", 20);
        // Materials / tools (not usable from the inventory)
        made += Plain("Stick",      "A straight stick. Used to build fires, tools and shelters.");
        made += Plain("Stone",      "A small stone. Used for campfires and tools.");
        made += Plain("Nut",        "A metal nut. Spare part for repairs.");
        made += Plain("Bolt",       "A metal bolt. Spare part for repairs.");
        made += Plain("Duct Tape",  "Fixes almost anything.");
        made += Plain("Flare Ammo", "A signal flare cartridge for the flare gun.");
        made += Plain("Flare Gun",  "Fires a bright signal flare into the sky. Needs Flare Ammo.");
        made += Plain("Flashlight", "A battery flashlight.");
        made += Plain("Binoculars", "See far away.");
        made += Plain("Walkie Talkie", "A short range radio.");
        made += Plain("Pickaxe",    "Breaks rock.");
        made += Plain("Pipe Wrench","A heavy wrench for pipes and bolts.");
        made += Plain("Screwdriver","Turns screws.");
        made += Plain("Shovel",     "Digs.");
        made += Plain("Hammer",     "Hammers nails, smashes things.");
        made += Plain("Spanner",    "Tightens nuts and bolts.");
        made += Plain("Wrench",     "Tightens nuts and bolts.");
        made += Plain("Modern Axe", "A sharp modern axe.");
        made += Plain("Axe",        "Chops trees.");
        made += Plain("Spear",      "Stab with left click, hold G to throw.");
        made += Plain("Machete",    "Clears plants and fights.");
        made += Plain("Fire Axe",   "A heavy red fire axe.");
        made += Plain("Torch",      "Gives light. R lights it or puts it out.");
        made += Plain("Rock",       "A rock you can throw (hold G).");

        if (made > 0) AssetDatabase.SaveAssets();
        if (log || made > 0) Debug.Log($"Item descriptions: made {made} new item(s) in {ItemDir} (existing ones kept). Edit them to change names, descriptions, icons and what food restores.");
    }

    static int Food(string name, string desc, float hunger, float water, float health, float stamina)
        => Make(name, desc, true, "Eat", hunger, water, health, stamina);
    static int Drink(string name, string desc, float hunger, float water)
        => Make(name, desc, true, "Drink", hunger, water, 0, 0);
    static int Medicine(string name, string desc, float health)
        => Make(name, desc, true, "Use", 0, 0, health, 0);
    static int Plain(string name, string desc)
        => Make(name, desc, false, "Use", 0, 0, 0, 0);

    static int Make(string name, string desc, bool consumable, string verb, float hunger, float water, float health, float stamina)
    {
        string path = $"{ItemDir}/{name}.asset";
        if (AssetDatabase.LoadAssetAtPath<InventoryItemData>(path) != null) return 0;
        var d = ScriptableObject.CreateInstance<InventoryItemData>();
        d.itemName = name;
        d.description = desc;
        d.consumable = consumable;
        d.useVerb = verb;
        d.hungerRestore = hunger;
        d.waterRestore = water;
        d.healthRestore = health;
        d.staminaRestore = stamina;
        AssetDatabase.CreateAsset(d, path);
        return 1;
    }
}

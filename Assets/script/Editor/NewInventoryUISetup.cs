using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Tools > The Last Expedition > UI > Add Backpack + Crafting Journal To Prototype Player
/// Copies Nandun's backpack inventory (Inventory_Canvas) and Crafting Journal from final.unity into the prototype player scene,
/// with the bridges that connect them to our player (BackpackInventoryBridge, CraftingJournalBridge),
/// and saves that scene. Other open scenes are left alone.
/// "...To Open Scene" does the same for the active scene (save it yourself).
/// </summary>
static class NewInventoryUISetup
{
    const string PrototypeScene = "Assets/Scenes/prototype player.unity";
    const string BackpackPrefab = "Assets/UI/Inventory/Inventory_Canvas.prefab";
    const string JournalPrefab = "Assets/UI/Crafting/Prefabs/Crafting_Journal.prefab";

    [MenuItem("Tools/The Last Expedition/UI/Add Backpack + Crafting Journal To Prototype Player")]
    static void AddToPrototypePlayer()
    {
        if (Application.isPlaying) { Debug.LogWarning("Stop Play mode first."); return; }

        Scene scene = SceneManager.GetSceneByPath(PrototypeScene);
        bool openedHere = !scene.isLoaded;
        if (openedHere) scene = EditorSceneManager.OpenScene(PrototypeScene, OpenSceneMode.Additive);

        AddTo(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("Backpack inventory + Crafting Journal added to the prototype player scene (saved).");

        if (openedHere && SceneManager.sceneCount > 1) EditorSceneManager.CloseScene(scene, true);
    }

    [MenuItem("Tools/The Last Expedition/UI/Add Backpack + Crafting Journal To Open Scene")]
    static void AddToOpenScene()
    {
        if (Application.isPlaying) { Debug.LogWarning("Stop Play mode first."); return; }
        Scene scene = SceneManager.GetActiveScene();
        AddTo(scene);
        EditorSceneManager.MarkSceneDirty(scene);
        Debug.Log($"Backpack inventory + Crafting Journal added to {scene.name} - save the scene.");
    }

    const string FinalScene = "Assets/Scenes/final.unity";

    /// <summary>
    /// Copies Nandun's finished backpack + journal canvases from final.unity (the prefab files hold an older look;
    /// his final design is in that scene) and adds the bridges. Replaces copies added before.
    /// </summary>
    static void AddTo(Scene scene)
    {
        // Remove earlier copies so running it again doesn't double them.
        foreach (GameObject root in scene.GetRootGameObjects())
            if (root.GetComponentInChildren<LastExpedition.UI.Inventory.InventoryUIController>(true) != null ||
                root.GetComponentInChildren<LastExpedition.UI.Crafting.CraftingJournalUIController>(true) != null)
                Undo.DestroyObjectImmediate(root);

        Scene final = SceneManager.GetSceneByPath(FinalScene);
        bool openedHere = !final.isLoaded;
        if (openedHere) final = EditorSceneManager.OpenScene(FinalScene, OpenSceneMode.Additive);

        GameObject backpackSource = RootWith<LastExpedition.UI.Inventory.InventoryUIController>(final);
        GameObject journalSource = RootWith<LastExpedition.UI.Crafting.CraftingJournalUIController>(final);
        GameObject backpack = backpackSource != null ? Copy(backpackSource, scene) : Place(BackpackPrefab, scene);
        GameObject journal = journalSource != null ? Copy(journalSource, scene) : Place(JournalPrefab, scene);
        if (openedHere) EditorSceneManager.CloseScene(final, true);

        var ui = backpack.GetComponentInChildren<LastExpedition.UI.Inventory.InventoryUIController>(true);
        if (ui != null && ui.GetComponent<BackpackInventoryBridge>() == null) ui.gameObject.AddComponent<BackpackInventoryBridge>();
        var book = journal.GetComponentInChildren<LastExpedition.UI.Crafting.CraftingJournalUIController>(true);
        if (book != null && book.GetComponent<CraftingJournalBridge>() == null) book.gameObject.AddComponent<CraftingJournalBridge>();
    }

    static GameObject RootWith<T>(Scene scene) where T : Component
    {
        if (!scene.IsValid()) return null;
        foreach (GameObject root in scene.GetRootGameObjects())
            if (root.GetComponentInChildren<T>(true) != null) return root;
        return null;
    }

    static GameObject Copy(GameObject source, Scene target)
    {
        GameObject copy = Object.Instantiate(source);
        copy.name = source.name;
        SceneManager.MoveGameObjectToScene(copy, target);
        Undo.RegisterCreatedObjectUndo(copy, "Copy " + source.name);
        return copy;
    }

    static T Find<T>(Scene scene) where T : Component
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            T found = root.GetComponentInChildren<T>(true);
            if (found != null) return found;
        }
        return null;
    }

    static GameObject Place(string path, Scene scene)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (prefab == null) { Debug.LogError("Missing prefab: " + path); return new GameObject("missing"); }
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
        Undo.RegisterCreatedObjectUndo(go, "Add " + prefab.name);
        return go;
    }
}

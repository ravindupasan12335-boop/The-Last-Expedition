using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Copies every game item in the "prototype player" scene into Assets/PREFABS/Game Items
/// as its own standalone prefab: pickups, tools, weapons, notes, memory chips, trees,
/// bushes, plants, rocks, campfire, torches, etc.
///
/// An "item" is either a prefab/model instance placed in the scene, or any object with a
/// WorldObject / IInteractable script. The player, cameras, lights, volumes and UI are left out.
/// Each copy keeps the scene version's settings (overrides included) but is unlinked from
/// its original prefab, and is saved at position 0,0,0. The scene itself is not changed.
/// Running it again overwrites the same files instead of making duplicates.
/// </summary>
public static class PrototypeItemsToPrefabs
{
    [MenuItem("Tools/Game Items/Make Prefabs From Prototype Player Items")]
    public static void RunItems() =>
        Export("Assets/Scenes/prototype player.unity", "Assets/PREFABS", "Game Items");

    /// <summary>Same thing for the "creatures" scene: every animal placed there
    /// (Leopard, Deer, Alligator, Snake, birds...) goes to Assets/PREFABS/creatures.</summary>
    [MenuItem("Tools/Game Items/Make Prefabs From Creatures Scene")]
    public static void RunCreatures() =>
        Export("Assets/Scenes/creatures.unity", "Assets/PREFABS", "creatures");

    static void Export(string ScenePath, string parentFolder, string folderName)
    {
        string Folder = parentFolder + "/" + folderName;
        if (EditorApplication.isPlaying)
        {
            EditorUtility.DisplayDialog("Game Items", "Exit Play mode first.", "OK");
            return;
        }
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        if (!AssetDatabase.IsValidFolder(Folder))
            AssetDatabase.CreateFolder(parentFolder, folderName);

        var items = new List<GameObject>();
        foreach (GameObject root in scene.GetRootGameObjects())
            Collect(root, items);

        var usedNames = new HashSet<string>();
        var seenPrefabKeys = new HashSet<string>();
        var made = new List<string>();
        var failed = new List<string>();

        try
        {
            for (int i = 0; i < items.Count; i++)
            {
                GameObject go = items[i];
                EditorUtility.DisplayProgressBar("Game Items", go.name, (float)i / items.Count);

                string baseName = CleanName(go.name);

                // Same prefab placed several times (Battery, Battery (2)...) -> one prefab.
                if (PrefabUtility.IsOutermostPrefabInstanceRoot(go))
                {
                    string src = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(go);
                    if (!seenPrefabKeys.Add(src + "|" + baseName)) continue;
                }

                string fileName = baseName;
                for (int n = 2; !usedNames.Add(fileName); n++) fileName = $"{baseName} {n}";
                string path = $"{Folder}/{fileName}.prefab";

                GameObject copy = Object.Instantiate(go);   // plain, unlinked copy
                copy.name = fileName;
                copy.transform.position = Vector3.zero;
                try
                {
                    bool ok;
                    PrefabUtility.SaveAsPrefabAsset(copy, path, out ok);
                    if (ok) made.Add(path); else failed.Add(go.name);
                }
                finally
                {
                    Object.DestroyImmediate(copy);
                }
            }
        }
        finally
        {
            EditorUtility.ClearProgressBar();
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log($"[Game Items] Saved {made.Count} prefab(s) to {Folder}:\n" + string.Join("\n", made) +
                  (failed.Count > 0 ? "\nFailed:\n" + string.Join("\n", failed) : ""));
        EditorUtility.DisplayDialog("Game Items",
            $"Saved {made.Count} prefab(s) to {Folder}." +
            (failed.Count > 0 ? $"\n{failed.Count} failed (see Console)." : ""), "OK");
    }

    static void Collect(GameObject go, List<GameObject> items)
    {
        if (IsExcluded(go)) return;

        bool isPlacedPrefab = PrefabUtility.IsOutermostPrefabInstanceRoot(go);
        if (isPlacedPrefab || IsInteractive(go))
        {
            items.Add(go);
            return;   // children belong to this item
        }

        foreach (Transform child in go.transform)
            Collect(child.gameObject, items);
    }

    static bool IsInteractive(GameObject go)
    {
        foreach (MonoBehaviour mb in go.GetComponents<MonoBehaviour>())
            if (mb is WorldObject || mb is IInteractable) return true;
        return false;
    }

    static bool IsExcluded(GameObject go)
    {
        // Player rig, cameras, UI, lighting.
        if (go.GetComponentInChildren<Camera>(true) != null) return true;
        if (go.GetComponentInChildren<CharacterController>(true) != null) return true;
        if (go.GetComponentInChildren<Cube_Player_Movement>(true) != null) return true;
        if (go.GetComponent<Canvas>() != null || go.GetComponent<EventSystem>() != null) return true;
        if (go.GetComponent<Light>() != null || go.GetComponent<Volume>() != null) return true;

        if (PrefabUtility.IsOutermostPrefabInstanceRoot(go))
        {
            string src = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(go);
            if (src.StartsWith("Assets/PREFABS/player/")) return true;
        }
        return false;
    }

    // "Battery (2)" -> "Battery"; strips characters not allowed in file names.
    static string CleanName(string name)
    {
        name = Regex.Replace(name, @"\s*\(\d+\)$", "");
        name = string.Join("_", name.Split(Path.GetInvalidFileNameChars())).Trim();
        return string.IsNullOrEmpty(name) ? "Item" : name;
    }
}

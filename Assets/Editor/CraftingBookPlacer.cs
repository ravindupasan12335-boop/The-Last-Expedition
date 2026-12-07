using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools > Game Items > Place Crafting Book (open scene): puts the Crafting Book (the journal that unlocks crafting)
/// beside "Friend's Items" (or where the Scene view looks, if that group isn't there). If the scene already has one,
/// it is only selected. Move it anywhere you like, then save the scene (Ctrl+S).
/// </summary>
public static class CraftingBookPlacer
{
    const string PrefabPath = "Assets/PREFABS/Game Items/Crafting Book.prefab";

    [MenuItem("Tools/Game Items/Place Crafting Book (open scene)")]
    public static void Place()
    {
        if (EditorApplication.isPlaying) { EditorUtility.DisplayDialog("Crafting Book", "Exit Play mode first.", "OK"); return; }
        CraftingBookObject existing = Object.FindAnyObjectByType<CraftingBookObject>(FindObjectsInactive.Include);
        if (existing != null) { Selection.activeGameObject = existing.gameObject; Debug.Log($"[Crafting Book] already in the scene at {existing.transform.position}"); return; }
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (prefab == null || prefab.GetComponentInChildren<CraftingBookObject>(true) == null)
        { EditorUtility.DisplayDialog("Crafting Book", "Missing " + PrefabPath + " (with a Crafting Book Object script).", "OK"); return; }

        Vector3 spot;
        GameObject friend = GameObject.Find("Friend's Items");
        Bounds b = default; bool any = false;
        if (friend != null)
            foreach (Renderer r in friend.GetComponentsInChildren<Renderer>()) { if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds); }
        if (any) spot = b.center + Vector3.right * (b.extents.x + 1f);
        else if (SceneView.lastActiveSceneView != null) spot = SceneView.lastActiveSceneView.pivot;
        else spot = Vector3.zero;

        if (Physics.Raycast(spot + Vector3.up * 5f, Vector3.down, out RaycastHit hit, 50f, ~0, QueryTriggerInteraction.Ignore)) spot = hit.point;

        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, EditorSceneManager.GetActiveScene());
        go.name = "Crafting Book";
        Undo.RegisterCreatedObjectUndo(go, "Place Crafting Book");
        go.transform.position = spot;
        Bounds gb = default; any = false;
        foreach (Renderer r in go.GetComponentsInChildren<Renderer>()) { if (!any) { gb = r.bounds; any = true; } else gb.Encapsulate(r.bounds); }
        if (any) go.transform.position += Vector3.up * (spot.y + 0.01f - gb.min.y);   // sitting on the ground
        Selection.activeGameObject = go;
        EditorSceneManager.MarkSceneDirty(go.scene);
        Debug.Log($"[Crafting Book] placed at {go.transform.position} ({(friend != null ? "beside Friend's Items" : "at the Scene view")}). Crafting stays locked until it is picked up. Save the scene.");
    }
}

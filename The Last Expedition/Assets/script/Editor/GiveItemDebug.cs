using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > The Last Expedition > Debug > Give Selected Item To Player
/// In Play mode: select an item in the Hierarchy (hammer, rock, nut...) and run this to give it to the player
/// as if you had pressed F on it - handy for testing hand poses / animations without walking to the item.
/// </summary>
public static class GiveItemDebug
{
    const string Menu = "Tools/The Last Expedition/Debug/Give Selected Item To Player";

    [MenuItem(Menu)]
    static void Give()
    {
        GameObject go = Selection.activeGameObject;
        var player = Object.FindAnyObjectByType<Cube_Player_Movement>();
        if (go == null || player == null) return;

        IInteractable item = go.GetComponentInParent<IInteractable>();
        if (item == null) { Debug.LogWarning($"Give item: {go.name} can't be picked up (no Liftable Object / item script)."); return; }
        item.Interact(player);
        Debug.Log($"Give item: gave {go.name} to the player.");
    }

    [MenuItem(Menu, true)]
    static bool CanGive() => EditorApplication.isPlaying && Selection.activeGameObject != null;
}

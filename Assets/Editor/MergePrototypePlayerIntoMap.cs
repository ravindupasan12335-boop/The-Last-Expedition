using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// One-shot tool: moves the real player (and everything else) from "prototype player" into "MAP".
///  - Player, Main Camera, HUD/Inventory canvases and EventSystem stay at the scene root (player rig).
///  - Every other object from the prototype scene goes under a new "Friend's props" object.
///  - The prototype's Directional Light / Global Volume are kept but disabled (MAP has its own day/night lighting).
///  - Temp_Player is deleted; its SimpleAxeHit + StoneCollector (tree chopping / stone pickup) are copied onto the real camera.
///  - The whole prototype layout is shifted so the player stands where Temp_Player stood, on top of the terrain.
/// The prototype scene file itself is NOT modified.
/// </summary>
public static class MergePrototypePlayerIntoMap
{
    const string MapPath = "Assets/Scenes/MAP.unity";
    const string ProtoPath = "Assets/Scenes/prototype player.unity";
    const string PropsName = "Friend's props";

    [MenuItem("Tools/Merge Prototype Player Into MAP")]
    public static void Run()
    {
        if (Application.isPlaying) { EditorUtility.DisplayDialog("Merge", "Exit Play mode first.", "OK"); return; }
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        Scene map = EditorSceneManager.OpenScene(MapPath, OpenSceneMode.Single);
        if (map.GetRootGameObjects().Any(g => g.name == PropsName))
        {
            EditorUtility.DisplayDialog("Merge", $"MAP already contains '{PropsName}'. The merge has already been done.", "OK");
            return;
        }
        Scene proto = EditorSceneManager.OpenScene(ProtoPath, OpenSceneMode.Additive);

        // --- Find Temp_Player in MAP (target spot + components to carry over) ---
        GameObject tempPlayer = map.GetRootGameObjects().FirstOrDefault(g => g.name == "Temp_Player");
        Vector3? targetPos = tempPlayer ? tempPlayer.transform.position : (Vector3?)null;
        Camera tempCam = tempPlayer ? tempPlayer.GetComponentInChildren<Camera>(true) : null;

        // --- Classify prototype root objects ---
        GameObject[] protoRoots = proto.GetRootGameObjects();
        GameObject player = protoRoots.FirstOrDefault(r => r.GetComponentInChildren<Cube_Player_Movement>(true) != null);
        if (player == null)
        {
            EditorSceneManager.CloseScene(proto, true);
            EditorUtility.DisplayDialog("Merge", "Could not find the player (Cube_Player_Movement) in the prototype scene. Nothing changed.", "OK");
            return;
        }

        var rig = new List<GameObject> { player };
        var props = new List<GameObject>();
        var disabledDuplicates = new List<GameObject>();
        GameObject mainCamRoot = null;

        foreach (GameObject r in protoRoots)
        {
            if (r == player) continue;
            Camera cam = r.GetComponentInChildren<Camera>(true);
            bool isMainCam = cam != null && cam.CompareTag("MainCamera");
            bool isUi = r.GetComponent<Canvas>() != null || r.GetComponent<EventSystem>() != null;
            if (isMainCam) { mainCamRoot = r; rig.Add(r); }
            else if (isUi) rig.Add(r);
            else
            {
                props.Add(r);
                if (r.GetComponent<Light>() is Light l && l.type == LightType.Directional) disabledDuplicates.Add(r);
                else if (r.GetComponent<Volume>() is Volume v && v.isGlobal) disabledDuplicates.Add(r);
            }
        }

        // --- Offset so the player lands where Temp_Player was, with the ground on the terrain ---
        Vector3 offset = Vector3.zero;
        if (targetPos.HasValue)
        {
            Vector3 p = player.transform.position;
            offset = new Vector3(targetPos.Value.x - p.x, 0f, targetPos.Value.z - p.z);
            Terrain terrain = map.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Terrain>(true)).FirstOrDefault();
            if (terrain != null)
            {
                Vector3 spot = p + offset;
                float groundY = terrain.SampleHeight(spot) + terrain.transform.position.y;
                // Ground reference of the prototype layout = the floor plane ("Plane" with a MeshCollider) if present, else player feet.
                GameObject floor = props.FirstOrDefault(g => g.name == "Plane" && g.GetComponent<MeshCollider>() != null);
                float protoGroundY = floor ? floor.transform.position.y : p.y;
                offset.y = groundY - protoGroundY + 0.05f;
            }
            else offset.y = targetPos.Value.y - p.y;
        }

        foreach (GameObject r in rig.Concat(props))
        {
            Canvas c = r.GetComponent<Canvas>();
            if (c != null && c.renderMode != RenderMode.WorldSpace) continue; // screen-space UI: position irrelevant
            r.transform.position += offset;
        }

        // --- Move into MAP ---
        foreach (GameObject r in rig.Concat(props)) SceneManager.MoveGameObjectToScene(r, map);

        GameObject propsRoot = new GameObject(PropsName);
        SceneManager.MoveGameObjectToScene(propsRoot, map);
        foreach (GameObject r in props) r.transform.SetParent(propsRoot.transform, true);
        foreach (GameObject d in disabledDuplicates) d.SetActive(false);

        // Rig order at the top of the hierarchy: player first
        for (int i = rig.Count - 1; i >= 0; i--) rig[i].transform.SetAsFirstSibling();
        propsRoot.transform.SetSiblingIndex(rig.Count);

        // --- Carry MAP mechanics (tree chop / stone pickup) from Temp_Player's camera to the real camera ---
        Camera realCam = mainCamRoot ? mainCamRoot.GetComponentsInChildren<Camera>(true).FirstOrDefault(c => c.CompareTag("MainCamera")) : null;
        var carried = new List<string>();
        if (tempCam != null && realCam != null)
        {
            foreach (MonoBehaviour mb in tempCam.GetComponents<MonoBehaviour>())
            {
                if (mb == null) continue;
                if (!(mb is SimpleAxeHit) && !(mb is StoneCollector)) continue;
                if (realCam.GetComponent(mb.GetType()) != null) continue;
                UnityEditorInternal.ComponentUtility.CopyComponent(mb);
                UnityEditorInternal.ComponentUtility.PasteComponentAsNew(realCam.gameObject);
                var copy = realCam.GetComponent(mb.GetType());
                var so = new SerializedObject(copy);
                var camProp = so.FindProperty("playerCamera");
                if (camProp != null) { camProp.objectReferenceValue = realCam; so.ApplyModifiedPropertiesWithoutUndo(); }
                carried.Add(mb.GetType().Name);
            }
        }

        bool removedTemp = tempPlayer != null;
        // --- Remove Temp_Player ---
        if (tempPlayer != null) Object.DestroyImmediate(tempPlayer);

        // Close prototype WITHOUT saving (its file stays exactly as it was), then save MAP.
        EditorSceneManager.CloseScene(proto, true);
        EditorSceneManager.MarkSceneDirty(map);
        EditorSceneManager.SaveScene(map);
        Selection.activeGameObject = player;
        EditorGUIUtility.PingObject(player);

        string msg =
            $"Done. Player '{player.name}' placed at {player.transform.position}.\n\n" +
            $"Player rig at scene root: {string.Join(", ", rig.Select(g => g.name))}\n" +
            $"Under '{PropsName}': {props.Count} objects\n" +
            $"Disabled duplicates (MAP has its own): {(disabledDuplicates.Count == 0 ? "none" : string.Join(", ", disabledDuplicates.Select(g => g.name)))}\n" +
            $"Temp_Player removed: {(removedTemp ? "yes" : "not found")}\n" +
            $"Copied onto Main Camera: {(carried.Count == 0 ? "nothing" : string.Join(", ", carried))}\n\n" +
            "MAP has been saved. The prototype player scene was not changed.";
        Debug.Log("[MergePrototypePlayerIntoMap] " + msg);
        EditorUtility.DisplayDialog("Merge Prototype Player Into MAP", msg, "OK");
    }
}

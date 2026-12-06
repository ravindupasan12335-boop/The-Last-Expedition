using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Puts the Ruins_Floor_Round model on the temple's "Door 1" (TempleRingDoor.customModel).
/// The door keeps working: it still slides up/down, the collider stays the opening's shape.
/// Report: Temp/TempleDoorModelSetup.txt
/// </summary>
public static class TempleDoorModelSetup
{
    const string ModelPath = "Assets/3d-mesh/temple/fbx/Ruins_Floor_Round.fbx";
    const string DoorName = "Door 1";

    [MenuItem("Tools/Temple/Door 1: Use Ruins_Floor_Round Model")]
    static void UseRoundModel() => Apply(AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath));

    [MenuItem("Tools/Temple/Door 1: Back To Built Stone Door")]
    static void UseBuiltDoor() => Apply(null);

    static void Apply(GameObject model)
    {
        var log = new System.Text.StringBuilder();
        if (model == null && AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath) == null)
            log.AppendLine("WARNING: model not found at " + ModelPath);

        // make sure the mesh can be read in builds too
        var importer = AssetImporter.GetAtPath(ModelPath) as ModelImporter;
        if (importer != null && !importer.isReadable)
        {
            importer.isReadable = true;
            importer.SaveAndReimport();
            log.AppendLine("Turned on Read/Write for " + ModelPath);
        }

        TempleRingDoor door = null;
        foreach (var d in Object.FindObjectsByType<TempleRingDoor>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (d.name == DoorName) { door = d; break; }
        if (door == null && Selection.activeGameObject != null)
            door = Selection.activeGameObject.GetComponent<TempleRingDoor>();

        if (door == null)
        {
            log.AppendLine("No TempleRingDoor called '" + DoorName + "' in the open scene(s). Open MAP_Udula (or select the door) and run again.");
        }
        else
        {
            Undo.RecordObject(door, "Door model");
            door.customModel = model;
            EditorUtility.SetDirty(door);
            door.Rebuild();
            EditorSceneManager.MarkSceneDirty(door.gameObject.scene);
            Selection.activeGameObject = door.gameObject;
            EditorGUIUtility.PingObject(door.gameObject);
            log.AppendLine($"{door.name} ({door.gameObject.scene.name}): custom model = {(model != null ? model.name : "none (built stone door)")}");
            log.AppendLine("Save the scene (Ctrl+S) to keep it.");
        }

        File.WriteAllText("Temp/TempleDoorModelSetup.txt", log.ToString());
        Debug.Log("[TempleDoorModelSetup]\n" + log);
    }
}

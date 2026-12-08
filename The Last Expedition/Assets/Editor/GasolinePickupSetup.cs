using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Turns facility props in the open scene into inventory pickups: SM_Canister jerry cans -> "Gasoline",
/// SM_RadioBattery -> "Radio Battery". Example: the canisters become "Gasoline" pickups, set up the same way as the
/// power cables: Rigidbody + BoxCollider + LiftableObject + InventoryItemObject (F adds it to the inventory and
/// the "+1 Gasoline" pop-up shows). Also removes the stray InventoryItemCounter one canister had by mistake.
///
/// Selected canisters only, if any are selected; otherwise every SM_Canister in the scene.
/// Then saves a copy as Assets/PREFABS/Game Items/Gasoline.prefab and runs the item icon import, which gives
/// "Gasoline" (jerry can picture) and "Power Cable" (coiled wire picture) their inventory icons.
/// The scene is only marked changed: save it yourself (Ctrl+S).
/// </summary>
public static class GasolinePickupSetup
{
    [MenuItem("Tools/Game Items/Make Canisters Gasoline Pickups")]
    public static void Run() => MakePickups("Assets/Building/FacilityProps/Models/SM_Canister.fbx", "Gasoline", 2f);

    /// <summary>Same for the facility radio batteries (SM_RadioBattery): "Radio Battery" pickups + prefab.</summary>
    [MenuItem("Tools/Game Items/Make Radio Batteries Pickups")]
    public static void RunRadioBattery() => MakePickups("Assets/Building/FacilityProps/Models/SM_RadioBattery.fbx", "Radio Battery", 1.5f);

    static string CanisterFbx, ItemName, PrefabPath;
    static float Mass;

    static void MakePickups(string fbx, string itemName, float mass)
    {
        CanisterFbx = fbx; ItemName = itemName; Mass = mass;
        PrefabPath = $"Assets/PREFABS/Game Items/{itemName}.prefab";
        if (EditorApplication.isPlaying) { EditorUtility.DisplayDialog(ItemName, "Exit Play mode first.", "OK"); return; }

        var targets = new List<GameObject>();
        foreach (GameObject go in Selection.gameObjects)
            if (IsCanister(go)) targets.Add(go);
        bool fromSelection = targets.Count > 0;
        if (!fromSelection)
            foreach (Transform t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (IsCanister(t.gameObject)) targets.Add(t.gameObject);

        if (targets.Count == 0)
        {
            EditorUtility.DisplayDialog(ItemName, $"No {System.IO.Path.GetFileNameWithoutExtension(CanisterFbx)} found in the open scene.", "OK");
            return;
        }

        foreach (GameObject go in targets) Setup(go);
        EditorSceneManager.MarkSceneDirty(targets[0].scene);

        // prefab: an unlinked copy of the first one, at 0,0,0
        if (!AssetDatabase.IsValidFolder("Assets/PREFABS/Game Items")) AssetDatabase.CreateFolder("Assets/PREFABS", "Game Items");
        GameObject copy = Object.Instantiate(targets[0]);
        copy.name = ItemName;
        copy.transform.position = Vector3.zero;
        PrefabUtility.SaveAsPrefabAsset(copy, PrefabPath);
        Object.DestroyImmediate(copy);

        // icons for Gasoline + Power Cable (and refresh the others)
        ItemIconsSetup.Run();
        Describe("Gasoline", "A rusty jerry can, still sloshing with gasoline.");
        Describe("Power Cable", "A heavy coil of insulated power cable from the station.");
        AssetDatabase.SaveAssets();

        Describe("Radio Battery", "A heavy 12V military battery pack. Could power a radio.");
        AssetDatabase.SaveAssets();
        Debug.Log($"[{ItemName}] Set up {targets.Count} object(s) ({(fromSelection ? "selected" : "all in scene")}), saved {PrefabPath}. Save the scene.");
        EditorUtility.DisplayDialog(ItemName,
            $"{targets.Count} object(s) are now {ItemName} pickups.\nPrefab: {PrefabPath}\n\nSave the scene (Ctrl+S).", "OK");
    }

    /// <summary>Makes one object an inventory pickup (used by the radio quest setup for the desk radio battery).</summary>
    internal static void MakeItem(GameObject go, string itemName, float mass)
    {
        ItemName = itemName; Mass = mass;
        Setup(go);
    }

    static bool IsCanister(GameObject go)
    {
        if (!PrefabUtility.IsOutermostPrefabInstanceRoot(go)) return false;
        return PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(go) == CanisterFbx;
    }

    static void Setup(GameObject go)
    {
        foreach (InventoryItemCounter c in go.GetComponentsInChildren<InventoryItemCounter>(true))
            Undo.DestroyObjectImmediate(c);   // the stray inventory counter

        Rigidbody rb = go.GetComponent<Rigidbody>();
        if (rb == null) rb = Undo.AddComponent<Rigidbody>(go);
        Undo.RecordObject(rb, ItemName);
        rb.mass = Mass;

        if (go.GetComponentInChildren<Collider>(true) == null)
        {
            BoxCollider box = Undo.AddComponent<BoxCollider>(go);
            FitBox(box);
        }

        LiftableObject lift = go.GetComponent<LiftableObject>();
        if (lift == null) lift = Undo.AddComponent<LiftableObject>(go);
        Undo.RecordObject(lift, ItemName);
        lift.objectName = ItemName;
        lift.weight = Mass;

        InventoryItemObject item = go.GetComponent<InventoryItemObject>();
        if (item == null) item = Undo.AddComponent<InventoryItemObject>(go);
        Undo.RecordObject(item, ItemName);
        item.displayName = ItemName;
        item.itemName = ItemName;
        item.amount = 1;
        item.breakable = false;

        PrefabUtility.RecordPrefabInstancePropertyModifications(rb);
        PrefabUtility.RecordPrefabInstancePropertyModifications(lift);
        PrefabUtility.RecordPrefabInstancePropertyModifications(item);
    }

    /// <summary>Box around all the canister's meshes, in the root's local space.</summary>
    static void FitBox(BoxCollider box)
    {
        Transform root = box.transform;
        bool any = false; Bounds b = default;
        foreach (MeshFilter mf in root.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.sharedMesh == null) continue;
            Matrix4x4 m = root.worldToLocalMatrix * mf.transform.localToWorldMatrix;
            Bounds mb = mf.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 p = m.MultiplyPoint3x4(mb.center + Vector3.Scale(mb.extents,
                    new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
                if (!any) { b = new Bounds(p, Vector3.zero); any = true; } else b.Encapsulate(p);
            }
        }
        if (!any) return;
        box.center = b.center;
        box.size = b.size;
    }

    static void Describe(string itemName, string text)
    {
        var data = AssetDatabase.LoadAssetAtPath<InventoryItemData>($"Assets/Resources/Items/{itemName}.asset");
        if (data == null || !string.IsNullOrWhiteSpace(data.description)) return;
        data.description = text;
        EditorUtility.SetDirty(data);
    }
}

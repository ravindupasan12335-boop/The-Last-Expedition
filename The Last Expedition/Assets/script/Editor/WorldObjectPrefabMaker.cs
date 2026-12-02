using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Select a model (in the Project window or the scene) and use
///   Tools > The Last Expedition > World Objects > Make Rock Prefab From Selection
///   Tools > The Last Expedition > World Objects > Make Tree Prefab From Selection
/// It builds a ready-to-paint prefab in Assets/Prefabs/WorldObjects:
///   Rock = model + convex colliders + Rigidbody + LiftableObject + RockObject (grab with F, throw with G)
///   Tree = model + trunk collider + TreeObject (chop with the axe)
/// Then drag the prefab into the Object Painter.
/// </summary>
public static class WorldObjectPrefabMaker
{
    const string Folder = "Assets/Prefabs/WorldObjects";

    [MenuItem("Tools/The Last Expedition/World Objects/Make Rock Prefab From Selection")]
    static void MakeRock() => Make<RockObject>("Rock");

    [MenuItem("Tools/The Last Expedition/World Objects/Make Tree Prefab From Selection")]
    static void MakeTree() => Make<TreeObject>("Tree");

    [MenuItem("Tools/The Last Expedition/World Objects/Make Torch Prefab From Selection")]
    static void MakeTorch() => Make<TorchObject>("Torch");

    [MenuItem("Tools/The Last Expedition/World Objects/Make Fire Axe Prefab From Selection")]
    static void MakeFireaxe() => Make<FireaxeObject>("FireAxe");

    const string FireAxeModel = "Assets/3d-mesh/Weapons/fire axe/sm_fire_axe.fbx";

    /// <summary>One click: builds the fire axe prefab from sm_fire_axe.fbx (no selection needed).</summary>
    [MenuItem("Tools/The Last Expedition/World Objects/Create Fire Axe Prefab (sm_fire_axe)")]
    static void CreateFireAxe()
    {
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(FireAxeModel);
        if (model == null) { Debug.LogError("WorldObjectPrefabMaker: " + FireAxeModel + " not found."); return; }
        Selection.activeObject = model;
        Make<FireaxeObject>("FireAxe");
    }

    [MenuItem("Tools/The Last Expedition/World Objects/Make Machete Prefab From Selection")]
    static void MakeMachete() => Make<MacheteObject>("Machete");

    [MenuItem("Tools/The Last Expedition/World Objects/Make Tool Prefab From Selection (hand tool)")]
    static void MakeTool() => Make<ToolObject>("Tool");

    [MenuItem("Tools/The Last Expedition/World Objects/Make Inventory Item Prefab From Selection (nuts, bolts, tape)")]
    static void MakeInventoryItem() => Make<InventoryItemObject>("Item");

    [MenuItem("Tools/The Last Expedition/World Objects/Make Tool Prefab From Selection (hand tool)", true)]
    [MenuItem("Tools/The Last Expedition/World Objects/Make Inventory Item Prefab From Selection (nuts, bolts, tape)", true)]
    [MenuItem("Tools/The Last Expedition/World Objects/Make Machete Prefab From Selection", true)]
    [MenuItem("Tools/The Last Expedition/World Objects/Make Fire Axe Prefab From Selection", true)]
    [MenuItem("Tools/The Last Expedition/World Objects/Make Torch Prefab From Selection", true)]
    [MenuItem("Tools/The Last Expedition/World Objects/Make Rock Prefab From Selection", true)]
    [MenuItem("Tools/The Last Expedition/World Objects/Make Tree Prefab From Selection", true)]
    static bool HasSelection() => Selection.activeGameObject != null;

    /// <summary>Builds a prefab of the selected model with a T object script. Returns the prefab.</summary>
    internal static GameObject Make<T>(string kind) where T : WorldObject
    {
        GameObject source = Selection.activeGameObject;
        bool isAsset = AssetDatabase.Contains(source);
        GameObject modelAsset = isAsset ? source : PrefabUtility.GetCorrespondingObjectFromOriginalSource(source);

        var root = new GameObject(source.name);
        GameObject model = modelAsset != null && AssetDatabase.Contains(modelAsset)
            ? (GameObject)PrefabUtility.InstantiatePrefab(modelAsset)
            : Object.Instantiate(source);
        model.name = "Model";
        model.transform.SetParent(root.transform, false);
        model.transform.localPosition = Vector3.zero;
        if (!isAsset) model.transform.localScale = source.transform.lossyScale; // keep the size it had in the scene

        // Old colliders/physics on the model would fight the new setup.
        foreach (var c in model.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
        foreach (var r in model.GetComponentsInChildren<Rigidbody>()) Object.DestroyImmediate(r);
        foreach (var w in model.GetComponentsInChildren<WorldObject>()) Object.DestroyImmediate(w);
        // Any other scripts (e.g. a FirstPersonViewModel left on an old test prefab) would move/hide the model in Play mode.
        foreach (var m in model.GetComponentsInChildren<MonoBehaviour>(true)) Object.DestroyImmediate(m);

        // Sit the model on the root's origin (bottom centre), so painting puts it on the ground.
        Bounds b = WorldBounds(model);
        model.transform.position -= new Vector3(b.center.x, b.min.y, b.center.z);

        if (typeof(T) != typeof(TreeObject)) // grabbable things: convex colliders for the Rigidbody
        {
            foreach (MeshFilter mf in model.GetComponentsInChildren<MeshFilter>())
            {
                var mc = mf.gameObject.AddComponent<MeshCollider>();
                mc.sharedMesh = mf.sharedMesh;
                mc.convex = true; // required for a Rigidbody
            }
        }
        else
        {
            b = WorldBounds(model);
            var cap = root.AddComponent<CapsuleCollider>();
            cap.radius = Mathf.Max(0.1f, Mathf.Min(b.size.x, b.size.z) * 0.12f); // trunk, not the leaves
            cap.height = b.size.y;
            cap.center = new Vector3(0f, b.size.y * 0.5f, 0f);
        }

        var obj = root.AddComponent<T>(); // RockObject also adds Rigidbody + LiftableObject
        // Thin objects (blades...) can fall straight through thin ground with discrete collision.
        if (root.TryGetComponent(out Rigidbody body))
        {
            Bounds tb = WorldBounds(model);
            float thinnest = Mathf.Min(tb.size.x, Mathf.Min(tb.size.y, tb.size.z));
            if (thinnest < 0.06f) body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        }
        // Make sure the type's defaults (its Reset(): hand pose, weight...) are applied.
        typeof(T).GetMethod("Reset", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)?.Invoke(obj, null);
        obj.displayName = source.name;
        if (root.TryGetComponent(out LiftableObject liftable)) liftable.objectName = source.name;

        Directory.CreateDirectory(Folder);
        string path = AssetDatabase.GenerateUniqueAssetPath($"{Folder}/{source.name}_{kind}.prefab");
        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);

        EditorGUIUtility.PingObject(prefab);
        Selection.activeObject = prefab;
        Debug.Log($"WorldObjectPrefabMaker: made {path}. Tune it in the Inspector, then paint it with Tools > The Last Expedition > Object Painter.");
        return prefab;
    }

    static Bounds WorldBounds(GameObject go)
    {
        Renderer[] rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
        Bounds b = rs[0].bounds;
        for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
        return b;
    }
}

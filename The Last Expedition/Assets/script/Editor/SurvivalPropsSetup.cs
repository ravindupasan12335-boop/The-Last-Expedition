using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools > The Last Expedition > Setup Survival Props In Scene
/// For the props from Assets/3d-mesh/survival+porps that are placed in the open scene:
///   1. Finds the meshes that belong together (parts of one prop placed so they touch, e.g. the flare gun's
///      body + barrel + striker + trigger) and puts each set under one new parent object.
///      "all food" is split: every food in it becomes its own item.
///   2. Gives every prop convex Mesh Colliders + a Rigidbody and:
///        flare gun                  -> FlareGunObject (liftable: F into your hand, left click fires, G drops / throws)
///        everything else            -> InventoryItemObject (F adds it to the inventory count)
/// Props that already have a script are not regrouped, only given colliders if they have none, so it is safe to run again.
/// A Liftable Object left on a food / prop (it would put it in your hand instead of the inventory) is removed.
/// Runs by itself every time you press Play (turn off: Tools > The Last Expedition > Auto Setup Survival Props On Play),
/// so newly placed props just work. Save the scene afterwards to keep the changes.
/// </summary>
[InitializeOnLoad]
public static class SurvivalPropsSetup
{
    const string AutoKey = "TLE.AutoSetupSurvivalProps";
    const string AutoMenu = "Tools/The Last Expedition/Auto Setup Survival Props On Play";

    static SurvivalPropsSetup()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.ExitingEditMode && EditorPrefs.GetBool(AutoKey, true)) Run(quiet: true);
        };
    }

    [MenuItem(AutoMenu)]
    static void ToggleAuto() => EditorPrefs.SetBool(AutoKey, !EditorPrefs.GetBool(AutoKey, true));

    [MenuItem(AutoMenu, true)]
    static bool ToggleAutoValidate()
    {
        Menu.SetChecked(AutoMenu, EditorPrefs.GetBool(AutoKey, true));
        return true;
    }

    const string PropsFolder = "Assets/3d-mesh/survival+porps/";

    // Mesh name (lower case, without ".001") -> item name.
    static readonly Dictionary<string, string> Names = new Dictionary<string, string>
    {
        { "fresh fish", "Fresh Fish" }, { "fried_fish", "Fried Fish" }, { "fried_ham", "Fried Ham" },
        { "fried_meat", "Cooked Meat" }, { "ham", "Ham" }, { "meat", "Raw Meat" },
        { "can", "Canned Food" }, { "canteen", "Canteen" }, { "milk", "Milk" },
        { "splint", "Splint" }, { "binoculars", "Binoculars" }, { "flashlight", "Flashlight" },
        { "pickaxe", "Pickaxe" }, { "pipe wrench", "Pipe Wrench" }, { "screwdriver", "Screwdriver" },
        { "shovel", "Shovel" }, { "walkietalkie", "Walkie Talkie" }, { "modernaxe", "Modern Axe" },
        { "flareammo", "Flare Ammo" },
    };

    // Name for loose meshes called Cylinder / Plane, by their folder.
    static readonly Dictionary<string, string> FolderNames = new Dictionary<string, string>
    {
        { "medical", "Medical Supplies" }, { "foods", "Food" }, { "flaregun", "Flare Gun" },
    };

    class Part
    {
        public MeshFilter mesh;
        public string folder;     // top folder under survival+porps (medical, foods, flaregun...)
        public string meshName;   // clean lower-case name
        public string sourceFbx;  // fbx file name without extension (lower case)
        public GameObject instanceRoot;
        public Bounds bounds;
        public Transform sceneParent; // where its new parent object goes
        public bool fromMergedItem;   // was inside an item that held several separate props (being split)
    }

    static Part MakePart(MeshFilter mf, string path)
    {
        var r = mf.GetComponent<Renderer>();
        string rel = path.Substring(PropsFolder.Length);
        return new Part
        {
            mesh = mf,
            folder = rel.Split('/')[0].ToLowerInvariant(),
            meshName = CleanName(SourceName(mf.gameObject)),
            sourceFbx = System.IO.Path.GetFileNameWithoutExtension(path).ToLowerInvariant(),
            instanceRoot = PrefabUtility.GetOutermostPrefabInstanceRoot(mf.gameObject),
            bounds = r != null ? r.bounds : new Bounds(mf.transform.position, Vector3.zero),
        };
    }

    /// <summary>
    /// Sets of meshes that belong together: only meshes that actually touch (parts of one prop).
    /// Meshes that merely come from the same model file (a pile of separate items) stay separate.
    /// </summary>
    static List<List<Part>> Cluster(List<Part> list)
    {
        int[] parent = Enumerable.Range(0, list.Count).ToArray();
        int Find(int i) { while (parent[i] != i) i = parent[i] = parent[parent[i]]; return i; }
        for (int i = 0; i < list.Count; i++)
        for (int j = i + 1; j < list.Count; j++)
        {
            Part a = list[i], b = list[j];
            if (a.folder != b.folder) continue;
            if (KeepsApart(a) || KeepsApart(b)) continue;
            if (Touch(a.bounds, b.bounds)) parent[Find(i)] = Find(j);
        }
        return list.Select((p, i) => (p, root: Find(i))).GroupBy(x => x.root).Select(g => g.Select(x => x.p).ToList()).ToList();
    }

    [MenuItem("Tools/The Last Expedition/Setup Survival Props In Scene")]
    public static void Setup() => Run(quiet: false);

    static void Run(bool quiet)
    {
        // 1. Every survival prop mesh in the open scene(s) that isn't set up yet.
        var parts = new List<Part>();
        var alreadySetUp = new HashSet<WorldObject>();
        foreach (MeshFilter mf in Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include))
        {
            if (mf.sharedMesh == null || EditorUtility.IsPersistent(mf)) continue;
            string path = AssetDatabase.GetAssetPath(mf.sharedMesh);
            if (!path.StartsWith(PropsFolder)) continue;
            WorldObject done = mf.GetComponentInParent<WorldObject>(true);
            if (done != null) { alreadySetUp.Add(done); continue; } // already has a script: only fix its colliders
            parts.Add(MakePart(mf, path));
        }

        // Items made earlier that hold several separate (not touching) props, e.g. a whole pile from one model file:
        // picking one up took the whole pile. Split them into one item per prop.
        var mergedItems = new List<GameObject>();
        foreach (WorldObject wo in alreadySetUp.ToList())
        {
            if (!(wo is InventoryItemObject)) continue;
            var inside = new List<Part>();
            foreach (MeshFilter mf in wo.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                string path = AssetDatabase.GetAssetPath(mf.sharedMesh);
                if (path.StartsWith(PropsFolder)) inside.Add(MakePart(mf, path));
            }
            if (Cluster(inside).Count < 2) continue;
            foreach (Part p in inside) { p.fromMergedItem = true; p.instanceRoot = null; parts.Add(p); }
            mergedItems.Add(wo.gameObject);
            alreadySetUp.Remove(wo);
            Debug.Log($"SurvivalPropsSetup: '{wo.name}' held {inside.Count} separate props - splitting it into separate items.", wo);
        }

        foreach (WorldObject wo in alreadySetUp)
        {
            if (!(wo is InventoryItemObject) && !(wo is FlareGunObject)) continue;
            bool changed = false;
            // An inventory item must not also be liftable (F would put it in the hand instead of the inventory).
            if (wo is InventoryItemObject)
                foreach (LiftableObject l in wo.GetComponentsInChildren<LiftableObject>(true))
                {
                    Undo.DestroyObjectImmediate(l);
                    Debug.Log($"SurvivalPropsSetup: removed Liftable Object from {wo.name} (it is an inventory item).", wo);
                    changed = true;
                }
            int before = wo.GetComponentsInChildren<Collider>(true).Length;
            Undo.RegisterFullObjectHierarchyUndo(wo.gameObject, "Fix Survival Prop Colliders");
            WorldObject.EnsureGrabbableColliders(wo.gameObject);
            int after = wo.GetComponentsInChildren<Collider>(true).Length;
            if (after != before) { Debug.Log($"SurvivalPropsSetup: added {after - before} collider(s) to {wo.name}.", wo); changed = true; }
            if (changed) EditorSceneManager.MarkSceneDirty(wo.gameObject.scene);
        }
        if (parts.Count == 0)
        {
            if (!quiet) Debug.Log($"SurvivalPropsSetup: no new survival props to set up ({alreadySetUp.Count} already had a script and had their colliders checked). Save the scene to keep it.");
            return;
        }

        // Where each prop's new parent goes: above any wrapper object that only holds survival props
        // (e.g. the "all food" object), worked out before anything moves.
        var partTransforms = new HashSet<Transform>(parts.Select(p => p.mesh.transform));
        foreach (Part p in parts)
        {
            if (p.fromMergedItem)
            {
                // Goes next to the old merged item, which is removed afterwards.
                WorldObject old = p.mesh.GetComponentInParent<WorldObject>(true);
                p.sceneParent = old != null ? old.transform.parent : null;
            }
            else p.sceneParent = OutsideParent(p.mesh.transform, partTransforms);
        }

        // 2. Group the meshes that belong together (only ones that touch).
        var groups = Cluster(parts);

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Setup Survival Props");
        int undoGroup = Undo.GetCurrentGroup();

        // Prefab instances have to be unpacked before their meshes can be moved under new parents.
        foreach (GameObject inst in parts.Select(p => p.instanceRoot).Where(r => r != null).Distinct())
            if (PrefabUtility.IsOutermostPrefabInstanceRoot(inst))
                PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.UserAction);

        // Old physics / pick-up scripts on the props and their wrappers would fight the new setup
        // (a Liftable Object on a food puts it in your hand instead of the inventory).
        foreach (Part p in parts)
        {
            if (p.fromMergedItem) { StripPhysics(p.mesh.transform); continue; } // the old item itself is deleted below
            for (Transform t = p.mesh.transform; t != null && t != p.sceneParent; t = t.parent)
                StripPhysics(t);
        }

        var oldParents = new HashSet<Transform>();
        int items = 0, guns = 0;
        var report = new List<string>();
        foreach (List<Part> group in groups)
        {
            bool isGun = group.Any(p => p.folder == "flaregun" && p.meshName != "flareammo");
            string name = isGun ? "Flare Gun" : GroupName(group);

            // New parent at the bottom centre of the group, under the same scene parent as the first part.
            Bounds b = group[0].bounds;
            foreach (Part p in group) b.Encapsulate(p.bounds);
            var root = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(root, "Setup Survival Props");
            Transform sceneParent = group[0].sceneParent;
            if (sceneParent != null) Undo.SetTransformParent(root.transform, sceneParent, "Setup Survival Props");
            root.transform.position = new Vector3(b.center.x, b.min.y, b.center.z);
            root.transform.rotation = Quaternion.identity;

            foreach (Part p in group)
            {
                Transform t = p.mesh.transform;
                if (t.parent != null) oldParents.Add(t.parent);
                Undo.SetTransformParent(t, root.transform, "Setup Survival Props");

                var mc = Undo.AddComponent<MeshCollider>(t.gameObject);
                mc.sharedMesh = p.mesh.sharedMesh;
                mc.convex = true; // required for a Rigidbody
            }

            WorldObject obj;
            if (isGun) { obj = Undo.AddComponent<FlareGunObject>(root); guns++; }
            else
            {
                var item = Undo.AddComponent<InventoryItemObject>(root);
                obj = item;
                items++;
            }
            // Apply the type's defaults (Reset), then the names.
            obj.GetType().GetMethod("Reset", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)?.Invoke(obj, null);
            obj.displayName = name;
            if (obj is InventoryItemObject inv) inv.itemName = name;
            if (root.TryGetComponent(out LiftableObject lo)) lo.objectName = name;

            if (root.TryGetComponent(out Rigidbody body))
            {
                float thinnest = Mathf.Min(b.size.x, Mathf.Min(b.size.y, b.size.z));
                if (thinnest < 0.06f) body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            }
            report.Add($"{name} ({(isGun ? "FlareGunObject" : "InventoryItemObject")}): {string.Join(", ", group.Select(p => p.mesh.name))}");
        }

        // The old merged items are empty now.
        foreach (GameObject old in mergedItems)
            if (old != null) Undo.DestroyObjectImmediate(old);

        // Remove parents that are now empty (e.g. the "all food" object after its foods were split out).
        foreach (Transform t in oldParents)
        {
            if (t == null) continue;
            Transform cur = t;
            while (cur != null && cur.childCount == 0 && cur.GetComponents<Component>().Length == 1) // only a Transform
            {
                Transform up = cur.parent;
                Undo.DestroyObjectImmediate(cur.gameObject);
                cur = up;
            }
        }

        Undo.CollapseUndoOperations(undoGroup);
        EditorSceneManager.MarkAllScenesDirty();
        Debug.Log($"SurvivalPropsSetup: {items} inventory items, {guns} flare gun(s). Save the scene to keep them.\n" + string.Join("\n", report));
    }

    static void StripPhysics(Transform t)
    {
        foreach (LiftableObject l in t.GetComponents<LiftableObject>()) Undo.DestroyObjectImmediate(l);
        foreach (Rigidbody r in t.GetComponents<Rigidbody>()) Undo.DestroyObjectImmediate(r);
        foreach (Collider c in t.GetComponents<Collider>()) Undo.DestroyObjectImmediate(c);
    }

    /// <summary>Things that are always their own item, even when touching something else.</summary>
    static bool KeepsApart(Part p) => p.meshName == "flareammo" || p.sourceFbx == "all food";

    static bool Touch(Bounds a, Bounds b)
    {
        a.Expand(0.01f); // 1 cm gap still counts as touching
        return a.Intersects(b);
    }

    /// <summary>t's parent, skipping wrappers (no mesh of their own) whose children are all survival props.</summary>
    static Transform OutsideParent(Transform t, HashSet<Transform> parts)
    {
        Transform p = t.parent;
        while (p != null && p.GetComponent<MeshFilter>() == null && OnlyHoldsParts(p, parts)) p = p.parent;
        return p;
    }

    static bool OnlyHoldsParts(Transform p, HashSet<Transform> parts)
    {
        foreach (Transform c in p)
            if (!parts.Contains(c) && !(c.GetComponent<MeshFilter>() == null && OnlyHoldsParts(c, parts))) return false;
        return true;
    }

    /// <summary>The object's name in the FBX (so renamed scene copies still get the right item name).</summary>
    static string SourceName(GameObject go)
    {
        GameObject src = PrefabUtility.GetCorrespondingObjectFromOriginalSource(go);
        return src != null ? src.name : go.name;
    }

    static string GroupName(List<Part> group)
    {
        // Prefer a known name; else the folder's name; else the biggest mesh's name.
        foreach (Part p in group.OrderByDescending(p => p.bounds.size.sqrMagnitude))
            if (Names.TryGetValue(p.meshName, out string n)) return n;
        if (FolderNames.TryGetValue(group[0].folder, out string f)) return f;
        Part big = group.OrderByDescending(p => p.bounds.size.sqrMagnitude).First();
        return ObjectNames.NicifyVariableName(big.mesh.name);
    }

    /// <summary>"can.001" -> "can", "Cylinder.004" -> "cylinder".</summary>
    static string CleanName(string n)
    {
        n = n.Trim().ToLowerInvariant();
        int dot = n.LastIndexOf('.');
        if (dot > 0 && n.Substring(dot + 1).All(char.IsDigit)) n = n.Substring(0, dot);
        return n;
    }
}

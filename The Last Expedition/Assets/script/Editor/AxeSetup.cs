using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Tools > The Last Expedition > Setup First-Person Axe
///  1. Import settings for Axe.fbx and its textures, URP Lit material.
///  2. Axe.prefab: the world pickup (Rigidbody + collider + HandHeldItem) used when the axe is dropped.
///  3. Main Camera > ViewModel > AxeHolder > Axe_Model, on a "ViewModel" layer, with FirstPersonViewModel.
///  4. Main Camera > ViewModelCamera: URP overlay camera that only draws the ViewModel layer, so the axe
///     never clips into walls or the body. The main camera stops drawing that layer.
/// Safe to run again (it updates what exists). Also removes the older right-hand-bone setup.
/// </summary>
public static class AxeSetup
{
    const string Dir = "Assets/3d-mesh/Weapons/Axe";
    const string ModelPath = Dir + "/Axe.fbx";
    const string TexDir = Dir + "/Textures";
    const string MaterialPath = Dir + "/Axe.mat";
    const string PrefabPath = Dir + "/Axe.prefab";
    const string ViewModelLayer = "ViewModel";

    // Rest pose of the axe in view (local to the camera). Tweak Rest Position/Euler on ViewModel afterwards.
    static readonly Vector3 HolderPosition = new Vector3(0.2f, -0.17f, 0.55f);
    static readonly Vector3 HolderEuler = new Vector3(30f, -10f, -35f);

    [MenuItem("Tools/The Last Expedition/Setup First-Person Axe")]
    public static void Setup()
    {
        ConfigureImports();
        Material mat = BuildMaterial();
        GameObject prefab = BuildPrefab(mat);
        SetupViewModel(mat, prefab);
        SetupArmIK();
        AxeAnimatorLayerSetup.Setup();
        AssetDatabase.SaveAssets();
        Debug.Log("AxeSetup: done. Press Play: the axe is in view, held by the right arm. Pick it up from the ground with F, left click swings, G puts it down.");
    }

    static void ConfigureImports()
    {
        var mi = AssetImporter.GetAtPath(ModelPath) as ModelImporter;
        if (mi == null) throw new FileNotFoundException("Axe model not found", ModelPath);
        mi.globalScale = 1f;
        mi.useFileScale = true;
        mi.bakeAxisConversion = true; // no hidden -90 deg root rotation: handle = +Y, blade = +Z
        mi.animationType = ModelImporterAnimationType.None;
        mi.importAnimation = false;
        mi.SaveAndReimport();

        void Tex(string name, bool normal, bool linear)
        {
            var ti = AssetImporter.GetAtPath($"{TexDir}/{name}.png") as TextureImporter;
            if (ti == null) return;
            ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            ti.sRGBTexture = !linear && !normal;
            ti.maxTextureSize = 2048;
            ti.SaveAndReimport();
        }
        Tex("Axe_BaseColor", false, false);
        Tex("Axe_Normal", true, true);
        Tex("Axe_MetallicSmoothness", false, true);
    }

    static Material BuildMaterial()
    {
        var mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        if (mat == null)
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            if (lit == null) lit = Shader.Find("Standard");
            mat = new Material(lit) { name = "Axe" };
            AssetDatabase.CreateAsset(mat, MaterialPath);
        }
        var baseMap = AssetDatabase.LoadAssetAtPath<Texture2D>(TexDir + "/Axe_BaseColor.png");
        var normal = AssetDatabase.LoadAssetAtPath<Texture2D>(TexDir + "/Axe_Normal.png");
        var ms = AssetDatabase.LoadAssetAtPath<Texture2D>(TexDir + "/Axe_MetallicSmoothness.png");

        mat.SetTexture("_BaseMap", baseMap);
        mat.SetTexture("_MainTex", baseMap);
        mat.SetColor("_BaseColor", Color.white);
        if (normal != null)
        {
            mat.SetTexture("_BumpMap", normal);
            mat.EnableKeyword("_NORMALMAP");
        }
        if (ms != null)
        {
            mat.SetTexture("_MetallicGlossMap", ms);
            mat.SetFloat("_Smoothness", 1f);
            mat.EnableKeyword("_METALLICSPECGLOSSMAP");
        }
        EditorUtility.SetDirty(mat);

        var mi = (ModelImporter)AssetImporter.GetAtPath(ModelPath);
        mi.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
        mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "Axe"), mat);
        mi.SaveAndReimport();
        return mat;
    }

    static GameObject BuildPrefab(Material mat)
    {
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
        var root = new GameObject("Axe");
        var visual = (GameObject)PrefabUtility.InstantiatePrefab(model);
        visual.name = "Axe_Model";
        visual.transform.SetParent(root.transform, false);
        foreach (var r in visual.GetComponentsInChildren<Renderer>()) r.sharedMaterial = mat;

        Bounds b = new Bounds(Vector3.zero, Vector3.zero);
        bool first = true;
        foreach (var mf in visual.GetComponentsInChildren<MeshFilter>())
        {
            Bounds mb = mf.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 c = new Vector3((i & 1) == 0 ? mb.min.x : mb.max.x, (i & 2) == 0 ? mb.min.y : mb.max.y, (i & 4) == 0 ? mb.min.z : mb.max.z);
                Vector3 p = root.transform.InverseTransformPoint(mf.transform.TransformPoint(c));
                if (first) { b = new Bounds(p, Vector3.zero); first = false; } else b.Encapsulate(p);
            }
        }
        var box = root.AddComponent<BoxCollider>();
        box.center = b.center;
        box.size = Vector3.Max(b.size, new Vector3(0.05f, 0.05f, 0.05f));

        var rb = root.AddComponent<Rigidbody>();
        rb.mass = 2f;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        root.AddComponent<HandHeldItem>();

        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        Object.DestroyImmediate(root);
        return prefab;
    }

    const string ControllerPath = "Assets/3d-mesh/PlayerAnimator.controller";

    /// <summary>IK Pass on the Base Layer and FirstPersonArmIK on the character (fingers are curled in code).</summary>
    static void SetupArmIK()
    {
        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        if (controller == null)
        {
            Debug.LogWarning("AxeSetup: PlayerAnimator.controller not found, skipped the arm IK.");
            return;
        }
        var layers = controller.layers.Where(l => l.name != "RightHandGrip").ToArray(); // old finger-pose layer
        layers[0].iKPass = true; // OnAnimatorIK is only called for layers with IK Pass on
        controller.layers = layers;
        EditorUtility.SetDirty(controller);
        AssetDatabase.DeleteAsset("Assets/3d-mesh/animations/RightHandGrip.anim");
        AssetDatabase.DeleteAsset("Assets/3d-mesh/animations/RightFingers.mask");

        // IK script on the character (same object as its Animator)
        var player = Object.FindFirstObjectByType<Cube_Player_Movement>();
        Animator anim = player != null ? player.GetComponentInChildren<Animator>() : null;
        if (anim == null)
        {
            Debug.LogWarning("AxeSetup: no player Animator in the scene, skipped FirstPersonArmIK.");
            return;
        }
        var ik = anim.GetComponent<FirstPersonArmIK>();
        if (ik == null) ik = Undo.AddComponent<FirstPersonArmIK>(anim.gameObject);
        ik.viewModel = Object.FindFirstObjectByType<FirstPersonViewModel>(FindObjectsInactive.Include);
        ik.handPositionOffset = new Vector3(0.035f, 0f, -0.07f);
        ik.handRotationOffset = new Vector3(0f, 0f, 90f);
        EditorUtility.SetDirty(ik);
        EditorSceneManager.MarkSceneDirty(anim.gameObject.scene);
    }

    /// <summary>
    /// Re-links ViewModel (Item Holder, World Item Prefab) and the arm IK without changing any pose values,
    /// and puts an axe on the ground if there is none. Use when the references show "None".
    /// </summary>
    [MenuItem("Tools/The Last Expedition/Repair Axe References")]
    public static void RepairReferences()
    {
        var fp = Object.FindFirstObjectByType<FirstPersonViewModel>(FindObjectsInactive.Include);
        if (fp == null)
        {
            Debug.LogWarning("AxeSetup: no FirstPersonViewModel in the scene. Run Setup First-Person Axe.");
            return;
        }
        Undo.RecordObject(fp, "Repair Axe References");
        if (fp.itemHolder == null) fp.itemHolder = fp.transform.Find("AxeHolder");
        if (fp.worldItemPrefab == null) fp.worldItemPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        EditorUtility.SetDirty(fp);

        var ik = Object.FindFirstObjectByType<FirstPersonArmIK>(FindObjectsInactive.Include);
        if (ik != null)
        {
            Undo.RecordObject(ik, "Repair Axe References");
            ik.viewModel = fp;
            EditorUtility.SetDirty(ik);
        }

        if (!fp.startEquipped && Object.FindObjectsByType<HandHeldItem>(FindObjectsSortMode.None).Length == 0) PlaceAxeOnGround();
        EditorSceneManager.MarkSceneDirty(fp.gameObject.scene);
        Debug.Log($"AxeSetup: Item Holder = {(fp.itemHolder ? fp.itemHolder.name : "MISSING")}, " +
                  $"World Item Prefab = {(fp.worldItemPrefab ? fp.worldItemPrefab.name : "MISSING")}, " +
                  $"Arm IK = {(ik ? "linked" : "MISSING")}. Press Ctrl+S to save the scene.");
    }

    [MenuItem("Tools/The Last Expedition/Place Axe On Ground")]
    public static void PlaceAxeOnGround()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (prefab == null)
        {
            Debug.LogWarning("AxeSetup: " + PrefabPath + " not found. Run Setup First-Person Axe first.");
            return;
        }
        var player = Object.FindFirstObjectByType<Cube_Player_Movement>();
        Transform p = player != null ? player.transform : null;
        Vector3 forward = p != null ? Vector3.ProjectOnPlane(p.forward, Vector3.up).normalized : Vector3.forward;
        Vector3 start = (p != null ? p.position : Vector3.zero) + forward * 2f + Vector3.up * 2f;

        // Drop onto whatever is below (ignoring the player itself).
        Vector3 ground = start - Vector3.up * 2f;
        foreach (RaycastHit h in Physics.RaycastAll(start, Vector3.down, 20f, ~0, QueryTriggerInteraction.Ignore)
                     .OrderBy(h => h.distance))
        {
            if (p != null && h.transform.IsChildOf(p)) continue;
            ground = h.point;
            break;
        }

        var axe = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        Undo.RegisterCreatedObjectUndo(axe, "Place Axe On Ground");
        // Lying on its side: handle (+Y) across the player's view, blade (+Z) pointing away. The Rigidbody settles it.
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        axe.transform.SetPositionAndRotation(ground + Vector3.up * 0.15f, Quaternion.LookRotation(forward, right));

        var fp = Object.FindFirstObjectByType<FirstPersonViewModel>(FindObjectsInactive.Include);
        if (fp != null)
        {
            Undo.RecordObject(fp, "Place Axe On Ground");
            fp.startEquipped = false;
            EditorUtility.SetDirty(fp);
        }
        Selection.activeGameObject = axe;
        EditorSceneManager.MarkSceneDirty(axe.scene);
        Debug.Log("AxeSetup: axe placed on the ground. Move it where you like; in Play mode look at it and press F to pick it up, G to put it down.");
    }

    static int EnsureLayer(string name)
    {
        int existing = LayerMask.NameToLayer(name);
        if (existing >= 0) return existing;

        var tagManager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
        SerializedProperty layers = tagManager.FindProperty("layers");
        for (int i = 8; i < layers.arraySize; i++)
        {
            SerializedProperty sp = layers.GetArrayElementAtIndex(i);
            if (string.IsNullOrEmpty(sp.stringValue))
            {
                sp.stringValue = name;
                tagManager.ApplyModifiedProperties();
                return i;
            }
        }
        throw new System.InvalidOperationException("No free layer slot for " + name);
    }

    static void SetLayerRecursive(GameObject go, int layer)
    {
        go.layer = layer;
        foreach (Transform t in go.transform) SetLayerRecursive(t.gameObject, layer);
    }

    static Transform GetOrCreateChild(Transform parent, string name)
    {
        Transform t = parent.Find(name);
        if (t != null) return t;
        var go = new GameObject(name);
        Undo.RegisterCreatedObjectUndo(go, "Create " + name);
        go.transform.SetParent(parent, false);
        return go.transform;
    }

    static void SetupViewModel(Material mat, GameObject prefab)
    {
        Camera main = Camera.main;
        if (main == null) main = Object.FindFirstObjectByType<Camera>();
        if (main == null)
        {
            Debug.LogError("AxeSetup: no camera in the open scene.");
            return;
        }
        int layer = EnsureLayer(ViewModelLayer);

        // Holder hierarchy under the camera
        Transform vm = GetOrCreateChild(main.transform, "ViewModel");
        vm.localPosition = Vector3.zero;
        vm.localRotation = Quaternion.identity;
        Transform holder = GetOrCreateChild(vm, "AxeHolder");
        holder.localPosition = HolderPosition;
        holder.localRotation = Quaternion.Euler(HolderEuler);

        Transform modelT = holder.Find("Axe_Model");
        if (modelT == null)
        {
            var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath), holder);
            model.name = "Axe_Model";
            modelT = model.transform;
        }
        // The imported mesh's handle runs along -Z; turn it so the handle points up (+Y) with the head on top.
        modelT.localPosition = Vector3.zero;
        modelT.localRotation = Quaternion.Euler(90f, 0f, 0f);
        SetLayerRecursive(vm.gameObject, layer);
        foreach (var r in holder.GetComponentsInChildren<Renderer>(true))
        {
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off; // a floating viewmodel shadow looks wrong
        }

        var fp = vm.GetComponent<FirstPersonViewModel>();
        if (fp == null) fp = Undo.AddComponent<FirstPersonViewModel>(vm.gameObject);
        fp.itemHolder = holder;
        fp.worldItemPrefab = prefab;
        fp.startEquipped = false; // the axe starts on the ground: F picks it up
        fp.restPosition = HolderPosition;
        fp.restEuler = HolderEuler;
        EditorUtility.SetDirty(fp);

        // Overlay camera that only draws the view model, on top of everything.
        Transform vmCamT = GetOrCreateChild(main.transform, "ViewModelCamera");
        vmCamT.localPosition = Vector3.zero;
        vmCamT.localRotation = Quaternion.identity;
        Camera vmCam = vmCamT.GetComponent<Camera>();
        if (vmCam == null) vmCam = Undo.AddComponent<Camera>(vmCamT.gameObject);
        vmCam.cullingMask = 1 << layer;
        vmCam.nearClipPlane = 0.01f;
        vmCam.farClipPlane = 10f;
        vmCam.fieldOfView = main.fieldOfView; // same lens as the main camera, so the hand lines up with the axe
        var vmData = vmCam.GetUniversalAdditionalCameraData();
        vmData.renderType = CameraRenderType.Overlay;
        vmData.renderShadows = false;
        vmData.renderPostProcessing = false;
        EditorUtility.SetDirty(vmCam);
        EditorUtility.SetDirty(vmData);

        var mainData = main.GetUniversalAdditionalCameraData();
        if (!mainData.cameraStack.Contains(vmCam)) mainData.cameraStack.Add(vmCam);
        main.cullingMask &= ~(1 << layer);
        EditorUtility.SetDirty(mainData);
        EditorUtility.SetDirty(main);

        // The axe starts on the ground in front of the player (kept if one is already in the scene).
        if (Object.FindObjectsByType<HandHeldItem>(FindObjectsSortMode.None).Length == 0) PlaceAxeOnGround();

        Selection.activeTransform = holder;
        EditorSceneManager.MarkSceneDirty(main.gameObject.scene);
    }
}

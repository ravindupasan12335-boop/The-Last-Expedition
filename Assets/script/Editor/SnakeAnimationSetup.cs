using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// Tools > The Last Expedition > Setup Snake Animations
///
/// Sets up Assets/3d-mesh/Snake/Snake_A.fbx and Snake_B.fbx (two skins of the same rig) as Generic rigs with
/// clips made in Blender: Idle (reared up, swaying, tongue flicks), Ready (threat stance: hood flared, leaning
/// back, hissing; loops), Strike (one shot: wind-up, lunge, bite, back to Ready) and Flee (flat slither, in place —
/// SnakeAI moves the transform). The long Sketchfab "Animation" take
/// is dropped. Builds SnakeAnimator.controller and a prefab per skin.
/// Also builds URP Lit materials in "Snake Materials" from the PNGs in "Snake Textures" (exported from the
/// Blender source) and remaps the FBX materials onto them. Prefabs get SnakeAI (attack / flee / health).
///
/// Controller parameters: Alert (bool: Idle <-> Ready), Strike (trigger), Flee (bool, wins over the others).
/// </summary>
public static class SnakeAnimationSetup
{
    const string Dir = "Assets/3d-mesh/Snake";
    const string ControllerPath = Dir + "/SnakeAnimator.controller";
    static readonly string[] Models = { "Snake_A", "Snake_B" };
    static readonly string[] ClipNames = { "Idle", "Ready", "Strike", "Flee" };

    const string TexDir = Dir + "/Snake Textures";
    const string MatDir = Dir + "/Snake Materials";

    // model -> material name inside the FBX (from the Sketchfab source)
    static readonly System.Collections.Generic.Dictionary<string, string> FbxMaterial =
        new System.Collections.Generic.Dictionary<string, string> { { "Snake_A", "Material_0" }, { "Snake_B", "Material_1" } };

    [MenuItem("Tools/The Last Expedition/Setup Snake Animations")]
    public static void Setup()
    {
        AnimationClip idle = null, ready = null, strike = null, flee = null;
        var prefabSources = new System.Collections.Generic.List<string>();

        foreach (var model in Models)
        {
            string path = $"{Dir}/{model}.fbx";
            if (!File.Exists(path)) { Debug.LogWarning($"SnakeAnimationSetup: missing {path}"); continue; }
            var mat = BuildMaterial(model);
            ConfigureImporter(path, mat, FbxMaterial[model]);
            prefabSources.Add(path);

            if (idle != null) continue; // both skins share the rig; one set of clips drives both
            var clips = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>()
                .Where(c => !c.name.StartsWith("__preview__")).ToArray();
            idle = clips.FirstOrDefault(c => c.name == "Idle");
            ready = clips.FirstOrDefault(c => c.name == "Ready");
            strike = clips.FirstOrDefault(c => c.name == "Strike");
            flee = clips.FirstOrDefault(c => c.name == "Flee");
        }

        if (idle == null || ready == null || strike == null || flee == null)
        {
            EditorUtility.DisplayDialog("Setup Snake Animations", "Snake clips not found in Assets/3d-mesh/Snake.", "OK");
            return;
        }

        var controller = BuildController(idle, ready, strike, flee);
        foreach (var path in prefabSources) MakePrefab(path, controller);

        AssetDatabase.SaveAssets();
        Debug.Log($"SnakeAnimationSetup: built {ControllerPath} and {prefabSources.Count} prefab(s) in {Dir}.");
    }

    // ------------------------------------------------------------------ textures + materials

    static Texture2D Tex(string file, bool srgb, bool normal)
    {
        string path = $"{TexDir}/{file}";
        var ti = AssetImporter.GetAtPath(path) as TextureImporter;
        if (ti == null) { Debug.LogWarning($"SnakeAnimationSetup: missing {path}"); return null; }
        ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        ti.sRGBTexture = srgb;
        ti.alphaIsTransparency = false;
        ti.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    static Material BuildMaterial(string model)
    {
        if (!AssetDatabase.IsValidFolder(MatDir)) AssetDatabase.CreateFolder(Dir, "Snake Materials");
        string matPath = $"{MatDir}/{model}.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        var lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        if (mat == null) { mat = new Material(lit); AssetDatabase.CreateAsset(mat, matPath); }
        else mat.shader = lit;

        var baseMap = Tex($"{model}_BaseColor.png", true, false);
        var normal = Tex("Snake_Normal.png", false, true);
        var mask = Tex($"{model}_MetallicSmoothness.png", false, false); // R = metallic, A = smoothness

        mat.SetTexture("_BaseMap", baseMap);
        mat.SetTexture("_MainTex", baseMap);
        mat.SetColor("_BaseColor", Color.white);
        mat.SetTexture("_BumpMap", normal);
        mat.SetFloat("_BumpScale", 1f);
        mat.EnableKeyword("_NORMALMAP");
        mat.SetTexture("_MetallicGlossMap", mask);
        mat.EnableKeyword("_METALLICSPECGLOSSMAP");
        mat.SetFloat("_Metallic", 0f);
        mat.SetFloat("_Smoothness", 1f);            // multiplier on the texture's alpha
        mat.SetFloat("_SmoothnessTextureChannel", 0f); // smoothness from metallic map alpha
        EditorUtility.SetDirty(mat);
        return mat;
    }

    // ------------------------------------------------------------------ model import

    static void ConfigureImporter(string path, Material mat, string fbxMaterialName)
    {
        var mi = (ModelImporter)AssetImporter.GetAtPath(path);
        mi.animationType = ModelImporterAnimationType.Generic;
        mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
        mi.importAnimation = true;
        mi.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
        mi.materialLocation = ModelImporterMaterialLocation.InPrefab;
        if (mat != null) mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), fbxMaterialName), mat);

        var clips = mi.defaultClipAnimations
            .Select(c =>
            {
                string name = ClipNames.FirstOrDefault(n => c.takeName.EndsWith("Snake_" + n));
                if (name == null) return null; // drop the original Sketchfab take
                c.name = name;
                c.loopTime = name != "Strike"; // Strike plays once
                c.loopPose = false; // the clips already end on their first pose
                return c;
            })
            .Where(c => c != null)
            .ToArray();
        mi.clipAnimations = clips;
        // Keep every baked key: compression smooths away the small sways and makes the motion step.
        mi.animationCompression = ModelImporterAnimationCompression.Off;
        mi.SaveAndReimport();
    }

    static AnimatorController BuildController(AnimationClip idle, AnimationClip ready, AnimationClip strike, AnimationClip flee)
    {
        AssetDatabase.DeleteAsset(ControllerPath);
        var ac = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
        ac.AddParameter("Alert", AnimatorControllerParameterType.Bool);
        ac.AddParameter("Flee", AnimatorControllerParameterType.Bool);
        ac.AddParameter("Strike", AnimatorControllerParameterType.Trigger);

        var sm = ac.layers[0].stateMachine;
        var sIdle = sm.AddState("Idle", new Vector3(300, 0));
        var sReady = sm.AddState("Ready", new Vector3(560, -120));
        var sStrike = sm.AddState("Strike", new Vector3(820, -120));
        var sFlee = sm.AddState("Flee", new Vector3(560, 120));
        sIdle.motion = idle; sReady.motion = ready; sStrike.motion = strike; sFlee.motion = flee;
        sm.defaultState = sIdle;

        AnimatorStateTransition T(AnimatorState from, AnimatorState to, float dur)
        {
            var t = from.AddTransition(to);
            t.hasExitTime = false;
            t.duration = dur;
            return t;
        }

        T(sIdle, sFlee, 0.25f).AddCondition(AnimatorConditionMode.If, 0, "Flee");
        T(sIdle, sStrike, 0.12f).AddCondition(AnimatorConditionMode.If, 0, "Strike");
        T(sIdle, sReady, 0.4f).AddCondition(AnimatorConditionMode.If, 0, "Alert");
        T(sReady, sFlee, 0.25f).AddCondition(AnimatorConditionMode.If, 0, "Flee");
        T(sReady, sStrike, 0.08f).AddCondition(AnimatorConditionMode.If, 0, "Strike");
        T(sReady, sIdle, 0.6f).AddCondition(AnimatorConditionMode.IfNot, 0, "Alert");
        T(sStrike, sFlee, 0.2f).AddCondition(AnimatorConditionMode.If, 0, "Flee");
        var back = sStrike.AddTransition(sReady);
        back.hasExitTime = true; back.exitTime = 0.95f; back.duration = 0.1f;
        var fr = T(sFlee, sReady, 0.4f);
        fr.AddCondition(AnimatorConditionMode.IfNot, 0, "Flee");
        fr.AddCondition(AnimatorConditionMode.If, 0, "Alert");
        var fi = T(sFlee, sIdle, 0.5f);
        fi.AddCondition(AnimatorConditionMode.IfNot, 0, "Flee");
        fi.AddCondition(AnimatorConditionMode.IfNot, 0, "Alert");

        // AddState / AddParameter / AddTransition record Undo steps; a later Ctrl+Z would silently empty the
        // saved controller. Drop them so the controller can't be undone away.
        Undo.ClearUndo(ac);
        Undo.ClearUndo(sm);
        foreach (var s in new[] { sIdle, sReady, sStrike, sFlee })
        {
            Undo.ClearUndo(s);
            foreach (var t in s.transitions) Undo.ClearUndo(t);
        }

        EditorUtility.SetDirty(ac);
        AssetDatabase.SaveAssetIfDirty(ac);
        return ac;
    }

    // Prefab layout:  Snake_X (SnakeAI, kinematic Rigidbody, BoxCollider)  ->  Model (FBX, Animator), turned so
    // the head faces the root's +Z (SnakeAI moves / turns the root along its forward).
    static void MakePrefab(string modelPath, AnimatorController controller)
    {
        string name = Path.GetFileNameWithoutExtension(modelPath);
        var root = new GameObject(name);
        var modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
        var model = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset);
        model.name = "Model";
        model.transform.SetParent(root.transform, false);

        var animator = model.GetComponent<Animator>() ?? model.AddComponent<Animator>();
        animator.runtimeAnimatorController = controller;
        animator.applyRootMotion = false;

        // Face the head along +Z.
        Transform hips = FindChild(model.transform, "Hips");
        Transform head = FindChild(model.transform, "BN_Head_01");
        if (hips != null && head != null)
        {
            Vector3 fwd = head.position - hips.position;
            fwd.y = 0f;
            if (fwd.sqrMagnitude > 1e-6f)
                model.transform.rotation = Quaternion.FromToRotation(fwd.normalized, Vector3.forward) * model.transform.rotation;
            // Put the hips (body centre) on the root.
            Vector3 off = hips.position - root.transform.position;
            model.transform.position -= new Vector3(off.x, 0f, off.z);
        }

        var rb = root.AddComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.useGravity = false;

        AddBoneColliders(root);
        root.AddComponent<SnakeRagdoll>();
        root.AddComponent<SnakeAI>().animatorController = controller;

        string prefabPath = Path.ChangeExtension(modelPath, ".prefab");
        PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        Object.DestroyImmediate(root);
    }

    // ------------------------------------------------------------------ colliders

    // Body radius (metres) per bone, measured from the mesh: ~0.2 m thick body, thinning down the tail.
    // (bone, the bone its capsule reaches to, radius)
    static readonly (string bone, string next, float radius)[] BodyBones =
    {
        ("BN_Spine_01", "BN_Spine_02", 0.10f), ("BN_Spine_02", "BN_Spine_03", 0.10f),
        ("BN_Spine_03", "BN__Neck_01", 0.095f), ("BN__Neck_01", "BN__Neck_02", 0.09f),
        ("BN__Neck_02", "BN_Head_01", 0.085f),
        ("BN_Tail_01", "BN_Tail_02", 0.095f), ("BN_Tail_02", "BN_Tail_03", 0.09f),
        ("BN_Tail_03", "BN_Tail_04", 0.08f), ("BN_Tail_04", "BN_Tail_05", 0.07f),
        ("BN_Tail_05", "BN_Tail_06", 0.06f), ("BN_Tail_06", "BN_Tail_07", 0.045f),
    };
    const float HeadRadius = 0.11f;
    const string ColliderName = "SnakeCollider";

    [MenuItem("Tools/The Last Expedition/Add Snake Colliders (open scene)")]
    public static void AddCollidersToSceneSnakes()
    {
        int count = 0;
        var roots = new System.Collections.Generic.HashSet<GameObject>();
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (!t.name.StartsWith("BN_Spine_01")) continue;
            GameObject root = SnakeRoot(t);
            if (root != null && roots.Add(root)) { AddBoneColliders(root); count++; }
        }
        if (count == 0)
        {
            EditorUtility.DisplayDialog("Add Snake Colliders", "No snake found in the open scene.", "OK");
            return;
        }
        UnityEditor.SceneManagement.EditorSceneManager.MarkAllScenesDirty();
        Debug.Log($"SnakeAnimationSetup: added bone colliders to {count} snake(s). Save the scene (Ctrl+S).");
    }

    // The object that moves the snake: the one with SnakeAI if any, else the outermost prefab/model root.
    static GameObject SnakeRoot(Transform bone)
    {
        var ai = bone.GetComponentInParent<SnakeAI>(true);
        if (ai != null) return ai.gameObject;
        var outer = PrefabUtility.GetOutermostPrefabInstanceRoot(bone.gameObject);
        if (outer != null) return outer;
        var anim = bone.GetComponentInParent<Animator>(true);
        return anim != null ? anim.gameObject : bone.root.gameObject;
    }

    /// <summary>
    /// Capsules along the spine / neck / tail bones and a sphere on the head, so the collision follows the body
    /// in every pose (reared up, striking, flat while fleeing). Replaces any box/capsule/sphere on the root and
    /// earlier bone colliders. The root gets a kinematic Rigidbody so thrown things and swings register.
    /// </summary>
    public static void AddBoneColliders(GameObject root)
    {
        Undo.RegisterFullObjectHierarchyUndo(root, "Add Snake Colliders");

        // Old bone colliders. Ones that come from the prefab itself can't be deleted from a scene instance:
        // the snake already has its colliders then.
        var old = root.GetComponentsInChildren<Transform>(true).Where(x => x.name == ColliderName).Select(x => x.gameObject).ToArray();
        if (old.Any(g => PrefabUtility.IsPartOfPrefabInstance(g) && !PrefabUtility.IsAddedGameObjectOverride(g)))
        {
            Debug.Log($"SnakeAnimationSetup: {root.name} already has bone colliders from its prefab.", root);
            return;
        }
        foreach (var g in old) Undo.DestroyObjectImmediate(g);
        foreach (var c in root.GetComponents<Collider>()) Undo.DestroyObjectImmediate(c);

        var rb = root.GetComponent<Rigidbody>();
        if (rb == null) rb = Undo.AddComponent<Rigidbody>(root);
        rb.isKinematic = true;
        rb.useGravity = false;

        foreach (var (boneName, nextName, radius) in BodyBones)
        {
            Transform bone = FindChild(root.transform, boneName);
            Transform next = bone != null ? FindChild(bone, nextName) : null;
            if (bone == null || next == null) continue;

            var holder = NewHolder(bone);
            // Lay the holder's Z axis along the bone, so the capsule can use direction = Z.
            Vector3 seg = next.position - bone.position;
            holder.transform.rotation = Quaternion.LookRotation(seg.normalized, Vector3.up);
            float scale = AvgScale(holder.transform);
            var cap = holder.AddComponent<CapsuleCollider>();
            cap.direction = 2;
            cap.radius = radius / scale;
            cap.height = (seg.magnitude + radius * 1.2f) / scale;
            cap.center = new Vector3(0f, 0f, seg.magnitude * 0.5f / scale);
        }

        Transform head = FindChild(root.transform, "BN_Head_01");
        if (head != null)
        {
            var holder = NewHolder(head);
            var sph = holder.AddComponent<SphereCollider>();
            sph.radius = HeadRadius / AvgScale(holder.transform);
            Transform mouth = FindChild(head, "BN_Mouth_01");
            if (mouth != null) // centre between the back of the head and the jaw
                sph.center = holder.transform.InverseTransformPoint(Vector3.Lerp(head.position, mouth.position, 0.6f));
        }
        EditorUtility.SetDirty(root);
    }

    static GameObject NewHolder(Transform bone)
    {
        var go = new GameObject(ColliderName);
        go.layer = bone.gameObject.layer;
        go.transform.SetParent(bone, false);
        Undo.RegisterCreatedObjectUndo(go, "Add Snake Colliders");
        return go;
    }

    static float AvgScale(Transform t)
    {
        Vector3 s = t.lossyScale;
        return Mathf.Max(1e-5f, (Mathf.Abs(s.x) + Mathf.Abs(s.y) + Mathf.Abs(s.z)) / 3f);
    }

    static Transform FindChild(Transform t, string prefix)
    {
        foreach (Transform c in t.GetComponentsInChildren<Transform>(true))
            if (c.name.StartsWith(prefix)) return c;
        return null;
    }
}

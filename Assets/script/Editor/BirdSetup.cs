using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// Tools > The Last Expedition > Setup Birds
///   For every bird FBX in Assets/3d-mesh/Birds: sets up the animation clips (Idle, Flee, and for the ostrich
///   Walk + Attack), makes a URP material from "Bird Textures" into "Bird Materials", builds an Animator
///   Controller and a ready-to-use prefab in Birds/Prefabs (AI script, colliders, realistic size).
/// Tools > The Last Expedition > Place Birds In Open Scene
///   Drops one of each prefab in front of the Scene view camera.
/// </summary>
public static class BirdSetup
{
    const string Root = "Assets/3d-mesh/Birds";
    const string TexDir = Root + "/Bird Textures";
    const string MatDir = Root + "/Bird Materials";
    const string PrefabDir = Root + "/Prefabs";

    // name, prefab scale (real-life size), body length at scale 1 (m), is ostrich
    static readonly (string name, float scale, float bodyLength, bool ostrich)[] Birds =
    {
        ("Eagle",   0.70f, 1.00f, false),
        ("Condor",  1.00f, 0.80f, false),
        ("Falcon",  0.65f, 0.57f, false),
        ("Goose",   0.65f, 1.36f, false),
        ("Mallard", 0.45f, 1.08f, false),
        ("Ostrich", 0.85f, 2.80f, true),
    };

    [MenuItem("Tools/The Last Expedition/Setup Birds")]
    public static void Setup()
    {
        Directory.CreateDirectory(MatDir);
        Directory.CreateDirectory(PrefabDir);
        AssetDatabase.Refresh();

        foreach (var b in Birds)
        {
            string fbx = $"{Root}/{b.name}.fbx";
            if (AssetDatabase.LoadAssetAtPath<GameObject>(fbx) == null) { Debug.LogWarning($"BirdSetup: {fbx} not found."); continue; }
            Material mat = BuildMaterial(b.name);
            SetupImporter(fbx, b.name, mat);
            var ctrl = BuildController(fbx, b.name, b.ostrich);
            MakePrefab(fbx, b, ctrl);
        }
        AssetDatabase.SaveAssets();
        Debug.Log("BirdSetup: birds ready in " + PrefabDir);
    }

    static Material BuildMaterial(string name)
    {
        string path = $"{MatDir}/{name}.mat";
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexDir}/{name}_BaseColor.png");
        var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null) { mat = new Material(shader); AssetDatabase.CreateAsset(mat, path); }
        mat.shader = shader;
        if (tex != null)
        {
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
            mat.mainTexture = tex;
        }
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.12f);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0f);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    static void SetupImporter(string fbx, string name, Material mat)
    {
        var imp = (ModelImporter)AssetImporter.GetAtPath(fbx);
        imp.animationType = ModelImporterAnimationType.Generic;
        imp.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
        imp.animationCompression = ModelImporterAnimationCompression.Off;
        imp.importAnimation = true;
        imp.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
        imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), name + "_Mat"), mat);

        var clips = new List<ModelImporterClipAnimation>();
        foreach (var take in imp.importedTakeInfos)
        {
            string clipName = ClipName(take.name);
            if (clipName == null) continue;
            var c = new ModelImporterClipAnimation
            {
                name = clipName,
                takeName = take.name,
                firstFrame = Mathf.Round(take.startTime * take.sampleRate),
                lastFrame = Mathf.Round(take.stopTime * take.sampleRate),
                loopTime = clipName != "Attack",
                keepOriginalPositionY = true,
                keepOriginalOrientation = true,
                keepOriginalPositionXZ = true,
            };
            clips.Add(c);
        }
        imp.clipAnimations = clips.ToArray();
        imp.SaveAndReimport();
    }

    static string ClipName(string take)
    {
        foreach (var n in new[] { "Idle", "Flee", "Walk", "Attack" })
            if (take.EndsWith("_" + n) || take.EndsWith("|" + n) || take == n) return n;
        return null;
    }

    static AnimatorController BuildController(string fbx, string name, bool ostrich)
    {
        var clips = AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<AnimationClip>()
            .Where(c => !c.name.StartsWith("__preview__")).ToDictionary(c => c.name);
        string path = $"{Root}/{name}Animator.controller";
        AssetDatabase.DeleteAsset(path);
        var ctrl = AnimatorController.CreateAnimatorControllerAtPath(path);
        var sm = ctrl.layers[0].stateMachine;

        AnimatorState Add(string clip, Vector3 pos)
        {
            var s = sm.AddState(clip, pos);
            if (clips.TryGetValue(clip, out var c)) s.motion = c;
            else Debug.LogWarning($"BirdSetup: {name} has no '{clip}' clip.");
            return s;
        }
        AnimatorStateTransition T(AnimatorState a, AnimatorState b, float dur)
        {
            var t = a.AddTransition(b);
            t.hasExitTime = false; t.duration = dur; t.hasFixedDuration = true;
            return t;
        }

        if (!ostrich)
        {
            ctrl.AddParameter("Flee", AnimatorControllerParameterType.Bool);
            var idle = Add("Idle", new Vector3(250, 100));
            var flee = Add("Flee", new Vector3(250, 220));
            sm.defaultState = idle;
            T(idle, flee, 0.2f).AddCondition(AnimatorConditionMode.If, 0, "Flee");
            T(flee, idle, 0.4f).AddCondition(AnimatorConditionMode.IfNot, 0, "Flee");
        }
        else
        {
            ctrl.AddParameter("Walk", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("Run", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("Attack", AnimatorControllerParameterType.Trigger);
            var idle = Add("Idle", new Vector3(250, 60));
            var walk = Add("Walk", new Vector3(500, 60));
            var run = Add("Flee", new Vector3(500, 220));
            var kick = Add("Attack", new Vector3(250, 220));
            sm.defaultState = idle;
            T(idle, walk, 0.25f).AddCondition(AnimatorConditionMode.If, 0, "Walk");
            T(walk, idle, 0.3f).AddCondition(AnimatorConditionMode.IfNot, 0, "Walk");
            T(idle, run, 0.2f).AddCondition(AnimatorConditionMode.If, 0, "Run");
            T(walk, run, 0.2f).AddCondition(AnimatorConditionMode.If, 0, "Run");
            var r2i = T(run, idle, 0.3f);
            r2i.AddCondition(AnimatorConditionMode.IfNot, 0, "Run");
            r2i.AddCondition(AnimatorConditionMode.IfNot, 0, "Walk");
            var r2w = T(run, walk, 0.3f);
            r2w.AddCondition(AnimatorConditionMode.IfNot, 0, "Run");
            r2w.AddCondition(AnimatorConditionMode.If, 0, "Walk");
            foreach (var s in new[] { idle, walk, run })
                T(s, kick, 0.12f).AddCondition(AnimatorConditionMode.If, 0, "Attack");
            var back = kick.AddTransition(idle);
            back.hasExitTime = true; back.exitTime = 0.95f; back.duration = 0.15f; back.hasFixedDuration = true;
            var backRun = kick.AddTransition(run);
            backRun.hasExitTime = true; backRun.exitTime = 0.95f; backRun.duration = 0.15f; backRun.hasFixedDuration = true;
            backRun.AddCondition(AnimatorConditionMode.If, 0, "Run");
        }
        EditorUtility.SetDirty(ctrl);
        AssetDatabase.SaveAssets();
        Undo.ClearUndo(ctrl);
        return ctrl;
    }

    static void MakePrefab(string fbx, (string name, float scale, float bodyLength, bool ostrich) b, AnimatorController ctrl)
    {
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
        var root = new GameObject(b.name);
        var model = (GameObject)PrefabUtility.InstantiatePrefab(asset);
        model.name = "Model";
        model.transform.SetParent(root.transform, false);

        // Turn the model so its head faces +Z (the prefab's forward), with the "Root" bone at the prefab origin.
        Transform head = FindDeep(model.transform, "Head");
        Transform rootBone = FindDeep(model.transform, "Root");
        if (head != null && rootBone != null)
        {
            Vector3 f = head.position - rootBone.position;
            f.y = 0f;
            if (f.sqrMagnitude > 1e-6f)
                model.transform.rotation = Quaternion.FromToRotation(f.normalized, Vector3.forward) * model.transform.rotation;
            model.transform.position -= rootBone.position;
        }

        var animator = model.GetComponent<Animator>();
        if (animator == null) animator = model.AddComponent<Animator>();
        animator.runtimeAnimatorController = ctrl;
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;

        var rb = root.AddComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.useGravity = false;
        rb.interpolation = RigidbodyInterpolation.None;

        float L = b.bodyLength;
        if (!b.ostrich)
        {
            var c = root.AddComponent<CapsuleCollider>();
            c.direction = 2;
            c.radius = 0.2f * L;
            c.height = L;
            c.center = new Vector3(0f, 0.3f * L, -0.05f * L);
            var ai = root.AddComponent<PerchedBirdAI>();
            ai.animatorController = ctrl;
            // Small birds spook sooner and fly faster.
            ai.flySpeed = b.name == "Falcon" ? 10f : b.name == "Condor" ? 6f : 7.5f;
        }
        else
        {
            var bodyC = root.AddComponent<CapsuleCollider>();
            bodyC.direction = 2; bodyC.radius = 0.45f; bodyC.height = 2.0f; bodyC.center = new Vector3(0f, 1.65f, 0.1f);
            var neck = root.AddComponent<CapsuleCollider>();
            neck.direction = 1; neck.radius = 0.18f; neck.height = 1.3f; neck.center = new Vector3(0f, 2.3f, 1.25f);
            var legs = root.AddComponent<CapsuleCollider>();
            legs.direction = 1; legs.radius = 0.3f; legs.height = 1.3f; legs.center = new Vector3(0f, 0.65f, 0f);
            var ai = root.AddComponent<OstrichAI>();
            ai.animatorController = ctrl;
        }

        root.transform.localScale = Vector3.one * b.scale;
        PrefabUtility.SaveAsPrefabAsset(root, $"{PrefabDir}/{b.name}.prefab");
        Object.DestroyImmediate(root);
    }

    static Transform FindDeep(Transform t, string name)
    {
        foreach (var c in t.GetComponentsInChildren<Transform>(true))
            if (c.name == name) return c;
        return null;
    }

    [MenuItem("Tools/The Last Expedition/Place Birds In Open Scene")]
    public static void PlaceInScene()
    {
        var view = SceneView.lastActiveSceneView;
        Vector3 origin = view != null ? view.pivot : Vector3.zero;
        Vector3 right = view != null ? view.rotation * Vector3.right : Vector3.right;
        right.y = 0f; right = right.sqrMagnitude > 0 ? right.normalized : Vector3.right;
        var parent = new GameObject("Birds");
        Undo.RegisterCreatedObjectUndo(parent, "Place Birds");
        int i = 0;
        foreach (var b in Birds)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabDir}/{b.name}.prefab");
            if (prefab == null) continue;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent.transform);
            Vector3 p = origin + right * ((i - 2.5f) * 3f);
            if (Physics.Raycast(p + Vector3.up * 50f, Vector3.down, out RaycastHit hit, 200f, ~0, QueryTriggerInteraction.Ignore)) p = hit.point;
            go.transform.position = p;
            i++;
        }
        Selection.activeGameObject = parent;
    }
}

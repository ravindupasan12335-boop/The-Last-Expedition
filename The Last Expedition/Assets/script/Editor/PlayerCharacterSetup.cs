using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools > The Last Expedition > Setup Player Character
/// One click: builds URP materials from Assets/3d-mesh/Textures, remaps them onto the character FBX,
/// loops the animation, creates an Animator Controller, and sets the character in the open scene
/// up as the player (Rigidbody, BoxCollider, movement, body capsules, camera target).
/// </summary>
public static class PlayerCharacterSetup
{
    /// <summary>The character FBX, found by name so moving it to another folder doesn't break the tool.</summary>
    public static string ModelPath
    {
        get
        {
            return AssetDatabase.FindAssets("Talking (1) t:Model", new[] { "Assets/3d-mesh" })
                .Select(AssetDatabase.GUIDToAssetPath)
                .FirstOrDefault(p => Path.GetFileNameWithoutExtension(p) == "Talking (1)")
                ?? "Assets/3d-mesh/animations/Talking (1).fbx";
        }
    }
    const string TextureDir = "Assets/3d-mesh/Textures";
    const string MaterialDir = "Assets/3d-mesh/Materials";
    const string ControllerPath = "Assets/3d-mesh/PlayerAnimator.controller";
    const string PhysicsMaterialPath = "Assets/3d-mesh/PlayerNoFriction.physicMaterial";

    // FBX material name -> texture set prefix in TextureDir
    static readonly Dictionary<string, string> MaterialToTextureSet = new Dictionary<string, string>
    {
        { "Head", "Head" },
        { "Body2", "Torso" },
        { "Arms", "Arms" },
        { "Body_Arkit:Eye", "Eye" },
        { "Brows_Leashes", "Eyebrows" },
        { "Gloves1", "Gloves" },
        { "Hair3", "Hair" },
        { "Jacket1", "Jacket" },
        { "Jeans1", "Jeans" },
        { "Mouth", "Teeth" },
        { "Shoes1", "Shoes" },
    };

    static readonly HashSet<string> AlphaClipSets = new HashSet<string> { "Hair", "Eyebrows" };

    [MenuItem("Tools/The Last Expedition/Setup Player Character")]
    public static void SetupAll()
    {
        ConfigureTextures();
        var materials = BuildMaterials();
        ConfigureModel(materials);
        SetupSceneCharacter(AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath) ?? BuildAnimatorController());
        PlayerAnimationSetup.Setup();
    }

    [MenuItem("Tools/The Last Expedition/Rebuild Character Materials Only")]
    public static void MaterialsOnly()
    {
        ConfigureTextures();
        ConfigureModel(BuildMaterials());
    }

    // ---------------------------------------------------------------- textures

    static void ConfigureTextures()
    {
        foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { TextureDir }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti == null) continue;

            string name = Path.GetFileNameWithoutExtension(path);
            bool changed = false;

            if (name.EndsWith("_Normal") && ti.textureType != TextureImporterType.NormalMap)
            {
                ti.textureType = TextureImporterType.NormalMap;
                changed = true;
            }
            bool linear = name.EndsWith("_MetallicSmoothness") || name.EndsWith("_Occlusion");
            if (linear && ti.sRGBTexture)
            {
                ti.sRGBTexture = false;
                changed = true;
            }
            bool hasAlpha = AlphaClipSets.Any(s => name == s + "_BaseColor");
            if (hasAlpha && !ti.alphaIsTransparency)
            {
                ti.alphaIsTransparency = true;
                changed = true;
            }
            if (changed) ti.SaveAndReimport();
        }
    }

    // ---------------------------------------------------------------- materials

    static Dictionary<string, Material> BuildMaterials()
    {
        Shader lit = Shader.Find("Universal Render Pipeline/Lit");
        if (lit == null)
        {
            Debug.LogError("PlayerCharacterSetup: URP Lit shader not found.");
            return new Dictionary<string, Material>();
        }

        if (!AssetDatabase.IsValidFolder(MaterialDir))
            AssetDatabase.CreateFolder("Assets/3d-mesh", "Materials");

        var result = new Dictionary<string, Material>();
        var bySet = new Dictionary<string, Material>();

        foreach (var kv in MaterialToTextureSet)
        {
            string set = kv.Value;
            if (!bySet.TryGetValue(set, out Material mat))
            {
                string matPath = $"{MaterialDir}/Character_{set}.mat";
                mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                if (mat == null)
                {
                    mat = new Material(lit);
                    AssetDatabase.CreateAsset(mat, matPath);
                }
                else if (mat.shader != lit)
                {
                    mat.shader = lit;
                }
                SetupLitMaterial(mat, set);
                EditorUtility.SetDirty(mat);
                bySet[set] = mat;
            }
            result[kv.Key] = mat;
        }

        AssetDatabase.SaveAssets();
        return result;
    }

    static Texture2D Tex(string set, string suffix) =>
        AssetDatabase.LoadAssetAtPath<Texture2D>($"{TextureDir}/{set}_{suffix}.png");

    static void SetupLitMaterial(Material mat, string set)
    {
        mat.SetColor("_BaseColor", Color.white);

        var baseMap = Tex(set, "BaseColor");
        mat.SetTexture("_BaseMap", baseMap);
        mat.SetTexture("_MainTex", baseMap);

        var normal = Tex(set, "Normal");
        mat.SetTexture("_BumpMap", normal);
        mat.SetFloat("_BumpScale", 1f);
        SetKeyword(mat, "_NORMALMAP", normal != null);

        var ms = Tex(set, "MetallicSmoothness");
        mat.SetTexture("_MetallicGlossMap", ms);
        SetKeyword(mat, "_METALLICSPECGLOSSMAP", ms != null);
        mat.SetFloat("_Metallic", 0f);
        mat.SetFloat("_Smoothness", ms != null ? 0.85f : (set == "Eye" ? 0.9f : 0.3f));

        var occ = Tex(set, "Occlusion");
        mat.SetTexture("_OcclusionMap", occ);
        mat.SetFloat("_OcclusionStrength", 1f);
        SetKeyword(mat, "_OCCLUSIONMAP", occ != null);

        bool clip = AlphaClipSets.Contains(set);
        mat.SetFloat("_AlphaClip", clip ? 1f : 0f);
        mat.SetFloat("_Cutoff", 0.35f);
        SetKeyword(mat, "_ALPHATEST_ON", clip);
        mat.SetFloat("_Cull", clip ? 0f : 2f); // hair & brows are thin cards: render both sides
        mat.renderQueue = clip ? (int)UnityEngine.Rendering.RenderQueue.AlphaTest : -1;
        mat.SetOverrideTag("RenderType", clip ? "TransparentCutout" : "Opaque");
    }

    static void SetKeyword(Material m, string kw, bool on)
    {
        if (on) m.EnableKeyword(kw); else m.DisableKeyword(kw);
    }

    // ---------------------------------------------------------------- model

    static void ConfigureModel(Dictionary<string, Material> materials)
    {
        var mi = AssetImporter.GetAtPath(ModelPath) as ModelImporter;
        if (mi == null)
        {
            Debug.LogError($"PlayerCharacterSetup: model not found at {ModelPath}");
            return;
        }

        foreach (var kv in materials)
            mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key), kv.Value);

        var clips = mi.clipAnimations;
        if (clips == null || clips.Length == 0) clips = mi.defaultClipAnimations;
        foreach (var c in clips)
        {
            c.loopTime = true;
            c.loopPose = true;
        }
        mi.clipAnimations = clips;

        mi.SaveAndReimport();
    }

    // ---------------------------------------------------------------- animator

    static AnimatorController BuildAnimatorController()
    {
        AnimationClip clip = AssetDatabase.LoadAllAssetsAtPath(ModelPath)
            .OfType<AnimationClip>()
            .FirstOrDefault(c => !c.name.StartsWith("__preview__"));

        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        if (controller == null)
        {
            controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
        }

        foreach (string p in new[] { "IsMoving", "isWalking", "IsCrouching", "isCrouchWalking" })
        {
            if (!controller.parameters.Any(x => x.name == p))
                controller.AddParameter(p, AnimatorControllerParameterType.Bool);
        }

        var sm = controller.layers[0].stateMachine;
        var idle = sm.states.Select(s => s.state).FirstOrDefault(s => s.name == "Idle") ?? sm.AddState("Idle");
        idle.motion = clip;
        sm.defaultState = idle;

        EditorUtility.SetDirty(controller);
        AssetDatabase.SaveAssets();
        return controller;
    }

    // ---------------------------------------------------------------- scene

    static GameObject FindCharacterRoot()
    {
        GameObject sel = Selection.activeGameObject;
        if (sel != null && FindBone(sel.transform, "Hips") != null)
            return PrefabUtility.GetOutermostPrefabInstanceRoot(sel) ?? sel;

        foreach (Transform t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (!t.name.EndsWith(":Hips")) continue;
            GameObject root = PrefabUtility.GetOutermostPrefabInstanceRoot(t.gameObject);
            return root != null ? root : t.root.gameObject;
        }
        return null;
    }

    static Transform FindBone(Transform root, string bone)
    {
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
        {
            string n = t.name;
            int c = n.LastIndexOf(':');
            if (c >= 0) n = n.Substring(c + 1);
            if (n == bone) return t;
        }
        return null;
    }

    static T GetOrAdd<T>(GameObject go) where T : Component
    {
        T c = go.GetComponent<T>();
        return c != null ? c : Undo.AddComponent<T>(go);
    }

    static void SetupSceneCharacter(AnimatorController controller)
    {
        GameObject root = FindCharacterRoot();
        if (root == null)
        {
            EditorUtility.DisplayDialog("Setup Player Character",
                "Couldn't find the character in the open scene. Drag 'Talking (1)' into the scene (or select it) and run this again.", "OK");
            return;
        }

        Undo.SetCurrentGroupName("Setup Player Character");

        NormalizeScale(root);

        // Animator
        Animator anim = GetOrAdd<Animator>(root);
        Undo.RecordObject(anim, "Animator");
        anim.runtimeAnimatorController = controller;
        anim.applyRootMotion = false;
        anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;

        // Rigidbody
        Rigidbody rb = GetOrAdd<Rigidbody>(root);
        Undo.RecordObject(rb, "Rigidbody");
        rb.isKinematic = false;
        rb.useGravity = true;
        rb.linearDamping = 0f;
        rb.angularDamping = 0.05f;
        rb.constraints = RigidbodyConstraints.FreezeRotation;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

        // Other solid colliders on the root fight the BoxCollider the movement script drives.
        foreach (Collider c in root.GetComponents<Collider>())
        {
            if (c is BoxCollider || c.isTrigger || !c.enabled) continue;
            Undo.RecordObject(c, "Disable extra collider");
            c.enabled = false;
            Debug.Log($"PlayerCharacterSetup: disabled extra {c.GetType().Name} on '{root.name}' (the player uses one BoxCollider).", root);
        }

        // BoxCollider sized to the character
        Bounds b = CharacterBounds(root);
        float height = Mathf.Max(0.5f, b.size.y);
        BoxCollider box = GetOrAdd<BoxCollider>(root);
        Undo.RecordObject(box, "BoxCollider");
        Vector3 scale = root.transform.lossyScale;
        Vector3 localBottom = root.transform.InverseTransformPoint(new Vector3(root.transform.position.x, b.min.y, root.transform.position.z));
        box.size = new Vector3(0.5f / scale.x, height / scale.y, 0.4f / scale.z);
        box.center = new Vector3(0f, localBottom.y + box.size.y * 0.5f, 0f);
        box.isTrigger = false;

        PhysicsMaterial noFriction = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(PhysicsMaterialPath);
        if (noFriction == null)
        {
            noFriction = new PhysicsMaterial("PlayerNoFriction")
            {
                dynamicFriction = 0f,
                staticFriction = 0f,
                bounciness = 0f,
                frictionCombine = PhysicsMaterialCombine.Minimum,
                bounceCombine = PhysicsMaterialCombine.Minimum,
            };
            AssetDatabase.CreateAsset(noFriction, PhysicsMaterialPath);
        }
        box.sharedMaterial = noFriction;

        // Movement
        Cube_Player_Movement move = GetOrAdd<Cube_Player_Movement>(root);
        Undo.RecordObject(move, "Movement");
        move.roboAnimator = anim;
        move.lowFrictionColliderMaterial = noFriction;

        // Body capsules: triggers, so they detect hits but don't push against the floor
        // or the main BoxCollider while the animation moves the bones.
        BodyCapsuleColliders caps = GetOrAdd<BodyCapsuleColliders>(root);
        Undo.RecordObject(caps, "Body capsules");
        caps.isTrigger = true;
        caps.Build();

        // Placeholder walk / crouch poses until real clips are added.
        ProceduralLocomotion loco = GetOrAdd<ProceduralLocomotion>(root);
        Undo.RecordObject(loco, "Locomotion");
        loco.movement = move;
        loco.body = rb;

        // Camera
        ThirdPerson_Camera cam = Object.FindFirstObjectByType<ThirdPerson_Camera>();
        if (cam == null && Camera.main != null) cam = Undo.AddComponent<ThirdPerson_Camera>(Camera.main.gameObject);
        if (cam != null)
        {
            Undo.RecordObject(cam, "Camera target");
            cam.target = root.transform;
            cam.pivotOffset = new Vector3(0f, height * 0.85f, 0f);
            EditorUtility.SetDirty(cam);
        }

        foreach (Object o in new Object[] { anim, rb, box, move, caps, loco })
        {
            EditorUtility.SetDirty(o);
            PrefabUtility.RecordPrefabInstancePropertyModifications(o);
        }
        EditorSceneManager.MarkSceneDirty(root.scene);
        Selection.activeGameObject = root;

        Debug.Log($"PlayerCharacterSetup: '{root.name}' is set up as the player (height {height:0.00} m). Save the scene (Ctrl+S) and press Play.", root);
    }

    const float TargetHeight = 1.8f;

    /// <summary>
    /// The Mixamo export imports at ~2 cm tall. Fix it in the FBX import scale so the character is
    /// 1.8 m at a root scale of 1 (a hugely scaled Rigidbody root makes speeds/jumps/camera feel wrong).
    /// </summary>
    static void NormalizeScale(GameObject root)
    {
        var mi = AssetImporter.GetAtPath(ModelPath) as ModelImporter;
        if (mi == null) return;

        float rootScale = root.transform.lossyScale.y;
        float heightAtScale1 = CharacterBounds(root).size.y / Mathf.Max(rootScale, 0.0001f);
        if (heightAtScale1 <= 0.0001f) return;

        bool scaleOk = Mathf.Abs(rootScale - 1f) < 0.01f && heightAtScale1 > 1.4f && heightAtScale1 < 2.3f;
        if (scaleOk) return;

        float newGlobal = mi.globalScale * TargetHeight / heightAtScale1;
        if (Mathf.Abs(newGlobal - mi.globalScale) / mi.globalScale > 0.02f)
        {
            mi.globalScale = newGlobal;
            mi.SaveAndReimport();
        }

        Undo.RecordObject(root.transform, "Reset character scale");
        root.transform.localScale = Vector3.one;
        Debug.Log($"PlayerCharacterSetup: model import scale set to {newGlobal:0.###} and root scale reset to 1 (character is now ~{TargetHeight} m tall).", root);
    }

    static Bounds CharacterBounds(GameObject root)
    {
        var renderers = root.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) return new Bounds(root.transform.position + Vector3.up * 0.9f, new Vector3(0.5f, 1.8f, 0.4f));
        Bounds b = renderers[0].bounds;
        foreach (var r in renderers) b.Encapsulate(r.bounds);
        return b;
    }
}

// Sets up the abandoned research station (exported from Blender/ResearchBuilding):
// texture import settings, URP Lit materials, FBX material remaps, a prefab with LODGroup + MeshCollider,
// and places it in Assets/Scenes/facility.unity.
// Runs once automatically after first compile; re-run any time from
// Tools > The Last Expedition > Research Station > Rebuild Materials + Prefab + Facility Scene.
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
public static class ResearchStationSetup
{
    const string Root = "Assets/Building/ResearchStation";
    const string Fbx = Root + "/Models/SM_ResearchStation.fbx";
    const string PrefabPath = Root + "/Prefabs/PF_ResearchStation.prefab";
    const string ScenePath = "Assets/Scenes/facility.unity";
    const string AutoKey = "TLE.ResearchStationSetup.v1";
    const string LogPath = "Temp/ResearchStationSetup.txt";

    // material name in the FBX -> texture set
    static readonly string[,] Mats =
    {
        { "M_Concrete", "Concrete" },
        { "M_ConcreteInterior", "ConcreteInterior" },
        { "M_RustMetal", "RustMetal" },
        { "M_CorrugatedRust", "CorrugatedRust" },
        { "M_GlassBroken", "GlassBroken" },
        { "M_Vines", "Vines" },
    };

    static string log = "";
    static void Log(string s) { log += s + "\n"; Debug.Log("[ResearchStation] " + s); }

    static ResearchStationSetup()
    {
        if (EditorPrefs.GetBool(AutoKey, false)) return;
        EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                File.WriteAllText(LogPath, "Skipped auto-run: editor is in Play mode. Use the Tools menu.\n");
                return;
            }
            EditorPrefs.SetBool(AutoKey, true);
            Run();
        };
    }

    [MenuItem("Tools/The Last Expedition/Research Station/Rebuild Materials + Prefab + Facility Scene")]
    public static void Run()
    {
        log = "";
        try
        {
            SetupTextures();
            var mats = SetupMaterials();
            SetupModel(mats);
            BuildPrefab();
            ResearchStationExtraColliders.Apply();
            PlaceInScene();
            AssetDatabase.SaveAssets();
            Log("DONE");
        }
        catch (System.Exception e)
        {
            Log("ERROR " + e);
        }
        File.WriteAllText(LogPath, log);
    }

    static string Tex(string set, string suffix) => $"{Root}/Textures/T_{set}_{suffix}.png";

    static void SetupTextures()
    {
        for (int i = 0; i < Mats.GetLength(0); i++)
        {
            string set = Mats[i, 1];
            bool alpha = set == "GlassBroken" || set == "Vines";
            foreach (var suffix in new[] { "BaseColor", "Normal", "MetallicSmoothness" })
            {
                var ti = AssetImporter.GetAtPath(Tex(set, suffix)) as TextureImporter;
                if (ti == null) { Log("missing texture " + Tex(set, suffix)); continue; }
                ti.maxTextureSize = 2048;
                ti.mipmapEnabled = true;
                ti.anisoLevel = 4;
                ti.textureCompression = TextureImporterCompression.Compressed;
                ti.wrapMode = (set == "GlassBroken") ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
                if (set == "Vines") ti.wrapModeV = TextureWrapMode.Clamp;
                if (suffix == "Normal")
                {
                    ti.textureType = TextureImporterType.NormalMap;
                    ti.sRGBTexture = false;
                }
                else if (suffix == "MetallicSmoothness")
                {
                    ti.textureType = TextureImporterType.Default;
                    ti.sRGBTexture = false;
                    ti.alphaSource = TextureImporterAlphaSource.FromInput;
                    ti.alphaIsTransparency = false;
                }
                else
                {
                    ti.textureType = TextureImporterType.Default;
                    ti.sRGBTexture = true;
                    ti.alphaSource = alpha ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
                    ti.alphaIsTransparency = alpha;
                    if (set == "Vines") ti.mipMapsPreserveCoverage = true;
                    if (set == "Vines") ti.alphaTestReferenceValue = 0.5f;
                }
                ti.SaveAndReimport();
            }
        }
        Log("textures configured");
    }

    static Material[] SetupMaterials()
    {
        var lit = Shader.Find("Universal Render Pipeline/Lit");
        if (lit == null) throw new System.Exception("URP Lit shader not found");
        var result = new Material[Mats.GetLength(0)];
        for (int i = 0; i < Mats.GetLength(0); i++)
        {
            string name = Mats[i, 0], set = Mats[i, 1];
            string path = $"{Root}/Materials/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(lit); AssetDatabase.CreateAsset(m, path); }
            else m.shader = lit;

            var bc = AssetDatabase.LoadAssetAtPath<Texture2D>(Tex(set, "BaseColor"));
            var nm = AssetDatabase.LoadAssetAtPath<Texture2D>(Tex(set, "Normal"));
            var ms = AssetDatabase.LoadAssetAtPath<Texture2D>(Tex(set, "MetallicSmoothness"));
            m.SetTexture("_BaseMap", bc);
            m.SetTexture("_MainTex", bc);
            m.SetColor("_BaseColor", Color.white);
            m.SetTexture("_BumpMap", nm);
            m.SetFloat("_BumpScale", 1f);
            m.EnableKeyword("_NORMALMAP");
            m.SetTexture("_MetallicGlossMap", ms);
            m.EnableKeyword("_METALLICSPECGLOSSMAP");
            m.SetFloat("_Metallic", 1f);
            m.SetFloat("_Smoothness", 1f);          // scale on the map's alpha
            m.SetFloat("_SmoothnessTextureChannel", 0f);
            m.SetFloat("_EnvironmentReflections", 1f);

            if (set == "GlassBroken")
            {
                m.SetFloat("_Surface", 1f);
                m.SetFloat("_Blend", 0f);
                m.SetFloat("_AlphaClip", 0f);
                m.SetOverrideTag("RenderType", "Transparent");
                m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
                m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_ZWrite", 0f);
                m.SetFloat("_Cull", (float)CullMode.Off);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.DisableKeyword("_ALPHATEST_ON");
                m.renderQueue = (int)RenderQueue.Transparent;
                m.SetShaderPassEnabled("DepthOnly", false);
                m.SetShaderPassEnabled("ShadowCaster", false);
            }
            else if (set == "Vines")
            {
                m.SetFloat("_Surface", 0f);
                m.SetFloat("_AlphaClip", 1f);
                m.SetFloat("_Cutoff", 0.5f);
                m.SetOverrideTag("RenderType", "TransparentCutout");
                m.SetFloat("_SrcBlend", (float)BlendMode.One);
                m.SetFloat("_DstBlend", (float)BlendMode.Zero);
                m.SetFloat("_ZWrite", 1f);
                m.SetFloat("_Cull", (float)CullMode.Off);
                m.EnableKeyword("_ALPHATEST_ON");
                m.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.renderQueue = (int)RenderQueue.AlphaTest;
            }
            else
            {
                m.SetFloat("_Surface", 0f);
                m.SetFloat("_AlphaClip", 0f);
                m.SetOverrideTag("RenderType", "Opaque");
                m.SetFloat("_SrcBlend", (float)BlendMode.One);
                m.SetFloat("_DstBlend", (float)BlendMode.Zero);
                m.SetFloat("_ZWrite", 1f);
                m.SetFloat("_Cull", (float)CullMode.Back);
                m.DisableKeyword("_ALPHATEST_ON");
                m.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.renderQueue = -1;
            }
            EditorUtility.SetDirty(m);
            result[i] = m;
        }
        AssetDatabase.SaveAssets();
        Log("materials created: " + result.Length);
        return result;
    }

    static void SetupModel(Material[] mats)
    {
        var mi = AssetImporter.GetAtPath(Fbx) as ModelImporter;
        if (mi == null) throw new System.Exception("FBX not found: " + Fbx);
        mi.globalScale = 1f;
        mi.useFileScale = true;
        mi.importCameras = false;
        mi.importLights = false;
        mi.importAnimation = false;
        mi.animationType = ModelImporterAnimationType.None;
        mi.importBlendShapes = false;
        mi.importNormals = ModelImporterNormals.Import;
        mi.importTangents = ModelImporterTangents.CalculateMikk;
        mi.addCollider = false;
        mi.isReadable = false;
        mi.meshCompression = ModelImporterMeshCompression.Off;
        mi.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
        mi.materialLocation = ModelImporterMaterialLocation.InPrefab;
        for (int i = 0; i < Mats.GetLength(0); i++)
            mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), Mats[i, 0]), mats[i]);
        mi.SaveAndReimport();
        Log("FBX imported with material remaps");
    }

    static Transform FindDeep(Transform t, string name)
    {
        if (t.name == name && t.GetComponent<MeshFilter>() != null) return t;
        foreach (Transform c in t)
        {
            var r = FindDeep(c, name);
            if (r != null) return r;
        }
        return null;
    }

    static void BuildPrefab()
    {
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(Fbx);
        var root = new GameObject("PF_ResearchStation");
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(model);
        PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        inst.name = "Model";
        inst.transform.SetParent(root.transform, false);

        var lod0 = FindDeep(inst.transform, "SM_ResearchStation");
        var lod1 = FindDeep(inst.transform, "SM_ResearchStation_LOD1");
        var col = FindDeep(inst.transform, "SM_ResearchStation_COL");
        if (lod0 == null || lod1 == null || col == null)
        {
            string names = "";
            foreach (var t in inst.GetComponentsInChildren<Transform>(true)) names += t.name + "; ";
            Object.DestroyImmediate(root);
            throw new System.Exception("FBX children missing (LOD0/LOD1/COL). Found: " + names);
        }

        var lg = root.AddComponent<LODGroup>();
        lg.SetLODs(new[]
        {
            new LOD(0.25f, new Renderer[] { lod0.GetComponent<Renderer>() }),
            new LOD(0.02f, new Renderer[] { lod1.GetComponent<Renderer>() }),
        });
        lg.RecalculateBounds();

        var mf = col.GetComponent<MeshFilter>();
        var colMesh = mf.sharedMesh;
        Object.DestroyImmediate(col.GetComponent<MeshRenderer>());
        Object.DestroyImmediate(mf);
        var mc = col.gameObject.AddComponent<MeshCollider>();
        mc.sharedMesh = colMesh;

        var flags = StaticEditorFlags.ContributeGI | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic |
                    StaticEditorFlags.BatchingStatic | StaticEditorFlags.ReflectionProbeStatic;
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
            GameObjectUtility.SetStaticEditorFlags(t.gameObject, flags);

        var b = lod0.GetComponent<Renderer>().bounds;
        Log($"LOD0 bounds center {b.center} size {b.size}; lod0 rot {lod0.localEulerAngles} scale {lod0.localScale}");
        Log("LOD0 materials: " + string.Join(", ", System.Array.ConvertAll(lod0.GetComponent<Renderer>().sharedMaterials, m => m ? m.name : "null")));

        PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        Object.DestroyImmediate(root);
        Log("prefab saved " + PrefabPath);
    }

    static void PlaceInScene()
    {
        var scene = SceneManager.GetSceneByPath(ScenePath);
        bool wasLoaded = scene.IsValid() && scene.isLoaded;
        if (!wasLoaded) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);

        foreach (var go in scene.GetRootGameObjects())
            if (go.name == "PF_ResearchStation") Object.DestroyImmediate(go);

        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        var pi = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
        pi.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

        GameObject ground = null;
        foreach (var go in scene.GetRootGameObjects()) if (go.name == "Ground") ground = go;
        if (ground == null)
        {
            ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            SceneManager.MoveGameObjectToScene(ground, scene);
            ground.transform.localScale = new Vector3(12f, 1f, 12f);
            string gp = Root + "/Materials/M_GroundTemp.mat";
            var gm = AssetDatabase.LoadAssetAtPath<Material>(gp);
            if (gm == null)
            {
                gm = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                gm.SetColor("_BaseColor", new Color(0.16f, 0.13f, 0.09f));
                gm.SetFloat("_Smoothness", 0.1f);
                AssetDatabase.CreateAsset(gm, gp);
            }
            ground.GetComponent<MeshRenderer>().sharedMaterial = gm;
            GameObjectUtility.SetStaticEditorFlags(ground, StaticEditorFlags.ContributeGI | StaticEditorFlags.BatchingStatic);
        }

        // frame the main camera on the front 3/4 view (the loading dock side is the front)
        Bounds b = new Bounds(Vector3.zero, Vector3.zero);
        foreach (var r in pi.GetComponentsInChildren<Renderer>()) { if (b.size == Vector3.zero) b = r.bounds; else b.Encapsulate(r.bounds); }
        float front = Mathf.Abs(b.center.z) > 0.2f ? Mathf.Sign(b.center.z) : -1f;
        foreach (var go in scene.GetRootGameObjects())
        {
            var cam = go.GetComponent<Camera>();
            if (cam == null) continue;
            go.transform.position = new Vector3(b.center.x - 15f, 6f, front * 24f);
            go.transform.LookAt(new Vector3(b.center.x, 3.5f, b.center.z));
            cam.farClipPlane = Mathf.Max(cam.farClipPlane, 500f);
        }
        Log($"scene bounds center {b.center} size {b.size}, front sign {front}");

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        if (!wasLoaded) EditorSceneManager.CloseScene(scene, true);
        Log("placed in " + ScenePath + (wasLoaded ? " (open scene, saved)" : " (opened additively, saved, closed)"));
    }
}

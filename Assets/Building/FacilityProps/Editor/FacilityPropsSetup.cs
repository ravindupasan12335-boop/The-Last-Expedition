// Imports the facility props (military radio set, barrels, canister, power cable, crates, generator):
// texture import settings, URP Lit materials, FBX material remaps, and placement in Assets/Scenes/facility.unity
// under a "FacilityProps" root. Driven by props_manifest.json (written by Blender/ResearchBuilding/scripts/prep_facility_props.py).
// Runs once automatically; re-run from Tools > The Last Expedition > Research Station > Import Facility Props.
using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
public static class FacilityPropsSetup
{
    const string Root = "Assets/Building/FacilityProps";
    const string ManifestPath = Root + "/props_manifest.json";
    const string ScenePath = "Assets/Scenes/facility.unity";
    const string AutoKey = "TLE.FacilityPropsSetup.v1";
    const string LogPath = "Temp/FacilityPropsSetup.txt";

    [Serializable] class MatEntry
    {
        public string name, src, baseColor, normal, metallicSmoothness, occlusion, emission;
        public bool transparent; public float[] color; public float emissionIntensity, smoothness;
    }
    // anchor "top": position is the top-centre of the bounds (ceiling lights). light: [range, intensity, flicker 0/1]
    [Serializable] class ModelEntry { public string fbx, name, anchor; public float[] position, light; public float yaw, pitch, scale; }
    [Serializable] class Manifest { public MatEntry[] materials; public ModelEntry[] models; }

    static string log = "";
    static void Log(string s) { log += s + "\n"; Debug.Log("[FacilityProps] " + s); }

    static FacilityPropsSetup()
    {
        if (EditorPrefs.GetBool(AutoKey, false)) return;
        EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                File.WriteAllText(LogPath, "Skipped auto-run: Play mode. Use the Tools menu.\n");
                return;
            }
            EditorPrefs.SetBool(AutoKey, true);
            Run();
        };
    }

    [MenuItem("Tools/The Last Expedition/Research Station/Import Facility Props")]
    public static void Run()
    {
        log = "";
        try
        {
            var m = JsonUtility.FromJson<Manifest>(File.ReadAllText(ManifestPath));
            SetupTextures(m);
            var mats = SetupMaterials(m);
            SetupModels(m, mats);
            Place(m);
            AssetDatabase.SaveAssets();
            Log("DONE");
        }
        catch (Exception e) { Log("ERROR " + e); }
        File.WriteAllText(LogPath, log);
    }

    static void ConfigureTexture(string path, bool normal, bool srgb)
    {
        if (string.IsNullOrEmpty(path)) return;
        var ti = AssetImporter.GetAtPath(path) as TextureImporter;
        if (ti == null) { Log("missing texture " + path); return; }
        ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        ti.sRGBTexture = srgb && !normal;
        ti.maxTextureSize = 2048;
        ti.mipmapEnabled = true;
        ti.anisoLevel = 4;
        ti.textureCompression = TextureImporterCompression.Compressed;
        if (path.EndsWith("_MetallicSmoothness.png")) ti.alphaSource = TextureImporterAlphaSource.FromInput;
        ti.SaveAndReimport();
    }

    static void SetupTextures(Manifest m)
    {
        foreach (var e in m.materials)
        {
            ConfigureTexture(e.baseColor, false, true);
            ConfigureTexture(e.normal, true, false);
            ConfigureTexture(e.metallicSmoothness, false, false);
            ConfigureTexture(e.occlusion, false, false);
            ConfigureTexture(e.emission, false, true);
        }
        Log("textures configured");
    }

    static Texture2D Tex(string p) => string.IsNullOrEmpty(p) ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(p);

    static Material[] SetupMaterials(Manifest m)
    {
        var lit = Shader.Find("Universal Render Pipeline/Lit");
        if (lit == null) throw new Exception("URP Lit shader not found");
        Directory.CreateDirectory(Root + "/Materials");
        var result = new Material[m.materials.Length];
        for (int i = 0; i < m.materials.Length; i++)
        {
            var e = m.materials[i];
            string path = $"{Root}/Materials/{e.name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) { mat = new Material(lit); AssetDatabase.CreateAsset(mat, path); } else mat.shader = lit;
            var bc = Tex(e.baseColor);
            var col = e.color != null && e.color.Length == 4 ? new Color(e.color[0], e.color[1], e.color[2], e.color[3]) : Color.white;
            mat.SetTexture("_BaseMap", bc); mat.SetTexture("_MainTex", bc); mat.SetColor("_BaseColor", col);
            var nm = Tex(e.normal);
            mat.SetTexture("_BumpMap", nm); mat.SetFloat("_BumpScale", 1f);
            if (nm != null) mat.EnableKeyword("_NORMALMAP"); else mat.DisableKeyword("_NORMALMAP");
            var ms = Tex(e.metallicSmoothness);
            mat.SetTexture("_MetallicGlossMap", ms);
            if (ms != null) mat.EnableKeyword("_METALLICSPECGLOSSMAP"); else mat.DisableKeyword("_METALLICSPECGLOSSMAP");
            mat.SetFloat("_Metallic", ms != null ? 1f : 0f);
            mat.SetFloat("_Smoothness", ms != null ? 1f : (e.smoothness > 0f ? e.smoothness : 0.5f));
            mat.SetFloat("_SmoothnessTextureChannel", 0f);
            var ao = Tex(e.occlusion);
            if (ao != null) { mat.SetTexture("_OcclusionMap", ao); mat.SetFloat("_OcclusionStrength", 1f); mat.EnableKeyword("_OCCLUSIONMAP"); }
            var em = Tex(e.emission);
            if (em != null)
            {
                float k = e.emissionIntensity > 0f ? e.emissionIntensity : 1f;
                mat.SetTexture("_EmissionMap", em); mat.SetColor("_EmissionColor", Color.white * k);
                mat.EnableKeyword("_EMISSION"); mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
            }
            else
            {
                mat.SetTexture("_EmissionMap", null); mat.SetColor("_EmissionColor", Color.black);
                mat.DisableKeyword("_EMISSION"); mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
            }
            SetTransparent(mat, e.transparent);
            EditorUtility.SetDirty(mat);
            result[i] = mat;
        }
        AssetDatabase.SaveAssets();
        Log("materials: " + result.Length);
        return result;
    }

    static void SetTransparent(Material mat, bool on)
    {
        mat.SetFloat("_Surface", on ? 1f : 0f);
        mat.SetFloat("_Blend", 0f);
        mat.SetFloat("_SrcBlend", on ? (float)UnityEngine.Rendering.BlendMode.SrcAlpha : (float)UnityEngine.Rendering.BlendMode.One);
        mat.SetFloat("_DstBlend", on ? (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha : (float)UnityEngine.Rendering.BlendMode.Zero);
        mat.SetFloat("_ZWrite", on ? 0f : 1f);
        mat.SetOverrideTag("RenderType", on ? "Transparent" : "Opaque");
        if (on) mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); else mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.renderQueue = on ? (int)UnityEngine.Rendering.RenderQueue.Transparent : -1;
        mat.SetShaderPassEnabled("DepthOnly", !on);
        mat.SetShaderPassEnabled("ShadowCaster", !on);
    }

    static void AddLight(GameObject inst, Bounds b, float[] l, string name)
    {
        var go = new GameObject("Light");
        go.transform.SetParent(inst.transform, false);
        go.transform.position = new Vector3(b.center.x, b.min.y - 0.05f, b.center.z);
        var lt = go.AddComponent<Light>();
        lt.type = LightType.Point;
        lt.range = l[0];
        lt.intensity = l[1];
        lt.color = new Color(0.92f, 0.97f, 1f);  // cold fluorescent white
        lt.shadows = LightShadows.Soft;
        if (l.Length > 2 && l[2] > 0.5f)
        {
            var f = go.AddComponent<FlickeringLight>();
            f.glowRenderers = inst.GetComponentsInChildren<Renderer>();
            f.emissionColor = Color.white * 3f;
        }
    }

    static void SetupModels(Manifest m, Material[] mats)
    {
        var seen = new System.Collections.Generic.HashSet<string>();
        foreach (var me in m.models)
        {
            if (!seen.Add(me.fbx)) continue;
            var mi = AssetImporter.GetAtPath(me.fbx) as ModelImporter;
            if (mi == null) { Log("missing model " + me.fbx); continue; }
            mi.globalScale = 1f; mi.useFileScale = true;
            mi.importCameras = false; mi.importLights = false; mi.importAnimation = false;
            mi.animationType = ModelImporterAnimationType.None;
            mi.importNormals = ModelImporterNormals.Import;
            mi.importTangents = ModelImporterTangents.CalculateMikk;
            mi.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            mi.materialLocation = ModelImporterMaterialLocation.InPrefab;
            for (int i = 0; i < m.materials.Length; i++)
                mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), m.materials[i].src), mats[i]);
            mi.SaveAndReimport();
        }
        Log("models imported: " + seen.Count);
    }

    static Bounds WorldBounds(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        var b = rs.Length > 0 ? rs[0].bounds : new Bounds(go.transform.position, Vector3.zero);
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    static void Place(Manifest m)
    {
        var scene = SceneManager.GetSceneByPath(ScenePath);
        bool wasLoaded = scene.IsValid() && scene.isLoaded;
        if (!wasLoaded) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
        foreach (var go in scene.GetRootGameObjects())
            if (go.name == "FacilityProps") UnityEngine.Object.DestroyImmediate(go);
        var root = new GameObject("FacilityProps");
        SceneManager.MoveGameObjectToScene(root, scene);

        foreach (var me in m.models)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(me.fbx);
            if (asset == null) { Log("cannot load " + me.fbx); continue; }
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(asset, scene);
            inst.name = me.name;
            inst.transform.SetParent(root.transform, false);
            inst.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            var b = WorldBounds(inst);
            var bc = inst.AddComponent<BoxCollider>();
            bc.center = inst.transform.InverseTransformPoint(b.center);
            bc.size = b.size;
            inst.transform.localScale *= me.scale > 0f ? me.scale : 1f;  // FBX roots keep their own 0.01 unit scale
            inst.transform.rotation = Quaternion.Euler(me.pitch, me.yaw, 0f);
            var b2 = WorldBounds(inst);
            var target = new Vector3(me.position[0], me.position[1], me.position[2]);
            bool top = me.anchor == "top";
            inst.transform.position = target - new Vector3(b2.center.x, top ? b2.max.y : b2.min.y, b2.center.z);
            if (me.light != null && me.light.Length >= 2) AddLight(inst, WorldBounds(inst), me.light, me.name);
            Log($"{me.name}: size {b.size}");
        }
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        if (!wasLoaded) EditorSceneManager.CloseScene(scene, true);
        Log("placed " + m.models.Length + " props in " + ScenePath);
    }
}

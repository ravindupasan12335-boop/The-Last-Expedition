using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Tools > The Last Expedition > World Objects > Setup Rhapis Bushes
///   Makes the URP materials (leaves: cut-out, two-sided) from Assets/Vegetation/RhapisExcelsa/Textures,
///   puts them on the bush models (Models/*.fbx) and makes one prefab per model in Prefabs/:
///   a Bush Object (F / axe gives Fiber) with a trigger collider the player walks through.
/// Tools > The Last Expedition > World Objects > Place Rhapis Bushes In Open Scene
///   One of each bush in a row in front of the player, to try them (save the scene yourself).
/// Paint more with the Object Painter like any other world object.
/// </summary>
static class BushSetup
{
    const string Dir = "Assets/Vegetation/RhapisExcelsa";
    const string Tex = Dir + "/Textures/";
    const string ModelDir = Dir + "/Models";
    const string MatDir = Dir + "/Materials";
    const string PrefabDir = Dir + "/Prefabs";

    [MenuItem("Tools/The Last Expedition/World Objects/Setup Rhapis Bushes")]
    public static void Setup()
    {
        Directory.CreateDirectory(MatDir);
        Directory.CreateDirectory(PrefabDir);
        AssetDatabase.Refresh();

        // Small on screen: 1024 colour/normal, 512 gloss is plenty (and 4x less memory than 2048).
        Normal(Tex + "Rhapis_Leaf_Normal.png", 1024);
        Normal(Tex + "Rhapis_Trunk_Normal.png", 512);
        Linear(Tex + "Rhapis_Leaf_MetallicGloss.png", 512);
        Linear(Tex + "Rhapis_Trunk_MetallicGloss.png", 256);
        Color(Tex + "Rhapis_Leaf_BaseColor.png", true, 1024);
        Color(Tex + "Rhapis_Trunk_BaseColor.png", false, 512);

        Material leaf = MakeMaterial($"{MatDir}/Rhapis_Leaf.mat", Tex + "Rhapis_Leaf", true, 0.6f);
        Material trunk = MakeMaterial($"{MatDir}/Rhapis_Trunk.mat", Tex + "Rhapis_Trunk", false, 0.4f);

        int made = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { ModelDir }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (path.Contains("/LOD/")) continue;   // the far-away versions go into the same prefab
            var remap = new Dictionary<string, Material> { { "Rhapis_Leaf", leaf }, { "Rhapis_Leaf_Bush", leaf }, { "Rhapis_Trunk", trunk }, { "Rhapis_Trunk_Bush", trunk } };
            string lod1 = $"{ModelDir}/LOD/{Path.GetFileNameWithoutExtension(path)}_LOD1.fbx";
            ImportModel(path, remap);
            ImportModel(lod1, remap);

            MakePrefab(path, lod1, leaf, trunk);
            made++;
        }
        AssetDatabase.SaveAssets();
        Debug.Log($"BushSetup: {made} Rhapis bush prefabs in {PrefabDir} (F or the axe gives Fiber).");
    }

    // ---------------------------------------------------------------- textures and materials

    internal static void Normal(string path, int maxSize) => Set(path, t => { t.textureType = TextureImporterType.NormalMap; t.maxTextureSize = maxSize; });
    internal static void Linear(string path, int maxSize) => Set(path, t => { t.textureType = TextureImporterType.Default; t.sRGBTexture = false; t.maxTextureSize = maxSize; });
    internal static void Color(string path, bool alpha, int maxSize) => Set(path, t =>
    {
        t.textureType = TextureImporterType.Default;
        t.sRGBTexture = true;
        t.alphaSource = alpha ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
        t.alphaIsTransparency = alpha;
        t.mipMapsPreserveCoverage = alpha;   // leaves don't thin out in the distance
        if (alpha) t.alphaTestReferenceValue = 0.5f;
        t.maxTextureSize = maxSize;
    });

    static void Set(string path, System.Action<TextureImporter> set)
    {
        if (!(AssetImporter.GetAtPath(path) is TextureImporter t)) return;   // that map doesn't exist for this part
        set(t);
        t.textureCompression = TextureImporterCompression.Compressed;
        t.mipmapEnabled = true;
        t.SaveAndReimport();
    }

    /// <summary>Import settings for a vegetation model, with its material slots pointed at our materials (by slot name).</summary>
    internal static void ImportModel(string path, Dictionary<string, Material> remap)
    {
        if (!(AssetImporter.GetAtPath(path) is ModelImporter importer)) { Debug.LogWarning("Vegetation: missing " + path); return; }
        importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
        importer.isReadable = false;
        importer.addCollider = false;
        importer.importAnimation = false;
        importer.animationType = ModelImporterAnimationType.None;
        importer.importCameras = false;
        importer.importLights = false;
        importer.meshCompression = ModelImporterMeshCompression.Medium;
        importer.optimizeMeshPolygons = true;
        importer.optimizeMeshVertices = true;
        foreach (var kv in remap) importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key), kv.Value);
        importer.SaveAndReimport();
    }

    /// <summary>
    /// "Model" under the root holding one child per detail level (LOD0 close, then simpler ones), and a LOD Group on
    /// the root that swaps them by size on screen and hides the object when it's tiny. Shaking / shrinking "Model"
    /// moves every level. lodHeights = screen height where each level ends (last one = culled below it).
    /// Levels after the first don't cast shadows when castFarShadows is off (leaf shadows are the costly part).
    /// </summary>
    internal static GameObject BuildLodModel(GameObject root, string[] modelPaths, float[] lodHeights, bool castFarShadows, System.Action<Renderer> fixRenderer)
    {
        var holder = new GameObject("Model");
        holder.transform.SetParent(root.transform, false);
        var lods = new List<LOD>();
        for (int i = 0; i < modelPaths.Length; i++)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPaths[i]);
            if (model == null) continue;
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(model);
            inst.name = "LOD" + i;
            inst.transform.SetParent(holder.transform, false);
            inst.transform.localPosition = Vector3.zero;
            Renderer[] rs = inst.GetComponentsInChildren<Renderer>(true);
            foreach (Renderer r in rs)
            {
                fixRenderer?.Invoke(r);
                r.shadowCastingMode = i == 0 || castFarShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            }
            lods.Add(new LOD(lodHeights[Mathf.Min(i, lodHeights.Length - 1)], rs));
        }
        var group = root.TryGetComponent(out LODGroup g) ? g : root.AddComponent<LODGroup>();
        group.fadeMode = LODFadeMode.None;
        group.SetLODs(lods.ToArray());
        group.RecalculateBounds();
        return holder;
    }

    /// <summary>URP Lit material from {texBase}_BaseColor / _Normal / _MetallicGloss (.png). Cut-out = two-sided leaves.</summary>
    internal static Material MakeMaterial(string path, string texBase, bool cutout, float smoothness)
    {
        string name = Path.GetFileNameWithoutExtension(path);
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
            AssetDatabase.CreateAsset(mat, path);
        }
        var baseTex = AssetDatabase.LoadAssetAtPath<Texture2D>(texBase + "_BaseColor.png");
        mat.SetTexture("_BaseMap", baseTex);
        mat.SetTexture("_MainTex", baseTex);
        mat.SetColor("_BaseColor", UnityEngine.Color.white);

        var normal = AssetDatabase.LoadAssetAtPath<Texture2D>(texBase + "_Normal.png");
        mat.SetTexture("_BumpMap", normal);
        mat.SetFloat("_BumpScale", 1f);
        if (normal != null) mat.EnableKeyword("_NORMALMAP");

        var gloss = AssetDatabase.LoadAssetAtPath<Texture2D>(texBase + "_MetallicGloss.png");
        mat.SetTexture("_MetallicGlossMap", gloss);
        mat.SetFloat("_Metallic", 0f);
        mat.SetFloat("_Smoothness", smoothness);
        mat.SetFloat("_SmoothnessTextureChannel", 0f);
        if (gloss != null) mat.EnableKeyword("_METALLICSPECGLOSSMAP"); else mat.DisableKeyword("_METALLICSPECGLOSSMAP");

        mat.SetFloat("_Surface", 0f);   // opaque
        if (cutout)
        {
            mat.SetFloat("_AlphaClip", 1f);
            mat.SetFloat("_Cutoff", 0.5f);
            mat.EnableKeyword("_ALPHATEST_ON");
            mat.SetFloat("_Cull", (float)CullMode.Off);   // leaves seen from both sides
            mat.SetOverrideTag("RenderType", "TransparentCutout");
            mat.renderQueue = (int)RenderQueue.AlphaTest;
            mat.doubleSidedGI = true;
        }
        else
        {
            mat.SetFloat("_AlphaClip", 0f);
            mat.DisableKeyword("_ALPHATEST_ON");
            mat.SetFloat("_Cull", (float)CullMode.Back);
            mat.SetOverrideTag("RenderType", "Opaque");
            mat.renderQueue = (int)RenderQueue.Geometry;
        }
        EditorUtility.SetDirty(mat);
        return mat;
    }

    // ---------------------------------------------------------------- prefabs

    static void MakePrefab(string modelPath, string lod1Path, Material leaf, Material trunk)
    {
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
        if (model == null) return;
        string name = Path.GetFileNameWithoutExtension(modelPath);
        string prefabPath = $"{PrefabDir}/{name}.prefab";

        bool exists = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) != null;
        GameObject root = exists ? PrefabUtility.LoadPrefabContents(prefabPath) : new GameObject(name);
        for (int i = root.transform.childCount - 1; i >= 0; i--) Object.DestroyImmediate(root.transform.GetChild(i).gameObject);

        // Close: the detailed bush. Further: a ~4x lighter one without shadows. Very small on screen: hidden.
        GameObject inst = BuildLodModel(root, new[] { modelPath, lod1Path }, new[] { 0.3f, 0.015f }, false, r =>
        {
            // In case the remap didn't catch a slot: leaves by name, everything else is stem.
            Material[] mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
                if (mats[i] != leaf && mats[i] != trunk)
                    mats[i] = mats[i] != null && mats[i].name.ToLowerInvariant().Contains("leaf") ? leaf : trunk;
            r.sharedMaterials = mats;
        });

        Bounds b = Bounds(inst);
        // Walk-through: a trigger the size of the bush (F still finds triggers).
        var box = root.TryGetComponent(out BoxCollider bc) ? bc : root.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.center = root.transform.InverseTransformPoint(b.center);
        box.size = new Vector3(b.size.x * 0.8f, b.size.y, b.size.z * 0.8f);

        var bush = root.TryGetComponent(out BushObject bo) ? bo : root.AddComponent<BushObject>();
        bush.displayName = "Bush";
        bush.description = "A dense palm bush. Its leaf stalks can be stripped into fiber.";
        bush.breakable = false;
        bush.hitShakeAngle = 6f;
        bush.hitShakeDuration = 0.3f;
        bush.fiberItem = "Fiber";
        bush.gathers = b.size.y > 1.8f ? 4 : b.size.y > 1.2f ? 3 : 2;   // bigger bush, more fiber
        bush.fibersPerGather = new Vector2Int(1, 3);
        bush.paintSpacing = Mathf.Max(1f, Mathf.Max(b.size.x, b.size.z) * 0.8f);
        bush.paintAlignToSurface = false;
        bush.paintRandomTilt = 4f;
        bush.paintSinkDepth = 0.05f;

        PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        if (exists) PrefabUtility.UnloadPrefabContents(root); else Object.DestroyImmediate(root);
    }

    [MenuItem("Tools/The Last Expedition/World Objects/Place Rhapis Bushes In Open Scene")]
    static void PlaceInScene()
    {
        var prefabs = new List<GameObject>();
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { PrefabDir }))
            prefabs.Add(AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid)));
        if (prefabs.Count == 0) { Setup(); PlaceInScene(); return; }
        prefabs.Sort((a, c) => string.CompareOrdinal(a.name, c.name));

        Transform player = Object.FindAnyObjectByType<Cube_Player_Movement>()?.transform;
        Vector3 origin = player != null ? player.position : Vector3.zero;
        Vector3 fwd = player != null ? Vector3.ProjectOnPlane(player.forward, Vector3.up).normalized : Vector3.forward;
        if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
        Vector3 right = Vector3.Cross(Vector3.up, fwd);

        var parent = new GameObject("Rhapis Bushes");
        Undo.RegisterCreatedObjectUndo(parent, "Place Rhapis Bushes");
        for (int i = 0; i < prefabs.Count; i++)
        {
            Vector3 p = origin + fwd * 6f + right * ((i - (prefabs.Count - 1) * 0.5f) * 2.5f);
            if (Physics.Raycast(p + Vector3.up * 50f, Vector3.down, out RaycastHit hit, 200f, ~0, QueryTriggerInteraction.Ignore)) p.y = hit.point.y;
            else p.y = origin.y - 1f;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefabs[i], parent.scene);
            go.transform.SetParent(parent.transform, true);
            go.transform.SetPositionAndRotation(p, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
        }
        EditorSceneManager.MarkSceneDirty(parent.scene);
        Selection.activeGameObject = parent;
        Debug.Log($"BushSetup: placed {prefabs.Count} Rhapis bushes in front of the player (save the scene).");
    }

    static Bounds Bounds(GameObject g)
    {
        Bounds b = new Bounds(g.transform.position, Vector3.one * 0.5f);
        bool first = true;
        foreach (Renderer r in g.GetComponentsInChildren<Renderer>(true))
        {
            if (first) { b = r.bounds; first = false; } else b.Encapsulate(r.bounds);
        }
        return b;
    }
}

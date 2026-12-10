using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Tools > The Last Expedition > Fix Trees And Graphics
///
/// 1. Bakes the Blender -90° axis conversion into every tree FBX so terrain-painted trees stand upright
///    (terrain trees ignore the model's root rotation).
/// 2. Builds URP Lit materials from each tree's Textures folder: leaves alpha-clipped, everything
///    double-sided, normal maps, smoothness from the roughness map.
/// 3. Creates a prefab per tree with a trunk CapsuleCollider, points the terrain's tree prototypes at
///    those prefabs, and enables tree colliders on the TerrainCollider.
/// 4. Raises graphics quality: MSAA, shadows, camera post-processing + SMAA, a global post-process volume.
/// </summary>
public static class TreeAndGraphicsFixer
{
    const string TreeRoot = "Assets/Models/Trees/trees";
    const string MaterialRoot = "Assets/Models/Trees/Materials";
    const string PrefabRoot = "Assets/Models/Trees/Prefabs";
    const string VolumeProfilePath = "Assets/Settings/MAP_VolumeProfile.asset";

    [MenuItem("Tools/The Last Expedition/Fix Trees And Graphics")]
    public static void FixAll()
    {
        var log = new StringBuilder();

        var fbxPaths = AssetDatabase.FindAssets("t:Model", new[] { TreeRoot })
            .Select(AssetDatabase.GUIDToAssetPath)
            .Where(p => p.EndsWith(".fbx", System.StringComparison.OrdinalIgnoreCase))
            .Distinct().OrderBy(p => p).ToList();

        var fbxToPrefab = new Dictionary<string, GameObject>();
        int i = 0;
        foreach (string fbx in fbxPaths)
        {
            EditorUtility.DisplayProgressBar("Fix Trees", Path.GetFileName(fbx), (float)i++ / fbxPaths.Count);
            try
            {
                Quaternion oldRoot = AssetDatabase.LoadAssetAtPath<GameObject>(fbx).transform.localRotation;
                FixModel(fbx, log);
                Quaternion newRoot = AssetDatabase.LoadAssetAtPath<GameObject>(fbx).transform.localRotation;
                FixSceneInstances(fbx, oldRoot, newRoot, log);
                fbxToPrefab[fbx] = BuildColliderPrefab(fbx, log);
            }
            catch (System.Exception e)
            {
                log.AppendLine($"ERROR {fbx}: {e.Message}");
                Debug.LogException(e);
            }
        }
        EditorUtility.ClearProgressBar();

        FixTerrains(fbxToPrefab, log);
        FixGraphics(log);

        AssetDatabase.SaveAssets();
        foreach (var s in Enumerable.Range(0, EditorSceneManager.sceneCount).Select(EditorSceneManager.GetSceneAt))
            EditorSceneManager.MarkSceneDirty(s);

        Debug.Log("TreeAndGraphicsFixer done. Save the scene (Ctrl+S).\n" + log);
    }

    // ------------------------------------------------------------------ model + materials

    static void FixModel(string fbx, StringBuilder log)
    {
        var mi = (ModelImporter)AssetImporter.GetAtPath(fbx);
        string name = Path.GetFileNameWithoutExtension(fbx);
        string texDir = Path.Combine(Path.GetDirectoryName(fbx), "Textures").Replace('\\', '/');

        var embedded = AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<Material>().ToList();
        var existingRemaps = mi.GetExternalObjectMap()
            .Where(kv => kv.Key.type == typeof(Material))
            .Select(kv => kv.Key.name);
        var materialNames = embedded.Select(m => m.name).Concat(existingRemaps).Distinct().ToList();

        string matDir = $"{MaterialRoot}/{name}";
        EnsureFolder(matDir);

        foreach (string matName in materialNames)
        {
            Material source = embedded.FirstOrDefault(m => m.name == matName);
            Material mat = BuildMaterial(name, matName, texDir, matDir, source, log);
            if (mat != null)
                mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), matName), mat);
        }

        mi.bakeAxisConversion = true;
        mi.SaveAndReimport();
        log.AppendLine($"{name}: axis baked, {materialNames.Count} material(s)");
    }

    static readonly string[] MapSuffixes = { "BaseColor", "Normal", "Roughness", "Metallic", "AO", "Opacity" };

    static string Alnum(string s) => new string(s.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();

    /// <summary>Find "<Model>_<Material>_<Map>.png" style textures for a material.</summary>
    static Dictionary<string, string> FindTextures(string model, string matName, string texDir, Material source)
    {
        var result = new Dictionary<string, string>();
        if (!AssetDatabase.IsValidFolder(texDir)) return result;

        var files = Directory.GetFiles(texDir).Where(f => !f.EndsWith(".meta"))
            .Select(f => f.Replace('\\', '/')).ToList();

        string want = Alnum(matName);
        string prefix = Alnum(model);

        string Key(string file, out string map)
        {
            string stem = Path.GetFileNameWithoutExtension(file);
            map = MapSuffixes.FirstOrDefault(s => stem.EndsWith("_" + s));
            if (map == null) return null;
            string middle = stem.Substring(0, stem.Length - map.Length - 1);
            string a = Alnum(middle);
            if (a.StartsWith(prefix)) a = a.Substring(prefix.Length);
            return a;
        }

        foreach (string f in files)
        {
            string key = Key(f, out string map);
            if (key != null && key == want && !result.ContainsKey(map)) result[map] = f;
        }

        // Fallback: the FBX's own material may already reference the base colour texture.
        if (!result.ContainsKey("BaseColor") && source != null)
        {
            Texture t = source.HasProperty("_BaseMap") ? source.GetTexture("_BaseMap") :
                        source.HasProperty("_MainTex") ? source.GetTexture("_MainTex") : null;
            string p = t != null ? AssetDatabase.GetAssetPath(t) : null;
            if (!string.IsNullOrEmpty(p))
            {
                string key = Key(p, out string map);
                foreach (string f in files)
                {
                    string k2 = Key(f, out string m2);
                    if (k2 != null && k2 == key && !result.ContainsKey(m2)) result[m2] = f;
                }
                if (!result.ContainsKey("BaseColor")) result["BaseColor"] = p;
            }
        }

        // Last resort: loose "contains" match.
        if (!result.ContainsKey("BaseColor"))
        {
            foreach (string f in files)
            {
                string key = Key(f, out string map);
                if (key != null && (key.Contains(want) || want.Contains(key)) && key.Length > 2 && !result.ContainsKey(map))
                    result[map] = f;
            }
        }
        return result;
    }

    static Material BuildMaterial(string model, string matName, string texDir, string matDir, Material source, StringBuilder log)
    {
        Shader lit = Shader.Find("Universal Render Pipeline/Lit");
        var tex = FindTextures(model, matName, texDir, source);

        string safe = string.Concat(matName.Select(c => Path.GetInvalidFileNameChars().Contains(c) || c == ':' ? '_' : c));
        string matPath = $"{matDir}/{safe}.mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null)
        {
            mat = new Material(lit);
            AssetDatabase.CreateAsset(mat, matPath);
        }
        mat.shader = lit;

        bool cutout = false;
        if (tex.TryGetValue("BaseColor", out string basePath))
        {
            cutout = HasTransparency(basePath);
            var ti = (TextureImporter)AssetImporter.GetAtPath(basePath);
            if (ti != null && ti.alphaIsTransparency != cutout) { ti.alphaIsTransparency = cutout; ti.SaveAndReimport(); }
            var t = AssetDatabase.LoadAssetAtPath<Texture2D>(basePath);
            mat.SetTexture("_BaseMap", t);
            mat.SetTexture("_MainTex", t);
        }
        else
        {
            log.AppendLine($"  ! {model}/{matName}: no BaseColor texture found");
        }
        mat.SetColor("_BaseColor", Color.white);

        if (tex.TryGetValue("Normal", out string nPath))
        {
            var ti = (TextureImporter)AssetImporter.GetAtPath(nPath);
            if (ti != null && ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; ti.SaveAndReimport(); }
            mat.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(nPath));
            mat.SetFloat("_BumpScale", 1f);
            mat.EnableKeyword("_NORMALMAP");
        }
        else mat.DisableKeyword("_NORMALMAP");

        if (tex.TryGetValue("AO", out string aoPath))
        {
            var ti = (TextureImporter)AssetImporter.GetAtPath(aoPath);
            if (ti != null && ti.sRGBTexture) { ti.sRGBTexture = false; ti.SaveAndReimport(); }
            mat.SetTexture("_OcclusionMap", AssetDatabase.LoadAssetAtPath<Texture2D>(aoPath));
            mat.SetFloat("_OcclusionStrength", 1f);
            mat.EnableKeyword("_OCCLUSIONMAP");
        }

        // Plants are rough: smoothness from the average of the roughness map, capped low.
        float smooth = 0.15f;
        if (tex.TryGetValue("Roughness", out string rPath)) smooth = Mathf.Clamp(1f - AverageGray(rPath), 0f, 0.45f);
        mat.SetFloat("_Metallic", 0f);
        mat.SetFloat("_Smoothness", smooth);
        mat.SetTexture("_MetallicGlossMap", null);
        mat.DisableKeyword("_METALLICSPECGLOSSMAP");

        // Render both sides (no see-through trunks / one-sided leaf cards).
        mat.SetFloat("_Cull", (float)CullMode.Off);
        mat.doubleSidedGI = true;

        // Opaque or alpha-tested, never transparent-blended (sorting problems).
        mat.SetFloat("_Surface", 0f);
        mat.SetFloat("_Blend", 0f);
        mat.SetFloat("_SrcBlend", (float)BlendMode.One);
        mat.SetFloat("_DstBlend", (float)BlendMode.Zero);
        mat.SetFloat("_ZWrite", 1f);
        mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.SetFloat("_AlphaClip", cutout ? 1f : 0f);
        mat.SetFloat("_Cutoff", 0.45f);
        mat.SetFloat("_AlphaToMask", cutout ? 1f : 0f);
        if (cutout) mat.EnableKeyword("_ALPHATEST_ON"); else mat.DisableKeyword("_ALPHATEST_ON");
        mat.SetOverrideTag("RenderType", cutout ? "TransparentCutout" : "Opaque");
        mat.renderQueue = cutout ? (int)RenderQueue.AlphaTest : (int)RenderQueue.Geometry;
        mat.enableInstancing = true;

        EditorUtility.SetDirty(mat);
        return mat;
    }

    static Texture2D ReadPng(string assetPath)
    {
        var t = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
        t.LoadImage(File.ReadAllBytes(assetPath));
        return t;
    }

    static bool HasTransparency(string assetPath)
    {
        Texture2D t = ReadPng(assetPath);
        try
        {
            var px = t.GetPixels32();
            int transparent = 0;
            for (int i = 0; i < px.Length; i += 13) if (px[i].a < 128) transparent++;
            return transparent > (px.Length / 13) * 0.01f; // more than 1% cut-out pixels
        }
        finally { Object.DestroyImmediate(t); }
    }

    static float AverageGray(string assetPath)
    {
        Texture2D t = ReadPng(assetPath);
        try
        {
            var px = t.GetPixels32();
            double sum = 0; int n = 0;
            for (int i = 0; i < px.Length; i += 17) { sum += px[i].r; n++; }
            return n > 0 ? (float)(sum / n / 255.0) : 0.8f;
        }
        finally { Object.DestroyImmediate(t); }
    }

    // ------------------------------------------------------------------ scene instances

    /// <summary>Trees placed as GameObjects were hand-rotated to undo the old -90°; keep them looking the same.</summary>
    static void FixSceneInstances(string fbx, Quaternion oldRoot, Quaternion newRoot, StringBuilder log)
    {
        if (Quaternion.Angle(oldRoot, newRoot) < 0.5f) return;
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
        int n = 0;
        foreach (GameObject go in Object.FindObjectsByType<GameObject>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (!PrefabUtility.IsOutermostPrefabInstanceRoot(go)) continue;
            if (PrefabUtility.GetCorrespondingObjectFromOriginalSource(go) != model) continue;
            Undo.RecordObject(go.transform, "Fix tree rotation");
            go.transform.localRotation = go.transform.localRotation * Quaternion.Inverse(oldRoot) * newRoot;
            n++;
        }
        if (n > 0) log.AppendLine($"  kept {n} placed '{model.name}' upright");
    }

    // ------------------------------------------------------------------ collider prefabs

    static GameObject BuildColliderPrefab(string fbx, StringBuilder log)
    {
        EnsureFolder(PrefabRoot);
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
        string path = $"{PrefabRoot}/{model.name}.prefab";

        // Terrain trees only draw a mesh on the prefab ROOT and ignore every transform in the model's
        // hierarchy, so a Blender model (mesh on a rotated child) lies flat when painted. Combine all of
        // the model's meshes into one mesh in world space, exactly as the model looks when placed.
        var src = (GameObject)PrefabUtility.InstantiatePrefab(model);
        var tree = new GameObject(model.name);
        try
        {
            src.transform.position = Vector3.zero; // keep the model's own default rotation/scale

            var combines = new List<CombineInstance>();
            var mats = new List<Material>();
            foreach (var mr in src.GetComponentsInChildren<MeshRenderer>())
            {
                var mf = mr.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                for (int s = 0; s < mf.sharedMesh.subMeshCount; s++)
                {
                    combines.Add(new CombineInstance
                    {
                        mesh = mf.sharedMesh,
                        subMeshIndex = s,
                        transform = mr.transform.localToWorldMatrix,
                    });
                    var shared = mr.sharedMaterials;
                    mats.Add(shared.Length > 0 ? shared[Mathf.Min(s, shared.Length - 1)] : null);
                }
            }

            // One submesh per material.
            var byMat = new List<Material>();
            var groups = new List<List<CombineInstance>>();
            for (int k = 0; k < combines.Count; k++)
            {
                int g = byMat.IndexOf(mats[k]);
                if (g < 0) { byMat.Add(mats[k]); groups.Add(new List<CombineInstance>()); g = byMat.Count - 1; }
                groups[g].Add(combines[k]);
            }
            var parts = new List<CombineInstance>();
            foreach (var grp in groups)
            {
                var part = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                part.CombineMeshes(grp.ToArray(), true, true);
                parts.Add(new CombineInstance { mesh = part, transform = Matrix4x4.identity });
            }
            var mesh = new Mesh { name = model.name + "_Terrain", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.CombineMeshes(parts.ToArray(), false, false);
            mesh.RecalculateBounds();
            foreach (var p in parts) Object.DestroyImmediate(p.mesh);

            string meshDir = $"{PrefabRoot}/Meshes";
            EnsureFolder(meshDir);
            string meshPath = $"{meshDir}/{model.name}_Terrain.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            if (existing != null) { EditorUtility.CopySerialized(mesh, existing); Object.DestroyImmediate(mesh); mesh = existing; }
            else AssetDatabase.CreateAsset(mesh, meshPath);

            tree.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = tree.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = byMat.ToArray();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;

            var cap = tree.AddComponent<CapsuleCollider>();
            FitTrunkCapsule(tree.transform, cap);

            var prefab = PrefabUtility.SaveAsPrefabAsset(tree, path);
            log.AppendLine($"  terrain prefab: {path} ({byMat.Count} materials, {mesh.vertexCount} verts, " +
                           $"height {mesh.bounds.size.y:0.0} m, collider r={cap.radius:0.00})");
            return prefab;
        }
        finally
        {
            Object.DestroyImmediate(src);
            Object.DestroyImmediate(tree);
        }
    }

    /// <summary>Capsule around the trunk: radius from the bottom slice of the mesh, full tree height.</summary>
    static void FitTrunkCapsule(Transform root, CapsuleCollider cap)
    {
        var pts = new List<Vector3>();
        foreach (var mf in root.GetComponentsInChildren<MeshFilter>())
        {
            if (mf.sharedMesh == null) continue;
            var verts = mf.sharedMesh.vertices;
            int step = Mathf.Max(1, verts.Length / 20000);
            for (int i = 0; i < verts.Length; i += step)
                pts.Add(root.InverseTransformPoint(mf.transform.TransformPoint(verts[i])));
        }
        if (pts.Count == 0)
        {
            cap.radius = 0.3f; cap.height = 4f; cap.center = new Vector3(0, 2f, 0);
            return;
        }

        float minY = pts.Min(p => p.y), maxY = pts.Max(p => p.y);
        float height = Mathf.Max(0.5f, maxY - minY);

        // Trunk slice above the root flare and below most branches.
        float y0 = minY + height * 0.08f, y1 = minY + height * 0.16f;
        var slice = pts.Where(p => p.y >= y0 && p.y <= y1).ToList();
        if (slice.Count < 8) slice = pts.Where(p => p.y <= minY + height * 0.25f).ToList();

        // Centre on the densest column (the trunk), not the average of everything in the slice.
        Vector2 c = new Vector2(Median(slice.Select(p => p.x)), Median(slice.Select(p => p.z)));
        var d = slice.Select(p => (new Vector2(p.x, p.z) - c).magnitude).OrderBy(v => v).ToList();
        float radius = d[Mathf.Clamp((int)(d.Count * 0.4f), 0, d.Count - 1)];
        radius = Mathf.Clamp(radius, 0.1f, 0.6f);

        cap.direction = 1;
        cap.radius = radius;
        cap.height = Mathf.Max(height, radius * 2f);
        cap.center = new Vector3(c.x, minY + cap.height * 0.5f, c.y);
    }

    // ------------------------------------------------------------------ terrain

    static void FixTerrains(Dictionary<string, GameObject> fbxToPrefab, StringBuilder log)
    {
        // Also match prototypes that already point at a prefab of the same name (re-runs).
        foreach (var kv in fbxToPrefab.ToList())
            if (kv.Value != null) fbxToPrefab[$"{PrefabRoot}/{kv.Value.name}.prefab"] = kv.Value;

        var datas = new HashSet<TerrainData>(
            AssetDatabase.FindAssets("t:TerrainData").Select(g => AssetDatabase.LoadAssetAtPath<TerrainData>(AssetDatabase.GUIDToAssetPath(g))));
        foreach (var t in Object.FindObjectsByType<Terrain>(FindObjectsSortMode.None))
            if (t.terrainData != null) datas.Add(t.terrainData);

        foreach (var td in datas.Where(d => d != null))
        {
            var protos = td.treePrototypes;
            int swapped = 0;
            for (int i = 0; i < protos.Length; i++)
            {
                if (protos[i].prefab == null) continue;
                string p = AssetDatabase.GetAssetPath(protos[i].prefab);
                if (fbxToPrefab.TryGetValue(p, out GameObject prefab) && prefab != null)
                {
                    protos[i].prefab = prefab;
                    swapped++;
                }
            }
            Undo.RecordObject(td, "Tree prototypes");
            td.treePrototypes = protos;
            td.RefreshPrototypes();
            EditorUtility.SetDirty(td);
            log.AppendLine($"TerrainData '{td.name}': {swapped}/{protos.Length} tree types now use collider prefabs");
        }

        foreach (var t in Object.FindObjectsByType<Terrain>(FindObjectsSortMode.None))
        {
            Undo.RecordObject(t, "Terrain quality");
            t.treeBillboardDistance = Mathf.Max(t.treeBillboardDistance, 250f); // mesh trees, not flat billboards, near the camera
            t.treeDistance = Mathf.Max(t.treeDistance, 1500f);
            t.treeCrossFadeLength = 20f;
            t.basemapDistance = Mathf.Max(t.basemapDistance, 300f);
            t.heightmapPixelError = Mathf.Min(t.heightmapPixelError, 3f);
            t.drawInstanced = true;
            EditorUtility.SetDirty(t);

            var tc = t.GetComponent<TerrainCollider>();
            if (tc != null)
            {
                var so = new SerializedObject(tc);
                var prop = so.FindProperty("m_EnableTreeColliders");
                if (prop != null) { prop.boolValue = true; so.ApplyModifiedProperties(); }
            }
            log.AppendLine($"Terrain '{t.name}': tree colliders on, billboards from 250 m");
        }
    }

    // ------------------------------------------------------------------ graphics

    static void FixGraphics(StringBuilder log)
    {
        var rp = (QualitySettings.renderPipeline ?? GraphicsSettings.defaultRenderPipeline) as UniversalRenderPipelineAsset;
        if (rp != null)
        {
            var so = new SerializedObject(rp);
            void SetInt(string n, int v) { var p = so.FindProperty(n); if (p != null) p.intValue = v; }
            void SetFloat(string n, float v) { var p = so.FindProperty(n); if (p != null) p.floatValue = v; }
            void SetBool(string n, bool v) { var p = so.FindProperty(n); if (p != null) p.boolValue = v; }
            SetInt("m_MSAA", 4);
            SetFloat("m_RenderScale", 1f);
            SetBool("m_SupportsHDR", true);
            SetFloat("m_ShadowDistance", 150f);
            SetInt("m_MainLightShadowmapResolution", 4096);
            SetInt("m_ShadowCascadeCount", 4);
            SetBool("m_SoftShadowsSupported", true);
            SetInt("m_SoftShadowQuality", 3);
            so.ApplyModifiedProperties();
            EditorUtility.SetDirty(rp);
            log.AppendLine($"URP asset '{rp.name}': MSAA 4x, shadows 150 m @ 4096, 4 cascades, soft shadows high");
        }

        foreach (var cam in Object.FindObjectsByType<Camera>(FindObjectsSortMode.None))
        {
            var data = cam.GetUniversalAdditionalCameraData();
            Undo.RecordObject(data, "Camera post");
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            data.antialiasingQuality = AntialiasingQuality.High;
            EditorUtility.SetDirty(data);
            log.AppendLine($"Camera '{cam.name}': post-processing + SMAA on");
        }

        foreach (var light in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
        {
            if (light.type != LightType.Directional) continue;
            Undo.RecordObject(light, "Sun shadows");
            if (light.shadows == LightShadows.None || light.shadows == LightShadows.Hard) light.shadows = LightShadows.Soft;
            EditorUtility.SetDirty(light);
        }

        bool hasGlobal = Object.FindObjectsByType<Volume>(FindObjectsSortMode.None).Any(v => v.isGlobal && v.sharedProfile != null);
        if (!hasGlobal)
        {
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, VolumeProfilePath);

                var tone = profile.Add<Tonemapping>(true);
                tone.mode.value = TonemappingMode.ACES;

                var bloom = profile.Add<Bloom>(true);
                bloom.threshold.value = 1.1f;
                bloom.intensity.value = 0.3f;
                bloom.scatter.value = 0.65f;

                var color = profile.Add<ColorAdjustments>(true);
                color.postExposure.value = 0.1f;
                color.contrast.value = 12f;
                color.saturation.value = 8f;

                var vignette = profile.Add<Vignette>(true);
                vignette.intensity.value = 0.2f;
                vignette.smoothness.value = 0.4f;

                foreach (var c in profile.components) AssetDatabase.AddObjectToAsset(c, profile);
                EditorUtility.SetDirty(profile);
            }

            var go = new GameObject("Global Volume");
            Undo.RegisterCreatedObjectUndo(go, "Global Volume");
            var vol = go.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.priority = 1;
            vol.sharedProfile = profile;
            log.AppendLine("Added 'Global Volume' (ACES tonemapping, bloom, colour, vignette)");
        }
    }

    [MenuItem("Tools/The Last Expedition/Rebuild Tree Colliders")]
    public static void RebuildColliders()
    {
        var log = new StringBuilder();
        var map = new Dictionary<string, GameObject>();
        foreach (string fbx in AssetDatabase.FindAssets("t:Model", new[] { TreeRoot })
                     .Select(AssetDatabase.GUIDToAssetPath)
                     .Where(p => p.EndsWith(".fbx", System.StringComparison.OrdinalIgnoreCase)).Distinct())
            map[fbx] = BuildColliderPrefab(fbx, log);
        FixTerrains(map, log);
        AssetDatabase.SaveAssets();
        foreach (var s in Enumerable.Range(0, EditorSceneManager.sceneCount).Select(EditorSceneManager.GetSceneAt))
            EditorSceneManager.MarkSceneDirty(s);
        Debug.Log("Tree colliders rebuilt.\n" + log);
    }

    static float Median(IEnumerable<float> values)
    {
        var v = values.OrderBy(x => x).ToList();
        return v.Count == 0 ? 0f : v[v.Count / 2];
    }

    // ------------------------------------------------------------------ util

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }
}

using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Turns the exported Poly Haven nature scans (Assets/Environment/NatureScans/&lt;asset&gt;: FBX with _LOD0.._LOD2 meshes,
/// PNG textures and a _manifest.json, made by NatureScans/BlenderExport_nature.py) into ready-to-paint prefabs:
///   trees   (island trees, jacaranda, quiver tree) = TreeObject: chop with the axe / machete, shakes, falls, drops logs + sticks
///   log     (dead tree trunk)                     = TreeObject that doesn't fall: chopped straight into logs
///   sticks  (dry branches)                        = BushObject giving Stick with F (or a tool hit), regrows
///   rocks   (boulder, mossy rock set)              = static mesh collider
///   rose bushes (othonna shrubs, recoloured + roses) = walk-through BushObject (F gives Fiber) that rustles (BushRustle)
/// Prefabs go to Assets/Environment/NatureScans/Prefabs. Paint them with the Placement Brush.
///
/// Blender re-export (example, run from the asset's folder in G:/Gmora-game Assets/New folder (2)):
///   blender -b island_tree_01_2k.blend/island_tree_01_2k.blend --python BlenderExport_nature.py -- "{json}"
///   GN trees: {"name":"island_tree_01","kind":"tree_gn","out":".../NatureScans/island_tree_01","density_inputs":["Input_9","Input_2"],
///              "scale_inputs":["Input_10","Input_15"],"scale_power":0.3,"lods":[{"density":0.5,"wood":6000},{"density":0.2,"wood":2000},{"density":0.07,"wood":700}]}
///   others:   {"name":"quiver_tree_02","kind":"tree","out":".../NatureScans/quiver_tree_02","targets":[7000,2500,800]}
/// </summary>
public static class NatureScanSetup
{
    const string Root = "Assets/Environment/NatureScans";
    const string PrefabDir = Root + "/Prefabs";

    [System.Serializable] class Trunk { public float radius, bottom, top; public float[] size; }
    [System.Serializable] class Part { public string name, fbx; public int[] lods; public Trunk trunk; }
    [System.Serializable] class Mat { public string name, @base, normal, mask; public bool alpha, foliage, petals; }
    [System.Serializable] class Manifest { public string name, kind; public Part[] parts; public Mat[] materials; }

    static readonly Dictionary<string, string> Nice = new Dictionary<string, string>
    {
        { "island_tree_01", "Island Tree" }, { "island_tree_02", "Island Tree" }, { "island_tree_03", "Low Island Tree" },
        { "jacaranda_tree", "Jacaranda Tree" }, { "quiver_tree_02", "Quiver Tree" }, { "dead_tree_trunk_02", "Dead Log" },
        { "dry_branches_medium_01", "Dry Branches" }, { "namaqualand_boulder_05", "Boulder" }, { "rock_moss_set_01", "Mossy Rock" },
        { "othonna_cerarioides", "Rose Bush" },
    };

    [MenuItem("Tools/The Last Expedition/Nature/Set Up Nature Scans (trees, rocks, plants)")]
    public static void SetupAll()
    {
        var manifests = new List<(Manifest m, string dir)>();
        foreach (string f in Directory.GetFiles(Root, "*_manifest.json", SearchOption.AllDirectories))
        {
            var m = JsonUtility.FromJson<Manifest>(File.ReadAllText(f));
            if (m != null && m.parts != null) manifests.Add((m, Path.GetDirectoryName(f).Replace('\\', '/')));
        }
        if (manifests.Count == 0) { Debug.LogWarning("NatureScanSetup: no *_manifest.json under " + Root); return; }

        var sticks = new List<GameObject>();
        for (int i = 1; i <= 6; i++)
        {
            var s = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Pickups/Prefabs/Pickup_Stick_{i}.prefab");
            if (s != null) sticks.Add(s);
        }

        Directory.CreateDirectory(PrefabDir);
        int made = 0;
        try
        {
            AssetDatabase.StartAssetEditing();
            foreach (var (m, dir) in manifests) SetupTextures(m, dir);
        }
        finally { AssetDatabase.StopAssetEditing(); }

        foreach (var (m, dir) in manifests)
        {
            EditorUtility.DisplayProgressBar("Nature scans", m.name, (float)made / manifests.Count);
            var mats = SetupMaterials(m, dir);
            foreach (Part p in m.parts)
            {
                SetupModel(dir + "/" + p.fbx, mats);
                if (MakePrefab(m, p, dir, mats, sticks)) made++;
            }
        }
        EditorUtility.ClearProgressBar();
        AssetDatabase.SaveAssets();
        Debug.Log($"NatureScanSetup: {made} prefabs in {PrefabDir}. Paint them with the Placement Brush, or Tools > The Last Expedition > Nature > Place Nature Scans In Open Scene.");
        var folder = AssetDatabase.LoadAssetAtPath<Object>(PrefabDir);
        if (folder != null) EditorGUIUtility.PingObject(folder);
    }

    // ---------------------------------------------------------------- textures / materials

    static bool BigTextures(Manifest m) => m.kind == "tree_gn" || m.name == "rock_moss_set_01";

    static void SetupTextures(Manifest m, string dir)
    {
        foreach (Mat mt in m.materials)
        {
            int size = mt.foliage || BigTextures(m) ? 2048 : 1024;
            Tex(dir, mt.@base, TextureImporterType.Default, true, size, mt.alpha);
            Tex(dir, mt.normal, TextureImporterType.NormalMap, false, size, false);
            Tex(dir, mt.mask, TextureImporterType.Default, false, size, false);
        }
    }

    static void Tex(string dir, string rel, TextureImporterType type, bool srgb, int size, bool cutout)
    {
        if (string.IsNullOrEmpty(rel)) return;
        string path = dir + "/" + rel;
        if (!(AssetImporter.GetAtPath(path) is TextureImporter ti)) { AssetDatabase.ImportAsset(path); ti = AssetImporter.GetAtPath(path) as TextureImporter; }
        if (ti == null) return;
        bool dirty = ti.textureType != type || ti.sRGBTexture != srgb || ti.maxTextureSize != size || ti.mipMapsPreserveCoverage != cutout;
        ti.textureType = type;
        ti.sRGBTexture = srgb;
        ti.maxTextureSize = size;
        ti.mipmapEnabled = true;
        ti.alphaSource = cutout ? TextureImporterAlphaSource.FromInput : (type == TextureImporterType.NormalMap ? TextureImporterAlphaSource.None : ti.alphaSource);
        ti.mipMapsPreserveCoverage = cutout;      // leaves don't thin out / vanish in the distance
        ti.alphaTestReferenceValue = 0.5f;
        ti.alphaIsTransparency = cutout;
        ti.textureCompression = TextureImporterCompression.Compressed;
        ti.anisoLevel = cutout ? 1 : 4;
        if (dirty) ti.SaveAndReimport();
    }

    static Dictionary<string, Material> SetupMaterials(Manifest m, string dir)
    {
        string matDir = dir + "/Materials";
        Directory.CreateDirectory(matDir);
        var result = new Dictionary<string, Material>();
        Shader lit = Shader.Find("Universal Render Pipeline/Lit");
        foreach (Mat mt in m.materials)
        {
            string path = $"{matDir}/{mt.name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) { mat = new Material(lit) { name = mt.name }; AssetDatabase.CreateAsset(mat, path); }
            mat.shader = lit;
            var baseTex = Load(dir, mt.@base);
            mat.SetTexture("_BaseMap", baseTex); mat.SetTexture("_MainTex", baseTex);
            mat.SetColor("_BaseColor", Color.white);
            var nrm = Load(dir, mt.normal);
            mat.SetTexture("_BumpMap", nrm); mat.SetFloat("_BumpScale", 1f);
            if (nrm != null) mat.EnableKeyword("_NORMALMAP"); else mat.DisableKeyword("_NORMALMAP");
            var mask = Load(dir, mt.mask);
            mat.SetTexture("_MetallicGlossMap", mask);
            mat.SetFloat("_Metallic", 0f);
            mat.SetFloat("_Smoothness", mask != null ? (mt.alpha ? 0.3f : 1f) : (mt.foliage ? 0.25f : 0.15f));   // with a map: map alpha x this (leaves: matte, no silvery sheen)
            mat.SetFloat("_SmoothnessTextureChannel", 0f);
            if (mask != null) mat.EnableKeyword("_METALLICSPECGLOSSMAP"); else mat.DisableKeyword("_METALLICSPECGLOSSMAP");
            mat.SetFloat("_Surface", 0f);
            if (mt.alpha)
            {
                mat.SetFloat("_AlphaClip", 1f); mat.SetFloat("_Cutoff", 0.5f); mat.EnableKeyword("_ALPHATEST_ON");
                mat.SetFloat("_Cull", (float)CullMode.Off);
                mat.SetOverrideTag("RenderType", "TransparentCutout");
                mat.renderQueue = (int)RenderQueue.AlphaTest;
                mat.doubleSidedGI = true;
            }
            else
            {
                mat.SetFloat("_AlphaClip", 0f); mat.DisableKeyword("_ALPHATEST_ON");
                mat.SetFloat("_Cull", (float)CullMode.Back);
                mat.SetOverrideTag("RenderType", "Opaque");
                mat.renderQueue = (int)RenderQueue.Geometry;
            }
            if (mt.petals)   // thin single-sided petals: show both sides
            {
                mat.SetFloat("_Cull", (float)CullMode.Off);
                mat.doubleSidedGI = true;
                mat.SetFloat("_Smoothness", 0.3f);
            }
            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);
            result[mt.name] = mat;
        }
        return result;
    }

    static Texture2D Load(string dir, string rel) => string.IsNullOrEmpty(rel) ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(dir + "/" + rel);

    static void SetupModel(string path, Dictionary<string, Material> mats)
    {
        if (!(AssetImporter.GetAtPath(path) is ModelImporter mi)) return;
        mi.globalScale = 1f;
        mi.useFileScale = true;
        mi.importNormals = ModelImporterNormals.Import;      // foliage cards carry soft "crown" normals
        mi.importTangents = ModelImporterTangents.CalculateMikk;
        mi.importAnimation = false;
        mi.animationType = ModelImporterAnimationType.None;
        mi.importCameras = false; mi.importLights = false;
        mi.isReadable = false;
        mi.meshCompression = ModelImporterMeshCompression.Off;
        mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
        foreach (var kv in mats) mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key), kv.Value);
        mi.SaveAndReimport();
    }

    // ---------------------------------------------------------------- prefabs

    static bool MakePrefab(Manifest m, Part p, string dir, Dictionary<string, Material> mats, List<GameObject> sticks)
    {
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(dir + "/" + p.fbx);
        if (model == null) { Debug.LogWarning("NatureScanSetup: missing " + dir + "/" + p.fbx); return false; }
        string path = $"{PrefabDir}/{p.name}.prefab";
        bool exists = AssetDatabase.LoadAssetAtPath<GameObject>(path) != null;
        GameObject root = exists ? PrefabUtility.LoadPrefabContents(path) : new GameObject(p.name);
        for (int i = root.transform.childCount - 1; i >= 0; i--) Object.DestroyImmediate(root.transform.GetChild(i).gameObject);
        foreach (Collider c in root.GetComponents<Collider>()) Object.DestroyImmediate(c);

        // Model: the FBX unpacked, its LOD0..LODn renderers go into one LODGroup on the root.
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(model);
        PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        inst.name = "Model";
        inst.transform.SetParent(root.transform, false);
        inst.transform.SetAsFirstSibling();
        if (inst.TryGetComponent(out LODGroup own)) Object.DestroyImmediate(own);
        var byLod = new SortedDictionary<int, List<Renderer>>();
        foreach (Renderer r in inst.GetComponentsInChildren<Renderer>(true))
        {
            int lod = 0;   // "<part>_LOD1" (Blender may add ".001")
            int k = r.name.LastIndexOf("_LOD");
            if (k >= 0)
            {
                int e = k + 4;
                while (e < r.name.Length && char.IsDigit(r.name[e])) e++;
                int.TryParse(r.name.Substring(k + 4, e - k - 4), out lod);
            }
            if (!byLod.TryGetValue(lod, out var list)) byLod[lod] = list = new List<Renderer>();
            list.Add(r);
            // remap safety net: any material left unmapped gets the asset's material of the same name
            Material[] ms = r.sharedMaterials;
            for (int i = 0; i < ms.Length; i++)
                if (ms[i] != null && mats.TryGetValue(ms[i].name.Replace(" (Instance)", ""), out Material good)) ms[i] = good;
            r.sharedMaterials = ms;
        }
        float[] heights = LodHeights(m.kind, byLod.Count);
        bool farShadows = m.kind == "tree_gn" || m.kind == "tree" || m.kind == "rock";
        var lods = new List<LOD>();
        int li = 0;
        foreach (var kv in byLod)
        {
            foreach (Renderer r in kv.Value)
            {
                r.shadowCastingMode = li == 0 || farShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
                if (m.kind == "sticks" || m.kind == "plant") r.shadowCastingMode = li == 0 ? ShadowCastingMode.On : ShadowCastingMode.Off;
            }
            lods.Add(new LOD(heights[Mathf.Min(li, heights.Length - 1)], kv.Value.ToArray()));
            li++;
        }
        var group = root.TryGetComponent(out LODGroup g) ? g : root.AddComponent<LODGroup>();
        group.fadeMode = LODFadeMode.None;
        group.SetLODs(lods.ToArray());
        group.RecalculateBounds();

        Bounds b = BoundsOf(inst, root.transform);
        string nice = Nice.TryGetValue(m.name, out string n) ? n : m.name;
        float h = p.trunk != null ? p.trunk.top - Mathf.Min(0f, p.trunk.bottom) : b.size.y;
        float spread = Mathf.Max(b.size.x, b.size.z);

        // Remove scripts from an earlier run that no longer fit this kind.
        foreach (WorldObject w in root.GetComponents<WorldObject>()) Object.DestroyImmediate(w);
        foreach (Rigidbody rb in root.GetComponents<Rigidbody>()) Object.DestroyImmediate(rb);
        if (m.kind != "plant" && root.TryGetComponent(out BushRustle oldRustle)) Object.DestroyImmediate(oldRustle);

        switch (m.kind)
        {
            case "tree_gn":
            case "tree":
            {
                var cap = root.AddComponent<CapsuleCollider>();
                cap.radius = Mathf.Clamp(p.trunk != null ? p.trunk.radius : 0.25f, 0.12f, 1.2f);
                cap.height = Mathf.Max(b.max.y, cap.radius * 2f);
                cap.center = new Vector3(0f, cap.height * 0.5f, 0f);
                var t = root.AddComponent<TreeObject>();
                CallReset(t);
                t.displayName = nice;
                t.description = h > 8f ? "A huge old tree. It takes a lot of chopping, but gives plenty of wood."
                                       : "A tree. Chop it with an axe or a machete for wood and sticks.";
                t.breakable = true;
                t.hitsToBreak = Mathf.Clamp(Mathf.RoundToInt(h * 1.2f), 3, 14);
                t.woodItem = "Wood";
                t.woodAmount = h < 2f ? new Vector2Int(1, 2) : h < 4f ? new Vector2Int(2, 4) : h < 8f ? new Vector2Int(4, 6) : new Vector2Int(8, 12);
                t.fallWhenChopped = true;
                t.fallMass = Mathf.Clamp(45f * h, 60f, 1500f);
                t.timeOnGround = h > 8f ? 2f : 1f;
                t.spawnOnBreak = sticks.ToArray();
                t.spawnCount = h < 2f ? new Vector2Int(1, 2) : h < 8f ? new Vector2Int(2, 4) : new Vector2Int(4, 7);
                t.spawnScatter = Mathf.Clamp(spread * 0.25f, 0.4f, 3f);
                t.hitShakeAngle = h > 8f ? 0.8f : 2f;
                t.paintSpacing = Mathf.Max(2.5f, spread * 0.6f);
                t.paintScaleRange = h > 8f ? new Vector2(0.8f, 1.1f) : new Vector2(0.85f, 1.2f);
                t.paintRandomTilt = 3f;
                t.paintAlignToSurface = false;
                t.paintSinkDepth = 0.1f;
                break;
            }
            case "log":
            {
                var box = root.AddComponent<BoxCollider>();
                box.center = b.center; box.size = b.size * 0.92f;
                var t = root.AddComponent<TreeObject>();
                CallReset(t);
                t.displayName = nice;
                t.description = "An old fallen trunk. Chop it into logs.";
                t.breakable = true;
                t.hitsToBreak = 4;
                t.fallWhenChopped = false;          // already lying down: chopped straight into logs
                t.woodItem = "Wood";
                t.woodAmount = new Vector2Int(2, 3);
                t.spawnOnBreak = sticks.ToArray();
                t.spawnCount = new Vector2Int(1, 2);
                t.hitShakeAngle = 0.5f;
                t.paintSpacing = Mathf.Max(3f, spread * 0.8f);
                t.paintAlignToSurface = true;       // lies along the slope
                t.paintRandomTilt = 0f;
                t.paintSinkDepth = 0.05f;
                break;
            }
            case "sticks":
            {
                var box = root.AddComponent<BoxCollider>();
                box.isTrigger = true;               // walk over it, F still finds it
                box.center = b.center; box.size = new Vector3(Mathf.Max(0.4f, b.size.x), Mathf.Max(0.4f, b.size.y), Mathf.Max(0.4f, b.size.z));
                var bush = root.AddComponent<BushObject>();
                CallReset(bush);
                bush.displayName = nice;
                bush.description = "Dry fallen branches. Pick them up for sticks.";
                bush.useSharedSettings = false;
                bush.fiberItem = "Stick";
                bush.fibersPerGather = new Vector2Int(1, 3);
                bush.gathers = 1;
                bush.handOnly = false;
                bush.vanishWhenPickedClean = true;
                bush.regrowSeconds = 600f;
                bush.hitShakeAngle = 3f;
                bush.paintSpacing = 1.5f;
                bush.paintAlignToSurface = true;
                bush.paintRandomTilt = 0f;
                bush.paintSinkDepth = 0f;
                break;
            }
            case "rock":
            {
                // Static mesh collider from the middle LOD (close enough to the shape, ~3x lighter than LOD0).
                Renderer mid = byLod.TryGetValue(1, out var l1) ? l1[0] : inst.GetComponentInChildren<Renderer>();
                var mf = mid != null ? mid.GetComponent<MeshFilter>() : null;
                if (mf != null && mf.sharedMesh != null)
                {
                    var col = new GameObject("Collider");
                    col.transform.SetParent(root.transform, false);
                    col.transform.SetPositionAndRotation(mid.transform.position, mid.transform.rotation);
                    col.transform.localScale = mid.transform.lossyScale;
                    col.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
                }
                break;
            }
            default: // plant = rose bush: walk through it, it rustles, F (or a tool) gathers Fiber
            {
                // "Sway" pivots at the bottom centre, so BushRustle leans it from the ground up (like the Rose Bush).
                var sway = new GameObject("Sway");
                sway.transform.SetParent(root.transform, false);
                sway.transform.SetAsFirstSibling();
                inst.transform.SetParent(sway.transform, false);
                group.RecalculateBounds();

                var box = root.AddComponent<BoxCollider>();   // a trigger: walk through it, F still finds it
                box.isTrigger = true;
                box.center = new Vector3(0f, b.size.y * 0.45f, 0f);
                box.size = new Vector3(Mathf.Max(0.4f, b.size.x * 0.7f), b.size.y * 0.9f, Mathf.Max(0.4f, b.size.z * 0.7f));

                var bush = root.AddComponent<BushObject>();
                CallReset(bush);
                bush.displayName = nice;
                bush.description = "A wild rose bush. Its tough stems can be stripped into fiber.";
                bush.useSharedSettings = false;
                bush.fiberItem = "Fiber";
                bush.fibersPerGather = new Vector2Int(1, 2);
                bush.gathers = b.size.y > 1.5f ? 3 : b.size.y > 0.8f ? 2 : 1;
                bush.regrowSeconds = 300f;
                bush.vanishWhenPickedClean = false;      // stays, just thinner, like a picked bush
                bush.pickedCleanScale = 0.8f;
                bush.handOnly = false;
                bush.breakable = false;
                bush.hitShakeAngle = 6f;
                bush.hitShakeDuration = 0.3f;
                bush.paintSpacing = Mathf.Max(1f, spread * 0.8f);
                bush.paintAlignToSurface = false;
                bush.paintRandomTilt = 4f;
                bush.paintSinkDepth = 0.03f;

                var rustle = root.TryGetComponent(out BushRustle br) ? br : root.AddComponent<BushRustle>();
                rustle.radius = 0f;   // from its size
                rustle.pushStrength = 80f;
                rustle.maxLean = 12f;
                break;
            }
        }

        PrefabUtility.SaveAsPrefabAsset(root, path);
        if (exists) PrefabUtility.UnloadPrefabContents(root); else Object.DestroyImmediate(root);
        return true;
    }

    static float[] LodHeights(string kind, int count)
    {
        switch (kind)
        {
            case "tree_gn": case "tree": return new[] { 0.35f, 0.12f, 0.02f };
            case "log": return new[] { 0.3f, 0.1f, 0.02f };
            case "rock": return new[] { 0.3f, 0.1f, 0.012f };
            case "sticks": return new[] { 0.12f, 0.03f };
            default: return new[] { 0.3f, 0.1f, 0.03f };
        }
    }

    static void CallReset(Object o) =>
        o.GetType().GetMethod("Reset", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)?.Invoke(o, null);

    static Bounds BoundsOf(GameObject g, Transform space)
    {
        bool first = true; Bounds b = new Bounds();
        foreach (Renderer r in g.GetComponentsInChildren<Renderer>(true))
        {
            Bounds wb = r.bounds;
            Vector3 c = space.InverseTransformPoint(wb.center);
            var lb = new Bounds(c, wb.size);
            if (first) { b = lb; first = false; } else b.Encapsulate(lb);
        }
        return b;
    }

    // ---------------------------------------------------------------- test placement

    [MenuItem("Tools/The Last Expedition/Nature/Place Nature Scans In Open Scene")]
    static void PlaceInScene()
    {
        var prefabs = new List<GameObject>();
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { PrefabDir }))
            prefabs.Add(AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid)));
        if (prefabs.Count == 0) { Debug.LogWarning("NatureScanSetup: run Set Up Nature Scans first."); return; }

        Transform player = Object.FindAnyObjectByType<Cube_Player_Movement>()?.transform;
        Vector3 origin = player != null ? player.position : Vector3.zero;
        Vector3 fwd = player != null ? Vector3.ProjectOnPlane(player.forward, Vector3.up).normalized : Vector3.forward;
        if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
        Vector3 right = Vector3.Cross(Vector3.up, fwd);

        var parent = new GameObject("Nature Scans (test row)");
        Undo.RegisterCreatedObjectUndo(parent, "Place Nature Scans");
        float x = 0f;
        var widths = new List<float>();
        foreach (var pf in prefabs) widths.Add(Mathf.Clamp(pf.GetComponent<LODGroup>() is LODGroup lg ? lg.size : 3f, 2f, 22f));
        float total = 0f; foreach (float w in widths) total += w + 1.5f;
        x = -total * 0.5f;
        for (int i = 0; i < prefabs.Count; i++)
        {
            x += widths[i] * 0.5f;
            Vector3 p = origin + fwd * 14f + right * x;
            if (Physics.Raycast(p + Vector3.up * 80f, Vector3.down, out RaycastHit hit, 300f, ~0, QueryTriggerInteraction.Ignore)) p.y = hit.point.y;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefabs[i], parent.scene);
            go.transform.SetParent(parent.transform, true);
            go.transform.SetPositionAndRotation(p, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
            x += widths[i] * 0.5f + 1.5f;
        }
        EditorSceneManager.MarkSceneDirty(parent.scene);
        Selection.activeGameObject = parent;
        Debug.Log($"NatureScanSetup: placed {prefabs.Count} nature prefabs in a row in front of the player (save the scene, or delete the row).");
    }
}

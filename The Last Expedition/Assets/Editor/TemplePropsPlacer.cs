using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Dresses the temple with props: wall torches, skeletons, vases, rubble, a treasure chest, candles and old weapons.
///
///  Tools > Temple > Props > 1. Build Prop Prefabs
///      Turns the downloaded models in Assets/Temple_Assets/Props into URP prefabs (Assets/PREFABS/Game Items):
///      Poly Haven models get URP Lit materials and real-world size, the KayKit skeletons are frozen in a pose
///      (slumped against a wall, sitting, lying dead) and baked to static meshes, and a wall torch is built from the
///      project's FireTorch model + its flame + a flickering light.
///  Tools > Temple > Props > 2. Decorate Temple
///      Finds the tunnels and rooms of the temple in the open scene, raycasts for floors and walls, and places the
///      prefabs under one object, "Temple Props (generated)". Running it again replaces that object (same layout,
///      the random seed is fixed). Doors, gates, levers, key slots, pressure plates and traps are kept clear.
///  Tools > Temple > Props > Remove Generated Props
///
/// Prop sources (both CC0): Poly Haven (polyhaven.com) and KayKit Character Pack: Skeletons by Kay Lousberg.
/// </summary>
[InitializeOnLoad]
public static class TemplePropsPlacer
{
    const string PropsDir = "Assets/Temple_Assets/Props";
    const string PolyDir = PropsDir + "/PolyHaven";
    const string KayKitDir = PropsDir + "/KayKit_Skeletons";
    const string PrefabDir = "Assets/PREFABS/Game Items";
    const string MatDir = PropsDir + "/Materials";
    const string BakedDir = PropsDir + "/BakedMeshes";
    const string TorchFbx = "Assets/3d-mesh/FireTorch/FireTorch.fbx";
    const string TorchMat = "Assets/3d-mesh/FireTorch/M_FireTorch.mat";
    const string TorchToolPrefab = "Assets/PREFABS/WorldObjects/FireTorch_Tool.prefab";
    const string RootName = "Temple Props (generated)";
    const int Seed = 1337;

    // real-world largest dimension in metres (from polyhaven.com) and whether the prop gets a collider
    static readonly (string id, float size, bool collider)[] PolyHavenProps =
    {
        ("antique_ceramic_vase_01", 0.44f, true),
        ("ceramic_vase_01", 0.40f, true),
        ("ceramic_vase_03", 0.41f, true),
        ("treasure_chest", 0.96f, true),
        ("wooden_candlestick", 0.22f, false),
        ("kite_shield", 1.39f, false),
        ("antique_estoc", 1.49f, false),
        ("namaqualand_stones_01", 1.02f, false),
        ("rock_07", 0.32f, true),
    };

    static readonly string[] SkeletonModels = { "Skeleton_Minion", "Skeleton_Warrior", "Skeleton_Rogue" };
    static readonly string[] WallPoses = { "Skeletons_Inactive_Floor_Pose", "Sit_Floor_Pose" };
    static readonly string[] FloorPoses = { "Death_A_Pose", "Death_B_Pose", "Death_C_Pose", "Lie_Pose" };
    static readonly string[] SkeletonWeapons = { "Skeleton_Blade", "Skeleton_Axe", "Skeleton_Shield_Small_A", "Skeleton_Shield_Large_B", "Skeleton_Arrow_Broken" };

    // anything whose name (or a parent's name) contains one of these is kept clear of props
    static readonly string[] AvoidWords = { "door", "gate", "lever", "key", "plate", "trap", "arrow", "hole", "spike", "fire", "lion", "slot", "stair", "handle" };

    static readonly StringBuilder Log = new StringBuilder();
    static readonly Dictionary<string, int> Diags = new Dictionary<string, int>();
    static void Diag(string key) { Diags.TryGetValue(key, out int n); Diags[key] = n + 1; }

    // ======================================================================================== command file hook
    // Lets the tool be run without clicking menus: write "build", "decorate", "all", "clear" or "save" into
    // Temp/TempleProps/cmd.txt; the result is written to Temp/TempleProps/log.txt.
    const string CmdFile = "Temp/TempleProps/cmd.txt";
    const string LogFile = "Temp/TempleProps/log.txt";
    static double _nextPoll;

    static TemplePropsPlacer()
    {
        EditorApplication.update += Poll;
    }

    static void Poll()
    {
        if (EditorApplication.timeSinceStartup < _nextPoll) return;
        _nextPoll = EditorApplication.timeSinceStartup + 1.0;
        if (!File.Exists(CmdFile) || EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
        string cmd = File.ReadAllText(CmdFile).Trim().ToLowerInvariant();
        File.Delete(CmdFile);
        Log.Clear();
        try
        {
            if (cmd == "build" || cmd == "all") BuildPrefabs();
            if (cmd == "decorate" || cmd == "all") Decorate();
            if (cmd == "clear") RemoveGenerated();
            if (cmd == "save") { EditorSceneManager.SaveOpenScenes(); Note("Saved open scenes."); }
            if (cmd.StartsWith("look ")) Look(cmd.Split(' '));
            if (cmd == "shots") Shots();
            if (cmd == "noskeletons") RemoveSkeletons();
        }
        catch (System.Exception e) { Note("EXCEPTION: " + e); }
        Directory.CreateDirectory(Path.GetDirectoryName(LogFile));
        File.WriteAllText(LogFile, Log.ToString());
    }

    // "look skeletons 3" / "look torches 0": points the Scene view at that generated prop
    static void Look(string[] a)
    {
        var root = EditorSceneManager.GetActiveScene().GetRootGameObjects().FirstOrDefault(g => g.name == RootName);
        string group = a.Length > 1 && a[1].StartsWith("t") ? "Wall Torches" : a.Length > 1 && a[1].StartsWith("d") ? "Details" : "Skeletons";
        var parent = root != null ? root.transform.Find(group) : null;
        int i = a.Length > 2 && int.TryParse(a[2], out var n) ? n : 0;
        var sv = SceneView.lastActiveSceneView;
        if (parent == null || i >= parent.childCount || sv == null) { Note("look: nothing to show"); return; }
        var t = parent.GetChild(i);
        Selection.activeGameObject = t.gameObject;
        var fwd = group == "Wall Torches" ? t.forward : (t.forward + Vector3.up * 0.2f).normalized;
        var pos = t.position + Vector3.up * 1.0f;
        sv.LookAt(pos, Quaternion.LookRotation(-fwd + Vector3.down * 0.35f), 3.5f);
        sv.Repaint();
        Note($"look: {t.name} at {t.position}");
    }

    // "shots": renders close-ups of a few generated props to Temp/TempleProps/shot_*.png (for checking the layout)
    static void Shots()
    {
        var root = EditorSceneManager.GetActiveScene().GetRootGameObjects().FirstOrDefault(g => g.name == RootName);
        if (root == null) { Note("shots: no generated props"); return; }
        var list = new List<(Transform t, string kind)>();
        void Add(string group, string kind, params int[] idx)
        {
            var p = root.transform.Find(group);
            if (p == null) return;
            foreach (int i in idx) if (i < p.childCount) list.Add((p.GetChild(i), kind));
        }
        Add("Wall Torches", "torch", 0, 20, 40);
        Add("Skeletons", "skeleton", 0, 1, 2, 3, 6, 10, 15, 20);
        var details = root.transform.Find("Details");
        if (details != null)
        {
            var chest = details.Cast<Transform>().FirstOrDefault(t => t.name.Contains("treasure_chest"));
            if (chest != null) list.Add((chest, "skeleton"));
            var vase = details.Cast<Transform>().FirstOrDefault(t => t.name.Contains("vase"));
            if (vase != null) list.Add((vase, "small"));
        }
        var camGo = new GameObject("TempShotCam") { hideFlags = HideFlags.HideAndDontSave };
        var cam = camGo.AddComponent<Camera>();
        cam.fieldOfView = 60f; cam.nearClipPlane = 0.05f; cam.farClipPlane = 300f;
        var rt = new RenderTexture(960, 540, 24);
        cam.targetTexture = rt;
        var tex = new Texture2D(960, 540, TextureFormat.RGB24, false);
        int n = 0;
        foreach (var (t, kind) in list)
        {
            var fwd = Flat(t.forward).normalized;
            if (fwd.sqrMagnitude < 0.5f) fwd = Vector3.forward;
            Vector3 target = t.position + Vector3.up * (kind == "torch" ? -0.1f : kind == "small" ? 0.2f : 0.5f);
            float dist = kind == "torch" ? 2.6f : kind == "small" ? 1.6f : 3.0f;
            var dir = (Quaternion.Euler(0, 25f, 0) * fwd).normalized;
            camGo.transform.position = target + dir * dist + Vector3.up * (kind == "torch" ? 0.2f : 1.0f);
            camGo.transform.LookAt(target);
            cam.Render();
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, 960, 540), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            string file = $"Temp/TempleProps/shot_{n:00}_{t.name}.png";
            File.WriteAllBytes(file, tex.EncodeToPNG());
            Note("shot: " + file);
            n++;
        }
        cam.targetTexture = null;
        Object.DestroyImmediate(rt);
        Object.DestroyImmediate(tex);
        Object.DestroyImmediate(camGo);
    }

    static void Note(string s)
    {
        Log.AppendLine(s);
        Debug.Log("[Temple Props] " + s);
    }

    // ======================================================================================== 1. prefabs
    [MenuItem("Tools/Temple/Props/1. Build Prop Prefabs")]
    public static void BuildPrefabs()
    {
        foreach (var d in new[] { PrefabDir, MatDir, BakedDir }) EnsureFolder(d);
        FixImports();

        int made = 0;
        foreach (var p in PolyHavenProps) if (BuildPolyHaven(p.id, p.size, p.collider)) made++;

        var boneMat = MakeLit("Temple_SkeletonBone", LoadTex(KayKitDir + "/skeleton_texture_aged.png"), null, null,
            Color.white, 0.12f, 0f);
        foreach (var model in SkeletonModels)
        {
            float scale = SkeletonScale(model);
            foreach (var pose in WallPoses.Concat(FloorPoses))
                if (BuildSkeleton(model, pose, scale, boneMat)) made++;
        }
        float weaponScale = SkeletonScale(SkeletonModels[0]);
        foreach (var w in SkeletonWeapons) if (BuildSkeletonWeapon(w, weaponScale, boneMat)) made++;

        if (BuildWallTorch()) made++;

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Note($"Built {made} prop prefab(s) in {PrefabDir}.");
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }

    static void FixImports()
    {
        foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { PropsDir }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (!(AssetImporter.GetAtPath(path) is TextureImporter ti)) continue;
            bool changed = false;
            if (path.Contains("_Normal") && ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; changed = true; }
            if (path.Contains("_MetallicSmoothness") && ti.sRGBTexture) { ti.sRGBTexture = false; changed = true; }
            if (ti.maxTextureSize > 1024) { ti.maxTextureSize = 1024; changed = true; }
            if (changed) ti.SaveAndReimport();
        }
        foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { KayKitDir }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (!(AssetImporter.GetAtPath(path) is ModelImporter mi)) continue;
            bool changed = false;
            if (mi.animationType != ModelImporterAnimationType.Generic) { mi.animationType = ModelImporterAnimationType.Generic; changed = true; }
            if (mi.materialImportMode != ModelImporterMaterialImportMode.None) { mi.materialImportMode = ModelImporterMaterialImportMode.None; changed = true; }
            if (changed) mi.SaveAndReimport();
        }
    }

    static Texture2D LoadTex(string path) => string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(path);

    static Material MakeLit(string name, Texture2D baseMap, Texture2D normal, Texture2D metalSmooth, Color tint, float smoothness, float metallic)
    {
        string path = MatDir + "/" + name + ".mat";
        var shader = Shader.Find("Universal Render Pipeline/Lit");
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
        else m.shader = shader;
        m.SetTexture("_BaseMap", baseMap);
        m.SetColor("_BaseColor", tint);
        m.mainTexture = baseMap;
        if (normal != null) { m.SetTexture("_BumpMap", normal); m.SetFloat("_BumpScale", 1f); m.EnableKeyword("_NORMALMAP"); }
        else { m.SetTexture("_BumpMap", null); m.DisableKeyword("_NORMALMAP"); }
        if (metalSmooth != null)
        {
            m.SetTexture("_MetallicGlossMap", metalSmooth);
            m.EnableKeyword("_METALLICSPECGLOSSMAP");
            m.SetFloat("_SmoothnessTextureChannel", 0f);
            m.SetFloat("_Smoothness", 1f);
            m.SetFloat("_Metallic", 1f);
        }
        else
        {
            m.SetTexture("_MetallicGlossMap", null);
            m.DisableKeyword("_METALLICSPECGLOSSMAP");
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_Metallic", metallic);
        }
        EditorUtility.SetDirty(m);
        return m;
    }

    static Bounds WorldBounds(GameObject g)
    {
        bool any = false;
        var b = new Bounds(g.transform.position, Vector3.zero);
        foreach (var r in g.GetComponentsInChildren<Renderer>())
        {
            if (r is ParticleSystemRenderer) continue;
            if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
        }
        return b;
    }

    // wraps "content" in a new root whose pivot is at the bottom centre of the content
    static GameObject Grounded(string name, GameObject content)
    {
        var root = new GameObject(name);
        content.transform.SetParent(root.transform, true);
        var b = WorldBounds(content);
        content.transform.position -= new Vector3(b.center.x, b.min.y, b.center.z);
        return root;
    }

    static void AddBoxCollider(GameObject root)
    {
        var b = WorldBounds(root);
        var bc = root.AddComponent<BoxCollider>();
        bc.center = root.transform.InverseTransformPoint(b.center);
        bc.size = b.size;
    }

    static bool SavePrefab(GameObject root, string name)
    {
        string path = PrefabDir + "/" + name + ".prefab";
        PrefabUtility.SaveAsPrefabAsset(root, path, out bool ok);
        Object.DestroyImmediate(root);
        if (!ok) Note("Could not save " + path);
        return ok;
    }

    static bool BuildPolyHaven(string id, float realSize, bool collider)
    {
        string dir = PolyDir + "/" + id;
        string fbx = AssetDatabase.FindAssets("t:Model", new[] { dir }).Select(AssetDatabase.GUIDToAssetPath).FirstOrDefault();
        var model = fbx != null ? AssetDatabase.LoadAssetAtPath<GameObject>(fbx) : null;
        if (model == null) { Note("Missing model for " + id); return false; }

        // one URP material per texture set (most models have one, the kite shield has two)
        var sets = AssetDatabase.FindAssets("_BaseColor t:Texture2D", new[] { dir + "/textures" })
            .Select(AssetDatabase.GUIDToAssetPath)
            .Where(p => Path.GetFileNameWithoutExtension(p).EndsWith("_BaseColor"))
            .ToDictionary(p => Path.GetFileNameWithoutExtension(p).Replace("_BaseColor", ""), p => p);
        var mats = new Dictionary<string, Material>();
        foreach (var kv in sets)
        {
            string texDir = dir + "/textures/" + kv.Key;
            var normal = AssetDatabase.FindAssets(kv.Key + "_Normal t:Texture2D", new[] { dir + "/textures" }).Select(AssetDatabase.GUIDToAssetPath).FirstOrDefault();
            mats[kv.Key] = MakeLit(kv.Key, LoadTex(kv.Value), LoadTex(normal), LoadTex(texDir + "_MetallicSmoothness.png"), Color.white, 0.4f, 0f);
        }
        if (mats.Count == 0) { Note("No textures for " + id); return false; }

        var inst = (GameObject)Object.Instantiate(model);
        inst.name = id;
        foreach (var r in inst.GetComponentsInChildren<Renderer>())
        {
            var slots = r.sharedMaterials;
            for (int i = 0; i < slots.Length; i++)
            {
                string slot = slots[i] != null ? slots[i].name.ToLowerInvariant() : "";
                var best = mats.Keys.Where(k => slot.Contains(k.ToLowerInvariant()) || k.ToLowerInvariant().Contains(slot) && slot.Length > 2)
                    .OrderByDescending(k => k.Length).FirstOrDefault()
                    ?? mats.Keys.FirstOrDefault(k => k.Split('_').Any(w => w.Length > 3 && slot.Contains(w)))
                    ?? mats.Keys.First();
                slots[i] = mats[best];
            }
            r.sharedMaterials = slots;
        }
        var b = WorldBounds(inst);
        float max = Mathf.Max(b.size.x, b.size.y, b.size.z);
        if (max > 1e-4f) inst.transform.localScale *= realSize / max;
        var root = Grounded("PH_" + id, inst);
        if (collider) AddBoxCollider(root);
        return SavePrefab(root, "PH_" + id);
    }

    static string KayKitPath(string model) => KayKitDir + "/" + model + ".fbx";

    static AnimationClip FindClip(string fbx, string name) =>
        AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<AnimationClip>()
            .Where(c => !c.name.StartsWith("__preview__"))
            .FirstOrDefault(c => c.name == name || c.name.EndsWith("|" + name) || c.name.EndsWith(name));

    // scale that makes the standing skeleton about 1.75 m tall
    static float SkeletonScale(string model)
    {
        string fbx = KayKitPath(model);
        var src = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
        if (src == null) return 1f;
        var inst = (GameObject)Object.Instantiate(src);
        var clip = FindClip(fbx, "Unarmed_Pose") ?? FindClip(fbx, "Idle");
        if (clip != null) clip.SampleAnimation(inst, 0f);
        var baked = BakeToStatic(inst, null, null);
        float h = WorldBounds(baked).size.y;
        Object.DestroyImmediate(baked);
        Object.DestroyImmediate(inst);
        // the warrior's helmet and the rogue's hood add height, so their bodies would come out too small
        float target = model.Contains("Warrior") ? 2.0f : model.Contains("Rogue") ? 1.85f : 1.75f;
        Note($"{model}: standing height in the file {h:0.00} m, scaled to {target:0.00} m.");
        return h > 0.05f ? target / h : 1f;
    }

    // copies every renderer of "inst" (skinned ones baked in their current pose) into a new static object
    static GameObject BakeToStatic(GameObject inst, Material mat, string meshAssetPrefix)
    {
        var outRoot = new GameObject(inst.name + " (static)");
        int n = 0;
        foreach (var r in inst.GetComponentsInChildren<Renderer>())
        {
            Mesh mesh;
            Vector3 scale = Vector3.one;
            if (r is SkinnedMeshRenderer smr)
            {
                mesh = new Mesh { name = inst.name + "_" + n };
                smr.BakeMesh(mesh, false);
                mesh.RecalculateBounds();
            }
            else
            {
                var mf = r.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                mesh = mf.sharedMesh;
                scale = r.transform.lossyScale;
            }
            if (meshAssetPrefix != null && r is SkinnedMeshRenderer)
            {
                string path = BakedDir + "/" + meshAssetPrefix + "_" + n + ".asset";
                if (AssetDatabase.LoadAssetAtPath<Mesh>(path) != null) AssetDatabase.DeleteAsset(path);
                AssetDatabase.CreateAsset(mesh, path);
            }
            var part = new GameObject(r.name);
            part.transform.SetParent(outRoot.transform, false);
            part.transform.SetPositionAndRotation(r.transform.position, r.transform.rotation);
            part.transform.localScale = scale;
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = part.AddComponent<MeshRenderer>();
            var slots = r.sharedMaterials;
            if (mat != null) slots = Enumerable.Repeat(mat, Mathf.Max(1, mesh.subMeshCount)).ToArray();
            mr.sharedMaterials = slots;
            n++;
        }
        return outRoot;
    }

    static bool BuildSkeleton(string model, string pose, float scale, Material mat)
    {
        string fbx = KayKitPath(model);
        var src = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
        var clip = src != null ? FindClip(fbx, pose) : null;
        if (clip == null) { Note($"Missing {model} or its pose {pose}"); return false; }
        var inst = (GameObject)Object.Instantiate(src);
        inst.name = model;
        clip.SampleAnimation(inst, 0f);
        string name = "SK_" + model.Replace("Skeleton_", "") + "_" + pose.Replace("_Pose", "").Replace("Skeletons_", "");
        var baked = BakeToStatic(inst, mat, name);
        Object.DestroyImmediate(inst);
        baked.transform.localScale = Vector3.one * scale;
        return SavePrefab(Grounded(name, baked), name);
    }

    static bool BuildSkeletonWeapon(string model, float scale, Material mat)
    {
        var src = AssetDatabase.LoadAssetAtPath<GameObject>(KayKitPath(model));
        if (src == null) { Note("Missing " + model); return false; }
        var inst = (GameObject)Object.Instantiate(src);
        foreach (var r in inst.GetComponentsInChildren<Renderer>())
            r.sharedMaterials = Enumerable.Repeat(mat, r.sharedMaterials.Length).ToArray();
        inst.transform.localScale *= scale;
        // lay it flat: shortest side up, longest side along Z
        var b = WorldBounds(inst);
        var size = b.size;
        int shortAxis = size.x <= size.y && size.x <= size.z ? 0 : size.y <= size.z ? 1 : 2;
        if (shortAxis == 0) inst.transform.rotation = Quaternion.Euler(0, 0, 90) * inst.transform.rotation;
        else if (shortAxis == 2) inst.transform.rotation = Quaternion.Euler(90, 0, 0) * inst.transform.rotation;
        string name = "SKW_" + model.Replace("Skeleton_", "");
        return SavePrefab(Grounded(name, inst), name);
    }

    // a torch in an iron wall bracket. Pivot = on the wall surface; +Z points out of the wall.
    static bool BuildWallTorch()
    {
        var torchModel = AssetDatabase.LoadAssetAtPath<GameObject>(TorchFbx);
        if (torchModel == null) { Note("Missing " + TorchFbx); return false; }
        var iron = MakeLit("Temple_TorchIron", null, null, null, new Color(0.10f, 0.095f, 0.09f), 0.35f, 0.8f);
        var root = new GameObject("Temple_WallTorch");

        void Part(PrimitiveType t, string n, Vector3 pos, Vector3 scale, Vector3 euler)
        {
            var p = GameObject.CreatePrimitive(t);
            Object.DestroyImmediate(p.GetComponent<Collider>());
            p.name = n;
            p.transform.SetParent(root.transform, false);
            p.transform.localPosition = pos;
            p.transform.localScale = scale;
            p.transform.localEulerAngles = euler;
            p.GetComponent<MeshRenderer>().sharedMaterial = iron;
        }

        const float tilt = 18f;
        var ring = new Vector3(0f, 0f, 0.20f);
        Part(PrimitiveType.Cube, "Wall Plate", new Vector3(0f, -0.06f, 0.012f), new Vector3(0.14f, 0.30f, 0.024f), Vector3.zero);
        Part(PrimitiveType.Cube, "Arm", new Vector3(0f, -0.10f, 0.10f), new Vector3(0.03f, 0.03f, 0.22f), new Vector3(-28f, 0f, 0f));
        Part(PrimitiveType.Cylinder, "Ring", ring, new Vector3(0.085f, 0.018f, 0.085f), new Vector3(tilt, 0f, 0f));
        Part(PrimitiveType.Cylinder, "Cup", ring + Quaternion.Euler(tilt, 0, 0) * Vector3.down * 0.16f, new Vector3(0.065f, 0.02f, 0.065f), new Vector3(tilt, 0f, 0f));

        var torch = (GameObject)Object.Instantiate(torchModel);
        torch.name = "Torch";
        var torchMat = AssetDatabase.LoadAssetAtPath<Material>(TorchMat);
        if (torchMat != null) foreach (var r in torch.GetComponentsInChildren<Renderer>()) r.sharedMaterial = torchMat;
        // torch length along its own Y
        var lb = new Bounds();
        bool any = false;
        foreach (var mf in torch.GetComponentsInChildren<MeshFilter>())
        {
            var mb = mf.sharedMesh.bounds;
            var m = torch.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix;
            foreach (var c in Corners(mb)) { var p = m.MultiplyPoint3x4(c); if (!any) { lb = new Bounds(p, Vector3.zero); any = true; } else lb.Encapsulate(p); }
        }
        float len = lb.size.y;
        if (len < 0.3f || len > 1.5f) { torch.transform.localScale *= 0.65f / Mathf.Max(0.01f, len); lb = new Bounds(lb.center * (0.65f / len), lb.size * (0.65f / len)); len = 0.65f; }
        var up = Quaternion.Euler(tilt, 0, 0) * Vector3.up;
        torch.transform.SetParent(root.transform, false);
        torch.transform.localRotation = Quaternion.Euler(tilt, 0, 0);
        // the ring holds the torch at 40% of its length
        float s = lb.min.y + len * 0.4f;
        torch.transform.localPosition = ring - torch.transform.localRotation * new Vector3(lb.center.x, s, lb.center.z) * 1f;
        Vector3 top = torch.transform.localPosition + torch.transform.localRotation * new Vector3(lb.center.x, lb.max.y - 0.02f, lb.center.z);

        // flame from the hand-held torch (kept upright)
        var tool = AssetDatabase.LoadAssetAtPath<GameObject>(TorchToolPrefab);
        var flameSrc = tool != null ? tool.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Flame") : null;
        if (flameSrc != null)
        {
            var flame = (GameObject)Object.Instantiate(flameSrc.gameObject, root.transform, false);
            flame.name = "Flame";
            flame.transform.localPosition = top;
            flame.transform.localRotation = Quaternion.Inverse(tool.transform.rotation) * flameSrc.rotation;
            foreach (var mb in flame.GetComponentsInChildren<MonoBehaviour>(true)) Object.DestroyImmediate(mb);
            foreach (var ps in flame.GetComponentsInChildren<ParticleSystem>(true))
            {
                var main = ps.main;
                main.playOnAwake = true;
                main.loop = true;
                main.prewarm = true;
            }
            foreach (var l in flame.GetComponentsInChildren<Light>(true)) Object.DestroyImmediate(l.gameObject == flame ? (Object)l : l.gameObject);
        }
        else Note("FireTorch_Tool flame not found: torches will have light but no flame particles.");

        var lightGo = new GameObject("Torch Light");
        lightGo.transform.SetParent(root.transform, false);
        lightGo.transform.localPosition = top + new Vector3(0f, 0.12f, 0.18f);
        var light = lightGo.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = new Color(1f, 0.58f, 0.28f);
        light.range = 10f;
        light.intensity = 2.6f;
        light.shadows = LightShadows.None;
        lightGo.AddComponent<TempleTorchFlicker>();

        return SavePrefab(root, "Temple_WallTorch");
    }

    static IEnumerable<Vector3> Corners(Bounds b)
    {
        for (int i = 0; i < 8; i++)
            yield return b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
    }

    // ======================================================================================== 2. placement
    static Transform _root;
    static System.Random _rng;
    static readonly List<(Vector3 p, float r)> Taken = new List<(Vector3, float)>();
    static readonly List<Vector3> Torches = new List<Vector3>();
    static readonly Dictionary<string, GameObject> Prefabs = new Dictionary<string, GameObject>();
    static int _torchCount, _skeletonCount, _detailCount;

    static float R01() => (float)_rng.NextDouble();
    static float Range(float a, float b) => a + (b - a) * R01();
    static T Pick<T>(IList<T> list) => list[_rng.Next(list.Count)];

    static GameObject P(string name)
    {
        if (!Prefabs.TryGetValue(name, out var go))
        {
            go = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/" + name + ".prefab");
            Prefabs[name] = go;
        }
        return go;
    }

    [MenuItem("Tools/Temple/Props/2. Decorate Temple (torches, skeletons, details)")]
    public static void Decorate()
    {
        if (EditorApplication.isPlaying) { Note("Leave Play mode first."); return; }
        Prefabs.Clear();
        if (P("Temple_WallTorch") == null) { Note("Prefabs not built yet: running 1. Build Prop Prefabs first."); BuildPrefabs(); Prefabs.Clear(); }

        var scene = EditorSceneManager.GetActiveScene();
        var roots = scene.GetRootGameObjects();
        var templeRoots = roots.Where(g => g.name == "Temple" || g.name == "temple parts" || g.name.StartsWith("Temple_Square_Room") || g.name.StartsWith("Temple_Round")).ToList();
        if (templeRoots.Count == 0) { Note($"No 'Temple' object in the open scene ({scene.name}). Open MAP_Udula."); return; }

        RemoveGenerated();
        _root = new GameObject(RootName).transform;
        Undo.RegisterCreatedObjectUndo(_root.gameObject, "Decorate Temple");
        _rng = new System.Random(Seed);
        Taken.Clear(); Torches.Clear();
        _torchCount = _skeletonCount = _detailCount = 0;
        Diags.Clear();

        // temporary colliders so the raycasts can see every temple mesh
        var temp = new List<Collider>();
        foreach (var tr in templeRoots)
            foreach (var mf in tr.GetComponentsInChildren<MeshFilter>())
                if (mf.sharedMesh != null && mf.GetComponent<Collider>() == null && mf.GetComponent<MeshRenderer>() != null && mf.GetComponent<MeshRenderer>().enabled)
                    temp.Add(mf.gameObject.AddComponent<MeshCollider>());
        Physics.SyncTransforms();

        try
        {
            // ---- tunnels
            var tubes = templeRoots.SelectMany(r => r.GetComponentsInChildren<Transform>())
                .Where(t => t.name.StartsWith("Tunnel Tube") && t.GetComponentInChildren<Renderer>() != null)
                .OrderBy(t => t.position.x).ThenBy(t => t.position.z).ToList();
            int i = 0;
            foreach (var tube in tubes) DecorateTube(tube, i++);
            Note($"Tunnels: {tubes.Count} tube piece(s) checked.");

            // ---- rooms
            var rooms = new List<Transform>();
            foreach (var tr in templeRoots)
                foreach (var t in tr.GetComponentsInChildren<Transform>())
                    if ((t.GetComponent<TempleCircularWall>() != null || t.GetComponent<TempleRoundFloor>() != null || t.name == "Temple_Square_Room")
                        && !rooms.Any(r => (Flat(r.position) - Flat(t.position)).sqrMagnitude < 9f && Mathf.Abs(r.position.y - t.position.y) < 6f))
                        rooms.Add(t);
            bool chestPlaced = false;
            foreach (var room in rooms) DecorateRoom(room, ref chestPlaced);
            Note($"Rooms: {rooms.Count} ({string.Join(", ", rooms.Select(r => r.name))}).");
        }
        finally
        {
            foreach (var c in temp) if (c != null) Object.DestroyImmediate(c);
            Physics.SyncTransforms();
        }

        foreach (var kv in Diags.OrderByDescending(k => k.Value)) Note($"  {kv.Value} x {kv.Key}");
        EditorSceneManager.MarkSceneDirty(scene);
        Selection.activeGameObject = _root.gameObject;
        Note($"Placed {_torchCount} wall torches, {_skeletonCount} skeletons and {_detailCount} small details under '{RootName}'. Save the scene to keep them.");
    }

    [MenuItem("Tools/Temple/Props/Remove Skeletons Only")]
    public static void RemoveSkeletons()
    {
        var scene = EditorSceneManager.GetActiveScene();
        int n = 0;
        foreach (var root in scene.GetRootGameObjects().Where(g => g.name == RootName))
            foreach (var t in root.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("SK_") || t.name.StartsWith("SKW_") || t.name == "Skeletons").ToArray())
            {
                if (t == null) continue;
                if (t.name != "Skeletons") n++;
                Undo.DestroyObjectImmediate(t.gameObject);
            }
        EditorSceneManager.MarkSceneDirty(scene);
        Note($"Removed {n} skeleton object(s) (skeletons and their bone weapons).");
    }

    [MenuItem("Tools/Temple/Props/Remove Generated Props")]
    public static void RemoveGenerated()
    {
        var scene = EditorSceneManager.GetActiveScene();
        foreach (var g in scene.GetRootGameObjects().Where(g => g.name == RootName).ToArray())
        {
            Undo.DestroyObjectImmediate(g);
            EditorSceneManager.MarkSceneDirty(scene);
        }
    }

    // ---------------------------------------------------------------------------------------- raycast helpers
    static bool Avoid(Transform t)
    {
        for (int i = 0; i < 4 && t != null; i++, t = t.parent)
        {
            string n = t.name.ToLowerInvariant();
            if (AvoidWords.Any(n.Contains)) return true;
        }
        return false;
    }

    static bool Cast(Vector3 origin, Vector3 dir, float dist, out RaycastHit hit)
    {
        var hits = Physics.RaycastAll(origin, dir, dist, ~0, QueryTriggerInteraction.Ignore);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        foreach (var h in hits)
        {
            if (_root != null && h.transform.IsChildOf(_root)) continue;
            if (h.collider is TerrainCollider) continue;
            if (h.rigidbody != null && !h.rigidbody.isKinematic) continue; // player, pickups
            hit = h;
            return true;
        }
        hit = default;
        return false;
    }

    // finds the floor under a point; false over holes, traps, stairs and anything far off the expected height
    static bool FloorAt(Vector3 p, float expectedY, out Vector3 floor)
    {
        floor = p;
        if (!Cast(new Vector3(p.x, expectedY + 1.2f, p.z), Vector3.down, 2.5f, out var h)) { Diag("FloorAt: no hit"); return false; }
        if (Avoid(h.transform) || h.normal.y < 0.85f || Mathf.Abs(h.point.y - expectedY) > 0.35f) { Diag($"FloorAt: rejected {h.transform.name} dy={h.point.y - expectedY:0.00} n.y={h.normal.y:0.00}"); return false; }
        floor = h.point;
        return true;
    }

    static bool Wall(Vector3 origin, Vector3 dir, float dist, out RaycastHit hit)
    {
        if (!Cast(origin, dir, dist, out hit)) return false;
        return Mathf.Abs(hit.normal.y) < 0.3f && !Avoid(hit.transform);
    }

    static bool Free(Vector3 p, float r)
    {
        foreach (var t in Taken) if ((Flat(t.p) - Flat(p)).sqrMagnitude < (t.r + r) * (t.r + r) && Mathf.Abs(t.p.y - p.y) < 2f) return false;
        return true;
    }

    static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

    static GameObject Spawn(string prefab, Vector3 pos, Quaternion rot, string group, float scale = 1f)
    {
        var src = P(prefab);
        if (src == null) return null;
        var parent = _root.Find(group);
        if (parent == null) { parent = new GameObject(group).transform; parent.SetParent(_root, false); }
        var go = (GameObject)PrefabUtility.InstantiatePrefab(src, parent);
        go.transform.SetPositionAndRotation(pos, rot);
        if (scale != 1f) go.transform.localScale = Vector3.one * scale;
        return go;
    }

    // pushes a placed prop so its back is "gap" metres from the wall
    static void BackToWall(GameObject go, Vector3 wallPoint, Vector3 normal, float gap)
    {
        var b = WorldBounds(go);
        float ext = Mathf.Abs(normal.x) * b.extents.x + Mathf.Abs(normal.z) * b.extents.z;
        float d = Vector3.Dot(b.center - wallPoint, normal);
        go.transform.position += normal * (ext + gap - d);
    }

    // ---------------------------------------------------------------------------------------- placers
    static void PlaceTorch(RaycastHit wall)
    {
        var n = Flat(wall.normal).normalized;
        if (n.sqrMagnitude < 0.5f) return;
        foreach (var t in Torches) if ((t - wall.point).sqrMagnitude < 6.5f * 6.5f) { Diag("torch too close to another"); return; }
        // keep the wall above and around the torch clear of openings
        if (!Wall(wall.point + n * 0.3f + Vector3.up * 0.6f, -n, 0.6f, out _)) { Diag("torch: no wall above"); return; }
        Spawn("Temple_WallTorch", wall.point + n * 0.01f, Quaternion.LookRotation(n, Vector3.up), "Wall Torches");
        Torches.Add(wall.point);
        _torchCount++;
    }

    // skeletons are switched off (the KayKit ones looked too cartoony in the temple)
    const bool PlaceSkeletons = true;

    static bool PlaceWallSkeleton(RaycastHit wall, float floorY)
    {
        if (!PlaceSkeletons) return false;
        var n = Flat(wall.normal).normalized;
        var guess = wall.point + n * 0.5f;
        if (!FloorAt(guess, floorY, out var floor) || !Free(floor, 0.8f)) return false;
        string model = Pick(SkeletonModels).Replace("Skeleton_", "");
        string pose = Pick(WallPoses).Replace("_Pose", "").Replace("Skeletons_", "");
        var rot = Quaternion.LookRotation(Quaternion.Euler(0, Range(-20f, 20f), 0) * n, Vector3.up);
        var go = Spawn($"SK_{model}_{pose}", floor, rot, "Skeletons");
        if (go == null) return false;
        BackToWall(go, wall.point, n, 0.04f);
        Taken.Add((go.transform.position, 0.8f));
        _skeletonCount++;
        ScatterAround(go.transform.position, floorY, n, wall.point);
        return true;
    }

    static bool PlaceLyingSkeleton(Vector3 p, float floorY)
    {
        if (!PlaceSkeletons) return false;
        if (!FloorAt(p, floorY, out var floor) || !Free(floor, 1.1f)) return false;
        string model = Pick(SkeletonModels).Replace("Skeleton_", "");
        string pose = Pick(FloorPoses).Replace("_Pose", "");
        var go = Spawn($"SK_{model}_{pose}", floor, Quaternion.Euler(0, Range(0f, 360f), 0), "Skeletons");
        if (go == null) return false;
        Taken.Add((floor, 1.1f));
        _skeletonCount++;
        ScatterAround(floor, floorY, null, null);
        return true;
    }

    // old weapons and a candle next to a skeleton
    static void ScatterAround(Vector3 p, float floorY, Vector3? wallNormal, Vector3? wallPoint)
    {
        int count = _rng.Next(1, 3);
        for (int k = 0; k < count; k++)
        {
            var off = Quaternion.Euler(0, Range(0f, 360f), 0) * Vector3.forward * Range(0.7f, 1.2f);
            if (wallNormal.HasValue && Vector3.Dot(off, wallNormal.Value) < 0f) off = Vector3.Reflect(off, wallNormal.Value);
            if (!FloorAt(p + off, floorY, out var f) || !Free(f, 0.25f)) continue;
            string what = R01() < 0.75f ? "SKW_" + Pick(SkeletonWeapons).Replace("Skeleton_", "") : "PH_wooden_candlestick";
            Spawn(what, f, Quaternion.Euler(0, Range(0f, 360f), 0), "Details");
            Taken.Add((f, 0.25f));
            _detailCount++;
        }
        // now and then a sword or shield leaning on the wall beside a slumped skeleton
        if (wallNormal.HasValue && R01() < 0.45f)
        {
            var n = wallNormal.Value;
            var side = Vector3.Cross(Vector3.up, n).normalized * (R01() < 0.5f ? 1f : -1f);
            var at = p + side * Range(0.9f, 1.2f);
            if (!FloorAt(at, floorY, out var f) || !Free(f, 0.35f)) return;
            bool shield = R01() < 0.5f;
            var rot = Quaternion.LookRotation(n, Vector3.up) * Quaternion.Euler(-14f, 0, 0);
            var go = Spawn(shield ? "PH_kite_shield" : "PH_antique_estoc", f, rot, "Details");
            if (go == null) return;
            BackToWall(go, wallPoint.Value, n, 0.02f);
            Taken.Add((f, 0.35f));
            _detailCount++;
        }
    }

    static readonly string[] Vases = { "PH_antique_ceramic_vase_01", "PH_ceramic_vase_01", "PH_ceramic_vase_03" };

    static void PlaceVases(RaycastHit wall, float floorY)
    {
        var n = Flat(wall.normal).normalized;
        var side = Vector3.Cross(Vector3.up, n).normalized;
        int count = _rng.Next(1, 4);
        for (int k = 0; k < count; k++)
        {
            var at = wall.point + n * 0.35f + side * Range(-0.8f, 0.8f);
            if (!FloorAt(at, floorY, out var f) || !Free(f, 0.28f)) continue;
            var go = Spawn(Pick(Vases), f, Quaternion.Euler(0, Range(0f, 360f), 0), "Details", Range(0.9f, 1.25f));
            if (go == null) continue;
            if (R01() < 0.2f) // knocked over
            {
                go.transform.rotation = Quaternion.LookRotation(side, Vector3.up) * Quaternion.Euler(90f, 0, 0);
                var b = WorldBounds(go);
                go.transform.position += Vector3.up * (f.y - b.min.y);
            }
            BackToWall(go, wall.point, n, Range(0.03f, 0.25f));
            Taken.Add((go.transform.position, 0.28f));
            _detailCount++;
        }
    }

    static void PlaceRubble(Vector3 centre, float floorY, float radius)
    {
        int count = _rng.Next(2, 5);
        for (int k = 0; k < count; k++)
        {
            var at = centre + Quaternion.Euler(0, Range(0f, 360f), 0) * Vector3.forward * Range(0f, radius);
            if (!FloorAt(at, floorY, out var f) || !Free(f, 0.3f)) continue;
            bool pebbles = R01() < 0.35f;
            var go = Spawn(pebbles ? "PH_namaqualand_stones_01" : "PH_rock_07", f - Vector3.up * 0.03f,
                Quaternion.Euler(Range(-10f, 10f), Range(0f, 360f), Range(-10f, 10f)), "Details", pebbles ? 1f : Range(1.2f, 3.2f));
            if (go == null) continue;
            Taken.Add((f, pebbles ? 0.5f : 0.35f));
            _detailCount++;
        }
    }

    // ---------------------------------------------------------------------------------------- tunnels
    static void DecorateTube(Transform tube, int index)
    {
        var rs = tube.GetComponentsInChildren<Renderer>();
        var b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        var c = b.center;
        if (!Cast(c, Vector3.down, b.extents.y + 2f, out var floorHit)) { Diag("tube no floor hit"); return; }
        if (Avoid(floorHit.transform) || floorHit.normal.y < 0.85f) { Diag("tube floor rejected: " + floorHit.transform.name + " n.y=" + floorHit.normal.y.ToString("0.00")); return; }
        float floorY = floorHit.point.y;
        var side = Flat(tube.right).normalized;
        var along = Flat(tube.forward).normalized;
        var mid = new Vector3(c.x, floorY + 1.9f, c.z);

        bool hasL = Wall(mid, -side, 8f, out var wl);
        bool hasR = Wall(mid, side, 8f, out var wr);
        if (!hasL && !hasR) { Diag("tube no walls"); return; }
        Diag("tube ok, walls L=" + (hasL ? wl.transform.name + "@" + wl.distance.ToString("0.0") : "-") + " R=" + (hasR ? wr.transform.name + "@" + wr.distance.ToString("0.0") : "-"));

        // torches alternate sides down the tunnel
        bool leftFirst = index % 2 == 0;
        if (leftFirst && hasL) PlaceTorch(wl); else if (hasR) PlaceTorch(wr); else if (hasL) PlaceTorch(wl);

        // a skeleton slumped against a wall in about one tunnel piece in three
        if (R01() < 0.24f)
        {
            float shift = Range(-2.5f, 2.5f);
            var o = mid + along * shift + Vector3.down * 1.3f;
            bool useL = hasL && (!hasR || R01() < 0.5f);
            if (Wall(o, useL ? -side : side, 8f, out var w)) PlaceWallSkeleton(w, floorY);
        }
        else if (R01() < 0.08f)
        {
            PlaceLyingSkeleton(new Vector3(c.x, floorY, c.z) + along * Range(-2f, 2f) + side * Range(-1f, 1f), floorY);
        }

        // small details
        if (R01() < 0.45f)
        {
            var o = mid + along * Range(-3f, 3f) + Vector3.down * 1.5f;
            bool useL = hasL && (!hasR || R01() < 0.5f);
            if (Wall(o, useL ? -side : side, 8f, out var w)) PlaceVases(w, floorY);
        }
        if (R01() < 0.4f)
        {
            Vector3 o;
            if (hasL && (!hasR || R01() < 0.5f)) o = wl.point + Flat(wl.normal).normalized * 0.6f;
            else if (hasR) o = wr.point + Flat(wr.normal).normalized * 0.6f;
            else o = new Vector3(c.x, floorY, c.z);
            PlaceRubble(new Vector3(o.x, floorY, o.z) + along * Range(-2f, 2f), floorY, 0.8f);
        }
    }

    // ---------------------------------------------------------------------------------------- rooms
    static void DecorateRoom(Transform room, ref bool chestPlaced)
    {
        var p = room.position;
        if (!Cast(p + Vector3.up * 2f, Vector3.down, 5f, out var floorHit) || floorHit.normal.y < 0.85f) { Note($"Room {room.name}: no floor found under it."); return; }
        // the floor height most of the room shares (the centre may hold a pedestal or a dip)
        var heights = new List<float>();
        for (int k = 0; k < 24; k++)
        {
            var q = p + Quaternion.Euler(0, k * 47f, 0) * Vector3.forward * (1.5f + (k % 4) * 1.5f);
            if (Cast(q + Vector3.up * 2f, Vector3.down, 5f, out var fh) && fh.normal.y > 0.85f && !Avoid(fh.transform)) heights.Add(fh.point.y);
        }
        float floorY = heights.Count > 4 ? heights.OrderBy(v => v).ElementAt(heights.Count / 2) : floorHit.point.y;
        Note($"Room {room.name}: centre floor {floorHit.point.y:0.00} ({floorHit.transform.name}), typical floor {floorY:0.00} from {heights.Count} samples.");
        var centre = new Vector3(p.x, floorY, p.z);

        // wall hits all around the room
        var walls = new List<RaycastHit>();
        const int rays = 16;
        float start = Range(0f, 360f / rays);
        for (int k = 0; k < rays; k++)
        {
            var dir = Quaternion.Euler(0, start + k * 360f / rays, 0) * Vector3.forward;
            if (Wall(centre + Vector3.up * 1.9f, dir, 40f, out var h) && h.distance > 2f) walls.Add(h);
        }
        if (walls.Count == 0) { Note($"Room {room.name}: no walls found."); return; }
        // drop hits that went out through an opening and struck something far away
        float median = walls.Select(w => w.distance).OrderBy(d => d).ElementAt(walls.Count / 2);
        walls = walls.Where(w => w.distance < median * 1.3f).ToList();
        float radius = median;

        for (int k = 0; k < walls.Count; k += 2) PlaceTorch(walls[k]);

        var order = walls.OrderBy(_ => R01()).ToList();
        int wallSkeletons = radius > 6f ? 3 : 2;
        int placed = 0;
        foreach (var w in order)
        {
            if (placed >= wallSkeletons) break;
            var low = w.point + Flat(w.normal).normalized * 0.05f;
            if (Wall(new Vector3(low.x, floorY + 0.5f, low.z) + Flat(w.normal).normalized * 1.5f, -Flat(w.normal).normalized, 3f, out var lowHit) && PlaceWallSkeleton(lowHit, floorY)) placed++;
        }
        for (int k = 0; k < 6 && !PlaceLyingSkeleton(centre + Quaternion.Euler(0, Range(0f, 360f), 0) * Vector3.forward * Range(radius * 0.3f, radius * 0.6f), floorY); k++) { }

        // the biggest room gets the treasure chest against its wall, with candles
        if (!chestPlaced && radius > 5f)
        {
            foreach (var w in order.Skip(placed))
            {
                var n = Flat(w.normal).normalized;
                if (!FloorAt(w.point + n * 0.6f, floorY, out var f) || !Free(f, 0.9f)) continue;
                var go = Spawn("PH_treasure_chest", f, Quaternion.LookRotation(n, Vector3.up), "Details");
                if (go == null) break;
                BackToWall(go, w.point, n, 0.1f);
                Taken.Add((go.transform.position, 0.9f));
                var side = Vector3.Cross(Vector3.up, n).normalized;
                foreach (float s in new[] { -0.85f, 0.85f })
                    if (FloorAt(go.transform.position + side * s, floorY, out var cf) && Free(cf, 0.15f))
                    { Spawn("PH_wooden_candlestick", cf, Quaternion.Euler(0, Range(0f, 360f), 0), "Details"); Taken.Add((cf, 0.15f)); _detailCount++; }
                _detailCount++;
                chestPlaced = true;
                break;
            }
        }

        foreach (var w in order.Skip(placed).Take(3)) PlaceVases(w, floorY);
        PlaceRubble(centre, floorY, radius * 0.75f);
        PlaceRubble(centre, floorY, radius * 0.75f);
    }
}

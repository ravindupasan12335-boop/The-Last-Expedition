using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > The Last Expedition > Setup Booby Traps
/// For the trap pack in Assets/3d-mesh/temple/booby traps/obstacles:
///   1. Textures: Normal -> Normal Map, MetallicSmoothness -> linear, BaseColor / Emissive -> sRGB.
///   2. M_BoobyTraps.mat (URP Lit): base colour, metallic + smoothness, normal map, orange emission.
///      obstacles.fbx uses it instead of its Maya material (which Unity can't read, so it showed white).
///   3. One prefab per trap in "booby traps/Prefabs", built from the FBX's demo_scene, with TrapMotion + TrapDamage:
///        Trap_SpikedBall      - ball on a chain swinging from the ceiling   (Pendulum)
///        Trap_SwingingHammer  - hammer on a chain swinging from the ceiling (Pendulum)
///        Trap_SpinningColumn  - spiked wooden log spinning between two caps (Spin)
///        Trap_Lightning       - lightning bolts between floor posts, on / off (Blink)
///        Trap_Lasers          - glowing laser bars blinking on / off       (Blink)
///        Trap_FloorSpikes     - wooden spikes shooting up out of floor plates (Piston)
///        Trap_SpikedLogStack  - stack of spiked wooden logs, solid, spikes hurt
///      Pivot of each prefab: hinge point for the swinging traps, bottom centre for the rest.
/// Safe to run again: it rebuilds the material and prefabs (prefabs already placed in scenes update).
/// </summary>
public static class BoobyTrapsSetup
{
    const string Dir = "Assets/3d-mesh/temple/booby traps/obstacles";
    const string Tex = Dir + "/sourceimages/obstacles_low_lambert1_";
    const string FbxPath = Dir + "/scenes/obstacles.fbx";
    const string MatPath = "Assets/3d-mesh/temple/booby traps/M_BoobyTraps.mat";
    const string PrefabDir = "Assets/3d-mesh/temple/booby traps/Prefabs";

    [MenuItem("Tools/The Last Expedition/Setup Booby Traps")]
    public static void Setup()
    {
        Material mat = BuildMaterial();
        if (mat == null) return;
        RemapFbx(mat);
        int made = BuildPrefabs();
        AssetDatabase.SaveAssets();
        var folder = AssetDatabase.LoadAssetAtPath<Object>(PrefabDir);
        if (folder != null) { Selection.activeObject = folder; EditorGUIUtility.PingObject(folder); }
        Debug.Log($"BoobyTrapsSetup: material ready ({MatPath}), {made} trap prefabs in {PrefabDir}.");
    }

    // ---------------------------------------------------------------- material

    static Material BuildMaterial()
    {
        SetTexture(Tex + "BaseColor.png", TextureImporterType.Default, true);
        SetTexture(Tex + "Emissive.png", TextureImporterType.Default, true);
        SetTexture(Tex + "Normal.png", TextureImporterType.NormalMap, false);
        SetTexture(Tex + "MetallicSmoothness.png", TextureImporterType.Default, false);

        Shader lit = Shader.Find("Universal Render Pipeline/Lit");
        if (lit == null) { Debug.LogError("BoobyTrapsSetup: URP Lit shader not found."); return null; }

        var mat = AssetDatabase.LoadAssetAtPath<Material>(MatPath);
        if (mat == null)
        {
            mat = new Material(lit) { name = "M_BoobyTraps" };
            AssetDatabase.CreateAsset(mat, MatPath);
        }
        mat.shader = lit;
        mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Tex + "BaseColor.png"));
        mat.SetColor("_BaseColor", Color.white);
        mat.SetTexture("_MetallicGlossMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Tex + "MetallicSmoothness.png"));
        mat.SetFloat("_Metallic", 1f);
        mat.SetFloat("_Smoothness", 1f);
        mat.SetFloat("_SmoothnessTextureChannel", 0);
        mat.EnableKeyword("_METALLICSPECGLOSSMAP");
        mat.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Tex + "Normal.png"));
        mat.SetFloat("_BumpScale", 1f);
        mat.EnableKeyword("_NORMALMAP");
        mat.SetTexture("_EmissionMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Tex + "Emissive.png"));
        mat.SetColor("_EmissionColor", Color.white * 1.5f);
        mat.EnableKeyword("_EMISSION");
        mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    static void RemapFbx(Material mat)
    {
        if (!(AssetImporter.GetAtPath(FbxPath) is ModelImporter mi)) { Debug.LogError("BoobyTrapsSetup: missing " + FbxPath); return; }
        mi.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
        foreach (Object sub in AssetDatabase.LoadAllAssetRepresentationsAtPath(FbxPath))
            if (sub is Material embedded)
                mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), embedded.name), mat);
        mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "material"), mat);
        mi.SaveAndReimport();
    }

    static void SetTexture(string path, TextureImporterType type, bool sRGB)
    {
        if (!(AssetImporter.GetAtPath(path) is TextureImporter ti)) { Debug.LogWarning("BoobyTrapsSetup: missing " + path); return; }
        ti.textureType = type;
        ti.sRGBTexture = sRGB;
        ti.alphaSource = TextureImporterAlphaSource.FromInput;
        ti.maxTextureSize = 2048;
        ti.SaveAndReimport();
    }

    // ---------------------------------------------------------------- prefabs

    static int BuildPrefabs()
    {
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(FbxPath);
        if (model == null) { Debug.LogError("BoobyTrapsSetup: can't load " + FbxPath); return 0; }
        if (!AssetDatabase.IsValidFolder(PrefabDir))
            AssetDatabase.CreateFolder("Assets/3d-mesh/temple/booby traps", "Prefabs");

        int made = 0;
        made += Make(model, "sphere_low", "Trap_SpikedBall", Pendulum("sphere_low", 25f, 2.6f));
        made += Make(model, "hammer_swing_low", "Trap_SwingingHammer", Pendulum("hammer_swing_low", 30f, 2.2f));
        made += Make(model, "cylinder_low", "Trap_SpinningColumn", SpinWhole("cylinder_low", 10f));
        made += Make(model, "waves_low", "Trap_Lightning", BlinkParts("waves_0", 15f));
        made += Make(model, "rays_low", "Trap_Lasers", BlinkParts("ray_", 10f));
        made += Make(model, "floor_cone_low", "Trap_FloorSpikes", PistonParts(20f));
        made += Make(model, "pillow_low", "Trap_SpikedLogStack", SpikedStatic(15f));
        return made;
    }

    /// <summary>Copies one group out of the FBX's demo_scene, runs build on it, saves it as a prefab.</summary>
    static int Make(GameObject model, string group, string prefabName, System.Action<GameObject, Transform> build)
    {
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(model);
        try
        {
            PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            Transform demo = FindDeep(inst.transform, "demo_scene");
            Transform src = demo != null ? FindChild(demo, group) : null;
            if (src == null) src = FindDeep(inst.transform, group);
            if (src == null)
            {
                Debug.LogWarning($"BoobyTrapsSetup: '{group}' not found in {FbxPath}; skipped {prefabName}. Children: " +
                                 string.Join(", ", inst.GetComponentsInChildren<Transform>(true).Select(t => t.name)));
                return 0;
            }

            var root = new GameObject(prefabName);
            Bounds b = BoundsOf(src.gameObject);
            root.transform.position = new Vector3(b.center.x, b.min.y, b.center.z);
            src.SetParent(root.transform, true);
            src.name = "Model";

            build(root, src);

            root.transform.position = Vector3.zero;
            string path = $"{PrefabDir}/{prefabName}.prefab";
            PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            return 1;
        }
        finally
        {
            if (inst != null) Object.DestroyImmediate(inst);
        }
    }

    // --- builders: (root, model) -----------------------------------------

    /// <summary>Whole group swings from its top (the ceiling mount).</summary>
    static System.Action<GameObject, Transform> Pendulum(string dangerPrefix, float dmg, float period) => (root, model) =>
    {
        Bounds b = BoundsOf(model.gameObject);
        var hinge = new GameObject("Hinge").transform;
        hinge.SetParent(root.transform, false);
        hinge.position = new Vector3(b.center.x, b.max.y, b.center.z);
        model.SetParent(hinge, true);
        var m = hinge.gameObject.AddComponent<TrapMotion>();
        m.mode = TrapMotion.Mode.Pendulum; m.axis = Vector3.forward; m.swingAngle = 55f; m.period = period;
        AddTriggers(model, r => r.name.StartsWith(dangerPrefix));
        AddDamage(root, dmg);
    };

    static System.Action<GameObject, Transform> SpinWhole(string dangerPrefix, float dmg) => (root, model) =>
    {
        Bounds b = BoundsOf(model.gameObject);
        var axle = new GameObject("Axle").transform;
        axle.SetParent(root.transform, false);
        axle.position = b.center;
        model.SetParent(axle, true);
        var m = axle.gameObject.AddComponent<TrapMotion>();
        m.mode = TrapMotion.Mode.Spin; m.axis = Vector3.up; m.spinSpeed = 120f;
        AddTriggers(model, r => r.name.StartsWith(dangerPrefix));
        AddSolid(model, r => !r.name.StartsWith(dangerPrefix));
        AddDamage(root, dmg);
    };

    /// <summary>Each matching part turns around its own centre on the given axis; the rest is solid.</summary>
    static System.Action<GameObject, Transform> SpinParts(string partPrefix, Vector3 axis, float dmg) => (root, model) =>
    {
        int i = 0;
        foreach (Renderer r in Parts(model, partPrefix))
        {
            var axle = new GameObject(r.name + "_Axle").transform;
            axle.SetParent(r.transform.parent, false);
            axle.position = r.bounds.center;
            r.transform.SetParent(axle, true);
            var m = axle.gameObject.AddComponent<TrapMotion>();
            m.mode = TrapMotion.Mode.Spin; m.axis = axis; m.spinSpeed = (i++ % 2 == 0) ? 240f : -240f;
        }
        AddTriggers(model, r => r.name.StartsWith(partPrefix));
        AddSolid(model, r => !r.name.StartsWith(partPrefix));
        AddDamage(root, dmg);
    };

    static System.Action<GameObject, Transform> BlinkParts(string partPrefix, float dmg) => (root, model) =>
    {
        int i = 0;
        foreach (Renderer r in Parts(model, partPrefix))
        {
            var m = r.gameObject.AddComponent<TrapMotion>();
            m.mode = TrapMotion.Mode.Blink; m.period = 2f; m.onFraction = 0.55f; m.phase = (i++ * 0.37f) % 1f;
        }
        AddTriggers(model, r => r.name.StartsWith(partPrefix));
        AddSolid(model, r => !r.name.StartsWith(partPrefix));
        AddDamage(root, dmg);
    };

    /// <summary>Spikes start under the floor plate and shoot up.</summary>
    static System.Action<GameObject, Transform> PistonParts(float dmg) => (root, model) =>
    {
        bool IsSpike(Renderer r) => r.name.StartsWith("floor_cone") && !r.name.Contains("base");
        int i = 0;
        foreach (Renderer r in model.GetComponentsInChildren<Renderer>(true).Where(IsSpike).ToList())
        {
            float h = r.bounds.size.y;
            var slider = new GameObject(r.name + "_Slider").transform;
            slider.SetParent(r.transform.parent, false);
            slider.position = r.bounds.center - Vector3.up * h;      // retracted: under the plate
            r.transform.SetParent(slider, true);
            r.transform.position += -Vector3.up * h;
            var m = slider.gameObject.AddComponent<TrapMotion>();
            m.mode = TrapMotion.Mode.Piston; m.axis = Vector3.up; m.distance = h;
            m.period = 2.4f; m.phase = (i++ * 0.15f) % 1f;
        }
        AddTriggers(model, IsSpike);
        AddSolid(model, r => !IsSpike(r));
        AddDamage(root, dmg);
    };

    /// <summary>Doesn't move: solid to walk into, and the spikes hurt.</summary>
    static System.Action<GameObject, Transform> SpikedStatic(float dmg) => (root, model) =>
    {
        AddSolid(model, r => true);
        AddTriggers(model, r => true);
        AddDamage(root, dmg);
    };

    // --- helpers ------------------------------------------------------------

    static IEnumerable<Renderer> Parts(Transform model, string prefix) =>
        model.GetComponentsInChildren<Renderer>(true).Where(r => r.name.StartsWith(prefix)).ToList();

    static void AddTriggers(Transform model, System.Func<Renderer, bool> pick)
    {
        foreach (Renderer r in model.GetComponentsInChildren<Renderer>(true).Where(pick))
        {
            if (!r.TryGetComponent(out MeshFilter mf) || mf.sharedMesh == null) continue;
            var c = r.gameObject.AddComponent<MeshCollider>();
            c.sharedMesh = mf.sharedMesh;
            c.convex = true;          // triggers must be convex
            c.isTrigger = true;
        }
    }

    static void AddSolid(Transform model, System.Func<Renderer, bool> pick)
    {
        foreach (Renderer r in model.GetComponentsInChildren<Renderer>(true).Where(pick))
        {
            if (!r.TryGetComponent(out MeshFilter mf) || mf.sharedMesh == null) continue;
            var c = r.gameObject.AddComponent<MeshCollider>();
            c.sharedMesh = mf.sharedMesh;
            c.convex = true;          // parts sit under a (kinematic) Rigidbody
        }
    }

    static void AddDamage(GameObject root, float dmg)
    {
        var rb = root.AddComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.useGravity = false;
        var d = root.AddComponent<TrapDamage>();
        d.damage = dmg;
    }

    static Bounds BoundsOf(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>(true);
        if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
        Bounds b = rs[0].bounds;
        foreach (Renderer r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    static Transform FindChild(Transform parent, string name)
    {
        foreach (Transform c in parent) if (c.name == name) return c;
        foreach (Transform c in parent) if (c.name.StartsWith(name)) return c;
        return null;
    }

    static Transform FindDeep(Transform t, string name)
    {
        if (t.name == name) return t;
        foreach (Transform c in t)
        {
            Transform f = FindDeep(c, name);
            if (f != null) return f;
        }
        return null;
    }
}

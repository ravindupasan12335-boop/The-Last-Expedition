// Lights up the outside of every research station in the OPEN scene (MAP_Udula, facility):
//  - industrial lamps hung under the front walkway (over the ground-floor windows and the loading dock)
//  - glow strips + lights on the three straight fluorescent bars under the front roof edge (the two tilted bars stay dead)
//  - a Light on each intact first-floor ceiling batten (SM_TubeLight_Batten) in the scene that has none yet
// Each station gets a sibling "Station Lights" object that copies its world position / rotation / scale.
// Re-running replaces those objects. Point lights, unshadowed (big open map). One light per group flickers.
// All of them get GeneratorPowered: dark until the radio-quest generator is started, then they stutter on.
// The scene is marked dirty, not saved.
// Menu: Tools > The Last Expedition > Research Station > Add Station Lights (open scene)
// Log: Temp/StationLights.txt
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class ResearchStationLights
{
    const string RootName = "Station Lights";
    const string LampFbx = "Assets/Building/FacilityProps/Models/SM_IndustrialLamp.fbx";
    const string GlowMatPath = "Assets/Building/ResearchStation/Materials/M_LightGlow.mat";
    const string LogPath = "Temp/StationLights.txt";

    static readonly Color Fluorescent = new Color(0.92f, 0.97f, 1f);
    static readonly Color Sodium = new Color(1f, 0.85f, 0.62f);

    // station-local frame (same as props_manifest.json): x across the front, +z out through the front wall
    // (z 4.25) to the walkway (z 4.55..5.9, underside y 3.38), y up. Walkway runs x -10..6; columns at x -6, -2, 2, 6.
    static readonly float[] WalkwayLampX = { -8f, -4f, 0f, 4f };
    const float WalkwayUnderside = 3.36f, WalkwayZ = 5.2f;
    // straight light bars under the roof soffit (bar centre y 6.94, z 4.92, 1.25 m long)
    static readonly float[] RoofBarX = { -8f, 0f, 8f };

    static string log;
    static void Log(string s) { log += s + "\n"; }

    [MenuItem("Tools/The Last Expedition/Research Station/Add Station Lights (open scene)")]
    public static void Run()
    {
        log = "";
        try { Build(); }
        catch (Exception e) { Log("ERROR " + e); }
        File.WriteAllText(LogPath, log);
        Debug.Log("[StationLights] " + log);
    }

    static void Build()
    {
        var scene = SceneManager.GetActiveScene();
        var all = new List<Transform>();
        foreach (var go in scene.GetRootGameObjects()) all.AddRange(go.GetComponentsInChildren<Transform>(true));

        foreach (var t in all) if (t != null && t.name == RootName) UnityEngine.Object.DestroyImmediate(t.gameObject);
        all.RemoveAll(t => t == null);

        var stations = new List<Transform>();
        foreach (var t in all)
            if (t.name.StartsWith("PF_ResearchStation") && (t.parent == null || !t.parent.name.StartsWith("PF_ResearchStation")))
                stations.Add(t);
        if (stations.Count == 0) throw new Exception("No PF_ResearchStation in the open scene " + scene.name);

        var glowMat = GlowMaterial();
        var lampAsset = AssetDatabase.LoadAssetAtPath<GameObject>(LampFbx);
        if (lampAsset == null) Log("cannot load " + LampFbx + " - walkway lights get no fixtures");
        foreach (var st in stations) BuildFor(st, scene, glowMat, lampAsset);

        // ---- first-floor ceiling battens already placed with the facility props ----
        int battens = 0;
        foreach (var t in all)
        {
            if (t.name != "SM_TubeLight_Batten") continue;
            var fixture = t.GetComponentsInChildren<Renderer>();
            if (t.GetComponentInChildren<Light>(true) == null)
            {
                var b = WorldBounds(t.gameObject);
                AddLight(t, "Light", new Vector3(b.center.x, b.min.y - 0.05f, b.center.z), 6.5f, 1.4f, Fluorescent,
                         battens % 2 == 0, fixture, Color.white * 3f);
            }
            var gp = t.GetComponent<GeneratorPowered>();
            if (gp == null) gp = t.gameObject.AddComponent<GeneratorPowered>();   // no ?? : Unity's fake null
            gp.glowRenderers = fixture;
            battens++;
            Log($"  batten lit, on generator power: {Path(t)}");
        }
        Log($"first-floor battens lit: {battens}");

        EditorSceneManager.MarkSceneDirty(scene);
        Log("scene marked dirty (not saved)");
    }

    // Only adds / refreshes GeneratorPowered on the existing "Station Lights" objects and battens: nothing is
    // rebuilt, so lamps moved or duplicated by hand are kept (and picked up, since it takes every child Light).
    [MenuItem("Tools/The Last Expedition/Research Station/Put Station Lights On Generator Power (open scene)")]
    public static void HookPower()
    {
        log = "";
        try
        {
            var scene = SceneManager.GetActiveScene();
            int n = 0;
            foreach (var go in scene.GetRootGameObjects())
                foreach (var t in go.GetComponentsInChildren<Transform>(true))
                {
                    if (t.name != RootName && t.name != "SM_TubeLight_Batten") continue;
                    if (t.GetComponentInChildren<Light>(true) == null) continue;
                    var gp = t.GetComponent<GeneratorPowered>();
                    if (gp == null) gp = Undo.AddComponent<GeneratorPowered>(t.gameObject);
                    gp.glowRenderers = t.GetComponentsInChildren<Renderer>(true);
                    EditorUtility.SetDirty(gp);
                    Log($"  {Path(t)}: {t.GetComponentsInChildren<Light>(true).Length} lights, {gp.glowRenderers.Length} glow renderers");
                    n++;
                }
            Log($"on generator power: {n} groups");
            EditorSceneManager.MarkSceneDirty(scene);
            Log("scene marked dirty (not saved)");
        }
        catch (Exception e) { Log("ERROR " + e); }
        File.WriteAllText(LogPath, log);
        Debug.Log("[StationLights] " + log);
    }

    static void BuildFor(Transform station, Scene scene, Material glowMat, GameObject lampAsset)
    {
        float S = station.lossyScale.x;
        var root = new GameObject(RootName);
        SceneManager.MoveGameObjectToScene(root, scene);

        // ---- lamps under the walkway (built at the origin, then moved onto the station) ----
        var walk = new GameObject("Walkway Lamps").transform;
        walk.SetParent(root.transform, false);
        for (int i = 0; i < WalkwayLampX.Length; i++)
        {
            float x = WalkwayLampX[i];
            Vector3 lightPos = new Vector3(x, WalkwayUnderside - 0.4f, WalkwayZ);
            Renderer[] glow = null;
            Transform parent = walk;
            if (lampAsset != null)
            {
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(lampAsset, scene);
                inst.name = "SM_IndustrialLamp";
                inst.transform.SetParent(walk, false);
                var b = WorldBounds(inst);
                inst.transform.position += new Vector3(x, WalkwayUnderside, WalkwayZ) - new Vector3(b.center.x, b.max.y, b.center.z);
                b = WorldBounds(inst);
                lightPos = new Vector3(b.center.x, b.min.y - 0.05f, b.center.z);
                glow = inst.GetComponentsInChildren<Renderer>();
                parent = inst.transform;
            }
            AddLight(parent, "Light", lightPos, 6.5f * S, 1.8f, Sodium, i == 0, glow, Sodium * 2.5f);
        }

        // ---- roof-edge fluorescent bars ----
        var roof = new GameObject("Roof Edge Lights").transform;
        roof.SetParent(root.transform, false);
        for (int i = 0; i < RoofBarX.Length; i++)
        {
            var strip = GameObject.CreatePrimitive(PrimitiveType.Cube);
            strip.name = "Glow Strip";
            UnityEngine.Object.DestroyImmediate(strip.GetComponent<Collider>());
            strip.transform.SetParent(roof, false);
            strip.transform.localPosition = new Vector3(RoofBarX[i], 6.895f, 4.92f);
            strip.transform.localScale = new Vector3(1.15f, 0.02f, 0.09f);
            var r = strip.GetComponent<MeshRenderer>();
            r.sharedMaterial = glowMat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            AddLight(roof, "Light", strip.transform.position + new Vector3(0f, -0.25f, 0.15f), 7.5f * S, 1.6f,
                     Fluorescent, i == RoofBarX.Length - 1, new Renderer[] { r }, Fluorescent * 3f);
        }

        // off until the radio-quest generator is started
        var power = root.AddComponent<GeneratorPowered>();
        power.glowRenderers = root.GetComponentsInChildren<Renderer>();

        // sibling of the station, same world pose
        root.transform.SetParent(station.parent, false);
        root.transform.SetSiblingIndex(station.GetSiblingIndex() + 1);
        var parentScale = station.parent != null ? station.parent.lossyScale : Vector3.one;
        root.transform.localScale = new Vector3(station.lossyScale.x / parentScale.x, station.lossyScale.y / parentScale.y,
                                                station.lossyScale.z / parentScale.z);
        root.transform.SetPositionAndRotation(station.position, station.rotation);
        Log($"{Path(station)}: pos {station.position} yaw {station.eulerAngles.y:0.##} scale {S} -> " +
            $"{WalkwayLampX.Length} walkway lamps, {RoofBarX.Length} roof-edge bars");
    }

    static void AddLight(Transform parent, string name, Vector3 worldPos, float range, float intensity, Color color,
                         bool flicker, Renderer[] glow, Color emission)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = worldPos;
        var lt = go.AddComponent<Light>();
        lt.type = LightType.Point;
        lt.range = range;
        lt.intensity = intensity;
        lt.color = color;
        lt.shadows = LightShadows.None;   // big open map: shadowed point lights overflow the shadow atlas
        lt.lightmapBakeType = LightmapBakeType.Realtime;
        if (flicker)
        {
            var f = go.AddComponent<FlickeringLight>();
            f.glowRenderers = glow;
            f.emissionColor = emission;
        }
    }

    static Material GlowMaterial()
    {
        var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        var m = AssetDatabase.LoadAssetAtPath<Material>(GlowMatPath);
        if (m == null)
        {
            m = new Material(shader);
            AssetDatabase.CreateAsset(m, GlowMatPath);
        }
        else m.shader = shader;
        var baseCol = new Color(0.85f, 0.88f, 0.9f);
        m.SetColor("_BaseColor", baseCol);
        m.SetColor("_Color", baseCol);
        m.SetFloat("_Smoothness", 0.3f);
        m.EnableKeyword("_EMISSION");
        m.SetColor("_EmissionColor", Fluorescent * 3f);
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        EditorUtility.SetDirty(m);
        AssetDatabase.SaveAssets();
        return m;
    }

    static string Path(Transform t) => t.parent == null ? t.name : Path(t.parent) + "/" + t.name;

    static Bounds WorldBounds(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
        var b = rs[0].bounds;
        for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
        return b;
    }
}

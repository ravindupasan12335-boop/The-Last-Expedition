// Places the facility props in the OPEN scene (made for MAP_Udula) around the placed research station:
//  - "Facility Props (Station)": every prop from props_manifest.json at its facility.unity layout, under a root that
//    copies the station's position / rotation / scale, so the interior lines up with the building.
//  - "Facility Props (Camp)": barrels, crates, canisters and a generator grouped next to the tents, water tower and
//    shelters of "Abandoned Facility - Area A", dropped on the ground with a raycast.
// Re-running replaces both roots. The scene is marked dirty, not saved.
// Menu: Tools > The Last Expedition > Research Station > Place Facility Props Around Station (open scene)
// Log: Temp/FacilityPropsMap.txt
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class FacilityPropsMapPlacer
{
    const string Root = "Assets/Building/FacilityProps";
    const string ManifestPath = Root + "/props_manifest.json";
    const string Models = Root + "/Models/";
    const string StationRootName = "Facility Props (Station)";
    const string CampRootName = "Facility Props (Camp)";
    const string LogPath = "Temp/FacilityPropsMap.txt";

    [Serializable] class ModelEntry { public string fbx, name, anchor; public float[] position, light; public float yaw, pitch, scale; }
    [Serializable] class Manifest { public ModelEntry[] models; }

    // camp props: model, world x, world z, yaw, extra scale
    struct C { public string m; public float x, z, yaw, s; public C(string m, float x, float z, float yaw, float s = 1f) { this.m = m; this.x = x; this.z = z; this.yaw = yaw; this.s = s; } }
    static readonly C[] Camp =
    {
        // small tents row (572-583, 335)
        new C("SM_Crate", 575.0f, 330.8f, 10f, 3f), new C("SM_Crate", 576.6f, 330.4f, -20f, 3f),
        new C("SM_Barrel", 580.6f, 330.6f, 0f), new C("SM_Canister", 586.6f, 332.4f, 40f),
        // large tent (611.9, 334.4): generator with its cable, barrels
        new C("SM_Generator", 605.6f, 328.6f, 90f), new C("SM_PowerCable", 603.0f, 328.9f, 0f),
        new C("SM_Barrel", 617.6f, 328.8f, 0f), new C("SM_BarrelCut", 619.0f, 330.2f, 30f),
        // water tower (597.5, 330.2)
        new C("SM_BarrelStiffener", 594.0f, 326.6f, 60f), new C("SM_Crate", 600.8f, 326.4f, 25f, 3f),
        // shelter 1 (619.6, 306.2)
        new C("SM_Crate", 614.8f, 302.6f, -10f, 3f), new C("SM_Crate", 614.8f, 302.6f, 15f, 3f), new C("SM_Canister", 623.8f, 309.6f, -30f),
        // small tent 3 (647.4, 317.7)
        new C("SM_Barrel", 643.6f, 314.4f, 0f), new C("SM_Crate", 650.8f, 314.6f, 5f, 3f),
        // between the station and the camp
        new C("SM_Barrel", 579.0f, 312.0f, 0f), new C("SM_BarrelCut", 580.3f, 313.1f, 70f), new C("SM_Crate", 556.0f, 309.5f, 35f, 3f),
    };

    // extra layouts in station-local space (same frame as props_manifest.json: x across the front, z towards the
    // loading dock, y up; ground floor 0.6, first floor 3.6, outside walkway 3.6, ground 0). Position = bottom-centre.
    // Model front faces +z at yaw 0: back wall (z -4.25) yaw 0, front wall (z +4.25) yaw 180, left wall (x -9.75) yaw 90, right (x +9.75) yaw -90.
    // Kept clear: stairwell + landing (x -8..-2.4, z < -2.4), the user's radio desk (x 4.5..6.8, z 1.5..3), crates/rack on the back wall.
    struct L { public string m; public Vector3 p; public float yaw, s; public L(string m, float x, float y, float z, float yaw, float s = 1f) { this.m = m; p = new Vector3(x, y, z); this.yaw = yaw; this.s = s; } }
    static readonly L[] FirstFloor =
    {
        new L("SM_MetalDesk", -9.2f, 3.6f, 0.0f, 90f),
        new L("SM_ControlPanel", -9.3f, 4.39f, 0.35f, 98f),
        new L("SM_HandRadio", -9.1f, 4.39f, -0.45f, 75f),
        new L("SM_WoodenCabinet", -9.3f, 3.6f, 3.3f, 90f),
        new L("SM_MetalRack", -6.0f, 3.6f, 3.75f, 180f),
        new L("SM_BarrelStiffener", -3.6f, 3.6f, 3.6f, 20f),
        new L("SM_Canister", -2.8f, 3.6f, 3.75f, 70f),
        new L("SM_DeskDrawer", -1.0f, 3.6f, 1.4f, 35f),
        new L("SM_PowerBox_Open", 2.0f, 4.45f, 3.95f, 180f),
        new L("SM_Generator", 2.6f, 3.6f, 1.0f, 0f),
        new L("SM_PowerCable", 3.9f, 3.6f, 1.5f, 30f),
        new L("SM_Crate", 1.8f, 3.6f, -3.3f, 10f, 3f),
        new L("SM_Crate", 1.8f, 4.32f, -3.3f, -8f, 3f),
        new L("SM_Crate", 3.0f, 3.6f, -3.4f, -20f, 3f),
        new L("SM_ToolCart", 8.6f, 3.6f, 0.9f, -75f),
        new L("SM_Compressor_Broken", 9.1f, 3.6f, 3.0f, -90f),
        new L("SM_Barrel", 9.1f, 3.6f, -1.6f, 0f),
    };
    static readonly L[] Outside =
    {
        // first-floor walkway along the front (z 4.8..5.9), against the wall side; ladder at x -2.25..-1.75 kept clear
        new L("SM_Barrel", -9.4f, 3.6f, 5.15f, 0f),
        new L("SM_BarrelCut", -8.55f, 3.6f, 5.1f, 40f),
        new L("SM_Crate", -5.2f, 3.6f, 5.1f, 5f, 3f),
        new L("SM_Canister", -4.3f, 3.6f, 5.05f, 80f),
        new L("SM_PowerCable", 0.8f, 3.6f, 5.2f, 90f),
        new L("SM_Crate", 3.6f, 3.6f, 5.1f, -12f, 3f),
        // loading dock (top 0.6, x -2.6..2.6); the shutter gap x -1.6..1.6 stays clear at the wall
        new L("SM_Crate", -2.0f, 0.6f, 5.9f, 12f, 3f),
        new L("SM_Crate", -2.0f, 1.32f, 5.9f, -6f, 3f),
        new L("SM_Crate", -1.1f, 0.6f, 6.15f, -10f, 3f),
        new L("SM_Barrel", 2.0f, 0.6f, 5.8f, 0f),
        // ground in front
        new L("SM_ToolCart", 4.6f, 0f, 5.2f, 190f),
        new L("SM_Compressor_Broken", -4.0f, 0f, 5.3f, 170f),
    };

    static string log;
    static void Log(string s) { log += s + "\n"; }

    [MenuItem("Tools/The Last Expedition/Research Station/Place Facility Props Around Station (open scene)")]
    public static void Run()
    {
        log = "";
        try { Place(); }
        catch (Exception e) { Log("ERROR " + e); }
        File.WriteAllText(LogPath, log);
        Debug.Log("[FacilityPropsMap] " + log);
    }

    static void Place()
    {
        var scene = SceneManager.GetActiveScene();
        Transform station = null;
        foreach (var go in scene.GetRootGameObjects())
        {
            if (go.name == StationRootName || go.name == CampRootName) { UnityEngine.Object.DestroyImmediate(go); continue; }
            if (station == null && go.name.StartsWith("PF_ResearchStation")) station = go.transform;
        }
        if (station == null) throw new Exception("No PF_ResearchStation in the open scene " + scene.name);
        float S = station.lossyScale.x;
        Log($"station {station.name} pos {station.position} yaw {station.eulerAngles.y:0.##} scale {S}");

        var m = JsonUtility.FromJson<Manifest>(File.ReadAllText(ManifestPath));

        // ---- inside / around the station: manifest layout in station space ----
        var sroot = new GameObject(StationRootName);
        SceneManager.MoveGameObjectToScene(sroot, scene);
        int n = 0;
        foreach (var me in m.models)
        {
            var inst = Spawn(me.fbx, me.name, sroot.transform, me.scale, me.pitch, me.yaw, !IsLight(me));
            if (inst == null) continue;
            var b = WorldBounds(inst);
            var target = new Vector3(me.position[0], me.position[1], me.position[2]);
            bool top = me.anchor == "top";
            inst.transform.position = target - new Vector3(b.center.x, top ? b.max.y : b.min.y, b.center.z);
            if (me.light != null && me.light.Length >= 2) AddLight(inst, WorldBounds(inst), me.light, S);
            n++;
        }
        n += PlaceLayout(sroot.transform, "First Floor", FirstFloor);
        n += PlaceLayout(sroot.transform, "Walkway And Dock", Outside);
        sroot.transform.SetPositionAndRotation(station.position, station.rotation);
        sroot.transform.localScale = station.lossyScale;
        Log($"{StationRootName}: {n} props");

        // ---- camp: grouped props dropped on the ground ----
        var croot = new GameObject(CampRootName);
        SceneManager.MoveGameObjectToScene(croot, scene);
        // obstacles: buildings / tents of the abandoned-facility areas, the station, and props placed so far
        var obstacles = new List<Bounds>();
        foreach (var go in scene.GetRootGameObjects())
        {
            if (go.name.StartsWith("Abandoned Facility"))
                foreach (Transform ch in go.transform) { var ob = WorldBounds(ch.gameObject); if (ob.size != Vector3.zero) obstacles.Add(ob); }
        }
        obstacles.Add(WorldBounds(station.gameObject));
        n = 0;
        foreach (var c in Camp)
        {
            var inst = Spawn(Models + c.m + ".fbx", c.m, croot.transform, c.s * S, 0f, c.yaw, true);
            if (inst == null) continue;
            var b = WorldBounds(inst);
            inst.transform.position += new Vector3(c.x - b.center.x, 0f, c.z - b.center.z);
            // push out of any building / tent / earlier prop footprint
            int moves = 0;
            for (; moves < 40; moves++)
            {
                b = WorldBounds(inst);
                Bounds? hitB = null;
                foreach (var ob in obstacles) if (OverlapXZ(b, ob, 0.4f)) { hitB = ob; break; }
                if (hitB == null) break;
                var away = new Vector3(b.center.x - hitB.Value.center.x, 0f, b.center.z - hitB.Value.center.z);
                if (away.sqrMagnitude < 0.01f) away = Vector3.right;
                inst.transform.position += away.normalized * 0.75f;
            }
            b = WorldBounds(inst);
            if (!GroundY(b.center, croot.transform, out float gy)) { Log($"no ground under {c.m}"); UnityEngine.Object.DestroyImmediate(inst); continue; }
            inst.transform.position += new Vector3(0f, gy - b.min.y - 0.02f, 0f);
            b = WorldBounds(inst);
            obstacles.Add(b);
            Log($"  {c.m} at {b.center} (pushed {moves * 0.75f:0.#} m)");
            n++;
        }
        Log($"{CampRootName}: {n} props");

        EditorSceneManager.MarkSceneDirty(scene);
        Log("scene marked dirty (not saved)");
    }

    static bool IsLight(ModelEntry me) => me.anchor == "top";

    // places a layout while the station root is still at the origin (identity), like the manifest props
    static int PlaceLayout(Transform sroot, string group, L[] layout)
    {
        var g = new GameObject(group).transform;
        g.SetParent(sroot, false);
        int n = 0;
        foreach (var e in layout)
        {
            var inst = Spawn(Models + e.m + ".fbx", e.m, g, e.s, 0f, e.yaw, true);
            if (inst == null) continue;
            var b = WorldBounds(inst);
            inst.transform.position = e.p - new Vector3(b.center.x, b.min.y, b.center.z);
            n++;
        }
        Log($"  {group}: {n} props");
        return n;
    }

    static GameObject Spawn(string fbx, string name, Transform parent, float scale, float pitch, float yaw, bool collider)
    {
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
        if (asset == null) { Log("cannot load " + fbx); return null; }
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(asset, parent.gameObject.scene);
        inst.name = name;
        inst.transform.SetParent(parent, false);
        inst.transform.localPosition = Vector3.zero;
        inst.transform.localRotation = Quaternion.identity;
        if (collider)
        {
            // box in the model's own local space (FBX roots can carry a 0.01 scale)
            var lb = LocalBounds(inst.transform);
            var bc = inst.AddComponent<BoxCollider>();
            bc.center = lb.center;
            bc.size = lb.size;
        }
        inst.transform.localScale *= scale > 0f ? scale : 1f;
        inst.transform.rotation = parent.rotation * Quaternion.Euler(pitch, yaw, 0f);
        GameObjectUtility.SetStaticEditorFlags(inst, StaticEditorFlags.BatchingStatic | StaticEditorFlags.ContributeGI |
                                                     StaticEditorFlags.OccludeeStatic | StaticEditorFlags.ReflectionProbeStatic);
        return inst;
    }

    static Bounds LocalBounds(Transform t)
    {
        var w2l = t.worldToLocalMatrix;
        bool any = false; var lb = new Bounds();
        foreach (var mf in t.GetComponentsInChildren<MeshFilter>())
        {
            if (mf.sharedMesh == null) continue;
            var mb = mf.sharedMesh.bounds;
            var m = w2l * mf.transform.localToWorldMatrix;
            for (int i = 0; i < 8; i++)
            {
                var p = m.MultiplyPoint3x4(new Vector3(i % 2 == 0 ? mb.min.x : mb.max.x, (i / 2) % 2 == 0 ? mb.min.y : mb.max.y, i / 4 == 0 ? mb.min.z : mb.max.z));
                if (!any) { lb = new Bounds(p, Vector3.zero); any = true; } else lb.Encapsulate(p);
            }
        }
        return lb;
    }

    static Bounds WorldBounds(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        var b = rs.Length > 0 ? rs[0].bounds : new Bounds(go.transform.position, Vector3.zero);
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    static bool OverlapXZ(Bounds a, Bounds b, float pad) =>
        a.min.x < b.max.x + pad && a.max.x > b.min.x - pad && a.min.z < b.max.z + pad && a.max.z > b.min.z - pad;

    // terrain height first (roofs and tents must not count as ground), raycast as a fallback
    static bool GroundY(Vector3 p, Transform ignore, out float y)
    {
        foreach (var t in Terrain.activeTerrains)
        {
            var tp = t.transform.position; var sz = t.terrainData.size;
            if (p.x < tp.x || p.z < tp.z || p.x > tp.x + sz.x || p.z > tp.z + sz.z) continue;
            y = t.SampleHeight(p) + tp.y;
            return true;
        }
        Physics.SyncTransforms();
        bool ok = Ground(p, ignore, out var hit);
        y = hit.y;
        return ok;
    }

    static bool Ground(Vector3 xz, Transform ignore, out Vector3 point)
    {
        point = default;
        var hits = Physics.RaycastAll(new Vector3(xz.x, 500f, xz.z), Vector3.down, 1000f, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MinValue;
        foreach (var h in hits)
        {
            if (h.transform.IsChildOf(ignore)) continue;
            if (h.point.y > best) { best = h.point.y; point = h.point; }
        }
        return best > float.MinValue;
    }

    static void AddLight(GameObject inst, Bounds b, float[] l, float scale)
    {
        var go = new GameObject("Light");
        go.transform.SetParent(inst.transform, false);
        go.transform.position = new Vector3(b.center.x, b.min.y - 0.05f, b.center.z);
        var lt = go.AddComponent<Light>();
        lt.type = LightType.Point;
        lt.range = l[0] * scale;
        lt.intensity = l[1];
        lt.color = new Color(0.92f, 0.97f, 1f);
        lt.shadows = LightShadows.None;   // big open map: shadowed point lights overflow the shadow atlas
        if (l.Length > 2 && l[2] > 0.5f)
        {
            var f = go.AddComponent<FlickeringLight>();
            f.glowRenderers = inst.GetComponentsInChildren<Renderer>();
            f.emissionColor = Color.white * 3f;
        }
    }
}

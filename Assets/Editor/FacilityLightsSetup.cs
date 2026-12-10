using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools > The Last Expedition > Radio Quest > Add Facility Lights (open scene)
///
/// Puts ceiling tube lights in the research station of the radio quest (the PF_ResearchStation nearest the
/// radio, or the one you selected): 3 on the ground floor, 3 on the first floor. A "Facility Lights" root with
/// FacilityPower keeps them - and every other light inside the building - OFF until the generator is started,
/// then they flicker on. Rebuilt each run. Report: Temp/FacilityLightsSetup.txt
/// </summary>
public static class FacilityLightsSetup
{
    const string RootName = "Facility Lights";
    const string MatDir = "Assets/Building/FacilityProps/Quest/Materials";

    // station layout (build_station.py, metres): 20 x 9 m, ground floor 0.6 - 3.45, first floor 3.6 - 7.0
    static readonly float[] Along = { -7f, 0f, 7f };
    static readonly float[] FloorTop = { 0.6f, 3.6f };
    static readonly float[] CeilingFallback = { 3.3f, 6.8f };

    [MenuItem("Tools/The Last Expedition/Radio Quest/Add Facility Lights (open scene)")]
    public static void Run()
    {
        if (EditorApplication.isPlaying) { EditorUtility.DisplayDialog("Facility Lights", "Exit Play mode first.", "OK"); return; }
        var log = new StringBuilder();
        string result = Build(log);
        File.WriteAllText("Temp/FacilityLightsSetup.txt", log.ToString());
        Debug.Log("[Facility Lights] " + result + "\n" + log);
        EditorUtility.DisplayDialog("Facility Lights", result + "\n\nSave the scene (Ctrl+S).", "OK");
    }

    static Transform FindStation(StringBuilder log)
    {
        if (Selection.activeTransform != null)
            for (Transform t = Selection.activeTransform; t != null; t = t.parent)
                if (t.name.StartsWith("PF_ResearchStation")) return t;

        var stations = new List<Transform>();
        foreach (Transform t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            if (t.name.StartsWith("PF_ResearchStation") && (t.parent == null || !t.parent.name.StartsWith("PF_ResearchStation")))
                stations.Add(t);
        if (stations.Count == 0) return null;

        RadioQuestPart radio = RadioQuestPart.Find("Panel");
        Vector3 near = radio != null ? radio.transform.position : stations[0].position;
        stations.Sort((a, b) => (a.position - near).sqrMagnitude.CompareTo((b.position - near).sqrMagnitude));
        foreach (Transform s in stations) log.AppendLine($"  station {s.name} {(s.position - near).magnitude:0.#} m from the radio");
        return stations[0];
    }

    static string Build(StringBuilder log)
    {
        Transform station = FindStation(log);
        if (station == null) return "No PF_ResearchStation in the open scene.";

        foreach (GameObject go in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
            if (go.name == RootName) Undo.DestroyObjectImmediate(go);

        // station-local bounds (local units = metres before the station's scale)
        Bounds lb = new Bounds(); bool any = false;
        foreach (Renderer r in station.GetComponentsInChildren<Renderer>())
        {
            Bounds wb = r.bounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 c = new Vector3(i % 2 == 0 ? wb.min.x : wb.max.x, (i / 2) % 2 == 0 ? wb.min.y : wb.max.y, i / 4 == 0 ? wb.min.z : wb.max.z);
                Vector3 p = station.InverseTransformPoint(c);
                if (!any) { lb = new Bounds(p, Vector3.zero); any = true; } else lb.Encapsulate(p);
            }
        }
        if (!any) return $"{station.name} has no renderers.";
        bool longIsX = lb.size.x >= lb.size.z;
        float S = station.lossyScale.y;
        // local units per metre (the station is ~21.2 m long with the roof overhang), in case the model is scaled inside
        float k = Mathf.Max(lb.size.x, lb.size.z) / 21.2f;
        if (k < 0.2f || k > 5f) k = 1f;
        S *= k;
        log.AppendLine($"station {station.name}: local size {lb.size}, long axis {(longIsX ? "X" : "Z")}, units/m {k:0.###}, world scale {S:0.###}");

        Material off = Mat("M_FacilityTube_Off", new Color(0.55f, 0.56f, 0.55f), Color.black);
        Material on = Mat("M_FacilityTube_On", new Color(0.95f, 0.95f, 0.9f), new Color(1f, 0.95f, 0.82f) * 3f);

        var root = new GameObject(RootName);
        Undo.RegisterCreatedObjectUndo(root, "Facility Lights");
        root.transform.position = station.position;
        var fixtures = new List<Renderer>();
        Physics.SyncTransforms();

        for (int f = 0; f < FloorTop.Length; f++)
        {
            foreach (float a in Along)
            {
                Vector3 local = new Vector3(lb.center.x, lb.min.y + (FloorTop[f] + 1.4f) * k, lb.center.z);
                if (longIsX) local.x += a * k; else local.z += a * k;
                Vector3 start = station.TransformPoint(local);
                Vector3 up = station.up;

                Vector3 ceiling = station.TransformPoint(new Vector3(local.x, lb.min.y + (CeilingFallback[f] + 0.12f) * k, local.z));
                if (Physics.Raycast(start, up, out RaycastHit hit, 3f * S, ~0, QueryTriggerInteraction.Ignore)
                    && !hit.transform.IsChildOf(root.transform))
                    ceiling = hit.point;
                Vector3 pos = ceiling - up * 0.06f * S;

                // the tube fixture (a thin bar across the room)
                var tube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                tube.name = $"Ceiling Light {(f == 0 ? "Ground" : "First")} {fixtures.Count % 3 + 1}";
                Object.DestroyImmediate(tube.GetComponent<Collider>());
                tube.transform.SetParent(root.transform, true);
                tube.transform.position = pos;
                Vector3 across = longIsX ? station.forward : station.right;   // tubes run across the building
                tube.transform.rotation = Quaternion.LookRotation(across, up);
                tube.transform.localScale = new Vector3(0.14f, 0.05f, 1.3f) * S;
                var mr = tube.GetComponent<MeshRenderer>();
                mr.sharedMaterial = off;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                fixtures.Add(mr);

                var lgo = new GameObject("Light");
                lgo.transform.SetParent(tube.transform, false);
                lgo.transform.position = pos - up * 0.12f * S;
                var lt = lgo.AddComponent<Light>();
                lt.type = LightType.Point;
                lt.range = 8f * S;
                lt.intensity = 2.5f;
                lt.color = new Color(1f, 0.95f, 0.85f);
                lt.shadows = LightShadows.None;   // many point lights on a big map: no shadow atlas overflow
                log.AppendLine($"  {tube.name} at {pos} (ceiling {(ceiling == hit.point ? "found" : "estimated")})");
            }
        }

        var power = root.AddComponent<FacilityPower>();
        power.building = station;
        power.fixtures = fixtures.ToArray();
        power.offMaterial = off;
        power.onMaterial = on;

        EditorSceneManager.MarkSceneDirty(root.scene);
        Selection.activeGameObject = root;
        return $"Added {fixtures.Count} ceiling lights in {station.name}. They (and every other light inside it) stay off until the generator is started.";
    }

    static Material Mat(string name, Color baseColor, Color emission)
    {
        string path = $"{MatDir}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        bool isNew = m == null;
        if (isNew)
        {
            if (!AssetDatabase.IsValidFolder(MatDir)) Directory.CreateDirectory(MatDir);
            m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        }
        m.SetColor("_BaseColor", baseColor);
        m.SetFloat("_Smoothness", 0.4f);
        if (emission.maxColorComponent > 0f)
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", emission);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }
        else
        {
            m.DisableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", Color.black);
        }
        if (isNew) AssetDatabase.CreateAsset(m, path); else EditorUtility.SetDirty(m);
        return m;
    }
}

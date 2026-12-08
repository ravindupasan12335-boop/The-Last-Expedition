using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Radio repair quest (7 stages) models, from Blender/ResearchBuilding/scripts/build_radio_quest.py.
///
/// Tools > The Last Expedition > Radio Quest > Import Models + Place In Open Scene:
///   1. URP materials (Quest/Materials, named like the Blender materials) and the FBX import settings
///   2. a prefab per part (Quest/Prefabs/PF_...), BoxCollider + RadioQuestPart; the Fuse is an inventory pickup
///   3. in the open scene (MAP_Udula) a "Radio Quest" root, rebuilt each run, with every part fitted to the radio,
///      battery and generator of the "facility" group:
///        radio top      service frame + maintenance panel + 4 screws; inside: terminal block, broken wires
///                       (fixed ones hidden), fuse holder with the burnt fuse; frequency dial + needle
///        desk           battery bay beside the radio, spare Fuse pickup on the other side
///        generator      fuel cap on top, terminal box with 3 loose bolts, start switch + lever, status lamp
///        outside        bent antenna mast (straight one hidden) with 4 loose bolts and the loose cable
///   Select a radio and/or a generator first to fit the parts to those instead.
/// The scene is only marked changed: check it, move anything you like, then save. Report: Temp/RadioQuestSetup.txt
/// </summary>
public static class RadioQuestSetup
{
    const string Root = "Assets/Building/FacilityProps/Quest";
    const string ModelDir = Root + "/Models", MatDir = Root + "/Materials", PrefabDir = Root + "/Prefabs";
    const string PropsModels = "Assets/Building/FacilityProps/Models/";

    static readonly StringBuilder log = new StringBuilder();

    // ------------------------------------------------------------------ materials (match the Blender script)
    struct MatDef { public Color c; public float metal, rough, alpha; public bool emit; }
    static MatDef D(float r, float g, float b, float metal, float rough, float alpha = 1f, bool emit = false) =>
        new MatDef { c = new Color(r, g, b), metal = metal, rough = rough, alpha = alpha, emit = emit };

    static readonly Dictionary<string, MatDef> Mats = new Dictionary<string, MatDef>
    {
        { "RQ_RadioPaint", D(0.16f, 0.17f, 0.14f, 0.3f, 0.55f) }, { "RQ_Steel", D(0.55f, 0.56f, 0.57f, 1f, 0.35f) },
        { "RQ_DarkSteel", D(0.12f, 0.12f, 0.13f, 1f, 0.45f) },    { "RQ_Rust", D(0.33f, 0.17f, 0.08f, 0.4f, 0.85f) },
        { "RQ_Brass", D(0.78f, 0.6f, 0.25f, 1f, 0.3f) },          { "RQ_Copper", D(0.85f, 0.45f, 0.25f, 1f, 0.3f) },
        { "RQ_Bakelite", D(0.05f, 0.045f, 0.04f, 0f, 0.4f) },     { "RQ_Rubber", D(0.03f, 0.03f, 0.03f, 0f, 0.8f) },
        { "RQ_WireRed", D(0.55f, 0.05f, 0.04f, 0f, 0.45f) },      { "RQ_WireBlue", D(0.05f, 0.15f, 0.55f, 0f, 0.45f) },
        { "RQ_WireYellow", D(0.75f, 0.6f, 0.05f, 0f, 0.45f) },    { "RQ_DuctTape", D(0.42f, 0.43f, 0.44f, 0.2f, 0.55f) },
        { "RQ_Glass", D(0.85f, 0.9f, 0.92f, 0f, 0.05f, 0.35f) },  { "RQ_GlassBurnt", D(0.08f, 0.07f, 0.06f, 0f, 0.3f, 0.85f) },
        { "RQ_DialFace", D(0.85f, 0.8f, 0.65f, 0f, 0.6f) },       { "RQ_Ink", D(0.04f, 0.04f, 0.04f, 0f, 0.7f) },
        { "RQ_NeedleRed", D(0.7f, 0.06f, 0.04f, 0.2f, 0.4f) },    { "RQ_YellowPaint", D(0.75f, 0.55f, 0.05f, 0.2f, 0.6f) },
        { "RQ_RedPaint", D(0.5f, 0.05f, 0.03f, 0.2f, 0.5f) },     { "RQ_Galvanized", D(0.5f, 0.52f, 0.5f, 1f, 0.55f) },
        { "RQ_LampOff", D(0.25f, 0.2f, 0.1f, 0f, 0.2f) },         { "RQ_LampOn", D(1f, 0.75f, 0.3f, 0f, 0.2f, 1f, true) },
        { "RQ_Concrete", D(0.35f, 0.34f, 0.32f, 0f, 0.9f) },
    };

    // part -> (stage, role, pickup)
    static readonly Dictionary<string, (int stage, string role)> Parts = new Dictionary<string, (int, string)>
    {
        { "SM_RQ_MaintenancePanel", (1, "Panel") },           { "SM_RQ_PanelScrew", (1, "PanelScrew") },
        { "SM_RQ_ServiceFrame", (1, "ServiceFrame") },
        { "SM_RQ_TerminalBlock", (2, "TerminalBlock") },      { "SM_RQ_Wires_Broken", (2, "WiresBroken") },
        { "SM_RQ_Wires_Fixed", (2, "WiresFixed") },
        { "SM_RQ_FuseHolder", (3, "FuseHolder") },            { "SM_RQ_Fuse", (3, "SpareFuse") },
        { "SM_RQ_Fuse_Burnt", (3, "BurntFuse") },
        { "SM_RQ_GenFuelCap", (4, "GenFuelCap") },            { "SM_RQ_GenTerminalBox", (4, "GenTerminalBox") },
        { "SM_RQ_GenBolt", (4, "GenBolt") },                  { "SM_RQ_GenStartSwitch", (4, "GenStartSwitch") },
        { "SM_RQ_GenLever", (4, "GenLever") },                { "SM_RQ_StatusLamp_Off", (4, "StatusLampOff") },
        { "SM_RQ_StatusLamp_On", (4, "StatusLampOn") },
        { "SM_RQ_BatteryBay", (5, "BatteryBay") },
        { "SM_RQ_AntennaMast_Bent", (6, "AntennaBent") },     { "SM_RQ_AntennaMast_Straight", (6, "AntennaStraight") },
        { "SM_RQ_AntennaBolt", (6, "AntennaBolt") },          { "SM_RQ_AntennaCable_Loose", (6, "AntennaCableLoose") },
        { "SM_RQ_AntennaCable_Connected", (6, "AntennaCableConnected") },
        { "SM_RQ_FrequencyDial", (7, "FrequencyDial") },      { "SM_RQ_DialNeedle", (7, "DialNeedle") },
    };

    [MenuItem("Tools/The Last Expedition/Radio Quest/Import Models + Place In Open Scene")]
    public static void Run()
    {
        if (EditorApplication.isPlaying) { EditorUtility.DisplayDialog("Radio Quest", "Exit Play mode first.", "OK"); return; }
        log.Clear();
        try
        {
            EditorUtility.DisplayProgressBar("Radio Quest", "Materials", 0.1f);
            MakeMaterials();
            EditorUtility.DisplayProgressBar("Radio Quest", "Models", 0.3f);
            ImportModels();
            EditorUtility.DisplayProgressBar("Radio Quest", "Prefabs", 0.6f);
            MakePrefabs();
            EditorUtility.DisplayProgressBar("Radio Quest", "Scene", 0.85f);
            string placed = Place();
            File.WriteAllText("Temp/RadioQuestSetup.txt", log.ToString());
            Debug.Log("[Radio Quest] " + placed + "\n" + log);
            EditorUtility.DisplayDialog("Radio Quest", placed + "\n\nSave the scene when it looks right.\nReport: Temp/RadioQuestSetup.txt", "OK");
        }
        finally { EditorUtility.ClearProgressBar(); }
    }

    // ------------------------------------------------------------------ 1. materials + import
    static void MakeMaterials()
    {
        Directory.CreateDirectory(MatDir);
        Shader lit = Shader.Find("Universal Render Pipeline/Lit");
        foreach (var kv in Mats)
        {
            string path = $"{MatDir}/{kv.Key}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool isNew = m == null;
            if (isNew) m = new Material(lit);
            else m.shader = lit;
            MatDef d = kv.Value;
            m.SetColor("_BaseColor", new Color(d.c.r, d.c.g, d.c.b, d.alpha));
            m.SetFloat("_Metallic", d.metal);
            m.SetFloat("_Smoothness", 1f - d.rough);
            if (d.alpha < 1f)
            {
                m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f);
                m.SetOverrideTag("RenderType", "Transparent");
                m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_ZWrite", 0f);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.renderQueue = (int)RenderQueue.Transparent;
            }
            if (d.emit)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", d.c * 4f);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            if (isNew) AssetDatabase.CreateAsset(m, path); else EditorUtility.SetDirty(m);
        }
        AssetDatabase.SaveAssets();
        log.AppendLine($"Materials: {Mats.Count} in {MatDir}");
    }

    static void ImportModels()
    {
        AssetDatabase.Refresh();
        foreach (string name in Parts.Keys)
        {
            string path = $"{ModelDir}/{name}.fbx";
            var imp = AssetImporter.GetAtPath(path) as ModelImporter;
            if (imp == null) { log.AppendLine("MISSING model " + path); continue; }
            imp.useFileScale = true; imp.globalScale = 1f;
            imp.importCameras = false; imp.importLights = false;
            imp.animationType = ModelImporterAnimationType.None; imp.importAnimation = false;
            imp.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            imp.SearchAndRemapMaterials(ModelImporterMaterialName.BasedOnMaterialName, ModelImporterMaterialSearch.RecursiveUp);
            imp.SaveAndReimport();
            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (model != null) log.AppendLine($"  {name}: size {Size(model):F3} m");
        }
    }

    static Vector3 Size(GameObject model)
    {
        bool any = false; Bounds b = default;
        foreach (MeshFilter mf in model.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.sharedMesh == null) continue;
            Bounds mb = mf.sharedMesh.bounds;
            Vector3 s = Vector3.Scale(mb.size, mf.transform.lossyScale);
            if (!any) { b = new Bounds(Vector3.zero, s); any = true; } else b.Encapsulate(new Bounds(Vector3.zero, s));
        }
        return b.size;
    }

    // ------------------------------------------------------------------ axes of a part (from its FRONT/UP/RIGHT markers)
    struct Axes { public Vector3 F, U, R; public bool ok; }
    static readonly Dictionary<string, Axes> axesCache = new Dictionary<string, Axes>();

    static Axes AxesOf(string part)
    {
        if (axesCache.TryGetValue(part, out Axes a)) return a;
        GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelDir}/{part}.fbx");
        a = new Axes { F = Vector3.forward, U = Vector3.up, R = Vector3.right };
        if (model != null)
        {
            Transform f = Deep(model.transform, "FRONT"), u = Deep(model.transform, "UP"), r = Deep(model.transform, "RIGHT");
            if (f != null && u != null && r != null)
            {
                Transform t = model.transform;
                a.F = t.InverseTransformPoint(f.position).normalized;
                a.U = t.InverseTransformPoint(u.position).normalized;
                a.R = t.InverseTransformPoint(r.position).normalized;
                a.ok = true;
            }
        }
        axesCache[part] = a;
        return a;
    }

    static Transform Deep(Transform t, string name)
    {
        if (t.name == name) return t;
        foreach (Transform c in t) { Transform f = Deep(c, name); if (f != null) return f; }
        return null;
    }

    /// <summary>A point given in Blender coordinates of the part (metres) -> the part's own local space.</summary>
    static Vector3 BlenderLocal(string part, Vector3 b)
    {
        Axes a = AxesOf(part);
        return a.R * b.x - a.F * b.y + a.U * b.z;   // FRONT marker sits at Blender (0,-1,0)
    }

    // ------------------------------------------------------------------ 2. prefabs
    static void MakePrefabs()
    {
        Directory.CreateDirectory(PrefabDir);
        axesCache.Clear();
        foreach (var kv in Parts)
        {
            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelDir}/{kv.Key}.fbx");
            if (model == null) continue;
            AxesOf(kv.Key);   // read markers before they are stripped from the copy
            GameObject go = Object.Instantiate(model);
            go.name = kv.Key.Replace("SM_RQ_", "PF_");
            foreach (string m in new[] { "FRONT", "UP", "RIGHT" })
            {
                Transform t = Deep(go.transform, m);
                if (t != null) Object.DestroyImmediate(t.gameObject);
            }
            if (go.GetComponent<Collider>() == null) FitBox(go.AddComponent<BoxCollider>());
            var part = go.AddComponent<RadioQuestPart>();
            part.stage = kv.Value.stage; part.role = kv.Value.role;

            if (kv.Key == "SM_RQ_Fuse")   // the spare fuse is an inventory item, picked up with F
            {
                var rb = go.AddComponent<Rigidbody>(); rb.mass = 0.05f;
                var lift = go.AddComponent<LiftableObject>(); lift.objectName = "Fuse"; lift.weight = 0.05f;
                var item = go.AddComponent<InventoryItemObject>();
                item.displayName = "Fuse"; item.itemName = "Fuse"; item.amount = 1; item.breakable = false;
            }
            PrefabUtility.SaveAsPrefabAsset(go, $"{PrefabDir}/{go.name}.prefab");
            Object.DestroyImmediate(go);
        }
        log.AppendLine($"Prefabs: {Parts.Count} in {PrefabDir}");
    }

    static void FitBox(BoxCollider box)
    {
        Transform root = box.transform; bool any = false; Bounds b = default;
        foreach (MeshFilter mf in root.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.sharedMesh == null) continue;
            Matrix4x4 m = root.worldToLocalMatrix * mf.transform.localToWorldMatrix;
            Bounds mb = mf.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 p = m.MultiplyPoint3x4(mb.center + Vector3.Scale(mb.extents, Corner(i)));
                if (!any) { b = new Bounds(p, Vector3.zero); any = true; } else b.Encapsulate(p);
            }
        }
        if (!any) return;
        box.center = b.center;
        box.size = Vector3.Max(b.size, Vector3.one * 0.01f);
    }

    static Vector3 Corner(int i) => new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1);

    // ------------------------------------------------------------------ 3. placing in the scene
    /// <summary>A frame in the world: origin + the directions the part's front / up should face, and its scale.</summary>
    struct Frame { public Vector3 o, F, U, R; public float k; }

    static Frame Fr(Vector3 o, Vector3 front, Vector3 up, float k)
    {
        front.Normalize(); up = Vector3.ProjectOnPlane(up, front).normalized;
        return new Frame { o = o, F = front, U = up, R = Vector3.Cross(up, front), k = k };
    }

    /// <summary>Point in a frame, given in the frame's own (right, up, front) metres before scaling.</summary>
    static Vector3 At(Frame f, float r, float u, float fw) => f.o + (f.R * r + f.U * u + f.F * fw) * f.k;

    static GameObject Put(Transform parent, string part, Vector3 pos, Vector3 front, Vector3 up, float k, bool active = true, string name = null)
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabDir}/{part.Replace("SM_RQ_", "PF_")}.prefab");
        if (prefab == null) { log.AppendLine("MISSING prefab for " + part); return null; }
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        Axes a = AxesOf(part);
        front.Normalize(); up = Vector3.ProjectOnPlane(up, front).normalized;
        go.transform.rotation = Quaternion.LookRotation(front, up) * Quaternion.Inverse(Quaternion.LookRotation(a.F, a.U));
        go.transform.position = pos;
        go.transform.localScale = go.transform.localScale * k / Mathf.Max(1e-6f, parent.lossyScale.x);
        if (name != null) go.name = name;
        go.SetActive(active);
        Undo.RegisterCreatedObjectUndo(go, "Radio Quest");
        return go;
    }

    /// <summary>World position of a point given in a placed part's Blender coordinates.</summary>
    static Vector3 OnPart(GameObject placed, string part, Vector3 blender) =>
        placed.transform.TransformPoint(BlenderLocal(part, blender));

    static string Place()
    {
        var scene = EditorSceneManager.GetActiveScene();
        GameObject radio = Pick("SM_Radio", true);
        GameObject gen = Pick("SM_Generator", false);
        GameObject battery = Pick("SM_RadioBattery", false);
        if (radio == null) return "No SM_Radio in the open scene: open MAP_Udula (or select a radio) and run again.";

        GameObject old = GameObject.Find("Radio Quest");
        if (old != null) Undo.DestroyObjectImmediate(old);
        var root = new GameObject("Radio Quest");
        Undo.RegisterCreatedObjectUndo(root, "Radio Quest");
        SceneManagerMove(root, radio);
        Transform rq = root.transform;

        // ---- the radio: oriented box from its meshes; front = the side the knobs are on
        RadioBox rb = Measure(radio);
        float k = rb.width / 0.351f;   // MR300 is 0.351 m wide
        log.AppendLine($"Radio '{Path(radio.transform)}': {rb.width:F3} x {rb.height:F3} x {rb.depth:F3} m (w x h x d), scale x{k:F2}, front {rb.F}");

        Vector3 top = rb.center + rb.U * (rb.height / 2f);
        // top: x along the radio's width (R), z along its depth (F); service frame in the back half
        Frame topF = Fr(top, rb.F, rb.U, k);
        Transform radioGrp = new GameObject("Radio (stages 1-3, 7)").transform;
        radioGrp.SetParent(rq, false);
        Undo.RegisterCreatedObjectUndo(radioGrp.gameObject, "Radio Quest");

        // service frame lies on top: its front (open side) faces up, its height (Blender Z) runs front-back
        Vector3 frameO = At(topF, 0f, 0f, -0.07f);
        Put(radioGrp, "SM_RQ_ServiceFrame", frameO, rb.U, rb.F, k);
        var panel = Put(radioGrp, "SM_RQ_MaintenancePanel", frameO + rb.U * (0.045f + 0.003f) * k, rb.U, rb.F, k);
        if (panel != null)
            foreach (var (x, z) in new[] { (-0.135f, 0.038f), (0.135f, 0.038f), (-0.135f, -0.038f), (0.135f, -0.038f) })
                Put(radioGrp, "SM_RQ_PanelScrew", OnPart(panel, "SM_RQ_MaintenancePanel", new Vector3(x, -0.003f, z)), rb.U, rb.F, k,
                    true, "Panel Screw");
        // inside the frame (on its floor): terminal block + wires on the right, fuse holder on the left
        Vector3 floor = frameO + rb.U * 0.004f * k;
        Vector3 blockO = floor + rb.R * 0.06f * k + rb.U * 0.015f * k;
        Put(radioGrp, "SM_RQ_TerminalBlock", blockO, rb.U, rb.F, k);
        Put(radioGrp, "SM_RQ_Wires_Broken", blockO, rb.U, rb.F, k);
        Put(radioGrp, "SM_RQ_Wires_Fixed", blockO, rb.U, rb.F, k, false);
        Vector3 holderO = floor + rb.R * (-0.11f) * k + rb.U * 0.002f * k;
        var holder = Put(radioGrp, "SM_RQ_FuseHolder", holderO, rb.U, rb.F, k);
        if (holder != null)   // the burnt fuse sits in the holder body, along its axis (up)
            Put(radioGrp, "SM_RQ_Fuse_Burnt", OnPart(holder, "SM_RQ_FuseHolder", new Vector3(0, -0.02f, 0)), rb.F, rb.R, k, true, "Burnt Fuse");
        // tuning dial flat on top, front-right corner
        Vector3 dialO = At(topF, 0.1f, 0.004f, 0.11f);
        // 12 o'clock points away from a player standing at the radio's front
        Put(radioGrp, "SM_RQ_FrequencyDial", dialO, rb.U, -rb.F, k);
        Put(radioGrp, "SM_RQ_DialNeedle", dialO, rb.U, -rb.F, k);

        // ---- desk: battery bay beside the radio, spare fuse on the other side
        float kb = 1f;
        if (battery != null)
        {
            RadioBox bb = Measure(battery);
            kb = Mathf.Clamp(Mathf.Max(bb.width, bb.depth) / 0.349f, 0.3f, 3f);
            log.AppendLine($"Battery '{Path(battery.transform)}': longest side {Mathf.Max(bb.width, bb.depth):F3} m -> bay scale x{kb:F2}");
        }
        Transform deskGrp = new GameObject("Desk (stages 3, 5)").transform;
        deskGrp.SetParent(rq, false);
        Undo.RegisterCreatedObjectUndo(deskGrp.gameObject, "Radio Quest");
        Vector3 desk = rb.center - rb.U * (rb.height / 2f);
        Vector3 bayO = desk + rb.R * (rb.width / 2f + 0.03f * k + 0.19f * kb) + rb.U * 0.001f;
        Put(deskGrp, "SM_RQ_BatteryBay", bayO, rb.F, rb.U, kb);   // tray: Blender Z up, front = radio front
        Vector3 fuseO = desk - rb.R * (rb.width / 2f + 0.08f * k) + rb.F * 0.05f * k + rb.U * 0.004f * kb;
        Put(deskGrp, "SM_RQ_Fuse", fuseO, rb.F, rb.U, kb, true, "Fuse (spare, pickup)");

        // ---- generator
        if (gen != null)
        {
            Transform genGrp = new GameObject("Generator (stage 4)").transform;
            genGrp.SetParent(rq, false);
            Undo.RegisterCreatedObjectUndo(genGrp.gameObject, "Radio Quest");
            Bounds g = WorldBounds(gen);
            Vector3 toRadio = Vector3.ProjectOnPlane(rb.center - g.center, Vector3.up);
            Vector3 gF = toRadio.sqrMagnitude > 1e-4f ? toRadio.normalized : Vector3.forward;   // generator side facing the station
            Vector3 gR = Vector3.Cross(Vector3.up, gF);
            float halfR = Mathf.Abs(Vector3.Dot(g.extents, Abs(gR))), halfF = Mathf.Abs(Vector3.Dot(g.extents, Abs(gF)));
            float kg = Mathf.Clamp(g.size.y / 0.8f, 0.6f, 1.6f);
            log.AppendLine($"Generator '{Path(gen.transform)}': {g.size:F2} m, parts x{kg:F2}");

            Put(genGrp, "SM_RQ_GenFuelCap", new Vector3(g.center.x, g.max.y, g.center.z) - gF * halfF * 0.3f, gF, Vector3.up, kg);
            Vector3 boxO = g.center + gF * (halfF + 0.025f * kg) + gR * halfR * 0.4f + Vector3.up * g.extents.y * 0.1f;
            var tbox = Put(genGrp, "SM_RQ_GenTerminalBox", boxO, gF, Vector3.up, kg);
            if (tbox != null)   // three nuts backed off the studs (loose) - tighten them with the spanner
                foreach (float x in new[] { -0.06f, 0f, 0.06f })
                    Put(genGrp, "SM_RQ_GenBolt", OnPart(tbox, "SM_RQ_GenTerminalBox", new Vector3(x, -0.047f, -0.02f)), gF, Vector3.up, kg,
                        true, "Gen Bolt (loose)");
            Vector3 swO = g.center + gF * (halfF + 0.025f * kg) - gR * halfR * 0.45f + Vector3.up * g.extents.y * 0.1f;
            var sw = Put(genGrp, "SM_RQ_GenStartSwitch", swO, gF, Vector3.up, kg);
            if (sw != null)
            {
                Put(genGrp, "SM_RQ_GenLever", swO, gF, Vector3.up, kg);   // pivot = switch origin, points down = OFF
                Vector3 lampO = OnPart(sw, "SM_RQ_GenStartSwitch", new Vector3(0, 0, 0.13f));
                Put(genGrp, "SM_RQ_StatusLamp_Off", lampO, gF, Vector3.up, kg);
                Put(genGrp, "SM_RQ_StatusLamp_On", lampO, gF, Vector3.up, kg, false);
            }

            // ---- antenna: 4 m out from the generator, away from the station, standing on the ground
            Transform antGrp = new GameObject("Antenna (stage 6)").transform;
            antGrp.SetParent(rq, false);
            Undo.RegisterCreatedObjectUndo(antGrp.gameObject, "Radio Quest");
            Vector3 antO = g.center - gF * (halfF + 4f) + gR * 1.5f;
            antO = Ground(antO, g.min.y);
            var mast = Put(antGrp, "SM_RQ_AntennaMast_Bent", antO, gF, Vector3.up, 1f);
            Put(antGrp, "SM_RQ_AntennaMast_Straight", antO, gF, Vector3.up, 1f, false);
            if (mast != null)
            {
                foreach (var (x, y) in new[] { (0.12f, 0.12f), (-0.12f, 0.12f), (0.12f, -0.12f), (-0.12f, -0.12f) })
                    Put(antGrp, "SM_RQ_AntennaBolt", OnPart(mast, "SM_RQ_AntennaMast_Bent", new Vector3(x, y, 0.162f)) + Vector3.up * 0.012f,
                        gF, Vector3.up, 1f, true, "Antenna Bolt (loose)");
                Vector3 sock = OnPart(mast, "SM_RQ_AntennaMast_Bent", new Vector3(0, -0.09f, 0.58f));
                Put(antGrp, "SM_RQ_AntennaCable_Loose", sock, gF, Vector3.up, 1f);
                Put(antGrp, "SM_RQ_AntennaCable_Connected", sock, gF, Vector3.up, 1f, false);
            }
            log.AppendLine($"Antenna at {antO:F2}");
        }
        else log.AppendLine("No SM_Generator found: generator parts and antenna not placed.");

        AddInteractions(false);
        EditorSceneManager.MarkSceneDirty(scene);
        Selection.activeGameObject = root;
        return $"Placed the radio quest parts around '{radio.name}'" + (gen != null ? $" and '{gen.name}'" : "") + ".";
    }

    // ------------------------------------------------------------------ 4. the repair interactions (F on each part)
    /// <summary>
    /// Adds the F-interactions of all 7 stages to the quest parts already in the open scene, wherever you moved them.
    /// Nothing is moved; run it again any time (it replaces the old interaction components).
    /// Also makes the desk radio battery a pickup and adds the radio script sheet / the battery shown in the bay.
    /// </summary>
    [MenuItem("Tools/The Last Expedition/Radio Quest/Add Interactions (keep my layout)")]
    public static void AddInteractionsMenu()
    {
        if (EditorApplication.isPlaying) { EditorUtility.DisplayDialog("Radio Quest", "Exit Play mode first.", "OK"); return; }
        log.Clear();
        string r = AddInteractions(true);
        File.WriteAllText("Temp/RadioQuestSetup.txt", log.ToString());
        Debug.Log("[Radio Quest] " + r + "\n" + log);
        EditorUtility.DisplayDialog("Radio Quest", r + "\n\nSave the scene (Ctrl+S).", "OK");
    }

    static GameObject P(string role)
    {
        var p = RadioQuestPart.Find(role);
        return p != null ? p.gameObject : null;
    }

    static GameObject[] All(string role)
    {
        var list = new List<GameObject>();
        foreach (var p in RadioQuestPart.FindAll(role)) list.Add(p.gameObject);
        return list.ToArray();
    }

    static void Clear(GameObject go)
    {
        if (go == null) return;
        foreach (var c in go.GetComponents<RadioRepairStep>()) Undo.DestroyObjectImmediate(c);
        foreach (var c in go.GetComponents<RadioRepairProxy>()) Undo.DestroyObjectImmediate(c);
        foreach (var c in go.GetComponents<RadioTuningDial>()) Undo.DestroyObjectImmediate(c);
        foreach (var c in go.GetComponents<RadioScrew>()) Undo.DestroyObjectImmediate(c);
    }

    static RadioRepairStep Step(GameObject go, string key, int stage, string action, string done,
                                string[] tools = null, string[] consume = null, string[] requires = null, string requiresMsg = "",
                                GameObject[] hide = null, GameObject[] show = null)
    {
        if (go == null) { log.AppendLine($"  (no object for '{key}' - part missing)"); return null; }
        var s = Undo.AddComponent<RadioRepairStep>(go);
        s.key = key; s.stage = stage; s.action = action; s.doneMessage = done;
        s.tools = tools ?? new string[0];
        s.consumeItems = System.Array.ConvertAll(consume ?? new string[0], c => new RadioRepairStep.ItemAmount { item = c, amount = 1 });
        s.requires = requires ?? new string[0]; s.requiresMessage = requiresMsg;
        s.hide = hide ?? new GameObject[0]; s.show = show ?? new GameObject[0];
        log.AppendLine($"  {go.name}: [F] {action}");
        return s;
    }

    static void Proxy(GameObject[] bits, GameObject target)
    {
        if (target == null) return;
        foreach (var b in bits) { if (b == null) continue; Clear(b); Undo.AddComponent<RadioRepairProxy>(b).target = target; }
    }

    static Vector3 WorldAxis(GameObject placed, string partFbx, char which)
    {
        Axes a = AxesOf(partFbx);
        Vector3 v = which == 'F' ? a.F : which == 'U' ? a.U : a.R;
        return placed.transform.TransformDirection(v).normalized;
    }

    static string AddInteractions(bool fromMenu)
    {
        axesCache.Clear();
        if (RadioQuestPart.Find("Panel") == null && RadioQuestPart.Find("AntennaBent") == null)
            return "No radio quest parts in the open scene - run 'Import Models + Place In Open Scene' first.";
        log.AppendLine("Interactions:");

        // ---- stage 1: panel (+ the 4 screws pass F on to it)
        GameObject panel = P("Panel"); Clear(panel);
        GameObject[] screws = All("PanelScrew");
        var hidePanel = new List<GameObject>(screws) { panel };
        Step(panel, RadioQuest.PanelOpened, 1, "Unscrew the maintenance panel",
             "Panel off. Inside, the wires are cut and the fuse looks burnt.", tools: new[] { "screwdriver" }, hide: hidePanel.ToArray());
        Proxy(screws, panel);
        // screwdriver in hand + left click: each hit backs one screw out, the last one opens the panel
        RadioRepairStep panelStep = panel != null ? panel.GetComponent<RadioRepairStep>() : null;
        if (panelStep != null)
        {
            panelStep.leftClick = true;
            foreach (GameObject g in hidePanel)
            {
                if (g == null) continue;
                var rs = Undo.AddComponent<RadioScrew>(g);
                rs.panelStep = panelStep; rs.screws = screws; rs.isScrew = g != panel;
            }
            log.AppendLine($"  {screws.Length} panel screws: [Left click] with the screwdriver");
        }

        // ---- stage 2: wiring, on the terminal block (the broken wires pass F on)
        GameObject block = P("TerminalBlock"); Clear(block);
        Step(block, RadioQuest.WiringFixed, 2, "Reconnect the wires and tape them",
             "Wires reconnected and taped. The power light flickers... but no transmission.",
             tools: new[] { "ducttape" }, consume: new[] { "powercable|cable" },
             requires: new[] { RadioQuest.PanelOpened }, requiresMsg: "Open the panel first",
             hide: new[] { P("WiresBroken") }, show: new[] { P("WiresFixed") });
        Proxy(new[] { P("WiresBroken") }, block);

        // ---- stage 3: fuse holder (burnt fuse inside it passes F on)
        GameObject holder = P("FuseHolder"); Clear(holder);
        Step(holder, RadioQuest.FuseReplaced, 3, "Replace the burnt fuse",
             "New fuse in. The radio needs power now - the station has none.",
             tools: new[] { "screwdriver" }, consume: new[] { "fuse" }, hide: new[] { P("BurntFuse") });
        Proxy(new[] { P("BurntFuse") }, holder);

        // ---- stage 4: generator - fuel cap, terminal box (+ its bolts), start switch (+ lever)
        GameObject cap = P("GenFuelCap"); Clear(cap);
        Step(cap, RadioQuest.GeneratorFueled, 4, "Pour in the gasoline", "Tank filled. Smells strong.",
             consume: new[] { "gasoline" });
        GameObject tbox = P("GenTerminalBox"); Clear(tbox);
        GameObject[] genBolts = All("GenBolt");
        var tighten = Step(tbox, RadioQuest.GeneratorBoltsTight, 4, "Tighten the loose connections",
             "Connections tightened.", tools: new[] { "spanner|wrench" });
        if (tighten != null)
        {
            tighten.slide = System.Array.ConvertAll(genBolts, b => b.transform);
            tighten.slideBy = -WorldAxis(tbox, "SM_RQ_GenTerminalBox", 'F') * 0.012f * tbox.transform.lossyScale.x;
        }
        Proxy(genBolts, tbox);
        GameObject sw = P("GenStartSwitch"); Clear(sw);
        GameObject lever = P("GenLever");
        GameObject lampOn = P("StatusLampOn");
        var start = Step(sw, RadioQuest.GeneratorStarted, 4, "Pull the start lever",
             "The generator coughs... and roars to life. The station has power!",
             requires: new[] { RadioQuest.GeneratorFueled, RadioQuest.GeneratorBoltsTight },
             requiresMsg: "It won't start like this - fuel it and tighten the connections first",
             hide: new[] { P("StatusLampOff") }, show: new[] { lampOn });
        if (start != null && lever != null)
        {
            start.rotate = lever.transform;
            start.rotateAxis = AxesOf("SM_RQ_GenLever").F;   // turns flat across the switch face: OFF (down) -> ON
            start.rotateDegrees = 120f;
        }
        Proxy(new[] { lever }, sw);
        if (lampOn != null && lampOn.GetComponentInChildren<Light>(true) == null)
        {
            var lgo = new GameObject("Lamp Light");
            Undo.RegisterCreatedObjectUndo(lgo, "Radio Quest");
            lgo.transform.SetParent(lampOn.transform, false);
            lgo.transform.position = OnPart(lampOn, "SM_RQ_StatusLamp_On", new Vector3(0, -0.06f, 0));
            var l = lgo.AddComponent<Light>();
            l.type = LightType.Point; l.color = new Color(1f, 0.7f, 0.35f); l.intensity = 3f; l.range = 5f;
        }

        // ---- stage 5: battery bay; shows a battery in the bay when fitted
        GameObject bay = P("BatteryBay"); Clear(bay);
        GameObject inBay = P("BatteryInBay");
        if (inBay == null && bay != null) inBay = MakeBatteryInBay(bay);
        Step(bay, RadioQuest.BatteryInstalled, 5, "Fit the radio battery and connect it",
             "Battery clamped in and connected. The radio's display lights up.",
             consume: new[] { "radiobattery" }, show: new[] { inBay });
        MakeDeskBatteryPickup();

        // ---- stage 6: antenna - steps on the antenna group (mast + bolts are inside it), cable on its own
        GameObject bent = P("AntennaBent");
        GameObject antGrp = bent != null && bent.transform.parent != null ? bent.transform.parent.gameObject : null;
        Clear(antGrp);
        Step(antGrp, RadioQuest.AntennaStraightened, 6, "Hammer the bent support straight",
             "Support straightened.", tools: new[] { "hammer" }, hide: new[] { bent }, show: new[] { P("AntennaStraight") });
        GameObject[] antBolts = All("AntennaBolt");
        var antTight = Step(antGrp, RadioQuest.AntennaBoltsTight, 6, "Tighten the mounting bolts",
             "Mounting bolts tight. The mast stands firm.", tools: new[] { "spanner|wrench" },
             requires: new[] { RadioQuest.AntennaStraightened }, requiresMsg: "Straighten the support first");
        if (antTight != null)
        {
            antTight.slide = System.Array.ConvertAll(antBolts, b => b.transform);
            antTight.slideBy = Vector3.down * 0.012f;
        }
        GameObject cable = P("AntennaCableLoose"); Clear(cable);
        Step(cable, RadioQuest.AntennaCableConnected, 6, "Plug in the antenna cable and tape it",
             "Cable connected and taped. A weak signal crackles from the station.",
             tools: new[] { "ducttape" }, requires: new[] { RadioQuest.AntennaStraightened, RadioQuest.AntennaBoltsTight },
             requiresMsg: "Fix the mast first", hide: new[] { cable }, show: new[] { P("AntennaCableConnected") });

        // ---- stage 7: the radio script sheet + the dial (needle passes F on)
        GameObject script = P("RadioScript");
        if (script == null) script = MakeRadioScript();
        Clear(script);
        var read = Step(script, RadioQuest.ScriptRead, 0, "Read the radio script",
             "RADIO SCRIPT - Emergency channel 7.425 MHz.\nTurn the dial until the needle sits on the RED band, then listen.");
        if (read != null) read.messageSeconds = 8f;
        GameObject dial = P("FrequencyDial"); Clear(dial);
        GameObject needle = P("DialNeedle");
        if (dial != null)
        {
            var d = Undo.AddComponent<RadioTuningDial>(dial);
            d.needle = needle != null ? needle.transform : null;
            d.needleAxis = AxesOf("SM_RQ_DialNeedle").F;
            d.stepDegrees = 30f; d.targetNotch = 6;
            log.AppendLine($"  {dial.name}: [F] Turn the frequency dial (red band = 6 notches)");
        }
        Proxy(new[] { needle }, dial);

        if (fromMenu) EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        return "Radio quest interactions added to every stage.";
    }

    /// <summary>A copy of the battery model sitting in the bay (hidden until the player fits theirs).</summary>
    static GameObject MakeBatteryInBay(GameObject bay)
    {
        var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(PropsModels + "SM_RadioBattery.fbx");
        if (fbx == null) return null;
        var go = (GameObject)PrefabUtility.InstantiatePrefab(fbx, bay.transform.parent);
        go.name = "Battery In Bay";
        Undo.RegisterCreatedObjectUndo(go, "Radio Quest");
        Vector3 length = WorldAxis(bay, "SM_RQ_BatteryBay", 'R');
        // turn it so its long side runs along the bay
        float bestYaw = 0f, bestLen = -1f;
        for (int i = 0; i < 4; i++)
        {
            go.transform.rotation = Quaternion.Euler(0f, i * 90f, 0f) * fbx.transform.rotation;
            Bounds b = WorldBounds(go);
            float along = Mathf.Abs(Vector3.Dot(b.size, Abs(length)));
            if (along > bestLen) { bestLen = along; bestYaw = i * 90f; }
        }
        go.transform.rotation = Quaternion.Euler(0f, bestYaw, 0f) * fbx.transform.rotation;
        Bounds wb = WorldBounds(go);
        float want = 0.349f * bay.transform.lossyScale.x;
        float have = Mathf.Max(wb.size.x, wb.size.z);
        if (have > 1e-4f) go.transform.localScale *= want / have;
        wb = WorldBounds(go);
        Vector3 floorCentre = bay.transform.position + Vector3.up * 0.008f * bay.transform.lossyScale.x;
        go.transform.position += new Vector3(floorCentre.x - wb.center.x, floorCentre.y - wb.min.y, floorCentre.z - wb.center.z);
        var part = go.AddComponent<RadioQuestPart>(); part.stage = 5; part.role = "BatteryInBay";
        go.SetActive(false);
        log.AppendLine("  added 'Battery In Bay' (shown once the battery is fitted)");
        return go;
    }

    /// <summary>The desk radio battery(s) of the facility group become "Radio Battery" pickups.</summary>
    static void MakeDeskBatteryPickup()
    {
        string path = PropsModels + "SM_RadioBattery.fbx";
        foreach (Transform t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            GameObject go = t.gameObject;
            if (!PrefabUtility.IsOutermostPrefabInstanceRoot(go) || PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(go) != path) continue;
            if (go.GetComponent<RadioQuestPart>() != null) continue;   // the one shown in the bay
            if (go.GetComponent<InventoryItemObject>() != null) continue;
            if (t.root.name != "facility" && (t.parent == null || t.parent.name != "facility")) continue;
            GasolinePickupSetup.MakeItem(go, "Radio Battery", 1.5f);
            log.AppendLine($"  '{go.name}' is now a Radio Battery pickup");
        }
    }

    /// <summary>A sheet of paper on the radio lid: the radio script (frequency) for stage 7.</summary>
    static GameObject MakeRadioScript()
    {
        GameObject frame = P("ServiceFrame");
        if (frame == null) return null;
        Vector3 radioF = WorldAxis(frame, "SM_RQ_ServiceFrame", 'U');
        Vector3 up = Vector3.up, radioR = Vector3.Cross(up, radioF);
        float k = frame.transform.lossyScale.x;
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = "Radio Script";
        Undo.RegisterCreatedObjectUndo(go, "Radio Quest");
        go.transform.SetParent(frame.transform.parent, true);
        go.transform.rotation = Quaternion.LookRotation(radioF, up) * Quaternion.Euler(0f, 12f, 0f);
        go.transform.localScale = new Vector3(0.148f, 0.0015f, 0.21f) * k / Mathf.Max(1e-6f, go.transform.parent.lossyScale.x);
        go.transform.position = frame.transform.position + radioF * 0.17f * k - radioR * 0.08f * k + up * 0.001f * k;
        var mat = AssetDatabase.LoadAssetAtPath<Material>($"{MatDir}/RQ_DialFace.mat");
        if (mat != null) go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        var part = go.AddComponent<RadioQuestPart>(); part.stage = 7; part.role = "RadioScript";
        log.AppendLine("  added 'Radio Script' sheet on the radio lid");
        return go;
    }

    static void SceneManagerMove(GameObject go, GameObject sameSceneAs) =>
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, sameSceneAs.scene);

    /// <summary>Selected instance of this facility prop, else the one in the "facility" group (biggest one for the radio).</summary>
    static GameObject Pick(string fbx, bool biggest)
    {
        string path = PropsModels + fbx + ".fbx";
        foreach (GameObject s in Selection.gameObjects)
        {
            GameObject r = PrefabUtility.GetOutermostPrefabInstanceRoot(s);
            if (r != null && PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(r) == path) return r;
        }
        GameObject best = null; float bestScore = -1f;
        foreach (Transform t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            GameObject go = t.gameObject;
            if (!PrefabUtility.IsOutermostPrefabInstanceRoot(go) || PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(go) != path) continue;
            bool inFacility = t.root.name == "facility" || (t.parent != null && t.parent.name == "facility");
            float score = (inFacility ? 1000f : 0f) + (biggest ? WorldBounds(go).size.sqrMagnitude : 0f);
            if (score > bestScore) { bestScore = score; best = go; }
        }
        return best;
    }

    struct RadioBox { public Vector3 center, F, U, R; public float width, height, depth; }

    /// <summary>Oriented box of a prop. Front = where its small parts (knobs, switches) sit relative to the biggest mesh.</summary>
    static RadioBox Measure(GameObject go)
    {
        var mfs = go.GetComponentsInChildren<MeshFilter>();
        MeshFilter body = null; float bodyVol = -1f;
        foreach (var mf in mfs)
        {
            if (mf.sharedMesh == null) continue;
            Vector3 s = Vector3.Scale(mf.sharedMesh.bounds.size, Abs(mf.transform.lossyScale));
            float v = s.x * s.y * s.z;
            if (v > bodyVol) { bodyVol = v; body = mf; }
        }
        Bounds wb = WorldBounds(go);
        Vector3 Center(MeshFilter mf) => mf.TryGetComponent(out Renderer r) ? r.bounds.center : mf.transform.position;
        Vector3 bodyC = body != null ? Center(body) : wb.center;
        Vector3 sum = Vector3.zero; int n = 0;
        foreach (var mf in mfs)
            if (mf != body && mf.sharedMesh != null) { sum += Center(mf) - bodyC; n++; }
        Vector3 F = n > 0 ? Vector3.ProjectOnPlane(sum / n, Vector3.up) : Vector3.zero;
        if (F.sqrMagnitude < 1e-8f) F = Vector3.ProjectOnPlane(go.transform.forward, Vector3.up);
        if (F.sqrMagnitude < 1e-8f) F = Vector3.forward;
        F.Normalize();
        // snap to the nearest horizontal axis of the body (props stand square)
        if (body != null)
        {
            Vector3 best = F; float bd = -2f;
            foreach (Vector3 ax in new[] { body.transform.right, -body.transform.right, body.transform.forward, -body.transform.forward,
                                           body.transform.up, -body.transform.up })
            {
                Vector3 h = Vector3.ProjectOnPlane(ax, Vector3.up);
                if (h.sqrMagnitude < 0.5f) continue;
                h.Normalize(); float d = Vector3.Dot(h, F);
                if (d > bd) { bd = d; best = h; }
            }
            F = best;
        }
        Vector3 U = Vector3.up, R = Vector3.Cross(U, F);
        float rmin = float.MaxValue, rmax = float.MinValue, umin = float.MaxValue, umax = float.MinValue, fmin = float.MaxValue, fmax = float.MinValue;
        Vector3 o = wb.center;
        foreach (var mf in mfs)
        {
            if (mf.sharedMesh == null) continue;
            Bounds mb = mf.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 p = mf.transform.TransformPoint(mb.center + Vector3.Scale(mb.extents, Corner(i))) - o;
                float r = Vector3.Dot(p, R), u = Vector3.Dot(p, U), f = Vector3.Dot(p, F);
                rmin = Mathf.Min(rmin, r); rmax = Mathf.Max(rmax, r); umin = Mathf.Min(umin, u); umax = Mathf.Max(umax, u);
                fmin = Mathf.Min(fmin, f); fmax = Mathf.Max(fmax, f);
            }
        }
        return new RadioBox
        {
            F = F, U = U, R = R,
            center = o + R * (rmin + rmax) / 2f + U * (umin + umax) / 2f + F * (fmin + fmax) / 2f,
            width = rmax - rmin, height = umax - umin, depth = fmax - fmin,
        };
    }

    static Bounds WorldBounds(GameObject go)
    {
        bool any = false; Bounds b = new Bounds(go.transform.position, Vector3.zero);
        foreach (Renderer r in go.GetComponentsInChildren<Renderer>())
        {
            if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
        }
        return b;
    }

    static Vector3 Ground(Vector3 p, float fallbackY)
    {
        // the terrain under it (not a tree, rock or roof); else the lowest thing hit; else the generator's foot
        foreach (Terrain t in Terrain.activeTerrains)
        {
            Vector3 tp = t.transform.position, ts = t.terrainData.size;
            if (p.x < tp.x || p.z < tp.z || p.x > tp.x + ts.x || p.z > tp.z + ts.z) continue;
            p.y = t.SampleHeight(p) + tp.y;
            return p;
        }
        var hits = Physics.RaycastAll(p + Vector3.up * 50f, Vector3.down, 200f, ~0, QueryTriggerInteraction.Ignore);
        float low = float.MaxValue;
        foreach (var h in hits)
            if (h.collider.GetComponentInParent<RadioQuestPart>() == null && h.point.y < low) low = h.point.y;
        p.y = low < float.MaxValue ? low : fallbackY;
        return p;
    }

    static Vector3 Abs(Vector3 v) => new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));

    static string Path(Transform t) => t.parent == null ? t.name : Path(t.parent) + "/" + t.name;
}

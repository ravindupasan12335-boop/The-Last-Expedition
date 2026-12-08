// Rendering-performance helper for The Last Expedition (editor only, no gameplay code).
// Menu: Tools > The Last Expedition > Performance.
// Also runs a command written to Temp/Perf/cmd.txt (one word, e.g. "report"), so it can be
// driven without clicking. Results go to Temp/Perf/<command>.txt.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Unity.Profiling;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
public static class TLEScenePerformanceTool
{
    const string Dir = "Temp/Perf";
    const string CmdFile = Dir + "/cmd.txt";
    const string MenuRoot = "Tools/The Last Expedition/Performance/";
    const string MeasureKey = "TLEPerf.Measure";
    const string MeasureLabelKey = "TLEPerf.MeasureLabel";

    // Distances (metres) at which a whole object is culled, by kind / size.
    const float GrassCull = 25f, PlantCull = 50f, TreeCull = 150f;
    const float TinyCull = 40f, SmallCull = 60f, MediumCull = 120f, LargeCull = 200f, HugeCull = 300f;

    static double nextPoll;

    static TLEScenePerformanceTool()
    {
        EditorApplication.update -= Tick;
        EditorApplication.update += Tick;
        EditorApplication.playModeStateChanged -= OnPlayMode;
        EditorApplication.playModeStateChanged += OnPlayMode;
    }

    // ------------------------------------------------------------------ command channel

    static void Tick()
    {
        if (SessionState.GetBool(MeasureKey, false)) MeasureTick();

        double now = EditorApplication.timeSinceStartup;
        if (now < nextPoll) return;
        nextPoll = now + 0.5;
        if (!File.Exists(CmdFile)) return;
        if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
        string cmd;
        try { cmd = File.ReadAllText(CmdFile).Trim(); File.Delete(CmdFile); }
        catch { return; }
        if (cmd.Length > 0) Run(cmd);
    }

    static void Run(string cmdLine)
    {
        string[] parts = cmdLine.Split(new[] { ' ' }, 2);
        string cmd = parts[0].ToLowerInvariant();
        string arg = parts.Length > 1 ? parts[1].Trim() : "";
        var sb = new StringBuilder();
        sb.AppendLine("# " + cmdLine + "   (" + DateTime.Now.ToString("HH:mm:ss") + ")");
        try
        {
            switch (cmd)
            {
                case "console": Console(sb); break;
                case "report": Report(sb); break;
                case "open": OpenScene(arg, sb); break;
                case "measure": StartMeasure(arg, sb); break;
                case "settings": ApplySettings(sb); break;
                case "instancing": ApplyInstancing(sb); break;
                case "textures": ApplyTextures(sb, arg == "apply"); break;
                case "terrain": ApplyTerrain(sb); break;
                case "lod": ApplyLods(sb); break;
                case "occluders": ApplyOcclusionFlags(sb); break;
                case "bake": StartBake(sb); break;
                case "meshlod": ApplyMeshLods(sb, arg == "apply"); break;
                case "menu":   // run an editor menu item, e.g. "menu Tools/The Last Expedition/Treasure/Set Up Treasure Assets"
                    SessionState.SetBool("TLE.QuietDialogs", true);
                    try { sb.AppendLine(EditorApplication.ExecuteMenuItem(arg) ? "Ran " + arg : "No such menu: " + arg); }
                    finally { SessionState.SetBool("TLE.QuietDialogs", false); }
                    break;
                default: sb.AppendLine("Unknown command."); break;
            }
        }
        catch (Exception e) { sb.AppendLine("FAILED: " + e); }
        Write(cmd, sb.ToString());
    }

    static void Write(string name, string text)
    {
        Directory.CreateDirectory(Dir);
        File.WriteAllText(Path.Combine(Dir, name + ".txt"), text);
        File.AppendAllText(Path.Combine(Dir, "status.txt"), DateTime.Now.ToString("HH:mm:ss") + " done " + name + "\n");
    }

    // ------------------------------------------------------------------ menu items

    [MenuItem(MenuRoot + "Write Report (Temp\\Perf)")] static void MReport() => Run("report");
    [MenuItem(MenuRoot + "Measure In Play Mode")] static void MMeasure() => Run("measure menu");
    [MenuItem(MenuRoot + "1 Project Settings (GPU occlusion, static batching off)")] static void MSettings() => Run("settings");
    [MenuItem(MenuRoot + "2 Enable GPU Instancing On Scene Materials")] static void MInst() => Run("instancing");
    [MenuItem(MenuRoot + "3 Cap Texture Sizes For Scene")] static void MTex() => Run("textures apply");
    [MenuItem(MenuRoot + "4 Terrain Distances")] static void MTerrain() => Run("terrain");
    [MenuItem(MenuRoot + "5 Add Cull LOD Groups")] static void MLod() => Run("lod");
    [MenuItem(MenuRoot + "6 Mark Occluder-Occludee Static")] static void MOcc() => Run("occluders");
    [MenuItem(MenuRoot + "7 Bake Occlusion Culling")] static void MBake() => Run("bake");
    [MenuItem(MenuRoot + "8 Generate Mesh LODs For Heavy Models")] static void MMeshLod() => Run("meshlod apply");

    // ------------------------------------------------------------------ helpers

    static Scene ActiveScene() => SceneManager.GetActiveScene();

    static void RequireEditMode()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("Stop Play mode first.");
    }

    // Scenes the user has OK'd for automatic edits + saving.
    static readonly string[] AllowedScenes = { "MAP_Udula" };

    static Scene RequireCleanScene()
    {
        RequireEditMode();
        var s = ActiveScene();
        if (!AllowedScenes.Contains(s.name)) throw new Exception("Scene '" + s.name + "' is not in the allowed list (" + string.Join(", ", AllowedScenes) + ").");
        return s;
    }

    // Udula's temple builders: [ExecuteAlways] scripts that only generate a static mesh in place.
    static readonly HashSet<string> StaticBuilders = new HashSet<string> {
        "TempleCircularWall", "TempleRoundFloor", "TempleRoundRoof", "TempleSquareFloor", "TempleSquareRoof", "TempleSquareWall", "TempleSpiralStairs", "TempleStairsRoof" };

    static void SaveScene(Scene s, StringBuilder sb)
    {
        if (EditorSceneManager.SaveScene(s)) sb.AppendLine("Saved scene " + s.path);
        else sb.AppendLine("WARNING: could not save scene " + s.path);
    }

    static bool Has(string s, params string[] words)
    {
        foreach (var w in words) if (s.Contains(w)) return true;
        return false;
    }

    static float MaxAbs(Vector3 v) => Mathf.Max(Mathf.Abs(v.x), Mathf.Max(Mathf.Abs(v.y), Mathf.Abs(v.z)));

    static bool IsProjectScript(Component c)
    {
        if (!(c is MonoBehaviour) || c == null) return false;
        string asm = c.GetType().Assembly.GetName().Name;
        return asm.StartsWith("Assembly-CSharp");
    }

    static float CameraFov()
    {
        var cam = Camera.main;
        return cam != null && !cam.orthographic ? cam.fieldOfView : 60f;
    }

    static IEnumerable<Terrain> SceneTerrains(Scene s)
    {
        foreach (var r in s.GetRootGameObjects())
            foreach (var t in r.GetComponentsInChildren<Terrain>(true)) yield return t;
    }

    // ------------------------------------------------------------------ units (one per placed object)

    class Unit
    {
        public GameObject go;
        public readonly List<MeshRenderer> rends = new List<MeshRenderer>();
        public Bounds bounds;
        public float size;
        public string key;
        public string moving;   // why it must stay dynamic (null = safe to treat as static scenery)
        public bool hasLod;
        public long tris;
    }

    static readonly string[] MovingHints = { "trap", "door", "spin", "rotat", "swing", "pendulum", "elevator", "platform", "moving", "lift", "gate", "boat", "fall", "collaps", "crush", "spike", "dart", "arrow", "roll" };

    static List<Unit> CollectUnits(Scene scene)
    {
        var list = new List<Unit>();
        foreach (var root in scene.GetRootGameObjects()) Visit(root.transform, list);
        foreach (var u in list) Evaluate(u);
        return list;
    }

    static void Visit(Transform t, List<Unit> list)
    {
        var go = t.gameObject;
        if (go.GetComponent<Terrain>() != null) return;
        if (PrefabUtility.IsOutermostPrefabInstanceRoot(go))
        {
            var u = new Unit { go = go };
            u.rends.AddRange(go.GetComponentsInChildren<MeshRenderer>(true));
            if (u.rends.Count > 0) list.Add(u);
            return;
        }
        var mr = go.GetComponent<MeshRenderer>();
        if (mr != null)
        {
            var u = new Unit { go = go };
            u.rends.Add(mr);
            list.Add(u);
        }
        foreach (Transform c in t) Visit(c, list);
    }

    static string KeyOf(GameObject go)
    {
        string p = PrefabUtility.IsPartOfPrefabInstance(go) ? PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(go) : null;
        if (!string.IsNullOrEmpty(p)) return p;
        string n = go.name;
        int i = n.IndexOf(" (", StringComparison.Ordinal);
        if (i > 0) n = n.Substring(0, i);
        return "(scene) " + n;
    }

    static void Evaluate(Unit u)
    {
        var go = u.go;
        u.key = KeyOf(go);
        bool first = true;
        foreach (var r in u.rends)
        {
            if (first) { u.bounds = r.bounds; first = false; }
            else u.bounds.Encapsulate(r.bounds);
            var mf = r.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null)
                for (int i = 0; i < mf.sharedMesh.subMeshCount; i++) u.tris += (long)mf.sharedMesh.GetIndexCount(i) / 3;
        }
        u.size = MaxAbs(u.bounds.size);
        bool isPrefabUnit = PrefabUtility.IsOutermostPrefabInstanceRoot(go);
        u.hasLod = isPrefabUnit ? go.GetComponentInChildren<LODGroup>(true) != null : go.GetComponent<LODGroup>() != null;
        if (!isPrefabUnit && go.GetComponentInParent<LODGroup>(true) != null) u.hasLod = true;

        string lowerKey = (u.key + " " + go.name).ToLowerInvariant();
        if (Has(lowerKey, "trap")) { u.moving = "trap"; return; }

        // Components on the unit itself (whole prefab for prefab units).
        Component[] comps = isPrefabUnit ? go.GetComponentsInChildren<Component>(true) : go.GetComponents<Component>();
        foreach (var c in comps)
        {
            if (c == null) continue;
            if (c is SkinnedMeshRenderer || c is Rigidbody || c is Animator || c is Animation || c is ParticleSystem || c is Cloth || c is Joint)
            { u.moving = c.GetType().Name; return; }
            if (IsProjectScript(c) && !StaticBuilders.Contains(c.GetType().Name)) { u.moving = "script " + c.GetType().Name; return; }
        }
        // Parents that move it.
        for (var p = go.transform.parent; p != null; p = p.parent)
        {
            foreach (var c in p.GetComponents<Component>())
            {
                if (c == null) continue;
                if (c is Rigidbody || c is Animator || c is Animation) { u.moving = "parent " + c.GetType().Name; return; }
                if (IsProjectScript(c) && Has(c.GetType().Name.ToLowerInvariant(), MovingHints)) { u.moving = "parent script " + c.GetType().Name; return; }
            }
            if (Has(p.name.ToLowerInvariant(), "trap")) { u.moving = "under a trap"; return; }
        }
    }

    static float CullDistance(Unit u, out string kind)
    {
        string n = (u.key + " " + u.go.name).ToLowerInvariant();
        if (Has(n, "grass")) { kind = "grass"; return GrassCull; }
        if (Has(n, "bush", "plant", "fern", "flower", "herb", "shrub", "leaf", "leaves")) { kind = "plant"; return PlantCull; }
        if (Has(n, "tree", "palm")) { kind = "tree"; return TreeCull; }
        if (u.size < 0.5f) { kind = "tiny <0.5m"; return TinyCull; }
        if (u.size < 2f) { kind = "small <2m"; return SmallCull; }
        if (u.size < 6f) { kind = "medium <6m"; return MediumCull; }
        if (u.size < 15f) { kind = "large <15m"; return LargeCull; }
        kind = "huge"; return HugeCull;
    }

    static bool IsVegetation(string lower) => Has(lower, "tree", "palm", "bush", "plant", "grass", "fern", "leaf", "leaves", "shrub", "flower", "fence");

    // ------------------------------------------------------------------ console

    static void Console(StringBuilder sb)
    {
        var t = typeof(Editor).Assembly.GetType("UnityEditor.LogEntries");
        var entryType = typeof(Editor).Assembly.GetType("UnityEditor.LogEntry");
        if (t == null || entryType == null) { sb.AppendLine("LogEntries not found."); return; }
        int count = (int)t.GetMethod("StartGettingEntries", BindingFlags.Static | BindingFlags.Public).Invoke(null, null);
        try
        {
            var get = t.GetMethod("GetEntryInternal", BindingFlags.Static | BindingFlags.Public);
            var msgField = entryType.GetField("message", BindingFlags.Instance | BindingFlags.Public);
            var modeField = entryType.GetField("mode", BindingFlags.Instance | BindingFlags.Public);
            var entry = Activator.CreateInstance(entryType);
            int errors = 0, warnings = 0;
            var lines = new List<string>();
            for (int i = 0; i < count; i++)
            {
                get.Invoke(null, new object[] { i, entry });
                string msg = (string)msgField.GetValue(entry);
                int mode = (int)modeField.GetValue(entry);
                // mode bits: Error 1, Assert 2, Fatal 16, AssetImportError 64, ScriptingError 256, ScriptCompileError 2048, ScriptingException 131072
                bool err = (mode & (1 | 2 | 16 | 64 | 256 | 2048 | 131072 | 2097152)) != 0;
                bool warn = (mode & (128 | 512 | 4096 | 1024)) != 0;
                if (err) errors++; else if (warn) warnings++;
                if (err || warn)
                {
                    string first = msg.Split('\n')[0];
                    lines.Add((err ? "ERROR " : "warn  ") + first);
                }
            }
            sb.AppendLine("Entries: " + count + "  errors: " + errors + "  warnings: " + warnings);
            foreach (var g in lines.GroupBy(l => l).Take(60)) sb.AppendLine((g.Count() > 1 ? "x" + g.Count() + " " : "") + g.Key);
        }
        finally { t.GetMethod("EndGettingEntries", BindingFlags.Static | BindingFlags.Public).Invoke(null, null); }
    }

    // ------------------------------------------------------------------ report

    static void Report(StringBuilder sb)
    {
        var scene = ActiveScene();
        sb.AppendLine("Scene: " + scene.path + (scene.isDirty ? " (UNSAVED CHANGES)" : ""));
        var rp = QualitySettings.renderPipeline != null ? QualitySettings.renderPipeline : GraphicsSettings.defaultRenderPipeline;
        sb.AppendLine("Quality level: " + QualitySettings.names[QualitySettings.GetQualityLevel()] + "  RP asset: " + (rp ? AssetDatabase.GetAssetPath(rp) : "none") + "  lodBias " + QualitySettings.lodBias);
        if (rp != null)
        {
            var so = new SerializedObject(rp);
            foreach (var pn in new[] { "m_GPUResidentDrawerMode", "m_GPUResidentDrawerEnableOcclusionCullingInCameras", "m_SmallMeshScreenPercentage", "m_UseSRPBatcher", "m_EnableLODCrossFade", "m_ShadowDistance" })
            {
                var p = so.FindProperty(pn);
                if (p != null) sb.AppendLine("  " + pn + " = " + PropValue(p));
            }
        }
        sb.AppendLine("Static batching (Standalone): " + StaticBatching());
        var cam = Camera.main;
        if (cam) sb.AppendLine("Main camera: far " + cam.farClipPlane + "  fov " + cam.fieldOfView + "  occlusionCulling " + cam.useOcclusionCulling);
        sb.AppendLine("Occlusion data baked: " + (StaticOcclusionCulling.umbraDataSize > 0 ? StaticOcclusionCulling.umbraDataSize + " bytes" : "no"));

        var units = CollectUnits(scene);
        var allRenderers = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Renderer>(true)).ToList();
        var mats = allRenderers.SelectMany(r => r.sharedMaterials).Where(m => m != null).Distinct().ToList();
        sb.AppendLine();
        sb.AppendLine("Renderers: " + allRenderers.Count + " (MeshRenderer " + allRenderers.Count(r => r is MeshRenderer) + ", Skinned " + allRenderers.Count(r => r is SkinnedMeshRenderer) + ")");
        sb.AppendLine("LODGroups: " + scene.GetRootGameObjects().Sum(r => r.GetComponentsInChildren<LODGroup>(true).Length));
        sb.AppendLine("Materials: " + mats.Count + "  instancing off: " + mats.Count(m => !m.enableInstancing) + "  transparent (queue>=3000): " + mats.Count(m => m.renderQueue >= 3000) + "  alpha-test (2450-2999): " + mats.Count(m => m.renderQueue >= 2450 && m.renderQueue < 3000));
        int occluder = 0, occludee = 0;
        foreach (var r in allRenderers)
        {
            var f = GameObjectUtility.GetStaticEditorFlags(r.gameObject);
            if ((f & StaticEditorFlags.OccluderStatic) != 0) occluder++;
            if ((f & StaticEditorFlags.OccludeeStatic) != 0) occludee++;
        }
        sb.AppendLine("Renderers flagged Occluder: " + occluder + "  Occludee: " + occludee);
        sb.AppendLine("Units (placed objects): " + units.Count + "  static scenery: " + units.Count(u => u.moving == null) + "  with LODGroup: " + units.Count(u => u.hasLod));
        sb.AppendLine("Kept dynamic, by reason:");
        foreach (var g in units.Where(u => u.moving != null).GroupBy(u => u.moving).OrderByDescending(g => g.Count()))
            sb.AppendLine("  " + g.Count() + "  " + g.Key + "   e.g. " + string.Join(", ", g.Select(u => u.go.name).Distinct().Take(4)));

        sb.AppendLine();
        sb.AppendLine("Placed objects by source (count, size m, tris each, materials, cull kind):");
        foreach (var g in units.GroupBy(u => u.key).OrderByDescending(g => g.Count() * Math.Max(1, g.First().tris)).Take(70))
        {
            var u = g.First();
            CullDistance(u, out string kind);
            var umats = u.rends.SelectMany(r => r.sharedMaterials).Where(m => m).Distinct().ToList();
            sb.AppendLine(string.Format("  {0,4}x {1,6:0.0}m {2,7} tris  mats {3}  {4}{5}  {6}", g.Count(), u.size, u.tris, umats.Count, kind,
                u.moving != null ? " [dynamic: " + u.moving + "]" : "", u.key));
        }

        // Terrain
        foreach (var t in SceneTerrains(scene))
        {
            var d = t.terrainData;
            sb.AppendLine();
            sb.AppendLine("Terrain '" + t.name + "' data " + AssetDatabase.GetAssetPath(d) + " size " + d.size);
            sb.AppendLine("  treeDistance " + t.treeDistance + " billboardStart " + t.treeBillboardDistance + " fade " + t.treeCrossFadeLength + " maxMeshTrees " + t.treeMaximumFullLODCount + " detailDistance " + t.detailObjectDistance + " detailDensity " + t.detailObjectDensity + " pixelError " + t.heightmapPixelError + " drawInstanced " + t.drawInstanced);
            sb.AppendLine("  tree instances: " + d.treeInstanceCount);
            var counts = new int[d.treePrototypes.Length];
            foreach (var ti in d.treeInstances) if (ti.prototypeIndex >= 0 && ti.prototypeIndex < counts.Length) counts[ti.prototypeIndex]++;
            for (int i = 0; i < d.treePrototypes.Length; i++)
            {
                var pf = d.treePrototypes[i].prefab;
                string info = pf == null ? "null" : AssetDatabase.GetAssetPath(pf) + (pf.GetComponent<LODGroup>() ? " [LODGroup " + pf.GetComponent<LODGroup>().lodCount + "]" : " [no LODGroup]")
                    + " tris " + pf.GetComponentsInChildren<MeshFilter>(true).Where(f => f.sharedMesh).Sum(f => { long n = 0; for (int k = 0; k < f.sharedMesh.subMeshCount; k++) n += (long)f.sharedMesh.GetIndexCount(k) / 3; return n; });
                sb.AppendLine("   tree[" + i + "] x" + counts[i] + "  " + info);
            }
            var dps = d.detailPrototypes;
            for (int i = 0; i < dps.Length; i++)
            {
                var dp = dps[i];
                long cnt = 0;
                try { foreach (var v in d.GetDetailLayer(0, 0, d.detailWidth, d.detailHeight, i)) cnt += v; } catch { cnt = -1; }
                sb.AppendLine("   detail[" + i + "] " + (dp.usePrototypeMesh ? "mesh " + AssetDatabase.GetAssetPath(dp.prototype) : "texture " + AssetDatabase.GetAssetPath(dp.prototypeTexture)) + " instanced " + dp.useInstancing + " density " + dp.density + " painted " + cnt);
            }
            sb.AppendLine("  terrain layers: " + string.Join(", ", d.terrainLayers.Where(l => l).Select(l => l.name + "(" + (l.diffuseTexture ? l.diffuseTexture.width.ToString() : "-") + ")")));
        }

        // Textures
        sb.AppendLine();
        var texUse = TextureTargets(scene, units);
        sb.AppendLine("Textures used: " + texUse.Count);
        foreach (var kv in texUse.OrderByDescending(k => k.Key.width * k.Key.height).Take(60))
        {
            var imp = AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(kv.Key)) as TextureImporter;
            string impInfo = imp == null ? "(no importer)" : "max " + imp.maxTextureSize + " " + imp.textureCompression + (imp.GetPlatformTextureSettings("Standalone").overridden ? " standaloneOverride " + imp.GetPlatformTextureSettings("Standalone").maxTextureSize : "");
            sb.AppendLine(string.Format("  {0}x{1}  target {2}  {3}  {4}", kv.Key.width, kv.Key.height, kv.Value.target, impInfo, AssetDatabase.GetAssetPath(kv.Key)));
        }
    }

    static string PropValue(SerializedProperty p)
    {
        switch (p.propertyType)
        {
            case SerializedPropertyType.Boolean: return p.boolValue.ToString();
            case SerializedPropertyType.Enum: return p.enumValueIndex + " (" + (p.enumValueIndex >= 0 && p.enumValueIndex < p.enumDisplayNames.Length ? p.enumDisplayNames[p.enumValueIndex] : "?") + ")";
            case SerializedPropertyType.Integer: return p.intValue.ToString();
            case SerializedPropertyType.Float: return p.floatValue.ToString();
            default: return p.propertyType.ToString();
        }
    }

    // ------------------------------------------------------------------ measure (Play mode)

    static readonly string[] RecorderNames = { "SetPass Calls Count", "BRG Draw Calls Count", "BRG Instances Count", "SRP Batcher Draw Calls Count", "Standard Draw Calls Count", "Instanced Batches Count", "Triangles Count", "Vertices Count", "Shadow Casters Count" };
    static readonly string[] StatNames = { "drawCalls", "setPassCalls", "triangles", "shadowCasters" };
    static ProfilerRecorder[] recorders;
    static ProfilerRecorder mainThread;
    static readonly List<double[]> samples = new List<double[]>();
    static double measureStart = -1;
    static int phase = -1;
    static Camera probeCam;
    static readonly StringBuilder measureOut = new StringBuilder();
    const double Warmup = 5, Settle = 1.5, Window = 3;

    static void StartMeasure(string label, StringBuilder sb)
    {
        RequireEditMode();
        SessionState.SetBool(MeasureKey, true);
        SessionState.SetString(MeasureLabelKey, string.IsNullOrEmpty(label) ? "run" : label);
        measureStart = -1;
        phase = -1;
        EditorApplication.isPlaying = true;
        sb.AppendLine("Entering Play mode; results go to Temp/Perf/measure-<label>.txt in ~25 s.");
    }

    static void OnPlayMode(PlayModeStateChange s)
    {
        if (s == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(MeasureKey, false))
        { measureStart = EditorApplication.timeSinceStartup; phase = -1; }
        if (s == PlayModeStateChange.EnteredEditMode) DisposeRecorders();
    }

    static void DisposeRecorders()
    {
        if (recorders != null) foreach (var r in recorders) r.Dispose();
        recorders = null;
        if (mainThread.Valid) mainThread.Dispose();
        if (probeCam != null && Application.isPlaying) UnityEngine.Object.Destroy(probeCam.gameObject);
        probeCam = null;
    }

    static object UnityStat(string name)
    {
        var t = typeof(Editor).Assembly.GetType("UnityEditor.UnityStats");
        var p = t != null ? t.GetProperty(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic) : null;
        return p != null ? p.GetValue(null) : null;
    }

    static string ListCounters()
    {
        var handles = new List<ProfilerRecorderHandle>();
        ProfilerRecorderHandle.GetAvailable(handles);
        var names = handles.Select(h => ProfilerRecorderHandle.GetDescription(h)).Where(d => d.Category == ProfilerCategory.Render).Select(d => d.Name).OrderBy(n => n);
        return "Render counters: " + string.Join(" | ", names);
    }

    // Viewpoints: 0 = player camera, 1 = island overview, 2 = temple.
    static bool PlaceProbe(int index, out string name)
    {
        name = index == 0 ? "player view" : index == 1 ? "island overview" : "temple";
        var main = Camera.main;
        if (index == 0) { if (probeCam) probeCam.enabled = false; return true; }
        if (probeCam == null)
        {
            var go = new GameObject("TLE Perf Probe Camera");
            probeCam = go.AddComponent<Camera>();
            if (main) { probeCam.CopyFrom(main); probeCam.depth = main.depth + 50; }
            probeCam.farClipPlane = 1000f;
        }
        probeCam.enabled = true;
        Terrain terrain = Terrain.activeTerrain;
        Vector3 centre = terrain ? terrain.transform.position + new Vector3(terrain.terrainData.size.x * 0.5f, 0, terrain.terrainData.size.z * 0.5f) : Vector3.zero;
        if (index == 1)
        {
            Vector3 pos = centre + new Vector3(0, 220, -520);
            probeCam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(centre - pos));
            return true;
        }
        var temple = GameObject.Find("Temple_Square_Wall") ?? GameObject.Find("Temple");
        if (temple == null) return false;
        var rs = temple.GetComponentsInChildren<Renderer>();
        Vector3 c = temple.transform.position;
        if (rs.Length > 0) { var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); c = b.center; }
        Vector3 p2 = c + new Vector3(0, 25, -90);
        if (terrain) p2.y = Mathf.Max(p2.y, terrain.SampleHeight(p2) + terrain.transform.position.y + 3f);
        probeCam.transform.SetPositionAndRotation(p2, Quaternion.LookRotation(c - p2));
        return true;
    }

    static void MeasureTick()
    {
        if (!EditorApplication.isPlaying) return;
        double now = EditorApplication.timeSinceStartup;
        if (measureStart < 0) measureStart = now;
        if (now - measureStart < Warmup) return;
        if (recorders == null)
        {
            recorders = RecorderNames.Select(n => ProfilerRecorder.StartNew(ProfilerCategory.Render, n)).ToArray();
            mainThread = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread", 15);
            measureOut.Length = 0;
            string label0 = SessionState.GetString(MeasureLabelKey, "run");
            measureOut.AppendLine("# measure " + label0 + "  scene " + ActiveScene().path + "  " + DateTime.Now.ToString("HH:mm:ss"));
            phase = 0;
            PlaceProbe(0, out _);
            measureStart = now - Warmup;  // phase clock
            samples.Clear();
            return;
        }
        double tp = now - measureStart - Warmup;   // time inside current phase
        if (tp < Settle) return;
        if (tp < Settle + Window)
        {
            var row = new double[RecorderNames.Length + 1 + StatNames.Length];
            for (int i = 0; i < recorders.Length; i++) row[i] = recorders[i].Valid ? recorders[i].LastValue : -1;
            row[RecorderNames.Length] = mainThread.Valid ? mainThread.LastValue / 1e6 : -1;
            for (int i = 0; i < StatNames.Length; i++) row[RecorderNames.Length + 1 + i] = Convert.ToDouble(UnityStat(StatNames[i]) ?? -1);
            samples.Add(row);
            return;
        }
        // Phase finished: write its averages.
        PlaceProbe(phase, out string pname);
        var cam = phase == 0 ? Camera.main : probeCam;
        measureOut.AppendLine();
        measureOut.AppendLine("== " + pname + (cam ? "  camera at " + cam.transform.position.ToString("0") : "") + "  samples " + samples.Count);
        var names = RecorderNames.Concat(new[] { "Main Thread ms" }).Concat(StatNames.Select(n => "UnityStats." + n)).ToArray();
        for (int i = 0; i < names.Length; i++)
        {
            var vals = samples.Select(r => r[i]).Where(v => v >= 0).ToList();
            if (vals.Count == 0) { measureOut.AppendLine(string.Format("{0,-30} n/a", names[i])); continue; }
            measureOut.AppendLine(string.Format("{0,-30} avg {1,12:0.0}  min {2,12:0.0}  max {3,12:0.0}", names[i], vals.Average(), vals.Min(), vals.Max()));
        }
        samples.Clear();
        phase++;
        if (phase <= 2 && PlaceProbe(phase, out _))
        {
            measureStart = now - Warmup;
            return;
        }
        // All done.
        string label = SessionState.GetString(MeasureLabelKey, "run");
        SessionState.SetBool(MeasureKey, false);
        DisposeRecorders();
        Write("measure-" + label, measureOut.ToString());
        EditorApplication.isPlaying = false;
    }

    static string StaticBatching()
    {
        var m = typeof(PlayerSettings).GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).FirstOrDefault(x => x.Name == "GetStaticBatchingForPlatform" && x.GetParameters().Length == 1);
        if (m == null) return "unknown";
        return m.Invoke(null, new object[] { BuildTarget.StandaloneWindows64 }).ToString();
    }

    // ------------------------------------------------------------------ 1. project settings

    static void ApplySettings(StringBuilder sb)
    {
        RequireEditMode();
        var assets = new HashSet<RenderPipelineAsset>();
        for (int i = 0; i < QualitySettings.names.Length; i++)
        {
            var a = QualitySettings.GetRenderPipelineAssetAt(i);
            if (a != null) assets.Add(a);
        }
        if (GraphicsSettings.defaultRenderPipeline != null) assets.Add(GraphicsSettings.defaultRenderPipeline);
        foreach (var a in assets)
        {
            string path = AssetDatabase.GetAssetPath(a);
            var so = new SerializedObject(a);
            var mode = so.FindProperty("m_GPUResidentDrawerMode");
            var occ = so.FindProperty("m_GPUResidentDrawerEnableOcclusionCullingInCameras");
            sb.AppendLine(path + ": GPUResidentDrawerMode " + (mode != null ? PropValue(mode) : "?"));
            if (path.Contains("Mobile")) { sb.AppendLine("  (Mobile asset: left alone - Forward path, not used on PC)"); continue; }
            if (mode != null && mode.intValue != 1) { mode.intValue = 1; sb.AppendLine("  GPU Resident Drawer -> Instanced Drawers"); }
            if (occ != null && !occ.boolValue) { occ.boolValue = true; sb.AppendLine("  GPU occlusion culling in cameras -> on"); }
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(a);
        }
        var set = typeof(PlayerSettings).GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).FirstOrDefault(x => x.Name == "SetStaticBatchingForPlatform" && x.GetParameters().Length == 2);
        if (set != null)
        {
            set.Invoke(null, new object[] { BuildTarget.StandaloneWindows64, false });
            sb.AppendLine("Static batching (Standalone) -> off (GPU Resident Drawer batches instead)");
        }
        else sb.AppendLine("Could not find SetStaticBatchingForPlatform; turn Static Batching off in Player > Other Settings.");
        AssetDatabase.SaveAssets();
    }

    // ------------------------------------------------------------------ 2. GPU instancing

    static IEnumerable<Material> SceneMaterials(Scene scene, bool meshRenderersOnly)
    {
        foreach (var root in scene.GetRootGameObjects())
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (meshRenderersOnly && !(r is MeshRenderer)) continue;
                foreach (var m in r.sharedMaterials) if (m) yield return m;
            }
        foreach (var t in SceneTerrains(scene))
        {
            foreach (var tp in t.terrainData.treePrototypes)
                if (tp.prefab) foreach (var r in tp.prefab.GetComponentsInChildren<Renderer>(true)) foreach (var m in r.sharedMaterials) if (m) yield return m;
            foreach (var dp in t.terrainData.detailPrototypes)
                if (dp.usePrototypeMesh && dp.prototype) foreach (var r in dp.prototype.GetComponentsInChildren<Renderer>(true)) foreach (var m in r.sharedMaterials) if (m) yield return m;
        }
    }

    static void ApplyInstancing(StringBuilder sb)
    {
        RequireEditMode();
        int changed = 0, skipped = 0;
        foreach (var m in SceneMaterials(ActiveScene(), true).Distinct())
        {
            string path = AssetDatabase.GetAssetPath(m);
            if (m.enableInstancing) continue;
            if (!path.StartsWith("Assets/") || !path.EndsWith(".mat", StringComparison.OrdinalIgnoreCase))
            { skipped++; sb.AppendLine("  skip (not an editable .mat): " + m.name + "  " + path); continue; }
            Undo.RecordObject(m, "Enable GPU Instancing");
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            changed++;
            sb.AppendLine("  on: " + path + "  (" + m.shader.name + ")");
        }
        AssetDatabase.SaveAssets();
        sb.Insert(0, "GPU instancing enabled on " + changed + " materials, skipped " + skipped + "\n");
    }

    // ------------------------------------------------------------------ 3. textures

    class TexUse { public int target; public string why; }

    static int TargetForSize(float s) => s >= 6f ? 2048 : s >= 2f ? 1024 : 512;

    static Dictionary<Texture, TexUse> TextureTargets(Scene scene, List<Unit> units)
    {
        var map = new Dictionary<Texture, TexUse>();
        void Add(Material m, int target, string why)
        {
            if (!m) return;
            foreach (var pn in m.GetTexturePropertyNames())
            {
                var tex = m.GetTexture(pn);
                if (!(tex is Texture2D)) continue;
                if (!map.TryGetValue(tex, out var u)) map[tex] = new TexUse { target = target, why = why };
                else if (target > u.target) { u.target = target; u.why = why; }
            }
        }
        foreach (var u in units)
        {
            int target = TargetForSize(u.size);
            string lower = (u.key + " " + u.go.name).ToLowerInvariant();
            // Held in first person, seen up close.
            if (Has(lower, "axe", "machete", "spear", "hammer", "torch", "tourch", "flare", "knife", "weapon", "tool", "lighter", "gun", "camera", "flashlight")) target = Mathf.Max(target, 1024);
            // Important temple pieces.
            if (Has(lower, "temple_assets", "3d-mesh/temple", "statue", "artifact")) target = Mathf.Max(target, 1024);
            foreach (var r in u.rends) foreach (var m in r.sharedMaterials) Add(m, target, u.key);
        }
        foreach (var root in scene.GetRootGameObjects())
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (r is SkinnedMeshRenderer) foreach (var m in r.sharedMaterials) Add(m, 2048, "character/skinned " + r.name);
                else if (r is MeshRenderer && !units.Any(x => x.rends.Contains((MeshRenderer)r))) foreach (var m in r.sharedMaterials) Add(m, 1024, "other " + r.name);
            }
        foreach (var t in SceneTerrains(scene))
        {
            var d = t.terrainData;
            foreach (var l in d.terrainLayers)
            {
                if (!l) continue;
                foreach (var tex in new Texture[] { l.diffuseTexture, l.normalMapTexture, l.maskMapTexture })
                    if (tex) map[tex] = new TexUse { target = 2048, why = "terrain layer" };
            }
            foreach (var tp in d.treePrototypes)
                if (tp.prefab) foreach (var r in tp.prefab.GetComponentsInChildren<Renderer>(true)) foreach (var m in r.sharedMaterials) Add(m, 2048, "terrain tree");
            foreach (var dp in d.detailPrototypes)
            {
                if (dp.usePrototypeMesh && dp.prototype) foreach (var r in dp.prototype.GetComponentsInChildren<Renderer>(true)) foreach (var m in r.sharedMaterials) Add(m, 512, "terrain detail");
                if (!dp.usePrototypeMesh && dp.prototypeTexture && !map.ContainsKey(dp.prototypeTexture)) map[dp.prototypeTexture] = new TexUse { target = 512, why = "grass texture" };
            }
        }
        return map;
    }

    // Reads maxTextureSize / textureCompression / Standalone override from the .meta on disk,
    // so an earlier dry run that touched the in-memory importer can't hide changes.
    class MetaTex { public int max = 2048; public int compression = 1; public int standaloneMax = -1; public bool standaloneOverride; }

    static MetaTex ReadMeta(string assetPath)
    {
        var mt = new MetaTex();
        string meta = assetPath + ".meta";
        if (!File.Exists(meta)) return mt;
        string platform = null;
        foreach (var raw in File.ReadAllLines(meta))
        {
            string line = raw.Trim();
            if (line.StartsWith("buildTarget:")) { platform = line.Substring(12).Trim(); if (platform == "DefaultTexturePlatform") platform = "Default"; }
            else if (line.StartsWith("maxTextureSize:"))
            {
                int v = int.Parse(line.Substring(15).Trim());
                if (platform == "Default") mt.max = v;
                else if (platform == "Standalone") mt.standaloneMax = v;
            }
            else if (line.StartsWith("textureCompression:") && platform == "Default") mt.compression = int.Parse(line.Substring(19).Trim());
            else if (line.StartsWith("overridden:") && platform == "Standalone") mt.standaloneOverride = line.EndsWith("1");
        }
        return mt;
    }

    static void ApplyTextures(StringBuilder sb, bool apply)
    {
        RequireEditMode();
        var scene = ActiveScene();
        var map = TextureTargets(scene, CollectUnits(scene));
        var changes = new List<(TextureImporter imp, int max, int standaloneMax, bool compress)>();
        int capped = 0, compressed = 0;
        foreach (var kv in map)
        {
            string path = AssetDatabase.GetAssetPath(kv.Key);
            if (!path.StartsWith("Assets/")) continue;
            var imp = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp == null) continue;
            if (imp.textureType == TextureImporterType.Sprite || imp.textureType == TextureImporterType.GUI || imp.textureType == TextureImporterType.Lightmap || imp.textureType == TextureImporterType.Cookie) continue;
            imp.GetSourceTextureWidthAndHeight(out int w, out int h);
            int src = Mathf.Max(w, h);
            int target = kv.Value.target;
            var disk = ReadMeta(path);
            var notes = new List<string>();
            int newMax = disk.max, newStandalone = -1;
            bool compress = false;
            if (disk.max > target && src > target) { newMax = target; notes.Add("max " + disk.max + "->" + target); capped++; }
            if (disk.standaloneOverride && disk.standaloneMax > target && src > target) { newStandalone = target; notes.Add("standalone " + disk.standaloneMax + "->" + target); }
            if (disk.compression == 0) { compress = true; notes.Add("uncompressed->compressed"); compressed++; }
            if (notes.Count == 0) continue;
            sb.AppendLine("  " + path + "  (src " + w + "x" + h + ")  " + string.Join(", ", notes) + "   for " + kv.Value.why);
            changes.Add((imp, newMax, newStandalone, compress));
        }
        if (apply && changes.Count > 0)
        {
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (var c in changes)
                {
                    c.imp.maxTextureSize = c.max;
                    if (c.standaloneMax > 0)
                    {
                        var ps = c.imp.GetPlatformTextureSettings("Standalone");
                        ps.maxTextureSize = c.standaloneMax;
                        c.imp.SetPlatformTextureSettings(ps);
                    }
                    if (c.compress) c.imp.textureCompression = TextureImporterCompression.Compressed;
                    c.imp.SaveAndReimport();
                }
            }
            finally { AssetDatabase.StopAssetEditing(); }
        }
        sb.Insert(0, (apply ? "Applied" : "DRY RUN (use 'textures apply')") + ": " + changes.Count + " textures changed, " + capped + " size-capped, " + compressed + " compressed\n");
    }

    // ------------------------------------------------------------------ 4. terrain

    static void ApplyTerrain(StringBuilder sb)
    {
        var scene = RequireCleanScene();
        foreach (var t in SceneTerrains(scene))
        {
            Undo.RecordObject(t, "Terrain distances");
            sb.AppendLine(t.name + " before: treeDistance " + t.treeDistance + " billboard " + t.treeBillboardDistance + " fade " + t.treeCrossFadeLength + " maxMeshTrees " + t.treeMaximumFullLODCount + " detailDistance " + t.detailObjectDistance);
            t.treeDistance = TreeCull;
            t.treeBillboardDistance = 60f;
            t.treeCrossFadeLength = 15f;
            t.treeMaximumFullLODCount = 50;
            t.detailObjectDistance = 30f;
            EditorUtility.SetDirty(t);
            sb.AppendLine(t.name + " after:  treeDistance " + t.treeDistance + " billboard " + t.treeBillboardDistance + " fade " + t.treeCrossFadeLength + " maxMeshTrees " + t.treeMaximumFullLODCount + " detailDistance " + t.detailObjectDistance);
        }
        EditorSceneManager.MarkSceneDirty(scene);
        SaveScene(scene, sb);
    }

    // ------------------------------------------------------------------ 5. LOD groups (cull distance)

    static void ApplyLods(StringBuilder sb)
    {
        var scene = RequireCleanScene();
        float fov = CameraFov();
        float bias = Mathf.Max(0.01f, QualitySettings.lodBias);
        float tanHalf = Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad);
        var byKind = new Dictionary<string, int>();
        int added = 0, meshLodUnits = 0;
        foreach (var u in CollectUnits(scene))
        {
            if (u.moving != null || u.hasLod) continue;
            if (UsesMeshLod(u)) { meshLodUnits++; continue; }
            float dist = CullDistance(u, out string kind);
            var rs = u.rends.Cast<Renderer>().ToArray();
            var lg = Undo.AddComponent<LODGroup>(u.go);
            lg.fadeMode = LODFadeMode.CrossFade;
            lg.animateCrossFading = true;
            lg.SetLODs(new[] { new LOD(0.01f, rs) });
            lg.RecalculateBounds();
            float worldSize = lg.size * MaxAbs(u.go.transform.lossyScale);
            float h = Mathf.Clamp(worldSize * 0.5f * bias / (dist * tanHalf), 0.0005f, 0.9f);
            lg.SetLODs(new[] { new LOD(h, rs) });
            added++;
            string k = kind + " cull " + dist + "m";
            byKind[k] = byKind.TryGetValue(k, out int c) ? c + 1 : 1;
        }
        sb.AppendLine("Added " + added + " LODGroups (LOD0 then cull; fov " + fov + ", lodBias " + bias + "):");
        foreach (var kv in byKind.OrderBy(k => k.Key)) sb.AppendLine("  " + kv.Value + "  " + kv.Key);
        sb.AppendLine("Skipped " + meshLodUnits + " objects whose meshes use Mesh LOD (Unity advises not mixing it with LOD Groups).");
        EditorSceneManager.MarkSceneDirty(scene);
        SaveScene(scene, sb);
    }

    // ------------------------------------------------------------------ 6. occluder / occludee flags

    static void ApplyOcclusionFlags(StringBuilder sb)
    {
        var scene = RequireCleanScene();
        int occluders = 0, occludees = 0;
        foreach (var u in CollectUnits(scene))
        {
            if (u.moving != null) continue;
            string lower = (u.key + " " + u.go.name).ToLowerInvariant();
            bool opaque = u.rends.SelectMany(r => r.sharedMaterials).Where(m => m).All(m => m.renderQueue < 2450);
            bool occluder = u.size >= 3f && opaque && !IsVegetation(lower);
            foreach (var r in u.rends)
            {
                var go = r.gameObject;
                var f = GameObjectUtility.GetStaticEditorFlags(go);
                var nf = f | StaticEditorFlags.OccludeeStatic;
                if (occluder) nf |= StaticEditorFlags.OccluderStatic;
                if (nf == f) continue;
                Undo.RecordObject(go, "Occlusion static");
                GameObjectUtility.SetStaticEditorFlags(go, nf);
            }
            if (occluder) occluders++; else occludees++;
        }
        sb.AppendLine("Occluder+Occludee: " + occluders + " objects;  Occludee only: " + occludees + " objects");
        EditorSceneManager.MarkSceneDirty(scene);
        SaveScene(scene, sb);
    }

    // ------------------------------------------------------------------ 7. bake

    static bool baking;

    static void StartBake(StringBuilder sb)
    {
        RequireCleanScene();
        StaticOcclusionCulling.smallestOccluder = 5f;
        StaticOcclusionCulling.smallestHole = 0.25f;
        StaticOcclusionCulling.backfaceThreshold = 100f;
        if (!StaticOcclusionCulling.GenerateInBackground()) throw new Exception("Occlusion bake did not start.");
        baking = true;
        EditorApplication.update -= BakeWatch;
        EditorApplication.update += BakeWatch;
        sb.AppendLine("Occlusion bake started (smallest occluder 5 m, smallest hole 0.25 m). bake-done.txt is written when it finishes.");
    }

    static void BakeWatch()
    {
        if (!baking || StaticOcclusionCulling.isRunning) return;
        baking = false;
        EditorApplication.update -= BakeWatch;
        var sb = new StringBuilder();
        sb.AppendLine("Occlusion bake finished: " + StaticOcclusionCulling.umbraDataSize + " bytes");
        SaveScene(ActiveScene(), sb);
        Write("bake-done", sb.ToString());
    }


    // ------------------------------------------------------------------ 8. Mesh LOD (import setting)

    const long MeshLodMinTris = 20000;

    static ModelImporter ImporterOf(Mesh m)
    {
        if (m == null) return null;
        string path = AssetDatabase.GetAssetPath(m);
        if (!path.StartsWith("Assets/")) return null;
        return AssetImporter.GetAtPath(path) as ModelImporter;
    }

    static bool ImporterHasMeshLod(ModelImporter imp)
    {
        if (imp == null) return false;
        var p = new SerializedObject(imp).FindProperty("generateMeshLods");
        return p != null && (p.propertyType == SerializedPropertyType.Boolean ? p.boolValue : p.intValue != 0);
    }

    static bool UsesMeshLod(Unit u)
    {
        foreach (var r in u.rends)
        {
            var mf = r.GetComponent<MeshFilter>();
            if (mf != null && ImporterHasMeshLod(ImporterOf(mf.sharedMesh))) return true;
        }
        return false;
    }

    static void ApplyMeshLods(StringBuilder sb, bool apply)
    {
        RequireEditMode();
        var scene = ActiveScene();
        var heavy = new Dictionary<ModelImporter, long>();
        var users = new Dictionary<ModelImporter, string>();
        IEnumerable<MeshFilter> filters = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<MeshFilter>(true));
        foreach (var t in SceneTerrains(scene))
            foreach (var tp in t.terrainData.treePrototypes)
                if (tp.prefab) filters = filters.Concat(tp.prefab.GetComponentsInChildren<MeshFilter>(true));
        // Prefabs spawned by anchors (e.g. harvestable palms) are not in the scene in Edit mode: include prefabs referenced by scene objects.
        var deps = AssetDatabase.GetDependencies(scene.path, true).Where(d => d.EndsWith(".prefab")).Select(d => AssetDatabase.LoadAssetAtPath<GameObject>(d)).Where(g => g);
        foreach (var g in deps) filters = filters.Concat(g.GetComponentsInChildren<MeshFilter>(true));
        foreach (var mf in filters)
        {
            var m = mf.sharedMesh;
            if (m == null) continue;
            if (mf.GetComponentInParent<LODGroup>(true) != null) continue;   // already has authored LODs
            if (mf.GetComponent<MeshRenderer>() == null) continue;
            long tris = 0;
            for (int i = 0; i < m.subMeshCount; i++) tris += (long)m.GetIndexCount(i) / 3;
            if (tris < MeshLodMinTris) continue;
            var imp = ImporterOf(m);
            if (imp == null) continue;
            if (!heavy.ContainsKey(imp) || heavy[imp] < tris) { heavy[imp] = tris; users[imp] = mf.name; }
        }
        int changed = 0;
        foreach (var kv in heavy.OrderByDescending(k => k.Value))
        {
            var imp = kv.Key;
            bool already = ImporterHasMeshLod(imp);
            sb.AppendLine(string.Format("  {0,8} tris  {1}  {2}  (e.g. {3})", kv.Value, already ? "already on" : (apply ? "Mesh LOD -> on" : "would enable"), imp.assetPath, users[imp]));
            if (already || !apply) continue;
            var so = new SerializedObject(imp);
            var p = so.FindProperty("generateMeshLods");
            if (p == null) { sb.AppendLine("    (generateMeshLods property not found)"); continue; }
            if (p.propertyType == SerializedPropertyType.Boolean) p.boolValue = true; else p.intValue = 1;
            so.ApplyModifiedPropertiesWithoutUndo();
            imp.SaveAndReimport();
            changed++;
        }
        sb.Insert(0, (apply ? "Mesh LOD enabled on " + changed : "DRY RUN") + " model(s); meshes over " + MeshLodMinTris + " tris checked: " + heavy.Count + "\n");
    }

    // ------------------------------------------------------------------ open scene

    static void OpenScene(string path, StringBuilder sb)
    {
        RequireEditMode();
        var s = ActiveScene();
        if (s.path == path) { sb.AppendLine("Already open: " + path); return; }
        for (int i = 0; i < SceneManager.sceneCount; i++)
            if (SceneManager.GetSceneAt(i).isDirty) throw new Exception("Scene '" + SceneManager.GetSceneAt(i).name + "' has unsaved changes; not switching.");
        EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
        sb.AppendLine("Opened " + path);
    }
}

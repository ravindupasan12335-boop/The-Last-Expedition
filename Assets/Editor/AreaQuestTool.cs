using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.IMGUI.Controls;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Inspector for an Area Quest: box handles in the Scene view, warnings and helper buttons.</summary>
[CustomEditor(typeof(AreaQuest))]
public class AreaQuestEditor : Editor
{
    readonly BoxBoundsHandle box = new BoxBoundsHandle();

    public override void OnInspectorGUI()
    {
        var q = (AreaQuest)target;
        EditorGUILayout.HelpBox("Walk into the orange box: the entry pop-up and the quest panel (top-left, facility quest look) show. " +
                                "Drag the box handles in the Scene view to resize it. J hides / shows the panel in game.", MessageType.Info);

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Frame in Scene")) { Selection.activeObject = q.gameObject; SceneView.lastActiveSceneView?.FrameSelected(); }
            if (GUILayout.Button("Snap to Ground")) AreaQuestTool.SnapToGround(q);
            if (GUILayout.Button("Fit Box to Objectives")) AreaQuestTool.FitToObjectives(q);
        }
        using (new EditorGUI.DisabledScope(!Application.isPlaying))
            if (GUILayout.Button(Application.isPlaying ? "Preview Entry Pop-up" : "Preview Entry Pop-up (Play mode)")) q.PreviewEntryPopup();

        foreach (string w in AreaQuestTool.Warnings(q)) EditorGUILayout.HelpBox(w, MessageType.Warning);
        if (Application.isPlaying)
            EditorGUILayout.HelpBox($"Playing: stage {Mathf.Min(q.CurrentStage + 1, q.stages.Count)}/{q.stages.Count}" +
                                    (q.Finished ? " (done)" : "") + (q.PlayerInside ? ", player inside" : "") + (q.Discovered ? ", discovered" : ""), MessageType.None);
        EditorGUILayout.Space();
        DrawDefaultInspector();
    }

    void OnSceneGUI()
    {
        var q = (AreaQuest)target;
        using (new Handles.DrawingScope(q.look.accent, Matrix4x4.TRS(q.transform.position, q.transform.rotation, Vector3.one)))
        {
            box.center = Vector3.zero; box.size = q.size;
            EditorGUI.BeginChangeCheck();
            box.DrawHandle();
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObjects(new Object[] { q, q.transform }, "Resize Quest Area");
                Vector3 worldCentre = q.transform.TransformPoint(box.center);
                q.size = box.size;
                q.transform.position = worldCentre;
            }
        }
        Handles.Label(q.transform.position + Vector3.up * (q.size.y * 0.5f + 1f), "QUEST  ·  " + q.questTitle, EditorStyles.whiteBoldLabel);
    }
}

/// <summary>Tools > The Last Expedition > Quests > Quest Area Tool: make, find and manage area quests.</summary>
public class AreaQuestTool : EditorWindow
{
    enum Template { ShipwreckShore, Empty }
    Template template = Template.ShipwreckShore;
    Vector2 scroll;
    const string RootName = "Quest Areas";

    [MenuItem("Tools/The Last Expedition/Quests/Quest Area Tool")]
    static void Open() => GetWindow<AreaQuestTool>("Quest Area Tool").minSize = new Vector2(360, 320);

    void OnHierarchyChange() => Repaint();

    void OnGUI()
    {
        EditorGUILayout.LabelField("New quest area", EditorStyles.boldLabel);
        template = (Template)EditorGUILayout.EnumPopup("Template", template);
        EditorGUILayout.HelpBox(template == Template.ShipwreckShore
            ? "\"SEARCH THE SHIPWRECK\": find the backpack, the crafting book and the video camera, then check the guidebook (T). " +
              "The box is placed around the backpack / crafting book / video camera already in the scene (or at the Scene view centre)."
            : "One stage with one objective, at the Scene view centre.", MessageType.None);
        if (GUILayout.Button("Create Quest Area", GUILayout.Height(28))) Create(template);

        EditorGUILayout.Space();
        var quests = Object.FindObjectsByType<AreaQuest>(FindObjectsInactive.Include, FindObjectsSortMode.None).OrderBy(q => q.name).ToArray();
        EditorGUILayout.LabelField($"Quest areas in the scene ({quests.Length})", EditorStyles.boldLabel);
        scroll = EditorGUILayout.BeginScrollView(scroll);
        foreach (AreaQuest q in quests)
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField(q.questTitle, EditorStyles.boldLabel);
                    if (GUILayout.Button("Select", GUILayout.Width(60))) { Selection.activeObject = q.gameObject; SceneView.lastActiveSceneView?.FrameSelected(); }
                    bool on = EditorGUILayout.ToggleLeft("On", q.gameObject.activeSelf, GUILayout.Width(40));
                    if (on != q.gameObject.activeSelf) { Undo.RecordObject(q.gameObject, "Toggle Quest Area"); q.gameObject.SetActive(on); }
                }
                int objectives = q.stages.Sum(s => s.objectives.Count);
                EditorGUILayout.LabelField($"{q.stages.Count} stage(s), {objectives} objective(s), box {q.size.x:0}×{q.size.z:0} m", EditorStyles.miniLabel);
                if (Application.isPlaying)
                    EditorGUILayout.LabelField(q.Finished ? "Done" : $"Stage {q.CurrentStage + 1}" + (q.PlayerInside ? " · player inside" : ""), EditorStyles.miniLabel);
                foreach (string w in Warnings(q)) EditorGUILayout.LabelField("⚠ " + w, EditorStyles.wordWrappedMiniLabel);
            }
        }
        EditorGUILayout.EndScrollView();
    }

    // ------------------------------------------------------------------ create

    static void Create(Template t)
    {
        if (Application.isPlaying) { EditorUtility.DisplayDialog("Quest Area Tool", "Stop Play mode first.", "OK"); return; }
        GameObject root = GameObject.Find(RootName);
        if (root == null) { root = new GameObject(RootName); Undo.RegisterCreatedObjectUndo(root, "Create Quest Areas"); }

        var go = new GameObject(t == Template.ShipwreckShore ? "Quest Area - Shipwreck" : "Quest Area");
        Undo.RegisterCreatedObjectUndo(go, "Create Quest Area");
        go.transform.SetParent(root.transform, false);
        var q = go.AddComponent<AreaQuest>();

        if (t == Template.ShipwreckShore) FillShipwreck(q);
        else
        {
            q.questTitle = "NEW QUEST";
            q.entryTitle = "New area"; q.entryText = "Something is waiting here.";
            q.stages.Add(new AreaQuest.Stage { title = "Search the area", where = "", objectives = { new AreaQuest.Objective { text = "Find something", type = AreaQuest.ObjectiveType.HaveItem } } });
        }

        if (!FitToObjectives(q, false))
        {
            SceneView sv = SceneView.lastActiveSceneView;
            go.transform.position = sv != null ? sv.pivot : Vector3.zero;
            SnapToGround(q, false);
        }
        Selection.activeObject = go;
        SceneView.lastActiveSceneView?.FrameSelected();
        EditorSceneManager.MarkSceneDirty(go.scene);
    }

    static void FillShipwreck(AreaQuest q)
    {
        q.questTitle = "SEARCH THE SHIPWRECK";
        q.showEntryPopup = false;   // the panel says it all (turn on for a pop-up when walking in)
        q.entryTitle = "Search the shipwreck";
        q.entryText = "Wreckage is scattered along the shore. Search it for a backpack, the crafting book and a video camera.";
        q.questCompleteMessage = "Quest complete: {quest}\nYou have what you need to survive. Time to move inland.";
        q.look.finishedLine = "The wreck is searched";

        var stage = new AreaQuest.Stage { title = "Search the shipwreck", where = "The wreckage on the shore" };
        stage.objectives.Add(new AreaQuest.Objective { text = "Find a backpack", type = AreaQuest.ObjectiveType.FindBackpack });
        stage.objectives.Add(new AreaQuest.Objective { text = "Find the crafting book", type = AreaQuest.ObjectiveType.FindCraftingBook });
        stage.objectives.Add(new AreaQuest.Objective { text = "Check the Guidebook by Pressing T", type = AreaQuest.ObjectiveType.QuestKey, questKey = GuideBookController.OpenedKey });
        stage.objectives.Add(new AreaQuest.Objective { text = "Find the video camera", type = AreaQuest.ObjectiveType.HaveItem, itemNames = new[] { "Video Camera" } });
        q.stages.Add(stage);
    }

    // ------------------------------------------------------------------ helpers

    /// <summary>World positions the quest's objectives point at (objects, places, the backpack / book / camera in the scene).</summary>
    static List<Vector3> ObjectivePoints(AreaQuest q)
    {
        var pts = new List<Vector3>();
        foreach (var s in q.stages)
            foreach (var o in s.objectives)
                switch (o.type)
                {
                    case AreaQuest.ObjectiveType.PickUpObjects:
                        if (o.objects != null) foreach (var g in o.objects) if (g != null) pts.Add(g.transform.position);
                        break;
                    case AreaQuest.ObjectiveType.ReachPlace: if (o.place != null) pts.Add(o.place.position); break;
                    case AreaQuest.ObjectiveType.FindBackpack:
                        foreach (var b in Object.FindObjectsByType<BackpackObject>(FindObjectsInactive.Include, FindObjectsSortMode.None)) pts.Add(b.transform.position);
                        break;
                    case AreaQuest.ObjectiveType.FindCraftingBook:
                        foreach (var b in Object.FindObjectsByType<CraftingBookObject>(FindObjectsInactive.Include, FindObjectsSortMode.None)) pts.Add(b.transform.position);
                        break;
                    case AreaQuest.ObjectiveType.HaveItem:
                        if (o.itemNames != null && o.itemNames.Any(n => n != null && n.Trim().ToLower().Contains("video camera")))
                            foreach (var c in Object.FindObjectsByType<VideoCameraObject>(FindObjectsInactive.Include, FindObjectsSortMode.None)) pts.Add(c.transform.position);
                        break;
                }
        return pts;
    }

    /// <summary>Moves and sizes the box around the main group of things the objectives point at (+20 m each side).</summary>
    public static bool FitToObjectives(AreaQuest q, bool undo = true)
    {
        var pts = ObjectivePoints(q);
        if (pts.Count == 0) { if (undo) EditorUtility.DisplayDialog("Quest Area", "No objective objects or places found in the scene to fit around.", "OK"); return false; }
        // keep the main group: the point with the most others within ClusterRadius, and everything near it
        // (e.g. a second backpack elsewhere on the map doesn't stretch the box across the island)
        const float ClusterRadius = 60f;
        Vector3 best = pts.OrderByDescending(a => pts.Count(b => Vector3.Distance(a, b) <= ClusterRadius)).First();
        pts = pts.Where(a => Vector3.Distance(a, best) <= ClusterRadius).ToList();
        var b = new Bounds(pts[0], Vector3.zero);
        foreach (var p in pts) b.Encapsulate(p);
        if (undo) Undo.RecordObjects(new Object[] { q, q.transform }, "Fit Quest Area");
        q.transform.rotation = Quaternion.identity;
        q.transform.position = b.center;
        q.size = new Vector3(b.size.x + 40f, Mathf.Max(b.size.y + 16f, 24f), b.size.z + 40f);   // 20 m around the objects
        EditorUtility.SetDirty(q);
        return true;
    }

    /// <summary>Puts the box centre at ground height (terrain or colliders below / above it).</summary>
    public static void SnapToGround(AreaQuest q, bool undo = true)
    {
        Vector3 p = q.transform.position;
        float? y = null;
        foreach (Terrain ter in Terrain.activeTerrains)
        {
            Vector3 tp = ter.transform.position, ts = ter.terrainData.size;
            if (p.x >= tp.x && p.x <= tp.x + ts.x && p.z >= tp.z && p.z <= tp.z + ts.z) { y = ter.SampleHeight(p) + tp.y; break; }
        }
        if (Physics.Raycast(p + Vector3.up * 500f, Vector3.down, out RaycastHit hit, 1000f, ~0, QueryTriggerInteraction.Ignore))
            y = y.HasValue ? Mathf.Max(y.Value, hit.point.y) : hit.point.y;
        if (!y.HasValue) return;
        if (undo) Undo.RecordObject(q.transform, "Snap Quest Area");
        q.transform.position = new Vector3(p.x, y.Value + q.size.y * 0.25f, p.z);   // a little below the middle, so slopes stay inside
    }

    public static IEnumerable<string> Warnings(AreaQuest q)
    {
        if (q.stages.Count == 0) yield return "No stages yet: add one under Stages.";
        for (int s = 0; s < q.stages.Count; s++)
        {
            var st = q.stages[s];
            if (st.objectives.Count == 0) yield return $"Stage {s + 1} has no objectives (it finishes at once).";
            foreach (var o in st.objectives)
            {
                if (o.type == AreaQuest.ObjectiveType.PickUpObjects && (o.objects == null || !o.objects.Any(g => g != null)))
                    yield return $"\"{o.text}\": drag the object(s) to pick up into Objects.";
                if (o.type == AreaQuest.ObjectiveType.HaveItem && (o.itemNames == null || !o.itemNames.Any(n => !string.IsNullOrWhiteSpace(n))))
                    yield return $"\"{o.text}\": type the inventory item name in Item Names.";
                if (o.type == AreaQuest.ObjectiveType.HaveItem && o.itemNames != null)
                    foreach (string n in o.itemNames)
                        if (!string.IsNullOrWhiteSpace(n) && !ItemExists(n))
                            yield return $"\"{o.text}\": no item called \"{n}\" in Resources/Items.";
                if (o.type == AreaQuest.ObjectiveType.ReachPlace && o.place == null) yield return $"\"{o.text}\": set the Place.";
                if (o.type == AreaQuest.ObjectiveType.QuestKey && string.IsNullOrWhiteSpace(o.questKey)) yield return $"\"{o.text}\": set the Quest Key.";
            }
        }
    }

    static HashSet<string> itemNames;
    static bool ItemExists(string n)
    {
        if (itemNames == null)
            itemNames = new HashSet<string>(Resources.LoadAll<InventoryItemData>("Items").Where(i => i != null)
                                            .SelectMany(i => new[] { i.name.Trim().ToLower(), (i.itemName ?? "").Trim().ToLower() }));
        return itemNames.Contains(n.Trim().ToLower());
    }
}

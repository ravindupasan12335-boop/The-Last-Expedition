using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > The Last Expedition > Story Items > Story Item Placer.
/// Templates (sets of story items, e.g. the Radio Questline) on the left, the chosen item's settings on the right:
/// its area, the "nearby" and "collected" messages, their look (Story Message Styles: place, box, fonts, animation),
/// whether it goes into STORY ITEMS and can be dropped, how it is picked up.
/// Place it by clicking in the Scene view, make any selected object a story item, or attach the template to
/// objects already in the scene by name. "Update Placed" pushes template changes to the zones in the scene.
/// </summary>
public class StoryItemPlacerWindow : EditorWindow
{
    public const string Root = "Assets/Story";
    public const string TemplateFolder = Root + "/Templates";
    public const string StyleFolder = Root + "/Styles";
    public const string DefaultStylePath = "Assets/Resources/StoryMessageStyles/Default.asset";

    StoryItemTemplate template;
    int selected;
    bool placing;
    Vector2 leftScroll, rightScroll;
    SerializedObject so;
    Editor nearbyStyleEditor, collectedStyleEditor;
    bool editNearbyStyle, editCollectedStyle, showPlaced = true;

    [MenuItem("Tools/The Last Expedition/Story Items/Story Item Placer", priority = 0)]
    static void Open()
    {
        var w = GetWindow<StoryItemPlacerWindow>("Story Item Placer");
        w.minSize = new Vector2(820f, 520f);
    }

    void OnEnable()
    {
        SceneView.duringSceneGui += OnSceneGUI;
        string path = EditorPrefs.GetString("TLE.StoryPlacer.Template", "");
        if (!string.IsNullOrEmpty(path)) template = AssetDatabase.LoadAssetAtPath<StoryItemTemplate>(path);
        if (template == null) template = AllTemplates().FirstOrDefault();
    }

    void OnDisable()
    {
        SceneView.duringSceneGui -= OnSceneGUI;
        placing = false;
        if (template != null) EditorPrefs.SetString("TLE.StoryPlacer.Template", AssetDatabase.GetAssetPath(template));
    }

    static IEnumerable<StoryItemTemplate> AllTemplates() =>
        AssetDatabase.FindAssets("t:StoryItemTemplate").Select(g => AssetDatabase.LoadAssetAtPath<StoryItemTemplate>(AssetDatabase.GUIDToAssetPath(g))).Where(t => t != null);

    // ------------------------------------------------------------------ GUI

    void OnGUI()
    {
        DrawTemplateBar();
        if (template == null)
        {
            EditorGUILayout.HelpBox("Make a template (New Template) or the Radio Questline template to start.", MessageType.Info);
            return;
        }
        if (so == null || so.targetObject != template) so = new SerializedObject(template);
        so.Update();
        selected = Mathf.Clamp(selected, 0, Mathf.Max(0, template.entries.Count - 1));

        using (new EditorGUILayout.HorizontalScope())
        {
            using (new EditorGUILayout.VerticalScope(GUILayout.Width(250f))) DrawEntryList();
            using (new EditorGUILayout.VerticalScope()) DrawEntry();
        }
        so.ApplyModifiedProperties();
    }

    void DrawTemplateBar()
    {
        using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
        {
            var all = AllTemplates().ToList();
            int idx = Mathf.Max(0, all.IndexOf(template));
            if (all.Count > 0)
            {
                int n = EditorGUILayout.Popup(idx, all.Select(t => t.name).ToArray(), EditorStyles.toolbarPopup, GUILayout.Width(220f));
                if (all.Count > 0 && (template == null || n != idx)) { template = all[n]; selected = 0; so = null; }
            }
            if (GUILayout.Button("New Template", EditorStyles.toolbarButton)) { template = CreateTemplate("New Story Items"); so = null; }
            using (new EditorGUI.DisabledScope(template == null))
                if (GUILayout.Button("Duplicate", EditorStyles.toolbarButton))
                {
                    string p = AssetDatabase.GenerateUniqueAssetPath(AssetDatabase.GetAssetPath(template));
                    AssetDatabase.CopyAsset(AssetDatabase.GetAssetPath(template), p);
                    template = AssetDatabase.LoadAssetAtPath<StoryItemTemplate>(p); so = null;
                }
            if (GUILayout.Button("Radio Questline Template", EditorStyles.toolbarButton)) { template = StoryTemplatesSetup.BuildRadioTemplate(); so = null; }
            GUILayout.FlexibleSpace();
            using (new EditorGUI.DisabledScope(template == null))
                if (GUILayout.Button("Ping", EditorStyles.toolbarButton)) EditorGUIUtility.PingObject(template);
        }
        if (template != null)
        {
            EditorGUI.BeginChangeCheck();
            string newName = EditorGUILayout.DelayedTextField("Template Name", template.name);
            if (EditorGUI.EndChangeCheck() && !string.IsNullOrWhiteSpace(newName))
                AssetDatabase.RenameAsset(AssetDatabase.GetAssetPath(template), newName.Trim());
        }
    }

    void DrawEntryList()
    {
        EditorGUILayout.LabelField("STORY ITEMS IN THIS TEMPLATE", EditorStyles.boldLabel);
        leftScroll = EditorGUILayout.BeginScrollView(leftScroll, GUILayout.ExpandHeight(true));
        for (int i = 0; i < template.entries.Count; i++)
        {
            var e = template.entries[i];
            int placed = PlacedZones().Count(z => z.template == template && z.templateEntry == e.name);
            var style = new GUIStyle(i == selected ? EditorStyles.helpBox : EditorStyles.label) { richText = true };
            string kind = e.settings.isStoryItem ? "story" : "item";
            if (GUILayout.Button($"{e.name}  <color=#999>({kind}{(placed > 0 ? $", {placed} placed" : "")})</color>", style, GUILayout.Height(20f)))
            { selected = i; placing = false; GUI.FocusControl(null); }
        }
        EditorGUILayout.EndScrollView();

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("+ Add"))
            {
                Undo.RecordObject(template, "Add Story Item");
                template.entries.Add(new StoryItemTemplate.Entry { name = "Story Item " + (template.entries.Count + 1) });
                selected = template.entries.Count - 1; Dirty();
            }
            using (new EditorGUI.DisabledScope(template.entries.Count == 0))
            {
                if (GUILayout.Button("Copy"))
                {
                    Undo.RecordObject(template, "Copy Story Item");
                    var src = template.entries[selected];
                    var c = JsonUtility.FromJson<StoryItemTemplate.Entry>(JsonUtility.ToJson(src));
                    c.prefab = src.prefab; c.settings.nearbyStyle = src.settings.nearbyStyle; c.settings.collectedStyle = src.settings.collectedStyle;
                    c.settings.pickupSound = src.settings.pickupSound;
                    c.settings.pickupVolume = src.settings.pickupVolume;
                    c.settings.pickupSoundDelay = src.settings.pickupSoundDelay;
                    c.name = src.name + " Copy";
                    template.entries.Insert(selected + 1, c); selected++; Dirty();
                }
                if (GUILayout.Button("▲") && selected > 0) Swap(selected, selected - 1);
                if (GUILayout.Button("▼") && selected < template.entries.Count - 1) Swap(selected, selected + 1);
                if (GUILayout.Button("Delete") && EditorUtility.DisplayDialog("Delete", $"Delete '{template.entries[selected].name}' from the template?", "Delete", "Cancel"))
                {
                    Undo.RecordObject(template, "Delete Story Item");
                    template.entries.RemoveAt(selected); selected = Mathf.Max(0, selected - 1); Dirty();
                }
            }
        }

        EditorGUILayout.Space(6f);
        EditorGUILayout.LabelField("WHOLE TEMPLATE", EditorStyles.boldLabel);
        if (GUILayout.Button(new GUIContent("Attach To Scene Objects", "Every entry with a Scene Object Name gets a zone on the scene object with that name.")))
            AttachAll();
        if (GUILayout.Button(new GUIContent("Update Placed From Template", "Copies the template's settings to all its zones in the open scene.")))
            UpdatePlaced();
        DrawStyleTools();
    }

    void DrawStyleTools()
    {
        EditorGUILayout.Space(6f);
        EditorGUILayout.LabelField("MESSAGE STYLE PRESETS", EditorStyles.boldLabel);
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Default")) Ping(StoryTemplatesSetup.StylePreset("Default"));
            if (GUILayout.Button("Radio")) Ping(StoryTemplatesSetup.StylePreset("Radio"));
        }
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Journal")) Ping(StoryTemplatesSetup.StylePreset("Journal"));
            if (GUILayout.Button("Warning")) Ping(StoryTemplatesSetup.StylePreset("Warning"));
        }
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button(new GUIContent("Quest", "Looks like the quest tracker (top-left): dark box, orange strip, small orange header, bold white line."))) Ping(StoryTemplatesSetup.StylePreset("Quest"));
            GUILayout.FlexibleSpace();
        }
        EditorGUILayout.LabelField("Makes (or finds) the style in Assets/Story/Styles.", EditorStyles.miniLabel);
    }

    static void Ping(Object o) { if (o != null) { EditorGUIUtility.PingObject(o); Selection.activeObject = o; } }

    void DrawEntry()
    {
        if (template.entries.Count == 0) { EditorGUILayout.HelpBox("Add a story item with + Add.", MessageType.Info); return; }
        var e = template.entries[selected];
        SerializedProperty ep = so.FindProperty("entries").GetArrayElementAtIndex(selected);

        // Place buttons first: what the tool is for.
        using (new EditorGUILayout.HorizontalScope())
        {
            Color bg = GUI.backgroundColor;
            GUI.backgroundColor = placing ? new Color(0.3f, 0.85f, 0.4f) : new Color(0.95f, 0.78f, 0.3f);
            using (new EditorGUI.DisabledScope(e.prefab == null))
                if (GUILayout.Button(placing ? "CLICK IN THE SCENE TO PLACE  (Esc to stop)" : "PLACE IN SCENE (click)", GUILayout.Height(30f)))
                { placing = !placing; SceneView.RepaintAll(); }
            GUI.backgroundColor = bg;
            using (new EditorGUI.DisabledScope(Selection.gameObjects.Length == 0))
                if (GUILayout.Button(new GUIContent("Make Selected Objects\nThis Story Item", "Any object(s) selected in the scene get this item's zone - they are not moved."), GUILayout.Height(30f), GUILayout.Width(170f)))
                    foreach (var go in Selection.gameObjects) MakeZone(go, e);
        }

        rightScroll = EditorGUILayout.BeginScrollView(rightScroll);
        EditorGUILayout.PropertyField(ep.FindPropertyRelative("name"));
        EditorGUILayout.PropertyField(ep.FindPropertyRelative("prefab"), new GUIContent("Object To Place", "Any prefab or model."));
        EditorGUILayout.PropertyField(ep.FindPropertyRelative("sceneObjectName"), new GUIContent("Or Scene Object Name"));

        SerializedProperty s = ep.FindPropertyRelative("settings");
        Prop(s, "shape");
        if (e.settings.shape == StoryZoneSettings.AreaShape.Sphere) Prop(s, "radius"); else Prop(s, "boxSize");
        Prop(s, "areaOffset");

        Prop(s, "showNearby");
        using (new EditorGUI.DisabledScope(!e.settings.showNearby))
        {
            Prop(s, "nearbyTitle"); Prop(s, "nearbyText");
            Prop(s, "nearbyCloseSeconds", "Close After (s, 0 = on leaving)"); Prop(s, "nearbyDelay"); Prop(s, "nearbyEveryTime");
            StyleField(s.FindPropertyRelative("nearbyStyle"), template.nearbyStyle, ref editNearbyStyle, ref nearbyStyleEditor);
        }

        Prop(s, "showCollected");
        using (new EditorGUI.DisabledScope(!e.settings.showCollected))
        {
            Prop(s, "collectedTitle"); Prop(s, "collectedText"); Prop(s, "collectedCloseSeconds", "Close After (s)");
            StyleField(s.FindPropertyRelative("collectedStyle"), template.collectedStyle, ref editCollectedStyle, ref collectedStyleEditor);
        }
        EditorGUILayout.LabelField("{name} in a title or text becomes the item's name.", EditorStyles.miniLabel);

        Prop(s, "isStoryItem", "Goes To Story Items");
        using (new EditorGUI.DisabledScope(!e.settings.isStoryItem))
        {
            Prop(s, "canBeDropped"); Prop(s, "storyName", "Name"); Prop(s, "description"); Prop(s, "order");
        }
        Prop(s, "inventoryItem", "Also Give Inventory Item"); Prop(s, "inventoryAmount");

        Prop(s, "pickup");
        if (e.settings.pickup == StoryZoneSettings.PickupMode.WalkInto) Prop(s, "collectRadius");
        Prop(s, "questKey", "Finishes Quest Step (key)"); Prop(s, "pickupSound"); Prop(s, "pickupVolume"); Prop(s, "pickupSoundDelay", "Pickup Sound Delay (s)");

        Section("TEMPLATE STYLES (used when an item has none)");
        EditorGUILayout.PropertyField(so.FindProperty("nearbyStyle"), new GUIContent("Nearby Style"));
        EditorGUILayout.PropertyField(so.FindProperty("collectedStyle"), new GUIContent("Collected Style"));
        EditorGUILayout.PropertyField(so.FindProperty("notes"));

        Section("PREVIEW");
        using (new EditorGUI.DisabledScope(!Application.isPlaying))
        using (new EditorGUILayout.HorizontalScope())
        {
            var r = template.Resolved(e);
            string nm = string.IsNullOrWhiteSpace(r.storyName) ? e.name : r.storyName;
            if (GUILayout.Button("Preview Nearby")) StoryMessageUI.Show(r.nearbyTitle.Replace("{name}", nm), r.nearbyText.Replace("{name}", nm), r.nearbyStyle, r.nearbyCloseSeconds > 0 ? r.nearbyCloseSeconds : 4f);
            if (GUILayout.Button("Preview Collected")) StoryMessageUI.Show(r.collectedTitle.Replace("{name}", nm), r.collectedText.Replace("{name}", nm), r.collectedStyle, 4f);
            if (GUILayout.Button("Close All")) StoryMessageUI.HideAll();
        }
        if (!Application.isPlaying) EditorGUILayout.LabelField("Enter Play mode to preview the messages on screen.", EditorStyles.miniLabel);

        Section("PLACED IN THIS SCENE");
        showPlaced = EditorGUILayout.Foldout(showPlaced, "Zones of this item", true);
        if (showPlaced)
            foreach (var z in PlacedZones().Where(z => z.template == template && z.templateEntry == e.name).ToList())
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.ObjectField(z, typeof(StoryItemZone), true);
                    if (GUILayout.Button("Select", GUILayout.Width(55f))) { Selection.activeGameObject = z.gameObject; SceneView.lastActiveSceneView?.FrameSelected(); }
                    if (GUILayout.Button("Remove", GUILayout.Width(60f))) Undo.DestroyObjectImmediate(z.gameObject);
                }
        EditorGUILayout.EndScrollView();
    }

    void StyleField(SerializedProperty prop, StoryMessageStyle fallback, ref bool open, ref Editor cached)
    {
        using (new EditorGUILayout.HorizontalScope())
        {
            EditorGUILayout.PropertyField(prop, new GUIContent("Style"));
            if (GUILayout.Button("New", GUILayout.Width(45f)))
            {
                var st = CreateStyle("Style " + template.entries[selected].name, (StoryMessageStyle)prop.objectReferenceValue ?? fallback);
                prop.objectReferenceValue = st; open = true;
            }
        }
        var style = (StoryMessageStyle)prop.objectReferenceValue ?? fallback;
        if (prop.objectReferenceValue == null)
            EditorGUILayout.LabelField(fallback != null ? $"Uses the template style '{fallback.name}'." : "Uses the Default style.", EditorStyles.miniLabel);
        if (style == null) return;
        open = EditorGUILayout.Foldout(open, $"Edit style '{style.name}' (place, box, text styles, animation)", true);
        if (!open) return;
        Editor.CreateCachedEditor(style, null, ref cached);
        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox)) cached.OnInspectorGUI();
    }

    static void Section(string title) { EditorGUILayout.Space(8f); EditorGUILayout.LabelField(title, EditorStyles.boldLabel); }
    static void Prop(SerializedProperty parent, string name, string label = null)
    {
        var p = parent.FindPropertyRelative(name);
        if (p == null) return;
        if (label != null) EditorGUILayout.PropertyField(p, new GUIContent(label, p.tooltip), true);
        else EditorGUILayout.PropertyField(p, true);
    }

    void Swap(int a, int b)
    {
        Undo.RecordObject(template, "Move Story Item");
        (template.entries[a], template.entries[b]) = (template.entries[b], template.entries[a]);
        selected = b; Dirty();
    }

    void Dirty() { EditorUtility.SetDirty(template); so = null; }

    // ------------------------------------------------------------------ scene

    void OnSceneGUI(SceneView view)
    {
        if (!placing || template == null || template.entries.Count == 0) return;
        Event ev = Event.current;
        if (ev.type == EventType.KeyDown && ev.keyCode == KeyCode.Escape) { placing = false; ev.Use(); Repaint(); return; }
        HandleUtility.AddDefaultControl(GUIUtility.GetControlID(FocusType.Passive));

        Ray ray = HandleUtility.GUIPointToWorldRay(ev.mousePosition);
        if (!Physics.Raycast(ray, out RaycastHit hit, 2000f, ~0, QueryTriggerInteraction.Ignore)) return;
        var e = template.entries[selected];
        Handles.color = new Color(0.95f, 0.78f, 0.3f, 0.9f);
        if (e.settings.shape == StoryZoneSettings.AreaShape.Sphere) Handles.DrawWireDisc(hit.point + e.settings.areaOffset, Vector3.up, e.settings.radius);
        else Handles.DrawWireCube(hit.point + e.settings.areaOffset, e.settings.boxSize);
        Handles.Label(hit.point + Vector3.up * 0.5f, e.name, EditorStyles.whiteBoldLabel);
        if (ev.type == EventType.MouseMove) view.Repaint();

        if (ev.type == EventType.MouseDown && ev.button == 0 && !ev.alt)
        {
            Place(e, hit.point, hit.normal);
            ev.Use();
        }
    }

    static Transform SceneRoot()
    {
        var root = GameObject.Find("Story Items");
        if (root == null) { root = new GameObject("Story Items"); Undo.RegisterCreatedObjectUndo(root, "Story Items"); }
        return root.transform;
    }

    void Place(StoryItemTemplate.Entry e, Vector3 point, Vector3 normal)
    {
        if (e.prefab == null) return;
        Transform root = SceneRoot();
        var go = PrefabUtility.IsPartOfPrefabAsset(e.prefab)
            ? (GameObject)PrefabUtility.InstantiatePrefab(e.prefab, root)
            : Instantiate(e.prefab, root);
        go.name = e.prefab.name;
        Undo.RegisterCreatedObjectUndo(go, "Place Story Item");
        // Sits on the ground.
        go.transform.position = point;
        var rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length > 0)
        {
            Bounds b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
            go.transform.position += Vector3.up * (point.y - b.min.y);
        }
        go.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * e.prefab.transform.rotation;
        var z = MakeZone(go, e);
        Selection.activeGameObject = z != null ? z.gameObject : go;
    }

    StoryItemZone MakeZone(GameObject target, StoryItemTemplate.Entry e)
    {
        if (target == null) return null;
        // Already has one for this object: update it.
        StoryItemZone zone = PlacedZones().FirstOrDefault(z => z.target == target);
        if (zone == null)
        {
            var zgo = new GameObject("Story Zone - " + e.name);
            Undo.RegisterCreatedObjectUndo(zgo, "Story Zone");
            zgo.transform.SetParent(SceneRoot(), false);
            zgo.transform.position = target.transform.position;
            zone = zgo.AddComponent<StoryItemZone>();
        }
        else Undo.RecordObject(zone, "Story Zone");
        zone.target = target;
        zone.template = template;
        zone.templateEntry = e.name;
        zone.settings = template.Resolved(e);
        Undo.RegisterFullObjectHierarchyUndo(target, "Story Item");
        zone.ApplyToTarget();
        EditorUtility.SetDirty(zone);
        EditorUtility.SetDirty(target);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(zone.gameObject.scene);
        return zone;
    }

    static List<StoryItemZone> PlacedZones() =>
        FindObjectsByType<StoryItemZone>(FindObjectsInactive.Include).Where(z => !EditorUtility.IsPersistent(z)).ToList();

    void AttachAll()
    {
        int made = 0, missing = 0;
        var log = new List<string>();
        var all = FindObjectsByType<Transform>(FindObjectsInactive.Include).Where(t => !EditorUtility.IsPersistent(t)).ToList();
        foreach (var e in template.entries)
        {
            if (string.IsNullOrWhiteSpace(e.sceneObjectName)) continue;
            var hits = all.Where(t => t.name == e.sceneObjectName.Trim() && t.GetComponentInParent<StoryItemZone>() == null).ToList();
            if (hits.Count == 0) { missing++; log.Add($"no '{e.sceneObjectName}' in the scene"); continue; }
            foreach (var t in hits) { MakeZone(t.gameObject, e); made++; }
        }
        EditorUtility.DisplayDialog("Attach To Scene Objects", $"Zones made / updated: {made}\nNot found: {missing}\n\n" + string.Join("\n", log.Take(12)), "OK");
    }

    void UpdatePlaced()
    {
        int n = 0;
        foreach (var z in PlacedZones())
        {
            if (z.template != template) continue;
            var e = template.Find(z.templateEntry);
            if (e == null) continue;
            Undo.RecordObject(z, "Update Story Zone");
            z.settings = template.Resolved(e);
            if (z.target != null) Undo.RegisterFullObjectHierarchyUndo(z.target, "Story Item");
            z.ApplyToTarget();
            EditorUtility.SetDirty(z);
            n++;
        }
        if (n > 0) UnityEditor.SceneManagement.EditorSceneManager.MarkAllScenesDirty();
        ShowNotification(new GUIContent($"Updated {n} zone(s)"));
    }

    // ------------------------------------------------------------------ assets

    public static void EnsureFolders()
    {
        if (!AssetDatabase.IsValidFolder(Root)) AssetDatabase.CreateFolder("Assets", "Story");
        if (!AssetDatabase.IsValidFolder(TemplateFolder)) AssetDatabase.CreateFolder(Root, "Templates");
        if (!AssetDatabase.IsValidFolder(StyleFolder)) AssetDatabase.CreateFolder(Root, "Styles");
    }

    static StoryItemTemplate CreateTemplate(string name)
    {
        EnsureFolders();
        var t = CreateInstance<StoryItemTemplate>();
        t.nearbyStyle = StoryTemplatesSetup.StylePreset("Default");
        t.collectedStyle = t.nearbyStyle;
        t.entries.Add(new StoryItemTemplate.Entry { name = "Story Item 1" });
        string path = AssetDatabase.GenerateUniqueAssetPath($"{TemplateFolder}/{name}.asset");
        AssetDatabase.CreateAsset(t, path);
        AssetDatabase.SaveAssets();
        return t;
    }

    static StoryMessageStyle CreateStyle(string name, StoryMessageStyle copyFrom)
    {
        EnsureFolders();
        var st = copyFrom != null ? Instantiate(copyFrom) : CreateInstance<StoryMessageStyle>();
        string path = AssetDatabase.GenerateUniqueAssetPath($"{StyleFolder}/{name}.asset");
        AssetDatabase.CreateAsset(st, path);
        AssetDatabase.SaveAssets();
        return st;
    }
}

/// <summary>The message style presets and the Radio Questline template.</summary>
public static class StoryTemplatesSetup
{
    const string Items = "Assets/PREFABS/Game Items/";

    /// <summary>Finds or makes a preset style: Default, Radio, Journal, Warning, Quest. Default lives in Resources (used when none is set).</summary>
    public static StoryMessageStyle StylePreset(string preset)
    {
        StoryItemPlacerWindow.EnsureFolders();
        string path = preset == "Default" ? StoryItemPlacerWindow.DefaultStylePath : $"{StoryItemPlacerWindow.StyleFolder}/{preset}.asset";
        var st = AssetDatabase.LoadAssetAtPath<StoryMessageStyle>(path);
        if (st != null) return st;
        if (preset == "Default")
        {
            if (!AssetDatabase.IsValidFolder("Assets/Resources/StoryMessageStyles")) AssetDatabase.CreateFolder("Assets/Resources", "StoryMessageStyles");
        }
        st = ScriptableObject.CreateInstance<StoryMessageStyle>();
        var game = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/UI/Graphics/BAHNSCHRIFT 1 SDF.asset");
        var mono = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset");
        var old = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/UI/Crafting/Fonts/Generated/IMFellEnglish SDF.asset");
        var oldItalic = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/UI/Crafting/Fonts/Generated/IMFellEnglish Italic SDF.asset");
        st.title.font = st.body.font = game;
        switch (preset)
        {
            case "Radio":
                st.place = StoryMessageStyle.ScreenPlace.BottomCenter; st.offset = new Vector2(0f, 190f); st.width = 700f;
                st.backgroundColor = new Color(0.02f, 0.06f, 0.03f, 0.88f);
                st.borderColor = new Color(0.3f, 0.95f, 0.45f, 0.6f); st.borderWidth = 1.5f;
                st.accentColor = new Color(0.3f, 0.95f, 0.45f, 1f); st.accentWidth = 4f;
                st.title.font = st.body.font = mono != null ? mono : game;
                st.title.color = new Color(0.45f, 1f, 0.55f); st.title.size = 24f; st.title.letterSpacing = 8f;
                st.body.color = new Color(0.75f, 1f, 0.78f); st.body.size = 22f;
                st.showMotion = StoryMessageStyle.Motion.SlideFromBottom; st.hideMotion = StoryMessageStyle.Motion.Fade;
                st.typewriter = true; st.lettersPerSecond = 40f;
                break;
            case "Journal":
                st.place = StoryMessageStyle.ScreenPlace.MiddleRight; st.offset = new Vector2(-60f, 0f); st.width = 520f;
                st.backgroundColor = new Color(0.93f, 0.87f, 0.72f, 0.96f);
                st.borderColor = new Color(0.4f, 0.28f, 0.15f, 0.8f); st.borderWidth = 2f; st.accentWidth = 0f;
                st.title.font = old != null ? old : game; st.title.color = new Color(0.3f, 0.18f, 0.08f); st.title.size = 34f;
                st.title.upperCase = false; st.title.bold = false; st.title.letterSpacing = 0f; st.title.alignment = TextAlignmentOptions.Center;
                st.body.font = oldItalic != null ? oldItalic : game; st.body.color = new Color(0.25f, 0.17f, 0.1f); st.body.size = 26f;
                st.body.alignment = TextAlignmentOptions.Center;
                st.showMotion = StoryMessageStyle.Motion.SlideFromRight; st.hideMotion = StoryMessageStyle.Motion.SlideFromRight; st.slideDistance = 140f;
                break;
            case "Quest":
                // Same look as the quest tracker panel (RadioQuest / TempleQuest): title = small orange header line,
                // message = bold white line. Rich text works in the message, e.g. "<i><size=15><color=#BFBFB3>..."
                st.place = StoryMessageStyle.ScreenPlace.TopLeft; st.offset = new Vector2(28f, -210f); st.width = 460f;
                st.backgroundColor = new Color(0.04f, 0.04f, 0.04f, 0.55f);
                st.borderWidth = 0f;
                st.accentColor = new Color(1f, 0.62f, 0.18f, 1f); st.accentWidth = 4f;
                st.padding = new Vector4(14f, 22f, 14f, 16f); st.lineGap = 6f;
                st.title.font = st.body.font = mono != null ? mono : game;
                st.title.size = 15f; st.title.color = new Color(1f, 0.62f, 0.18f); st.title.bold = true; st.title.upperCase = true;
                st.title.letterSpacing = 3f; st.title.outline = 0.2f; st.title.outlineColor = new Color(0f, 0f, 0f, 0.8f);
                st.body.size = 22f; st.body.color = new Color(0.95f, 0.92f, 0.85f); st.body.bold = true;
                st.body.outline = 0.2f; st.body.outlineColor = new Color(0f, 0f, 0f, 0.8f);
                st.showMotion = StoryMessageStyle.Motion.SlideFromLeft; st.hideMotion = StoryMessageStyle.Motion.Fade;
                st.showSeconds = 0.4f; st.hideSeconds = 0.35f; st.slideDistance = 60f;
                break;
            case "Warning":
                st.place = StoryMessageStyle.ScreenPlace.Center; st.offset = new Vector2(0f, 180f); st.width = 640f;
                st.backgroundColor = new Color(0.18f, 0.02f, 0.02f, 0.85f);
                st.borderColor = new Color(1f, 0.3f, 0.25f, 0.9f); st.accentColor = new Color(1f, 0.3f, 0.25f, 1f);
                st.title.color = new Color(1f, 0.45f, 0.4f); st.title.alignment = TextAlignmentOptions.Center;
                st.body.alignment = TextAlignmentOptions.Center;
                st.showMotion = StoryMessageStyle.Motion.Pop; st.hideMotion = StoryMessageStyle.Motion.Fade; st.pulse = true;
                break;
        }
        AssetDatabase.CreateAsset(st, path);
        AssetDatabase.SaveAssets();
        return st;
    }

    [MenuItem("Tools/The Last Expedition/Story Items/Make Quest Message Style")]
    static void MenuQuestStyle() => Selection.activeObject = StylePreset("Quest");

    [MenuItem("Tools/The Last Expedition/Story Items/Make Radio Questline Template")]
    static void MenuRadio() => Selection.activeObject = BuildRadioTemplate();

    /// <summary>The radio repair + walkie-talkie questline: every item the player has to find, with its messages.</summary>
    public static StoryItemTemplate BuildRadioTemplate()
    {
        StoryItemPlacerWindow.EnsureFolders();
        string path = StoryItemPlacerWindow.TemplateFolder + "/Radio Questline.asset";
        var t = AssetDatabase.LoadAssetAtPath<StoryItemTemplate>(path);
        bool isNew = t == null;
        if (isNew) t = ScriptableObject.CreateInstance<StoryItemTemplate>();
        else Undo.RecordObject(t, "Radio Questline Template");

        t.notes = "Radio repair (7 stages) + Answer the call. Items the player must find, in quest order. " +
                  "Attach To Scene Objects puts zones on the loot already in the map; tools stay normal inventory items.";
        t.nearbyStyle = StylePreset("Radio");
        t.collectedStyle = StylePreset("Radio");
        t.entries.Clear();

        void Add(string name, string prefab, string sceneName, string near, string got, bool story = false, float radius = 9f, string storyText = "")
        {
            var e = new StoryItemTemplate.Entry
            {
                name = name,
                prefab = prefab != null ? AssetDatabase.LoadAssetAtPath<GameObject>(prefab) : null,
                sceneObjectName = sceneName ?? "",
            };
            var s = e.settings;
            s.radius = radius;
            s.nearbyTitle = "Something is nearby";
            s.nearbyText = near;
            s.nearbyCloseSeconds = 8f;
            s.nearbyEveryTime = false;
            s.collectedTitle = "{name} found";
            s.collectedText = got;
            s.isStoryItem = story;
            s.storyName = story ? name : "";
            s.description = storyText;
            s.canBeDropped = !story;
            s.order = 20 + t.entries.Count;
            t.entries.Add(e);
        }

        Add("Screwdriver", Items + "Screwdriver_Tool.prefab", "Screwdriver_Tool",
            "A tool glints somewhere close. Something to open the radio's maintenance panel?",
            "Hold it and left click the radio's panel screws to open it.");
        Add("Power Cable", Items + "Cable.prefab", "Cable",
            "Loose cable lying around here - the radio's wiring is torn.",
            "Now find duct tape to fix the wiring.");
        Add("Duct Tape", Items + "DuctTape_Item.prefab", "DuctTape_Item",
            "A roll of something sticky is nearby.",
            "Reconnect the radio's wires and tape them.");
        Add("Spare Fuse", "Assets/Building/FacilityProps/Quest/Prefabs/PF_Fuse.prefab", "SM_RQ_Fuse",
            "A spare part is lying on the desk somewhere.",
            "Swap out the burnt fuse inside the radio (screwdriver).", radius: 5f);
        Add("Gasoline", Items + "SM_Canister.prefab", "SM_Canister",
            "You smell fuel. A canister must be close.",
            "Pour it into the generator outside.");
        Add("Spanner", Items + "Spanner_Tool.prefab", "Spanner_Tool",
            "Heavy tools are stored around here.",
            "Tighten the generator's loose connections with it.");
        Add("Radio Battery", null, "SM_RadioBattery",
            "The radio needs its own power. A battery should be near the desk.",
            "Fit it in the battery bay beside the radio.", radius: 6f);
        Add("Hammer", Items + "Hammer_Tool.prefab", "Hammer_Tool",
            "Something heavy to straighten metal is nearby.",
            "Straighten the antenna's bent support with it.");
        Add("Radio Script", null, "Radio Script",
            "Papers are pinned near the radio. Someone left instructions.",
            "Read it, then turn the dial to the right frequency.", story: true, radius: 5f,
            storyText: "A sheet with the call procedure and the Base Camp frequency.");
        t.entries[t.entries.Count - 1].settings.pickup = StoryZoneSettings.PickupMode.QuestStep;   // stays on the desk: found once read
        t.entries[t.entries.Count - 1].settings.questKey = RadioQuest.ScriptRead;
        t.entries[t.entries.Count - 1].settings.collectedTitle = "Radio script read";
        Add("Walkie-Talkie", Items + "Walkie Talkie.prefab", "Walkie Talkie",
            "A field radio crackles somewhere close.",
            "Follow the static and answer the call with it in hand.", radius: 6f);

        if (isNew) AssetDatabase.CreateAsset(t, path);
        EditorUtility.SetDirty(t);
        AssetDatabase.SaveAssets();
        return t;
    }
}

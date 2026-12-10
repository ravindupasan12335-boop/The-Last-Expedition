using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using TMPro;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > The Last Expedition > Sound > Sound Painter.
/// Three kinds of Sound Area, each painted onto the map with a brush:
///   AMBIENT  surrounding sounds while the player is inside (loop or every few seconds, day / night / hours).
///            "Sound Source" mode: click in the area to put the sound's source there (3D).
///   MUSIC    the background music changes when the player walks in or picks up an item.
///   VOICE    a player voice line with subtitles (tick) when they reach the place or pick up an item.
/// Paint = click / drag adds circles, Erase = removes them. Esc stops the brush.
/// </summary>
public class SoundPainterWindow : EditorWindow
{
    enum Mode { None, Paint, Erase, SoundSource }

    SoundArea.Kind tab = SoundArea.Kind.Ambient;
    SoundArea area;
    Mode mode = Mode.None;
    float brush = 8f;
    Vector2 listScroll, fieldScroll;
    SerializedObject so;
    Vector3 lastPaint = Vector3.positiveInfinity;

    [MenuItem("Tools/The Last Expedition/Sound/Sound Painter", priority = 0)]
    static void Open()
    {
        var w = GetWindow<SoundPainterWindow>("Sound Painter");
        w.minSize = new Vector2(760f, 520f);
    }

    void OnEnable()
    {
        SceneView.duringSceneGui += OnSceneGUI;
        brush = EditorPrefs.GetFloat("TLE.SoundPainter.Brush", 8f);
        Selection.selectionChanged += OnSelection;
    }

    void OnDisable()
    {
        SceneView.duringSceneGui -= OnSceneGUI;
        Selection.selectionChanged -= OnSelection;
        EditorPrefs.SetFloat("TLE.SoundPainter.Brush", brush);
        StopPreview();
    }

    void OnSelection()
    {
        var s = Selection.activeGameObject != null ? Selection.activeGameObject.GetComponentInParent<SoundArea>() : null;
        if (s != null && s != area) { area = s; tab = s.kind; so = null; Repaint(); }
    }

    static List<SoundArea> Areas(SoundArea.Kind k) =>
        FindObjectsByType<SoundArea>(FindObjectsInactive.Include).Where(a => a.kind == k && !EditorUtility.IsPersistent(a)).OrderBy(a => a.name).ToList();

    // ------------------------------------------------------------------ GUI

    void OnGUI()
    {
        using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
        {
            foreach (SoundArea.Kind k in System.Enum.GetValues(typeof(SoundArea.Kind)))
            {
                string label = k == SoundArea.Kind.Ambient ? "AMBIENT SOUNDS" : k == SoundArea.Kind.Music ? "MUSIC" : "VOICE + SUBTITLES";
                if (GUILayout.Toggle(tab == k, label, EditorStyles.toolbarButton, GUILayout.Width(150f)) && tab != k)
                { tab = k; area = null; mode = Mode.None; so = null; }
            }
            GUILayout.FlexibleSpace();
            bool subs = SoundSettings.SubtitlesOn;
            bool now = GUILayout.Toggle(subs, new GUIContent(" Subtitles On (game setting)", "The player's subtitles setting (saved). Voice areas also have their own tick."), EditorStyles.toolbarButton);
            if (now != subs) SoundSettings.SubtitlesOn = now;
        }

        using (new EditorGUILayout.HorizontalScope())
        {
            using (new EditorGUILayout.VerticalScope(GUILayout.Width(230f))) DrawList();
            using (new EditorGUILayout.VerticalScope()) DrawArea();
        }
    }

    void DrawList()
    {
        EditorGUILayout.LabelField($"{tab.ToString().ToUpper()} AREAS IN THE SCENE", EditorStyles.boldLabel);
        listScroll = EditorGUILayout.BeginScrollView(listScroll, GUILayout.ExpandHeight(true));
        foreach (var a in Areas(tab))
        {
            var st = new GUIStyle(a == area ? EditorStyles.helpBox : EditorStyles.label) { richText = true };
            string info = a.wholeMap ? "whole map" : $"{a.blobs.Count} circles";
            if (tab == SoundArea.Kind.Ambient) info += $", {a.sources.Count} sources";
            if (GUILayout.Button($"{a.name}  <color=#999>({info})</color>", st, GUILayout.Height(20f)))
            { area = a; so = null; Selection.activeGameObject = a.gameObject; GUI.FocusControl(null); }
        }
        EditorGUILayout.EndScrollView();
        Color bg = GUI.backgroundColor;
        GUI.backgroundColor = SoundArea.KindColor(tab);
        if (GUILayout.Button($"+ New {tab} Area", GUILayout.Height(28f))) NewArea();
        GUI.backgroundColor = bg;
        EditorGUILayout.HelpBox(Help(tab), MessageType.None);
    }

    static string Help(SoundArea.Kind k) => k switch
    {
        SoundArea.Kind.Ambient => "Paint where the sound is heard. Sound Source: click inside the area to put the sound there (none = all around the player).",
        SoundArea.Kind.Music => "Paint the place (or tick Whole Map for the default music). The music changes when the player walks in, or when they pick up the item.",
        _ => "Paint the place, or use Pick Up Item. The voice plays once, with subtitles if ticked (and the game setting is on).",
    };

    void NewArea()
    {
        var root = GameObject.Find("Sound Areas");
        if (root == null) { root = new GameObject("Sound Areas"); Undo.RegisterCreatedObjectUndo(root, "Sound Areas"); }
        var go = new GameObject($"{tab} Area {Areas(tab).Count + 1}");
        Undo.RegisterCreatedObjectUndo(go, "New Sound Area");
        go.transform.SetParent(root.transform, false);
        SceneView sv = SceneView.lastActiveSceneView;
        if (sv != null && Physics.Raycast(new Ray(sv.camera.transform.position, sv.camera.transform.forward), out RaycastHit hit, 2000f, ~0, QueryTriggerInteraction.Ignore))
            go.transform.position = hit.point;
        else if (sv != null) go.transform.position = sv.pivot;
        var a = go.AddComponent<SoundArea>();
        a.kind = tab;
        if (tab == SoundArea.Kind.Music) { a.volume = 0.5f; a.fadeSeconds = 3f; }
        if (tab == SoundArea.Kind.Voice)
        {
            a.volume = 1f; a.fadeSeconds = 0f;
            a.subtitles.Add(new SoundArea.SubtitleLine { speaker = "", text = "What is this place..." });
        }
        area = a; so = null;
        mode = Mode.Paint;
        Selection.activeGameObject = go;
        SceneView.RepaintAll();
    }

    void DrawArea()
    {
        if (area == null) { EditorGUILayout.HelpBox($"Make a {tab} area with + New, or pick one on the left.", MessageType.Info); return; }
        if (so == null || so.targetObject != area) so = new SerializedObject(area);
        so.Update();

        // Brush tools
        using (new EditorGUILayout.HorizontalScope())
        {
            ModeButton(Mode.Paint, "PAINT AREA", new Color(0.35f, 0.85f, 0.55f));
            ModeButton(Mode.Erase, "ERASE", new Color(0.9f, 0.4f, 0.35f));
            if (tab == SoundArea.Kind.Ambient) ModeButton(Mode.SoundSource, "SOUND SOURCE (click)", new Color(0.95f, 0.78f, 0.3f));
            ModeButton(Mode.None, "STOP", Color.gray);
        }
        brush = EditorGUILayout.Slider(new GUIContent("Brush Radius", "Size of each painted circle (m)."), brush, 1f, 60f);
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Frame In Scene")) { Selection.activeGameObject = area.gameObject; SceneView.lastActiveSceneView?.FrameSelected(); }
            if (GUILayout.Button("Clear Painted Area")) { Undo.RecordObject(area, "Clear Area"); area.blobs.Clear(); EditorUtility.SetDirty(area); }
            if (tab == SoundArea.Kind.Ambient && GUILayout.Button("Clear Sound Sources")) { Undo.RecordObject(area, "Clear Sources"); area.sources.Clear(); EditorUtility.SetDirty(area); }
            if (GUILayout.Button("Delete Area") && EditorUtility.DisplayDialog("Delete", $"Delete '{area.name}'?", "Delete", "Cancel"))
            { Undo.DestroyObjectImmediate(area.gameObject); area = null; so = null; return; }
        }

        fieldScroll = EditorGUILayout.BeginScrollView(fieldScroll);
        EditorGUI.BeginChangeCheck();
        string nm = EditorGUILayout.TextField("Name", area.name);
        if (EditorGUI.EndChangeCheck()) { Undo.RecordObject(area.gameObject, "Rename"); area.gameObject.name = nm; }

        Head("SOUND");
        P("clips", area.kind == SoundArea.Kind.Voice && area.playInOrder ? "Audio Clips (in order)" : "Audio Clips (random pick)");
        DrawPreview();
        P("volume"); P("fadeSeconds", "Fade In/Out (s)"); P("startDelay", "Start Delay (s)");

        Head("WHEN");
        P("time", "Plays");
        if (area.time == SoundArea.TimeFilter.Hours)
        {
            P("fromHour", "From Hour"); P("toHour", "To Hour");
            EditorGUILayout.LabelField($"Clock: sunrise = 6:00. Now: {(Application.isPlaying && SoundArea.ClockHour >= 0 ? SoundArea.ClockHour.ToString("0.0") : "-")}", EditorStyles.miniLabel);
        }

        Head("AREA");
        if (tab == SoundArea.Kind.Music) P("wholeMap", "Whole Map (default music)");
        P("height", "Height Above/Below (m)");
        EditorGUILayout.LabelField($"{area.blobs.Count} painted circles.", EditorStyles.miniLabel);

        switch (tab)
        {
            case SoundArea.Kind.Ambient:
                Head("AMBIENT");
                P("loop", "Loop");
                if (!area.loop) P("interval", "Every (min-max s)");
                P("hearDistance", "Source Heard Up To (m)");
                EditorGUILayout.LabelField(area.sources.Count == 0 ? "No sound sources: heard all around the player (2D)." : $"{area.sources.Count} sound sources (3D). Shift+click in Sound Source mode removes one.", EditorStyles.miniLabel);
                break;
            case SoundArea.Kind.Music:
                Head("MUSIC");
                P("trigger", "Changes When"); if (area.trigger == SoundArea.Trigger.PickUpItem) P("itemName", "Item Name");
                if (area.trigger == SoundArea.Trigger.EnterArea) P("stopWhenLeaving", "Back To Previous On Leaving");
                P("priority");
                break;
            case SoundArea.Kind.Voice:
                Head("VOICE");
                P("trigger", "Plays When"); if (area.trigger == SoundArea.Trigger.PickUpItem) P("itemName", "Item Name");
                P("playOnce");
                P("playInOrder", "Play All In Order");
                if (area.playInOrder)
                {
                    P("gapBetweenClips", "Gap Between (min-max s)");
                    P("clipDelays", "Own Delay Before Each Clip (s)");
                    EditorGUILayout.LabelField("Clips play Element 0, 1, 2... Own Delay (if set) wins over the gap. Subtitle times count from the first clip.", EditorStyles.wordWrappedMiniLabel);
                }
                Head("SUBTITLES");
                P("showSubtitles", "Show Subtitles");
                using (new EditorGUI.DisabledScope(!area.showSubtitles))
                {
                    P("subtitles", "Lines (speaker, text, time)");
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        P("subtitleStyle", "Style");
                        if (GUILayout.Button("Subtitles Style", GUILayout.Width(110f))) Selection.activeObject = SubtitleStyle();
                    }
                    if (area.subtitleStyle == null) EditorGUILayout.LabelField("Empty = the Subtitles style (Resources/StoryMessageStyles/Subtitles).", EditorStyles.miniLabel);
                }
                using (new EditorGUI.DisabledScope(!Application.isPlaying))
                    if (GUILayout.Button("Play Voice Now (Play mode)")) area.PlayVoice();
                break;
        }
        so.ApplyModifiedProperties();
        EditorGUILayout.EndScrollView();
    }

    void ModeButton(Mode m, string label, Color c)
    {
        Color bg = GUI.backgroundColor;
        if (mode == m) GUI.backgroundColor = c;
        if (GUILayout.Button(mode == m && m != Mode.None ? label + "  (Esc)" : label, GUILayout.Height(28f)))
        { mode = m; SceneView.RepaintAll(); if (m != Mode.None) SceneView.lastActiveSceneView?.Focus(); }
        GUI.backgroundColor = bg;
    }

    static void Head(string t) { EditorGUILayout.Space(6f); EditorGUILayout.LabelField(t, EditorStyles.boldLabel); }

    void P(string prop, string label = null)
    {
        var p = so.FindProperty(prop);
        if (p == null) return;
        EditorGUILayout.PropertyField(p, label != null ? new GUIContent(label, p.tooltip) : null, true);
    }

    // ------------------------------------------------------------------ clip preview (editor)

    AudioClip previewing;

    void DrawPreview()
    {
        var list = area.clips?.Where(c => c != null).ToList() ?? new List<AudioClip>();
        if (list.Count == 0) return;
        using (new EditorGUILayout.HorizontalScope())
        {
            GUILayout.Label("Listen:", GUILayout.Width(50f));
            foreach (var c in list.Take(5))
                if (GUILayout.Button((previewing == c ? "■ " : "▶ ") + c.name, EditorStyles.miniButton))
                {
                    if (previewing == c) StopPreview(); else { StopPreview(); PlayPreview(c); }
                }
        }
    }

    static System.Type AudioUtil => typeof(AudioImporter).Assembly.GetType("UnityEditor.AudioUtil");

    void PlayPreview(AudioClip c)
    {
        var m = AudioUtil?.GetMethod("PlayPreviewClip", BindingFlags.Static | BindingFlags.Public, null, new[] { typeof(AudioClip), typeof(int), typeof(bool) }, null);
        if (m == null) return;
        m.Invoke(null, new object[] { c, 0, false });
        previewing = c;
    }

    void StopPreview()
    {
        AudioUtil?.GetMethod("StopAllPreviewClips", BindingFlags.Static | BindingFlags.Public)?.Invoke(null, null);
        previewing = null;
    }

    // ------------------------------------------------------------------ scene painting

    void OnSceneGUI(SceneView view)
    {
        if (area == null) return;
        Event ev = Event.current;

        // Always show the selected area's circles and sources with handles to move sources.
        Color kc = SoundArea.KindColor(area.kind);
        Handles.color = new Color(kc.r, kc.g, kc.b, 0.08f);
        foreach (var b in area.blobs) Handles.DrawSolidDisc(area.transform.TransformPoint(b.center), Vector3.up, b.radius);
        if (area.kind == SoundArea.Kind.Ambient)
            for (int i = 0; i < area.sources.Count; i++)
            {
                Vector3 w = area.transform.TransformPoint(area.sources[i]);
                Handles.color = new Color(0.95f, 0.78f, 0.3f, 0.25f);
                Handles.DrawWireDisc(w, Vector3.up, area.hearDistance);
                EditorGUI.BeginChangeCheck();
                Vector3 nw = Handles.PositionHandle(w, Quaternion.identity);
                if (EditorGUI.EndChangeCheck()) { Undo.RecordObject(area, "Move Sound Source"); area.sources[i] = area.transform.InverseTransformPoint(nw); EditorUtility.SetDirty(area); }
            }

        if (mode == Mode.None) return;
        if (ev.type == EventType.KeyDown && ev.keyCode == KeyCode.Escape) { mode = Mode.None; ev.Use(); Repaint(); return; }
        HandleUtility.AddDefaultControl(GUIUtility.GetControlID(FocusType.Passive));

        Ray ray = HandleUtility.GUIPointToWorldRay(ev.mousePosition);
        if (!Physics.Raycast(ray, out RaycastHit hit, 3000f, ~0, QueryTriggerInteraction.Ignore)) return;
        Vector3 p = hit.point;

        Handles.color = mode == Mode.Erase ? new Color(1f, 0.4f, 0.35f) : mode == Mode.SoundSource ? new Color(0.95f, 0.78f, 0.3f) : kc;
        if (mode == Mode.SoundSource) { Handles.DrawWireDisc(p, hit.normal, 0.8f); Handles.DrawLine(p, p + Vector3.up * 2.5f); }
        else Handles.DrawWireDisc(p, Vector3.up, brush);
        if (ev.type == EventType.MouseMove) view.Repaint();

        bool down = ev.type == EventType.MouseDown && ev.button == 0 && !ev.alt;
        bool drag = ev.type == EventType.MouseDrag && ev.button == 0 && !ev.alt;
        if (!down && !drag) return;

        switch (mode)
        {
            case Mode.Paint:
                if (drag && (p - lastPaint).sqrMagnitude < (brush * 0.5f) * (brush * 0.5f)) break;
                Undo.RecordObject(area, "Paint Sound Area");
                if (area.blobs.Count == 0) { Undo.RecordObject(area.transform, "Paint"); area.transform.position = p; }
                area.blobs.Add(new SoundArea.Blob { center = area.transform.InverseTransformPoint(p), radius = brush });
                lastPaint = p;
                break;
            case Mode.Erase:
                Undo.RecordObject(area, "Erase Sound Area");
                area.blobs.RemoveAll(b => { Vector3 c = area.transform.TransformPoint(b.center); c.y = p.y; return (c - p).magnitude < brush + b.radius * 0.5f; });
                break;
            case Mode.SoundSource:
                if (!down) break;
                Undo.RecordObject(area, "Sound Source");
                if (ev.shift)
                {
                    int best = -1; float bd = 4f;
                    for (int i = 0; i < area.sources.Count; i++)
                    {
                        float d = Vector3.Distance(area.transform.TransformPoint(area.sources[i]), p);
                        if (d < bd) { bd = d; best = i; }
                    }
                    if (best >= 0) area.sources.RemoveAt(best);
                }
                else
                {
                    if (area.blobs.Count > 0 && !area.Contains(p)) ShowNotification(new GUIContent("Outside the painted area - added anyway"));
                    area.sources.Add(area.transform.InverseTransformPoint(p + Vector3.up * 1f));
                }
                break;
        }
        EditorUtility.SetDirty(area);
        so = null;
        ev.Use();
        Repaint();
    }

    // ------------------------------------------------------------------ subtitles style

    public static StoryMessageStyle SubtitleStyle()
    {
        const string path = "Assets/Resources/StoryMessageStyles/Subtitles.asset";
        var st = AssetDatabase.LoadAssetAtPath<StoryMessageStyle>(path);
        if (st != null) return st;
        if (!AssetDatabase.IsValidFolder("Assets/Resources/StoryMessageStyles")) AssetDatabase.CreateFolder("Assets/Resources", "StoryMessageStyles");
        st = CreateInstance<StoryMessageStyle>();
        var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/UI/Graphics/BAHNSCHRIFT 1 SDF.asset");
        st.title.font = st.body.font = font;
        st.place = StoryMessageStyle.ScreenPlace.BottomCenter;
        st.offset = new Vector2(0f, 70f);
        st.width = 1100f;
        st.backgroundColor = new Color(0f, 0f, 0f, 0.55f);
        st.borderWidth = 0f; st.accentWidth = 0f;
        st.padding = new Vector4(24f, 24f, 10f, 12f);
        st.lineGap = 2f;
        st.title.size = 22f; st.title.color = new Color(1f, 0.85f, 0.4f); st.title.upperCase = false; st.title.letterSpacing = 1f;
        st.title.alignment = TextAlignmentOptions.Center;
        st.body.size = 30f; st.body.color = Color.white; st.body.alignment = TextAlignmentOptions.Center; st.body.outline = 0.15f;
        st.showMotion = StoryMessageStyle.Motion.Fade; st.hideMotion = StoryMessageStyle.Motion.Fade;
        st.showSeconds = 0.2f; st.hideSeconds = 0.25f;
        AssetDatabase.CreateAsset(st, path);
        AssetDatabase.SaveAssets();
        return st;
    }

    [InitializeOnLoadMethod]
    static void EnsureSubtitleStyle() => EditorApplication.delayCall += () => { if (!EditorApplication.isPlayingOrWillChangePlaymode) SubtitleStyle(); };
}

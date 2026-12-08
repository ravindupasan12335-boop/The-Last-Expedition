using System.Collections.Generic;
using UnityEditor;
using UnityEditor.IMGUI.Controls;
using UnityEngine;

/// <summary>Scene handles to resize a Radio Quest Area, and the menu that makes one around the station + camp.</summary>
[CustomEditor(typeof(RadioQuestArea))]
public class RadioQuestAreaEditor : Editor
{
    readonly BoxBoundsHandle box = new BoxBoundsHandle();

    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        EditorGUILayout.HelpBox("Drag the orange dots in the Scene view to resize. Move / rotate it like any object. " +
                                "While the player is inside, the radio quest panel shows.", MessageType.None);
        if (GUILayout.Button("Fit Around Station + Camp")) Fit((RadioQuestArea)target, 6f);
    }

    void OnSceneGUI()
    {
        var a = (RadioQuestArea)target;
        using (new Handles.DrawingScope(new Color(1f, 0.62f, 0.18f), Matrix4x4.TRS(a.transform.position, a.transform.rotation, Vector3.one)))
        {
            box.center = Vector3.zero;
            box.size = a.size;
            EditorGUI.BeginChangeCheck();
            box.DrawHandle();
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(a, "Resize Quest Area");
                Undo.RecordObject(a.transform, "Resize Quest Area");
                a.transform.position = a.transform.TransformPoint(box.center);
                a.size = box.size;
            }
        }
    }

    [MenuItem("Tools/The Last Expedition/Radio Quest/Add Quest Area (Station + Camp)")]
    static void Add()
    {
        var existing = Object.FindAnyObjectByType<RadioQuestArea>();
        RadioQuestArea a = existing;
        if (a == null)
        {
            var go = new GameObject("Radio Quest Area");
            Undo.RegisterCreatedObjectUndo(go, "Radio Quest Area");
            var root = GameObject.Find("Radio Quest");
            if (root != null) go.transform.SetParent(root.transform, true);
            a = go.AddComponent<RadioQuestArea>();
        }
        string msg = Fit(a, 6f);
        Selection.activeGameObject = a.gameObject;
        SceneView.lastActiveSceneView?.FrameSelected();
        Debug.Log("Radio Quest Area: " + msg, a);
    }

    /// <summary>Covers the radio station (+ the second station close by), the camp, the loot and every quest part.</summary>
    public static string Fit(RadioQuestArea a, float pad)
    {
        var parts = Object.FindObjectsByType<RadioQuestPart>(FindObjectsInactive.Include);
        if (parts.Length == 0) return "no radio quest parts in the scene";
        Vector3 radio = (RadioQuestPart.Find("Panel") ?? parts[0]).transform.position;

        bool any = false;
        Bounds b = new Bounds(radio, Vector3.zero);
        var used = new List<string>();
        void Grow(Bounds x, string what) { if (x.size == Vector3.zero) return; if (!any) { b = x; any = true; } else b.Encapsulate(x); used.Add(what); }

        foreach (var p in parts) Grow(new Bounds(p.transform.position, Vector3.one * 0.5f), null);
        used.Clear(); used.Add($"{parts.Length} quest parts");

        // Research stations within 70 m of the radio.
        foreach (Transform t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude))
            if (t.name.StartsWith("PF_ResearchStation") && (t.parent == null || !t.parent.name.StartsWith("PF_ResearchStation"))
                && (t.position - radio).magnitude < 70f)
                Grow(WorldBounds(t.gameObject), t.name);
        foreach (string n in new[] { "Facility Props (Camp)", "Facility Loot", "Facility Lights" })
        {
            var go = GameObject.Find(n);
            if (go != null) Grow(WorldBounds(go), n);
        }

        Undo.RecordObject(a, "Fit Quest Area");
        Undo.RecordObject(a.transform, "Fit Quest Area");
        a.transform.rotation = Quaternion.identity;
        a.transform.position = b.center;
        a.size = new Vector3(b.size.x + pad * 2f, Mathf.Max(20f, b.size.y + 10f), b.size.z + pad * 2f);
        EditorUtility.SetDirty(a);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(a.gameObject.scene);
        return $"{a.size.x:0} x {a.size.z:0} m at {b.center}, covers: {string.Join(", ", used)}";
    }

    static Bounds WorldBounds(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
        Bounds b = rs[0].bounds;
        foreach (var r in rs) if (!(r is ParticleSystemRenderer)) b.Encapsulate(r.bounds);
        return b;
    }
}

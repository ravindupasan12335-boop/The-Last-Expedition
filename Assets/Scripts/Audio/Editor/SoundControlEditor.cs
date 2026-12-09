using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// The "Sound Settings" tree in the Hierarchy:
///   Tools > Audio > Sound Settings In Scene   makes it (or adds new sound folders to it) in the open scene.
///   Play mode with no tree in the scene       makes one by itself, so you can start tweaking right away.
///   Stopping Play mode                        keeps every change you made to the tree in Play mode
///                                             (puts the tree into the scene if it was not there). Save the scene after.
/// The Inspector of a node has Play Test (Play mode) and Reset buttons.
/// </summary>
[InitializeOnLoad]
public static class SoundControlEditor
{
    const string RootName = "Sound Settings";
    const string AudioDir = "Assets/Resources/Audio";
    const string SnapshotKey = "SoundControl.PlaySnapshot";

    static SoundControlEditor()
    {
        EditorApplication.playModeStateChanged += OnPlayMode;
    }

    [MenuItem("Tools/Audio/Sound Settings In Scene", false, 1)]
    static void MakeInScene()
    {
        SoundControl root = Build(SceneManager.GetActiveScene(), !Application.isPlaying);
        Selection.activeGameObject = root.gameObject;
        EditorGUIUtility.PingObject(root.gameObject);
        Debug.Log("Sound Settings: the tree is in the Hierarchy (" + root.GetComponentsInChildren<SoundControl>(true).Length +
                  " nodes). Every setting multiplies down the tree." + (Application.isPlaying ? "" : " Save the scene to keep it."));
    }

    // ------------------------------------------------------------------ building the tree

    static SoundControl FindRoot(Scene scene)
    {
        foreach (GameObject go in scene.GetRootGameObjects())
            if (go.TryGetComponent(out SoundControl s) && string.IsNullOrEmpty(s.folder)) return s;
        return null;
    }

    /// <summary>Makes the tree, or adds the folders it is missing. Existing nodes and their values are kept.</summary>
    static SoundControl Build(Scene scene, bool undo)
    {
        SoundControl root = FindRoot(scene);
        if (root == null)
        {
            var go = new GameObject(RootName);
            SceneManager.MoveGameObjectToScene(go, scene);
            if (undo) Undo.RegisterCreatedObjectUndo(go, "Sound Settings");
            root = go.AddComponent<SoundControl>();
            root.folder = "";
        }

        var have = new Dictionary<string, SoundControl>();
        foreach (var n in root.GetComponentsInChildren<SoundControl>(true)) have[n.folder ?? ""] = n;

        foreach (string folder in Folders())
        {
            if (have.ContainsKey(folder)) continue;
            int slash = folder.LastIndexOf('/');
            string parentFolder = slash < 0 ? "" : folder.Substring(0, slash);
            Transform parent = have.TryGetValue(parentFolder, out var p) ? p.transform : root.transform;
            have[folder] = MakeNode(parent, slash < 0 ? folder : folder.Substring(slash + 1), folder, undo);
        }
        if (!have.ContainsKey(SoundControl.OtherFolder))
            have[SoundControl.OtherFolder] = MakeNode(root.transform, "Other Sounds (not from Resources/Audio)", SoundControl.OtherFolder, undo);
        have[SoundControl.OtherFolder].transform.SetAsLastSibling();
        SoundControl.Changed();
        if (!Application.isPlaying) EditorSceneManager.MarkSceneDirty(scene);
        return root;
    }

    static SoundControl MakeNode(Transform parent, string name, string folder, bool undo)
    {
        var go = new GameObject(name);
        if (undo) Undo.RegisterCreatedObjectUndo(go, "Sound Settings");
        go.transform.SetParent(parent, false);
        var s = go.AddComponent<SoundControl>();
        s.folder = folder;
        return s;
    }

    /// <summary>Every folder under Resources/Audio ("Animals", "Animals/Leopard", "Animals/Leopard/Attack"...), parents first.</summary>
    static List<string> Folders()
    {
        var list = new List<string>();
        if (!Directory.Exists(AudioDir)) return list;
        foreach (string d in Directory.GetDirectories(AudioDir, "*", SearchOption.AllDirectories))
            list.Add(d.Replace('\\', '/').Substring(AudioDir.Length + 1));
        return list.OrderBy(f => f.Count(c => c == '/')).ThenBy(f => f, System.StringComparer.Ordinal).ToList();
    }

    // ------------------------------------------------------------------ keeping Play mode changes

    [System.Serializable] class Entry { public string folder; public bool mute, solo; public float volume, pitch, pitchRandomness, hearingRange, spatial; }
    [System.Serializable] class Snapshot { public List<Entry> entries = new List<Entry>(); }

    static void OnPlayMode(PlayModeStateChange change)
    {
        switch (change)
        {
            case PlayModeStateChange.EnteredPlayMode:
                if (!SoundControl.Active) Build(SceneManager.GetActiveScene(), false);   // ready to tweak; kept when you stop
                break;

            case PlayModeStateChange.ExitingPlayMode:
            {
                var snap = new Snapshot();
                foreach (var n in Object.FindObjectsByType<SoundControl>(FindObjectsInactive.Include))
                    snap.entries.Add(new Entry { folder = n.folder ?? "", mute = n.mute, solo = n.solo, volume = n.volume, pitch = n.pitch,
                                                 pitchRandomness = n.pitchRandomness, hearingRange = n.hearingRange, spatial = n.spatial });
                SessionState.SetString(SnapshotKey, JsonUtility.ToJson(snap));
                break;
            }

            case PlayModeStateChange.EnteredEditMode:
            {
                string json = SessionState.GetString(SnapshotKey, "");
                SessionState.EraseString(SnapshotKey);
                if (string.IsNullOrEmpty(json)) break;
                var snap = JsonUtility.FromJson<Snapshot>(json);
                Scene scene = SceneManager.GetActiveScene();
                SoundControl root = FindRoot(scene);
                bool anyTweak = snap.entries.Any(e => e.mute || e.solo || e.volume != 1f || e.pitch != 1f || e.pitchRandomness != 0f || e.hearingRange != 1f || e.spatial != 0f);
                if (root == null && !anyTweak) break;   // nothing changed and no tree: leave the scene alone
                root = Build(scene, true);

                var nodes = root.GetComponentsInChildren<SoundControl>(true).ToDictionary(n => n.folder ?? "");
                int changed = 0;
                foreach (Entry e in snap.entries)
                {
                    if (!nodes.TryGetValue(e.folder, out SoundControl n)) continue;
                    if (n.mute == e.mute && n.solo == e.solo && n.volume == e.volume && n.pitch == e.pitch && n.pitchRandomness == e.pitchRandomness
                        && n.hearingRange == e.hearingRange && n.spatial == e.spatial) continue;
                    Undo.RecordObject(n, "Keep Play mode sound settings");
                    n.mute = e.mute; n.solo = e.solo; n.volume = e.volume; n.pitch = e.pitch;
                    n.pitchRandomness = e.pitchRandomness; n.hearingRange = e.hearingRange; n.spatial = e.spatial;
                    EditorUtility.SetDirty(n);
                    changed++;
                }
                SoundControl.Changed();
                if (changed > 0)
                {
                    EditorSceneManager.MarkSceneDirty(scene);
                    Debug.Log($"Sound Settings: kept your Play mode changes ({changed} node{(changed == 1 ? "" : "s")}). Save the scene to keep them.");
                }
                break;
            }
        }
    }
}

[CustomEditor(typeof(SoundControl))]
[CanEditMultipleObjects]
public class SoundControlInspector : Editor
{
    public override void OnInspectorGUI()
    {
        var s = (SoundControl)target;
        EditorGUILayout.HelpBox(string.IsNullOrEmpty(s.folder) ? "All sounds. Every setting below multiplies into every node under it."
                                : s.folder == SoundControl.OtherFolder ? "Sounds that are not from Resources/Audio (clips set in the Inspector of other scripts)."
                                : "Resources/Audio/" + s.folder + "\nMultiplied with the nodes above it.", MessageType.None);
        serializedObject.Update();
        SerializedProperty p = serializedObject.GetIterator();
        p.NextVisible(true);   // m_Script
        while (p.NextVisible(false))
        {
            if (p.name == "folder") continue;
            EditorGUILayout.PropertyField(p);
        }
        if (serializedObject.ApplyModifiedProperties()) SoundControl.Changed();

        EditorGUILayout.Space();
        EditorGUILayout.BeginHorizontal();
        using (new EditorGUI.DisabledScope(!Application.isPlaying))
            if (GUILayout.Button(new GUIContent("▶ Play Test", "Plays one of these sounds 3 m in front of the camera (Play mode)")))
                foreach (Object o in targets) ((SoundControl)o).PlayTest();
        if (GUILayout.Button("Reset"))
            foreach (Object o in targets)
            {
                Undo.RecordObject(o, "Reset Sound Settings");
                ((SoundControl)o).ResetValues();
                EditorUtility.SetDirty(o);
            }
        EditorGUILayout.EndHorizontal();
    }
}

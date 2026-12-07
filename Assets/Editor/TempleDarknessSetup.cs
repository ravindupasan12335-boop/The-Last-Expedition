using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools > Temple > Add Temple Darkness (open scene): one "Temple Darkness" object whose box covers the whole
/// "Temple" (all its models, 2 m extra). Running it again refits the box and keeps your darkness values.
/// Save the scene yourself (Ctrl+S).
/// </summary>
public static class TempleDarknessSetup
{
    [MenuItem("Tools/Temple/Add Temple Darkness (open scene)")]
    public static void Add()
    {
        GameObject temple = GameObject.Find("Temple");
        if (temple == null) { EditorUtility.DisplayDialog("Temple Darkness", "No 'Temple' object in the open scene.", "OK"); return; }
        Bounds b = default; bool any = false;
        foreach (Renderer r in temple.GetComponentsInChildren<Renderer>())
        {
            if (r is ParticleSystemRenderer) continue;
            if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
        }
        if (!any) { EditorUtility.DisplayDialog("Temple Darkness", "The Temple has no models.", "OK"); return; }
        b.Expand(4f);

        TempleDarkness dark = Object.FindAnyObjectByType<TempleDarkness>(FindObjectsInactive.Include);
        if (dark == null)
        {
            var go = new GameObject("Temple Darkness");
            Undo.RegisterCreatedObjectUndo(go, "Temple Darkness");
            dark = go.AddComponent<TempleDarkness>();
        }
        Undo.RecordObject(dark.transform, "Temple Darkness");
        Undo.RecordObject(dark, "Temple Darkness");
        dark.transform.SetPositionAndRotation(b.center, Quaternion.identity);
        dark.size = b.size;
        Selection.activeGameObject = dark.gameObject;
        EditorSceneManager.MarkSceneDirty(dark.gameObject.scene);
        Debug.Log($"[Temple Darkness] box {b.center} size {b.size}. Tune Ambient / Sun / Exposure on the 'Temple Darkness' object, then save the scene.");
    }
}

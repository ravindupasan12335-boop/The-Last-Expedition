using System;
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Unity throws away every change made in Play mode. This keeps the ones you ask for:
/// in Play mode, the object scripts (Rock, Tool, Fire Axe, Spear...) and Liftable Object show
///   [Keep these values after Play]   -> written back to this object in the scene when Play stops
///   [Keep + apply to prefab]         -> same, and also saved into its prefab (every copy updates)
/// Kept: the object script + Liftable Object on that GameObject (not its position).
///
/// Objects are recognised by where they were in the scene when Play started, so it still works after the item
/// moved into your hand (it gets parented to the camera while held).
/// </summary>
[InitializeOnLoad]
public static class PlayModeValueKeeper
{
    const string StoreKey = "TLE.PlayModeValueKeeper";

    [Serializable] class Entry { public string key; public string type; public int index; public string json; public bool applyToPrefab; public string label; }
    [Serializable] class Store { public List<Entry> entries = new List<Entry>(); }

    // Play mode only: GameObject -> where it was in the scene when Play started.
    static readonly Dictionary<GameObject, string> startKeys = new Dictionary<GameObject, string>();

    static PlayModeValueKeeper()
    {
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
        if (EditorApplication.isPlaying && startKeys.Count == 0) RecordStartKeys(); // after a script reload in Play
    }

    // ---------------------------------------------------------------- Inspector buttons

    /// <summary>The buttons, drawn at the top of the object script / Liftable Object Inspector while playing.</summary>
    public static void DrawButtons(Component component)
    {
        if (!EditorApplication.isPlaying || component == null) return;
        GameObject go = component.gameObject;
        bool known = startKeys.ContainsKey(go);
        int kept = KeptCount(go);

        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        string msg = !known ? "Play mode: this object was created during Play, its values can't be kept."
                   : kept > 0 ? $"Play mode: values kept ({kept} script(s)) - press again after more changes."
                   : "Play mode: changes are lost when you stop, unless you keep them:";
        EditorGUILayout.LabelField(msg, EditorStyles.miniLabel);
        using (new EditorGUI.DisabledScope(!known))
        {
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Keep these values after Play")) Keep(go, false);
            if (GUILayout.Button(new GUIContent("Keep + apply to prefab", "Also save into its prefab so every copy gets these values (only if it is a prefab copy).")))
                Keep(go, true);
            EditorGUILayout.EndHorizontal();
        }
        EditorGUILayout.EndVertical();
        EditorGUILayout.Space(2);
    }

    static List<Component> KeptComponents(GameObject go)
    {
        var list = new List<Component>();
        list.AddRange(go.GetComponents<WorldObject>());
        list.AddRange(go.GetComponents<LiftableObject>());
        return list;
    }

    /// <summary>Index of this component among the components of the same type on its GameObject.</summary>
    static int TypeIndex(Component c)
    {
        Component[] same = c.gameObject.GetComponents(c.GetType());
        return Array.IndexOf(same, c);
    }

    static void Keep(GameObject go, bool applyToPrefab)
    {
        if (!startKeys.TryGetValue(go, out string key)) return;
        Store store = Load();
        foreach (Component c in KeptComponents(go))
        {
            string type = c.GetType().FullName;
            int index = TypeIndex(c);
            store.entries.RemoveAll(e => e.key == key && e.type == type && e.index == index);
            store.entries.Add(new Entry
            {
                key = key, type = type, index = index,
                json = EditorJsonUtility.ToJson(c),
                applyToPrefab = applyToPrefab,
                label = $"{go.name} ({c.GetType().Name})",
            });
        }
        Save(store);
        Debug.Log($"[Keep values] {go.name}: values will be kept when Play stops{(applyToPrefab ? " and applied to its prefab" : "")}.", go);
    }

    static int KeptCount(GameObject go)
    {
        if (!startKeys.TryGetValue(go, out string key)) return 0;
        Store store = Load();
        int n = 0;
        foreach (Entry e in store.entries) if (e.key == key) n++;
        return n;
    }

    // ---------------------------------------------------------------- play mode events

    static void OnPlayModeChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredPlayMode)
        {
            Save(new Store());
            RecordStartKeys();
            return;
        }
        if (state != PlayModeStateChange.EnteredEditMode) return;
        startKeys.Clear();

        Store store = Load();
        if (store.entries.Count == 0) return;
        int ok = 0;
        foreach (Entry e in store.entries)
        {
            GameObject go = FindByKey(e.key);
            Component target = null;
            if (go != null)
            {
                Type t = FindType(e.type);
                if (t != null)
                {
                    Component[] same = go.GetComponents(t);
                    if (e.index >= 0 && e.index < same.Length) target = same[e.index];
                }
            }
            if (target == null)
            {
                Debug.LogWarning($"[Keep values] Couldn't find {e.label} after Play.");
                continue;
            }

            Undo.RecordObject(target, "Keep Play Mode Values");
            EditorJsonUtility.FromJsonOverwrite(e.json, target);
            EditorUtility.SetDirty(target);
            bool applied = false;
            if (PrefabUtility.IsPartOfPrefabInstance(target))
            {
                PrefabUtility.RecordPrefabInstancePropertyModifications(target);
                if (e.applyToPrefab)
                {
                    string path = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(target);
                    PrefabUtility.ApplyObjectOverride(target, path, InteractionMode.UserAction);
                    applied = true;
                }
            }
            ok++;
            Debug.Log($"[Keep values] Kept {e.label}{(applied ? " (and applied to its prefab)" : "")}.", target);
        }
        if (ok > 0) EditorSceneManager.MarkAllScenesDirty();
        Save(new Store());
    }

    // ---------------------------------------------------------------- scene keys

    /// <summary>Remembers where every object with a WorldObject / LiftableObject is when Play starts.</summary>
    static void RecordStartKeys()
    {
        startKeys.Clear();
        for (int s = 0; s < SceneManager.sceneCount; s++)
        {
            Scene scene = SceneManager.GetSceneAt(s);
            if (!scene.isLoaded) continue;
            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++) Walk(roots[i].transform, scene.path + "|" + i + ":" + roots[i].name);
        }
    }

    static void Walk(Transform t, string key)
    {
        if (t.GetComponent<WorldObject>() != null || t.GetComponent<LiftableObject>() != null)
            startKeys[t.gameObject] = key;
        for (int i = 0; i < t.childCount; i++)
        {
            Transform c = t.GetChild(i);
            Walk(c, key + "/" + i + ":" + c.name);
        }
    }

    /// <summary>Finds the scene object for a key made by RecordStartKeys ("scenePath|0:Root/2:Child").</summary>
    static GameObject FindByKey(string key)
    {
        int bar = key.IndexOf('|');
        if (bar < 0) return null;
        Scene scene = SceneManager.GetSceneByPath(key.Substring(0, bar));
        if (!scene.IsValid() || !scene.isLoaded) return null;
        string[] parts = key.Substring(bar + 1).Split('/');

        Transform current = null;
        GameObject[] roots = scene.GetRootGameObjects();
        for (int p = 0; p < parts.Length; p++)
        {
            int colon = parts[p].IndexOf(':');
            if (colon < 0 || !int.TryParse(parts[p].Substring(0, colon), out int index)) return null;
            string name = parts[p].Substring(colon + 1);
            Transform next = null;
            if (p == 0) { if (index < roots.Length) next = roots[index].transform; }
            else if (current != null && index < current.childCount) next = current.GetChild(index);
            if (next == null || next.name != name) next = FindChildByName(p == 0 ? null : current, roots, name);
            if (next == null) return null;
            current = next;
        }
        return current != null ? current.gameObject : null;
    }

    static Transform FindChildByName(Transform parent, GameObject[] roots, string name)
    {
        if (parent == null)
        {
            foreach (GameObject r in roots) if (r.name == name) return r.transform;
            return null;
        }
        for (int i = 0; i < parent.childCount; i++) if (parent.GetChild(i).name == name) return parent.GetChild(i);
        return null;
    }

    static Type FindType(string fullName)
    {
        foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
        {
            Type t = asm.GetType(fullName);
            if (t != null) return t;
        }
        return null;
    }

    static Store Load()
    {
        string json = SessionState.GetString(StoreKey, "");
        if (string.IsNullOrEmpty(json)) return new Store();
        try { return JsonUtility.FromJson<Store>(json) ?? new Store(); } catch { return new Store(); }
    }

    static void Save(Store s) => SessionState.SetString(StoreKey, JsonUtility.ToJson(s));
}

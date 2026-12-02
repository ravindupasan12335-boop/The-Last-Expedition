using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// The "Object Name" + "Object Script" fields shown at the top of both the Liftable Object and the
/// Rock / Tree / Torch (any WorldObject) Inspectors.
///   Object Name   = one name, kept the same on Liftable Object (Object Name) and the object script (Display Name).
///   Object Script = which behaviour this object has. Lists every WorldObject branch in the project
///                   (Rock, Tree, Torch... and any new "class XObject : WorldObject" you write), so picking one
///                   swaps the script on the object. The name and description are kept.
/// </summary>
public static class ObjectScriptGUI
{
    static Type[] types;
    static string[] labels;

    static void Build()
    {
        if (types != null) return;
        types = TypeCache.GetTypesDerivedFrom<WorldObject>()
            .Where(t => !t.IsAbstract && !t.IsGenericType)
            .OrderBy(t => t.Name)
            .ToArray();
        labels = new[] { "None (just liftable)" }.Concat(types.Select(Label)).ToArray();
    }

    /// <summary>"RockObject" -> "Rock", "MyCrateObject" -> "My Crate".</summary>
    public static string Label(Type t)
    {
        string n = t.Name.EndsWith("Object") && t.Name.Length > 6 ? t.Name.Substring(0, t.Name.Length - 6) : t.Name;
        return ObjectNames.NicifyVariableName(n);
    }

    /// <summary>Draws the name + script picker for this GameObject. Returns true if the script was swapped (stop drawing).</summary>
    public static bool Draw(GameObject go)
    {
        Build();
        WorldObject current = go.GetComponent<WorldObject>();
        LiftableObject liftable = go.GetComponent<LiftableObject>();

        EditorGUILayout.LabelField("Object", EditorStyles.boldLabel);

        // Name
        string nameNow = current != null ? current.displayName : (liftable != null ? liftable.objectName : go.name);
        EditorGUI.BeginChangeCheck();
        string newName = EditorGUILayout.TextField(new GUIContent("Object Name", "One name for this object, used by Liftable Object and its object script."), nameNow);
        if (EditorGUI.EndChangeCheck()) SetName(go, newName);

        // Script
        int index = current == null ? 0 : Array.IndexOf(types, current.GetType()) + 1;
        bool isAsset = PrefabUtility.IsPartOfPrefabAsset(go);
        using (new EditorGUI.DisabledScope(isAsset))
        {
            int newIndex = EditorGUILayout.Popup(new GUIContent("Object Script",
                "What kind of object this is. Picking another swaps the script (Rock, Tree, Torch, or your own XObject : WorldObject)."),
                index, labels);
            if (newIndex != index)
            {
                Swap(go, current, newIndex == 0 ? null : types[newIndex - 1]);
                EditorGUILayout.Space();
                return true;
            }
        }
        if (isAsset) EditorGUILayout.HelpBox("To change the Object Script of a prefab, open the prefab (double-click it) or change it on a copy in the scene.", MessageType.None);

        EditorGUILayout.Space();
        return false;
    }

    static void SetName(GameObject go, string name)
    {
        foreach (var l in go.GetComponents<LiftableObject>())
        {
            Undo.RecordObject(l, "Rename Object");
            l.objectName = name;
            PrefabUtility.RecordPrefabInstancePropertyModifications(l);
        }
        foreach (var w in go.GetComponents<WorldObject>())
        {
            Undo.RecordObject(w, "Rename Object");
            w.displayName = name;
            PrefabUtility.RecordPrefabInstancePropertyModifications(w);
        }
    }

    static void Swap(GameObject go, WorldObject current, Type newType)
    {
        Undo.SetCurrentGroupName("Change Object Script");
        int group = Undo.GetCurrentGroup();

        string name = current != null ? current.displayName : null;
        string description = current != null ? current.description : null;
        bool keepName = current != null && name != Label(current.GetType()) && name != "Object";

        if (current != null) Undo.DestroyObjectImmediate(current);

        if (newType != null)
        {
            var added = (WorldObject)Undo.AddComponent(go, newType); // its Reset() fills in that type's defaults
            if (added != null)
            {
                if (keepName) added.displayName = name;
                if (!string.IsNullOrEmpty(description)) added.description = description;
                if (go.TryGetComponent(out LiftableObject l))
                {
                    Undo.RecordObject(l, "Change Object Script");
                    l.objectName = added.displayName;
                }
            }
        }
        else if (go.TryGetComponent(out LiftableObject l) && keepName)
        {
            Undo.RecordObject(l, "Change Object Script");
            l.objectName = name;
        }

        Undo.CollapseUndoOperations(group);
        GUIUtility.ExitGUI(); // the component list changed: stop this Inspector frame
    }
}

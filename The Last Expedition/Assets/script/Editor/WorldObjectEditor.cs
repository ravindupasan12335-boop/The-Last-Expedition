using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Inspector for every object script (Rock, Tree, Torch, Fire Axe... any WorldObject branch):
/// Object Name + Object Script picker at the top, then THIS type's own settings (e.g. Fire Axe: Pose, Swing),
/// then the settings every object shares (Info, Hits & Breaking, Effects, Painting, Events) in a foldout.
/// </summary>
[CustomEditor(typeof(WorldObject), true)]
[CanEditMultipleObjects]
public class WorldObjectEditor : Editor
{
    static HashSet<string> sharedFields;
    static bool showShared = false;

    /// <summary>Names of the fields declared on the base WorldObject class (shared by every object type).</summary>
    static HashSet<string> SharedFields
    {
        get
        {
            if (sharedFields != null) return sharedFields;
            sharedFields = new HashSet<string>();
            foreach (FieldInfo f in typeof(WorldObject).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                sharedFields.Add(f.Name);
            return sharedFields;
        }
    }

    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        if (targets.Length == 1) PlayModeValueKeeper.DrawButtons((WorldObject)target);
        if (targets.Length == 1 && ObjectScriptGUI.Draw(((WorldObject)target).gameObject)) return;

        // 1) This type's own settings first.
        DrawFields(own: true);

        // 2) Shared object settings, folded away.
        EditorGUILayout.Space();
        showShared = EditorGUILayout.Foldout(showShared, "Shared Object Settings (hits, breaking, effects, sounds, painting, events)", true);
        if (showShared)
        {
            EditorGUI.indentLevel++;
            DrawFields(own: false);
            EditorGUI.indentLevel--;
        }
        serializedObject.ApplyModifiedProperties();
    }

    void DrawFields(bool own)
    {
        SerializedProperty p = serializedObject.GetIterator();
        bool enter = true;
        while (p.NextVisible(enter))
        {
            enter = false;
            if (p.name == "m_Script") continue;
            if (p.name == "displayName" && targets.Length == 1) continue; // shown as Object Name above
            bool shared = SharedFields.Contains(p.name);
            if (shared == own) continue;
            EditorGUILayout.PropertyField(p, true);
        }
    }
}

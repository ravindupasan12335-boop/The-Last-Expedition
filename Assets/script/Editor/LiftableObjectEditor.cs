using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Liftable Object Inspector: when a Rock Object (or another WorldObject branch) on the same GameObject
/// drives some of these values, they are greyed out here with a note, because the Rock Object copies its own
/// values over them on every change. Edit them on the Rock Object instead.
/// </summary>
[CustomEditor(typeof(LiftableObject))]
[CanEditMultipleObjects]
public class LiftableObjectEditor : Editor
{
    // Fields RockObject.ApplySettings() writes.
    static readonly HashSet<string> DrivenByRock = new HashSet<string> { "weight", "baseFollowSpeed" };

    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        bool driven = ((LiftableObject)target).GetComponent<RockObject>() != null;
        if (driven)
        {
            EditorGUILayout.HelpBox("Weight and Base Follow Speed are set by the Rock Object script below (Rock: Grab & Throw).\n" +
                                    "Everything else here (Hold In Hand, hand position, grip, sway) is yours to change.",
                                    MessageType.Info);
        }

        SerializedProperty p = serializedObject.GetIterator();
        bool enter = true;
        while (p.NextVisible(enter))
        {
            enter = false;
            using (new EditorGUI.DisabledScope(p.name == "m_Script" || (driven && DrivenByRock.Contains(p.name))))
            {
                EditorGUILayout.PropertyField(p, true);
            }
        }
        serializedObject.ApplyModifiedProperties();
    }
}

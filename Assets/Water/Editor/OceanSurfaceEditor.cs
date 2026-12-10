using UnityEditor;
using UnityEngine;

/// <summary>Adds buttons to the Ocean's inspector.</summary>
[CustomEditor(typeof(OceanSurface))]
public class OceanSurfaceEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        var ocean = (OceanSurface)target;
        EditorGUILayout.Space();
        EditorGUILayout.HelpBox(
            "The shore map is made from the ground under the ocean. After you change the terrain " +
            "(e.g. sculpt the beach), press Rebake Shore. It is also rebaked every time you press Play.",
            MessageType.Info);

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Rebake Shore"))
            {
                ocean.BakeShore();
                SceneView.RepaintAll();
            }
            if (GUILayout.Button("New Random Sea"))
            {
                Undo.RecordObject(ocean, "New Random Sea");
                ocean.randomSeed = Random.Range(1, 100000);
                EditorUtility.SetDirty(ocean);
                SceneView.RepaintAll();
            }
        }
    }
}

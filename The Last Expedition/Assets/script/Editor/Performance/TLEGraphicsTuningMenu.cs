using UnityEditor;
using UnityEngine;

/// <summary>Tools > The Last Expedition > Settings > Graphics Tuning: selects Resources/GraphicsTuning.asset (the numbers
/// behind the View Distance and Depth of Field settings), creating it with the defaults if it is missing.</summary>
static class TLEGraphicsTuningMenu
{
    const string Path = "Assets/Resources/GraphicsTuning.asset";

    [MenuItem("Tools/The Last Expedition/Settings/Graphics Tuning")]
    static void Select()
    {
        var t = AssetDatabase.LoadAssetAtPath<GraphicsTuning>(Path);
        if (t == null)
        {
            t = ScriptableObject.CreateInstance<GraphicsTuning>();
            AssetDatabase.CreateAsset(t, Path);
            AssetDatabase.SaveAssets();
        }
        Selection.activeObject = t;
        EditorGUIUtility.PingObject(t);
        System.IO.Directory.CreateDirectory("Temp/Perf");
        System.IO.File.WriteAllText("Temp/Perf/tuning.txt", "ok " + Path);
    }
}

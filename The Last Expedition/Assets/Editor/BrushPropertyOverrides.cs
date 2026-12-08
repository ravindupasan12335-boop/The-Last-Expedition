using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// "Custom variables" for the placement brushes: set any number / tick-box field of any script on the painted
/// prefab (e.g. TreeObject > Hits To Break, PreyAI > Max Health) to a fixed value or a random value in a range,
/// on every copy the brush places. Used by the Placement Brush and the Animal Brush.
/// </summary>
[System.Serializable]
public class BrushPropertyOverride
{
    public bool enabled = true;
    public string component = "";   // script / component type name
    public string property = "";    // serialized property path
    public bool random = false;
    public float min = 1f, max = 1f;   // number (fixed = min)
    public bool toggle = true;          // tick-box value

    /// <summary>Applies this override to every matching component on the object. Returns how many were changed.</summary>
    public int Apply(GameObject go)
    {
        if (!enabled || go == null || string.IsNullOrEmpty(component) || string.IsNullOrEmpty(property)) return 0;
        int n = 0;
        foreach (Component c in go.GetComponentsInChildren<Component>(true))
        {
            if (c == null || c.GetType().Name != component) continue;
            var so = new SerializedObject(c);
            SerializedProperty p = so.FindProperty(property);
            if (p == null) continue;
            float v = random ? Random.Range(Mathf.Min(min, max), Mathf.Max(min, max)) : min;
            switch (p.propertyType)
            {
                case SerializedPropertyType.Float: p.floatValue = v; break;
                case SerializedPropertyType.Integer: p.intValue = Mathf.RoundToInt(v); break;
                case SerializedPropertyType.Boolean: p.boolValue = random ? Random.value < 0.5f : toggle; break;
                default: continue;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            n++;
        }
        return n;
    }
}

public static class BrushPropertyOverrideGUI
{
    /// <summary>Every number / tick-box field of every script on the prefabs: "Component/propertyPath" -> display name.</summary>
    public static List<(string component, string path, string label, SerializedPropertyType type)> Fields(IEnumerable<GameObject> prefabs)
    {
        var list = new List<(string, string, string, SerializedPropertyType)>();
        var seen = new HashSet<string>();
        foreach (GameObject prefab in prefabs)
        {
            if (prefab == null) continue;
            foreach (Component c in prefab.GetComponentsInChildren<Component>(true))
            {
                if (c == null || c is Transform || c is MeshFilter || c is Renderer) continue;
                var so = new SerializedObject(c);
                SerializedProperty it = so.GetIterator();
                bool enter = true;
                while (it.NextVisible(enter))
                {
                    enter = false;
                    if (it.name == "m_Script") continue;
                    if (it.propertyType != SerializedPropertyType.Float && it.propertyType != SerializedPropertyType.Integer &&
                        it.propertyType != SerializedPropertyType.Boolean) continue;
                    string key = c.GetType().Name + "/" + it.propertyPath;
                    if (!seen.Add(key)) continue;
                    list.Add((c.GetType().Name, it.propertyPath, $"{ObjectNames.NicifyVariableName(c.GetType().Name)}/{it.displayName}", it.propertyType));
                }
            }
        }
        list.Sort((a, b) => string.Compare(a.Item3, b.Item3, System.StringComparison.Ordinal));
        return list;
    }

    /// <summary>Draws the list with Add / remove, the field picker, fixed or random values.</summary>
    public static void Draw(List<BrushPropertyOverride> overrides, IEnumerable<GameObject> prefabs, ref List<(string component, string path, string label, SerializedPropertyType type)> cache)
    {
        if (cache == null) cache = Fields(prefabs);
        var fields = cache;
        string[] labels = new string[fields.Count + 1];
        labels[0] = "(pick a field)";
        for (int i = 0; i < fields.Count; i++) labels[i + 1] = fields[i].label;

        for (int i = 0; i < overrides.Count; i++)
        {
            BrushPropertyOverride o = overrides[i];
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.BeginHorizontal();
            o.enabled = EditorGUILayout.Toggle(o.enabled, GUILayout.Width(18));
            int cur = fields.FindIndex(f => f.component == o.component && f.path == o.property) + 1;
            int pick = EditorGUILayout.Popup(cur, labels);
            if (pick != cur && pick > 0) { o.component = fields[pick - 1].component; o.property = fields[pick - 1].path; }
            if (GUILayout.Button("X", GUILayout.Width(24))) { overrides.RemoveAt(i); EditorGUILayout.EndHorizontal(); EditorGUILayout.EndVertical(); break; }
            EditorGUILayout.EndHorizontal();

            SerializedPropertyType type = cur > 0 ? fields[cur - 1].type : SerializedPropertyType.Float;
            if (cur == 0 && !string.IsNullOrEmpty(o.property))
                EditorGUILayout.LabelField($"{o.component}/{o.property} (not on these prefabs)", EditorStyles.miniLabel);
            if (type == SerializedPropertyType.Boolean)
            {
                o.random = EditorGUILayout.Toggle("Random On/Off", o.random);
                if (!o.random) o.toggle = EditorGUILayout.Toggle("Value", o.toggle);
            }
            else
            {
                o.random = EditorGUILayout.Toggle("Random In Range", o.random);
                if (o.random)
                {
                    EditorGUILayout.BeginHorizontal();
                    EditorGUILayout.PrefixLabel("Min / Max");
                    o.min = EditorGUILayout.FloatField(o.min);
                    o.max = EditorGUILayout.FloatField(o.max);
                    EditorGUILayout.EndHorizontal();
                }
                else o.min = EditorGUILayout.FloatField("Value", o.min);
            }
            EditorGUILayout.EndVertical();
        }
        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("+ Add Custom Variable")) overrides.Add(new BrushPropertyOverride());
        if (GUILayout.Button("Refresh Field List", GUILayout.Width(130))) cache = Fields(prefabs);
        EditorGUILayout.EndHorizontal();
    }
}

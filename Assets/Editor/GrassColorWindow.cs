using UnityEditor;
using UnityEngine;

/// <summary>
/// One place to change the colours and shading of the 4 low-poly grass types.
/// Changes show live in the Scene / Game view (they edit the grass materials directly).
/// </summary>
public class GrassColorWindow : EditorWindow
{
    int tab;
    Vector2 scroll;
    MaterialEditor matEditor;
    Material shown;

    static readonly string[] ShadingProps =
    {
        "_TipBrightness", "_RootDarkness", "_LightWrap", "_AmbientStrength", "_ShadowColor", "_ShadowStrength",
        "_Translucency", "_TranslucencyColor", "_UpNormal", "_Specular", "_Brightness", "_Saturation", "_Tint",
    };

    struct Look { public string name, root, tip, patch; public float sat; }
    static readonly Look[] Looks =
    {
        new Look { name = "Fresh Green", root = "#2E5A1E", tip = "#93BC42", patch = "#B8AD52", sat = 1f },
        new Look { name = "Lush Jungle", root = "#123D16", tip = "#4F9A2E", patch = "#2F6B2A", sat = 1.1f },
        new Look { name = "Dry Summer",  root = "#59572A", tip = "#CDBB6A", patch = "#9C8E45", sat = 0.85f },
        new Look { name = "Autumn",      root = "#4A3A1C", tip = "#C98C3A", patch = "#9E5A2A", sat = 1f },
        new Look { name = "Cold / Dusk", root = "#24402E", tip = "#7FA27A", patch = "#6F7F6A", sat = 0.7f },
    };

    [MenuItem("Tools/The Last Expedition/Grass/Grass Colors and Shading", priority = 10)]
    static void Open()
    {
        var w = GetWindow<GrassColorWindow>("Grass Colors");
        w.minSize = new Vector2(460f, 560f);
    }

    void OnDisable() { if (matEditor != null) DestroyImmediate(matEditor); }

    Material Mat(int i) => AssetDatabase.LoadAssetAtPath<Material>(LowPolyGrassBuilder.MaterialPath(i));

    void OnGUI()
    {
        if (Mat(0) == null)
        {
            EditorGUILayout.HelpBox("The grass materials don't exist yet. Build them first.", MessageType.Info);
            if (GUILayout.Button("Rebuild Grass Meshes & Materials")) LowPolyGrassBuilder.RebuildMenu();
            return;
        }

        EditorGUILayout.Space(4);
        EditorGUILayout.LabelField("Quick looks (all 4 types)", EditorStyles.boldLabel);
        EditorGUILayout.BeginHorizontal();
        foreach (var l in Looks)
            if (GUILayout.Button(l.name)) ApplyLook(l);
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.Space(6);
        var names = new string[LowPolyGrassBuilder.VariantCount];
        for (int i = 0; i < names.Length; i++) names[i] = LowPolyGrassBuilder.VariantName(i).Replace("Grass ", "");
        tab = GUILayout.Toolbar(tab, names, GUILayout.Height(24));

        var mat = Mat(tab);
        if (mat == null) return;
        if (shown != mat || matEditor == null)
        {
            if (matEditor != null) DestroyImmediate(matEditor);
            matEditor = (MaterialEditor)Editor.CreateEditor(mat);
            shown = mat;
        }

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("Copy Shading To All Types")) CopyShading(mat);
        if (GUILayout.Button("Copy Everything To All Types")) CopyAll(mat);
        if (GUILayout.Button("Select Material", GUILayout.Width(110))) { Selection.activeObject = mat; EditorGUIUtility.PingObject(mat); }
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.HelpBox("Root/Tip Color = the blade gradient. Patch Color = big soft patches over the ground. " +
                                "Shade Tint colours the grass that stands in shadow. Changes show live in the Scene view.",
                                MessageType.None);

        scroll = EditorGUILayout.BeginScrollView(scroll);
        EditorGUIUtility.labelWidth = Mathf.Max(170f, position.width * 0.42f);
        EditorGUI.BeginChangeCheck();
        foreach (var prop in MaterialEditor.GetMaterialProperties(new Object[] { mat }))
        {
            if ((prop.propertyFlags & UnityEngine.Rendering.ShaderPropertyFlags.HideInInspector) != 0) continue;
            matEditor.ShaderProperty(prop, prop.displayName);
        }
        if (EditorGUI.EndChangeCheck()) EditorUtility.SetDirty(mat);
        EditorGUIUtility.labelWidth = 0f;
        EditorGUILayout.EndScrollView();

        SceneView.RepaintAll();
    }

    void ApplyLook(Look l)
    {
        for (int i = 0; i < LowPolyGrassBuilder.VariantCount; i++)
        {
            var m = Mat(i);
            if (m == null) continue;
            Undo.RecordObject(m, "Grass Look");
            ColorUtility.TryParseHtmlString(l.root, out var r);
            ColorUtility.TryParseHtmlString(l.tip, out var t);
            ColorUtility.TryParseHtmlString(l.patch, out var p);
            // Dry grass stays a bit more yellow / straw than the others.
            if (i == 2) { r = Color.Lerp(r, new Color(0.35f, 0.34f, 0.16f), 0.5f); t = Color.Lerp(t, new Color(0.79f, 0.71f, 0.40f), 0.5f); }
            m.SetColor("_BaseColor", r);
            m.SetColor("_TipColor", t);
            m.SetColor("_PatchColor", p);
            m.SetFloat("_Saturation", l.sat);
            m.SetFloat("_UseColors", 1f);
            EditorUtility.SetDirty(m);
        }
        AssetDatabase.SaveAssets();
    }

    void CopyShading(Material from)
    {
        for (int i = 0; i < LowPolyGrassBuilder.VariantCount; i++)
        {
            var m = Mat(i);
            if (m == null || m == from) continue;
            Undo.RecordObject(m, "Copy Grass Shading");
            foreach (var prop in ShadingProps)
            {
                if (!from.HasProperty(prop)) continue;
                if (prop.Contains("Color") || prop == "_Tint") m.SetColor(prop, from.GetColor(prop));
                else m.SetFloat(prop, from.GetFloat(prop));
            }
            EditorUtility.SetDirty(m);
        }
        AssetDatabase.SaveAssets();
    }

    void CopyAll(Material from)
    {
        for (int i = 0; i < LowPolyGrassBuilder.VariantCount; i++)
        {
            var m = Mat(i);
            if (m == null || m == from) continue;
            Undo.RecordObject(m, "Copy Grass Material");
            m.CopyPropertiesFromMaterial(from);
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
        }
        AssetDatabase.SaveAssets();
    }
}

using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Arrow trap: a wall with small holes that shoots arrows when its pressure plate is stepped on.
///   Tools > Temple > Traps > Create Arrow Trap
///       An arrow wall at the Scene view's centre and a pressure plate 4 m in front of it, already linked.
///   Tools > Temple > Traps > Add Pressure Plate For Selected Arrow Walls
///       A new plate (at the Scene view's centre) that fires all the selected arrow walls.
///   Tools > Temple > Traps > Link Selected Plates And Arrow Walls
///       Every selected plate fires every selected wall.
/// </summary>
public static class TempleArrowTrapSetup
{
    const string MatDir = "Assets/Temple_Assets/Materials";
    const string WallGuid = "5125f07b37c4b6847beef4c265302373";    // Block_01
    const string PlateGuid = "9f2db255070d4c02960a2d476249d500";   // floor tile
    const string IronPath = MatDir + "/Temple_Lever_Iron.mat";

    [MenuItem("Tools/Temple/Traps/Create Arrow Trap")]
    public static void CreateArrowTrap()
    {
        Vector3 at = Pivot();
        var group = new GameObject("Arrow Trap");
        Undo.RegisterCreatedObjectUndo(group, "Create Arrow Trap");
        group.transform.position = at;

        var wall = NewWall(group.transform);
        var plate = NewPlate(group.transform);
        plate.transform.localPosition = new Vector3(0f, 0f, 4f);
        plate.arrowWalls.Add(wall);
        Selection.activeGameObject = wall.gameObject;
        Debug.Log("TempleArrowTrapSetup: arrow wall + pressure plate created. Step on the plate in Play mode to fire it.");
    }

    [MenuItem("Tools/Temple/Traps/Add Pressure Plate For Selected Arrow Walls")]
    public static void AddPlate()
    {
        var walls = Selection.gameObjects.Select(g => g.GetComponentInParent<TempleArrowWall>()).Where(w => w != null).Distinct().ToList();
        if (walls.Count == 0) { EditorUtility.DisplayDialog("Pressure plate", "Select one or more arrow walls first.", "OK"); return; }
        var plate = NewPlate(null);
        plate.transform.position = Pivot();
        plate.arrowWalls.AddRange(walls);
        Selection.activeGameObject = plate.gameObject;
    }

    [MenuItem("Tools/Temple/Traps/Link Selected Plates And Arrow Walls")]
    public static void Link()
    {
        var walls = Selection.gameObjects.Select(g => g.GetComponentInParent<TempleArrowWall>()).Where(w => w != null).Distinct().ToList();
        var plates = Selection.gameObjects.Select(g => g.GetComponentInParent<TemplePressurePlate>()).Where(p => p != null).Distinct().ToList();
        if (walls.Count == 0 || plates.Count == 0)
        {
            EditorUtility.DisplayDialog("Link", "Select at least one pressure plate and one arrow wall (Ctrl+click both).", "OK");
            return;
        }
        foreach (var p in plates)
        {
            Undo.RecordObject(p, "Link Plates And Walls");
            foreach (var w in walls) if (!p.arrowWalls.Contains(w)) p.arrowWalls.Add(w);
            EditorUtility.SetDirty(p);
        }
        Debug.Log($"TempleArrowTrapSetup: {plates.Count} plate(s) now fire {walls.Count} wall(s).");
    }

    static TempleArrowWall NewWall(Transform parent)
    {
        var go = new GameObject("Arrow Wall");
        Undo.RegisterCreatedObjectUndo(go, "Create Arrow Wall");
        if (parent != null) go.transform.SetParent(parent, false);
        var w = go.AddComponent<TempleArrowWall>();
        w.wallMaterial = Load(WallGuid);
        w.holeMaterial = Lit("Temple_Hole_Dark", new Color(0.03f, 0.025f, 0.02f), 0f, 0.05f);
        w.arrowShaftMaterial = Lit("Temple_Arrow_Wood", new Color(0.36f, 0.22f, 0.11f), 0f, 0.25f);
        w.arrowHeadMaterial = AssetDatabase.LoadAssetAtPath<Material>(IronPath) ?? Lit("Temple_Arrow_Iron", new Color(0.3f, 0.3f, 0.32f), 0.9f, 0.45f);
        w.arrowFeatherMaterial = Lit("Temple_Arrow_Feather", new Color(0.55f, 0.1f, 0.07f), 0f, 0.15f);
        w.Rebuild();
        return w;
    }

    public static TemplePressurePlate NewPlate(Transform parent)
    {
        var go = new GameObject("Pressure Plate");
        Undo.RegisterCreatedObjectUndo(go, "Create Pressure Plate");
        if (parent != null) go.transform.SetParent(parent, false);
        var p = go.AddComponent<TemplePressurePlate>();
        p.plateMaterial = Load(PlateGuid) ?? Load(WallGuid);
        p.rimMaterial = Load(WallGuid);
        p.Rebuild();
        return p;
    }

    static Vector3 Pivot() => SceneView.lastActiveSceneView != null ? SceneView.lastActiveSceneView.pivot : Vector3.zero;

    static Material Load(string guid)
    {
        string path = AssetDatabase.GUIDToAssetPath(guid);
        return string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<Material>(path);
    }

    static Material Lit(string name, Color color, float metallic, float smoothness)
    {
        string path = $"{MatDir}/{name}.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat != null) return mat;
        if (!AssetDatabase.IsValidFolder(MatDir)) AssetDatabase.CreateFolder("Assets/Temple_Assets", "Materials");
        Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        mat = new Material(sh) { name = name };
        mat.SetColor("_BaseColor", color);
        mat.SetColor("_Color", color);
        mat.SetFloat("_Metallic", metallic);
        mat.SetFloat("_Smoothness", smoothness);
        mat.SetFloat("_Glossiness", smoothness);
        AssetDatabase.CreateAsset(mat, path);
        return mat;
    }
}

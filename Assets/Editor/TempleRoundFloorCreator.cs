using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Temple round floor:
///  - Tools > Temple > Replace Selected Floor With Paved Floor : select the old (scaled-up) round floor first.
///    A new paved floor is made in its place (fitted to a circular wall around it, if there is one) and the old
///    floor is switched off (not deleted: tick it back on in the Inspector if you want it back).
///  - GameObject > 3D Object > Temple Round Floor : a new one at the Scene view's focus point.
/// Also makes the Temple_Floor_Paving material (Ceiling_Floor stone with its normal map) the first time.
/// </summary>
public static class TempleRoundFloorCreator
{
    const string BaseColorGuid = "9dcca425f565cf7498d1913fa9aa3239"; // Ceiling_Floor_BaseColor.png
    const string NormalGuid = "14e8d051ac3ae6a45b6c63a1193d7662";    // Ceiling_Floor_Normal.png

    [MenuItem("Tools/Temple/Replace Selected Floor With Paved Floor")]
    static void ReplaceSelected()
    {
        GameObject old = Selection.activeGameObject;
        Renderer[] rs = old != null ? old.GetComponentsInChildren<Renderer>() : new Renderer[0];
        if (rs.Length == 0)
        {
            EditorUtility.DisplayDialog("Temple floor", "Select the old round floor first.", "OK");
            return;
        }
        Bounds b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        Vector3 centre = new Vector3(b.center.x, b.max.y, b.center.z);
        float radius = Mathf.Min(b.extents.x, b.extents.z);

        // Fit to a circular wall standing on this floor, if there is one.
        TempleCircularWall wall = null;
        foreach (var w in Object.FindObjectsByType<TempleCircularWall>())
            if (Flat(w.transform.position - b.center).magnitude < radius * 0.3f) { wall = w; break; }
        if (wall != null)
        {
            centre = wall.transform.position;
            radius = Mathf.Min(radius, wall.radius + wall.thickness);
        }
        else
        {
            // stand on the old floor's surface near its edge
            Vector3 probe = new Vector3(b.center.x + radius * 0.85f, b.max.y + 5f, b.center.z);
            foreach (var hit in Physics.RaycastAll(probe, Vector3.down, b.size.y + 10f, ~0, QueryTriggerInteraction.Ignore))
                if (hit.collider.transform.IsChildOf(old.transform)) { centre.y = hit.point.y; break; }
        }

        GameObject go = Create(centre, Mathf.Max(2f, radius), old.transform.parent);
        go.name = "Temple_Round_Floor";
        go.transform.SetSiblingIndex(old.transform.GetSiblingIndex() + 1);

        Undo.RecordObject(old, "Replace Floor");
        old.SetActive(false);
        Undo.SetCurrentGroupName("Replace Floor With Paved Floor");
        Debug.Log($"[Temple] Made \"{go.name}\" (radius {radius:0.0} m) and switched off \"{old.name}\". Ctrl+Z undoes both.");
    }

    // ---------------------------------------------------------------- roof
    [MenuItem("Tools/Temple/Add Roof To Selected Round Floor")]
    static void AddRoof()
    {
        TempleRoundFloor floor = Selection.activeGameObject != null ? Selection.activeGameObject.GetComponentInParent<TempleRoundFloor>() : null;
        if (floor == null)
        {
            var all = Object.FindObjectsByType<TempleRoundFloor>();
            if (all.Length == 1) floor = all[0];
        }
        if (floor == null)
        {
            EditorUtility.DisplayDialog("Temple roof", "Select the round floor first.", "OK");
            return;
        }

        // On top of the circular wall around this floor, or 4.5 m above the floor.
        Vector3 pos = floor.transform.position + Vector3.up * 4.5f;
        foreach (var w in Object.FindObjectsByType<TempleCircularWall>())
            if (Flat(w.transform.position - floor.transform.position).magnitude < floor.radius * 0.3f)
            {
                pos = new Vector3(floor.transform.position.x, w.transform.position.y + w.height, floor.transform.position.z);
                break;
            }

        var go = new GameObject("Temple_Round_Roof");
        go.transform.SetParent(floor.transform.parent, true);
        go.transform.SetPositionAndRotation(pos, floor.transform.rotation);
        go.transform.SetSiblingIndex(floor.transform.GetSiblingIndex() + 1);
        var roof = go.AddComponent<TempleRoundRoof>();
        roof.radius = floor.radius;
        roof.Rebuild();
        GameObjectUtility.SetStaticEditorFlags(go, GameObjectUtility.GetStaticEditorFlags(floor.gameObject));
        Undo.RegisterCreatedObjectUndo(go, "Add Temple Round Roof");
        EditorSceneManager.MarkSceneDirty(go.scene);
        Selection.activeGameObject = go;
        if (SceneView.lastActiveSceneView != null) SceneView.lastActiveSceneView.FrameSelected();
    }

    [MenuItem("GameObject/3D Object/Temple Round Floor", false, 13)]
    static void CreateAtView(MenuCommand cmd)
    {
        Vector3 pos = SceneView.lastActiveSceneView != null ? SceneView.lastActiveSceneView.pivot : Vector3.zero;
        GameObject go = Create(pos, 12f, null);
        GameObjectUtility.SetParentAndAlign(go, cmd.context as GameObject);
    }

    static GameObject Create(Vector3 pos, float radius, Transform parent)
    {
        Material paving = EnsurePavingMaterial();
        var go = new GameObject("Temple_Round_Floor");
        if (parent != null) go.transform.SetParent(parent, true);
        go.transform.position = pos;
        var floor = go.AddComponent<TempleRoundFloor>();
        floor.radius = radius;
        if (paving != null) floor.stoneMaterial = paving;
        floor.Rebuild();
        GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.ReflectionProbeStatic);
        Undo.RegisterCreatedObjectUndo(go, "Create Temple Round Floor");
        EditorSceneManager.MarkSceneDirty(go.scene);
        Selection.activeGameObject = go;
        if (SceneView.lastActiveSceneView != null) SceneView.lastActiveSceneView.FrameSelected();
        return go;
    }

    // URP Lit material with the Ceiling_Floor stone and its normal map (the original material has no normal map).
    static Material EnsurePavingMaterial()
    {
        string path = TempleRoundFloor.PavingMaterialPath;
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat != null) return mat;

        var baseTex = AssetDatabase.LoadAssetAtPath<Texture2D>(AssetDatabase.GUIDToAssetPath(BaseColorGuid));
        string normalPath = AssetDatabase.GUIDToAssetPath(NormalGuid);
        if (AssetImporter.GetAtPath(normalPath) is TextureImporter ti && ti.textureType != TextureImporterType.NormalMap)
        {
            ti.textureType = TextureImporterType.NormalMap;
            ti.SaveAndReimport();
        }
        var normalTex = AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath);

        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null || baseTex == null) return null;
        mat = new Material(shader) { name = "Temple_Floor_Paving" };
        mat.SetTexture("_BaseMap", baseTex);
        mat.SetTexture("_MainTex", baseTex);
        if (normalTex != null)
        {
            mat.SetTexture("_BumpMap", normalTex);
            mat.SetFloat("_BumpScale", 1.3f);
            mat.EnableKeyword("_NORMALMAP");
        }
        mat.SetFloat("_Smoothness", 0.12f);
        mat.SetFloat("_Metallic", 0f);

        if (!AssetDatabase.IsValidFolder("Assets/Temple_Assets/Materials"))
            AssetDatabase.CreateFolder("Assets/Temple_Assets", "Materials");
        AssetDatabase.CreateAsset(mat, path);
        AssetDatabase.SaveAssets();
        return mat;
    }

    static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);
}

using UnityEditor;
using UnityEngine;

/// <summary>
/// Reskins the Cable pickup (Assets/PREFABS/Game Items/Cable.prefab) with the facility
/// SM_PowerCable model. The pickup itself is untouched: root keeps its Rigidbody and
/// InventoryItemObject (displayName / itemName "Cable"). Only the visual child is changed:
/// mesh, materials and the convex MeshCollider now use SM_PowerCable, sized to the old
/// cable's footprint and centred where the old one was.
/// Every scene copy linked to Cable.prefab (e.g. in "prototype player") updates with it.
/// </summary>
public static class CableReskinPowerCable
{
    const string CablePrefab = "Assets/PREFABS/Game Items/Cable.prefab";
    const string PowerCableFbx = "Assets/Building/FacilityProps/Models/SM_PowerCable.fbx";

    [MenuItem("Tools/Game Items/Reskin Cable With SM_PowerCable")]
    public static void Run()
    {
        if (EditorApplication.isPlaying)
        {
            EditorUtility.DisplayDialog("Cable", "Exit Play mode first.", "OK");
            return;
        }

        GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>(PowerCableFbx);
        if (fbx == null) { Fail("Can't find " + PowerCableFbx); return; }

        // Biggest mesh in the FBX (with the materials Unity remapped onto it).
        MeshFilter srcFilter = null;
        foreach (MeshFilter mf in fbx.GetComponentsInChildren<MeshFilter>(true))
            if (mf.sharedMesh != null &&
                (srcFilter == null || mf.sharedMesh.vertexCount > srcFilter.sharedMesh.vertexCount))
                srcFilter = mf;
        if (srcFilter == null) { Fail("SM_PowerCable.fbx has no mesh."); return; }
        Mesh newMesh = srcFilter.sharedMesh;
        Material[] newMats = srcFilter.GetComponent<MeshRenderer>().sharedMaterials;
        Quaternion fbxRot = Quaternion.Inverse(fbx.transform.rotation) * srcFilter.transform.rotation;

        GameObject root = PrefabUtility.LoadPrefabContents(CablePrefab);
        try
        {
            MeshFilter visual = root.GetComponentInChildren<MeshFilter>(true);
            if (visual == null) { Fail("Cable.prefab has no mesh child."); return; }
            Transform vt = visual.transform;

            // Old cable's size/centre in the root's space.
            Bounds oldB = BoundsInRoot(root.transform, vt, visual.sharedMesh);

            visual.sharedMesh = newMesh;
            visual.GetComponent<MeshRenderer>().sharedMaterials = newMats;
            vt.name = "SM_PowerCable";
            vt.localRotation = fbxRot;
            vt.localScale = Vector3.one;
            vt.localPosition = Vector3.zero;

            Bounds rawB = BoundsInRoot(root.transform, vt, newMesh);
            float oldMax = Mathf.Max(oldB.size.x, oldB.size.y, oldB.size.z);
            float newMax = Mathf.Max(rawB.size.x, rawB.size.y, rawB.size.z);
            float k = newMax > 1e-5f ? oldMax / newMax : 1f;
            vt.localScale = Vector3.one * k;

            Bounds scaledB = BoundsInRoot(root.transform, vt, newMesh);
            vt.localPosition += oldB.center - scaledB.center;

            MeshCollider col = vt.GetComponent<MeshCollider>();
            if (col != null) { col.sharedMesh = newMesh; col.convex = true; }

            PrefabUtility.SaveAsPrefabAsset(root, CablePrefab);
            Debug.Log($"[Cable] Reskinned {CablePrefab} with SM_PowerCable (scale {k:0.###}).");
            EditorUtility.DisplayDialog("Cable", "Cable.prefab now uses SM_PowerCable.", "OK");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    static Bounds BoundsInRoot(Transform root, Transform t, Mesh mesh)
    {
        Bounds mb = mesh.bounds;
        Matrix4x4 m = root.worldToLocalMatrix * t.localToWorldMatrix;
        Vector3 c = mb.center, e = mb.extents;
        Bounds b = new Bounds(m.MultiplyPoint3x4(c), Vector3.zero);
        for (int i = 0; i < 8; i++)
        {
            Vector3 corner = c + new Vector3((i & 1) == 0 ? -e.x : e.x,
                                             (i & 2) == 0 ? -e.y : e.y,
                                             (i & 4) == 0 ? -e.z : e.z);
            b.Encapsulate(m.MultiplyPoint3x4(corner));
        }
        return b;
    }

    static void Fail(string msg)
    {
        Debug.LogError("[Cable] " + msg);
        EditorUtility.DisplayDialog("Cable", msg, "OK");
    }
}

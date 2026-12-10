using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Builds the shipwreck debris props (Blender source: Blender/Shipwreck/shipwreck_props.blend, one FBX per prop in
/// Assets/Environment/Shipwreck/Models) into ready-to-place prefabs: one shared URP Lit material with the colour,
/// normal and metallic/smoothness maps, and a collider on every prop (convex mesh for solid props, a thin box for
/// flat ones such as tarps, rags and shards). Safe to re-run: it only rewrites the Shipwreck material and prefabs.
/// </summary>
public static class ShipwreckPropsSetup
{
    const string Root = "Assets/Environment/Shipwreck";
    const string Models = Root + "/Models", Textures = Root + "/Textures", Materials = Root + "/Materials", Prefabs = Root + "/Prefabs";
    const float FlatThickness = 0.08f;   // thinner than this (metres) gets a box collider instead of a convex mesh

    [MenuItem("Tools/The Last Expedition/Props/Set Up Shipwreck Props")]
    public static void Setup()
    {
        Directory.CreateDirectory(Materials); Directory.CreateDirectory(Prefabs);
        AssetDatabase.Refresh();

        // ---- textures
        SetTexture(Textures + "/Shipwreck_BaseColor.png", TextureImporterType.Default, true);
        SetTexture(Textures + "/Shipwreck_Normal.png", TextureImporterType.NormalMap, false);
        SetTexture(Textures + "/Shipwreck_MetallicSmoothness.png", TextureImporterType.Default, false);

        // ---- material
        string matPath = Materials + "/Shipwreck_Props.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        var lit = Shader.Find("Universal Render Pipeline/Lit");
        if (mat == null) { mat = new Material(lit); AssetDatabase.CreateAsset(mat, matPath); }
        mat.shader = lit;
        mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Textures + "/Shipwreck_BaseColor.png"));
        mat.SetColor("_BaseColor", Color.white);
        mat.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Textures + "/Shipwreck_Normal.png"));
        mat.SetFloat("_BumpScale", 1f);
        mat.EnableKeyword("_NORMALMAP");
        mat.SetTexture("_MetallicGlossMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Textures + "/Shipwreck_MetallicSmoothness.png"));
        mat.EnableKeyword("_METALLICSPECGLOSSMAP");
        mat.SetFloat("_Smoothness", 0.6f);      // scales the map's smoothness: weathered wood and canvas shouldn't shine
        mat.SetFloat("_Cull", 0f);              // tarps and shards are single-sided sheets: draw both sides
        mat.doubleSidedGI = true;
        EditorUtility.SetDirty(mat);

        // ---- models -> prefabs
        int made = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { Models }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var imp = (ModelImporter)AssetImporter.GetAtPath(path);
            bool changed = imp.materialImportMode != ModelImporterMaterialImportMode.None || imp.importAnimation || imp.importCameras || imp.importLights;
            imp.materialImportMode = ModelImporterMaterialImportMode.None;
            imp.importAnimation = false; imp.importCameras = false; imp.importLights = false;
            imp.animationType = ModelImporterAnimationType.None;
            if (changed) imp.SaveAndReimport();

            Mesh mesh = null;
            foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(path)) if (o is Mesh m) { mesh = m; break; }
            if (mesh == null) { Debug.LogWarning("Shipwreck: no mesh in " + path); continue; }

            string name = Path.GetFileNameWithoutExtension(path);
            var go = new GameObject(name);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat;

            Bounds b = mesh.bounds;
            float thinnest = Mathf.Min(b.size.x, Mathf.Min(b.size.y, b.size.z));
            if (thinnest < FlatThickness)
            {
                var box = go.AddComponent<BoxCollider>();
                Vector3 s = b.size;
                for (int i = 0; i < 3; i++) s[i] = Mathf.Max(s[i], 0.04f);   // give paper-thin sheets a little body
                box.center = b.center; box.size = s;
            }
            else
            {
                var mc = go.AddComponent<MeshCollider>();
                mc.sharedMesh = mesh; mc.convex = true;
            }
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.ContributeGI |
                                                     StaticEditorFlags.ReflectionProbeStatic | StaticEditorFlags.OccludeeStatic);
            PrefabUtility.SaveAsPrefabAsset(go, Prefabs + "/" + name + ".prefab");
            Object.DestroyImmediate(go);
            made++;
        }
        AssetDatabase.SaveAssets();
        Debug.Log($"Shipwreck props: {made} prefabs in {Prefabs}");
    }

    static void SetTexture(string path, TextureImporterType type, bool srgb)
    {
        var ti = AssetImporter.GetAtPath(path) as TextureImporter;
        if (ti == null) { Debug.LogWarning("Shipwreck: missing texture " + path); return; }
        if (ti.textureType == type && ti.sRGBTexture == srgb && ti.maxTextureSize == 2048) return;
        ti.textureType = type; ti.sRGBTexture = srgb; ti.maxTextureSize = 2048;
        ti.SaveAndReimport();
    }
}

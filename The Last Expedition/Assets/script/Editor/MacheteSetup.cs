using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > The Last Expedition > Setup Machete Material
/// Sets up the machete textured in Blender (Assets/3d-mesh/Weapons/machete):
///   - Machete_Normal.png            -> Normal Map
///   - Machete_MetallicSmoothness.png -> linear (not sRGB), alpha = smoothness
///   - M_Machete.mat (URP Lit)        -> Base Map, Metallic (smoothness from its alpha), Normal Map
///   - machete.fbx                    -> uses M_Machete instead of its own embedded material
/// Safe to run again after re-exporting from Blender.
/// </summary>
public static class MacheteSetup
{
    const string Dir = "Assets/3d-mesh/Weapons/machete";
    const string Tex = Dir + "/Textures";

    [MenuItem("Tools/The Last Expedition/Setup Machete Material")]
    public static void Setup()
    {
        string colorPath = Tex + "/Machete_BaseColor.png";
        string normalPath = Tex + "/Machete_Normal.png";
        string msPath = Tex + "/Machete_MetallicSmoothness.png";
        string fbxPath = Dir + "/machete.fbx";
        string matPath = Dir + "/M_Machete.mat";

        SetTexture(colorPath, TextureImporterType.Default, true);
        SetTexture(normalPath, TextureImporterType.NormalMap, false);
        SetTexture(msPath, TextureImporterType.Default, false);

        Shader lit = Shader.Find("Universal Render Pipeline/Lit");
        if (lit == null) { Debug.LogError("MacheteSetup: URP Lit shader not found."); return; }

        var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null)
        {
            mat = new Material(lit) { name = "M_Machete" };
            AssetDatabase.CreateAsset(mat, matPath);
        }
        mat.shader = lit;
        mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(colorPath));
        mat.SetColor("_BaseColor", Color.white);
        mat.SetTexture("_MetallicGlossMap", AssetDatabase.LoadAssetAtPath<Texture2D>(msPath));
        mat.SetFloat("_Metallic", 1f);
        mat.SetFloat("_Smoothness", 1f);            // scaled by the map's alpha
        mat.SetFloat("_SmoothnessTextureChannel", 0); // smoothness from the metallic map's alpha
        mat.EnableKeyword("_METALLICSPECGLOSSMAP");
        mat.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath));
        mat.SetFloat("_BumpScale", 0.35f); // subtle: brushed steel, not hammered
        mat.EnableKeyword("_NORMALMAP");
        EditorUtility.SetDirty(mat);

        // Use this material on the FBX instead of the one embedded in it.
        if (AssetImporter.GetAtPath(fbxPath) is ModelImporter mi)
        {
            mi.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            foreach (Object sub in AssetDatabase.LoadAllAssetRepresentationsAtPath(fbxPath))
            {
                if (sub is Material embedded)
                    mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), embedded.name), mat);
            }
            mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "M_Machete"), mat);
            mi.SaveAndReimport();
        }

        AssetDatabase.SaveAssets();
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
        Selection.activeObject = model;
        EditorGUIUtility.PingObject(model);
        Debug.Log("MacheteSetup: machete material ready (" + matPath + ").");
    }

    static void SetTexture(string path, TextureImporterType type, bool sRGB)
    {
        if (!(AssetImporter.GetAtPath(path) is TextureImporter ti)) { Debug.LogWarning("MacheteSetup: missing " + path); return; }
        ti.textureType = type;
        ti.sRGBTexture = sRGB;
        ti.alphaSource = TextureImporterAlphaSource.FromInput;
        ti.maxTextureSize = 2048;
        ti.SaveAndReimport();
    }
}

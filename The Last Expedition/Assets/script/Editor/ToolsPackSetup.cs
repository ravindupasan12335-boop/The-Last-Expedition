using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > The Last Expedition > Setup Tools Pack
/// One click for the tools exported from Blender into Assets/3d-mesh/Tools:
///   1. Texture import settings (normal maps, linear metallic / occlusion maps).
///   2. URP Lit materials M_Tools / M_Tape / M_Screws (base color, metallic+smoothness, normal, occlusion).
///   3. Each FBX uses those materials.
///   4. Prefabs in Assets/Prefabs/WorldObjects:
///        Hammer, Screwdriver, Spanner, Wrench  -> ToolObject      (go into your hand, swing on left click)
///        Nut, Bolt, DuctTape                   -> InventoryItemObject (F adds them to the inventory count)
/// Safe to run again (materials are updated; new prefab copies are numbered).
/// </summary>
public static class ToolsPackSetup
{
    const string Dir = "Assets/3d-mesh/Tools";
    const string Tex = Dir + "/Textures";

    static readonly (string fbx, string set, bool handTool, string itemName)[] Tools =
    {
        ("Hammer", "Tools", true, "Hammer"),
        ("Screwdriver", "Tools", true, "Screwdriver"),
        ("Spanner", "Tools", true, "Spanner"),
        ("Wrench", "Tools", true, "Wrench"),
        ("Nut", "Screws", false, "Nut"),
        ("Bolt", "Screws", false, "Bolt"),
        ("DuctTape", "Tape", false, "Duct Tape"),
    };

    [MenuItem("Tools/The Last Expedition/Setup Tools Pack")]
    public static void Setup()
    {
        // 1 + 2: textures and materials
        foreach (string set in new[] { "Tools", "Tape", "Screws" })
        {
            SetTexture($"{Tex}/T_{set}_BaseColor.png", TextureImporterType.Default, true);
            SetTexture($"{Tex}/T_{set}_Normal.png", TextureImporterType.NormalMap, false);
            SetTexture($"{Tex}/T_{set}_MetallicSmoothness.png", TextureImporterType.Default, false);
            SetTexture($"{Tex}/T_{set}_Occlusion.png", TextureImporterType.Default, false);
            MakeMaterial(set);
        }

        // 3 + 4: FBX materials and prefabs
        int made = 0;
        foreach (var t in Tools)
        {
            string fbxPath = $"{Dir}/{t.fbx}.fbx";
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            if (model == null) { Debug.LogWarning("ToolsPackSetup: missing " + fbxPath); continue; }

            Material mat = AssetDatabase.LoadAssetAtPath<Material>($"{Dir}/M_{t.set}.mat");
            if (AssetImporter.GetAtPath(fbxPath) is ModelImporter mi)
            {
                mi.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
                foreach (Object sub in AssetDatabase.LoadAllAssetRepresentationsAtPath(fbxPath))
                    if (sub is Material embedded) mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), embedded.name), mat);
                mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "M_" + t.set), mat);
                mi.SaveAndReimport();
            }

            Selection.activeObject = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            GameObject prefab = t.handTool
                ? WorldObjectPrefabMaker.Make<ToolObject>("Tool")
                : WorldObjectPrefabMaker.Make<InventoryItemObject>("Item");
            if (prefab == null) continue;

            // Nice names ("Duct Tape", not "DuctTape").
            if (prefab.TryGetComponent(out WorldObject wo)) wo.displayName = t.itemName;
            if (prefab.TryGetComponent(out LiftableObject lo)) lo.objectName = t.itemName;
            if (prefab.TryGetComponent(out InventoryItemObject item)) item.itemName = t.itemName;
            EditorUtility.SetDirty(prefab);
            made++;
        }
        AssetDatabase.SaveAssets();
        Debug.Log($"ToolsPackSetup: materials ready, {made} prefabs made in Assets/Prefabs/WorldObjects.");
    }

    static void MakeMaterial(string set)
    {
        string path = $"{Dir}/M_{set}.mat";
        Shader lit = Shader.Find("Universal Render Pipeline/Lit");
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null) { mat = new Material(lit) { name = "M_" + set }; AssetDatabase.CreateAsset(mat, path); }
        mat.shader = lit;
        mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{Tex}/T_{set}_BaseColor.png"));
        mat.SetColor("_BaseColor", Color.white);
        mat.SetTexture("_MetallicGlossMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{Tex}/T_{set}_MetallicSmoothness.png"));
        mat.SetFloat("_Metallic", 1f);
        mat.SetFloat("_Smoothness", 1f);
        mat.SetFloat("_SmoothnessTextureChannel", 0);
        mat.EnableKeyword("_METALLICSPECGLOSSMAP");
        mat.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{Tex}/T_{set}_Normal.png"));
        mat.SetFloat("_BumpScale", 1f);
        mat.EnableKeyword("_NORMALMAP");
        mat.SetTexture("_OcclusionMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{Tex}/T_{set}_Occlusion.png"));
        mat.SetFloat("_OcclusionStrength", 1f);
        mat.EnableKeyword("_OCCLUSIONMAP");
        EditorUtility.SetDirty(mat);
    }

    static void SetTexture(string path, TextureImporterType type, bool sRGB)
    {
        if (!(AssetImporter.GetAtPath(path) is TextureImporter ti)) { Debug.LogWarning("ToolsPackSetup: missing " + path); return; }
        ti.textureType = type;
        ti.sRGBTexture = sRGB;
        ti.alphaSource = TextureImporterAlphaSource.FromInput;
        ti.SaveAndReimport();
    }
}

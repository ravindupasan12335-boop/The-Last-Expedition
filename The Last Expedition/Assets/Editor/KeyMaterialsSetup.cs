using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > Keys > Build Key Materials
/// Makes "Key 1" ... "Key 6" (URP Lit) in Assets/Models/Keys/Materials from the textures in Models/Keys/textures:
///   - BaseColor  -> Base Map
///   - Metalness + Roughness -> one "MetallicSmoothness" texture (URP wants metal in red and smoothness = 1 - roughness
///     in alpha, in a single texture), made next to the others
/// and sets keys.fbx to use them (keys_1 gets Key 1, and so on). Run it again any time; it updates the same files.
/// </summary>
public static class KeyMaterialsSetup
{
    const string Dir = "Assets/Models/Keys";
    const string TexDir = Dir + "/textures";
    const string MatDir = Dir + "/Materials";
    const string Fbx = Dir + "/keys.fbx";

    [MenuItem("Tools/Keys/Build Key Materials")]
    public static void Build()
    {
        Shader lit = Shader.Find("Universal Render Pipeline/Lit");
        if (lit == null) { EditorUtility.DisplayDialog("Key materials", "URP Lit shader not found.", "OK"); return; }
        if (!AssetDatabase.IsValidFolder(MatDir)) AssetDatabase.CreateFolder(Dir, "Materials");

        var made = new Material[7];
        try
        {
            for (int k = 1; k <= 6; k++)
            {
                EditorUtility.DisplayProgressBar("Key materials", $"Key {k}", k / 6f);
                string baseColor = Find(k, "BaseColor"), metal = Find(k, "Metalness"), rough = Find(k, "Roughness");
                if (baseColor == null) { Debug.LogWarning($"KeyMaterialsSetup: no BaseColor texture for key {k}, skipped."); continue; }

                string packedPath = metal != null || rough != null ? Pack(k, metal, rough) : null;

                string matPath = $"{MatDir}/Key {k}.mat";
                var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                if (mat == null) { mat = new Material(lit); AssetDatabase.CreateAsset(mat, matPath); }
                mat.shader = lit;

                var albedo = AssetDatabase.LoadAssetAtPath<Texture2D>(baseColor);
                mat.SetTexture("_BaseMap", albedo);
                mat.SetTexture("_MainTex", albedo);
                mat.SetColor("_BaseColor", Color.white);
                mat.SetColor("_Color", Color.white);
                mat.SetFloat("_WorkflowMode", 1f);            // metallic

                var packed = packedPath != null ? AssetDatabase.LoadAssetAtPath<Texture2D>(packedPath) : null;
                mat.SetTexture("_MetallicGlossMap", packed);
                if (packed != null)
                {
                    mat.EnableKeyword("_METALLICSPECGLOSSMAP");
                    mat.SetFloat("_Metallic", 1f);            // the texture decides; these only scale it
                    mat.SetFloat("_Smoothness", 1f);
                    mat.SetFloat("_GlossMapScale", 1f);
                }
                else
                {
                    mat.DisableKeyword("_METALLICSPECGLOSSMAP");
                    mat.SetFloat("_Metallic", 0.9f);
                    mat.SetFloat("_Smoothness", 0.5f);
                }
                mat.SetFloat("_SmoothnessTextureChannel", 0f); // smoothness from the metallic map's alpha
                mat.DisableKeyword("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A");
                EditorUtility.SetDirty(mat);
                made[k] = mat;
            }
        }
        finally
        {
            EditorUtility.ClearProgressBar();
        }
        AssetDatabase.SaveAssets();

        int remapped = RemapFbx(made);
        Selection.activeObject = made.FirstOrDefault(m => m != null);
        Debug.Log($"KeyMaterialsSetup: made {made.Count(m => m != null)} key materials in {MatDir}" +
                  (remapped > 0 ? $"; keys.fbx now uses them ({remapped} slots)." : "."));
    }

    // texture of key k, e.g. "keys_keys3_BaseColor.png" or "keys_keys 6_BaseColor.png"
    static string Find(int k, string kind)
    {
        var rx = new Regex($@"keys\s*{k}_{kind}\.(png|jpg|jpeg|tga)$", RegexOptions.IgnoreCase);
        return Directory.GetFiles(TexDir).Select(p => p.Replace('\\', '/')).FirstOrDefault(p => rx.IsMatch(Path.GetFileName(p)));
    }

    // Metal (red) + smoothness = 1 - roughness (alpha) in one linear texture.
    static string Pack(int k, string metalPath, string roughPath)
    {
        Texture2D metal = Load(metalPath), rough = Load(roughPath);
        int w = metal != null ? metal.width : rough.width, h = metal != null ? metal.height : rough.height;
        Color32[] mp = metal != null ? Pixels(metal, w, h) : null;
        Color32[] rp = rough != null ? Pixels(rough, w, h) : null;
        var outPx = new Color32[w * h];
        for (int i = 0; i < outPx.Length; i++)
        {
            byte m = mp != null ? mp[i].r : (byte)0;
            byte s = rp != null ? (byte)(255 - rp[i].r) : (byte)128;
            outPx[i] = new Color32(m, m, m, s);
        }
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false, true);
        tex.SetPixels32(outPx);
        tex.Apply();
        string path = $"{TexDir}/keys_keys{k}_MetallicSmoothness.png";
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        if (metal != null) Object.DestroyImmediate(metal);
        if (rough != null) Object.DestroyImmediate(rough);

        AssetDatabase.ImportAsset(path);
        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        imp.sRGBTexture = false;                 // data, not colour
        imp.alphaSource = TextureImporterAlphaSource.FromInput;
        imp.alphaIsTransparency = false;
        imp.mipmapEnabled = true;
        imp.SaveAndReimport();
        return path;
    }

    // straight from the file, so the values are exactly what's in the image
    static Texture2D Load(string path)
    {
        if (path == null) return null;
        var t = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
        return t.LoadImage(File.ReadAllBytes(path)) ? t : null;
    }

    static Color32[] Pixels(Texture2D t, int w, int h)
    {
        if (t.width == w && t.height == h) return t.GetPixels32();
        var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
        Graphics.Blit(t, rt);
        var prev = RenderTexture.active;
        RenderTexture.active = rt;
        var r = new Texture2D(w, h, TextureFormat.RGBA32, false, true);
        r.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        RenderTexture.active = prev;
        RenderTexture.ReleaseTemporary(rt);
        var px = r.GetPixels32();
        Object.DestroyImmediate(r);
        return px;
    }

    // keys.fbx: the material on keys_N becomes Key N
    static int RemapFbx(Material[] made)
    {
        var importer = AssetImporter.GetAtPath(Fbx) as ModelImporter;
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(Fbx);
        if (importer == null || model == null) return 0;
        // which key each of the model's own materials belongs to (-1 = shared by several keys: leave it alone)
        var keyOf = new System.Collections.Generic.Dictionary<string, int>();
        foreach (var r in model.GetComponentsInChildren<Renderer>(true))
        {
            var m = Regex.Match(r.name, @"(\d+)\s*$");
            if (!m.Success || !int.TryParse(m.Groups[1].Value, out int k) || k < 1 || k > 6 || made[k] == null) continue;
            foreach (var src in r.sharedMaterials)
            {
                if (src == null || src == made[k]) continue;
                keyOf[src.name] = keyOf.TryGetValue(src.name, out int had) && had != k ? -1 : k;
            }
        }
        int n = 0;
        foreach (var kv in keyOf)
        {
            if (kv.Value < 0)
            {
                Debug.Log($"KeyMaterialsSetup: keys.fbx uses one material \"{kv.Key}\" for several keys, so it wasn't swapped. " +
                          "Drag the Key materials onto the key objects instead.");
                continue;
            }
            importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key), made[kv.Value]);
            n++;
        }
        if (n > 0) importer.SaveAndReimport();
        return n;
    }
}

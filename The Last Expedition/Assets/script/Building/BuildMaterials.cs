using UnityEngine;

/// <summary>
/// The see-through materials of the building system (preview green / red, ghost pieces).
/// Loaded from Resources/Building (made by Tools > The Last Expedition > Building > Setup Campfire Building);
/// if they are missing they are created on the fly so nothing ever shows pink.
/// </summary>
public static class BuildMaterials
{
    static Material valid, invalid, ghost, ghostHover;

    public static Material Valid => Get(ref valid, "Building/M_PreviewValid", new Color(0.2f, 1f, 0.3f, 0.35f));
    public static Material Invalid => Get(ref invalid, "Building/M_PreviewInvalid", new Color(1f, 0.15f, 0.1f, 0.35f));
    public static Material Ghost => Get(ref ghost, "Building/M_Ghost", new Color(0.75f, 0.9f, 1f, 0.28f));
    public static Material GhostHover => Get(ref ghostHover, "Building/M_GhostHover", new Color(1f, 0.95f, 0.5f, 0.5f));

    static Material Get(ref Material cache, string path, Color color)
    {
        if (cache != null) return cache;
        cache = Resources.Load<Material>(path);
        if (cache == null) cache = MakeTransparent(color);
        return cache;
    }

    /// <summary>A URP Unlit see-through material of this colour (falls back to the built-in shader outside URP).</summary>
    public static Material MakeTransparent(Color color)
    {
        Shader s = Shader.Find("Universal Render Pipeline/Unlit");
        var m = new Material(s != null ? s : Shader.Find("Sprites/Default"));
        SetTransparent(m, color);
        return m;
    }

    /// <summary>Makes a URP Lit / Unlit material alpha-blended (see-through), double sided, no shadows.</summary>
    public static void SetTransparent(Material m, Color color)
    {
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
        if (m.HasProperty("_Color")) m.SetColor("_Color", color);
        m.SetFloat("_Surface", 1f);
        m.SetFloat("_Blend", 0f);
        m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
        m.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_ZWrite", 0f);
        m.SetFloat("_Cull", 0f);
        m.SetOverrideTag("RenderType", "Transparent");
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.DisableKeyword("_ALPHATEST_ON");
        m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        m.SetShaderPassEnabled("ShadowCaster", false);
        m.SetShaderPassEnabled("DepthOnly", false);
    }

    /// <summary>Puts this material on every slot of every renderer under root.</summary>
    public static void Paint(GameObject root, Material mat)
    {
        foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
        {
            var mats = new Material[Mathf.Max(1, r.sharedMaterials.Length)];
            for (int i = 0; i < mats.Length; i++) mats[i] = mat;
            r.sharedMaterials = mats;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
    }
}

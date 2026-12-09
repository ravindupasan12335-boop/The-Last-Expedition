#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

/// <summary>
/// Builds a standalone bottom-left survival HUD prefab.
/// Menu: Tools > Survival HUD (Standalone) > Build Prefab
///
/// This lives entirely in Assets/SurvivalHUD_Fork so it never touches the
/// other HUD work in the project. Placeholder art is generated on first build;
/// replace the sprite on any Image component with your own PNG afterwards.
/// </summary>
public static class SurvivalHUDBuilder
{
    private const string HudFolder = "Assets/SurvivalHUD_Fork";
    private const string ArtFolder = HudFolder + "/Art/Placeholders";
    private const string PrefabFolder = HudFolder + "/Prefabs";
    private const string PrefabPath = PrefabFolder + "/SurvivalStatusHUD.prefab";

    private const float ReferenceWidth = 1920f;
    private const float ReferenceHeight = 1080f;

    // Reference layout at 1080p, measured from the target image.
    private static readonly Vector2 VitalsPosition = new Vector2(82f, 58f);
    private static readonly Vector2 VitalsSize = new Vector2(290f, 184f);
    private static readonly Vector2 BadgeSize = new Vector2(50f, 50f);
    private static readonly Vector2 HungerBadgePosition = new Vector2(0f, 134f);
    private static readonly Vector2 HydrationBadgePosition = new Vector2(0f, 74f);
    private static readonly Vector2 BarSize = new Vector2(254f, 20f);
    private static readonly Vector2 BarPosition = new Vector2(36f, 0f);
    private static readonly Vector2 LeadIconSize = new Vector2(20f, 20f);
    private static readonly Vector2 LeadIconPosition = new Vector2(15f, 0f);

    private const string TrackFile = "PLACEHOLDER_Bar_Track.png";
    private const string HealthFillFile = "PLACEHOLDER_Bar_Fill_Health.png";
    private const string StaminaFillFile = "PLACEHOLDER_Bar_Fill_Stamina.png";
    private const string HungerRingFile = "PLACEHOLDER_Ring_Hunger.png";
    private const string HydrationRingFile = "PLACEHOLDER_Ring_Hydration.png";
    private const string BadgeBackingFile = "PLACEHOLDER_Badge_Backing.png";
    private const string ForkFile = "PLACEHOLDER_Glyph_Fork.png";
    private const string DropFile = "PLACEHOLDER_Glyph_Drop.png";
    private const string PlusFile = "PLACEHOLDER_Glyph_Plus.png";
    private const string BoltFile = "PLACEHOLDER_Glyph_Bolt.png";

    private static readonly string[] GlyphSourcePaths =
    {
        "Assets/UI/Graphics/Asset 10.png", // fork + knife
        "Assets/UI/Graphics/Asset 8.png",  // water drop
        "Assets/UI/Graphics/Asset 4.png",  // plus
        "Assets/UI/Graphics/Asset 6.png"   // lightning bolt
    };

    [MenuItem("Tools/Survival HUD (Standalone)/Build Prefab", priority = 100)]
    public static void BuildPrefabOnly()
    {
        BuildInternal(placeInScene: false);
    }

    [MenuItem("Tools/Survival HUD (Standalone)/Build and Place in Open Scene", priority = 101)]
    public static void BuildAndPlace()
    {
        BuildInternal(placeInScene: true);
    }

    private static void BuildInternal(bool placeInScene)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            EditorUtility.DisplayDialog(
                "Survival HUD",
                "Exit Play Mode before building the HUD prefab.",
                "OK");
            return;
        }

        try
        {
            EnsureFolder(HudFolder);
            EnsureFolder(ArtFolder);
            EnsureFolder(PrefabFolder);

            GeneratePlaceholderArt();
            GameObject prefab = BuildPrefab();

            if (placeInScene)
            {
                PlacePrefabInScene(prefab);
            }

            Debug.Log(
                "<b>Survival HUD prefab created.</b>\n" +
                "Prefab: " + PrefabPath + "\n" +
                "Assign your PNGs on the Image components inside the prefab. " +
                "See " + HudFolder + "/README.md." +
                (placeInScene ? "\nThe prefab was also placed in the open scene." : ""));
        }
        catch (Exception exception)
        {
            Debug.LogError("Building the Survival HUD failed:");
            Debug.LogException(exception);
        }
    }

    // ---------------------------------------------------------------------
    // Placeholder art
    // ---------------------------------------------------------------------

    private static void GeneratePlaceholderArt()
    {
        SaveTexture(TrackFile, CreateBarTrackTexture());
        SaveTexture(HealthFillFile, CreateBarFillTexture(
            new Color32(0xE8, 0x4A, 0x42, 0xFF),
            new Color32(0xAE, 0x16, 0x16, 0xFF)));
        SaveTexture(StaminaFillFile, CreateBarFillTexture(
            new Color32(0xFF, 0xFF, 0xFF, 0xFF),
            new Color32(0xC4, 0xC4, 0xC4, 0xFF)));
        SaveTexture(HungerRingFile, CreateRingTexture(
            new Color32(0xFF, 0xBE, 0x5C, 0xFF),
            new Color32(0xE8, 0x8F, 0x24, 0xFF)));
        SaveTexture(HydrationRingFile, CreateRingTexture(
            new Color32(0x8C, 0xE7, 0xFF, 0xFF),
            new Color32(0x1F, 0xB4, 0xDF, 0xFF)));
        SaveTexture(BadgeBackingFile, CreateDiscTexture(new Color32(0x08, 0x08, 0x08, 0xD8)));

        CreateWhiteGlyph(GlyphSourcePaths[0], ForkFile);
        CreateWhiteGlyph(GlyphSourcePaths[1], DropFile);
        CreateWhiteGlyph(GlyphSourcePaths[2], PlusFile);
        CreateWhiteGlyph(GlyphSourcePaths[3], BoltFile);

        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

        ConfigureSprite(TrackFile);
        ConfigureSprite(HealthFillFile);
        ConfigureSprite(StaminaFillFile);
        ConfigureSprite(HungerRingFile);
        ConfigureSprite(HydrationRingFile);
        ConfigureSprite(BadgeBackingFile);
        ConfigureSprite(ForkFile);
        ConfigureSprite(DropFile);
        ConfigureSprite(PlusFile);
        ConfigureSprite(BoltFile);

        AssetDatabase.SaveAssets();
    }

    private static Texture2D CreateBarTrackTexture()
    {
        // 2x supersampled: displayed at 254 x 20.
        const int width = 512;
        const int height = 40;
        const float radius = 14f;

        Texture2D texture = NewTexture(width, height);
        Color[] pixels = new Color[width * height];
        Color borderColor = new Color32(0x05, 0x05, 0x05, 0xFF);
        Color bottomColor = new Color32(0x16, 0x16, 0x16, 0xFF);
        Color topColor = new Color32(0x33, 0x33, 0x33, 0xFF);

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                Vector2 point = new Vector2(
                    x + 0.5f - width * 0.5f,
                    y + 0.5f - height * 0.5f);

                float outer = Coverage(RoundedBoxSdf(
                    point,
                    new Vector2(width * 0.5f, height * 0.5f),
                    radius));

                float inner = Coverage(RoundedBoxSdf(
                    point,
                    new Vector2(width * 0.5f - 3f, height * 0.5f - 3f),
                    radius - 3f));

                float gradient = (point.y + height * 0.5f) / height;
                Color trackColor = Color.Lerp(bottomColor, topColor, gradient);
                Color color = Color.Lerp(borderColor, trackColor, inner);
                color.a = outer;
                pixels[y * width + x] = color;
            }
        }

        texture.SetPixels(pixels);
        texture.Apply();
        return texture;
    }

    private static Texture2D CreateBarFillTexture(Color topColor, Color bottomColor)
    {
        // 2x supersampled: displayed at 248 x 14 inside the track.
        const int width = 496;
        const int height = 28;
        const float radius = 13f;

        Texture2D texture = NewTexture(width, height);
        Color[] pixels = new Color[width * height];

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                Vector2 point = new Vector2(
                    x + 0.5f - width * 0.5f,
                    y + 0.5f - height * 0.5f);

                float coverage = Coverage(RoundedBoxSdf(
                    point,
                    new Vector2(width * 0.5f, height * 0.5f),
                    radius));

                float gradient = (point.y + height * 0.5f) / height;
                Color color = Color.Lerp(bottomColor, topColor, gradient);

                // A soft highlight across the upper third sells the rounded glass look.
                if (gradient > 0.55f)
                {
                    float highlight = Mathf.InverseLerp(0.55f, 1f, gradient);
                    color = Color.Lerp(color, new Color(1f, 1f, 1f, color.a), highlight * 0.12f);
                }

                color.a = coverage;
                pixels[y * width + x] = color;
            }
        }

        texture.SetPixels(pixels);
        texture.Apply();
        return texture;
    }

    private static Texture2D CreateRingTexture(Color topColor, Color bottomColor)
    {
        // 2x supersampled: displayed at 50 x 50.
        const int size = 256;
        const float outerRadius = 126f;
        const float innerRadius = 114f;
        const float midRadius = (outerRadius + innerRadius) * 0.5f;
        const float halfThickness = (outerRadius - innerRadius) * 0.5f;

        Texture2D texture = NewTexture(size, size);
        Color[] pixels = new Color[size * size];
        Vector2 center = new Vector2(size * 0.5f, size * 0.5f);

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                Vector2 point = new Vector2(x + 0.5f, y + 0.5f) - center;
                float distance = Mathf.Abs(point.magnitude - midRadius) - halfThickness;
                float coverage = Coverage(distance);

                float gradient = (point.y + size * 0.5f) / size;
                Color color = Color.Lerp(bottomColor, topColor, gradient);
                color.a = coverage;
                pixels[y * size + x] = color;
            }
        }

        texture.SetPixels(pixels);
        texture.Apply();
        return texture;
    }

    private static Texture2D CreateDiscTexture(Color color)
    {
        const int size = 256;
        const float radius = 124f;

        Texture2D texture = NewTexture(size, size);
        Color[] pixels = new Color[size * size];
        Vector2 center = new Vector2(size * 0.5f, size * 0.5f);

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                Vector2 point = new Vector2(x + 0.5f, y + 0.5f) - center;
                float coverage = Coverage(point.magnitude - radius);
                Color pixel = color;
                pixel.a *= coverage;
                pixels[y * size + x] = pixel;
            }
        }

        texture.SetPixels(pixels);
        texture.Apply();
        return texture;
    }

    private static void CreateWhiteGlyph(string sourcePath, string outputFileName)
    {
        if (!File.Exists(sourcePath))
        {
            throw new FileNotFoundException(
                "The placeholder icon source is missing. Expected it at: " + sourcePath,
                sourcePath);
        }

        byte[] data = File.ReadAllBytes(sourcePath);
        Texture2D source = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        if (!source.LoadImage(data))
        {
            Object.DestroyImmediate(source);
            throw new InvalidOperationException("Could not read icon: " + sourcePath);
        }

        int width = source.width;
        int height = source.height;
        Texture2D texture = NewTexture(width, height);
        Color[] pixels = new Color[width * height];

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                // The source icons are black silhouettes. Keep their alpha, make them white.
                float alpha = source.GetPixel(x, y).a;
                pixels[y * width + x] = new Color(1f, 1f, 1f, alpha);
            }
        }

        texture.SetPixels(pixels);
        texture.Apply();
        Object.DestroyImmediate(source);
        SaveTexture(outputFileName, texture);
    }

    private static Texture2D NewTexture(int width, int height)
    {
        Texture2D texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
        texture.filterMode = FilterMode.Bilinear;
        texture.wrapMode = TextureWrapMode.Clamp;
        return texture;
    }

    private static void SaveTexture(string fileName, Texture2D texture)
    {
        string path = ArtFolder + "/" + fileName;
        File.WriteAllBytes(path, texture.EncodeToPNG());
        Object.DestroyImmediate(texture);
    }

    private static void ConfigureSprite(string fileName)
    {
        string path = ArtFolder + "/" + fileName;
        TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer == null)
        {
            throw new InvalidOperationException("Unity did not import placeholder sprite: " + path);
        }

        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = false;
        importer.filterMode = FilterMode.Bilinear;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.maxTextureSize = 512;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.spritePixelsPerUnit = 100f;

        // Filled UI images need a Full Rect mesh. Without this Unity warns and
        // the fill can render incorrectly.
        TextureImporterSettings settings = new TextureImporterSettings();
        importer.ReadTextureSettings(settings);
        settings.spriteMeshType = SpriteMeshType.FullRect;
        importer.SetTextureSettings(settings);

        importer.SaveAndReimport();
    }

    private static Sprite LoadSprite(string fileName)
    {
        string path = ArtFolder + "/" + fileName;
        Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
        if (sprite == null)
        {
            throw new InvalidOperationException("Could not load sprite: " + path);
        }

        return sprite;
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path))
        {
            return;
        }

        string parent = Path.GetDirectoryName(path);
        if (string.IsNullOrEmpty(parent))
        {
            return;
        }

        parent = parent.Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }

    // ---------------------------------------------------------------------
    // Prefab construction
    // ---------------------------------------------------------------------

    private static GameObject BuildPrefab()
    {
        Sprite trackSprite = LoadSprite(TrackFile);
        Sprite healthFillSprite = LoadSprite(HealthFillFile);
        Sprite staminaFillSprite = LoadSprite(StaminaFillFile);
        Sprite hungerRingSprite = LoadSprite(HungerRingFile);
        Sprite hydrationRingSprite = LoadSprite(HydrationRingFile);
        Sprite backingSprite = LoadSprite(BadgeBackingFile);
        Sprite forkSprite = LoadSprite(ForkFile);
        Sprite dropSprite = LoadSprite(DropFile);
        Sprite plusSprite = LoadSprite(PlusFile);
        Sprite boltSprite = LoadSprite(BoltFile);

        int uiLayer = LayerMask.NameToLayer("UI");
        if (uiLayer < 0)
        {
            uiLayer = 5;
        }

        GameObject canvasObject = new GameObject(
            "SurvivalStatusHUD_Canvas",
            typeof(RectTransform),
            typeof(Canvas),
            typeof(CanvasScaler));
        canvasObject.layer = uiLayer;

        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;

        // Below the inventory (10) and crafting journal (60) menus, above the world.
        canvas.sortingOrder = 5;

        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(ReferenceWidth, ReferenceHeight);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        RectTransform canvasRect = canvasObject.GetComponent<RectTransform>();
        canvasRect.localScale = Vector3.one;

        RectTransform hudRoot = CreateFullScreenRect("SurvivalStatusHUD", canvasObject.transform, uiLayer);
        ExpeditionStatusHUD hud = hudRoot.gameObject.AddComponent<ExpeditionStatusHUD>();

        RectTransform vitals = CreateRect("Vitals", hudRoot, uiLayer, VitalsPosition, VitalsSize);

        CanvasGroup hungerGroup = CreateBadge(
            vitals,
            uiLayer,
            "Hunger_Badge",
            HungerBadgePosition,
            hungerRingSprite,
            backingSprite,
            forkSprite);

        CanvasGroup hydrationGroup = CreateBadge(
            vitals,
            uiLayer,
            "Hydration_Badge",
            HydrationBadgePosition,
            hydrationRingSprite,
            backingSprite,
            dropSprite);

        Vector2 healthBarPosition = new Vector2(BarPosition.x, 41f);
        Vector2 healthIconPosition = new Vector2(LeadIconPosition.x, 41f);
        Vector2 staminaBarPosition = new Vector2(BarPosition.x, 0f);
        Vector2 staminaIconPosition = new Vector2(LeadIconPosition.x, 0f);

        CreateLeadIcon(vitals, uiLayer, "Health_Icon", healthIconPosition, backingSprite, plusSprite);
        Image healthFill = CreateBar(vitals, uiLayer, "Health_Bar", healthBarPosition, trackSprite, healthFillSprite);

        CreateLeadIcon(vitals, uiLayer, "Stamina_Icon", staminaIconPosition, backingSprite, boltSprite);
        Image staminaFill = CreateBar(vitals, uiLayer, "Stamina_Bar", staminaBarPosition, trackSprite, staminaFillSprite);

        SerializedObject serializedHud = new SerializedObject(hud);
        serializedHud.FindProperty("healthFillImage").objectReferenceValue = healthFill;
        serializedHud.FindProperty("staminaFillImage").objectReferenceValue = staminaFill;
        serializedHud.FindProperty("hydrationBadge").objectReferenceValue = hydrationGroup;
        serializedHud.FindProperty("hungerBadge").objectReferenceValue = hungerGroup;
        serializedHud.ApplyModifiedPropertiesWithoutUndo();

        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(canvasObject, PrefabPath);
        Object.DestroyImmediate(canvasObject);
        AssetDatabase.SaveAssets();

        if (prefab == null)
        {
            throw new InvalidOperationException("Unity failed to save the HUD prefab: " + PrefabPath);
        }

        return prefab;
    }

    private static CanvasGroup CreateBadge(
        Transform parent,
        int uiLayer,
        string name,
        Vector2 position,
        Sprite ringSprite,
        Sprite backingSprite,
        Sprite glyphSprite)
    {
        RectTransform badge = CreateRect(name, parent, uiLayer, position, BadgeSize);
        CanvasGroup group = badge.gameObject.AddComponent<CanvasGroup>();
        group.interactable = false;
        group.blocksRaycasts = false;

        RectTransform backing = CreateRect("Backing", badge, uiLayer, Vector2.zero, Vector2.zero);
        Stretch(backing, 2f);
        AddImage(backing, backingSprite).preserveAspect = true;

        RectTransform ring = CreateRect("Ring", badge, uiLayer, Vector2.zero, Vector2.zero);
        Stretch(ring, 0f);
        AddImage(ring, ringSprite).preserveAspect = true;

        RectTransform icon = CreateRect("Icon", badge, uiLayer, Vector2.zero, new Vector2(28f, 28f));
        CenterInParent(icon);
        Image iconImage = AddImage(icon, glyphSprite);
        iconImage.preserveAspect = true;

        return group;
    }

    private static Image CreateBar(
        Transform parent,
        int uiLayer,
        string name,
        Vector2 position,
        Sprite trackSprite,
        Sprite fillSprite)
    {
        RectTransform bar = CreateRect(name, parent, uiLayer, position, BarSize);
        AddImage(bar, trackSprite);

        RectTransform fillRect = CreateRect("Fill", bar, uiLayer, Vector2.zero, Vector2.zero);
        Stretch(fillRect, 3f);

        Image fill = AddImage(fillRect, fillSprite);
        fill.type = Image.Type.Filled;
        fill.fillMethod = Image.FillMethod.Horizontal;
        fill.fillOrigin = (int)Image.OriginHorizontal.Left;
        fill.fillAmount = 1f;

        return fill;
    }

    private static void CreateLeadIcon(
        Transform parent,
        int uiLayer,
        string name,
        Vector2 position,
        Sprite backingSprite,
        Sprite glyphSprite)
    {
        RectTransform root = CreateRect(name, parent, uiLayer, position, LeadIconSize);

        RectTransform backing = CreateRect("Backing", root, uiLayer, Vector2.zero, Vector2.zero);
        Stretch(backing, 0f);
        AddImage(backing, backingSprite).preserveAspect = true;

        RectTransform icon = CreateRect("Icon", root, uiLayer, Vector2.zero, new Vector2(16f, 16f));
        CenterInParent(icon);
        Image iconImage = AddImage(icon, glyphSprite);
        iconImage.preserveAspect = true;
    }

    private static RectTransform CreateRect(
        string name,
        Transform parent,
        int uiLayer,
        Vector2 position,
        Vector2 size)
    {
        GameObject gameObject = new GameObject(name, typeof(RectTransform));
        gameObject.layer = uiLayer;

        RectTransform rect = (RectTransform)gameObject.transform;
        rect.SetParent(parent, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.zero;
        rect.pivot = Vector2.zero;
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        rect.localScale = Vector3.one;
        return rect;
    }

    private static RectTransform CreateFullScreenRect(string name, Transform parent, int uiLayer)
    {
        GameObject gameObject = new GameObject(name, typeof(RectTransform));
        gameObject.layer = uiLayer;

        RectTransform rect = (RectTransform)gameObject.transform;
        rect.SetParent(parent, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        rect.localScale = Vector3.one;
        return rect;
    }

    private static Image AddImage(RectTransform rect, Sprite sprite)
    {
        Image image = rect.gameObject.AddComponent<Image>();
        image.sprite = sprite;
        image.color = Color.white;
        image.raycastTarget = false;
        image.preserveAspect = false;
        image.type = Image.Type.Simple;
        return image;
    }

    private static void Stretch(RectTransform rect, float padding)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.offsetMin = new Vector2(padding, padding);
        rect.offsetMax = new Vector2(-padding, -padding);
    }

    private static void CenterInParent(RectTransform rect)
    {
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = Vector2.zero;
    }

    // ---------------------------------------------------------------------
    // Scene placement
    // ---------------------------------------------------------------------

    private static void PlacePrefabInScene(GameObject prefab)
    {
        Scene scene = SceneManager.GetActiveScene();
        if (!scene.IsValid() || string.IsNullOrEmpty(scene.path))
        {
            Debug.LogWarning(
                "HUD prefab was created, but the active scene is not saved. " +
                "Open a scene and drag in: " + PrefabPath);
            return;
        }

        // Replace only a previous copy produced by this builder.
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (root.name != "SurvivalStatusHUD_Canvas")
            {
                continue;
            }

            if (PrefabUtility.GetPrefabInstanceStatus(root) != PrefabInstanceStatus.NotAPrefab)
            {
                Object.DestroyImmediate(root);
            }
        }

        GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        instance.name = "SurvivalStatusHUD_Canvas";
        Undo.RegisterCreatedObjectUndo(instance, "Create Survival Status HUD");

        Selection.activeGameObject = instance;
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        EditorGUIUtility.PingObject(prefab);
    }

    // ---------------------------------------------------------------------
    // Small SDF helpers for the placeholder art
    // ---------------------------------------------------------------------

    private static float RoundedBoxSdf(Vector2 point, Vector2 halfSize, float radius)
    {
        Vector2 q = new Vector2(Mathf.Abs(point.x), Mathf.Abs(point.y)) - halfSize
                    + new Vector2(radius, radius);
        return Mathf.Min(Mathf.Max(q.x, q.y), 0f)
               + new Vector2(Mathf.Max(q.x, 0f), Mathf.Max(q.y, 0f)).magnitude
               - radius;
    }

    private static float Coverage(float signedDistance)
    {
        return Mathf.Clamp01(0.5f - signedDistance);
    }
}
#endif

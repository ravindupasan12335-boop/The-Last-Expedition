using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>
/// Player settings (graphics, display, audio, controls). Saved in PlayerPrefs, applied at start, on every
/// scene load and live whenever a value changes in the Settings menu.
/// In the Editor every project asset it touches (URP asset, SSAO, quality settings) is put back when Play stops.
/// </summary>
public static class GameSettings
{
    public static readonly string[] PresetNames = { "Low", "Medium", "High", "Ultra", "Custom" };
    public static readonly string[] ShadowNames = { "Off", "Low", "Medium", "High" };
    public static readonly string[] AANames = { "Off", "2x MSAA", "4x MSAA", "8x MSAA" };
    public static readonly string[] TextureNames = { "Full", "Half", "Quarter" };
    public static readonly string[] LevelNames = { "Low", "Medium", "High", "Ultra" };
    public static readonly string[] GrassNames = { "Off", "Low", "Medium", "High" };
    public static readonly string[] MotionBlurNames = { "Off", "Low", "Medium", "High" };
    public static readonly string[] DepthOfFieldNames = { "Off", "Low", "Medium", "High" };
    public static readonly string[] DisplayModeNames = { "Fullscreen", "Borderless", "Windowed" };
    public static readonly int[] FpsLimits = { 0, 30, 60, 120, 144 };
    public static readonly string[] FpsLimitNames = { "Unlimited", "30", "60", "120", "144" };

    public const int Custom = 4;

    // ------------------------------------------------------------------ values

    public static int Preset { get => I("Preset", 2); set => S("Preset", value); }
    public static float RenderScale { get => F("RenderScale", 1f); set => S("RenderScale", value); }
    public static int Shadows { get => I("Shadows", 2); set => S("Shadows", value); }
    public static int AntiAliasing { get => I("AA", 1); set => S("AA", value); }
    public static bool PostProcessing { get => I("PostFx", 1) == 1; set => S("PostFx", value ? 1 : 0); }
    public static bool AmbientOcclusion { get => I("SSAO", 1) == 1; set => S("SSAO", value ? 1 : 0); }
    /// <summary>Camera motion blur 0 Off, 1 Low, 2 Medium, 3 High (a personal choice, not part of the quality presets).
    /// Needs Post Processing on. The old on/off setting ("MotionBlur" = 1) carries over as Medium, the look it had.</summary>
    public static int MotionBlur
    {
        get => Mathf.Clamp(I("MotionBlurLevel", I("MotionBlur", 0) == 1 ? 2 : 0), 0, 3);
        set => S("MotionBlurLevel", Mathf.Clamp(value, 0, 3));
    }
    public static bool MotionBlurOn => MotionBlur > 0;
    public static int Textures { get => I("Textures", 0); set => S("Textures", value); }
    public static int ViewDistance { get => I("ViewDist", 1); set => S("ViewDist", value); }
    /// <summary>0 Off .. 3 High. Needs Post Processing on. Not part of the presets (a taste choice). Numbers: GraphicsTuning.</summary>
    public static int DepthOfField { get => Mathf.Clamp(I("DepthOfField", 0), 0, 3); set => S("DepthOfField", Mathf.Clamp(value, 0, 3)); }
    public static int GrassAmount { get => I("Grass", 2); set => S("Grass", value); }
    public static int GrassDistance { get => I("GrassDist", 1); set => S("GrassDist", value); }

    public static int DisplayMode { get => I("DisplayMode", 1); set => S("DisplayMode", value); }
    public static int ResolutionIndex { get => I("Resolution", -1); set => S("Resolution", value); }
    public static bool VSync { get => I("VSync", 1) == 1; set => S("VSync", value ? 1 : 0); }
    public static int FpsLimit { get => I("FpsLimit", 0); set => S("FpsLimit", value); }
    public static bool ShowFps { get => I("ShowFps", 0) == 1; set => S("ShowFps", value ? 1 : 0); }
    /// <summary>Camera field of view. 0 = the game's own default.</summary>
    public static float FieldOfView { get => F("Fov", 0f); set => S("Fov", value); }
    /// <summary>Global (weather) distance fog multiplier: 0 = no fog, 1 = the map's designed fog, 2 = twice as thick.
    /// WeatherController reads it every frame, so the slider changes the fog live. Fog Areas are not scaled.</summary>
    public static float FogAmount { get => Mathf.Clamp(F("FogAmount", 1f), 0f, 2f); set => S("FogAmount", Mathf.Clamp(value, 0f, 2f)); }

    public static float MasterVolume { get => F("Master", 1f); set => S("Master", Mathf.Clamp01(value)); }
    public static float MouseSensitivity { get => F("MouseSens", 1f); set => S("MouseSens", value); }

    static int I(string k, int d) => PlayerPrefs.GetInt("TLE.Gfx." + k, d);
    static float F(string k, float d) => PlayerPrefs.GetFloat("TLE.Gfx." + k, d);
    static void S(string k, int v) => PlayerPrefs.SetInt("TLE.Gfx." + k, v);
    static void S(string k, float v) => PlayerPrefs.SetFloat("TLE.Gfx." + k, v);

    public static event Action Changed;

    /// <summary>Sets every graphics value from a preset (0 Low .. 3 Ultra).</summary>
    public static void ApplyPreset(int p)
    {
        p = Mathf.Clamp(p, 0, 3);
        Preset = p;
        RenderScale = new[] { 0.7f, 0.85f, 1f, 1f }[p];
        Shadows = new[] { 1, 2, 2, 3 }[p];
        AntiAliasing = new[] { 0, 0, 2, 2 }[p];   // High 4x MSAA: the GPU has plenty of room (the game is CPU-bound)
        PostProcessing = p > 0;
        AmbientOcclusion = p >= 2;
        Textures = new[] { 1, 0, 0, 0 }[p];
        ViewDistance = new[] { 0, 1, 2, 3 }[p];
        GrassAmount = new[] { 1, 2, 3, 3 }[p];
        GrassDistance = new[] { 0, 1, 2, 3 }[p];
        Apply();
    }

    /// <summary>Call after changing a single graphics value: the preset becomes "Custom".</summary>
    public static void MarkCustom() => Preset = Custom;

    public static void ResetAll()
    {
        foreach (string k in new[] { "Preset", "RenderScale", "Shadows", "AA", "PostFx", "SSAO", "Textures", "ViewDist", "Grass",
                                     "GrassDist", "DisplayMode", "Resolution", "VSync", "FpsLimit", "ShowFps", "Fov", "Master", "MouseSens", "MotionBlur", "MotionBlurLevel", "DepthOfField", "FogAmount" })
            PlayerPrefs.DeleteKey("TLE.Gfx." + k);
        SoundMusic.MusicVolume = 1f;
        SoundSettings.SubtitlesOn = true;
        SoundSettings.SubtitleSize = 1;
        TextSizeSettings.ResetAll();
        ApplyPreset(2);
    }

    // ------------------------------------------------------------------ resolutions

    public static List<Resolution> Resolutions()
    {
        var list = new List<Resolution>();
        var seen = new HashSet<long>();
        Resolution[] all = Screen.resolutions;
        for (int i = all.Length - 1; i >= 0; i--)   // biggest first
        {
            long key = (long)all[i].width * 100000 + all[i].height;
            if (all[i].width < 800 || !seen.Add(key)) continue;
            list.Add(all[i]);
        }
        if (list.Count == 0) list.Add(Screen.currentResolution);
        return list;
    }

    // ------------------------------------------------------------------ apply

    static bool hooked;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Init()
    {
        hooked = false;
        snapshot = null;
        // At most 5 physics steps per frame: a longer catch-up after one slow frame makes the next frame slower too.
        Time.maximumDeltaTime = 0.1f;
        Hook();
        ApplyDisplay();
        Apply();
    }

    static void Hook()
    {
        if (hooked) return;
        hooked = true;
        SceneManager.sceneLoaded += (s, m) => Apply();
        Application.quitting += RestoreProjectAssets;
    }

    /// <summary>Applies every setting except screen resolution / mode (see ApplyDisplay).</summary>
    public static void Apply()
    {
        Hook();
        ApplyRenderPipeline();

        // Only touch what really changes: re-setting texture quality reloads every texture (a long hitch).
        int mip = Mathf.Clamp(Textures, 0, 2);
        if (QualitySettings.globalTextureMipmapLimit != mip) QualitySettings.globalTextureMipmapLimit = mip;
        // The scene's LODGroups were tuned at lodBias 1 (TLEScenePerformanceTool), so never go below 1:
        // a lower bias made trees, bushes, buildings and bridges pop out at a short distance on Low.
        float bias = Mathf.Max(1f, GraphicsTuning.At(GraphicsTuning.Get.lodBias, ViewDistance, 1f));
        if (!Mathf.Approximately(QualitySettings.lodBias, bias)) QualitySettings.lodBias = bias;
        int vs = VSync ? 1 : 0;
        if (QualitySettings.vSyncCount != vs) QualitySettings.vSyncCount = vs;
        int limit = FpsLimits[Mathf.Clamp(FpsLimit, 0, FpsLimits.Length - 1)];
        Application.targetFrameRate = VSync || limit <= 0 ? -1 : limit;

        foreach (Terrain t in Terrain.activeTerrains) ApplyTerrain(t);   // (Terrain ignores unchanged values)
        float grassDist = new[] { 20f, 30f, 45f, 60f }[Mathf.Clamp(GrassDistance, 0, 3)];
        Shader.SetGlobalFloat("_TLE_GrassFadeEnd", grassDist);

        foreach (Camera c in Camera.allCameras) ApplyCamera(c);
        ApplyControls();
        ApplyMotionBlur();

        AudioListener.volume = MasterVolume;
        PerformanceOverlay.SetVisible(ShowFps);
        Changed?.Invoke();
    }

    public static void ApplyDisplay()
    {
        FullScreenMode mode = DisplayMode == 0 ? FullScreenMode.ExclusiveFullScreen
                            : DisplayMode == 1 ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;
        var res = Resolutions();
        int i = ResolutionIndex;
        Resolution r = i >= 0 && i < res.Count ? res[i] : Screen.currentResolution;
        if (Application.isEditor) return;   // the Game view decides its own size
        Screen.SetResolution(r.width, r.height, mode, r.refreshRateRatio);
    }

    static void ApplyTerrain(Terrain t)
    {
        if (t == null) return;
        t.treeDistance = GraphicsTuning.At(GraphicsTuning.Get.terrainTreeDistance, ViewDistance, 200f);
        t.detailObjectDensity = new[] { 0f, 0.35f, 0.65f, 1f }[Mathf.Clamp(GrassAmount, 0, 3)];
        t.detailObjectDistance = new[] { 20f, 30f, 45f, 60f }[Mathf.Clamp(GrassDistance, 0, 3)];
    }

    static readonly Dictionary<Camera, float> baseFov = new Dictionary<Camera, float>();

    public static void ApplyCamera(Camera c)
    {
        if (c == null) return;
        var data = c.GetComponent<UniversalAdditionalCameraData>();
        if (data != null && c.cameraType == CameraType.Game) data.renderPostProcessing = PostProcessing;
        if (c != Camera.main) return;
        c.farClipPlane = Mathf.Max(100f, GraphicsTuning.At(GraphicsTuning.Get.cameraFarClip, ViewDistance, 1000f));   // View Distance
        if (!baseFov.ContainsKey(c)) baseFov[c] = c.fieldOfView;
        c.fieldOfView = FieldOfView > 1f ? FieldOfView : baseFov[c];
    }

    // ------------------------------------------------------------------ motion blur

    static Volume effectsVolume;
    static MotionBlur motionBlur;
    static DepthOfField depthOfField;

    /// <summary>Depth of Field on the same settings volume; the numbers come from GraphicsTuning.</summary>
    static void ApplyDepthOfField()
    {
        if (depthOfField == null) return;
        int level = DepthOfField;
        depthOfField.active = level > 0;
        if (level == 0) { depthOfField.mode.Override(DepthOfFieldMode.Off); return; }
        var t = GraphicsTuning.Get;
        int i = level - 1;
        var m = GraphicsTuning.At(t.mode, i, DepthOfFieldMode.Gaussian);
        depthOfField.mode.Override(m == DepthOfFieldMode.Off ? DepthOfFieldMode.Gaussian : m);
        depthOfField.gaussianStart.Override(GraphicsTuning.At(t.blurStart, i, 80f));
        depthOfField.gaussianEnd.Override(Mathf.Max(GraphicsTuning.At(t.blurStart, i, 80f) + 1f, GraphicsTuning.At(t.blurEnd, i, 300f)));
        depthOfField.gaussianMaxRadius.Override(Mathf.Clamp(GraphicsTuning.At(t.blurRadius, i, 1f), 0.5f, 1.5f));
        depthOfField.highQualitySampling.Override(level >= 2);
        depthOfField.focusDistance.Override(Mathf.Max(0.1f, GraphicsTuning.At(t.focusDistance, i, 30f)));
        depthOfField.aperture.Override(Mathf.Clamp(GraphicsTuning.At(t.aperture, i, 5.6f), 1f, 32f));
        depthOfField.focalLength.Override(Mathf.Clamp(GraphicsTuning.At(t.focalLength, i, 50f), 1f, 300f));
    }

    /// <summary>A global volume (kept across scenes) whose Motion Blur override follows the setting.</summary>
    static void ApplyMotionBlur()
    {
        if (!Application.isPlaying) return;
        if (effectsVolume == null || motionBlur == null)
        {
            var go = new GameObject("Settings Effects Volume");
            UnityEngine.Object.DontDestroyOnLoad(go);
            effectsVolume = go.AddComponent<Volume>();
            effectsVolume.isGlobal = true;
            effectsVolume.priority = 50f;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.name = "Settings Effects";
            motionBlur = profile.Add<MotionBlur>(true);
            motionBlur.mode.Override(MotionBlurMode.CameraOnly);
            motionBlur.quality.Override(MotionBlurQuality.Medium);
            motionBlur.intensity.Override(0.4f);
            motionBlur.clamp.Override(0.05f);
            depthOfField = profile.Add<DepthOfField>(true);
            effectsVolume.profile = profile;
        }
        ApplyDepthOfField();
        int level = MotionBlur;
        motionBlur.active = level > 0;
        if (level > 0)
        {
            // Low: light smear, cheap sampling. Medium: the original look. High: stronger, longer streaks, best sampling.
            int i = level - 1;
            motionBlur.intensity.Override(new[] { 0.2f, 0.4f, 0.7f }[i]);
            motionBlur.clamp.Override(new[] { 0.03f, 0.05f, 0.08f }[i]);
            motionBlur.quality.Override(new[] { MotionBlurQuality.Low, MotionBlurQuality.Medium, MotionBlurQuality.High }[i]);
        }
    }

    /// <summary>The camera's own field of view (before the setting).</summary>
    public static float DefaultFov()
    {
        Camera c = Camera.main;
        if (c == null) return 60f;
        return baseFov.TryGetValue(c, out float f) ? f : c.fieldOfView;
    }

    static readonly Dictionary<MonoBehaviour, float> baseSens = new Dictionary<MonoBehaviour, float>();

    static void ApplyControls()
    {
        foreach (var p in UnityEngine.Object.FindObjectsByType<Cube_Player_Movement>())
        {
            if (!baseSens.ContainsKey(p)) baseSens[p] = p.mouseSensitivity;
            p.mouseSensitivity = baseSens[p] * MouseSensitivity;
        }
        foreach (var c in UnityEngine.Object.FindObjectsByType<ThirdPerson_Camera>())
        {
            if (!baseSens.ContainsKey(c)) baseSens[c] = c.mouseSensitivity;
            c.mouseSensitivity = baseSens[c] * MouseSensitivity;
        }
    }

    // ------------------------------------------------------------------ URP asset (restored after Play in the Editor)

    class Snapshot
    {
        public UniversalRenderPipelineAsset asset;
        public float renderScale, shadowDistance, lodBias;
        public int msaa, cascades, shadowRes, mipLimit, vSync;
        public bool hdr;
        public List<KeyValuePair<ScriptableRendererFeature, bool>> features = new List<KeyValuePair<ScriptableRendererFeature, bool>>();
    }
    static Snapshot snapshot;

    static UniversalRenderPipelineAsset ActiveAsset =>
        (QualitySettings.renderPipeline != null ? QualitySettings.renderPipeline : GraphicsSettings.defaultRenderPipeline) as UniversalRenderPipelineAsset;

    static void ApplyRenderPipeline()
    {
        var a = ActiveAsset;
        if (a == null) return;
        if (snapshot == null || snapshot.asset != a)
        {
            if (snapshot != null) RestoreProjectAssets();
            snapshot = new Snapshot
            {
                asset = a, renderScale = a.renderScale, shadowDistance = a.shadowDistance, msaa = a.msaaSampleCount,
                cascades = a.shadowCascadeCount, shadowRes = a.mainLightShadowmapResolution, hdr = a.supportsHDR,
                lodBias = QualitySettings.lodBias, mipLimit = QualitySettings.globalTextureMipmapLimit, vSync = QualitySettings.vSyncCount,
            };
            foreach (var f in Features(a)) snapshot.features.Add(new KeyValuePair<ScriptableRendererFeature, bool>(f, f.isActive));
        }

        float scale = Mathf.Clamp(RenderScale, 0.5f, 1f);
        if (!Mathf.Approximately(a.renderScale, scale)) a.renderScale = scale;
        int msaa = new[] { 1, 2, 4, 8 }[Mathf.Clamp(AntiAliasing, 0, 3)];
        if (a.msaaSampleCount != msaa) a.msaaSampleCount = msaa;
        int sh = Mathf.Clamp(Shadows, 0, 3);
        float dist = new[] { 0f, 45f, 110f, 180f }[sh];   // farther: a short distance left a hard lit/shadowed line on the ground at sunset
        if (!Mathf.Approximately(a.shadowDistance, dist)) a.shadowDistance = dist;
        if (sh > 0)
        {
            // High: 4096 shadow map (sharper, GPU only - no extra CPU work, unlike more cascades or distance)
            int cascades = new[] { 2, 2, 2, 4 }[sh], res = new[] { 1024, 1024, 4096, 4096 }[sh];
            if (a.shadowCascadeCount != cascades) a.shadowCascadeCount = cascades;
            if (a.mainLightShadowmapResolution != res) a.mainLightShadowmapResolution = res;
        }
        // HDR only pays off with post-processing (bloom / tonemapping): without it, it just costs bandwidth.
        bool hdr = snapshot.hdr && PostProcessing;
        if (a.supportsHDR != hdr) a.supportsHDR = hdr;
        foreach (var f in Features(a))
            if (f.GetType().Name.Contains("AmbientOcclusion") && f.isActive != AmbientOcclusion) f.SetActive(AmbientOcclusion);
    }

    static IEnumerable<ScriptableRendererFeature> Features(UniversalRenderPipelineAsset a)
    {
        var field = typeof(UniversalRenderPipelineAsset).GetField("m_RendererDataList", BindingFlags.NonPublic | BindingFlags.Instance);
        if (field?.GetValue(a) is ScriptableRendererData[] list)
            foreach (var d in list)
                if (d != null)
                    foreach (var f in d.rendererFeatures)
                        if (f != null) yield return f;
    }

    /// <summary>Puts the project's URP asset / quality values back (only matters in the Editor).</summary>
    static void RestoreProjectAssets()
    {
        Shader.SetGlobalFloat("_TLE_GrassFadeEnd", 0f);
        if (snapshot == null || !Application.isEditor) return;
        var a = snapshot.asset;
        if (a != null)
        {
            a.renderScale = snapshot.renderScale;
            a.shadowDistance = snapshot.shadowDistance;
            a.msaaSampleCount = snapshot.msaa;
            a.shadowCascadeCount = snapshot.cascades;
            a.mainLightShadowmapResolution = snapshot.shadowRes;
            a.supportsHDR = snapshot.hdr;
        }
        foreach (var kv in snapshot.features) if (kv.Key != null) kv.Key.SetActive(kv.Value);
        QualitySettings.lodBias = snapshot.lodBias;
        QualitySettings.globalTextureMipmapLimit = snapshot.mipLimit;
        QualitySettings.vSyncCount = snapshot.vSync;
        snapshot = null;
    }
}

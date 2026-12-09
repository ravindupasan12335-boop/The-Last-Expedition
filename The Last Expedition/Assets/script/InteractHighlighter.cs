using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

/// <summary>
/// White outline around whatever F would be used on right now (the item / bush / campfire under the crosshair).
/// Added to the player by Cube_Player_Movement by itself; change Color / Width / Pulse on the player while playing.
/// How: a hidden camera draws just that object's shape into a mask (cut-out leaves stay cut out), and a
/// full-screen image draws a rim around the shape. Hidden while a menu has the cursor.
/// The object's name is shown under the crosshair at the same time (Show Name).
/// </summary>
[DisallowMultipleComponent]
public class InteractHighlighter : MonoBehaviour
{
    [Tooltip("Outline colour (alpha = strength).")]
    public Color color = Color.white;
    [Tooltip("Outline thickness in pixels (at 1080p; scales with the screen height).")]
    [Range(1f, 10f)] public float width = 3f;
    [Tooltip("Gently fades the outline in and out.")]
    public bool pulse = true;
    [Range(0.5f, 8f)] public float pulseSpeed = 3f;
    [Header("Name under the crosshair")]
    [Tooltip("Shows the name of what you look at (with the outline).")]
    public bool showName = true;
    public Color nameColor = Color.white;
    [Min(8f)] public float nameSize = 24f;
    [Tooltip("Pixels below the crosshair (at 1080p).")]
    public float nameOffset = 38f;

    const int MaskLayer = 31;   // unused layer: only the mask camera draws on it

    Cube_Player_Movement player;
    Camera maskCam;
    RenderTexture mask;
    Material maskMat, outlineMat;
    GameObject canvasGo;
    RawImage image;
    TextMeshProUGUI nameLabel;

    GameObject target;
    readonly List<Draw> draws = new List<Draw>();

    class Draw
    {
        public Renderer renderer;
        public Mesh mesh;
        public int subMesh;
        public MaterialPropertyBlock block;
        public SkinnedMeshRenderer skinned;
    }

    static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
    static readonly int BaseMapStId = Shader.PropertyToID("_BaseMap_ST");
    static readonly int CutoffId = Shader.PropertyToID("_Cutoff");
    static readonly int ColorId = Shader.PropertyToID("_Color");
    static readonly int WidthId = Shader.PropertyToID("_Width");

    void Start()
    {
        player = GetComponent<Cube_Player_Movement>();
        Shader m = Resources.Load<Shader>("Highlight/InteractMask");
        Shader o = Resources.Load<Shader>("Highlight/InteractOutline");
        if (player == null || m == null || o == null || !m.isSupported || !o.isSupported)
        {
            Debug.LogWarning("InteractHighlighter: outline shaders missing or not supported - no interact outline.", this);
            enabled = false;
            return;
        }
        maskMat = new Material(m) { hideFlags = HideFlags.HideAndDontSave };
        outlineMat = new Material(o) { hideFlags = HideFlags.HideAndDontSave };

        var camGo = new GameObject("Interact Outline Camera") { hideFlags = HideFlags.DontSave };
        maskCam = camGo.AddComponent<Camera>();
        maskCam.clearFlags = CameraClearFlags.SolidColor;
        maskCam.backgroundColor = Color.clear;
        maskCam.cullingMask = 1 << MaskLayer;
        maskCam.depth = -100;
        maskCam.allowHDR = false;
        maskCam.allowMSAA = false;
        maskCam.useOcclusionCulling = false;
        maskCam.enabled = false;
        var data = maskCam.GetUniversalAdditionalCameraData();
        data.renderPostProcessing = false;
        data.renderShadows = false;
        data.antialiasing = AntialiasingMode.None;
        data.requiresColorTexture = false;
        data.requiresDepthTexture = false;
        data.volumeLayerMask = 0;

        canvasGo = new GameObject("Interact Outline") { hideFlags = HideFlags.DontSave };
        var canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = -100;  // under the HUD
        image = new GameObject("Outline").AddComponent<RawImage>();
        image.transform.SetParent(canvasGo.transform, false);
        image.raycastTarget = false;
        image.material = outlineMat;
        RectTransform rt = image.rectTransform;
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        image.enabled = false;

        // name of the target, just under the crosshair (own canvas: above the HUD, scales with the screen)
        var nameCanvasGo = new GameObject("Interact Name");
        nameCanvasGo.transform.SetParent(canvasGo.transform, false);
        var nameCanvas = nameCanvasGo.AddComponent<Canvas>();
        nameCanvas.overrideSorting = true;
        nameCanvas.sortingOrder = 40;
        var scaler = nameCanvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 1f;
        nameLabel = new GameObject("Name").AddComponent<TextMeshProUGUI>();
        nameLabel.transform.SetParent(nameCanvasGo.transform, false);
        nameLabel.raycastTarget = false;
        nameLabel.alignment = TextAlignmentOptions.Top;
        nameLabel.fontStyle = FontStyles.Bold;
        nameLabel.textWrappingMode = TextWrappingModes.NoWrap;
        nameLabel.outlineWidth = 0.2f;
        nameLabel.outlineColor = new Color32(0, 0, 0, 200);
        RectTransform nr = nameLabel.rectTransform;
        nr.anchorMin = nr.anchorMax = new Vector2(0.5f, 0.5f);
        nr.pivot = new Vector2(0.5f, 1f);
        nr.sizeDelta = new Vector2(900f, 60f);
        nameLabel.enabled = false;
    }

    void LateUpdate()
    {
        GameObject now = null;
        if (Cursor.lockState == CursorLockMode.Locked && Time.timeScale > 0f && !MenuHud.CinematicHidden) now = player.LookTarget();
        if (now != target) Pick(now);
        if (target == null || draws.Count == 0) { Show(false); return; }

        Camera view = player.ViewCamera;
        if (view == null) { Show(false); return; }
        EnsureMask();

        // Match the view exactly.
        maskCam.transform.SetPositionAndRotation(view.transform.position, view.transform.rotation);
        maskCam.fieldOfView = view.fieldOfView;
        maskCam.nearClipPlane = view.nearClipPlane;
        maskCam.farClipPlane = view.farClipPlane;
        maskCam.aspect = view.aspect;

        var rp = new RenderParams(maskMat)
        {
            camera = maskCam,
            layer = MaskLayer,
            shadowCastingMode = ShadowCastingMode.Off,
            receiveShadows = false,
            lightProbeUsage = LightProbeUsage.Off,
            reflectionProbeUsage = ReflectionProbeUsage.Off,
        };
        int drawn = 0;
        foreach (Draw d in draws)
        {
            if (d.renderer == null || !d.renderer.enabled || !d.renderer.gameObject.activeInHierarchy) continue;
            Matrix4x4 m;
            if (d.skinned != null)
            {
                if (d.subMesh == 0) d.skinned.BakeMesh(d.mesh, false);   // false: with the TRS below (no scale) this matches the drawn body; true came out unscaled on the 0.59-scale snake
                Transform t = d.skinned.transform;
                m = Matrix4x4.TRS(t.position, t.rotation, Vector3.one);
            }
            else m = d.renderer.localToWorldMatrix;
            rp.matProps = d.block;
            Graphics.RenderMesh(rp, d.mesh, d.subMesh, m);
            drawn++;
        }
        if (drawn == 0) { Show(false); return; }

        Color c = color;
        if (pulse) c.a *= Mathf.Lerp(0.6f, 1f, 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * pulseSpeed));
        outlineMat.SetColor(ColorId, c);
        outlineMat.SetFloat(WidthId, width * Mathf.Max(0.5f, Screen.height / 1080f));
        Show(true);
    }

    void Show(bool on)
    {
        if (maskCam != null && maskCam.enabled != on) maskCam.enabled = on;
        if (image != null && image.enabled != on) image.enabled = on;
        if (nameLabel == null) return;
        string n = on && showName ? NameOf(target) : "";
        bool showLabel = !string.IsNullOrEmpty(n);
        if (showLabel)
        {
            if (nameLabel.text != n) nameLabel.text = n;
            nameLabel.color = nameColor;
            nameLabel.fontSize = nameSize;
            nameLabel.rectTransform.anchoredPosition = new Vector2(0f, -nameOffset);
        }
        if (nameLabel.enabled != showLabel) nameLabel.enabled = showLabel;
    }

    /// <summary>The name shown for an object: story item name, inventory item name, object name, or the cleaned-up object name.</summary>
    public static string NameOf(GameObject go)
    {
        if (go == null) return "";
        var story = go.GetComponentInParent<StoryItem>();
        if (story != null && !string.IsNullOrWhiteSpace(story.Title)) return story.Title;
        var inv = go.GetComponentInParent<InventoryItemObject>();
        if (inv != null && Good(inv.ItemName)) return inv.ItemName;
        var w = go.GetComponentInParent<WorldObject>();
        if (w != null && Good(w.displayName)) return w.displayName;
        var l = go.GetComponentInParent<LiftableObject>();
        if (l != null && Good(l.objectName)) return l.objectName;
        string n = go.name.Replace("(Clone)", "");
        int p = n.IndexOf(" (");
        if (p > 0) n = n.Substring(0, p);   // "Rock (12)" -> "Rock"
        return n.Replace('_', ' ').Trim();
    }

    static bool Good(string s) => !string.IsNullOrWhiteSpace(s) && s.Trim() != "Object";

    void EnsureMask()
    {
        int w = Mathf.Max(16, Screen.width), h = Mathf.Max(16, Screen.height);
        if (mask != null && mask.width == w && mask.height == h) return;
        if (mask != null) { maskCam.targetTexture = null; mask.Release(); Destroy(mask); }
        mask = new RenderTexture(w, h, 16, RenderTextureFormat.ARGB32) { name = "Interact Outline Mask", hideFlags = HideFlags.HideAndDontSave };
        mask.Create();
        maskCam.targetTexture = mask;
        image.texture = mask;
    }

    // ---------------------------------------------------------------- what to draw

    void Pick(GameObject now)
    {
        foreach (Draw d in draws) if (d.skinned != null && d.mesh != null && d.subMesh == 0) Destroy(d.mesh);
        draws.Clear();
        target = now;
        if (target == null) return;

        // With LODs only the most detailed level is outlined.
        var skip = new HashSet<Renderer>();
        foreach (LODGroup g in target.GetComponentsInChildren<LODGroup>())
        {
            LOD[] lods = g.GetLODs();
            for (int i = 1; i < lods.Length; i++) foreach (Renderer r in lods[i].renderers) if (r != null) skip.Add(r);
        }

        foreach (Renderer r in target.GetComponentsInChildren<Renderer>())
        {
            if (skip.Contains(r) || r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
            Mesh mesh = null;
            SkinnedMeshRenderer skinned = r as SkinnedMeshRenderer;
            if (skinned != null)
            {
                if (skinned.sharedMesh == null) continue;
                mesh = new Mesh { name = "Outline Bake", hideFlags = HideFlags.HideAndDontSave };
            }
            else if (r is MeshRenderer && r.TryGetComponent(out MeshFilter mf)) mesh = mf.sharedMesh;
            if (mesh == null) continue;

            int subs = skinned != null ? skinned.sharedMesh.subMeshCount : mesh.subMeshCount;
            Material[] mats = r.sharedMaterials;
            for (int s = 0; s < subs; s++)
            {
                Material src = mats.Length > 0 ? mats[Mathf.Min(s, mats.Length - 1)] : null;
                draws.Add(new Draw { renderer = r, mesh = mesh, subMesh = s, skinned = skinned, block = BlockFor(src) });
            }
        }
    }

    /// <summary>The source material's texture + cutoff, so cut-out leaves are cut out in the mask too.</summary>
    static MaterialPropertyBlock BlockFor(Material src)
    {
        var b = new MaterialPropertyBlock();
        Texture tex = null;
        Vector4 st = new Vector4(1f, 1f, 0f, 0f);
        float cutoff = -1f;
        if (src != null)
        {
            if (src.HasProperty(BaseMapId)) { tex = src.GetTexture(BaseMapId); if (src.HasProperty(BaseMapStId)) st = src.GetVector(BaseMapStId); }
            else if (src.HasProperty("_MainTex")) { tex = src.mainTexture; st = new Vector4(src.mainTextureScale.x, src.mainTextureScale.y, src.mainTextureOffset.x, src.mainTextureOffset.y); }

            bool clipped = src.IsKeywordEnabled("_ALPHATEST_ON")
                        || (src.HasProperty("_AlphaClip") && src.GetFloat("_AlphaClip") > 0.5f)
                        || (src.renderQueue >= 2450 && src.renderQueue < 2500);
            bool transparent = src.renderQueue >= 2500;
            if (clipped) cutoff = src.HasProperty(CutoffId) ? Mathf.Max(0.01f, src.GetFloat(CutoffId)) : 0.5f;
            else if (transparent) cutoff = 0.1f;
        }
        if (tex == null) { tex = Texture2D.whiteTexture; cutoff = -1f; }
        b.SetTexture(BaseMapId, tex);
        b.SetVector(BaseMapStId, st);
        b.SetFloat(CutoffId, cutoff);
        return b;
    }

    void OnDisable() => Show(false);

    void OnDestroy()
    {
        foreach (Draw d in draws) if (d.skinned != null && d.mesh != null && d.subMesh == 0) Destroy(d.mesh);
        if (maskCam != null) Destroy(maskCam.gameObject);
        if (canvasGo != null) Destroy(canvasGo);
        if (mask != null) { mask.Release(); Destroy(mask); }
        if (maskMat != null) Destroy(maskMat);
        if (outlineMat != null) Destroy(outlineMat);
    }
}

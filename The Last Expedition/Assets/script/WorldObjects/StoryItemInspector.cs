using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The INSPECT view for story items (opened from STORY ITEMS in the inventory: double click or the Inspect button).
/// Shows a copy of the item's model in 3D, big in the middle of the screen, with its name and text.
///   Drag (left mouse): turn it.   Scroll: zoom.   Esc, right click or the Close button: back to the inventory.
/// Also makes the inventory pictures of story items (GetIcon).
/// The copy is shown far below the world by its own camera, so nothing else is in the picture.
/// Made automatically - no setup.
/// </summary>
public class StoryItemInspector : MonoBehaviour
{
    static readonly Vector3 StagePos = new Vector3(0f, -5000f, 0f);
    const float Fov = 30f;

    static StoryItemInspector inst;
    static Transform stage, pivot;
    static Camera cam;

    public static bool IsOpen => inst != null && inst.overlay != null && inst.overlay.activeSelf;

    GameObject overlay;
    RawImage view;
    TextMeshProUGUI title, body, hint, tag, closeLabel;
    RenderTexture rt;
    StoryItem current;
    Quaternion rotation;
    float radius = 0.2f, zoom = 1f;

    // ------------------------------------------------------------------ open / close

    /// <summary>Opens the inspect view for this item on top of the given canvas.</summary>
    public static void Open(StoryItem item, Canvas canvas)
    {
        if (item == null || canvas == null) return;
        if (inst == null)
        {
            var go = new GameObject("Story Item Inspector");
            inst = go.AddComponent<StoryItemInspector>();
        }
        inst.Show(item, canvas.rootCanvas);
    }

    public static void Close()
    {
        if (inst != null) inst.Hide();
    }

    static Canvas worldCanvas;
    bool fromWorld;
    bool fromJournal;   // opened with READ in the journal: closing goes back to the journal, not to the game

    /// <summary>The key that goes from a note back to the journal (B, the journal's own key; Esc and right click too).</summary>
    public static KeyCode BackToJournalKey = KeyCode.B;

    /// <summary>
    /// Opens a page from the journal (READ in MISSING PAGES). B, Esc, Backspace, right click or the button go back to
    /// the journal at the same page; nothing else closes it, so other keys don't drop you back into the game.
    /// </summary>
    public static void OpenFromJournal(StoryItem item)
    {
        if (item == null) return;
        OpenFromWorld(item);
        if (inst == null) return;
        inst.fromJournal = true;
        inst.ShowTexts();
    }
    int openedFrame;

    /// <summary>
    /// Opens the inspect view straight from the world (e.g. picking up a note with F), without the inventory:
    /// frees the mouse and stops the player while it is open. F, E, Esc or right click puts it away.
    /// </summary>
    public static void OpenFromWorld(StoryItem item)
    {
        if (item == null) return;
        if (worldCanvas == null)
        {
            var go = new GameObject("Story Inspect Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            worldCanvas = go.GetComponent<Canvas>();
            worldCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            worldCanvas.sortingOrder = 500;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
        }
        if (Object.FindAnyObjectByType<UnityEngine.EventSystems.EventSystem>() == null)
            new GameObject("EventSystem", typeof(UnityEngine.EventSystems.EventSystem),
#if ENABLE_INPUT_SYSTEM
                typeof(UnityEngine.InputSystem.UI.InputSystemUIInputModule));
#else
                typeof(UnityEngine.EventSystems.StandaloneInputModule));
#endif
        if (inst == null) inst = new GameObject("Story Item Inspector").AddComponent<StoryItemInspector>();
        inst.openedFrame = Time.frameCount;
        inst.fromJournal = false;
        if (!inst.fromWorld)
        {
            inst.fromWorld = true;
            InventoryUI.OtherMenuOpen = true;   // the player and camera ignore the mouse / keys while inspecting
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
        inst.Show(item, worldCanvas);
    }

    void Show(StoryItem item, Canvas canvas)
    {
        if (overlay == null || overlay.transform.parent != canvas.transform) BuildOverlay(canvas);
        overlay.SetActive(true);
        overlay.transform.SetAsLastSibling();
        // Over the inventory it sits at 500; picked up in the world it must also cover the HUD (crosshair,
        // hotbar), which would otherwise draw on top and swallow clicks on Close.
        overlay.GetComponent<Canvas>().sortingOrder = fromWorld ? 30000 : 500;
        current = item;
        title.text = item.Title;
        body.text = string.IsNullOrWhiteSpace(item.description) ? "" : item.description.Trim();
        ShowTexts();

        EnsureStage();
        ClearStage();
        radius = BuildCopy(item, pivot);
        rotation = Quaternion.Euler(item.inspectEuler);
        zoom = 1f;

        // render texture the size of the picture area
        Vector2 px = Vector2.Scale(new Vector2(Screen.width, Screen.height), new Vector2(0.57f, 0.84f));
        int w = Mathf.Clamp(Mathf.RoundToInt(px.x), 256, 2048), h = Mathf.Clamp(Mathf.RoundToInt(px.y), 256, 2048);
        if (rt == null || rt.width != w || rt.height != h)
        {
            if (rt != null) { rt.Release(); Destroy(rt); }
            rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { name = "Story Item Inspect", antiAliasing = 4 };
        }
        view.texture = rt;
        cam.targetTexture = rt;
        cam.backgroundColor = new Color(0.07f, 0.07f, 0.08f, 1f);
        cam.enabled = true;
        Place();
    }

    void ShowTexts()
    {
        if (current == null || hint == null) return;
        if (tag != null) tag.text = current.inJournal ? "MISSING PAGE" : "STORY ITEM";
        string readAgain = current.inJournal ? "read again in the journal (B > Missing Pages)" : "read again in the inventory (Tab)";
        if (fromJournal)
            hint.text = $"Drag: turn      Scroll: zoom      {BackToJournalKey} / Esc: back to the journal";
        else if (fromWorld)
            hint.text = "Drag: turn      Scroll: zoom      F / Esc: put away  -  " + readAgain;
        else
            hint.text = "Drag: turn      Scroll: zoom      Esc / right click: close";
        if (closeLabel != null) closeLabel.text = fromJournal ? $"Back to Journal  ({BackToJournalKey})" : "Close  (Esc)";
    }

    /// <summary>The Close button / back keys: from the journal, back to the journal; otherwise just close.</summary>
    void CloseOrBack()
    {
        bool back = fromJournal;
        Hide();
        if (back) StartCoroutine(ReopenJournal());
    }

    // Next frame, so the B that closed this page isn't also read by the crafting menu as "close the journal".
    System.Collections.IEnumerator ReopenJournal()
    {
        yield return null;
        CraftingMenu menu = FindAnyObjectByType<CraftingMenu>();
        if (menu != null && !menu.IsOpen) menu.Open();   // the journal remembers its bookmark and page
    }

    void Hide()
    {
        fromJournal = false;
        if (overlay != null) overlay.SetActive(false);
        if (cam != null) { cam.enabled = false; cam.targetTexture = null; }
        ClearStage();
        current = null;
        if (fromWorld)
        {
            fromWorld = false;
            InventoryUI.OtherMenuOpen = false;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }

    void OnDestroy()
    {
        if (rt != null) { rt.Release(); Destroy(rt); }
        if (inst == this) inst = null;
    }

    void Update()
    {
        if (!IsOpen) return;
        if (current == null) { Hide(); return; }
        if (fromJournal)
        {
            // only these go back to the journal; other keys (F, E, Tab...) do nothing while reading
            if (Time.frameCount > openedFrame && (GameInput.GetKeyDown(BackToJournalKey) || GameInput.GetKeyDown(KeyCode.Escape) ||
                GameInput.GetKeyDown(KeyCode.Backspace) || GameInput.GetMouseButtonDown(1))) { CloseOrBack(); return; }
        }
        else if (GameInput.GetKeyDown(KeyCode.Escape) || GameInput.GetMouseButtonDown(1)) { Hide(); return; }
        // Opened from the world: F / E (the pick-up keys) also put it away - but not the F that opened it.
        if (fromWorld && !fromJournal && Time.frameCount > openedFrame && (GameInput.GetKeyDown(KeyCode.F) || GameInput.GetKeyDown(KeyCode.E))) { Hide(); return; }
        // turn with the mouse (while the left button is held), zoom with the wheel
        if (GameInput.GetMouseButton(0))
        {
            float dx = GameInput.GetAxisRaw("Mouse X") * 4f, dy = GameInput.GetAxisRaw("Mouse Y") * 4f;
            rotation = Quaternion.AngleAxis(-dx, Vector3.up) * Quaternion.AngleAxis(dy, Vector3.right) * rotation;
        }
        float scroll = 0f;
#if ENABLE_INPUT_SYSTEM
        if (UnityEngine.InputSystem.Mouse.current != null) scroll = UnityEngine.InputSystem.Mouse.current.scroll.ReadValue().y;
#endif
        if (Mathf.Abs(scroll) > 0.01f) zoom = Mathf.Clamp(zoom * (scroll > 0 ? 0.9f : 1.1f), 0.45f, 2.5f);
        Place();
    }

    void Place()
    {
        if (pivot == null || cam == null) return;
        pivot.rotation = rotation;
        float dist = radius / Mathf.Sin(Fov * 0.5f * Mathf.Deg2Rad) * 1.05f * zoom;
        cam.transform.position = pivot.position - Vector3.forward * dist;
        cam.transform.rotation = Quaternion.identity;
        cam.nearClipPlane = Mathf.Max(0.005f, dist - radius * 3f);
        cam.farClipPlane = dist + radius * 3f;
    }

    // ------------------------------------------------------------------ icons

    static readonly Dictionary<StoryItem, Sprite> icons = new Dictionary<StoryItem, Sprite>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { icons.Clear(); inst = null; stage = null; pivot = null; cam = null; }

    /// <summary>A picture of the item's model for the inventory slot (made once).</summary>
    public static Sprite GetIcon(StoryItem item)
    {
        if (item == null) return null;
        if (icons.TryGetValue(item, out Sprite s) && s != null) return s;
        if (IsOpen) return null;   // the stage is busy - try again next refresh

        EnsureStage();
        ClearStage();
        float r = BuildCopy(item, pivot);
        const int size = 256;
        var tex = RenderTexture.GetTemporary(size, size, 24, RenderTextureFormat.ARGB32);
        bool wasEnabled = cam.enabled;
        cam.targetTexture = tex;
        cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
        pivot.rotation = Quaternion.Euler(item.inspectEuler);
        float dist = r / Mathf.Sin(Fov * 0.5f * Mathf.Deg2Rad) * 1.0f;
        cam.transform.SetPositionAndRotation(pivot.position - Vector3.forward * dist, Quaternion.identity);
        cam.nearClipPlane = Mathf.Max(0.005f, dist - r * 3f);
        cam.farClipPlane = dist + r * 3f;
        cam.Render();

        var prev = RenderTexture.active;
        RenderTexture.active = tex;
        var img = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = item.Title + " icon" };
        img.ReadPixels(new Rect(0, 0, size, size), 0, 0);
        img.Apply();
        RenderTexture.active = prev;
        cam.targetTexture = null;
        cam.enabled = wasEnabled;
        RenderTexture.ReleaseTemporary(tex);
        ClearStage();

        s = Sprite.Create(img, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        s.name = img.name;
        icons[item] = s;
        return s;
    }

    // ------------------------------------------------------------------ the stage (model copy + camera + light)

    static void EnsureStage()
    {
        if (stage != null) return;
        stage = new GameObject("Story Item Preview Stage").transform;
        stage.position = StagePos;
        pivot = new GameObject("Pivot").transform;
        pivot.SetParent(stage, false);

        cam = new GameObject("Preview Camera").AddComponent<Camera>();
        cam.transform.SetParent(stage, false);
        cam.fieldOfView = Fov;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = Color.black;
        cam.cullingMask = ~0;
        cam.depth = -100;
        cam.allowHDR = false;
        cam.enabled = false;

        // soft light from the front-left-top (the sun may be down)
        var key = new GameObject("Key Light").AddComponent<Light>();
        key.transform.SetParent(stage, false);
        key.transform.localPosition = new Vector3(-1.2f, 1.4f, -1.6f);
        key.type = LightType.Point; key.range = 6f; key.intensity = 3f; key.color = new Color(1f, 0.96f, 0.9f);
        var fill = new GameObject("Fill Light").AddComponent<Light>();
        fill.transform.SetParent(stage, false);
        fill.transform.localPosition = new Vector3(1.5f, 0.3f, -1.2f);
        fill.type = LightType.Point; fill.range = 6f; fill.intensity = 1.2f; fill.color = new Color(0.85f, 0.9f, 1f);
    }

    static void ClearStage()
    {
        if (pivot == null) return;
        for (int i = pivot.childCount - 1; i >= 0; i--)
        {
            GameObject g = pivot.GetChild(i).gameObject;
            g.SetActive(false);          // hidden now (Destroy waits for the end of the frame)
            g.transform.SetParent(null, false);
            Destroy(g);
        }
    }

    /// <summary>Copies the item's visible meshes under the pivot, centred on it. Returns the radius.</summary>
    static float BuildCopy(StoryItem item, Transform parent)
    {
        parent.rotation = Quaternion.identity;
        var holder = new GameObject("Copy").transform;
        holder.SetParent(parent, false);
        CopyMesh(item.transform, holder.gameObject);
        CopyChildren(item.transform, holder);

        var rs = holder.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return 0.2f;
        Bounds b = rs[0].bounds;
        foreach (Renderer r in rs) b.Encapsulate(r.bounds);
        holder.position -= b.center - parent.position;
        return Mathf.Max(0.02f, b.extents.magnitude);
    }

    static void CopyChildren(Transform src, Transform dst)
    {
        foreach (Transform c in src)
        {
            if (!c.gameObject.activeSelf || c.GetComponent<TMP_Text>() != null) continue;
            var go = new GameObject(c.name);
            go.transform.SetParent(dst, false);
            go.transform.localPosition = c.localPosition;
            go.transform.localRotation = c.localRotation;
            go.transform.localScale = c.localScale;
            CopyMesh(c, go);
            CopyChildren(c, go.transform);
        }
    }

    static void CopyMesh(Transform src, GameObject dst)
    {
        Mesh mesh = null; Material[] mats = null;
        if (src.TryGetComponent(out MeshRenderer mr) && mr.enabled && src.TryGetComponent(out MeshFilter mf) && mf.sharedMesh != null)
        { mesh = mf.sharedMesh; mats = mr.sharedMaterials; }
        else if (src.TryGetComponent(out SkinnedMeshRenderer sr) && sr.enabled && sr.sharedMesh != null)
        { mesh = new Mesh(); sr.BakeMesh(mesh); mats = sr.sharedMaterials; }
        if (mesh == null) return;
        dst.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = dst.AddComponent<MeshRenderer>();
        r.sharedMaterials = mats;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    // ------------------------------------------------------------------ UI

    void BuildOverlay(Canvas canvas)
    {
        if (overlay != null) Destroy(overlay);
        overlay = new GameObject("Story_Inspect", typeof(RectTransform), typeof(Image));
        var ort = (RectTransform)overlay.transform;
        ort.SetParent(canvas.transform, false);
        Stretch(ort, Vector2.zero, Vector2.one);
        overlay.GetComponent<Image>().color = new Color(0.03f, 0.03f, 0.035f, 0.98f);   // also blocks clicks to the inventory
        var own = overlay.AddComponent<Canvas>();   // drawn above every other HUD canvas
        own.overrideSorting = true;
        own.sortingOrder = 500;
        overlay.AddComponent<GraphicRaycaster>();

        var v = new GameObject("View", typeof(RectTransform), typeof(RawImage));
        v.transform.SetParent(ort, false);
        Stretch((RectTransform)v.transform, new Vector2(0.05f, 0.08f), new Vector2(0.62f, 0.92f));
        view = v.GetComponent<RawImage>();

        // the tag (MISSING PAGE / STORY ITEM) sits on its own line above the title; long titles shrink to fit
        // their box instead of growing up over the tag
        title = Text(ort, "Title", 54, FontStyles.Bold, new Vector2(0.65f, 0.73f), new Vector2(0.96f, 0.865f));
        title.alignment = TextAlignmentOptions.BottomLeft;
        title.enableAutoSizing = true;
        title.fontSizeMin = 24f; title.fontSizeMax = 54f;
        title.overflowMode = TextOverflowModes.Ellipsis;
        body = Text(ort, "Body", 28, FontStyles.Normal, new Vector2(0.65f, 0.18f), new Vector2(0.96f, 0.71f));
        body.alignment = TextAlignmentOptions.TopLeft;
        body.color = new Color(0.86f, 0.84f, 0.8f);
        body.enableAutoSizing = true;   // long notes shrink to fit instead of running off the screen
        body.fontSizeMin = 16f; body.fontSizeMax = 28f;
        hint = Text(ort, "Hint", 22, FontStyles.Normal, new Vector2(0.65f, 0.06f), new Vector2(0.96f, 0.15f));
        hint.enableAutoSizing = true;
        hint.fontSizeMin = 14f; hint.fontSizeMax = 22f;
        hint.alignment = TextAlignmentOptions.BottomLeft;
        hint.color = new Color(1f, 1f, 1f, 0.55f);
        tag = Text(ort, "Tag", 24, FontStyles.Bold, new Vector2(0.65f, 0.875f), new Vector2(0.96f, 0.915f));
        tag.text = "STORY ITEM";
        tag.alignment = TextAlignmentOptions.BottomLeft;
        tag.color = new Color(0.95f, 0.75f, 0.35f);

        var close = new GameObject("Close_Button", typeof(RectTransform), typeof(Image), typeof(Button));
        var crt = (RectTransform)close.transform;
        crt.SetParent(ort, false);
        crt.anchorMin = crt.anchorMax = crt.pivot = new Vector2(1f, 1f);
        crt.anchoredPosition = new Vector2(-36f, -32f);
        crt.sizeDelta = new Vector2(260f, 48f);
        close.GetComponent<Image>().color = new Color32(80, 80, 80, 255);
        closeLabel = Text(crt, "Text", 22, FontStyles.Normal, Vector2.zero, Vector2.one);
        closeLabel.text = "Close  (Esc)"; closeLabel.alignment = TextAlignmentOptions.Center;
        closeLabel.enableAutoSizing = true; closeLabel.fontSizeMin = 14f; closeLabel.fontSizeMax = 22f;
        closeLabel.margin = new Vector4(8f, 0f, 8f, 0f);
        close.GetComponent<Button>().onClick.AddListener(CloseOrBack);
        overlay.SetActive(false);
    }

    static TextMeshProUGUI Text(Transform parent, string name, float size, FontStyles style, Vector2 min, Vector2 max)
    {
        var t = new GameObject(name, typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
        t.transform.SetParent(parent, false);
        Stretch(t.rectTransform, min, max);
        t.fontSize = size; t.fontStyle = style; t.color = Color.white; t.raycastTarget = false;
        t.textWrappingMode = TextWrappingModes.Normal;
        return t;
    }

    static void Stretch(RectTransform r, Vector2 min, Vector2 max)
    {
        r.anchorMin = min; r.anchorMax = max; r.offsetMin = r.offsetMax = Vector2.zero; r.pivot = new Vector2(0.5f, 0.5f);
    }
}

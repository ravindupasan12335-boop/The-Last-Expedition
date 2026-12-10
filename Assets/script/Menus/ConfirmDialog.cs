using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// "Are you sure...?" window for the menus (New Game / Quit on the main menu, Main Menu / Quit on the pause menu,
/// overwriting a save). A dark veil over everything, a panel in the menu's colours, the question, and YES / NO
/// buttons with the burnt paper hover. Esc = No, Enter = Yes. Clicks behind it are blocked while it is open.
/// </summary>
public class ConfirmDialog : MonoBehaviour
{
    /// <summary>True while a confirm window is open (menus ignore their own Esc then).</summary>
    public static bool IsOpen => open != null;
    static ConfirmDialog open;
    static int closedFrame = -10;
    /// <summary>True on the frame a window closed (so the Esc that closed it doesn't also close the menu).</summary>
    public static bool JustClosed => Time.frameCount - closedFrame <= 1;

    Action onYes, onNo;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { open = null; closedFrame = -10; }

    /// <summary>
    /// Shows the window over everything. <paramref name="anyUnderCanvas"/>: the menu asking (not needed, kept for
    /// callers). <paramref name="font"/>: the menu's font (null = the menu theme's).
    /// </summary>
    public static ConfirmDialog Show(Transform anyUnderCanvas, string question, string detail, string yes, Action onYes,
                                     Action onNo = null, TMP_FontAsset font = null)
    {
        if (open != null) open.Close(false);
        MenuUI.EnsureEventSystem();

        // its own top-level canvas over everything (its own scaler: same size whatever menu asked)
        var go = new GameObject("Confirm Dialog", typeof(RectTransform));
        var canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 32000;
        var scaler = go.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;
        go.AddComponent<GraphicRaycaster>();
        var rt = (RectTransform)go.transform;
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;

        var d = go.AddComponent<ConfirmDialog>();
        d.onYes = onYes; d.onNo = onNo;
        MenuTheme th = MenuTheme.Current;
        if (font == null) font = th != null ? th.Font : TMP_Settings.defaultFontAsset;

        var veil = MenuUI.Image("Veil", go.transform, new Color(0f, 0f, 0f, 0.62f), true);
        MenuUI.Stretch(veil.rectTransform);

        // a thin orange frame behind a solid black panel (an Outline effect would copy the whole panel in orange
        // behind it and tint it brown through any transparency)
        Vector2 size = new Vector2(820f, string.IsNullOrEmpty(detail) ? 300f : 350f);
        var frame = MenuUI.Image("Frame", go.transform, new Color(0.91f, 0.62f, 0.25f, 0.55f));
        frame.rectTransform.anchorMin = frame.rectTransform.anchorMax = frame.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        frame.rectTransform.sizeDelta = size + new Vector2(4f, 4f);
        var panel = MenuUI.Image("Panel", go.transform, new Color(0.012f, 0.012f, 0.012f, 1f), true);
        var pr = panel.rectTransform;
        pr.anchorMin = pr.anchorMax = pr.pivot = new Vector2(0.5f, 0.5f);
        pr.sizeDelta = size;

        var line = MenuUI.Image("Line", pr, new Color(0.91f, 0.62f, 0.25f, 0.8f));
        line.rectTransform.anchorMin = new Vector2(0.5f, 1f); line.rectTransform.anchorMax = new Vector2(0.5f, 1f);
        line.rectTransform.pivot = new Vector2(0.5f, 1f);
        line.rectTransform.sizeDelta = new Vector2(120f, 3f);
        line.rectTransform.anchoredPosition = new Vector2(0f, -34f);

        var q = MenuUI.Text(pr, question, 40f, new Color(0.95f, 0.93f, 0.88f, 1f), TextAlignmentOptions.Center);
        q.font = font; q.characterSpacing = 3f;
        q.textWrappingMode = TextWrappingModes.Normal;
        q.rectTransform.anchorMin = new Vector2(0f, 1f); q.rectTransform.anchorMax = new Vector2(1f, 1f);
        q.rectTransform.pivot = new Vector2(0.5f, 1f);
        q.rectTransform.sizeDelta = new Vector2(-80f, 110f);
        q.rectTransform.anchoredPosition = new Vector2(0f, -52f);

        if (!string.IsNullOrEmpty(detail))
        {
            var dt = MenuUI.Text(pr, detail, 24f, new Color(0.7f, 0.67f, 0.62f, 1f), TextAlignmentOptions.Center);
            dt.font = font;
            dt.textWrappingMode = TextWrappingModes.Normal;
            dt.rectTransform.anchorMin = new Vector2(0f, 1f); dt.rectTransform.anchorMax = new Vector2(1f, 1f);
            dt.rectTransform.pivot = new Vector2(0.5f, 1f);
            dt.rectTransform.sizeDelta = new Vector2(-80f, 60f);
            dt.rectTransform.anchoredPosition = new Vector2(0f, -160f);
        }

        Button yesB = d.MakeButton(pr, string.IsNullOrEmpty(yes) ? "YES" : yes, font, new Vector2(-170f, 70f), () => d.Close(true));
        d.MakeButton(pr, "NO", font, new Vector2(170f, 70f), () => d.Close(false));
        open = d;
        MenuSound.Click();
        return d;
    }

    Button MakeButton(RectTransform parent, string label, TMP_FontAsset font, Vector2 pos, Action click)
    {
        var r = MenuUI.Rect(label, parent);
        r.anchorMin = r.anchorMax = new Vector2(0.5f, 0f);
        r.pivot = new Vector2(0.5f, 0.5f);
        r.sizeDelta = new Vector2(300f, 76f);
        r.anchoredPosition = pos;
        var hit = r.gameObject.AddComponent<Image>();
        hit.color = new Color(1f, 1f, 1f, 0f);
        var b = r.gameObject.AddComponent<Button>();
        b.transition = Selectable.Transition.None;
        b.onClick.AddListener(() => click());
        var t = MenuUI.Text(r, label, 34f, new Color(0.95f, 0.93f, 0.88f, 1f), TextAlignmentOptions.Center);
        t.font = font; t.characterSpacing = 6f;
        MenuUI.Stretch(t.rectTransform);
        BurntPaperHover.Add(r.gameObject, t);
        return b;
    }

    void Update()
    {
        if (GameInput.GetKeyDown(KeyCode.Escape)) Close(false);
        else if (GameInput.GetKeyDown(KeyCode.Return) || GameInput.GetKeyDown(KeyCode.KeypadEnter)) Close(true);
    }

    void Close(bool yes)
    {
        if (open == this) open = null;
        closedFrame = Time.frameCount;
        Action a = yes ? onYes : onNo;
        onYes = onNo = null;
        Destroy(gameObject);
        MenuSound.Click();
        a?.Invoke();
    }

    void OnDestroy() { if (open == this) open = null; }
}

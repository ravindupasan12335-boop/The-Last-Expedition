using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Backspace: hide / show the whole HUD (bars, hotbar, crosshair, quest panels, hints, interact outline); optional
/// black cinema bars (Letterbox, off by default), for a clean cinematic look while still playing. Subtitles and story messages still show.
/// Added by itself to any scene with a player (like the pause menu). Settings on the "Cinematic Mode" object in Play.
/// </summary>
public class CinematicMode : MonoBehaviour
{
    [Tooltip("Key that hides / shows the HUD.")]
    public KeyCode toggleKey = KeyCode.Backspace;
    [Tooltip("Black bars at the top and bottom while the HUD is hidden.")]
    public bool letterbox = false;
    [Tooltip("Picture shape inside the bars (2.39 = cinema widescreen).")]
    [Range(1.8f, 3f)] public float aspect = 2.39f;
    [Tooltip("Seconds for the bars to slide in / out.")]
    [Min(0f)] public float slideSeconds = 0.6f;

    public static bool On => MenuHud.CinematicHidden;

    static bool hooked;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { hooked = false; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Init()
    {
        if (!hooked) { hooked = true; SceneManager.sceneLoaded += (s, m) => AddIfNeeded(); }
        AddIfNeeded();
    }

    static void AddIfNeeded()
    {
        MenuHud.CinematicHidden = false;   // a new scene starts with the HUD showing
        if (FindAnyObjectByType<CinematicMode>() != null) return;
        if (FindAnyObjectByType<MainMenu>() != null) return;
        if (FindAnyObjectByType<Cube_Player_Movement>() == null) return;
        new GameObject("Cinematic Mode").AddComponent<CinematicMode>();
    }

    RectTransform top, bottom;
    float shown;   // 0 = no bars, 1 = full bars

    void Awake()
    {
        var c = new GameObject("Cinema Bars", typeof(RectTransform)).AddComponent<Canvas>();
        c.transform.SetParent(transform, false);
        c.renderMode = RenderMode.ScreenSpaceOverlay;
        c.sortingOrder = 440;   // over the game, under story messages / subtitles (450+) and menus
        top = Bar("Top", c.transform, 1f);
        bottom = Bar("Bottom", c.transform, 0f);
        Apply();
    }

    static RectTransform Bar(string name, Transform parent, float edge)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var img = go.AddComponent<Image>();
        img.color = Color.black; img.raycastTarget = false;
        var r = img.rectTransform;
        r.anchorMin = new Vector2(0f, edge); r.anchorMax = new Vector2(1f, edge);
        r.pivot = new Vector2(0.5f, edge);
        r.anchoredPosition = Vector2.zero;
        return r;
    }

    void Update()
    {
        bool canToggle = !InventoryUI.AnyOpen && !PauseMenu.IsPaused && !WakeUpIntro.Playing && Time.timeScale > 0f;
        if (canToggle && GameInput.GetKeyDown(toggleKey))
            MenuHud.CinematicHidden = !MenuHud.CinematicHidden;
        if (SurvivalStats.Instance != null && SurvivalStats.Instance.IsDead) MenuHud.CinematicHidden = false;   // death screen needs the UI

        float want = MenuHud.CinematicHidden && letterbox ? 1f : 0f;
        shown = slideSeconds <= 0f ? want : Mathf.MoveTowards(shown, want, Time.unscaledDeltaTime / slideSeconds);
        Apply();
    }

    void Apply()
    {
        if (top == null) return;
        float screenAspect = (float)Screen.width / Mathf.Max(1, Screen.height);
        // height of each bar so the picture between them has the cinema shape
        float barShare = screenAspect >= aspect ? 0f : (1f - screenAspect / aspect) * 0.5f;
        float h = barShare * Screen.height * Mathf.SmoothStep(0f, 1f, shown);
        var canvas = top.GetComponentInParent<Canvas>();
        float scale = canvas != null && canvas.scaleFactor > 0f ? canvas.scaleFactor : 1f;
        top.sizeDelta = bottom.sizeDelta = new Vector2(0f, h / scale);
        bool vis = h > 0.5f;
        if (top.gameObject.activeSelf != vis) { top.gameObject.SetActive(vis); bottom.gameObject.SetActive(vis); }
    }

    void OnDestroy() { MenuHud.CinematicHidden = false; }
}

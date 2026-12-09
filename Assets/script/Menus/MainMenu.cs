using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.Video;

/// <summary>
/// The game's main menu: Continue / New Game / Settings / Quit over a slowly moving picture of the island.
/// Lives in the MainMenu scene (Tools > The Last Expedition > Menus > Create Main Menu Scene).
/// Look (title, fonts, colours, background, music) comes from Resources/MenuTheme.
/// </summary>
public class MainMenu : MonoBehaviour
{
    [Tooltip("Scene that New Game / Continue loads.")]
    public string gameScene = "MAP_Udula";
    [Tooltip("Optional: overrides Resources/MenuTheme.")]
    public MenuTheme theme;

    [Header("Saving")]
    [Min(0f), Tooltip("Minutes of play between auto-saves (0 = no auto-save; then only shelter saves). RESUME appears once a save exists.")]
    public float autoSaveMinutes = 5f;

    [Header("New Game Cutscene")]
    [Tooltip("Video(s) played in order after NEW GAME is clicked, before the map starts. Leave empty for no cutscene. Continue never plays it.")]
    public VideoClip[] newGameCutscene;
    [Tooltip("Player can skip the cutscene by holding Space / Enter / left mouse.")]
    public bool cutsceneSkippable = true;
    [Min(0.2f), Tooltip("Seconds the player must hold Space / Enter / left mouse to skip.")]
    public float cutsceneHoldToSkip = 1.5f;
    [Range(0f, 1f), Tooltip("Cutscene sound volume (also scaled by the Master volume setting).")]
    public float cutsceneVolume = 1f;

    Canvas canvas;
    RawImage background;
    RectTransform menuPanel, titleBlock;
    CanvasGroup menuGroup;
    GameObject settings;   // the open settings window (Nandun's designed one, or the built-in SettingsPanel)
    AudioSource music;
    float t, intro;
    bool loading;
    GameObject designedMenu;   // Resources/UI/MainMenuCanvas (Nandun's menu); null = the built-in one

    MenuTheme Th => theme != null ? theme : MenuTheme.Current;

    void Start()
    {
        Time.timeScale = 1f;
        AudioListener.pause = false;
        InventoryUI.OtherMenuOpen = false;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        GameSettings.Apply();
        SaveSystem.AutoSaveMinutes = autoSaveMinutes;

        canvas = MenuUI.Canvas("Main Menu Canvas", 100, transform);   // settings + loading cover go here
        if (!UseDesignedMenu()) Build();

        if (Th.menuMusic != null)
        {
            music = gameObject.AddComponent<AudioSource>();
            music.clip = Th.menuMusic;
            music.loop = true;
            music.volume = 0f;
            music.Play();
        }
    }

    void Build()
    {
        var th = Th;
        var root = (RectTransform)canvas.transform;

        // Background picture (slow drift) + darkening + left-side gradient for the buttons.
        var bgFrame = MenuUI.Rect("Background", root);
        MenuUI.Stretch(bgFrame);
        var black = bgFrame.gameObject.AddComponent<Image>();
        black.color = new Color(0.04f, 0.05f, 0.05f, 1f);
        background = MenuUI.Rect("Picture", bgFrame).gameObject.AddComponent<RawImage>();
        background.raycastTarget = false;
        MenuUI.Stretch(background.rectTransform);
        if (th.background != null) background.texture = th.background;
        else background.color = new Color(0.1f, 0.13f, 0.11f, 1f);
        var fit = background.gameObject.AddComponent<AspectRatioFitter>();
        fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
        fit.aspectRatio = th.background != null ? (float)th.background.width / th.background.height : 16f / 9f;

        var darken = MenuUI.Image("Darken", root, new Color(0, 0, 0, th.backgroundDarken));
        MenuUI.Stretch(darken.rectTransform);
        var grad = MenuUI.Rect("Left Shade", root).gameObject.AddComponent<RawImage>();
        grad.texture = Gradient();
        grad.raycastTarget = false;
        grad.rectTransform.anchorMin = Vector2.zero; grad.rectTransform.anchorMax = new Vector2(0.62f, 1);
        grad.rectTransform.offsetMin = grad.rectTransform.offsetMax = Vector2.zero;

        // Title
        titleBlock = MenuUI.Rect("Title", root);
        titleBlock.anchorMin = new Vector2(0, 1); titleBlock.anchorMax = new Vector2(1, 1); titleBlock.pivot = new Vector2(0, 1);
        titleBlock.anchoredPosition = new Vector2(130, -150); titleBlock.sizeDelta = new Vector2(-260, 220);
        var title = MenuUI.Text(titleBlock, th.title, th.titleSize, th.textColor, TextAlignmentOptions.TopLeft, th.TitleFont);
        MenuUI.Stretch(title.rectTransform);
        title.characterSpacing = 10;
        title.fontStyle = FontStyles.Bold;
        var titleShadow = title.gameObject.AddComponent<Shadow>();
        titleShadow.effectColor = new Color(0, 0, 0, 0.6f);
        titleShadow.effectDistance = new Vector2(3, -3);
        var line = MenuUI.Image("Line", titleBlock, th.accentColor);
        line.rectTransform.anchorMin = line.rectTransform.anchorMax = new Vector2(0, 1);
        line.rectTransform.pivot = new Vector2(0, 1);
        line.rectTransform.anchoredPosition = new Vector2(4, -th.titleSize * 1.15f);
        line.rectTransform.sizeDelta = new Vector2(120, 4);
        var sub = MenuUI.Text(titleBlock, th.subtitle, 26, th.dimTextColor, TextAlignmentOptions.TopLeft);
        sub.rectTransform.anchorMin = new Vector2(0, 1); sub.rectTransform.anchorMax = new Vector2(1, 1);
        sub.rectTransform.pivot = new Vector2(0, 1);
        sub.rectTransform.anchoredPosition = new Vector2(4, -th.titleSize * 1.15f - 22); sub.rectTransform.sizeDelta = new Vector2(0, 40);
        sub.characterSpacing = 6;

        // Buttons
        menuPanel = MenuUI.Rect("Menu", root);
        menuPanel.anchorMin = menuPanel.anchorMax = new Vector2(0, 0); menuPanel.pivot = new Vector2(0, 0);
        menuPanel.anchoredPosition = new Vector2(104, 150); menuPanel.sizeDelta = new Vector2(620, 420);
        menuGroup = menuPanel.gameObject.AddComponent<CanvasGroup>();
        var col = MenuUI.Column(menuPanel, 2);
        col.childAlignment = TextAnchor.LowerLeft;

        if (SaveSystem.HasSave(gameScene))
            MenuUI.MenuButton(menuPanel, "CONTINUE", () => Play(true), 44);
        MenuUI.MenuButton(menuPanel, "NEW GAME", () => Play(false), 44);
        MenuUI.MenuButton(menuPanel, "SETTINGS", OpenSettings, 44);
        MenuUI.MenuButton(menuPanel, "QUIT", Quit, 44);

        var ver = MenuUI.Text(root, "v" + Application.version, 18, th.dimTextColor, TextAlignmentOptions.BottomRight);
        ver.rectTransform.anchorMin = ver.rectTransform.anchorMax = ver.rectTransform.pivot = new Vector2(1, 0);
        ver.rectTransform.anchoredPosition = new Vector2(-30, 24); ver.rectTransform.sizeDelta = new Vector2(400, 30);
    }

    /// <summary>Uses the designed menu (Resources/UI/MainMenuCanvas) if it is there; wires its buttons.</summary>
    bool UseDesignedMenu()
    {
        var prefab = Resources.Load<GameObject>("UI/MainMenuCanvas");
        if (prefab == null) return false;
        designedMenu = Instantiate(prefab, transform);
        designedMenu.name = "MainMenuCanvas";
        bool hasSave = SaveSystem.HasSave(gameScene);
        Wire("Resume", () => Play(true), hasSave);    // = Continue (last save)
        if (!hasSave) HideResume();                    // no save yet: no Resume button at all
        Wire("NewGame", () => Play(false), true);
        Wire("Settings", OpenSettings, true);
        Wire("Quit", Quit, true);
        return true;
    }

    void Wire(string name, UnityEngine.Events.UnityAction action, bool enabled)
    {
        foreach (var b in designedMenu.GetComponentsInChildren<Button>(true))
        {
            if (b.name != name) continue;
            b.onClick.RemoveAllListeners();
            b.onClick.AddListener(action);
            b.interactable = enabled;
            if (!enabled)
                foreach (var g in b.GetComponentsInChildren<Graphic>(true))
                    g.color = new Color(g.color.r, g.color.g, g.color.b, g.color.a * 0.35f);
            return;
        }
        Debug.LogWarning("Main Menu: no '" + name + "' button in Resources/UI/MainMenuCanvas.");
    }

    /// <summary>Hides the designed menu's Resume button and moves the buttons below it up, so there is no gap.</summary>
    void HideResume()
    {
        RectTransform resume = null;
        foreach (var b in designedMenu.GetComponentsInChildren<Button>(true))
            if (b.name == "Resume") resume = (RectTransform)b.transform;
        if (resume == null) return;
        var parent = resume.parent;
        // Buttons are placed by hand (no layout group): shift every sibling button below Resume up by one slot.
        RectTransform next = null;
        foreach (Transform c in parent)
        {
            var r = c as RectTransform;
            if (r == null || r == resume || c.GetComponent<Button>() == null) continue;
            if (r.anchoredPosition.y < resume.anchoredPosition.y && (next == null || r.anchoredPosition.y > next.anchoredPosition.y)) next = r;
        }
        if (next != null)
        {
            float step = resume.anchoredPosition.y - next.anchoredPosition.y;
            foreach (Transform c in parent)
            {
                var r = c as RectTransform;
                if (r == null || r == resume || c.GetComponent<Button>() == null) continue;
                if (r.anchoredPosition.y < resume.anchoredPosition.y) r.anchoredPosition += new Vector2(0, step);
            }
        }
        resume.gameObject.SetActive(false);
    }

    static Texture2D Gradient()
    {
        var tex = new Texture2D(64, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int x = 0; x < 64; x++)
        {
            float a = Mathf.Pow(1f - x / 63f, 1.6f) * 0.78f;
            tex.SetPixel(x, 0, new Color(0.02f, 0.03f, 0.03f, a));
        }
        tex.Apply();
        return tex;
    }

    void Update()
    {
        float dt = Time.unscaledDeltaTime;
        t += dt;
        intro = Mathf.MoveTowards(intro, 1f, dt * 0.8f);
        float e = 1f - Mathf.Pow(1f - intro, 3f);

        // Background: slow zoom + drift.
        if (background != null)
        {
            float m = Th.backgroundMotion;
            float s = 1f + m * (0.6f + 0.4f * Mathf.Sin(t * 0.05f));
            background.rectTransform.localScale = new Vector3(s, s, 1f);
            background.rectTransform.anchoredPosition = new Vector2(Mathf.Sin(t * 0.031f), Mathf.Cos(t * 0.023f)) * 900f * m;
        }
        if (menuGroup != null) menuGroup.alpha = settings == null ? e : 0f;
        if (titleBlock != null) titleBlock.anchoredPosition = new Vector2(130 - 40 * (1 - e), -150);
        if (music != null && !loading) music.volume = Mathf.MoveTowards(music.volume, Th.menuMusicVolume * GameSettings.MasterVolume, dt * 0.3f);

        if (settings != null && GameInput.GetKeyDown(KeyCode.Escape)) CloseSettings();
    }

    void OpenSettings()
    {
        if (settings != null) return;
        ShowMenu(false);
        settings = DesignedSettings.Open(transform, 101, CloseSettings);
        if (settings == null) settings = SettingsPanel.Create(canvas.transform, CloseSettings).gameObject;
    }

    void CloseSettings()
    {
        if (settings == null) return;
        Destroy(settings);
        settings = null;
        PlayerPrefs.Save();
        ShowMenu(true);
    }

    void ShowMenu(bool on)
    {
        if (menuPanel != null) menuPanel.gameObject.SetActive(on);
        if (titleBlock != null) titleBlock.gameObject.SetActive(on);
        if (designedMenu != null)
            foreach (Transform c in designedMenu.transform)
                if (c.name == "MenuContainer" || c.name == "Logo" || c.name == "Glow") c.gameObject.SetActive(on);
    }

    void Play(bool continueSave)
    {
        if (loading) return;
        if (!Application.CanStreamedLevelBeLoaded(gameScene))
        {
            Debug.LogError($"Main Menu: scene '{gameScene}' is not in File > Build Profiles (scene list).");
            return;
        }
        loading = true;
        if (continueSave) StartCoroutine(Load(true));
        else GameLoader.NewGame(gameScene, newGameCutscene, cutsceneSkippable, cutsceneVolume, cutsceneHoldToSkip);   // loading screen -> map -> cutscene
    }

    IEnumerator Load(bool continueSave)   // Continue only; New Game uses GameLoader
    {
        // Loading screen: plain black, small white "LOADING  42%" and a thin white bar, bottom-right.
        const float barWidth = 180f;
        var cover = MenuUI.Image("Loading", canvas.transform, new Color(0, 0, 0, 0f), true);
        MenuUI.Stretch(cover.rectTransform);
        var label = MenuUI.Text(cover.transform, "LOADING", 16, Color.white, TextAlignmentOptions.BottomRight);
        label.rectTransform.anchorMin = label.rectTransform.anchorMax = label.rectTransform.pivot = new Vector2(1, 0);
        label.rectTransform.anchoredPosition = new Vector2(-60, 58); label.rectTransform.sizeDelta = new Vector2(400, 26);
        label.characterSpacing = 8;
        var track = MenuUI.Image("Bar Track", cover.transform, new Color(1, 1, 1, 0f));
        track.rectTransform.anchorMin = track.rectTransform.anchorMax = track.rectTransform.pivot = new Vector2(1, 0);
        track.rectTransform.anchoredPosition = new Vector2(-60, 48); track.rectTransform.sizeDelta = new Vector2(barWidth, 2);
        var bar = MenuUI.Image("Bar", track.transform, new Color(1, 1, 1, 0f));
        bar.rectTransform.anchorMin = bar.rectTransform.anchorMax = bar.rectTransform.pivot = new Vector2(0, 0.5f);
        bar.rectTransform.anchoredPosition = Vector2.zero; bar.rectTransform.sizeDelta = new Vector2(0, 2);

        void ShowLoading(float a)
        {
            label.alpha = a;
            track.color = new Color(1, 1, 1, a * 0.25f);
            bar.color = new Color(1, 1, 1, a);
        }

        for (float a = 0; a < 1f; a += Time.unscaledDeltaTime * 3f)
        {
            cover.color = new Color(0, 0, 0, a);
            ShowLoading(a);
            if (music != null) music.volume *= 0.9f;
            yield return null;
        }
        cover.color = Color.black;
        ShowLoading(1f);

        yield return null;   // let the loading screen draw before the (blocking) save load
        SaveSystem.LoadScene(gameScene);
    }

    static void Quit() => UIAudio.AfterQuitSound(QuitNow);   // the quit sound plays out first

    static void QuitNow()
    {
        PlayerPrefs.Save();
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}

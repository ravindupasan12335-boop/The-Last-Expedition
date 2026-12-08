using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Esc in game: pauses and shows Resume / Settings / Load Last Save / Main Menu / Quit.
/// Added by itself to every scene that has a player. Esc still closes other menus first
/// (backpack, crafting, notes...); the pause menu only opens when nothing else is open.
/// </summary>
public class PauseMenu : MonoBehaviour
{
    public const string MainMenuScene = "MainMenu";

    public static bool IsPaused { get; private set; }

    Canvas canvas;
    CanvasGroup group;
    RectTransform mainPanel;
    SettingsPanel settings;
    bool blockedLastFrame;
    CursorLockMode cursorBefore;
    bool cursorVisibleBefore, setOtherMenu;
    float fade;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { IsPaused = false; hooked = false; }

    static bool hooked;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Init()
    {
        if (!hooked) { hooked = true; SceneManager.sceneLoaded += (s, m) => AddIfNeeded(); }
        AddIfNeeded();
    }

    static void AddIfNeeded()
    {
        if (FindAnyObjectByType<PauseMenu>() != null) return;
        if (FindAnyObjectByType<MainMenu>() != null) return;
        if (FindAnyObjectByType<Cube_Player_Movement>() == null) return;
        new GameObject("Pause Menu").AddComponent<PauseMenu>();
    }

    void Awake()
    {
        canvas = MenuUI.Canvas("Pause Canvas", 30000, transform);
        group = canvas.gameObject.AddComponent<CanvasGroup>();
        Build();
        canvas.gameObject.SetActive(false);
    }

    void Build()
    {
        var th = MenuTheme.Current;
        var root = (RectTransform)canvas.transform;
        var dim = MenuUI.Image("Dim", root, th.pauseDim, true);
        MenuUI.Stretch(dim.rectTransform);

        mainPanel = MenuUI.Rect("Pause", root);
        mainPanel.anchorMin = new Vector2(0, 0); mainPanel.anchorMax = new Vector2(0, 1); mainPanel.pivot = new Vector2(0, 0.5f);
        mainPanel.sizeDelta = new Vector2(620, 0);
        var bg = mainPanel.gameObject.AddComponent<Image>();
        bg.color = th.panelColor;
        var line = MenuUI.Image("Edge", mainPanel, th.accentColor);
        line.rectTransform.anchorMin = new Vector2(1, 0); line.rectTransform.anchorMax = new Vector2(1, 1);
        line.rectTransform.pivot = new Vector2(1, 0.5f); line.rectTransform.sizeDelta = new Vector2(3, 0);

        var title = MenuUI.Text(mainPanel, "PAUSED", 64, th.textColor, TextAlignmentOptions_TopLeft(), th.TitleFont);
        var tr = title.rectTransform;
        tr.anchorMin = new Vector2(0, 1); tr.anchorMax = new Vector2(1, 1); tr.pivot = new Vector2(0, 1);
        tr.anchoredPosition = new Vector2(80, -150); tr.sizeDelta = new Vector2(-120, 90);
        title.characterSpacing = 12;
        var sub = MenuUI.Text(mainPanel, th.title, 22, th.dimTextColor, TextAlignmentOptions_TopLeft());
        var sr = sub.rectTransform;
        sr.anchorMin = new Vector2(0, 1); sr.anchorMax = new Vector2(1, 1); sr.pivot = new Vector2(0, 1);
        sr.anchoredPosition = new Vector2(84, -240); sr.sizeDelta = new Vector2(-120, 30);
        sub.characterSpacing = 8;

        var list = MenuUI.Rect("Buttons", mainPanel);
        list.anchorMin = new Vector2(0, 0.5f); list.anchorMax = new Vector2(1, 0.5f); list.pivot = new Vector2(0, 0.5f);
        list.anchoredPosition = new Vector2(54, -40); list.sizeDelta = new Vector2(-90, 440);
        MenuUI.Column(list, 4);
        MenuUI.MenuButton(list, "RESUME", Resume);
        MenuUI.MenuButton(list, "SETTINGS", OpenSettings);
        MenuUI.MenuButton(list, "LOAD LAST SAVE", () =>
        {
            if (!SaveSystem.HasSave()) { BuildingPlacer.ShowMessage("No saved game yet: save in a shelter"); return; }
            Resume();
            SaveSystem.Load();
        });
        if (Application.CanStreamedLevelBeLoaded(MainMenuScene))
            MenuUI.MenuButton(list, "MAIN MENU", () => { Resume(); SceneManager.LoadScene(MainMenuScene); });
        MenuUI.MenuButton(list, "QUIT GAME", Quit);

        var help = MenuUI.Text(mainPanel, "Esc  resume       F3  FPS", 18, th.dimTextColor, TMPro.TextAlignmentOptions.BottomLeft);
        var hr = help.rectTransform;
        hr.anchorMin = new Vector2(0, 0); hr.anchorMax = new Vector2(1, 0); hr.pivot = new Vector2(0, 0);
        hr.anchoredPosition = new Vector2(84, 60); hr.sizeDelta = new Vector2(-120, 30);
    }

    static TMPro.TextAlignmentOptions TextAlignmentOptions_TopLeft() => TMPro.TextAlignmentOptions.TopLeft;

    bool OtherMenuBlocking()
    {
        if (MenuHud.AnyOpen && !(IsPaused && setOtherMenu)) return true;
        if (StoryItemInspector.IsOpen) return true;
        if (PlayerDeathScreen.Showing) return true;
        if (GameLoader.Busy || CutscenePlayer.IsPlaying || GameEnding.Playing) return true;
        if (BuildingPlacer.Instance != null && BuildingPlacer.Instance.IsPlacing) return true;
        return false;
    }

    void Update()
    {
        if (GameInput.GetKeyDown(KeyCode.Escape))
        {
            if (IsPaused)
            {
                if (settings != null) CloseSettings();
                else Resume();
            }
            else if (!blockedLastFrame && !OtherMenuBlocking() && !WatchingVideo())
                Pause();
        }

        if (IsPaused)
        {
            // Keep the game stopped and the mouse free even if something else touches them.
            Time.timeScale = 0f;
            if (Cursor.lockState != CursorLockMode.None) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
            fade = Mathf.MoveTowards(fade, 1f, Time.unscaledDeltaTime * 6f);
            group.alpha = fade;
            mainPanel.anchoredPosition = new Vector2(-60f * (1f - fade) * (1f - fade), 0f);
        }
    }

    void LateUpdate()
    {
        blockedLastFrame = !IsPaused && OtherMenuBlocking();
    }

    static bool WatchingVideo()
    {
        foreach (var v in FindObjectsByType<VideoCameraObject>())
            if (v != null && v.Watching) return true;
        return false;
    }

    public void Pause()
    {
        if (IsPaused) return;
        IsPaused = true;
        cursorBefore = Cursor.lockState;
        cursorVisibleBefore = Cursor.visible;
        if (!InventoryUI.OtherMenuOpen) { InventoryUI.OtherMenuOpen = true; setOtherMenu = true; }
        MenuHud.Opened(this);
        Time.timeScale = 0f;
        AudioListener.pause = true;
        fade = 0f;
        group.alpha = 0f;
        canvas.gameObject.SetActive(true);
        mainPanel.gameObject.SetActive(true);
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    public void Resume()
    {
        if (!IsPaused) return;
        CloseSettings();
        IsPaused = false;
        Time.timeScale = 1f;
        AudioListener.pause = false;
        if (setOtherMenu) { InventoryUI.OtherMenuOpen = false; setOtherMenu = false; }
        MenuHud.Closed(this);
        canvas.gameObject.SetActive(false);
        Cursor.lockState = cursorBefore == CursorLockMode.None ? CursorLockMode.Locked : cursorBefore;
        Cursor.visible = cursorBefore == CursorLockMode.None ? false : cursorVisibleBefore;
        StartCoroutine(SkipEscapeOneFrame());
    }

    IEnumerator SkipEscapeOneFrame()
    {
        blockedLastFrame = true;
        yield return null;
    }

    void OpenSettings()
    {
        mainPanel.gameObject.SetActive(false);
        settings = SettingsPanel.Create(canvas.transform, CloseSettings);
    }

    void CloseSettings()
    {
        if (settings == null) return;
        Destroy(settings.gameObject);
        settings = null;
        PlayerPrefs.Save();
        mainPanel.gameObject.SetActive(true);
    }

    static void Quit()
    {
        PlayerPrefs.Save();
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    void OnDestroy()
    {
        if (IsPaused)
        {
            IsPaused = false;
            Time.timeScale = 1f;
            AudioListener.pause = false;
            if (setOtherMenu) InventoryUI.OtherMenuOpen = false;
            MenuHud.Closed(this);
        }
    }
}

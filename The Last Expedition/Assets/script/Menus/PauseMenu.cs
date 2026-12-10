using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Esc in game: pauses and shows Resume / Settings / Load Last Save / Main Menu / Quit.
/// Added by itself to every scene that has a player. Esc still closes other menus first
/// (backpack, crafting, notes...); the pause menu only opens when nothing else is open.
/// Look: Nandun's side-bar pause screen (Resources/UI/PauseMenuCanvas, cut out of his final.unity) with a
/// background blur, and his settings window (DesignedSettings). Without those prefabs it builds its own panels.
/// </summary>
public class PauseMenu : MonoBehaviour
{
    public const string MainMenuScene = "MainMenu";

    public static bool IsPaused { get; private set; }

    // Over the HUD, story messages (450-500) and loading screens (1000-1100), under the death screen (31000).
    // Must stay below 30000: TMP dropdown lists open at sorting order 30000 and have to show over the settings window.
    const int CanvasOrder = 2000, SettingsOrder = 2001;

    Canvas canvas;
    CanvasGroup group;
    RectTransform mainPanel;
    GameObject settings;          // the open settings window (designed or built-in)
    bool designed;                // using Resources/UI/PauseMenuCanvas
    Volume blur;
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
        designed = UseDesignedScreen();
        if (!designed)
        {
            canvas = MenuUI.Canvas("Pause Canvas", CanvasOrder, transform);
            group = canvas.gameObject.AddComponent<CanvasGroup>();
            Build();
        }
        canvas.gameObject.SetActive(false);
    }

    /// <summary>Nandun's pause screen: logo + side bar (Resume / Settings / Load Save / Main Menu / Quit) over a blurred game.</summary>
    bool UseDesignedScreen()
    {
        var prefab = Resources.Load<GameObject>("UI/PauseMenuCanvas");
        if (prefab == null) return false;
        var go = Instantiate(prefab, transform);
        go.name = "Pause Canvas";
        canvas = go.GetComponent<Canvas>();
        if (canvas == null) { Destroy(go); return false; }
        canvas.sortingOrder = CanvasOrder;
        group = go.GetComponent<CanvasGroup>();
        if (group == null) group = go.AddComponent<CanvasGroup>();
        MenuUI.EnsureEventSystem();

        Transform panel = FindChild(go.transform, "PauseMenuPanel");
        mainPanel = (RectTransform)(panel != null ? panel : go.transform);

        // Load Last Save: a copy of the Settings button, right under it.
        var settingsButton = FindButton(go.transform, "settings");
        if (settingsButton != null)
        {
            var load = Instantiate(settingsButton.gameObject, settingsButton.transform.parent);
            load.name = "LoadSave";
            load.transform.SetSiblingIndex(settingsButton.transform.GetSiblingIndex() + 1);
            var text = load.GetComponentInChildren<TMP_Text>(true);
            if (text != null) text.text = "LOAD SAVE";
        }

        Wire(go.transform, "Resumesid", Resume);
        Wire(go.transform, "settings", OpenSettings);
        Wire(go.transform, "LoadSave", LoadLastSave);
        var mainMenu = FindButton(go.transform, "MainMenusid");
        if (mainMenu != null && !Application.CanStreamedLevelBeLoaded(MainMenuScene)) mainMenu.gameObject.SetActive(false);
        else Wire(go.transform, "MainMenusid", AskMainMenu);
        Wire(go.transform, "quitsid", AskQuit);
        var anyText = go.GetComponentInChildren<TMP_Text>(true);
        if (anyText != null) menuFont = anyText.font;
        BurntPaperHover.ApplyTo(go.transform);   // a soft white glow behind the words instead of the white frame

        // Background blur (as in Nandun's PauseBlurVolume). Needs Post Processing on.
        var volumeGo = new GameObject("Pause Blur");
        volumeGo.transform.SetParent(transform, false);
        blur = volumeGo.AddComponent<Volume>();
        blur.isGlobal = true;
        blur.priority = 100f;
        blur.weight = 0f;
        blur.profile = ScriptableObject.CreateInstance<VolumeProfile>();
        var dof = blur.profile.Add<DepthOfField>(true);
        dof.mode.Override(DepthOfFieldMode.Gaussian);
        dof.gaussianStart.Override(0f);
        dof.gaussianEnd.Override(0.5f);
        dof.gaussianMaxRadius.Override(1.5f);
        dof.highQualitySampling.Override(true);
        return true;
    }

    static Button FindButton(Transform root, string name)
    {
        foreach (var b in root.GetComponentsInChildren<Button>(true))
            if (b.name == name) return b;
        return null;
    }

    static void Wire(Transform root, string name, UnityEngine.Events.UnityAction action)
    {
        var b = FindButton(root, name);
        if (b == null) { Debug.LogWarning("Pause Menu: no '" + name + "' button in Resources/UI/PauseMenuCanvas."); return; }
        b.onClick.RemoveAllListeners();
        b.onClick.AddListener(action);
    }

    static Transform FindChild(Transform parent, string name)
    {
        if (parent.name == name) return parent;
        for (int i = 0; i < parent.childCount; i++)
        {
            var f = FindChild(parent.GetChild(i), name);
            if (f != null) return f;
        }
        return null;
    }

    void LoadLastSave()
    {
        if (!SaveSystem.HasSave()) { BuildingPlacer.ShowMessage("No saved game yet: save in a shelter"); return; }
        Resume();
        SaveSystem.Load();
    }

    TMP_FontAsset menuFont;

    void AskMainMenu()
    {
        if (ConfirmDialog.IsOpen) return;
        ConfirmDialog.Show(canvas.transform, "GO BACK TO THE MAIN MENU?", "Anything since your last save will be lost.", "MAIN MENU", GoToMainMenu, null, menuFont);
    }

    void AskQuit()
    {
        if (ConfirmDialog.IsOpen) return;
        ConfirmDialog.Show(canvas.transform, "QUIT THE GAME?", "Anything since your last save will be lost.", "QUIT", Quit, null, menuFont);
    }

    void GoToMainMenu()
    {
        Resume();
        SceneManager.LoadScene(MainMenuScene);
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
        MenuUI.MenuButton(list, "LOAD LAST SAVE", LoadLastSave);
        if (Application.CanStreamedLevelBeLoaded(MainMenuScene))
            MenuUI.MenuButton(list, "MAIN MENU", AskMainMenu);
        MenuUI.MenuButton(list, "QUIT GAME", AskQuit);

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
        if (GameInput.GetKeyDown(KeyCode.Escape) && !ConfirmDialog.IsOpen && !ConfirmDialog.JustClosed)   // Esc closes the "Are you sure?" first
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
            if (blur != null) blur.weight = fade;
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
        if (designed) MenuHud.Covered(this);   // the side bar sits where the player HUD is: hide the HUD
        else MenuHud.Opened(this);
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
        if (blur != null) blur.weight = 0f;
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
        if (settings != null) return;
        mainPanel.gameObject.SetActive(false);
        settings = DesignedSettings.Open(transform, SettingsOrder, CloseSettings);
        if (settings == null) settings = SettingsPanel.Create(canvas.transform, CloseSettings).gameObject;
    }

    void CloseSettings()
    {
        if (settings == null) return;
        Destroy(settings);
        settings = null;
        PlayerPrefs.Save();
        mainPanel.gameObject.SetActive(true);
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
        if (blur != null && blur.profile != null) Destroy(blur.profile);
    }
}

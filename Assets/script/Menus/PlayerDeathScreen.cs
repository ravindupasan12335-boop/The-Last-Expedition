using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Shows the death window (Resources/UI/DeathScreen, Nandun's design) when the player dies: waits a moment, fades it
/// in, frees the mouse and pauses the game. Its buttons: LOAD GAME (the last save of this map, else start the map
/// again) and MAIN MENU. Added by itself to any scene with a Cube_Player_Movement (same as the pause menu).
/// </summary>
public class PlayerDeathScreen : MonoBehaviour
{
    [Tooltip("Seconds between dying and the death window.")]
    public float delay = 0.25f;
    [Tooltip("Seconds the death window takes to fade in.")]
    public float fadeSeconds = 0.6f;
    [Tooltip("Button text colour.")]
    public Color buttonColor = Color.white;

    /// <summary>The death window is up (the pause menu stays closed).</summary>
    public static bool Showing { get; private set; }

    static bool hooked;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Showing = false; hooked = false; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Init()
    {
        if (!hooked) { hooked = true; SceneManager.sceneLoaded += (s, m) => AddIfNeeded(); }
        AddIfNeeded();
    }

    static void AddIfNeeded()
    {
        Showing = false;
        if (FindAnyObjectByType<PlayerDeathScreen>() != null) return;
        if (FindAnyObjectByType<MainMenu>() != null) return;
        if (FindAnyObjectByType<Cube_Player_Movement>() == null) return;
        new GameObject("Death Screen").AddComponent<PlayerDeathScreen>();
    }

    SurvivalStats stats;
    bool shown;

    void Update()
    {
        if (shown) { KeepPaused(); return; }
        if (stats == null)
        {
            var p = FindAnyObjectByType<Cube_Player_Movement>();
            stats = p != null ? p.GetComponent<SurvivalStats>() : null;
            if (stats == null) stats = FindAnyObjectByType<SurvivalStats>();
            if (stats == null) return;
        }
        if (stats.IsDead) { shown = true; StartCoroutine(Show()); }
    }

    IEnumerator Show()
    {
        yield return new WaitForSecondsRealtime(delay);
        var prefab = Resources.Load<GameObject>("UI/DeathScreen");
        if (prefab == null) { Debug.LogWarning("PlayerDeathScreen: Resources/UI/DeathScreen is missing."); yield break; }
        var go = Instantiate(prefab, transform);
        var canvas = go.GetComponent<Canvas>();
        if (canvas != null) canvas.sortingOrder = 31000;   // over the HUD and the pause menu
        MenuUI.EnsureEventSystem();
        // the panel fades itself in when it turns on (DeathScreenController)
        foreach (var c in go.GetComponentsInChildren<DeathScreenController>(true)) { c.fadeDuration = fadeSeconds; c.gameObject.SetActive(true); }
        SetUpButtons(go);
        go.SetActive(true);
        Showing = true;
        InventoryUI.OtherMenuOpen = true;
        KeepPaused();
    }

    /// <summary>
    /// White text, a hover animation that runs while the game is paused (the prefab's Animator transition freezes
    /// at Time.timeScale 0), and click actions set here (LOAD GAME / MAIN MENU found by their text).
    /// </summary>
    void SetUpButtons(GameObject root)
    {
        foreach (Button b in root.GetComponentsInChildren<Button>(true))
        {
            var label = b.GetComponentInChildren<TextMeshProUGUI>(true);
            string text = label != null ? label.text.ToUpperInvariant() : b.name.ToUpperInvariant();
            b.transition = Selectable.Transition.None;
            if (b.TryGetComponent(out Animator anim)) anim.enabled = false;
            b.transform.localScale = Vector3.one;
            if (label != null)
            {
                label.color = buttonColor;
                // the font material is shared (gold face colour): give these labels their own white copy
                label.fontMaterial.SetColor(ShaderUtilities.ID_FaceColor, Color.white);
            }
            if (b.GetComponent<DeathButtonHover>() == null) b.gameObject.AddComponent<DeathButtonHover>();

            b.onClick = new Button.ButtonClickedEvent();   // drops the prefab's own calls
            if (text.Contains("LOAD")) b.onClick.AddListener(() => { MenuSound.Click(); LoadGame(); });
            else if (text.Contains("MENU")) b.onClick.AddListener(() => { MenuSound.Click(); MainMenuScene(); });
        }
    }

    static void LoadGame()
    {
        Release();
        string scene = SceneManager.GetActiveScene().name;
        if (SaveSystem.HasSave(scene)) SaveSystem.LoadScene(scene);   // last save of this map
        else { GameProgress.ResetForNewGame(); SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex); }   // no save: the map from the start
    }

    static void MainMenuScene()
    {
        Release();
        SceneManager.LoadScene(PauseMenu.MainMenuScene);
    }

    /// <summary>Un-pauses everything before leaving.</summary>
    static void Release()
    {
        Showing = false;
        Time.timeScale = 1f;
        AudioListener.pause = false;
        InventoryUI.OtherMenuOpen = false;
    }

    void KeepPaused()
    {
        if (!Showing) return;
        Time.timeScale = 0f;
        if (Cursor.lockState != CursorLockMode.None) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
    }

    void OnDestroy()
    {
        if (!Showing) return;
        Showing = false;
        Time.timeScale = 1f;
        InventoryUI.OtherMenuOpen = false;
    }
}

/// <summary>Death-window button: grows a little, pulses and spreads its letters while hovered; dips when pressed. Works while paused.</summary>
public class DeathButtonHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler, ISelectHandler, IDeselectHandler
{
    public float hoverScale = 1.15f;
    public float extraSpacing = 6f;

    bool over, down;
    float k;   // 0 = idle, 1 = hovered
    float baseSpacing;
    TextMeshProUGUI label;

    void Awake()
    {
        label = GetComponentInChildren<TextMeshProUGUI>(true);
        if (label != null) baseSpacing = label.characterSpacing;
    }

    public void OnPointerEnter(PointerEventData e) { over = true; MenuSound.Hover(); }
    public void OnPointerExit(PointerEventData e) { over = false; down = false; }
    public void OnPointerDown(PointerEventData e) => down = true;
    public void OnPointerUp(PointerEventData e) => down = false;
    public void OnSelect(BaseEventData e) => over = true;
    public void OnDeselect(BaseEventData e) => over = false;

    void Update()
    {
        float dt = Time.unscaledDeltaTime;
        k = Mathf.MoveTowards(k, over ? 1f : 0f, dt * 6f);
        float e = 1f - (1f - k) * (1f - k);
        float pulse = over ? Mathf.Sin(Time.unscaledTime * 5f) * 0.015f : 0f;
        float s = Mathf.Lerp(1f, hoverScale, e) + pulse;
        if (down) s *= 0.94f;
        transform.localScale = new Vector3(s, s, 1f);
        if (label != null) label.characterSpacing = baseSpacing + extraSpacing * e;
    }

    void OnDisable() { over = down = false; k = 0f; transform.localScale = Vector3.one; }
}

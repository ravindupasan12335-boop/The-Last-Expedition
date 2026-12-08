using LastExpedition.UI.Settings;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

public class PauseMenuController : MonoBehaviour
{
    [Header("UI References")]
    [SerializeField] private GameObject pauseMenuPanel;

    [Header("Settings")]
    [SerializeField] private SettingsMenuController settingsMenu;

    [Header("Blur Volume")]
    [SerializeField] private Volume pauseBlurVolume;

    [Header("Player Controls to Disable")]
    [Tooltip("Drag your player look/movement scripts here so the camera stops rotating while paused.")]
    [SerializeField] private MonoBehaviour[] scriptsToDisable;

    private bool isPaused = false;

    private void Start()
    {
        if (settingsMenu != null)
            settingsMenu.Closed += HandleSettingsClosed;

        // Ensure the game starts unpaused
        ResumeGame();
    }

    private void OnDestroy()
    {
        if (settingsMenu != null)
            settingsMenu.Closed -= HandleSettingsClosed;
    }

    private void Update()
    {
        if (!Input.GetKeyDown(KeyCode.Escape))
            return;

        if (settingsMenu != null && settingsMenu.IsOpen)
        {
            if (settingsMenu.IsCapturingKey)
                settingsMenu.CancelKeyCapture();
            else
                settingsMenu.Close();
            return;
        }

        if (isPaused)
            ResumeGame();
        else
            PauseGame();
    }

    public void PauseGame()
    {
        isPaused = true;

        if (settingsMenu != null && settingsMenu.IsOpen)
            settingsMenu.Close();

        pauseMenuPanel.SetActive(true);

        // Turn on background blur
        if (pauseBlurVolume != null)
            pauseBlurVolume.weight = 1f;

        // Freeze game time
        Time.timeScale = 0f;

        // Unlock and show mouse cursor
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        // Disable camera look / input scripts
        foreach (var script in scriptsToDisable)
        {
            if (script != null) script.enabled = false;
        }
    }

    public void ResumeGame()
    {
        isPaused = false;

        if (settingsMenu != null && settingsMenu.IsOpen)
            settingsMenu.Close();

        pauseMenuPanel.SetActive(false);

        // Turn off background blur
        if (pauseBlurVolume != null)
            pauseBlurVolume.weight = 0f;

        // Resume game time
        Time.timeScale = 1f;

        // Re-lock and hide mouse cursor for survival gameplay
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;

        // Re-enable camera look / input scripts
        foreach (var script in scriptsToDisable)
        {
            if (script != null) script.enabled = true;
        }
    }

    public void NewGame()
    {
        Time.timeScale = 1f; // Always reset timeScale before loading scenes!
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    public void OpenSettings()
    {
        if (settingsMenu == null)
        {
            Debug.LogWarning("Settings menu is not assigned on the PauseMenuController.");
            return;
        }

        pauseMenuPanel.SetActive(false);
        settingsMenu.Open();
    }

    private void HandleSettingsClosed()
    {
        if (isPaused && pauseMenuPanel != null)
            pauseMenuPanel.SetActive(true);
    }

    public void QuitGame()
    {
        Application.Quit();
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#endif
    }
}
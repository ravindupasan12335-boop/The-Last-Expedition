using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Shows the death window (Resources/UI/DeathScreen, Nandun's design) when the player dies: waits a moment, fades it
/// in, frees the mouse and pauses the game. Its buttons: LOAD GAME (the last save of this map, else start the map
/// again) and MAIN MENU. Added by itself to any scene with a Cube_Player_Movement (same as the pause menu).
/// </summary>
public class PlayerDeathScreen : MonoBehaviour
{
    [Tooltip("Seconds between dying and the death window.")]
    public float delay = 2f;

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
        foreach (var c in go.GetComponentsInChildren<DeathScreenController>(true)) c.gameObject.SetActive(true);
        go.SetActive(true);
        Showing = true;
        InventoryUI.OtherMenuOpen = true;
        KeepPaused();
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

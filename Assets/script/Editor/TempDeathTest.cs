using System.IO;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// TEMP: tests the death window in Play mode. Delete after use.
[InitializeOnLoad]
static class TempDeathTest
{
    const string Flag = "TempDeathTest.Run";
    const string Out = "Temp/deathtest.txt";
    static double t0, next, diedAt;
    static int stage;

    static TempDeathTest()
    {
        EditorApplication.playModeStateChanged += s =>
        {
            if (s == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Flag, false))
            {
                SessionState.SetBool(Flag, false);
                File.WriteAllText(Out, "start\n");
                stage = 0; t0 = EditorApplication.timeSinceStartup; next = t0 + 0.05;
                EditorApplication.update += Tick;
            }
            if (s == PlayModeStateChange.ExitingPlayMode) EditorApplication.update -= Tick;
        };
    }

    [MenuItem("Tools/The Last Expedition/Temp/Death Test")]
    static void Run() { SessionState.SetBool(Flag, true); EditorApplication.isPlaying = true; }

    static void Log(string s) => File.AppendAllText(Out, $"{EditorApplication.timeSinceStartup - t0:F2}s {s}\n");

    static void Tick()
    {
        double now = EditorApplication.timeSinceStartup;
        if (now < next) return;
        next = now + 0.05;
        float t = (float)(now - t0);
        switch (stage)
        {
            case 0:
                if (t < 6 || SurvivalStats.Instance == null) return;
                diedAt = now;
                SurvivalStats.Instance.Damage(99999f);
                Log("killed player, IsDead=" + SurvivalStats.Instance.IsDead);
                stage = 1; return;
            case 1:
                if (!PlayerDeathScreen.Showing) { if (now - diedAt > 10) { Log("TIMEOUT: window never showed"); EditorApplication.isPlaying = false; } return; }
                Log($"window showing after {now - diedAt:F2}s (timeScale={Time.timeScale}, cursor={Cursor.lockState})");
                foreach (var tmp in Object.FindObjectsByType<TextMeshProUGUI>(FindObjectsSortMode.None))
                    if (tmp.isActiveAndEnabled && tmp.text.Trim().Length > 0) Log($"  text '{tmp.text.Trim()}' color={tmp.color} face={tmp.fontMaterial.GetColor(ShaderUtilities.ID_FaceColor)} button={(tmp.GetComponentInParent<Button>() != null)}");
                Log("  EventSystem=" + (EventSystem.current != null ? EventSystem.current.currentInputModule?.GetType().Name : "none"));
                stage = 2; next = now + 1.0; return;
            case 2:
                foreach (var b in Object.FindObjectsByType<Button>(FindObjectsSortMode.None))
                {
                    var h = b.GetComponent<DeathButtonHover>();
                    var cg = b.GetComponentInParent<CanvasGroup>();
                    Log($"  button '{b.name}' listeners={b.onClick.GetPersistentEventCount()}p hover={(h != null)} interactable={b.IsInteractable()} groupAlpha={(cg != null ? cg.alpha : -1)}");
                    if (h != null) h.OnPointerEnter(new PointerEventData(EventSystem.current));
                }
                stage = 3; next = now + 0.6; return;
            case 3:
                Button menu = null;
                foreach (var b in Object.FindObjectsByType<Button>(FindObjectsSortMode.None))
                {
                    Log($"  hovered scale '{b.name}' = {b.transform.localScale.x:F3}");
                    var l = b.GetComponentInChildren<TextMeshProUGUI>();
                    if (l != null && l.text.ToUpperInvariant().Contains("MENU")) menu = b;
                }
                if (menu == null) { Log("no MAIN MENU button"); EditorApplication.isPlaying = false; return; }
                Log("clicking MAIN MENU");
                ExecuteEvents.Execute(menu.gameObject, new PointerEventData(EventSystem.current), ExecuteEvents.pointerClickHandler);
                stage = 4; diedAt = now; return;
            case 4:
                if (SceneManager.GetActiveScene().name == "MainMenu") { Log($"MainMenu loaded, timeScale={Time.timeScale}, Showing={PlayerDeathScreen.Showing}"); stage = 5; return; }
                if (now - diedAt > 60) { Log("TIMEOUT loading main menu"); EditorApplication.isPlaying = false; }
                return;
            case 5:
                Log("done");
                EditorApplication.isPlaying = false;
                return;
        }
    }
}

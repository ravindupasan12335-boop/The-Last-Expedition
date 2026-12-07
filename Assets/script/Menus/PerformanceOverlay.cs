using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Small FPS read-out in the top-right corner: frames per second, frame time, the worst frame of the last
/// few seconds and the graphics preset. Turn it on in Settings > Display > Show FPS, or press F3 in game.
/// </summary>
public class PerformanceOverlay : MonoBehaviour
{
    static PerformanceOverlay inst;
    TextMeshProUGUI label;
    Image back;
    float timer, worst, sumDt;
    int frames;
    float worstWindow, windowTimer;

    public static void SetVisible(bool on)
    {
        if (on && inst == null)
        {
            var go = new GameObject("Performance Overlay");
            DontDestroyOnLoad(go);
            inst = go.AddComponent<PerformanceOverlay>();
            inst.Build();
        }
        if (inst != null) inst.gameObject.SetActive(on);
    }

    void Build()
    {
        var canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 32000;
        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;

        var bg = new GameObject("Back", typeof(RectTransform), typeof(Image));
        bg.transform.SetParent(transform, false);
        back = bg.GetComponent<Image>();
        back.color = new Color(0, 0, 0, 0.45f);
        back.raycastTarget = false;
        var r = bg.GetComponent<RectTransform>();
        r.anchorMin = r.anchorMax = r.pivot = new Vector2(1, 1);
        r.anchoredPosition = new Vector2(-12, -12);
        r.sizeDelta = new Vector2(250, 58);

        var t = new GameObject("Text", typeof(RectTransform));
        t.transform.SetParent(bg.transform, false);
        label = t.AddComponent<TextMeshProUGUI>();
        label.font = MenuTheme.Current.Font;
        label.fontSize = 19;
        label.raycastTarget = false;
        label.alignment = TextAlignmentOptions.TopRight;
        var tr = t.GetComponent<RectTransform>();
        tr.anchorMin = Vector2.zero; tr.anchorMax = Vector2.one;
        tr.offsetMin = new Vector2(10, 6); tr.offsetMax = new Vector2(-10, -6);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => inst = null;

    void Update()
    {
        float dt = Time.unscaledDeltaTime;
        frames++;
        sumDt += dt;
        timer += dt;
        windowTimer += dt;
        worstWindow = Mathf.Max(worstWindow, dt);
        if (windowTimer > 3f) { worst = worstWindow; worstWindow = 0f; windowTimer = 0f; }
        if (worst <= 0f) worst = worstWindow;

        if (timer >= 0.5f)
        {
            float fps = frames / Mathf.Max(sumDt, 1e-4f);
            float ms = sumDt / Mathf.Max(frames, 1) * 1000f;
            string col = fps >= 55 ? "#8FE07A" : fps >= 30 ? "#F2C55C" : "#F06A5A";
            label.text = $"<color={col}><b>{fps:0}</b> FPS</color>   {ms:0.0} ms\n" +
                         $"<size=15><color=#B8B2A8>low {1f / Mathf.Max(worst, 1e-4f):0} fps  |  {GameSettings.PresetNames[Mathf.Clamp(GameSettings.Preset, 0, 4)]}</color></size>";
            timer = 0f; frames = 0; sumDt = 0f;
        }
    }

    // F3 toggles the overlay anywhere (also when it is hidden: a tiny always-on listener).
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void HookHotkey()
    {
        if (FindAnyObjectByType<Hotkey>() != null) return;
        var go = new GameObject("FPS Hotkey (F3)");
        DontDestroyOnLoad(go);
        go.hideFlags = HideFlags.HideInHierarchy;
        go.AddComponent<Hotkey>();
    }

    class Hotkey : MonoBehaviour
    {
        void Update()
        {
            if (Keyboard.current != null && Keyboard.current.f3Key.wasPressedThisFrame)
            {
                GameSettings.ShowFps = !GameSettings.ShowFps;
                SetVisible(GameSettings.ShowFps);
            }
        }
    }
}

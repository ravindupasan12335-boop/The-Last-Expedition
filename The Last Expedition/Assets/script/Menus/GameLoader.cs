using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.Video;

/// <summary>
/// New Game flow, survives the scene change:
///   1) black loading screen ("LOADING 42%" + thin white bar) while the map loads,
///   2) the map starts PAUSED behind the black screen and the intro cutscene plays over it (hold to skip),
///   3) the cutscene fades out and the game un-pauses.
/// Started by MainMenu (NEW GAME).
/// </summary>
public class GameLoader : MonoBehaviour
{
    public static bool Busy { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => Busy = false;

    string scene;
    VideoClip[] clips;
    bool skippable;
    float volume, holdSeconds;

    public static void NewGame(string scene, VideoClip[] clips, bool skippable, float volume, float holdSeconds)
    {
        if (Busy) return;
        GameProgress.ResetForNewGame();   // a second play-through mustn't start with the first one's story done
        WakeUpIntro.SkipNext = false;
        var go = new GameObject("Game Loader");
        DontDestroyOnLoad(go);
        var l = go.AddComponent<GameLoader>();
        l.scene = scene; l.clips = clips; l.skippable = skippable; l.volume = volume; l.holdSeconds = holdSeconds;
        l.StartCoroutine(l.Run());
    }

    IEnumerator Run()
    {
        Busy = true;
        const float barWidth = 180f;
        var canvas = MenuUI.Canvas("Loader Canvas", 1000, transform);

        // ---- 1) Loading screen ----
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

        var music = FindAnyObjectByType<MainMenu>()?.GetComponent<AudioSource>();
        float startVol = music != null ? music.volume : 0f;
        for (float a = 0; a < 1f; a += Time.unscaledDeltaTime * 3f)
        {
            cover.color = new Color(0, 0, 0, a);
            ShowLoading(a);
            if (music != null) music.volume = startVol * (1f - a);
            yield return null;
        }
        cover.color = Color.black;
        ShowLoading(1f);
        yield return null;   // draw the black screen before loading starts

        var oldPriority = Application.backgroundLoadingPriority;
        Application.backgroundLoadingPriority = ThreadPriority.High;   // load as fast as possible behind the black screen
        var op = SceneManager.LoadSceneAsync(scene);
        float shown = 0f, t = 0f;
        while (!op.isDone)
        {
            t += Time.unscaledDeltaTime;
            // Unity's progress sits near 0 for most of a big load, so blend in a slow time-based creep (never past 90%).
            float real = Mathf.Clamp01(op.progress / 0.9f);
            float creep = 0.9f * (1f - Mathf.Exp(-t / 12f));
            shown = Mathf.MoveTowards(shown, Mathf.Max(real, creep), Time.unscaledDeltaTime * 0.8f);
            bar.rectTransform.sizeDelta = new Vector2(barWidth * shown, 2);
            label.text = "LOADING  " + Mathf.RoundToInt(shown * 100) + "%";
            yield return null;
        }
        Application.backgroundLoadingPriority = oldPriority;

        bool hasClip = false;
        if (clips != null) foreach (var c in clips) if (c != null) hasClip = true;

        if (hasClip)
        {
            // ---- 2) Map is loaded: pause it and play the cutscene over it ----
            Time.timeScale = 0f;
            AudioListener.pause = true;              // game sounds wait; the video's AudioSource ignores this
            InventoryUI.OtherMenuOpen = true;        // player + camera ignore input
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;

            // Let the map's Awake/Start run and settle for a few frames, while the bar finishes to 100%.
            for (int i = 0; i < 3 || shown < 1f; i++)
            {
                shown = Mathf.MoveTowards(shown, 1f, Time.unscaledDeltaTime * 2f);
                bar.rectTransform.sizeDelta = new Vector2(barWidth * shown, 2);
                label.text = "LOADING  " + Mathf.RoundToInt(shown * 100) + "%";
                InventoryUI.OtherMenuOpen = true;   // the map's own Start() may clear these
                Time.timeScale = 0f;
                yield return null;
            }

            bool started = false;
            var cut = StartCoroutine(CutscenePlayer.Play(canvas.transform, clips, skippable, volume, holdSeconds, null, () => started = true));
            while (CutscenePlayer.IsPlaying) { InventoryUI.OtherMenuOpen = true; Time.timeScale = 0f; if (started) ShowLoading(0f); yield return null; }   // loading text stays up while the video loads
            yield return cut;

            // ---- 3) Back to the game ----
            Time.timeScale = 1f;
            float listenerVolume = AudioListener.volume;   // the player's volume (or 0 when muted in Settings)
            AudioListener.volume = 0f;               // every paused sound resumes at once: fade them in instead of a burst
            AudioListener.pause = false;
            InventoryUI.OtherMenuOpen = false;
            SoundFadeIn.Run(2.5f, listenerVolume);
        }

        // Fade the black screen away to reveal the game.
        cover.transform.SetAsLastSibling();
        ShowLoading(0f);
        cover.raycastTarget = false;
        for (float a = 1f; a > 0f; a -= Time.unscaledDeltaTime * 1.5f)
        {
            cover.color = new Color(0, 0, 0, a);
            yield return null;
        }
        Busy = false;
        Destroy(gameObject);
    }

    void OnDestroy()
    {
        if (!Busy) return;   // destroyed mid-way (e.g. play mode stopped): don't leave the game paused
        Busy = false;
        Time.timeScale = 1f;
        AudioListener.pause = false;
    }
}

/// <summary>Fades the master volume (AudioListener.volume) from 0 back up to the given volume, on its own
/// object so it outlives the loader. Used after the New Game cutscene so the map's paused sounds don't all start at once.</summary>
public class SoundFadeIn : MonoBehaviour
{
    float seconds, target;
    public static void Run(float seconds, float target)
    {
        var go = new GameObject("Sound Fade In");
        DontDestroyOnLoad(go);
        var f = go.AddComponent<SoundFadeIn>();
        f.seconds = Mathf.Max(0.1f, seconds); f.target = target;
    }
    float t;
    void Update()
    {
        t += Time.unscaledDeltaTime;
        AudioListener.volume = target * Mathf.SmoothStep(0f, 1f, t / seconds);
        if (t >= seconds) Destroy(gameObject);
    }
    void OnDestroy() => AudioListener.volume = target;   // never leave the game quiet
}

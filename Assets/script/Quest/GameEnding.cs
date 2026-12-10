using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.Video;

/// <summary>
/// THE END of the game. Put on the "Game Ending Point" object (Tools > The Last Expedition > Game Ending >
/// Add / Move Ending Point To Scene View). After the second walkie-talkie call (RadioQuest.SignalTwo) the quest
/// tracker starts the quest "Return to the beach"; when the player walks into Radius here:
///   1) the screen flashes white and fades to black (the game freezes),
///   2) the loading screen (same as New Game) shows while the final cutscene loads,
///   3) the final cutscene plays (hold Space / Enter / left mouse to skip),
///   4) "THE END", then the loading screen again and back to the main menu.
/// Test it with Tools > The Last Expedition > Game Ending > Ending Tester (teleport there in Play mode).
/// </summary>
public class GameEnding : MonoBehaviour
{
    [Header("Where")]
    [Tooltip("The player triggers the ending inside this distance (m).")]
    [Min(1f)] public float radius = 12f;
    [Tooltip("Only after this quest step (default: the 2nd walkie-talkie call). Empty = any time.")]
    public string requiredQuestKey = RadioQuest.SignalTwo;

    [Header("Flash")]
    public Color flashColor = Color.white;
    [Tooltip("Seconds for the screen to go fully white.")]
    [Min(0.01f)] public float flashIn = 0.12f;
    [Tooltip("Seconds it stays white.")]
    [Min(0f)] public float flashHold = 0.35f;
    [Tooltip("Seconds from white to black.")]
    [Min(0.01f)] public float fadeToBlack = 1.2f;
    [Tooltip("Optional sound with the flash.")]
    public AudioClip flashSound;
    [Range(0f, 1f)] public float flashVolume = 1f;

    [Header("Final cutscene")]
    [Tooltip("Video(s) played in order after the flash. Empty = straight to THE END.")]
    public VideoClip[] endingCutscene;
    public bool cutsceneSkippable = true;
    [Min(0.2f)] public float holdToSkip = 1.5f;
    [Range(0f, 1f)] public float cutsceneVolume = 1f;

    [Header("After")]
    [Tooltip("Text shown on black after the cutscene. Empty = none.")]
    public string endText = "THE END";
    [Min(0f)] public float endTextSeconds = 4f;
    [Tooltip("Scene loaded at the very end.")]
    public string returnScene = "MainMenu";

    /// <summary>True from the flash until the main menu is loaded.</summary>
    public static bool Playing { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => Playing = false;

    Transform player;
    float nextCheck;

    public bool Unlocked => string.IsNullOrWhiteSpace(requiredQuestKey) || RadioQuest.IsDone(requiredQuestKey.Trim());

    void Update()
    {
        if (Playing || RadioQuest.IsDone(RadioQuest.EndingReached)) return;
        if (Time.time < nextCheck) return;
        nextCheck = Time.time + 0.2f;
        if (!Unlocked) return;
        if (player == null)
        {
            var p = FindAnyObjectByType<Cube_Player_Movement>();
            if (p == null) return;
            player = p.transform;
        }
        if (SurvivalStats.Instance != null && SurvivalStats.Instance.IsDead) return;
        Vector3 d = player.position - transform.position;
        d.y *= 0.5f;   // a bit forgiving up/down
        if (d.sqrMagnitude <= radius * radius) Trigger();
    }

    /// <summary>Starts the ending now (also used by the Ending Tester).</summary>
    public void Trigger()
    {
        if (Playing) return;
        RadioQuest.Complete(RadioQuest.EndingReached);
        var go = new GameObject("Game Ending");
        DontDestroyOnLoad(go);
        var runner = go.AddComponent<Runner>();
        runner.StartCoroutine(runner.Run(this));
    }

    class Runner : MonoBehaviour
    {
        public IEnumerator Run(GameEnding e)
        {
            Playing = true;
            // copy the settings: the ending object goes away with the scene
            Color flashColor = e.flashColor;
            float flashIn = e.flashIn, flashHold = e.flashHold, fadeToBlack = e.fadeToBlack;
            VideoClip[] clips = e.endingCutscene;
            bool skippable = e.cutsceneSkippable; float hold = e.holdToSkip, vol = e.cutsceneVolume;
            string endText = e.endText; float endSeconds = e.endTextSeconds; string returnScene = e.returnScene;

            var canvas = MenuUI.Canvas("Ending Canvas", 1100, transform);
            var loading = LoadingScreenUI.Create(canvas.transform);   // black cover + LOADING text (hidden for now)
            var flash = MenuUI.Image("Flash", canvas.transform, new Color(flashColor.r, flashColor.g, flashColor.b, 0f), true);
            MenuUI.Stretch(flash.rectTransform);

            // freeze the game: no walking, no pause menu, no hunger
            InventoryUI.OtherMenuOpen = true;
            if (e.flashSound != null)
            {
                var a = gameObject.AddComponent<AudioSource>();
                a.ignoreListenerPause = true; a.spatialBlend = 0f; a.volume = e.flashVolume;
                a.PlayOneShot(e.flashSound);
            }

            // ---- 1) flash to white, then to black ----
            for (float t = 0f; t < flashIn; t += Time.unscaledDeltaTime)
            {
                flash.color = new Color(flashColor.r, flashColor.g, flashColor.b, t / flashIn);
                yield return null;
            }
            flash.color = new Color(flashColor.r, flashColor.g, flashColor.b, 1f);
            Time.timeScale = 0f;
            AudioListener.pause = true;
            Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
            for (float t = 0f; t < flashHold; t += Time.unscaledDeltaTime) { Hold(); yield return null; }
            loading.Cover = 1f;   // black under the white
            for (float t = 0f; t < fadeToBlack; t += Time.unscaledDeltaTime)
            {
                flash.color = new Color(flashColor.r, flashColor.g, flashColor.b, 1f - t / fadeToBlack);
                Hold();
                yield return null;
            }
            flash.color = Color.clear;

            // ---- 2) loading screen while the cutscene video loads, 3) the cutscene ----
            bool hasClip = false;
            if (clips != null) foreach (var c in clips) if (c != null) hasClip = true;
            if (hasClip)
            {
                for (float a = 0f; a < 1f; a += Time.unscaledDeltaTime * 3f) { loading.Text = a; Hold(); yield return null; }
                loading.Text = 1f;
                bool started = false;
                var cut = StartCoroutine(CutscenePlayer.Play(canvas.transform, clips, skippable, vol, hold, null, () => started = true));
                float t = 0f;
                while (!started)
                {
                    t += Time.unscaledDeltaTime;
                    loading.Progress = Mathf.MoveTowards(loading.Progress, 0.95f * (1f - Mathf.Exp(-t / 1.5f)), Time.unscaledDeltaTime);
                    Hold();
                    yield return null;
                }
                loading.Progress = 1f;
                loading.Text = 0f;
                while (CutscenePlayer.IsPlaying) { Hold(); yield return null; }
                yield return cut;
            }

            // ---- 4) THE END ----
            loading.BringToFront();
            loading.Cover = 1f; loading.Text = 0f;
            if (!string.IsNullOrWhiteSpace(endText) && endSeconds > 0f)
            {
                var label = MenuUI.Text(loading.cover.transform, endText, 64, Color.white, TextAlignmentOptions.Center);
                MenuUI.Stretch(label.rectTransform);
                label.characterSpacing = 18;
                label.alpha = 0f;
                float fade = Mathf.Min(1.2f, endSeconds * 0.3f);
                for (float t = 0f; t < endSeconds; t += Time.unscaledDeltaTime)
                {
                    label.alpha = Mathf.Min(Mathf.Clamp01(t / fade), Mathf.Clamp01((endSeconds - t) / fade));
                    Hold();
                    yield return null;
                }
                Destroy(label.gameObject);
            }

            // ---- back to the main menu, with the loading screen ----
            Time.timeScale = 1f;
            AudioListener.pause = false;
            InventoryUI.OtherMenuOpen = false;
            Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
            for (float a = 0f; a < 1f; a += Time.unscaledDeltaTime * 3f) { loading.Text = a; yield return null; }
            loading.Text = 1f; loading.Progress = 0f;
            yield return null;
            var op = SceneManager.LoadSceneAsync(string.IsNullOrWhiteSpace(returnScene) ? "MainMenu" : returnScene);
            float shown = 0f, tt = 0f;
            while (op != null && !op.isDone)
            {
                tt += Time.unscaledDeltaTime;
                shown = Mathf.MoveTowards(shown, Mathf.Max(Mathf.Clamp01(op.progress / 0.9f), 0.9f * (1f - Mathf.Exp(-tt / 3f))), Time.unscaledDeltaTime);
                loading.Progress = shown;
                yield return null;
            }
            Playing = false;
            Destroy(gameObject);
        }

        static void Hold()
        {
            Time.timeScale = 0f;
            InventoryUI.OtherMenuOpen = true;
        }

        void OnDestroy()
        {
            if (!Playing) return;   // stopped half-way (e.g. Play mode stopped): don't leave the game frozen
            Playing = false;
            Time.timeScale = 1f;
            AudioListener.pause = false;
        }
    }

    void OnDrawGizmos()
    {
        Gizmos.color = new Color(1f, 0.85f, 0.3f, 0.9f);
        Gizmos.DrawWireSphere(transform.position, radius);
        Gizmos.color = new Color(1f, 0.85f, 0.3f, 0.15f);
        Gizmos.DrawSphere(transform.position, 0.6f);
    }
}

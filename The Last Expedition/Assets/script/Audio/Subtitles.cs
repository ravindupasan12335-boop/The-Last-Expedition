using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Sound settings the player can change (saved): subtitles on / off.</summary>
public static class SoundSettings
{
    public static bool SubtitlesOn
    {
        get => PlayerPrefs.GetInt("TLE.Subtitles", 1) == 1;
        set => PlayerPrefs.SetInt("TLE.Subtitles", value ? 1 : 0);
    }
}

/// <summary>
/// Shows voice subtitles line by line (timed to the voice clip) with a Story Message Style
/// (the "Subtitles" style in Resources/StoryMessageStyles when none is given).
/// </summary>
public class Subtitles : MonoBehaviour
{
    static Subtitles runner;
    static StoryMessageStyle defaultStyle;
    Coroutine current;
    int shownId;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { runner = null; defaultStyle = null; }

    public static StoryMessageStyle DefaultStyle
    {
        get
        {
            if (defaultStyle == null) defaultStyle = Resources.Load<StoryMessageStyle>("StoryMessageStyles/Subtitles");
            return defaultStyle != null ? defaultStyle : StoryMessageStyle.Default;
        }
    }

    /// <summary>Plays these lines; clipLength is used for lines without their own time. A new call replaces the old one.</summary>
    public static void Play(List<SoundArea.SubtitleLine> lines, float clipLength, StoryMessageStyle style)
    {
        if (lines == null || lines.Count == 0) return;
        if (runner == null)
        {
            var go = new GameObject("Subtitles");
            DontDestroyOnLoad(go);
            runner = go.AddComponent<Subtitles>();
        }
        if (runner.current != null) runner.StopCoroutine(runner.current);
        StoryMessageUI.Hide(runner.shownId);
        runner.current = runner.StartCoroutine(runner.Run(new List<SoundArea.SubtitleLine>(lines), clipLength, style != null ? style : DefaultStyle));
    }

    IEnumerator Run(List<SoundArea.SubtitleLine> lines, float clipLength, StoryMessageStyle style)
    {
        lines.Sort((x, y) => x.atSeconds.CompareTo(y.atSeconds));
        float start = Time.time;
        for (int i = 0; i < lines.Count; i++)
        {
            var l = lines[i];
            while (Time.time - start < l.atSeconds) yield return null;
            float end = l.seconds > 0f ? l.atSeconds + l.seconds
                      : i + 1 < lines.Count ? lines[i + 1].atSeconds
                      : Mathf.Max(clipLength, l.atSeconds + 2f + l.text.Length * 0.05f);
            float secs = Mathf.Max(0.5f, end - l.atSeconds);
            StoryMessageUI.Hide(shownId);
            shownId = StoryMessageUI.Show(l.speaker, l.text, style, secs);
        }
        current = null;
    }
}

using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Sound settings the player can change (saved): subtitles on / off and their size.</summary>
public static class SoundSettings
{
    public static bool SubtitlesOn
    {
        get => PlayerPrefs.GetInt("TLE.Subtitles", 1) == 1;
        set => PlayerPrefs.SetInt("TLE.Subtitles", value ? 1 : 0);
    }

    public static readonly string[] SubtitleSizeNames = { "Small", "Medium", "Large" };

    /// <summary>0 = small, 1 = medium (the normal size), 2 = large.</summary>
    public static int SubtitleSize
    {
        get => Mathf.Clamp(PlayerPrefs.GetInt("TLE.SubtitleSize", 1), 0, 2);
        set => PlayerPrefs.SetInt("TLE.SubtitleSize", Mathf.Clamp(value, 0, 2));
    }

    public static float SubtitleScale => SubtitleSize == 0 ? 0.75f : SubtitleSize == 2 ? 1.35f : 1f;
}

/// <summary>
/// Voice subtitles, line by line, timed to the voice clip. Their own overlay just above the hotbar: no box, the
/// speaker's name in orange over the line in white (black outline + soft shadow so it reads on sand and sky alike).
/// Fades in when a line comes, out when it goes; back-to-back lines swap with a quick fade.
/// The style passed in only gives the font (none = the Subtitles style's font).
/// </summary>
public class Subtitles : MonoBehaviour
{
    public static Color SpeakerColor = new Color(1f, 0.6f, 0.16f, 1f);
    public static Color LineColor = Color.white;
    public static float SpeakerSize = 24f, LineSize = 32f;     // at 1920 x 1080
    public static float BottomGap = 150f;                       // above the hotbar
    public static float FadeIn = 0.3f, FadeOut = 0.4f, Swap = 0.14f;

    static Subtitles runner;
    static StoryMessageStyle defaultStyle;
    Coroutine current;
    CanvasGroup group;
    TextMeshProUGUI speakerText, lineText;
    float alpha, target, speed = 4f;
    TMP_FontAsset usedFont;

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

    static Subtitles Runner
    {
        get
        {
            if (runner != null) return runner;
            var go = new GameObject("Subtitles");
            DontDestroyOnLoad(go);
            runner = go.AddComponent<Subtitles>();
            runner.Build();
            return runner;
        }
    }

    /// <summary>Plays these lines; clipLength is used for lines without their own time. A new call replaces the old one.</summary>
    public static void Play(List<SoundArea.SubtitleLine> lines, float clipLength, StoryMessageStyle style)
    {
        if (lines == null || lines.Count == 0) return;
        var r = Runner;
        if (r.current != null) r.StopCoroutine(r.current);
        r.SetFont(style != null ? style : DefaultStyle);
        r.current = r.StartCoroutine(r.Run(new List<SoundArea.SubtitleLine>(lines), clipLength));
    }

    /// <summary>One line now, for this many seconds.</summary>
    public static void Show(string speaker, string text, float seconds)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        Play(new List<SoundArea.SubtitleLine> { new SoundArea.SubtitleLine { speaker = speaker, text = text, seconds = seconds } }, seconds, null);
    }

    /// <summary>Fades the subtitles out now.</summary>
    public static void Stop()
    {
        if (runner == null) return;
        if (runner.current != null) runner.StopCoroutine(runner.current);
        runner.current = null;
        runner.Fade(0f, FadeOut);
    }

    // ------------------------------------------------------------------ the overlay

    void Build()
    {
        var canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 450;   // over the HUD, under menus and the confirm window
        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        var box = new GameObject("Lines", typeof(RectTransform));
        box.transform.SetParent(transform, false);
        var br = (RectTransform)box.transform;
        br.anchorMin = br.anchorMax = br.pivot = new Vector2(0.5f, 0f);
        br.anchoredPosition = new Vector2(0f, BottomGap);
        br.sizeDelta = new Vector2(1300f, 10f);
        group = box.AddComponent<CanvasGroup>();
        group.alpha = 0f; group.blocksRaycasts = false; group.interactable = false;
        var v = box.AddComponent<VerticalLayoutGroup>();
        v.childAlignment = TextAnchor.LowerCenter; v.spacing = 2f;
        v.childControlWidth = true; v.childControlHeight = true; v.childForceExpandHeight = false;
        var fit = box.AddComponent<ContentSizeFitter>();
        fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        speakerText = MakeText(box.transform, "Speaker", SpeakerSize, SpeakerColor, true);
        lineText = MakeText(box.transform, "Line", LineSize, LineColor, false);
    }

    static TextMeshProUGUI MakeText(Transform parent, string name, float size, Color color, bool bold)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var t = go.AddComponent<TextMeshProUGUI>();
        t.raycastTarget = false;
        t.alignment = TextAlignmentOptions.Bottom;
        t.textWrappingMode = TextWrappingModes.Normal;
        t.fontSize = size; t.color = color;
        if (bold) t.fontStyle = FontStyles.Bold;
        return t;
    }

    /// <summary>The font with its own white-faced material (the shared one is tinted gold), an outline and a soft shadow.</summary>
    void SetFont(StoryMessageStyle style)
    {
        TMP_FontAsset f = style != null && style.body != null ? style.body.font : null;
        if (f == null) f = TMP_Settings.defaultFontAsset;
        if (f == null || f == usedFont) return;
        usedFont = f;
        foreach (var t in new[] { speakerText, lineText })
        {
            t.font = f;
            var m = new Material(f.material);
            m.SetColor(ShaderUtilities.ID_FaceColor, Color.white);
            m.SetFloat(ShaderUtilities.ID_OutlineWidth, t == lineText ? 0.18f : 0.14f);
            m.SetColor(ShaderUtilities.ID_OutlineColor, new Color(0f, 0f, 0f, 0.9f));
            m.EnableKeyword(ShaderUtilities.Keyword_Underlay);
            m.SetColor(ShaderUtilities.ID_UnderlayColor, new Color(0f, 0f, 0f, 0.55f));
            m.SetFloat(ShaderUtilities.ID_UnderlayOffsetX, 0.4f);
            m.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, -0.6f);
            m.SetFloat(ShaderUtilities.ID_UnderlaySoftness, 0.5f);
            t.fontSharedMaterial = m;
        }
    }

    void Fade(float to, float seconds) { target = to; speed = 1f / Mathf.Max(0.01f, seconds); }

    void Update()
    {
        if (group == null) return;
        alpha = Mathf.MoveTowards(alpha, target, speed * Time.unscaledDeltaTime);
        float eased = alpha * alpha * (3f - 2f * alpha);   // smoothstep: soft start and end
        group.alpha = eased * (MenuHud.CinematicHidden || !SoundSettings.SubtitlesOn ? 0f : 1f);   // turned off: hidden at once
    }

    IEnumerator FadeTo(float to, float seconds)
    {
        Fade(to, seconds);
        while (!Mathf.Approximately(alpha, to)) yield return null;
    }

    void SetLine(SoundArea.SubtitleLine l)
    {
        bool hasSpeaker = !string.IsNullOrWhiteSpace(l.speaker);
        speakerText.gameObject.SetActive(hasSpeaker);
        speakerText.text = hasSpeaker ? l.speaker : "";
        lineText.text = l.text;
        float s = SoundSettings.SubtitleScale;   // Settings > Audio > Subtitle Size
        speakerText.fontSize = SpeakerSize * s;
        lineText.fontSize = LineSize * s;
    }

    IEnumerator Run(List<SoundArea.SubtitleLine> lines, float clipLength)
    {
        lines.RemoveAll(x => x == null || string.IsNullOrWhiteSpace(x.text));
        lines.Sort((x, y) => x.atSeconds.CompareTo(y.atSeconds));
        float start = Time.time;
        for (int i = 0; i < lines.Count; i++)
        {
            var l = lines[i];
            float end = l.seconds > 0f ? l.atSeconds + l.seconds
                      : i + 1 < lines.Count ? lines[i + 1].atSeconds
                      : Mathf.Max(clipLength, l.atSeconds + 2f + l.text.Length * 0.05f);
            // a line still showing: a quick fade out first (finishing just as this line is due)
            if (alpha > 0.01f)
            {
                while (Time.time - start < l.atSeconds - Swap) yield return null;
                yield return FadeTo(0f, Swap);
            }
            while (Time.time - start < l.atSeconds) yield return null;
            SetLine(l);
            Fade(1f, alpha > 0.01f ? Swap : FadeIn);
            bool nextRightAway = i + 1 < lines.Count && lines[i + 1].atSeconds - end < 0.25f;
            if (!nextRightAway)
            {
                while (Time.time - start < end - FadeOut * 0.5f) yield return null;
                Fade(0f, FadeOut);
            }
        }
        current = null;
    }
}

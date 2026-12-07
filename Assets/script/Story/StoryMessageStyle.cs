using TMPro;
using UnityEngine;

/// <summary>
/// How a story message pop-up looks and moves: where it sits on the screen, its box, its two text styles
/// (title and message) and how it animates in and out. Make styles in the Story Item Placer
/// (Tools > The Last Expedition > Story Items > Story Item Placer) or with Create > The Last Expedition > Story Message Style.
/// Changes show on the next message that uses the style (try the Preview button in Play mode).
/// </summary>
[CreateAssetMenu(fileName = "Story Message Style", menuName = "The Last Expedition/Story Message Style")]
public class StoryMessageStyle : ScriptableObject
{
    public enum ScreenPlace { TopLeft, TopCenter, TopRight, MiddleLeft, Center, MiddleRight, BottomLeft, BottomCenter, BottomRight }
    public enum Motion { None, Fade, SlideFromTop, SlideFromBottom, SlideFromLeft, SlideFromRight, Pop, Drop }

    [System.Serializable]
    public class TextLook
    {
        public TMP_FontAsset font;
        [Min(6f)] public float size = 26f;
        public Color color = Color.white;
        public bool bold;
        public bool italic;
        public bool upperCase;
        [Tooltip("Extra space between letters.")]
        public float letterSpacing;
        public TextAlignmentOptions alignment = TextAlignmentOptions.Left;
        [Tooltip("Dark outline around the letters (0 = none).")]
        [Range(0f, 0.5f)] public float outline;
        public Color outlineColor = Color.black;

        public TextLook Clone() => (TextLook)MemberwiseClone();
    }

    [Header("Place on screen")]
    public ScreenPlace place = ScreenPlace.TopCenter;
    [Tooltip("Moves it from that place (pixels on a 1920x1080 screen).")]
    public Vector2 offset = new Vector2(0f, -140f);
    [Min(120f)] public float width = 620f;
    [Tooltip("Gap between two messages shown at the same place.")]
    public float stackGap = 12f;

    [Header("Box")]
    public Color backgroundColor = new Color(0.05f, 0.06f, 0.07f, 0.82f);
    [Tooltip("Picture behind the text (sliced sprites stretch nicely). Empty = plain colour.")]
    public Sprite backgroundSprite;
    public Color borderColor = new Color(0.85f, 0.75f, 0.45f, 0.9f);
    [Range(0f, 8f)] public float borderWidth = 2f;
    [Tooltip("Coloured strip on the left side of the box (0 = none).")]
    [Range(0f, 20f)] public float accentWidth = 6f;
    public Color accentColor = new Color(0.95f, 0.78f, 0.3f, 1f);
    [Tooltip("Space inside the box: left, right, top, bottom (pixels).")]
    public Vector4 padding = new Vector4(26f, 26f, 18f, 20f);
    [Tooltip("Space between the title and the message.")]
    public float lineGap = 6f;

    [Header("Title")]
    public TextLook title = new TextLook { size = 30f, bold = true, upperCase = true, letterSpacing = 4f, color = new Color(0.98f, 0.86f, 0.5f) };
    [Header("Message")]
    public TextLook body = new TextLook { size = 24f, color = new Color(0.92f, 0.92f, 0.9f) };

    [Header("Animation")]
    public Motion showMotion = Motion.SlideFromTop;
    public Motion hideMotion = Motion.Fade;
    [Min(0.01f)] public float showSeconds = 0.45f;
    [Min(0.01f)] public float hideSeconds = 0.35f;
    [Tooltip("How far it slides in (pixels).")]
    public float slideDistance = 80f;
    [Tooltip("Speed curve of the animation (0 -> 1).")]
    public AnimationCurve ease = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
    [Tooltip("The message types itself letter by letter.")]
    public bool typewriter;
    [Min(1f)] public float lettersPerSecond = 45f;
    [Tooltip("The box gently pulses while it is shown.")]
    public bool pulse;

    [Header("Sound")]
    public AudioClip showSound;
    [Range(0f, 1f)] public float soundVolume = 0.7f;
    [Tooltip("Sound for each typed letter (typewriter only).")]
    public AudioClip typeSound;

    static StoryMessageStyle fallback;

    /// <summary>The Default style (Resources/StoryMessageStyles/Default), or built-in values.</summary>
    public static StoryMessageStyle Default
    {
        get
        {
            if (fallback != null) return fallback;
            fallback = Resources.Load<StoryMessageStyle>("StoryMessageStyles/Default");
            if (fallback == null) { fallback = CreateInstance<StoryMessageStyle>(); fallback.name = "Built-in"; }
            return fallback;
        }
    }
}

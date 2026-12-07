using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The look of every screen-edge vignette flash in the game, in ONE asset:
/// Assets/Resources/PlayerVignetteSettings.asset (made by Tools > The Last Expedition > Hazards > Create Vignette Settings,
/// or by the live-wire setup menu). Change a style here and every effect that uses it changes.
/// Scripts play a style by name: PlayerVignette.Play("Electric").
/// </summary>
[CreateAssetMenu(menuName = "The Last Expedition/Player Vignette Settings", fileName = "PlayerVignetteSettings")]
public class PlayerVignetteSettings : ScriptableObject
{
    [Serializable]
    public class Style
    {
        public string name = "Electric";
        [Tooltip("Colour of the screen edges.")]
        public Color color = new Color(0.55f, 0.8f, 1f);
        [Range(0f, 1f)] public float intensity = 0.5f;
        [Tooltip("How soft the edge is (higher = the colour reaches further into the screen).")]
        [Range(0.01f, 1f)] public float smoothness = 0.7f;
        [Tooltip("Seconds to fade in, stay at full, and fade out.")]
        [Min(0f)] public float fadeIn = 0.05f, hold = 0.5f, fadeOut = 0.9f;
        [Tooltip("How much the intensity jitters while it shows (0 = steady).")]
        [Range(0f, 1f)] public float flicker = 0.35f;
        [Min(0f)] public float flickerSpeed = 28f;
    }

    public List<Style> styles = new List<Style>
    {
        new Style(),
        new Style { name = "Damage", color = new Color(0.75f, 0.05f, 0.05f), intensity = 0.45f, smoothness = 0.8f,
                    fadeIn = 0.03f, hold = 0.15f, fadeOut = 0.6f, flicker = 0f },
        new Style { name = "Drowning", color = new Color(0.02f, 0.08f, 0.2f), intensity = 0.55f, smoothness = 0.85f,
                    fadeIn = 0.25f, hold = 0.4f, fadeOut = 0.6f, flicker = 0.15f, flickerSpeed = 3f },
    };

    public Style Find(string styleName)
    {
        foreach (Style s in styles) if (s != null && s.name == styleName) return s;
        return styles.Count > 0 ? styles[0] : null;
    }
}

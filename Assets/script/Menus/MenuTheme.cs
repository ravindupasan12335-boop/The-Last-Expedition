using TMPro;
using UnityEngine;

/// <summary>
/// Look of the main menu, pause menu and settings. Lives at Resources/MenuTheme (made by
/// Tools > The Last Expedition > Menus > Create Main Menu Scene). Change anything here; the menus read it when they open.
/// </summary>
[CreateAssetMenu(menuName = "The Last Expedition/Menu Theme", fileName = "MenuTheme")]
public class MenuTheme : ScriptableObject
{
    [Header("Title")]
    public string title = "THE LAST EXPEDITION";
    [TextArea] public string subtitle = "survive  /  explore  /  find the way home";
    public TMP_FontAsset titleFont;
    public float titleSize = 96f;

    [Header("Text")]
    public TMP_FontAsset font;
    public Color textColor = new Color(0.93f, 0.91f, 0.86f, 1f);
    public Color dimTextColor = new Color(0.66f, 0.64f, 0.6f, 1f);
    public Color accentColor = new Color(0.91f, 0.62f, 0.25f, 1f);

    [Header("Panels")]
    public Color panelColor = new Color(0.05f, 0.06f, 0.06f, 0.86f);
    public Color rowColor = new Color(1f, 1f, 1f, 0.04f);
    public Color rowHoverColor = new Color(0.91f, 0.62f, 0.25f, 0.16f);
    [Tooltip("Darkens the game behind the pause menu.")]
    public Color pauseDim = new Color(0f, 0f, 0f, 0.55f);

    [Header("Main menu background")]
    [Tooltip("Picture behind the main menu (Tools > The Last Expedition > Menus > Capture Menu Background From Scene View).")]
    public Texture2D background;
    [Tooltip("Slow zoom / drift of the background picture.")]
    [Range(0f, 0.2f)] public float backgroundMotion = 0.06f;
    [Range(0f, 1f)] public float backgroundDarken = 0.35f;

    [Header("Sounds")]
    public AudioClip menuMusic;
    [Range(0f, 1f)] public float menuMusicVolume = 0.6f;
    public AudioClip hoverSound;
    public AudioClip clickSound;
    [Range(0f, 1f)] public float uiSoundVolume = 0.6f;

    static MenuTheme cached;

    public static MenuTheme Current
    {
        get
        {
            if (cached == null) cached = Resources.Load<MenuTheme>("MenuTheme");
            if (cached == null) cached = CreateInstance<MenuTheme>();
            return cached;
        }
    }

    public TMP_FontAsset Font => font != null ? font : TMP_Settings.defaultFontAsset;
    public TMP_FontAsset TitleFont => titleFont != null ? titleFont : Font;
}

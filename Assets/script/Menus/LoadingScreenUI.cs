using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The game's loading screen look (plain black, small white "LOADING  42%" and a thin white bar, bottom-right),
/// as a reusable piece. Same look as the New Game loading screen (GameLoader).
///   var ls = LoadingScreenUI.Create(canvasTransform);
///   ls.Cover = 1f; ls.Text = 1f; ls.Progress = 0.4f;
/// </summary>
public class LoadingScreenUI
{
    const float BarWidth = 180f;
    public readonly Image cover;
    readonly TextMeshProUGUI label;
    readonly Image track, bar;
    float progress;

    LoadingScreenUI(Transform canvas)
    {
        cover = MenuUI.Image("Loading", canvas, new Color(0, 0, 0, 0f), true);
        MenuUI.Stretch(cover.rectTransform);
        label = MenuUI.Text(cover.transform, "LOADING", 16, Color.white, TextAlignmentOptions.BottomRight);
        label.rectTransform.anchorMin = label.rectTransform.anchorMax = label.rectTransform.pivot = new Vector2(1, 0);
        label.rectTransform.anchoredPosition = new Vector2(-60, 58); label.rectTransform.sizeDelta = new Vector2(400, 26);
        label.characterSpacing = 8;
        track = MenuUI.Image("Bar Track", cover.transform, new Color(1, 1, 1, 0f));
        track.rectTransform.anchorMin = track.rectTransform.anchorMax = track.rectTransform.pivot = new Vector2(1, 0);
        track.rectTransform.anchoredPosition = new Vector2(-60, 48); track.rectTransform.sizeDelta = new Vector2(BarWidth, 2);
        bar = MenuUI.Image("Bar", track.transform, new Color(1, 1, 1, 0f));
        bar.rectTransform.anchorMin = bar.rectTransform.anchorMax = bar.rectTransform.pivot = new Vector2(0, 0.5f);
        bar.rectTransform.anchoredPosition = Vector2.zero; bar.rectTransform.sizeDelta = new Vector2(0, 2);
        Text = 0f;
    }

    public static LoadingScreenUI Create(Transform canvas) => new LoadingScreenUI(canvas);

    /// <summary>Black cover opacity (0-1).</summary>
    public float Cover { get => cover.color.a; set => cover.color = new Color(0, 0, 0, value); }

    /// <summary>Opacity of the "LOADING" text and bar (0-1).</summary>
    public float Text
    {
        get => label.alpha;
        set { label.alpha = value; track.color = new Color(1, 1, 1, value * 0.25f); bar.color = new Color(1, 1, 1, value); }
    }

    /// <summary>0-1, shown as the bar and the percentage.</summary>
    public float Progress
    {
        get => progress;
        set
        {
            progress = Mathf.Clamp01(value);
            bar.rectTransform.sizeDelta = new Vector2(BarWidth * progress, 2);
            label.text = "LOADING  " + Mathf.RoundToInt(progress * 100) + "%";
        }
    }

    public void BringToFront() => cover.transform.SetAsLastSibling();
}

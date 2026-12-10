using System;
using UnityEngine;

/// <summary>
/// Reading text sizes the player can change (saved): the crafting journal's recipe text and the guide book's pages.
/// 1 = the normal size; Settings > Gameplay > Text Size goes from 80% to 150%. Changed fires when one is changed,
/// so an open journal / guide book updates at once.
/// </summary>
public static class TextSizeSettings
{
    public const float Min = 0.8f, Max = 1.5f;
    const string JournalKey = "TLE.Text.Journal", GuideBookKey = "TLE.Text.GuideBook";

    public static event Action Changed;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => Changed = null;

    public static float Journal
    {
        get => Mathf.Clamp(PlayerPrefs.GetFloat(JournalKey, 1f), Min, Max);
        set { PlayerPrefs.SetFloat(JournalKey, Mathf.Clamp(value, Min, Max)); Changed?.Invoke(); }
    }

    public static float GuideBook
    {
        get => Mathf.Clamp(PlayerPrefs.GetFloat(GuideBookKey, 1f), Min, Max);
        set { PlayerPrefs.SetFloat(GuideBookKey, Mathf.Clamp(value, Min, Max)); Changed?.Invoke(); }
    }

    public static void ResetAll()
    {
        PlayerPrefs.DeleteKey(JournalKey);
        PlayerPrefs.DeleteKey(GuideBookKey);
        Changed?.Invoke();
    }
}

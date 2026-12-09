using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > Audio (Play mode): hear the water sounds without waiting for the right moment, and print what the
/// water sound system is doing (paste the Console line if something stays silent).
/// </summary>
public static class WaterAudioMenu
{
    static readonly string[] Folders =
    {
        "Water/Ambience/Both", "Water/Ambience/Day", "Water/Ambience/Night", "Water/Ambience/Storm", "Water/Ambience/Underwater",
        "Water/Waves", "Water/Footsteps", "Water/PlayerJumpIn", "Water/PlayerExit",
        "Water/Splash/Small", "Water/Splash/Medium", "Water/Splash/Big",
        "Water/Underwater/Enter", "Water/Underwater/Move", "Water/Bubbles/Short", "Water/Bubbles/Long", "Water/Drips",
    };

    [MenuItem("Tools/Audio/Water Sound Status", false, 1)]
    static void Status()
    {
        var sb = new StringBuilder("Water Audio: ");
        if (Application.isPlaying)
        {
            sb.Append("shore ").Append(WaterAudio.ShoreCloseness.ToString("0.00"))
              .Append(", night ").Append(WaterAudio.NightAmount.ToString("0.00"))
              .Append(", storm ").Append(WaterAudio.StormAmount.ToString("0.00"))
              .Append(", head under ").Append(WaterAudio.HeadUnder)
              .Append(", wetness ").Append(AfterRainDrips.Wetness.ToString("0.00"))
              .Append(", drip spots ").Append(AfterRainDrips.SpotCount)
              .Append(" | ");
        }
        foreach (var f in Folders) sb.Append(f.Substring(6)).Append('=').Append(SoundBank.Count(f)).Append(' ');
        Debug.Log(sb.ToString());
    }

    [MenuItem("Tools/Audio/Play Wave Crash Now (Play mode)", false, 20)]
    static void Wave() => WaterAudio.WaveNow();

    [MenuItem("Tools/Audio/Test Splashes In Front (Play mode)", false, 21)]
    static void Splashes()
    {
        Camera cam = Camera.main;
        if (cam == null) return;
        Vector3 at = cam.transform.position + cam.transform.forward * 6f;
        WaterAudio.ObjectSplash(at, 0.1f, 6f);
        DelayedSplash(at + cam.transform.right * 2f, 0.3f, 1.2f);
        DelayedSplash(at - cam.transform.right * 2f, 0.8f, 2.4f);
    }

    static void DelayedSplash(Vector3 at, float size, float delay)
    {
        double when = EditorApplication.timeSinceStartup + delay;
        void Tick()
        {
            if (EditorApplication.timeSinceStartup < when) return;
            EditorApplication.update -= Tick;
            if (Application.isPlaying) WaterAudio.ObjectSplash(at, size, 7f);
        }
        EditorApplication.update += Tick;
    }

    [MenuItem("Tools/Audio/Soak Trees And Roofs Now (Play mode)", false, 22)]
    static void Soak()
    {
        AfterRainDrips.Soak();
        Debug.Log("After-rain drips: everything soaked; it drips for " + AfterRainDrips.DryMinutes + " minutes. Stand near a tree or a building.");
    }

    [MenuItem("Tools/Audio/Play Wave Crash Now (Play mode)", true)]
    [MenuItem("Tools/Audio/Test Splashes In Front (Play mode)", true)]
    [MenuItem("Tools/Audio/Soak Trees And Roofs Now (Play mode)", true)]
    static bool PlayModeOnly() => Application.isPlaying;
}

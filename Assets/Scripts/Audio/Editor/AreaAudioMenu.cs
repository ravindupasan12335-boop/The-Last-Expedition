using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > Audio > Areas (Play mode): which area the sound system thinks you are in, and quick tests for the
/// generator and the temple traps.
/// </summary>
public static class AreaAudioMenu
{
    const string M = "Tools/Audio/Areas/";

    static readonly string[] Folders =
    {
        "Ambience/Jungle/Day", "Ambience/Jungle/Night", "Ambience/Swamp", "Ambience/Beach/Day", "Ambience/Beach/Night",
        "Ambience/Facility", "Ambience/Temple", "Facility/Generator/Start", "Facility/Generator/Loop",
        "Temple/Traps/Whoosh", "Temple/Traps/Chain", "Temple/Traps/ArrowWall", "Temple/Traps/Spinning",
        "Temple/Traps/Fire/Sizzle", "Temple/Traps/Fire/Loop", "Temple/Traps/Fire/Out", "Temple/Traps/PressurePlate",
        "Temple/Lever/Flick", "Temple/Lever/Back", "Temple/Doors/Single", "Temple/Doors/KeyDoor",
        "Temple/Doors/FrontOpen", "Temple/Doors/FrontClose", "Temple/Doors/BackOpen", "Temple/Doors/BackClose",
    };

    [MenuItem(M + "Area Sound Status", false, 100)]
    static void Status()
    {
        var sb = new StringBuilder("Area Audio: ");
        if (Application.isPlaying)
        {
            Vector3 p = AreaAudio.ListenerPosition;
            sb.Append("at (").Append(p.x.ToString("0")).Append(", ").Append(p.z.ToString("0")).Append(")")
              .Append(" temple ").Append(AreaAudio.InTemple.ToString("0.00"))
              .Append(", beach ").Append(AreaAudio.InBeach.ToString("0.00"))
              .Append(", swamp ").Append(AreaAudio.InSwamp.ToString("0.00")).Append(AreaAudio.SwampNoon ? " (noon: jungle)" : "")
              .Append(", facility ").Append(AreaAudio.InFacility.ToString("0.00"))
              .Append(", night ").Append(NightClock.Darkness().ToString("0.00"))
              .Append(", ocean x").Append(WaterAudio.OceanDuck.ToString("0.00"))
              .Append(", generator ").Append(AreaAudio.GeneratorRunning ? "running" : "off")
              .Append(" | ");
        }
        foreach (var f in Folders) sb.Append(f).Append('=').Append(SoundBank.Count(f)).Append(' ');
        Debug.Log(sb.ToString());
    }

    [MenuItem(M + "Start The Generator Sound", false, 120)]
    static void Generator() => AreaAudio.StartGenerator(true);

    [MenuItem(M + "Swinging Trap Whoosh In Front", false, 121)]
    static void Swing()
    {
        Camera cam = Camera.main;
        if (cam != null) TempleAudio.SwingPass(cam.transform.position + cam.transform.forward * 4f + cam.transform.right * 2f, 1f, 25f);
    }

    [MenuItem(M + "Start The Generator Sound", true)]
    [MenuItem(M + "Swinging Trap Whoosh In Front", true)]
    static bool PlayModeOnly() => Application.isPlaying;
}

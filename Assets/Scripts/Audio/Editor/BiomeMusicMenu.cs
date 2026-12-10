using UnityEditor;
using UnityEngine;

/// <summary>Tools > Audio > Music (Play mode): what plays and why, and each kind of music on demand.</summary>
public static class BiomeMusicMenu
{
    const string R = "Tools/Audio/Music/";

    static bool Playing() { if (Application.isPlaying) return true; Debug.Log("Enter Play mode first."); return false; }

    [MenuItem(R + "Status")] static void Status() { if (Playing()) Debug.Log(BiomeMusic.Status()); }
    [MenuItem(R + "Skip To Next Track (3 s)")] static void Skip() { if (Playing()) BiomeMusic.Skip(); }
    [MenuItem(R + "Play Day")] static void Day() { if (Playing()) BiomeMusic.Test(BiomeMusic.Kind.Day); }
    [MenuItem(R + "Play Night")] static void Night() { if (Playing()) BiomeMusic.Test(BiomeMusic.Kind.Night); }
    [MenuItem(R + "Play Beach Night")] static void Beach() { if (Playing()) BiomeMusic.Test(BiomeMusic.Kind.BeachNight); }
    [MenuItem(R + "Play Storm")] static void Storm() { if (Playing()) BiomeMusic.Test(BiomeMusic.Kind.Storm); }
    [MenuItem(R + "Play Temple")] static void Temple() { if (Playing()) BiomeMusic.Test(BiomeMusic.Kind.Temple); }
    [MenuItem(R + "Stop (1:30 Gap)")] static void Stop() { if (Playing()) BiomeMusic.Test(BiomeMusic.Kind.None); }
}

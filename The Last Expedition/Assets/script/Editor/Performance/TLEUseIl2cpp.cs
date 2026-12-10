using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

/// <summary>
/// Tools > The Last Expedition > Performance > Use IL2CPP For Windows Builds.
/// The game is CPU-bound (2026-12-10 build at High, 1080p, RTX 4050 + Ryzen 7 7435HS: CPU 21-24 ms, GPU 6 ms a frame).
/// IL2CPP compiles the C# scripts to native code, which runs them much faster than Mono. Needs Visual Studio's
/// "Desktop development with C++" (MSVC + Windows SDK) and the Unity IL2CPP module; builds take longer.
/// Managed stripping stays Minimal (reflection in GameSettings / tools must keep working). Safe to rerun.
/// To go back: Project Settings > Player > Other Settings > Scripting Backend = Mono.
/// </summary>
static class TLEUseIl2cpp
{
    [MenuItem("Tools/The Last Expedition/Performance/Use IL2CPP For Windows Builds")]
    static void Run()
    {
        var t = NamedBuildTarget.Standalone;
        PlayerSettings.SetScriptingBackend(t, ScriptingImplementation.IL2CPP);
        PlayerSettings.SetIl2CppCompilerConfiguration(t, Il2CppCompilerConfiguration.Release);
        PlayerSettings.SetIl2CppCodeGeneration(t, Il2CppCodeGeneration.OptimizeSpeed);
        PlayerSettings.SetManagedStrippingLevel(t, ManagedStrippingLevel.Minimal);
        AssetDatabase.SaveAssets();
        string msg = "Windows builds now use IL2CPP: " + PlayerSettings.GetScriptingBackend(t) + ", "
                   + PlayerSettings.GetIl2CppCompilerConfiguration(t) + ", " + PlayerSettings.GetIl2CppCodeGeneration(t)
                   + ", stripping " + PlayerSettings.GetManagedStrippingLevel(t);
        Debug.Log(msg);
        System.IO.Directory.CreateDirectory("Temp/Perf");
        System.IO.File.WriteAllText("Temp/Perf/il2cpp.txt", msg);
    }
}

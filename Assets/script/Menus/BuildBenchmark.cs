using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Performance test for a BUILT game (does nothing unless the game is started with -tleBenchmark):
///   "The Last Expedition.exe" -tleBenchmark [-tlePreset 0..3] [-tleScene MAP_Udula] [-tleWarmup 45] [-tleSeconds 20]
/// Loads the map, applies the preset (0 Low .. 3 Ultra; default High), waits out the wake-up intro, records the frame
/// times, writes the result to benchmark.txt in the save folder (Application.persistentDataPath) and to Player.log, quits.
/// The player's own settings are put back before quitting.
/// </summary>
public class BuildBenchmark : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (Application.isEditor || !Environment.GetCommandLineArgs().Contains("-tleBenchmark")) return;
        if (FindAnyObjectByType<BuildBenchmark>() != null) return;
        var go = new GameObject("Build Benchmark");
        DontDestroyOnLoad(go);
        go.AddComponent<BuildBenchmark>();
    }

    static string Arg(string name, string fallback)
    {
        var a = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(a, name);
        return i >= 0 && i + 1 < a.Length ? a[i + 1] : fallback;
    }

    IEnumerator Start()
    {
        string scene = Arg("-tleScene", "MAP_Udula");
        int preset = int.TryParse(Arg("-tlePreset", "2"), out int p) ? Mathf.Clamp(p, 0, 3) : 2;
        float warmup = float.TryParse(Arg("-tleWarmup", "45"), out float w) ? w : 45f;
        float seconds = float.TryParse(Arg("-tleSeconds", "20"), out float s) ? s : 20f;

        int savedPreset = GameSettings.Preset;
        if (SceneManager.GetActiveScene().name != scene)
        {
            SceneManager.LoadScene(scene);
            yield return null;
            yield return null;
        }
        GameSettings.ApplyPreset(preset);
        Debug.Log($"TLE BENCHMARK: scene {scene}, preset {GameSettings.PresetNames[preset]}, warm-up {warmup}s, recording {seconds}s");

        yield return new WaitForSecondsRealtime(warmup);
        var frames = new List<float>(4096);
        float end = Time.realtimeSinceStartup + seconds;
        while (Time.realtimeSinceStartup < end)
        {
            yield return null;
            frames.Add(Time.unscaledDeltaTime * 1000f);
        }

        frames.Sort();
        float avg = frames.Average();
        float p50 = frames[frames.Count / 2];
        float p99 = frames[Mathf.Min(frames.Count - 1, (int)(frames.Count * 0.99f))];
        string result = $"TLE BENCHMARK RESULT  {DateTime.Now:yyyy-MM-dd HH:mm}  scene {scene}  preset {GameSettings.PresetNames[preset]}  "
                      + $"{Screen.width}x{Screen.height}  {SystemInfo.graphicsDeviceName}\n"
                      + $"  frames {frames.Count}  avg {avg:0.0} ms ({1000f / avg:0} fps)  median {p50:0.0} ms ({1000f / p50:0} fps)  "
                      + $"1% slowest {p99:0.0} ms ({1000f / p99:0} fps)\n";
        Debug.Log(result);
        try { File.AppendAllText(Path.Combine(Application.persistentDataPath, "benchmark.txt"), result); } catch { }

        // Put the player's own preset back (the benchmark must not change their settings).
        if (savedPreset >= 0 && savedPreset < GameSettings.Custom) GameSettings.ApplyPreset(savedPreset);
        else GameSettings.Preset = savedPreset;
        Application.Quit();
    }
}

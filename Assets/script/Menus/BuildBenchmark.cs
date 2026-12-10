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
///        [-tleTeleport 579,10 (also measure there, looking 4 ways)] [-tleOut file.txt]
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
        int savedDof = GameSettings.DepthOfField;
        float savedFog = GameSettings.FogAmount;
        if (float.TryParse(Arg("-tleFog", ""), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float fog)) GameSettings.FogAmount = fog;   // -tleFog 0..2
        if (int.TryParse(Arg("-tleDof", ""), out int dof)) { GameSettings.DepthOfField = dof; GameSettings.Apply(); }   // -tleDof 0..3
        Debug.Log($"TLE BENCHMARK: scene {scene}, preset {GameSettings.PresetNames[preset]}, warm-up {warmup}s, recording {seconds}s");

        yield return new WaitForSecondsRealtime(warmup);

        // -tleShots folder: screenshot far views twice (normal LOD culling, then culling off) to find pop-out, then quit.
        string shots = Arg("-tleShots", "");
        if (shots.Length > 0)
        {
            Directory.CreateDirectory(shots);
            var views = new (string n, float x, float z, float yaw)[] { ("beach", 600, 40, 330), ("hill", 452, 290, 45), ("jungle", 375, 326, 180), ("wreck", 579, 10, 300) };
            foreach (var v in views)
            {
                Teleport(new Vector3(v.x, 0f, v.z));
                foreach (var (tag, mul) in new[] { ("normal", 1f), ("nocull", 40f) })
                {
                    float bias = QualitySettings.lodBias;
                    QualitySettings.lodBias = bias * mul;
                    for (float t = 0; t < 4f; t += Time.unscaledDeltaTime) { Look(v.yaw); yield return null; }
                    yield return new WaitForEndOfFrame();
                    ScreenCapture.CaptureScreenshot(Path.Combine(shots, $"{v.n}_{tag}.png"));
                    yield return null; yield return null;
                    QualitySettings.lodBias = bias;
                }
            }
            RestoreSettings(savedPreset, savedDof, savedFog);
            Application.Quit();
            yield break;
        }

        string result = $"TLE BENCHMARK RESULT  {DateTime.Now:yyyy-MM-dd HH:mm}  scene {scene}  preset {GameSettings.PresetNames[preset]}  "
                      + $"{Screen.width}x{Screen.height}  {SystemInfo.graphicsDeviceName}  {SystemInfo.processorType}\n";
        var spot = new List<float>();
        yield return Record(seconds, spot);
        result += Line("spawn", spot);

        // -tleTeleport x z [yaw...]: also measure there, looking each way (e.g. the shipwreck beach: 579 10)
        string tp = Arg("-tleTeleport", "");
        if (tp.Length > 0)
        {
            string[] xz = tp.Split(',');
            if (xz.Length >= 2 && float.TryParse(xz[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float x)
                && float.TryParse(xz[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float z))
            {
                Teleport(new Vector3(x, 0f, z));
                foreach (float yaw in new[] { 0f, 90f, 180f, 270f })
                {
                    Look(yaw);
                    yield return new WaitForSecondsRealtime(3f);
                    spot.Clear();
                    yield return Record(Mathf.Max(4f, seconds / 3f), spot, yaw);
                    result += Line($"at {x:0},{z:0} yaw {yaw:0}", spot);
                }
            }
        }
        Debug.Log(result);
        try { File.AppendAllText(Path.Combine(Application.persistentDataPath, "benchmark.txt"), result); } catch { }
        string outArg = Arg("-tleOut", "");
        if (outArg.Length > 0) try { File.WriteAllText(outArg, result); } catch { }

        RestoreSettings(savedPreset, savedDof, savedFog);
        Application.Quit();
    }

    /// <summary>Put the player's own preset and Depth of Field back (the benchmark must not change their settings).</summary>
    static void RestoreSettings(int savedPreset, int savedDof, float savedFog)
    {
        GameSettings.FogAmount = savedFog;
        GameSettings.DepthOfField = savedDof;
        if (savedPreset >= 0 && savedPreset < GameSettings.Custom) GameSettings.ApplyPreset(savedPreset);
        else GameSettings.Preset = savedPreset;
    }

    readonly FrameTiming[] timing = new FrameTiming[1];
    readonly List<float> cpuMs = new List<float>(), gpuMs = new List<float>();

    IEnumerator Record(float seconds, List<float> frames, float yaw = float.NaN)
    {
        cpuMs.Clear(); gpuMs.Clear();
        float end = Time.realtimeSinceStartup + seconds;
        while (Time.realtimeSinceStartup < end)
        {
            yield return null;
            if (!float.IsNaN(yaw)) Look(yaw);
            frames.Add(Time.unscaledDeltaTime * 1000f);
            FrameTimingManager.CaptureFrameTimings();
            if (FrameTimingManager.GetLatestTimings(1, timing) > 0)
            {
                if (timing[0].cpuMainThreadFrameTime > 0) cpuMs.Add((float)timing[0].cpuMainThreadFrameTime);
                if (timing[0].gpuFrameTime > 0) gpuMs.Add((float)timing[0].gpuFrameTime);
            }
        }
    }

    string Line(string where, List<float> frames)
    {
        if (frames.Count == 0) return "  " + where + ": no frames\n";
        var f = new List<float>(frames); f.Sort();
        float avg = f.Average(), p50 = f[f.Count / 2], p99 = f[Mathf.Min(f.Count - 1, (int)(f.Count * 0.99f))];
        string cg = (cpuMs.Count > 0 ? $"  cpu main {cpuMs.Average():0.0} ms" : "") + (gpuMs.Count > 0 ? $"  gpu {gpuMs.Average():0.0} ms" : "");
        return $"  {where,-22} avg {avg:0.0} ms ({1000f / avg:0} fps)  median {1000f / p50:0} fps  1% slowest {1000f / p99:0} fps{cg}\n";
    }

    static void Teleport(Vector3 p)
    {
        var player = FindAnyObjectByType<Cube_Player_Movement>();
        if (player == null) return;
        Terrain t = Terrain.activeTerrain;
        if (t != null) p.y = t.SampleHeight(p) + t.transform.position.y + 1.5f;
        var rb = player.GetComponent<Rigidbody>();
        player.transform.position = p;
        if (rb != null) { rb.position = p; rb.linearVelocity = Vector3.zero; }
        Physics.SyncTransforms();
    }

    static void Look(float yaw)
    {
        var cam = FindAnyObjectByType<ThirdPerson_Camera>();
        if (cam == null) return;
        var bf = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
        cam.GetType().GetField("yaw", bf)?.SetValue(cam, yaw);
        cam.GetType().GetField("pitch", bf)?.SetValue(cam, 5f);
    }
}

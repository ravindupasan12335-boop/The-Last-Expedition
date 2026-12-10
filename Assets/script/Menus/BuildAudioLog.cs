using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

/// <summary>
/// Sound test for a BUILT game (does nothing unless started with -tleAudioLog file.txt):
///   "The Last Expedition.exe" -tleAudioLog G:/x/audio.txt [-tleNewGame | -tleMap] [-tleSeconds 120]
///       [-tleStorm Thunderstorm|Rain|DryThunder] [-tleVoice S04_C1]   (both started 10 s after the map is playing)
/// With -tleNewGame it presses NEW GAME on the main menu by itself. Every 0.5 s it writes which AudioSources can be
/// heard (playing and not held by the listener pause), the REAL loudness of the game's mixed output (dB, from the
/// listener: -inf = silence), the cutscene / intro / pause state and the weather, then quits.
/// </summary>
public class BuildAudioLog : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (Application.isEditor || Arg("-tleAudioLog", "").Length == 0) return;
        if (FindAnyObjectByType<BuildAudioLog>() != null) return;
        var go = new GameObject("Build Audio Log");
        DontDestroyOnLoad(go);
        go.AddComponent<BuildAudioLog>();
    }

    static string Arg(string name, string fallback)
    {
        var a = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(a, name);
        return i >= 0 && i + 1 < a.Length ? a[i + 1] : (i >= 0 ? "1" : fallback);
    }

    IEnumerator Start()
    {
        string file = Arg("-tleAudioLog", "");
        float seconds = float.TryParse(Arg("-tleSeconds", "120"), out float s) ? s : 120f;
        var sb = new StringBuilder();
        if (Environment.GetCommandLineArgs().Contains("-tleNewGame"))
        {
            yield return new WaitForSecondsRealtime(3f);
            var menu = FindAnyObjectByType<MainMenu>();
            var m = typeof(MainMenu).GetMethod("Play", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            if (menu != null && m != null) { m.Invoke(menu, new object[] { false }); sb.AppendLine("pressed NEW GAME"); }
            else sb.AppendLine("main menu not found");
        }
        else if (Environment.GetCommandLineArgs().Contains("-tleMap"))
        {
            yield return new WaitForSecondsRealtime(3f);
            UnityEngine.SceneManagement.SceneManager.LoadScene("MAP_Udula");
            sb.AppendLine("loaded MAP_Udula");
        }
        string storm = Arg("-tleStorm", ""), voice = Arg("-tleVoice", "");
        float mapPlaying = -1f;
        bool stormDone = storm.Length == 0, voiceDone = voice.Length == 0;
        var buf = new float[1024];
        float t0 = Time.realtimeSinceStartup;
        string last = null;
        while (Time.realtimeSinceStartup - t0 < seconds)
        {
            var heard = FindObjectsByType<AudioSource>(FindObjectsSortMode.None)
                .Where(a => a.isPlaying && a.volume > 0.001f && (a.ignoreListenerPause || !AudioListener.pause))
                .Select(a => $"{a.name}:{(a.clip ? a.clip.name : "?")}{(a.ignoreListenerPause ? "(ignPause)" : "")} v{a.volume:0.00}{(a.spatialBlend > 0.5f ? " 3D" : "")}{(a.mute ? " MUTED" : "")}{(a.name == "Cutscene Video" ? $" ts{a.timeSamples} pr{a.priority}" : "")}")
                .OrderBy(x => x).ToArray();
            string vid = string.Join(" ", FindObjectsByType<UnityEngine.Video.VideoPlayer>(FindObjectsSortMode.None).Select(v => $"[video t {v.time:0.0} frame {v.frame} playing {v.isPlaying} mode {v.timeUpdateMode}]"));
            string state = vid + $" cut {CutscenePlayer.IsPlaying} intro {WakeUpIntro.Playing} ending {GameEnding.Playing} listenerPause {AudioListener.pause} vol {AudioListener.volume:0.00} timeScale {Time.timeScale}";
            // Loudness of what actually comes out of the speakers (both channels).
            float sum = 0f; int n = 0;
            for (int ch = 0; ch < 2; ch++) { AudioListener.GetOutputData(buf, ch); foreach (float x in buf) sum += x * x; n += buf.Length; }
            float rms = Mathf.Sqrt(sum / Mathf.Max(1, n));
            string db = rms > 1e-6f ? (20f * Mathf.Log10(rms)).ToString("0") + "dB" : "SILENT";

            // Weather
            var wd = WeatherDirector.Instance;
            string weather = wd != null ? $" storm {wd.CurrentStorm} wType {(wd.weather != null ? wd.weather.currentWeather.ToString() : "?")} rainHeard {WeatherAudio.RainHeard:0.00} thunder {WeatherAudio.LastThunder} fog {RenderSettings.fogDensity:0.0000}" : "";

            // Forced storm / voice line 10 s after the map is playing
            bool inMap = FindAnyObjectByType<Cube_Player_Movement>() != null && Time.timeScale > 0f && !CutscenePlayer.IsPlaying;
            if (inMap && mapPlaying < 0f) mapPlaying = Time.realtimeSinceStartup;
            if (mapPlaying > 0f && Time.realtimeSinceStartup - mapPlaying > 10f)
            {
                if (!stormDone && wd != null && Enum.TryParse(storm, out WeatherDirector.Storm st)) { wd.StartStorm(st); sb.AppendLine($"started storm {st}"); stormDone = true; }
                if (!voiceDone) { StoryVoice.Test(voice); sb.AppendLine($"asked StoryVoice for {voice}"); voiceDone = true; }
            }

            var ls = FindObjectsByType<AudioListener>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            string listeners = $" listeners[{string.Join(",", ls.Select(l => $"{l.name}{(l.isActiveAndEnabled ? "" : "(off)")}"))}]";
            string line = state + listeners + weather + " | " + string.Join(", ", heard);
            sb.AppendLine($"{Time.realtimeSinceStartup - t0,6:0.0}s {db,7} {line}");
            last = line;
            try { File.WriteAllText(file, sb.ToString()); } catch { }
            yield return new WaitForSecondsRealtime(0.5f);
        }
        Application.Quit();
    }
}

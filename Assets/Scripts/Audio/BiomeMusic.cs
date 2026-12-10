using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Background music for the map (Desktop\Sound Effects\Background Music, BGM.txt). Plays through SoundMusic, so the
/// Music Volume setting and Music Sound Areas (higher priority) still work.
///   Day                  Music/Day         (Coastline, Seeds)           every area except the temple
///   Night                Music/Night       (Forever Beyond, Epic Panorama) every area except the temple
///   Night on the beach   Music/BeachNight  (Time for Bed) most of the time; the two night songs can still come.
///                        It only STARTS on the beach, keeps playing into the jungle next to it.
///   Rain / thunderstorm / dry thunder   Music/Storm (Subtle Motion, See You There)
///   Temple               Music/Temple      (I Can't See, The Unseen - their sudden spikes evened out)
/// A track plays to its end, then 1:30 of silence before the next one (picked for where / when the player is then).
/// Only a track that no longer fits is faded out early: walking into / out of the temple, a storm starting, leaving
/// the beach side with the beach song. Then the right music comes after a short pause instead.
/// The music goes down while someone speaks (story voice lines, radio calls), and stops for cutscenes, the ending
/// and death. Test: Tools > Audio > Music.
/// </summary>
[DefaultExecutionOrder(65)]
public class BiomeMusic : MonoBehaviour
{
    public enum Kind { None, Day, Night, BeachNight, Storm, Temple }

    public static bool Enabled = true;
    public static float Volume = 0.5f;                 // under the game sounds
    public static float DuckedVolume = 0.4f;           // x Volume while someone speaks
    public static float GapSeconds = 90f;              // after a track ends
    public static float FirstTrackAfter = 40f;         // after the map loads
    public static float SwitchPause = 15f;             // after a track that no longer fits was faded out
    public static float BeachSongChance = 0.7f;        // night on the beach: Time for Bed, else a night song

    static BiomeMusic instance;
    static bool hooked;

    Kind playingKind = Kind.None;
    AudioClip playing;
    float endsAt, nextAt, nextCheck;
    bool ducked, stopped;
    Cube_Player_Movement player;

    public static Kind Playing => instance != null ? instance.playingKind : Kind.None;
    public static string NowPlaying => instance != null && instance.playing != null ? instance.playing.name : "(silence)";
    public static float SecondsToNext => instance != null ? Mathf.Max(0f, instance.nextAt - Time.unscaledTime) : -1f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { instance = null; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        Ready();
        if (hooked) return;
        hooked = true;
        SceneManager.sceneLoaded += (s, m) => { if (Application.isPlaying) Ready(); };
    }

    static void Ready()
    {
        if (instance != null || !Application.isPlaying) return;
        if (FindAnyObjectByType<Cube_Player_Movement>() == null) return;   // the main menu has its own music
        instance = new GameObject("Biome Music").AddComponent<BiomeMusic>();
    }

    void Start() { nextAt = Time.unscaledTime + FirstTrackAfter; }

    void OnDestroy()
    {
        SoundMusic.Release(this, 2f);
        if (instance == this) instance = null;
    }

    static string Folder(Kind k) => "Music/" + k;

    // ------------------------------------------------------------------ where / when

    Vector3 Pos => player != null ? player.transform.position : AreaAudio.ListenerPosition;

    bool InTemple(Vector3 p) => AreaAudio.Inside(AreaAudio.Area.Temple, p) > 0.5f || TempleQuestArea.Contains(TempleQuestArea.Role.Temple, p, 0f);
    static bool Storming()
    {
        var w = WeatherDirector.Instance;
        return w != null && w.CurrentStorm != WeatherDirector.Storm.None && !w.StormClearing;
    }
    static bool Night() => NightClock.Darkness() > 0.5f;
    bool OnBeach(Vector3 p) => AreaAudio.Inside(AreaAudio.Area.Beach, p) > 0.5f;
    bool BeachSide(Vector3 p) => AreaAudio.Inside(AreaAudio.Area.Beach, p) + AreaAudio.Inside(AreaAudio.Area.Jungle, p) > 0.3f;

    /// <summary>What should start now.</summary>
    Kind Want(Vector3 p)
    {
        if (InTemple(p)) return Kind.Temple;
        if (Storming()) return Kind.Storm;
        if (Night()) return OnBeach(p) && Random.value < BeachSongChance ? Kind.BeachNight : Kind.Night;
        return Kind.Day;
    }

    /// <summary>The track playing doesn't fit any more (fade it out early)?</summary>
    bool Misfit(Vector3 p)
    {
        bool temple = InTemple(p);
        if (temple != (playingKind == Kind.Temple)) return true;
        if (!temple && Storming() && playingKind != Kind.Storm) return true;
        if (playingKind == Kind.BeachNight && !BeachSide(p)) return true;
        return false;
    }

    // ------------------------------------------------------------------ playing

    void Update()
    {
        if (Time.unscaledTime < nextCheck) return;
        nextCheck = Time.unscaledTime + 0.25f;
        if (player == null) player = FindAnyObjectByType<Cube_Player_Movement>();
        float now = Time.unscaledTime;

        // no music in cutscenes, the ending, or when dead
        var s = SurvivalStats.Instance;
        bool hold = !Enabled || CutscenePlayer.IsPlaying || WakeUpIntro.Playing || GameEnding.Playing || (s != null && s.IsDead);
        if (hold)
        {
            if (playing != null) Stop(2f);
            nextAt = Mathf.Max(nextAt, now + 10f);
            return;
        }

        Vector3 p = Pos;
        if (playing != null)
        {
            if (now >= endsAt) { Stop(3f); nextAt = now + GapSeconds; return; }
            if (Misfit(p)) { Stop(Storming() ? 6f : 4f); nextAt = now + (Storming() && !InTemple(p) ? 6f : SwitchPause); return; }
            bool duck = PlayerVoice.Speaking || StoryVoice.Busy;
            if (duck != ducked) { ducked = duck; SoundMusic.Request(this, playing, TrackVolume(), 0, 1.5f); }
            return;
        }
        if (now >= nextAt) Play(Want(p));
    }

    float TrackVolume() => Volume * (ducked ? DuckedVolume : 1f);

    void Play(Kind k)
    {
        AudioClip c = SoundBank.Pick(Folder(k));
        if (c == null && k == Kind.BeachNight) { k = Kind.Night; c = SoundBank.Pick(Folder(k)); }
        if (c == null) { nextAt = Time.unscaledTime + 10f; return; }
        playing = c; playingKind = k; stopped = false;
        ducked = PlayerVoice.Speaking || StoryVoice.Busy;
        SoundMusic.Request(this, c, TrackVolume(), 0, 3f);
        endsAt = Time.unscaledTime + c.length - 3f;   // the last 3 s fade out
    }

    void Stop(float fade)
    {
        if (stopped && playing == null) return;
        SoundMusic.Release(this, fade);
        playing = null; playingKind = Kind.None; stopped = true;
    }

    // ------------------------------------------------------------------ tests (Tools > Audio > Music)

    public static void Test(Kind k)
    {
        Ready();
        if (instance == null) { Debug.LogWarning("Biome Music: needs Play mode in a scene with the player."); return; }
        instance.Stop(1f);
        if (k == Kind.None) { instance.nextAt = Time.unscaledTime + GapSeconds; return; }
        instance.Play(k);
    }

    public static void Skip() { if (instance != null) { instance.Stop(2f); instance.nextAt = Time.unscaledTime + 3f; } }

    public static string Status()
    {
        if (instance == null) return "Biome Music: not running (no player in this scene).";
        Vector3 p = instance.Pos;
        return $"Biome Music: playing {NowPlaying} ({Playing}), next pick in {SecondsToNext:0}s. Here now: " +
               $"temple {instance.InTemple(p)}, storm {Storming()}, night {Night()} (darkness {NightClock.Darkness():0.00}), beach {instance.OnBeach(p)}. " +
               $"Would pick: {instance.Want(p)}. Ducked {instance.ducked}. Tracks: Day {SoundBank.Count("Music/Day")}, Night {SoundBank.Count("Music/Night")}, " +
               $"BeachNight {SoundBank.Count("Music/BeachNight")}, Storm {SoundBank.Count("Music/Storm")}, Temple {SoundBank.Count("Music/Temple")}. Music Volume setting {SoundMusic.MusicVolume:0.00}.";
    }
}

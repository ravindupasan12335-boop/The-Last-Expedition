using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Gives the temple's doors, lever and traps their sounds (Resources/Audio/Temple/...) when a scene loads, and
/// times the doors to them. It only fills sound slots that are empty, so a clip set by hand in the Inspector wins.
///
///   Pressure plates      click as they sink                         Temple/Traps/PressurePlate
///   Arrow wall           mechanism + release on every volley         Temple/Traps/ArrowWall (random)
///   Fire traps           sizzle while warming up (warm-up stretched to match), roaring loop, dying out at the end
///   Spinning traps       each trap its own whirring loop             Temple/Traps/Spinning (random per trap)
///   Swinging traps       heavy whoosh + chain rattle together on each swing down (random each time)
///   Lever                flick down to open, back up to close        Temple/Lever/Flick, Temple/Lever/Back
///   Lever door           one opening/closing sound, the door's speed set so it moves exactly as long
///   Key door (4 keys)    one leaf opens, then the other, in time with the sound
///   Front / back gates   their own opening and closing sounds (back gate = the one that stays open), swing timed to them
/// </summary>
public static class TempleAudio
{
    const string F = "Temple/";

    /// <summary>Volume of the swinging traps' whoosh + chain.</summary>
    public static float SwingVolume = 0.85f;

    // How long the moving part of each sound lasts (seconds): the doors move this long
    const float SingleDoorMove = 4.6f;
    const float GateMove = 4.8f;
    const float FireSizzle = 1.6f;

    static bool hooked;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        Fill();
        if (hooked) return;
        hooked = true;
        SceneManager.sceneLoaded += (s, m) => { if (Application.isPlaying) Fill(); };
    }

    // ------------------------------------------------------------------ Swinging traps

    class SwingState { public AudioSource src; public AudioClip next; public float lead; public bool armed = true; }
    static readonly System.Collections.Generic.Dictionary<Component, SwingState> swings = new System.Collections.Generic.Dictionary<Component, SwingState>();
    static readonly System.Collections.Generic.Dictionary<AudioClip, float> peaks = new System.Collections.Generic.Dictionary<AudioClip, float>();

    /// <summary>
    /// Called by a swinging trap every physics step while it swings: <paramref name="toBottom"/> = seconds until the
    /// weight next rushes through the bottom, <paramref name="amplitude"/> = how far it swings (degrees).
    /// Starts a random whoosh early by exactly the time to its loudest moment, plus a random chain rattle, on a sound
    /// source riding on the weight (each pass plays over the last one's tail, nothing is cut off).
    /// </summary>
    public static void Swing(Component trap, Transform weight, float toBottom, float amplitude, float volume, float range)
    {
        if (!Application.isPlaying || trap == null || weight == null) return;
        if (!swings.TryGetValue(trap, out SwingState s) || s.src == null)
        {
            s = new SwingState();
            s.src = weight.gameObject.AddComponent<AudioSource>();
            s.src.playOnAwake = false;
            s.src.spatialBlend = 1f;
            s.src.dopplerLevel = 0f;
            s.src.minDistance = 3f;
            s.src.maxDistance = Mathf.Max(8f, range);
            s.src.rolloffMode = AudioRolloffMode.Custom;
            s.src.SetCustomCurve(AudioSourceCurveType.CustomRolloff, Sfx.Rolloff(s.src.minDistance / s.src.maxDistance));
            swings[trap] = s;
        }
        if (s.next == null)
        {
            s.next = One("Traps/Whoosh");
            s.lead = PeakTime(s.next);
        }
        if (s.next == null) return;

        if (toBottom > s.lead + 0.15f) s.armed = true;                              // on its way back up: ready for the next pass
        if (!s.armed || toBottom > s.lead) return;
        s.armed = false;
        if (amplitude < 12f) return;                                                 // still building up: barely moving

        float v = volume * SwingVolume * Mathf.Clamp01(amplitude / 45f) * Sfx.MasterVolume;

        float p = Random.Range(0.95f, 1.05f);
        SoundControl.PlayOneShot(s.src, s.next, v, p);
        AudioClip chain = One("Traps/Chain");
        if (chain != null) SoundControl.PlayOneShot(s.src, chain, v * 0.8f, p);
        s.next = One("Traps/Whoosh");
        s.lead = PeakTime(s.next);
    }

    // Seconds from the start of a clip to its loudest moment (measured once per clip)
    static float PeakTime(AudioClip clip)
    {
        if (clip == null) return 0.4f;
        if (peaks.TryGetValue(clip, out float t)) return t;
        t = 0.4f;
        try
        {
            if (clip.loadState != AudioDataLoadState.Loaded) clip.LoadAudioData();
            var data = new float[clip.samples * clip.channels];
            if (clip.GetData(data, 0))
            {
                int win = Mathf.Max(1, clip.frequency / 50) * clip.channels;          // 20 ms windows
                double best = -1;
                for (int i = 0; i + win <= data.Length; i += win)
                {
                    double e = 0;
                    for (int j = i; j < i + win; j++) e += data[j] * data[j];
                    if (e > best) { best = e; t = (float)(i / clip.channels) / clip.frequency; }
                }
            }
        }
        catch (System.Exception) { }
        peaks[clip] = t;
        return t;
    }

    /// <summary>A swinging trap's whoosh and chain at one spot (for testing).</summary>
    public static void SwingPass(Vector3 at, float volume, float range)
    {
        if (!Application.isPlaying) return;
        float v = volume * SwingVolume;
        float pitch = Random.Range(0.92f, 1.06f);
        Sfx.Play(F + "Traps/Whoosh", at, v, pitch, 0.03f, 3f, range, 1f);
        Sfx.Play(F + "Traps/Chain", at, v * 0.8f, 1f, 0.06f, 3f, range, 1f);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { swings.Clear(); peaks.Clear(); }

    /// <summary>A door / gate sound at a spot: full volume within 5 m, fading out by 45 m.</summary>
    public static void PlayAt(AudioClip clip, Vector3 at, float volume)
    {
        if (clip != null && Application.isPlaying) Sfx.PlayClip(clip, at, volume, 1f, 0f, 5f, 45f, 1f);
    }

    /// <summary>The middle of a door's visible parts (its leaves), wherever its own pivot is.</summary>
    public static Vector3 DoorPoint(Component door)
    {
        if (door == null) return Vector3.zero;
        bool any = false;
        Bounds b = default;
        foreach (var r in door.GetComponentsInChildren<Renderer>())
        {
            if (!r.enabled || r is ParticleSystemRenderer) continue;
            if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
        }
        return any ? b.center : door.transform.position;
    }

    static AudioClip One(string folder) => SoundBank.Count(F + folder) > 0 ? SoundBank.Pick(F + folder) : null;

    static T[] All<T>() where T : Object => Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None);

    /// <summary>Fills the empty sound slots of every temple door / lever / trap in the open scenes.</summary>
    public static void Fill()
    {
        if (!Application.isPlaying) return;

        foreach (var p in All<TemplePressurePlate>())
            if (p.pressSound == null) p.pressSound = One("Traps/PressurePlate");

        foreach (var w in All<TempleArrowWall>())
            if (w.volleySounds == null || w.volleySounds.Length == 0) w.volleySounds = SoundBank.Clips(F + "Traps/ArrowWall");

        foreach (var t in All<TempleFireTrap>())
        {
            if (t.warmUpSound == null)
            {
                t.warmUpSound = One("Traps/Fire/Sizzle");
                if (t.warmUpSound != null) t.warmUpTime = Mathf.Max(t.warmUpTime, FireSizzle);   // sizzle, then the flame
            }
            if (t.fireLoop == null) t.fireLoop = One("Traps/Fire/Loop");
            if (t.extinguishSound == null) t.extinguishSound = One("Traps/Fire/Out");
        }

        AudioClip[] spins = SoundBank.Clips(F + "Traps/Spinning");
        int k = Random.Range(0, 10);
        foreach (var t in All<TempleSpinningTrap>())
            if (t.spinLoop == null && spins.Length > 0) t.spinLoop = spins[k++ % spins.Length];   // neighbours sound different

        foreach (var l in All<TempleLever>())
        {
            if (l.pullSound == null) l.pullSound = One("Lever/Flick");
            if (l.pullBackSound == null) l.pullBackSound = One("Lever/Back");
        }

        foreach (var d in All<TempleRingDoor>())
        {
            if (d.moveSound != null) continue;
            d.moveSound = One("Doors/Single");
            if (d.moveSound == null) continue;
            d.loopMoveSound = false;                                        // the same sound opening and closing
            if (d.Rise > 0.01f) d.speed = d.Rise / SingleDoorMove;           // moves exactly as long as it sounds
        }

        foreach (var d in All<TempleRingDoubleDoor>())
        {
            if (d.openSound != null) continue;
            d.openSound = One("Doors/KeyDoor");
            if (d.openSound != null) d.leavesOneByOne = true;               // one door, then the other, like the sound
        }

        foreach (var g in All<TempleGateOpener>())
        {
            string side = g.stayOpen ? "Back" : "Front";                     // the back gate is the one that stays open
            AudioClip open = One("Doors/" + side + "Open"), close = One("Doors/" + side + "Close");
            if (g.door != null)
            {
                if (g.door.openSound == null) g.door.openSound = open;
                if (g.door.closeSound == null) g.door.closeSound = close;
                g.door.openSpeed = g.door.openAngle / GateMove;
            }
            else
            {
                if (g.openSound == null) g.openSound = open;
                if (g.closeSound == null) g.closeSound = close;
                g.openSpeed = g.openAngle / GateMove;
            }
        }
    }
}

using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A painted area of the map with its own sound. Made with Tools > The Last Expedition > Sound > Sound Painter.
///   AMBIENT: surrounding sounds (wind, birds, water...) while the player is inside - looping or every few seconds,
///            from the sound sources clicked into the area (3D) or all around (2D). Can be day / night / hours only.
///   MUSIC:   the background music changes to this track (crossfade) when the player walks in or picks up an item.
///   VOICE:   the player's voice line (+ subtitles, if on) when they reach the place or pick up an item. Plays once.
/// The area is made of painted circles (Blobs) - the player is inside if they stand in any of them.
/// </summary>
public class SoundArea : MonoBehaviour
{
    public enum Kind { Ambient, Music, Voice }
    public enum TimeFilter { Always, DayOnly, NightOnly, Hours }
    public enum Trigger { EnterArea, PickUpItem }

    [System.Serializable]
    public class Blob
    {
        [Tooltip("Centre, relative to this object.")] public Vector3 center;
        [Min(0.5f)] public float radius = 8f;
    }

    [System.Serializable]
    public class SubtitleLine
    {
        [Tooltip("Who speaks (shown above the line). Empty = no name.")]
        public string speaker = "";
        [TextArea(1, 3)] public string text = "";
        [Tooltip("Shows this many seconds after the voice starts.")]
        [Min(0f)] public float atSeconds;
        [Tooltip("Stays this long (seconds). 0 = until the next line / the end of the clip.")]
        [Min(0f)] public float seconds;
    }

    public Kind kind = Kind.Ambient;

    [Header("Area")]
    public List<Blob> blobs = new List<Blob>();
    [Tooltip("How far above / below the painted circles still counts as inside (m).")]
    [Min(0.5f)] public float height = 25f;
    [Tooltip("Music only: the whole map (the default music, plays everywhere).")]
    public bool wholeMap;

    [Header("Sound")]
    [Tooltip("One is picked at random each time (Voice with Play In Order: all of them, Element 0 first).")]
    public AudioClip[] clips = new AudioClip[0];
    [Range(0f, 1f)] public float volume = 0.8f;
    [Tooltip("Fade in / out time (seconds).")]
    [Min(0f)] public float fadeSeconds = 2f;
    [Tooltip("Waits this long after the player comes in before playing (seconds).")]
    [Min(0f)] public float startDelay;

    [Header("When")]
    public TimeFilter time = TimeFilter.Always;
    [Tooltip("Hours mode: plays from this clock hour (sunrise = 6:00)...")]
    [Range(0f, 24f)] public float fromHour = 18f;
    [Tooltip("...until this hour (can wrap past midnight).")]
    [Range(0f, 24f)] public float toHour = 6f;

    [Header("Ambient")]
    [Tooltip("Loops without a break. Off = plays a clip every Interval seconds.")]
    public bool loop = true;
    public Vector2 interval = new Vector2(6f, 15f);
    [Tooltip("Where the sound comes from (click them into the area). None = all around the player (2D).")]
    public List<Vector3> sources = new List<Vector3>();
    [Tooltip("A sound source is heard up to this far (m).")]
    [Min(1f)] public float hearDistance = 30f;

    [Header("Music / Voice trigger")]
    public Trigger trigger = Trigger.EnterArea;
    [Tooltip("PickUpItem: the inventory item or story item name (e.g. \"Radio Script\", \"Fuse\").")]
    public string itemName = "";
    [Tooltip("Music: goes back to the previous music when the player leaves the area.")]
    public bool stopWhenLeaving = true;
    [Tooltip("Music: higher wins when two music areas overlap.")]
    public int priority;
    [Tooltip("Voice: only ever plays once.")]
    public bool playOnce = true;
    [Tooltip("Voice: plays ALL the clips one after another (Element 0, 1, 2...) instead of one random clip.")]
    public bool playInOrder;
    [Tooltip("Voice, In Order: pause between two clips (seconds). X = shortest, Y = longest; a random time in between each gap. Same numbers = always that long.")]
    public Vector2 gapBetweenClips = new Vector2(0.5f, 0.5f);
    [Tooltip("Voice, In Order: own pause BEFORE each clip (seconds), matched by element number. Leave empty to use Gap Between Clips. Element 0 = before the first clip (after Start Delay).")]
    public float[] clipDelays = new float[0];

    [Header("Subtitles (voice)")]
    public bool showSubtitles = true;
    public List<SubtitleLine> subtitles = new List<SubtitleLine>();
    [Tooltip("Look of the subtitles (empty = the Subtitles style).")]
    public StoryMessageStyle subtitleStyle;

    // ------------------------------------------------------------------ runtime

    public bool PlayerInside { get; private set; }
    public bool Triggered { get; private set; }

    bool voiceRunning;
    /// <summary>A voice line (or the in-order voice clips) is still playing.</summary>
    public bool VoiceBusy => voiceRunning || (voice != null && voice.isPlaying);
    /// <summary>Stops the area from playing its voice by itself (something else, e.g. the wake-up intro, plays it).</summary>
    public void HoldBack() => Triggered = true;
    /// <summary>Plays the voice now and marks it played.</summary>
    public void PlayVoiceNow() { Triggered = true; PlayVoice(); }

    Transform player;
    InventoryItemCounter counter;
    int itemBaseline = -1;
    float nextCheck, enteredAt = -1f, nextOneShot, fade;
    readonly List<AudioSource> sourcesRt = new List<AudioSource>();
    AudioSource voice;
    static DayNightCycle dayNight;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { dayNight = null; sky = null; }

    /// <summary>Clock hour now (sunrise = 6:00), -1 without a day/night cycle.</summary>
    public static float ClockHour
    {
        get
        {
            if (dayNight == null) dayNight = FindAnyObjectByType<DayNightCycle>();
            return dayNight == null ? -1f : Mathf.Repeat(6f + dayNight.CycleProgress * 24f, 24f);
        }
    }

    static DynamicSkyController sky;

    /// <summary>Night now: the day/night cycle, else the sky, else the sun (directional light) pointing up = below the horizon.</summary>
    public static bool IsNightNow
    {
        get
        {
            if (dayNight == null) dayNight = FindAnyObjectByType<DayNightCycle>();
            if (dayNight != null) return dayNight.IsNight;
            if (sky == null) sky = FindAnyObjectByType<DynamicSkyController>();
            if (sky != null && sky.isActiveAndEnabled) return sky.NightFactor > 0.5f;
            Light sun = RenderSettings.sun;
            return sun != null && sun.isActiveAndEnabled && sun.transform.forward.y > 0.05f;
        }
    }

    public bool TimeOk()
    {
        switch (time)
        {
            case TimeFilter.DayOnly: return !IsNightNow;
            case TimeFilter.NightOnly: return IsNightNow;
            case TimeFilter.Hours:
                float h = ClockHour;
                if (h < 0f) return true;   // no day/night cycle running: no clock
                return fromHour <= toHour ? h >= fromHour && h < toHour : h >= fromHour || h < toHour;
            default: return true;
        }
    }

    public bool Contains(Vector3 p)
    {
        if (wholeMap) return true;
        foreach (Blob b in blobs)
        {
            Vector3 c = transform.TransformPoint(b.center);
            float dx = p.x - c.x, dz = p.z - c.z;
            if (dx * dx + dz * dz <= b.radius * b.radius && Mathf.Abs(p.y - c.y) <= height) return true;
        }
        return false;
    }

    AudioClip PickClip()
    {
        if (clips == null || clips.Length == 0) return null;
        var ok = new List<AudioClip>();
        foreach (var c in clips) if (c != null) ok.Add(c);
        return ok.Count == 0 ? null : ok[Random.Range(0, ok.Count)];
    }

    void Start()
    {
        if (kind == Kind.Ambient) BuildAmbientSources();
    }

    void BuildAmbientSources()
    {
        if (sources.Count == 0) sourcesRt.Add(MakeSource(transform.position, false));
        else foreach (Vector3 s in sources) sourcesRt.Add(MakeSource(transform.TransformPoint(s), true));
    }

    AudioSource MakeSource(Vector3 at, bool spatial)
    {
        var go = new GameObject(spatial ? "Sound Source" : "Sound (2D)");
        go.transform.SetParent(transform, false);
        go.transform.position = at;
        var a = go.AddComponent<AudioSource>();
        a.playOnAwake = false;
        a.spatialBlend = spatial ? 1f : 0f;
        a.rolloffMode = AudioRolloffMode.Linear;
        a.minDistance = Mathf.Min(3f, hearDistance * 0.2f);
        a.maxDistance = hearDistance;
        a.dopplerLevel = 0f;
        a.volume = 0f;
        return a;
    }

    void Update()
    {
        if (player == null)
        {
            var p = FindAnyObjectByType<Cube_Player_Movement>();
            if (p == null) return;
            player = p.transform;
        }

        if (Time.time >= nextCheck)
        {
            nextCheck = Time.time + 0.1f;
            bool inside = Contains(player.position) && TimeOk();
            if (inside && !PlayerInside) enteredAt = Time.time;
            PlayerInside = inside;
        }
        bool ready = PlayerInside && Time.time - enteredAt >= startDelay;

        switch (kind)
        {
            case Kind.Ambient: UpdateAmbient(ready); break;
            case Kind.Music: UpdateMusic(ready); break;
            case Kind.Voice: UpdateVoice(ready); break;
        }
    }

    // ---- ambient
    void UpdateAmbient(bool on)
    {
        float step = fadeSeconds > 0f ? Time.deltaTime / fadeSeconds : 1f;
        fade = Mathf.MoveTowards(fade, on ? 1f : 0f, step);
        foreach (AudioSource a in sourcesRt)
        {
            if (a == null) continue;
            a.volume = volume * fade;
            if (loop)
            {
                if (fade > 0f && !a.isPlaying) { a.clip = PickClip(); a.loop = true; if (a.clip != null) a.Play(); }
                else if (fade <= 0f && a.isPlaying) a.Stop();
            }
        }
        if (!loop && on && Time.time >= nextOneShot)
        {
            nextOneShot = Time.time + Random.Range(Mathf.Min(interval.x, interval.y), Mathf.Max(interval.x, interval.y));
            AudioSource a = sourcesRt.Count > 0 ? sourcesRt[Random.Range(0, sourcesRt.Count)] : null;
            AudioClip c = PickClip();
            if (a != null && c != null) { a.loop = false; a.clip = c; a.volume = volume; a.Play(); }
        }
    }

    // ---- music
    void UpdateMusic(bool inside)
    {
        if (trigger == Trigger.PickUpItem)
        {
            if (!Triggered && ItemPicked()) { Triggered = true; SoundMusic.Request(this, PickClip(), volume, priority, fadeSeconds); }
            return;
        }
        bool want = inside;
        if (want && !Triggered) { Triggered = true; SoundMusic.Request(this, PickClip(), volume, priority, fadeSeconds); }
        else if (!want && Triggered && stopWhenLeaving) { Triggered = false; SoundMusic.Release(this, fadeSeconds); }
    }

    // ---- voice
    void UpdateVoice(bool inside)
    {
        if (Triggered && playOnce) return;
        bool fire = trigger == Trigger.EnterArea ? inside : ItemPicked() && TimeOk();
        if (!fire) { if (!playOnce && trigger == Trigger.EnterArea && Triggered && !PlayerInside) Triggered = false; return; }
        if (Triggered) return;
        Triggered = true;
        PlayVoice();
    }

    public void PlayVoice()
    {
        if (playInOrder) { StopAllCoroutines(); voiceRunning = true; StartCoroutine(PlayVoiceInOrder()); return; }
        AudioClip c = PickClip();
        float length = c != null ? c.length : 0f;
        if (c != null)
        {
            if (voice == null)
            {
                voice = gameObject.AddComponent<AudioSource>();
                voice.playOnAwake = false;
                voice.spatialBlend = 0f;
                voice.priority = 10;   // dialogue: never dropped for other sounds
            }
            voice.clip = c;
            voice.volume = volume;
            voice.Play();
        }
        if (showSubtitles && SoundSettings.SubtitlesOn) Subtitles.Play(subtitles, length, subtitleStyle);
    }

    /// <summary>Pause before clip i (in order mode): its own Clip Delay if set, else Gap Between Clips (none before the first).</summary>
    float DelayBefore(int i)
    {
        if (clipDelays != null && i < clipDelays.Length) return Mathf.Max(0f, clipDelays[i]);
        if (i == 0) return 0f;
        return Random.Range(Mathf.Min(gapBetweenClips.x, gapBetweenClips.y), Mathf.Max(gapBetweenClips.x, gapBetweenClips.y));
    }

    System.Collections.IEnumerator PlayVoiceInOrder()
    {
        var list = new List<AudioClip>();
        if (clips != null) foreach (var c in clips) list.Add(c);
        // Work the whole timeline out first, so subtitles (At Seconds = from the first clip's start) know the total length.
        var delays = new float[list.Count];
        float total = 0f;
        for (int i = 0; i < list.Count; i++)
        {
            delays[i] = DelayBefore(i);
            if (list[i] != null) total += delays[i] + list[i].length;
        }
        if (showSubtitles && SoundSettings.SubtitlesOn) Subtitles.Play(subtitles, total, subtitleStyle);

        if (voice == null)
        {
            voice = gameObject.AddComponent<AudioSource>();
            voice.playOnAwake = false;
            voice.spatialBlend = 0f;
            voice.priority = 10;   // dialogue: never dropped for other sounds
        }
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i] == null) continue;   // empty element: skipped
            if (delays[i] > 0f) yield return new WaitForSeconds(delays[i]);
            voice.clip = list[i];
            voice.volume = volume;
            voice.Play();
            while (voice != null && voice.isPlaying) yield return null;   // next one after this one ends
        }
        voiceRunning = false;
    }

    bool ItemPicked()
    {
        if (string.IsNullOrWhiteSpace(itemName)) return false;
        string n = itemName.Trim();
        foreach (StoryItem s in StoryItem.All)
            if (s != null && s.Collected && string.Equals(s.Title, n, System.StringComparison.OrdinalIgnoreCase)) return true;
        if (counter == null) counter = FindAnyObjectByType<InventoryItemCounter>();
        if (counter == null) return false;
        int now = RadioQuest.OwnedCount(counter, Squash(n));
        if (itemBaseline < 0) { itemBaseline = now; return false; }   // what was already owned doesn't count
        return now > itemBaseline;
    }

    static string Squash(string s)
    {
        var sb = new System.Text.StringBuilder();
        foreach (char ch in s) if (char.IsLetterOrDigit(ch)) sb.Append(char.ToLowerInvariant(ch));
        return sb.ToString();
    }

    void OnDisable()
    {
        if (kind == Kind.Music && Triggered) SoundMusic.Release(this, fadeSeconds);
        PlayerInside = false;
    }

    // ------------------------------------------------------------------ gizmos

    public static Color KindColor(Kind k) =>
        k == Kind.Ambient ? new Color(0.35f, 0.85f, 0.55f) : k == Kind.Music ? new Color(0.65f, 0.5f, 1f) : new Color(1f, 0.7f, 0.3f);

    void OnDrawGizmos()
    {
        Color c = KindColor(kind);
        Gizmos.color = new Color(c.r, c.g, c.b, 0.7f);
        foreach (Blob b in blobs)
        {
            Vector3 p = transform.TransformPoint(b.center);
            const int n = 32;
            Vector3 prev = p + new Vector3(b.radius, 0f, 0f);
            for (int i = 1; i <= n; i++)
            {
                float a = i / (float)n * Mathf.PI * 2f;
                Vector3 q = p + new Vector3(Mathf.Cos(a) * b.radius, 0f, Mathf.Sin(a) * b.radius);
                Gizmos.DrawLine(prev, q); prev = q;
            }
        }
        Gizmos.color = c;
        foreach (Vector3 s in sources)
        {
            Vector3 p = transform.TransformPoint(s);
            Gizmos.DrawSphere(p, 0.4f);
            Gizmos.DrawLine(p, p + Vector3.up * 2f);
        }
    }
}

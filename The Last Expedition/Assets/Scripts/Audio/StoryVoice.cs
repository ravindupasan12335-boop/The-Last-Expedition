using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// The story's voice lines (Desktop\Voice Cuts, scenes 2-11 + Ethan's reactions), played at their moments with subtitles.
///   Clips: Resources/Audio/Voice/Ethan/&lt;id&gt;  and  Resources/Audio/Voice/RescueTeam/&lt;id&gt;  (id = S06_C2 = scene 6, clip 2;
///          X_... = reactions). Walkie / radio noise: Resources/Audio/Walkie/Loss/{Short, Long, Loop}.
///   Ethan speaks through PlayerVoice (his other sounds keep quiet meanwhile). The rescue team comes through the radio
///   (thin, band-passed): from the facility radio in scene 6, from the walkie-talkie in the calls (scenes 9 and 11).
///   A walkie squelch plays at every change of speaker in a call, a static burst when a call comes in, and the
///   signal-loss noise under "Hello? Can you hear me?" (scene 7).
/// Every line plays once per play-through (saved with the game). Lines wait their turn: they never talk over each other,
/// and wait while the game is paused, in a cutscene, dead or reading. Reactions that can't play soon are dropped and may
/// come again later.
///
/// When each line plays (the Voice Lines notes):
///   S02 axe / flashlight / medical supplies picked up (or an axe crafted); C4 on the 2nd ordinary pick-up after the backpack
///   S03 after reading the 1st / 2nd note;   S08 C3 + C6 walking up to the 3rd / 4th note, C4 + C7 after reading them
///   S04 C1 entering the jungle, C2-C4 now and then while walking in it
///   S05 C1 reaching the facility, C2 stepping inside a building there, C3 + C4 walking up to the radio, C5 opening its panel
///   S06 the radio conversation, right after the dial is tuned;  S07 taking the walkie-talkie, then the signal drops
///   S08 C1 (+ sometimes C2) a pick-up in the facility, C5 near another backpack
///   S09 C1 5 s in the swamp, C2 coming up after going under in the swamp, C3 + C4 on its bridges; C5-C8 = walkie call 1
///   S10 C1 seeing the temple, C2 passing a trap, C4 the key hall's double door, C3 near the treasure chamber
///   S11 walkie call 2 (then "Return to the beach" starts, as before)
///   Leopard 1st/2nd/3rd sighting, and a while after the first one the "this place" line; snakes on the 2nd sighting;
///   swamp bridge with an alligator in sight; creepy line after the first night scare, the "again" one after a later scream.
/// Hooks (one line each): PlayerAudio.Pickup(name), CraftFX.Crafted, ScaryAudio.Scream / Sticks, WalkieSignalPoint.Call,
/// RadioTuningDial (no text message when the voice plays), SaveSystem + GameProgress (heard lines).
/// Test: Tools > Audio > Story Voice.
/// </summary>
[DefaultExecutionOrder(64)]
public class StoryVoice : MonoBehaviour
{
    public static bool Enabled = true;
    public static float EthanVolume = 1f;
    public static float RadioVolume = 0.95f;
    public static float NoiseVolume = 0.55f;

    const string EthanF = "Voice/Ethan", RescueF = "Voice/RescueTeam", W = "Walkie/Loss/";
    const string Ethan = "Ethan", Rescue = "Rescue Team", SavePrefix = "storyvoice:";

    // ------------------------------------------------------------------ subtitles (the Voice Lines notes)

    static readonly Dictionary<string, string[]> Text = new Dictionary<string, string[]>
    {
        ["S02_B1"] = new[] { "Wait... that's my backpack!" },
        ["S02_B2"] = new[] { "I need to find something useful before it gets dark." },
        ["S02_C1"] = new[] { "An axe... that might come in handy." },
        ["S02_C2"] = new[] { "A flashlight. Good. I'll need this in the dark." },
        ["S02_C3"] = new[] { "Some medical supplies. Better keep these safe." },
        ["S02_C4"] = new[] { "I should take whatever I can find." },
        ["S03_C1"] = new[] { "What's this? An old note?", "Someone has been here before us.", "Maybe these notes can tell me something about this island.", "I should keep them. They might be important." },
        ["S03_C2"] = new[] { "Another note... Who left all these behind?", "This place seems to have a history.", "There must be something hidden here.", "I need to find out what happened." },
        ["S04_C1"] = new[] { "This jungle is enormous." },
        ["S04_C2"] = new[] { "I hope Ryan and Sophia found somewhere safe." },
        ["S04_C3"] = new[] { "I should follow this path. There might be something ahead." },
        ["S04_C4"] = new[] { "Something doesn't feel right about this place.", "I need to keep moving." },
        ["S05_C1"] = new[] { "Whoa... What happened here?", "This doesn't look like something built recently.", "This looks like some kind of research facility.", "Why would anyone build something like this in the middle of nowhere?", "Maybe there's a communication system inside.", "If I can find a working radio, I might be able to contact someone." },
        ["S05_C2"] = new[] { "There has to be something useful in here." },
        ["S05_C3"] = new[] { "A radio station... Finally, some luck.", "Most of this equipment looks damaged." },
        ["S05_C4"] = new[] { "Maybe I can get it working again." },
        ["S05_C5"] = new[] { "Come on... please work." },
        ["S06_C1"] = new[] { "Okay... I think I've got it.", "Let's see if anyone can hear me.", "Hello? Is anybody receiving this?", "This is Ethan. Can anyone hear me?" },
        ["S06_C2"] = new[] { "Hello? This is the emergency rescue coordination team. Identify yourself." },
        ["S06_C3"] = new[] { "My name is Ethan Cole. Our boat was caught in a storm. I crashed on an island.", "I'm alone... at least, I think I am.", "My friends were with me. Ryan Mitchell and Sophia Blake. I don't know where they are." },
        ["S06_C4"] = new[] { "Ethan, do you know the condition of the other passengers?", "Have you located your companions?", "We need you to stay calm. We are trying to establish your location." },
        ["S06_C5"] = new[] { "No, I haven't found them yet.", "Please, you have to help me find them.", "I'll keep looking. Just don't lose contact with me." },
        ["S06_C6"] = new[] { "We understand. We are sending you a portable communication device. Keep your radio equipment safe and take the walkie-talkie with you.", "Maintain communication whenever possible. We will try to guide you." },
        ["S06_C7"] = new[] { "Understood. I'll take it with me.", "Thank you. I'll keep trying." },
        ["S07_C1"] = new[] { "A walkie-talkie... Good. This will make things easier.", "At least I'm not completely cut off from the outside world.", "I should head deeper into the jungle. Maybe I'll find some clues about Ryan and Sophia." },
        ["S07_C2"] = new[] { "Hello? Can you hear me?", "Hello? Come on!", "Damn it... The signal's gone.", "I need to find a better place to get reception." },
        ["S08_C1"] = new[] { "Someone left their equipment here." },
        ["S08_C2"] = new[] { "This must have been an expedition camp.", "I wonder if these people managed to get off the island." },
        ["S08_C3"] = new[] { "Another journal... Let's see what it says." },
        ["S08_C4"] = new[] { "These notes might be the only clues I have.", "There really is something strange about this island." },
        ["S08_C5"] = new[] { "Another backpack? Someone must have left in a hurry.", "There might still be something useful inside.", "I'll take whatever I can use." },
        ["S08_C6"] = new[] { "That's another one. How many of these are there?" },
        ["S08_C7"] = new[] { "These people were exploring the island too.", "Maybe they discovered something important.", "I have a feeling all these clues lead somewhere." },
        ["S09_C1"] = new[] { "Great... A swamp.", "I really hope this is the right way." },
        ["S09_C2"] = new[] { "The water is deeper than I expected." },
        ["S09_C3"] = new[] { "I can't see much through this fog." },
        ["S09_C4"] = new[] { "I should be careful. I don't know what lives in here.", "There has to be a way through." },
        ["S09_C5"] = new[] { "Ethan? Ethan, can you hear us?" },
        ["S09_C6"] = new[] { "Yes! Finally! I can hear you!", "I've been trying to reach you for a while.", "I'm somewhere near a swamp. It's surrounded by dense jungle.", "Do you have any idea where I should go?" },
        ["S09_C7"] = new[] { "We've received your signal. Stay where you are if possible.", "Our team is moving toward your location.", "Keep your communication device with you. We are on our way." },
        ["S09_C8"] = new[] { "You're coming here? Really?", "Thank God. I thought I'd be stuck here forever.", "I'll keep moving carefully. Just hurry." },
        ["S10_C1"] = new[] { "What the hell...?", "This is incredible.", "An entire temple hidden inside the jungle?", "Who built this place?", "There must be something important inside.", "I need to find a way in." },
        ["S10_C2"] = new[] { "Whoa! That was close.", "This place is full of traps.", "Someone definitely didn't want visitors.", "I need to watch where I step." },
        ["S10_C3"] = new[] { "Wait... Is that what I think it is?", "No way...", "All this time... there really is treasure here?", "I knew there was something hidden on this island.", "This could change everything." },
        ["S10_C4"] = new[] { "So there is an actual treasure, right?", "All those notes... They were leading to this place.", "I need to find the main chamber." },
        ["S11_C1"] = new[] { "Ethan, do you copy? We have an update.", "We've located a survivor near the coastline.", "It's a young woman. Her name is Sophia Blake.", "You need to make your way to the beach. We believe she's waiting for assistance." },
        ["S11_C2"] = new[] { "Sophia?!", "Are you sure? You found Sophia?", "Oh my God... I thought I'd lost her.", "I'm coming. Tell her I'm on my way!" },
        ["S11_C3"] = new[] { "Proceed toward the beach. Our helicopter is approaching your area.", "We will meet you there." },
        ["S11_C4"] = new[] { "Okay. I'm heading there now." },
        // X_... reaction lines have no written text: no subtitle
    };

    // ------------------------------------------------------------------ state

    class Job
    {
        public string id;                 // marks "said" (saved) - the job's first line
        public IEnumerator body;
        public float expires = -1f;       // reactions: dropped (and may come again) if they can't start by then
        public bool afterReading;         // waits until the note view is closed
        public float delay;
        public bool done;
    }

    static StoryVoice instance;
    static bool hooked;
    static readonly HashSet<string> said = new HashSet<string>();
    static readonly List<Job> jobs = new List<Job>();
    static Job current;

    Cube_Player_Movement player;
    AudioSource radio, noise;
    float nextCheck, inSwamp, bridgeTime, lastBridgeStep = -10f, lastGeneric = -10f;
    float jungleWalk, nextJungle = 120f, leopardPlaceAt = -1f, lastLeopardSeen = -999f, lastSnakeSeen = -999f, nextCreatureScan;
    int genericPickups, leopardSightings, snakeSightings, notesKnown = -1;
    bool wasUnder, underInSwamp, leopardSeenNow, snakeSeenNow, hadBackpack;
    Vector3 lastPos;
    readonly List<Transform> traps = new List<Transform>(), backpacks = new List<Transform>();
    LeopardAI[] leopards = new LeopardAI[0];
    SnakeAI[] snakes = new SnakeAI[0];
    AlligatorAI[] gators = new AlligatorAI[0];

    /// <summary>A story line or call is playing (or waiting to).</summary>
    public static bool Busy => current != null || jobs.Count > 0;
    public static bool Said(string id) => said.Contains(id);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { instance = null; said.Clear(); jobs.Clear(); current = null; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        Ready();
        if (hooked) return;
        hooked = true;
        SceneManager.sceneLoaded += (s, m) => { if (Application.isPlaying) Ready(); };
        RadioQuest.Progress += OnQuest;
    }

    static void Ready()
    {
        if (instance != null || !Application.isPlaying) return;
        if (FindAnyObjectByType<Cube_Player_Movement>() == null) return;   // menus: nothing to say
        Sfx.Ensure();
        instance = new GameObject("Story Voice").AddComponent<StoryVoice>();
    }

    void Awake()
    {
        jobs.Clear(); current = null;
        radio = MakeSource("Radio Voice", true);
        noise = MakeSource("Radio Noise", false);
        noise.loop = true;
        PlayerFootsteps.Stepped += OnStep;
    }

    void OnDestroy()
    {
        PlayerFootsteps.Stepped -= OnStep;
        if (instance == this) { instance = null; jobs.Clear(); current = null; }
    }

    AudioSource MakeSource(string name, bool band)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        var a = go.AddComponent<AudioSource>();
        a.playOnAwake = false; a.spatialBlend = 0f; a.priority = 12; a.dopplerLevel = 0f;
        if (band)
        {
            go.AddComponent<AudioHighPassFilter>().cutoffFrequency = 320f;   // a radio speaker: no low end...
            go.AddComponent<AudioLowPassFilter>().cutoffFrequency = 4200f;   // ...and no air on top
        }
        return a;
    }

    // ------------------------------------------------------------------ saving

    /// <summary>Heard lines, for the save file (stored with the other heard voices).</summary>
    public static IEnumerable<string> SaidKeys { get { foreach (string s in said) yield return SavePrefix + s; } }

    public static void Restore(IEnumerable<string> keys)
    {
        said.Clear(); jobs.Clear();
        if (keys == null) return;
        foreach (string k in keys) if (k != null && k.StartsWith(SavePrefix)) said.Add(k.Substring(SavePrefix.Length));
    }

    public static void ResetProgress() { said.Clear(); jobs.Clear(); }

    // ------------------------------------------------------------------ clips

    static AudioClip Clip(string folder, string id)
    {
        foreach (AudioClip c in SoundBank.Clips(folder)) if (c != null && c.name == id) return c;
        return null;
    }
    static AudioClip EthanClip(string id) => Clip(EthanF, id);
    static AudioClip RescueClip(string id) => Clip(RescueF, id);

    static bool Has(string id) => EthanClip(id) != null || RescueClip(id) != null;

    // ------------------------------------------------------------------ queue

    /// <summary>Plays Ethan's line <paramref name="id"/> once per play-through (waits its turn).</summary>
    public static bool Say(string id, float delay = 0f, float maxWait = -1f, bool afterReading = false)
    {
        if (!Enabled || instance == null || said.Contains(id) || EthanClip(id) == null) return false;
        return Queue(id, Line(id), delay, maxWait, afterReading);
    }

    static bool Queue(string id, IEnumerator body, float delay = 0f, float maxWait = -1f, bool afterReading = false, bool first = false)
    {
        if (instance == null || said.Contains(id)) return false;
        said.Add(id);
        var j = new Job { id = id, body = body, delay = delay, afterReading = afterReading, expires = maxWait > 0f ? Time.time + delay + maxWait : -1f };
        if (first) jobs.Insert(0, j); else jobs.Add(j);
        return true;
    }

    static bool Blocked()
    {
        if (Time.timeScale <= 0f || PauseMenu.IsPaused) return true;
        if (CutscenePlayer.IsPlaying || WakeUpIntro.Playing || GameEnding.Playing) return true;
        var s = SurvivalStats.Instance;
        if (s != null && s.IsDead) return true;
        if (PlayerVoice.Speaking) return true;   // a Sound Area voice / other line still going
        return false;
    }

    IEnumerator Start()
    {
        player = FindAnyObjectByType<Cube_Player_Movement>();
        if (player != null) lastPos = player.transform.position;
        notesKnown = Count(NoteObject.FoundIds);
        hadBackpack = BackpackObject.Unlocked;
        WakeUpSubtitles();
        FindThings();
        while (true)
        {
            if (jobs.Count == 0 || Blocked()) { yield return null; continue; }
            Job j = jobs[0];
            if (j.expires > 0f && Time.time > j.expires) { jobs.RemoveAt(0); said.Remove(j.id); continue; }   // too late: maybe next time
            jobs.RemoveAt(0);
            current = j;
            if (j.delay > 0f) yield return new WaitForSeconds(j.delay);
            if (j.afterReading)
            {
                float t = 0f;
                while (!StoryItemInspector.IsOpen && t < 1.5f) { t += Time.unscaledDeltaTime; yield return null; }
                while (StoryItemInspector.IsOpen) yield return null;
                yield return new WaitForSeconds(0.6f);
            }
            while (Blocked()) yield return null;
            yield return j.body;
            j.done = true;
            current = null;
            yield return new WaitForSeconds(0.4f);
        }
    }

    // ------------------------------------------------------------------ lines

    static List<SoundArea.SubtitleLine> Subs(string id, string speaker, float length)
    {
        var list = new List<SoundArea.SubtitleLine>();
        if (!Text.TryGetValue(id, out string[] lines) || lines.Length == 0) return list;
        int total = 0; foreach (string l in lines) total += l.Length + 8;
        float at = 0f, usable = Mathf.Max(0.5f, length - 0.2f);
        foreach (string l in lines)
        {
            list.Add(new SoundArea.SubtitleLine { speaker = speaker, text = l, atSeconds = at });
            at += usable * (l.Length + 8) / total;
        }
        return list;
    }

    static void ShowSubs(string id, string speaker, float length)
    {
        if (!SoundSettings.SubtitlesOn) return;
        var s = Subs(id, speaker, length);
        if (s.Count > 0) Subtitles.Play(s, length, null);
    }

    /// <summary>Ethan says one line.</summary>
    static IEnumerator Line(string id)
    {
        AudioClip clip = EthanClip(id);
        if (clip == null) yield break;
        said.Add(id);
        float vol = PlayerVoice.Volume;
        PlayerVoice.Volume = vol * EthanVolume;
        AudioSource src = PlayerVoice.Say(clip, null);
        PlayerVoice.Volume = vol;
        if (src == null) yield break;
        ShowSubs(id, Ethan, clip.length);
        while (src != null && src.clip == clip && (src.isPlaying || AudioListener.pause)) yield return null;
    }

    /// <summary>The rescue team over the radio (2D from the walkie, or from the facility radio at <paramref name="from"/>).</summary>
    IEnumerator RadioLine(string id, Vector3? from)
    {
        AudioClip clip = RescueClip(id);
        if (clip == null) yield break;
        said.Add(id);
        Place(radio, from);
        radio.clip = clip;
        radio.volume = RadioVolume * Sfx.MasterVolume;
        radio.Play();
        ShowSubs(id, Rescue, clip.length);
        while (radio.isPlaying || AudioListener.pause) yield return null;
    }

    static void Place(AudioSource a, Vector3? from)
    {
        if (from.HasValue)
        {
            a.transform.position = from.Value;
            a.spatialBlend = 0.75f; a.rolloffMode = AudioRolloffMode.Linear; a.minDistance = 3f; a.maxDistance = 30f;
        }
        else { a.transform.localPosition = Vector3.zero; a.spatialBlend = 0f; }
    }

    /// <summary>One short squelch / signal-loss spike (a change of speaker on the radio).</summary>
    static void Squelch(Vector3? from, float vol = 1f)
    {
        if (from.HasValue) Sfx.Play(W + "Short", from.Value, NoiseVolume * vol, 1f, 0.04f, 3f, 30f, 0.75f);
        else Sfx.Play2D(W + "Short", NoiseVolume * vol, 1f, 0.04f);
    }

    static float Burst(Vector3? from, float vol = 1f)
    {
        AudioSource a = from.HasValue ? Sfx.Play(W + "Long", from.Value, NoiseVolume * vol, 1f, 0.03f, 3f, 30f, 0.75f)
                                      : Sfx.Play2D(W + "Long", NoiseVolume * vol, 1f, 0.03f);
        return a != null && a.clip != null ? a.clip.length : 0f;
    }

    IEnumerator Noise(float to, float seconds, Vector3? from)
    {
        if (!noise.isPlaying)
        {
            AudioClip c = SoundBank.Pick(W + "Loop");
            if (c == null) yield break;
            Place(noise, from);
            noise.clip = c; noise.volume = 0f;
            noise.time = Random.Range(0f, c.length * 0.8f);
            noise.Play();
        }
        float start = noise.volume, t = 0f, target = to * NoiseVolume * Sfx.MasterVolume;
        while (t < seconds) { t += Time.deltaTime; noise.volume = Mathf.Lerp(start, target, t / seconds); yield return null; }
        noise.volume = target;
        if (to <= 0f) noise.Stop();
    }

    /// <summary>A conversation: E = Ethan, R = rescue team. Squelch at every change of speaker.</summary>
    IEnumerator Talk(Vector3? from, bool incoming, params string[] ids)
    {
        if (incoming) { yield return new WaitForSeconds(Burst(from) * 0.75f); }
        StartCoroutine(Noise(0.12f, 0.6f, from));   // a faint hiss under the whole call
        bool lastRadio = false;
        for (int i = 0; i < ids.Length; i++)
        {
            bool isRadio = RescueClip(ids[i]) != null;
            if (i > 0 || isRadio) { Squelch(from, i == 0 || isRadio != lastRadio ? 1f : 0.6f); yield return new WaitForSeconds(0.28f); }
            if (isRadio) yield return RadioLine(ids[i], from);
            else yield return Line(ids[i]);
            lastRadio = isRadio;
            yield return new WaitForSeconds(0.25f);
        }
        Squelch(from, 0.8f);
        yield return Noise(0f, 0.8f, from);
    }

    /// <summary>Scene 7: takes the walkie-talkie, then the signal drops under "Hello? Can you hear me?".</summary>
    IEnumerator WalkieDrop()
    {
        yield return Line("S07_C1");
        yield return new WaitForSeconds(1.2f);
        float burst = Burst(null, 1f);
        StartCoroutine(Noise(0.6f, 0.5f, null));
        yield return new WaitForSeconds(Mathf.Min(1.2f, burst * 0.5f));
        Squelch(null, 0.8f);
        yield return Line("S07_C2");
        yield return Noise(0f, 2f, null);
    }

    // ------------------------------------------------------------------ calls (WalkieSignalPoint hook)

    static string[] CallLines(string questKey) =>
        questKey == RadioQuest.SignalOne ? new[] { "S09_C5", "S09_C6", "S09_C7", "S09_C8" } :
        questKey == RadioQuest.SignalTwo ? new[] { "S11_C1", "S11_C2", "S11_C3", "S11_C4" } : null;

    /// <summary>Is there a recorded conversation for this walkie call?</summary>
    public static bool HasCall(string questKey)
    {
        string[] ids = CallLines(questKey);
        return Enabled && instance != null && ids != null && Has(ids[0]);
    }

    /// <summary>Plays the walkie call's conversation (it goes first in line); the coroutine ends when it is over.</summary>
    public static IEnumerator Call(string questKey)
    {
        string[] ids = CallLines(questKey);
        if (!HasCall(questKey)) yield break;
        said.Remove(ids[0]);
        Queue(ids[0], instance.Talk(null, true, ids), first: true);
        Job j = jobs.Count > 0 ? jobs[0] : null;
        while (j != null && !j.done && instance != null) yield return null;
    }

    /// <summary>The radio conversation plays when the dial is tuned (the dial then shows no text message).</summary>
    public static bool HasRadioCall => Enabled && instance != null && Has("S06_C2");

    static Vector3? RadioPosition()
    {
        var dial = FindAnyObjectByType<RadioTuningDial>();
        if (dial != null) return dial.transform.position;
        foreach (var s in FindObjectsByType<RadioRepairStep>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (s.key == RadioQuest.ScriptRead || s.key == RadioQuest.RadioTuned) return s.transform.position;
        return null;
    }

    static void OnQuest(string key)
    {
        if (instance == null) return;
        if (key == RadioQuest.RadioFound) { Say("S05_C3", 0.4f); Say("S05_C4", 0.3f); }
        else if (key == RadioQuest.PanelOpened) Say("S05_C5", 0.2f, 20f);
        else if (key == RadioQuest.RadioTuned && Has("S06_C2"))
        {
            jobs.RemoveAll(j => j.expires > 0f);   // the call matters more than small talk
            Queue("S06_C1", instance.Talk(RadioPosition(), false, "S06_C1", "S06_C2", "S06_C3", "S06_C4", "S06_C5", "S06_C6", "S06_C7"), 1.2f);
        }
        else if (key == RadioQuest.WalkieTaken && Has("S07_C1")) Queue("S07_C1", instance.WalkieDrop(), 0.5f);
    }

    // ------------------------------------------------------------------ hooks from other scripts

    /// <summary>An item was picked up (PlayerAudio.Pickup(name)).</summary>
    public static void PickedUp(string item)
    {
        if (instance == null || string.IsNullOrEmpty(item)) return;
        string n = item.ToLowerInvariant();
        if (n.Contains("axe")) { Say("S02_C1", 0.3f); return; }
        if (n.Contains("flashlight") || n.Contains("torch")) { Say("S02_C2", 0.3f); return; }
        if (n.Contains("medical") || n.Contains("bandage") || n.Contains("splint") || n.Contains("medkit")) { Say("S02_C3", 0.3f); return; }
        if (n.Contains("note") || n.Contains("gold")) return;

        Vector3 p = instance.player != null ? instance.player.transform.position : AreaAudio.ListenerPosition;
        if (said.Contains("S05_C1") && AreaAudio.Inside(AreaAudio.Area.Facility, p) > 0.5f)
        {
            if (Say("S08_C1", 0.4f, 30f) && Random.value < 0.6f) Say("S08_C2", 1.5f, 30f);   // "says sometimes after clip 1"
            return;
        }
        if (Time.unscaledTime - instance.lastGeneric < 0.4f) return;   // two systems report one pick-up
        instance.lastGeneric = Time.unscaledTime;
        if (BackpackObject.Unlocked && ++instance.genericPickups >= 2) Say("S02_C4", 0.4f, 15f);
    }

    /// <summary>Something was crafted (CraftFX.Crafted).</summary>
    public static void Crafted(string recipe)
    {
        if (!string.IsNullOrEmpty(recipe) && recipe.ToLowerInvariant().Contains("axe")) Say("S02_C1", 0.6f);
    }

    /// <summary>A scare was heard at night (ScaryAudio): a scream, or sticks snapping.</summary>
    public static void HeardCreepy(bool scream)
    {
        if (instance == null) return;
        if (!said.Contains("X_Creepy_1")) Say("X_Creepy_1", 2.2f, 10f);
        else if (scream) Say("X_Creepy_2", 2.6f, 10f);
    }

    // ------------------------------------------------------------------ watching the player

    void OnStep(Vector3 at, Collider col, SurfaceType surface, float speed, bool landing, float extra)
    {
        if (col == null || col is TerrainCollider || player == null) return;
        if (AreaAudio.Inside(AreaAudio.Area.Swamp, at) < 0.5f) return;
        // a step on something built (planks, a boardwalk, a bridge) in the swamp
        if (Time.time - lastBridgeStep < 1.2f) bridgeTime += Time.time - lastBridgeStep;
        lastBridgeStep = Time.time;
        if (bridgeTime > 1.5f) Say("S09_C3", 0f, 12f);
        if (bridgeTime > 14f && said.Contains("S09_C3")) Say("S09_C4", 0f, 12f);
        if (bridgeTime > 3f && !said.Contains("X_SwampBridge") && GatorInSight(at)) Say("X_SwampBridge", 0.3f, 8f);
    }

    void Update()
    {
        if (!Enabled || Time.time < nextCheck) return;
        nextCheck = Time.time + 0.25f;
        if (player == null) { player = FindAnyObjectByType<Cube_Player_Movement>(); if (player == null) return; lastPos = player.transform.position; }
        var stats = SurvivalStats.Instance;
        if (stats != null && stats.IsDead) return;

        Vector3 p = player.transform.position;
        float moved = Vector3.Distance(p, lastPos); lastPos = p;
        bool walking = moved > 0.15f && moved < 6f;

        // ---- facility (scene 5)
        if (RadioQuestTracker.Discovered || AreaAudio.Inside(AreaAudio.Area.Facility, p) > 0.9f) Say("S05_C1", 0.5f);
        if (said.Contains("S05_C1") && AreaAudio.Inside(AreaAudio.Area.Facility, p) > 0.6f && RoofAbove(p)) Say("S05_C2", 0.3f, 25f);

        // ---- jungle (scene 4)
        if (AreaAudio.Inside(AreaAudio.Area.Jungle, p) > 0.9f && walking)
        {
            if (Say("S04_C1", 0.5f, 10f)) { jungleWalk = 0f; nextJungle = Random.Range(90f, 200f); }
            else if (said.Contains("S04_C1"))
            {
                jungleWalk += 0.25f;
                if (jungleWalk >= nextJungle && !Busy)
                {
                    var left = new List<string>();
                    foreach (string id in new[] { "S04_C2", "S04_C3", "S04_C4" }) if (!said.Contains(id)) left.Add(id);
                    if (left.Count > 0 && Say(left[Random.Range(0, left.Count)], 0f, 6f)) { jungleWalk = 0f; nextJungle = Random.Range(120f, 260f); }
                }
            }
        }

        // ---- swamp (scene 9)
        bool swamp = AreaAudio.Inside(AreaAudio.Area.Swamp, p) >= 0.99f;
        inSwamp = swamp ? inSwamp + 0.25f : 0f;
        if (inSwamp >= 5f) Say("S09_C1", 0f, 15f);
        bool under = WaterAudio.HeadUnder;
        if (under && AreaAudio.Inside(AreaAudio.Area.Swamp, p) > 0.5f) underInSwamp = true;
        if (wasUnder && !under && underInSwamp) { Say("S09_C2", 0.6f, 10f); underInSwamp = false; }
        if (!under && !wasUnder) underInSwamp = false;
        wasUnder = under;
        if (Time.time - lastBridgeStep > 20f) bridgeTime = Mathf.Min(bridgeTime, 14f);   // a new crossing later still counts

        // ---- temple (scene 10)
        if (TempleQuestArea.Contains(TempleQuestArea.Role.Approach, p, 0f) || TempleQuestArea.AnyContains(p, 15f)) Say("S10_C1", 0.5f);
        if (TempleQuestArea.Contains(TempleQuestArea.Role.KeyHall, p, 0f)) Say("S10_C4", 0.3f);
        if (TempleQuestArea.Contains(TempleQuestArea.Role.TreasureChamber, p, 10f)) Say("S10_C3", 0.2f);
        if (!said.Contains("S10_C2") && TempleQuestArea.AnyContains(p, 0f) && NearAny(traps, p, 4f)) Say("S10_C2", 0.8f, 15f);

        // ---- notes (scenes 3 and 8)
        // ---- the backpack (scene 2): "Wait... that's my backpack!"
        bool backpack = BackpackObject.Unlocked;
        if (Time.timeSinceLevelLoad < 3f) hadBackpack = backpack;   // a save being loaded: found before
        if (backpack && !hadBackpack) { Say("S02_B1", 0.4f); Say("S02_B2", 0.5f); }
        hadBackpack = backpack;

        int notes = Count(NoteObject.FoundIds);
        if (Time.timeSinceLevelLoad < 3f) notesKnown = notes;   // a save being loaded: those notes were read before
        if (notes > notesKnown)
        {
            for (int n = notesKnown + 1; n <= notes; n++)
            {
                string id = n == 1 ? "S03_C1" : n == 2 ? "S03_C2" : n == 3 ? "S08_C4" : n == 4 ? "S08_C7" : null;
                if (id != null) Say(id, 0f, -1f, true);
            }
            notesKnown = notes;
        }
        if (notes == 2 || notes == 3)
        {
            string id = notes == 2 ? "S08_C3" : "S08_C6";
            if (!said.Contains(id) && NoteInSight(p)) Say(id, 0f, 8f);
        }

        // ---- another backpack (scene 8)
        if (BackpackObject.Unlocked && !said.Contains("S08_C5") && NearAny(backpacks, p, 6f)) Say("S08_C5", 0.3f, 10f);

        // ---- animals
        Creatures(p);
        if (leopardPlaceAt > 0f && Time.time >= leopardPlaceAt && !Busy && !TempleQuestArea.AnyContains(p, 0f))
        {
            if (Say("X_Leopard_Place", 0f, 6f)) leopardPlaceAt = -1f; else if (said.Contains("X_Leopard_Place")) leopardPlaceAt = -1f;
        }
    }

    void Creatures(Vector3 p)
    {
        if (Time.time >= nextCreatureScan)
        {
            nextCreatureScan = Time.time + 4f;
            leopards = FindObjectsByType<LeopardAI>(FindObjectsSortMode.None);
            snakes = FindObjectsByType<SnakeAI>(FindObjectsSortMode.None);
            gators = FindObjectsByType<AlligatorAI>(FindObjectsSortMode.None);
        }
        // a sighting = in view after not seeing one for a while
        bool leo = false; foreach (var l in leopards) if (l != null && l.isActiveAndEnabled && InSight(l.transform, 30f)) { leo = true; break; }
        if (leo && !leopardSeenNow && Time.time - lastLeopardSeen > 60f)
        {
            leopardSightings++;
            string id = leopardSightings == 1 ? "X_Leopard_1" : leopardSightings == 2 ? "X_Leopard_2" : leopardSightings == 3 ? "X_Leopard_3" : null;
            if (id != null && !Say(id, 0.3f, 8f) && !said.Contains(id)) leopardSightings--;   // couldn't say it: counts next time
            if (leopardPlaceAt < 0f && !said.Contains("X_Leopard_Place")) leopardPlaceAt = Time.time + Random.Range(120f, 300f);
        }
        if (leo) lastLeopardSeen = Time.time;
        leopardSeenNow = leo;

        bool sn = false; foreach (var s in snakes) if (s != null && s.isActiveAndEnabled && !s.IsDead && InSight(s.transform, 14f)) { sn = true; break; }
        if (sn && !snakeSeenNow && Time.time - lastSnakeSeen > 45f && ++snakeSightings >= 2) Say("X_Snakes", 0.3f, 8f);
        if (sn) lastSnakeSeen = Time.time;
        snakeSeenNow = sn;
    }

    bool GatorInSight(Vector3 p)
    {
        foreach (var g in gators) if (g != null && g.isActiveAndEnabled && InSight(g.transform, 30f)) return true;
        return false;
    }

    /// <summary>Close enough, in front of the camera and not behind a wall.</summary>
    static bool InSight(Transform t, float range)
    {
        Camera cam = Camera.main;
        if (cam == null || t == null) return false;
        Vector3 eye = cam.transform.position, at = t.position + Vector3.up * 0.4f, d = at - eye;
        if (d.sqrMagnitude > range * range) return false;
        if (Vector3.Dot(cam.transform.forward, d.normalized) < 0.8f) return false;   // within ~37 degrees of where he looks
        if (Physics.Linecast(eye, at, out RaycastHit hit, ~0, QueryTriggerInteraction.Ignore))
            return hit.transform.IsChildOf(t.root) || (at - hit.point).sqrMagnitude < 1.5f;
        return true;
    }

    bool NoteInSight(Vector3 p)
    {
        foreach (NoteObject n in FindObjectsByType<NoteObject>(FindObjectsSortMode.None))
            if (n != null && n.gameObject.activeInHierarchy && (n.transform.position - p).sqrMagnitude < 64f && InSight(n.transform, 8f)) return true;
        return false;
    }

    static bool NearAny(List<Transform> list, Vector3 p, float r)
    {
        foreach (Transform t in list) if (t != null && t.gameObject.activeInHierarchy && (t.position - p).sqrMagnitude < r * r) return true;
        return false;
    }

    static bool RoofAbove(Vector3 p)
    {
        foreach (RaycastHit h in Physics.RaycastAll(p + Vector3.up * 1.7f, Vector3.up, 12f, ~0, QueryTriggerInteraction.Ignore))
            if (!(h.collider is TerrainCollider) && h.collider.GetComponentInParent<Cube_Player_Movement>() == null) return true;
        return false;
    }

    // ------------------------------------------------------------------ scene 1 (the wake-up voice area's subtitles)

    // The three wake-up recordings (voice over/story sounds, recognised from the Voice Lines notes) and their line.
    static readonly string[,] WakeUp =
    {
        { "17_51_22", "Ugh... What happened?" },
        { "17_52_16", "Ryan? Sophia? Can anyone hear me?" },
        { "17_53_33", "I need to find them. They might have made it." },
    };

    /// <summary>The wake-up Sound Area has no subtitle text: fill it in, timed to its clips (in order, with its pauses).</summary>
    static void WakeUpSubtitles()
    {
        foreach (SoundArea a in FindObjectsByType<SoundArea>(FindObjectsSortMode.None))
        {
            if (a.kind != SoundArea.Kind.Voice || a.clips == null) continue;
            bool blank = true;
            foreach (var s in a.subtitles) if (s != null && !string.IsNullOrWhiteSpace(s.text)) blank = false;
            if (!blank) continue;
            var subs = new List<SoundArea.SubtitleLine>();
            float at = 0f;
            for (int i = 0; i < a.clips.Length; i++)
            {
                AudioClip c = a.clips[i];
                if (c == null) continue;
                float before = a.clipDelays != null && i < a.clipDelays.Length ? a.clipDelays[i] : i == 0 ? 0f : a.gapBetweenClips.x;
                if (!a.playInOrder) before = 0f;
                at += Mathf.Max(0f, before);
                for (int k = 0; k < WakeUp.GetLength(0); k++)
                    if (c.name.Contains(WakeUp[k, 0]))
                        subs.Add(new SoundArea.SubtitleLine { speaker = Ethan, text = WakeUp[k, 1], atSeconds = at, seconds = Mathf.Max(0.8f, c.length - 0.1f) });
                at += c.length;
                if (!a.playInOrder) break;
            }
            if (subs.Count > 0) { a.subtitles = subs; a.showSubtitles = true; }
        }
    }

    void FindThings()
    {
        traps.Clear(); backpacks.Clear();
        foreach (MonoBehaviour m in FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (m is ITempleTrap || m is TrapDamage || m is TempleHiddenTrap) traps.Add(m.transform);
            else if (m is BackpackObject) backpacks.Add(m.transform);
        }
        foreach (Renderer r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))   // decoration bags count too
            if (r.name.IndexOf("backpack", System.StringComparison.OrdinalIgnoreCase) >= 0 && r.GetComponentInParent<Cube_Player_Movement>() == null)
                backpacks.Add(r.transform);
    }

    static int Count(IEnumerable<string> e) { int n = 0; foreach (string _ in e) n++; return n; }

    // ------------------------------------------------------------------ tests (Tools > Audio > Story Voice)

    /// <summary>Plays a line / conversation now, even if heard before (test menus).</summary>
    public static void Test(string id)
    {
        Ready();
        if (instance == null) { Debug.LogWarning("Story Voice: needs Play mode in a scene with the player."); return; }
        said.Remove(id);
        if (id == "S06") { foreach (var s in new[] { "S06_C1", "S06_C2", "S06_C3", "S06_C4", "S06_C5", "S06_C6", "S06_C7" }) said.Remove(s); Queue("S06_C1", instance.Talk(RadioPosition(), false, "S06_C1", "S06_C2", "S06_C3", "S06_C4", "S06_C5", "S06_C6", "S06_C7"), 0f, -1f, false, true); }
        else if (id == "S07") { said.Remove("S07_C1"); said.Remove("S07_C2"); Queue("S07_C1", instance.WalkieDrop(), 0f, -1f, false, true); }
        else if (id == "S09" || id == "S11")
        {
            string[] ids = CallLines(id == "S09" ? RadioQuest.SignalOne : RadioQuest.SignalTwo);
            foreach (var s in ids) said.Remove(s);
            Queue(ids[0], instance.Talk(null, true, ids), 0f, -1f, false, true);
        }
        else if (RescueClip(id) != null) Queue(id, instance.RadioLine(id, null), 0f, -1f, false, true);
        else if (!Say(id)) Debug.LogWarning($"Story Voice: no clip {id} in Resources/Audio/{EthanF}/");
    }

    public static string Status()
    {
        int e = SoundBank.Count(EthanF), r = SoundBank.Count(RescueF);
        return $"Story Voice: {e} Ethan clips, {r} rescue team clips, walkie noise {SoundBank.Count(W + "Short")}/{SoundBank.Count(W + "Long")}/{SoundBank.Count(W + "Loop")}. " +
               $"Heard {said.Count}: {string.Join(", ", said)}. Waiting: {jobs.Count}{(current != null ? $", playing {current.id}" : "")}. " +
               (instance != null ? $"Leopard sightings {instance.leopardSightings}, snake sightings {instance.snakeSightings}, swamp bridge time {instance.bridgeTime:0.0}s, traps {instance.traps.Count}, backpacks {instance.backpacks.Count}." : "(not running)");
    }
}

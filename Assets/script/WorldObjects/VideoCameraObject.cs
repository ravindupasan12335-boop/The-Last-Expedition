using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEngine;
using UnityEngine.Video;

/// <summary>
/// BRANCH: a video camera (camcorder). Grab it with F (it goes into your hand), G throws it.
/// It is only used to watch old videos from Memory Chips, and it needs a 9V Battery.
///
/// While you hold it, press R (Watch Key): the camera comes up close in front of your eyes and the video
/// plays on its own flip-out screen (no extra window):
///   - no charge left: a "9V Battery" from your inventory is put in (no battery = it can't turn on)
///   - new memory chips you carry are uploaded first (they leave the inventory), then the newest video plays
///   - Q / E or the arrow keys = previous / next video, P = pause, R or Esc = put it down again
/// You can keep walking, running and looking around while a video plays (Walk While Watching).
/// The battery only drains while the screen is on. When it is empty a new 9V Battery is put in if you have one.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(LiftableObject))]
public class VideoCameraObject : WorldObject
{
    [Header("Video Camera: Keys")]
    [Tooltip("Brings the camera up to your eyes and turns the screen on / off while you hold it.")]
    public KeyCode watchKey = KeyCode.R;
    [Tooltip("Previous / next video and pause while watching (the arrow keys also switch videos).")]
    public KeyCode previousKey = KeyCode.Q, nextKey = KeyCode.E, pauseKey = KeyCode.P;
    [Tooltip("On = you can walk, run, jump and look around while a video plays. Off = you stand still while watching.")]
    public bool walkWhileWatching = true;

    [Header("Video Camera: Battery")]
    [Tooltip("Inventory item that powers it (several options: separated by /, the first one you have is used).")]
    public string batteryItem = "9V Battery/Battery";
    [Tooltip("Seconds of watching one battery gives.")]
    [Min(1f)] public float secondsPerBattery = 1500f;   // balance spec: 25 minutes from full
    [Tooltip("Part of a full charge one 9V Battery gives (spec: 0.5).")]
    [Range(0.05f, 1f)] public float batteryFill = 0.5f;
    float BatteryFill => batteryFill;
    [Tooltip("Charge left at the start (seconds). 0 = it starts with no battery.")]
    [Min(0f)] public float startCharge = 0f;

    [Header("Video Camera: Uploading")]
    [Tooltip("Seconds the \"Uploading\" bar takes for each new chip.")]
    [Min(0f)] public float uploadSeconds = 2f;

    [Header("Video Camera: Watching (camera close to your eyes)")]
    [Tooltip("How much of your view (height) the little screen fills while watching. Bigger = the camera comes closer.")]
    [Range(0.15f, 0.9f)] public float screenFill = 0.42f;
    [Tooltip("Move the screen in view while watching (x right, y up, metres).")]
    public Vector2 viewOffset = new Vector2(0f, -0.005f);
    [Tooltip("Seconds to bring the camera up / down.")]
    [Min(0.01f)] public float raiseSeconds = 0.35f;

    [Header("Video Camera: Screen")]
    [Tooltip("The little flip-out screen on the model (the video plays on it).")]
    public Renderer screenRenderer;
    [Tooltip("Video resolution.")]
    public Vector2Int resolution = new Vector2Int(1280, 720);
    [Range(0f, 1f)] public float volume = 1f;
    public Color textColor = new Color(1f, 1f, 1f, 0.95f);
    public AudioClip switchOnSound, switchOffSound, uploadSound;

    /// <summary>A video uploaded from a memory chip. Shared by every camera, so dropping the camera keeps them.</summary>
    public class Recording
    {
        public string id, title, file, note; public VideoClip clip; public bool isNew = true;
        // from the memory chip: playback length, old-footage filter, sound after watching
        public float startAt, duration;
        public bool flicker; public float flickerStrength, flickerSpeed = 12f, dropouts; public Color tint = Color.white;
        public AudioClip afterAudio; public float afterVolume = 1f, afterDelay;
        public bool afterPlayed;   // the after-watching sound has played (saved with the game)
        /// <summary>Copies the chip's playback / filter / after-watching settings.</summary>
        public void From(MemoryChipObject c)
        {
            if (c == null) return;
            startAt = c.startAt; duration = c.duration;
            flicker = c.flicker; flickerStrength = c.flickerStrength; flickerSpeed = c.flickerSpeed; dropouts = c.dropoutsPerSecond; tint = c.tint;
            afterAudio = c.afterWatchAudio; afterVolume = c.afterWatchVolume; afterDelay = c.afterWatchDelay;
        }
        public float EndTime(double length) => duration > 0f ? startAt + duration : (float)length;
    }
    public static readonly List<Recording> Library = new List<Recording>();

    // Fresh at every Play (the editor can keep static lists between Play sessions).
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Library.Clear(); MemoryChipObject.Carried.Clear(); }

    /// <summary>Used by save games: puts a chip's video into the library (already watched).</summary>
    public static void AddToLibrary(MemoryChipObject c, bool isNew)
    {
        if (c == null || Library.Exists(r => r.id == c.Id)) return;
        var r = new Recording { id = c.Id, title = c.videoTitle, clip = c.video, file = c.videoFile, note = c.note, isNew = isNew };
        r.From(c);
        Library.Add(r);
    }

    public float Charge { get; set; }
    public bool ScreenOn { get; private set; }
    public int Index { get; private set; }
    /// <summary>True while it is up at your eyes (uploading or playing).</summary>
    public bool Watching => ScreenOn || uploadT >= 0f;

    LiftableObject liftable;
    VideoPlayer player;
    RenderTexture rt;
    Texture2D noise, dark;
    Material screenMat;
    float uploadT = -1f;

    // Static hiss while the "Uploading" bar fills (Resources/Audio/Tools/VideoCamera/Upload, looped, fades out at the end).
    const string UploadStaticFolder = "Tools/VideoCamera/Upload";
    [Tooltip("Volume of the static while a memory chip uploads.")]
    [Range(0f, 1f)] public float uploadStaticVolume = 0.6f;
    AudioSource staticSrc;
    Coroutine staticFade;

    void StartUploadStatic()
    {
        AudioClip clip = SoundBank.Pick(UploadStaticFolder);
        if (clip == null) return;
        if (staticSrc == null)
        {
            staticSrc = gameObject.AddComponent<AudioSource>();
            staticSrc.playOnAwake = false;
            staticSrc.loop = true;
            staticSrc.spatialBlend = 0f;   // the camera is at your eyes
        }
        if (staticFade != null) { StopCoroutine(staticFade); staticFade = null; }
        staticSrc.clip = clip;
        staticSrc.volume = uploadStaticVolume;
        staticSrc.time = 0f;
        staticSrc.Play();
    }

    void StopUploadStatic()
    {
        if (staticSrc == null || !staticSrc.isPlaying) return;
        if (staticFade != null) StopCoroutine(staticFade);
        staticFade = isActiveAndEnabled ? StartCoroutine(FadeStatic()) : null;
        if (staticFade == null) staticSrc.Stop();
    }

    System.Collections.IEnumerator FadeStatic()
    {
        float from = staticSrc.volume;
        for (float t = 0f; t < 0.35f; t += Time.unscaledDeltaTime)
        {
            staticSrc.volume = Mathf.Lerp(from, 0f, t / 0.35f);
            yield return null;
        }
        staticSrc.Stop();
        staticFade = null;
    }
    readonly List<MemoryChipObject> uploading = new List<MemoryChipObject>();
    bool menuLocked;
    float raise;   // 0 = in hand, 1 = at the eyes
    bool wantPlay = true;
    bool finishedThis;          // the current video reached its end (or its Duration)
    float flickerValue = 1f, nextFlicker, dropoutUntil = -1f;
    TextMeshPro tState, tBattery, tTime, tTitle, tCenter;
    GUIStyle hintStyle;

    void Reset()
    {
        displayName = "Video Camera";
        breakable = false;
        hitShakeAngle = 0f;
        paintRandomTilt = 0f;
        paintScaleRange = Vector2.one;
        paintSpacing = 2f;
        if (TryGetComponent(out LiftableObject l))
        {
            l.weight = 1f;
            l.holdInHand = true;
            l.maxSizeInHand = 0f;
        }
    }

    void Awake()
    {
        liftable = GetComponent<LiftableObject>();
        Charge = startCharge;
        BuildScreenText();   // now, so the hand pick-up also moves the text to the hand-view layer
        ShowScreen(false);
    }

    void OnDisable() { TurnOff(false); raise = 0f; ApplyRaise(); }
    void OnDestroy() { if (rt != null) rt.Release(); }

    bool Held => liftable != null && liftable.IsHeld;

    void Update()
    {
        if (!Held)
        {
            if (Watching) TurnOff(true);
            raise = 0f; ApplyRaise();
            return;
        }

        raise = Mathf.MoveTowards(raise, Watching ? 1f : 0f, Time.deltaTime / raiseSeconds);
        ApplyRaise();

        if (uploadT >= 0f) { UpdateUpload(); UpdateScreen(); return; }

        if (!ScreenOn)
        {
            if (GameInput.GetKeyDown(watchKey) && !InventoryUI.AnyOpen) TurnOn();
            return;
        }

        if (GameInput.GetKeyDown(watchKey) || GameInput.GetKeyDown(KeyCode.Escape)) { TurnOff(true); return; }
        if (GameInput.GetKeyDown(nextKey) || GameInput.GetKeyDown(KeyCode.RightArrow)) Play(Index + 1);
        if (GameInput.GetKeyDown(previousKey) || GameInput.GetKeyDown(KeyCode.LeftArrow)) Play(Index - 1);
        if (GameInput.GetKeyDown(pauseKey) && player != null)
        {
            wantPlay = !wantPlay;
            if (wantPlay && finishedThis && Library.Count > 0) Play(Index);   // at the end: P plays it again
            else if (wantPlay) player.Play(); else player.Pause();
        }
        // Duration: stop the video when its time is up
        if (!finishedThis && player != null && Library.Count > 0 && Library[Index].duration > 0f && player.isPlaying &&
            player.time >= Library[Index].EndTime(player.length)) Finished();

        Charge -= Time.deltaTime;
        if (Charge <= 0f)
        {
            Charge = 0f;
            if (InsertBattery()) BuildingPlacer.ShowMessage("Battery empty: put in a new battery", 2.5f);
            else { TurnOff(true); BuildingPlacer.ShowMessage("The camera's battery is empty: find a 9V Battery", 3f); }
        }
        UpdateScreen();
    }

    /// <summary>Brings the camera from the hand up to the eyes, the screen facing you (uses the hand's extra-pose slot).</summary>
    void ApplyRaise()
    {
        if (liftable == null) return;
        if (raise <= 0f || screenRenderer == null) { liftable.AttackOffset = Vector3.zero; liftable.AttackEuler = Vector3.zero; return; }
        float k = raise * raise * (3f - 2f * raise);
        Vector3 hand = liftable.IsInLeftHand ? liftable.handPositionWithAxe : liftable.handPosition;
        Quaternion handRot = Quaternion.Euler(liftable.handEuler);
        // Facing you = no rotation at all relative to the view; then put the screen's centre at the view point.
        Vector3 screenCentre = Vector3.Scale(transform.localScale, screenRenderer.transform.localPosition);
        Vector3 pivot = new Vector3(viewOffset.x, viewOffset.y, ViewDistance()) - screenCentre;
        liftable.AttackOffset = Vector3.Lerp(Vector3.zero, pivot - hand, k);
        liftable.AttackEuler = Quaternion.Slerp(Quaternion.identity, Quaternion.Inverse(handRot), k).eulerAngles;
    }

    /// <summary>How far from the eye the screen must be to fill Screen Fill of the view (uses the camera that draws the hand).</summary>
    float ViewDistance()
    {
        Camera cam = transform.parent != null ? transform.parent.GetComponent<Camera>() : null;
        if (cam != null)
            foreach (Camera c in cam.GetComponentsInChildren<Camera>())
                if ((c.cullingMask & (1 << gameObject.layer)) != 0) { cam = c; break; }   // the hand-view (overlay) camera
        float fov = cam != null ? cam.fieldOfView : 60f;
        float h = screenRenderer.transform.lossyScale.y;
        return Mathf.Max(0.05f, h / (2f * Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad) * screenFill));
    }

    // ------------------------------------------------------------------ on / off

    void TurnOn()
    {
        if (Charge <= 0f && !InsertBattery())
        {
            BuildingPlacer.ShowMessage("The camera needs a 9V Battery", 2.5f);
            return;
        }
        uploading.Clear();
        foreach (MemoryChipObject c in MemoryChipObject.Carried) if (c != null) uploading.Add(c);
        if (uploading.Count == 0 && Library.Count == 0)
        {
            BuildingPlacer.ShowMessage("No videos yet: find memory chips", 3f);
            return;
        }
        PlaySound(switchOnSound, transform.position);
        LockPlayer(true);
        EnsurePlayer();
        ShowScreen(true);
        if (uploading.Count > 0) { uploadT = 0f; StartUploadStatic(); return; }   // upload first, then play
        ScreenOn = true;
        Play(Mathf.Clamp(Index, 0, Library.Count - 1));
    }

    void UpdateUpload()
    {
        uploadT += Time.deltaTime;
        if (uploadT < uploadSeconds * uploading.Count) return;
        int first = Library.Count;
        var counter = FindAnyObjectByType<InventoryItemCounter>();
        foreach (MemoryChipObject c in uploading)
        {
            MemoryChipObject.Carried.Remove(c);
            if (counter != null) counter.RemoveItem(c.itemName, 1);
            AddToLibrary(c, true);
        }
        StopUploadStatic();
        PlaySound(uploadSound, transform.position);
        BuildingPlacer.ShowMessage(uploading.Count == 1 ? "Memory chip uploaded" : $"{uploading.Count} memory chips uploaded", 2.5f);
        uploading.Clear();
        uploadT = -1f;
        ScreenOn = true;
        Play(Mathf.Min(first, Library.Count - 1));
    }

    void TurnOff(bool sound)
    {
        if (uploadT >= 0f) { uploadT = -1f; uploading.Clear(); StopUploadStatic(); }
        if (ScreenOn && sound) PlaySound(switchOffSound, transform.position);
        ScreenOn = false;
        if (player != null) player.Stop();
        ShowScreen(false);
        LockPlayer(false);
    }

    void LockPlayer(bool on)
    {
        if (on && walkWhileWatching) on = false;   // keep walking / looking around
        if (on == menuLocked) return;
        menuLocked = on;
        InventoryUI.OtherMenuOpen = on;   // no walking / looking around while watching
    }

    bool InsertBattery()
    {
        if (!GhostSlot.TakeOne(batteryItem)) return false;
        Charge = Mathf.Min(secondsPerBattery, Charge + secondsPerBattery * BatteryFill);   // balance spec: a battery = +50%
        return true;
    }

    // ------------------------------------------------------------------ video

    void EnsurePlayer()
    {
        if (rt == null) { rt = new RenderTexture(resolution.x, resolution.y, 0) { name = "Video Camera Screen" }; rt.Create(); }
        if (player == null)
        {
            player = gameObject.AddComponent<VideoPlayer>();
            player.playOnAwake = false;
            player.isLooping = false;
            player.renderMode = VideoRenderMode.RenderTexture;
            player.targetTexture = rt;
            player.audioOutputMode = VideoAudioOutputMode.Direct;
            player.loopPointReached += _ => Finished();
            player.errorReceived += (_, msg) => Debug.LogWarning("Video Camera: " + msg, this);
            player.prepareCompleted += p =>
            {
                if (Library.Count > 0 && Library[Index].startAt > 0f) p.time = Library[Index].startAt;   // Start At
                if (ScreenOn && wantPlay && !p.isPlaying) p.Play();
            };
        }
        if (noise == null) noise = new Texture2D(96, 54, TextureFormat.RGB24, false) { filterMode = FilterMode.Point };
        if (dark == null) { dark = new Texture2D(1, 1); dark.SetPixel(0, 0, new Color(0.03f, 0.05f, 0.09f)); dark.Apply(); }
        if (screenRenderer != null && screenMat == null)
        {
            screenMat = new Material(Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Texture"));
            screenRenderer.sharedMaterial = screenMat;
        }
    }

    void Play(int index)
    {
        if (Library.Count == 0 || player == null) return;
        Index = (index % Library.Count + Library.Count) % Library.Count;
        Recording r = Library[Index];
        r.isNew = false;
        wantPlay = true;
        finishedThis = false;
        player.SetDirectAudioVolume(0, volume);
        bool same = (r.clip != null && player.source == VideoSource.VideoClip && player.clip == r.clip)
                 || (r.clip == null && !string.IsNullOrWhiteSpace(r.file) && player.source == VideoSource.Url && player.url == ResolveFile(r.file));
        if (same && player.isPrepared) { player.time = r.startAt; player.Play(); return; }   // same video: rewind (Stop + Play of the same file can hang)
        player.Stop();
        if (r.clip != null) { player.source = VideoSource.VideoClip; player.clip = r.clip; player.Play(); }
        else if (!string.IsNullOrWhiteSpace(r.file)) { player.source = VideoSource.Url; player.url = ResolveFile(r.file); player.Play(); }
        else { player.clip = null; player.url = ""; }
    }

    /// <summary>The current video ended (or its Duration is up): sound after watching, then the next new video.</summary>
    void Finished()
    {
        if (finishedThis || !ScreenOn || Library.Count == 0) return;
        finishedThis = true;
        Recording r = Library[Index];
        if (!r.afterPlayed && r.afterAudio != null)
        {
            r.afterPlayed = true;
            var go = new GameObject("Memory Chip - After Watching");
            var a = go.AddComponent<AudioSource>();
            a.playOnAwake = false; a.spatialBlend = 0f;
            a.clip = r.afterAudio; a.volume = r.afterVolume;
            a.PlayDelayed(r.afterDelay);
            Destroy(go, r.afterDelay + r.afterAudio.length + 0.5f);
        }
        else r.afterPlayed = true;
        if (Index < Library.Count - 1) Play(Index + 1);
        else { player.Pause(); wantPlay = false; }   // last video: stays on its last picture (P = watch again)
    }

    static string ResolveFile(string f)
    {
        f = f.Trim();
        if (f.Contains("://") || Path.IsPathRooted(f)) return f;
        return Path.Combine(Application.streamingAssetsPath, f);
    }

    bool HasSource => player != null && (player.clip != null || !string.IsNullOrEmpty(player.url));
    /// <summary>True while a real video picture is showing (else: static noise).</summary>
    bool HasPicture => HasSource && player.isPrepared && player.frame >= 0;

    // ------------------------------------------------------------------ the little screen

    void ShowScreen(bool on)
    {
        if (screenRenderer != null) screenRenderer.enabled = on;
        foreach (TextMeshPro t in new[] { tState, tBattery, tTime, tTitle, tCenter }) if (t != null) t.gameObject.SetActive(on);
    }

    void UpdateScreen()
    {
        if (screenMat == null) return;
        Texture tex;
        bool blink = (Time.unscaledTime % 1f) < 0.6f;
        Recording r = ScreenOn && Library.Count > 0 ? Library[Index] : null;

        if (uploadT >= 0f)
        {
            tex = dark;
            float total = Mathf.Max(0.01f, uploadSeconds * uploading.Count), p = Mathf.Clamp01(uploadT / total);
            int n = Mathf.Min(uploading.Count, Mathf.FloorToInt(p * uploading.Count) + 1), bars = Mathf.RoundToInt(p * 12f);
            Set(tCenter, $"UPLOADING CHIP {n}/{uploading.Count}\n<mspace=0.6em>{new string('|', bars)}{new string('.', 12 - bars)}</mspace>  {Mathf.RoundToInt(p * 100f)}%");
            Set(tState, blink ? "USB" : ""); Set(tTime, ""); Set(tTitle, "");
            ApplyFilter(null, false);
        }
        else
        {
            if (HasPicture) tex = rt;
            else { tex = noise; AnimateNoise(); }
            if (HasPicture && r != null && r.dropouts > 0f && wantPlay && Random.value < r.dropouts * Time.deltaTime) dropoutUntil = Time.unscaledTime + Random.Range(0.05f, 0.18f);
            if (HasPicture && Time.unscaledTime < dropoutUntil) { tex = noise; AnimateNoise(); }   // signal drop-out
            ApplyFilter(r, HasPicture && tex == rt);
            Set(tState, !HasSource ? (blink ? "NO SIGNAL" : "") : wantPlay ? (blink ? "PLAY" : "") : "PAUSE");
            Set(tTime, HasPicture && r != null ? $"{Clock(player.time - r.startAt)} / {Clock(r.EndTime(player.length) - r.startAt)}" : "--:--");
            Set(tTitle, r != null ? $"{Index + 1}/{Library.Count}  {r.title}" : "");
            Set(tCenter, r != null && !HasPicture ? (string.IsNullOrWhiteSpace(r.note) ? "(no video on this chip)" : r.note) : "");
        }
        Set(tBattery, "BATT " + BatteryText());
        screenMat.mainTexture = tex;
        if (screenMat.HasProperty("_BaseMap")) screenMat.SetTexture("_BaseMap", tex);
    }

    /// <summary>Old-footage look: tint plus a random brightness flicker (screen colour).</summary>
    void ApplyFilter(Recording r, bool picture)
    {
        Color c = Color.white;
        if (picture && r != null)
        {
            c = r.tint;
            if (r.flicker && r.flickerStrength > 0f)
            {
                if (Time.unscaledTime >= nextFlicker)
                {
                    nextFlicker = Time.unscaledTime + Random.Range(0.5f, 1.5f) / Mathf.Max(1f, r.flickerSpeed);
                    float k = Random.value;
                    flickerValue = 1f - r.flickerStrength * (k * k);   // mostly small dips, now and then a big one
                }
                c *= flickerValue;
            }
            c.a = 1f;
        }
        screenMat.color = c;
        if (screenMat.HasProperty("_BaseColor")) screenMat.SetColor("_BaseColor", c);
    }

    void AnimateNoise()
    {
        var px = noise.GetPixels32();
        for (int i = 0; i < px.Length; i++) { byte v = (byte)Random.Range(20, 150); px[i] = new Color32(v, v, v, 255); }
        noise.SetPixels32(px);
        noise.Apply(false);
    }

    static void Set(TextMeshPro t, string s) { if (t != null && t.text != s) t.text = s; }

    /// <summary>Camcorder-style text drawn on the little screen itself (PLAY, battery, time, title).</summary>
    void BuildScreenText()
    {
        if (screenRenderer == null || tState != null) return;
        Transform s = screenRenderer.transform;
        var holder = new GameObject("Screen Text").transform;
        holder.SetParent(transform, false);
        holder.localPosition = s.localPosition + s.localRotation * new Vector3(0f, 0f, -0.0004f);
        holder.localRotation = s.localRotation;
        float w = s.localScale.x, h = s.localScale.y, pad = Mathf.Min(w, h) * 0.06f, line = h * 0.11f;

        TextMeshPro Make(string name, Vector2 pos, Vector2 size, TextAlignmentOptions align, float maxSize /* text height, metres */)
        {
            var g = new GameObject(name);
            g.layer = gameObject.layer;
            g.transform.SetParent(holder, false);
            var t = g.AddComponent<TextMeshPro>();
            t.rectTransform.sizeDelta = size;
            t.rectTransform.localPosition = pos;
            t.alignment = align;
            t.enableAutoSizing = false;
            t.fontSize = 1f;
            float unit = Mathf.Max(1e-5f, t.GetPreferredValues("Hg").y);   // text height at font size 1
            t.fontSize = maxSize / unit;
            t.color = textColor;
            t.textWrappingMode = name == "Center" ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
            t.overflowMode = TextOverflowModes.Ellipsis;
            t.fontStyle = FontStyles.Bold;
            t.outlineWidth = 0.15f;
            t.outlineColor = new Color32(0, 0, 0, 200);
            t.text = "";
            return t;
        }
        float top = h / 2f - pad - line / 2f, bottom = -h / 2f + pad + line / 2f, half = (w - pad * 2f) / 2f;
        float big = line * 0.8f;   // text height in metres
        tState = Make("State", new Vector2(-w / 2f + pad + half / 2f, top), new Vector2(half, line), TextAlignmentOptions.Left, big);
        tBattery = Make("Battery", new Vector2(w / 2f - pad - half / 2f, top), new Vector2(half, line), TextAlignmentOptions.Right, big);
        tTime = Make("Time", new Vector2(w / 2f - pad - half / 2f, bottom), new Vector2(half, line), TextAlignmentOptions.Right, big);
        tTitle = Make("Title", new Vector2(-w / 2f + pad + half / 2f, bottom), new Vector2(half, line), TextAlignmentOptions.Left, big);
        tCenter = Make("Center", Vector2.zero, new Vector2(w - pad * 4f, h * 0.5f), TextAlignmentOptions.Center, big);
        // The text is mirrored if it faces the other way than the quad (a quad shows its face towards -Z, like TMP).
    }

    // ------------------------------------------------------------------ hints (small text, no window)

    void OnGUI()
    {
        // Just holding it: no text (the HUD's tool panel shows the battery bar and how many videos). Watching: the keys.
        if (!Held || !Watching) return;
        float k = Screen.height / 1080f;
        if (hintStyle == null) hintStyle = new GUIStyle(GUI.skin.label) { wordWrap = false };
        hintStyle.normal.textColor = Color.white;
        hintStyle.fontSize = Mathf.RoundToInt(19 * k);
        string hint = $"{previousKey} / {nextKey}  other video      {pauseKey}  pause      {watchKey}  lower the camera";
        Rect r = new Rect(24 * k, Screen.height - 250 * k, 1400 * k, 32 * k);
        GUI.color = new Color(0, 0, 0, 0.85f); GUI.Label(new Rect(r.x + 2, r.y + 2, r.width, r.height), hint, hintStyle);
        GUI.color = Color.white; GUI.Label(r, hint, hintStyle);
    }

    string BatteryText() => Charge <= 0f ? "empty" : $"{Mathf.CeilToInt(Charge / secondsPerBattery * 100f)}%";
    static string Clock(double s) { int t = Mathf.Max(0, (int)s); return $"{t / 60:00}:{t % 60:00}"; }
}

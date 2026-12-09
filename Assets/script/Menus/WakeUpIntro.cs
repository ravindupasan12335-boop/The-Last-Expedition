using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

/// <summary>
/// Start of a new game: the player wakes up on the beach. The screen starts with closed eyes, the eyes blink open
/// (soft eyelids + a blur that clears), the view looks around by itself while the player's voice plays (the Voice
/// Sound Area at the start, e.g. "Voice Area 1"), and only when that is over does the player get control.
/// Runs after the New Game loading screen / cutscene. Skipped when a saved game is loaded.
/// Everything (blinks, blur, look-around, voice, delays) is set here in the Inspector.
/// Add with Tools > The Last Expedition > Intro > Add Wake-Up Intro (open scene).
/// </summary>
public class WakeUpIntro : MonoBehaviour
{
    [System.Serializable]
    public class Blink
    {
        [Tooltip("How open the eyes get (0 = shut, 1 = wide open).")]
        [Range(0f, 1f)] public float open = 1f;
        [Tooltip("Seconds to get there.")]
        [Min(0.02f)] public float seconds = 0.5f;
        [Tooltip("Seconds to stay like that before the next step.")]
        [Min(0f)] public float hold = 0.2f;
    }

    [System.Serializable]
    public class Look
    {
        [Tooltip("Where the view turns to, from where the player faces (degrees): X = left (-) / right (+), Y = down (+) / up (-).")]
        public Vector2 offset;
        [Tooltip("Seconds to turn there (eased).")]
        [Min(0.05f)] public float seconds = 2f;
        [Tooltip("Seconds to stay looking there.")]
        [Min(0f)] public float hold = 0.8f;
    }

    [Header("When")]
    [Tooltip("Also play it when pressing Play in the editor on this scene (off = only after New Game from the main menu).")]
    public bool playInEditor = true;
    [Tooltip("Seconds of closed eyes after the loading screen / cutscene before they start to open.")]
    [Min(0f)] public float startDelay = 1.5f;

    [Header("Eyes (blinking awake)")]
    public Color eyelidColor = Color.black;
    [Tooltip("Soft edge of the eyelids (share of the screen height).")]
    [Range(0f, 0.5f)] public float eyelidSoftness = 0.18f;
    public List<Blink> blinks = new List<Blink>
    {
        new Blink { open = 0.25f, seconds = 0.7f, hold = 0.25f },
        new Blink { open = 0f, seconds = 0.18f, hold = 0.35f },
        new Blink { open = 0.55f, seconds = 0.5f, hold = 0.4f },
        new Blink { open = 0.05f, seconds = 0.15f, hold = 0.15f },
        new Blink { open = 1f, seconds = 0.9f, hold = 0f },
    };
    [Tooltip("Blurry vision while waking up (needs Post Processing on).")]
    public bool blur = true;
    [Tooltip("Seconds for the blur to clear, from when the eyes first open.")]
    [Min(0f)] public float blurClearSeconds = 4f;

    [Header("Looking around")]
    public List<Look> lookAround = new List<Look>
    {
        new Look { offset = new Vector2(0f, 20f), seconds = 1.6f, hold = 0.6f },
        new Look { offset = new Vector2(-55f, 2f), seconds = 2.6f, hold = 1.0f },
        new Look { offset = new Vector2(50f, -6f), seconds = 3.4f, hold = 1.0f },
        new Look { offset = Vector2.zero, seconds = 2.0f, hold = 0f },
    };
    [Tooltip("Seconds after the eyes start opening before the view starts moving.")]
    [Min(0f)] public float lookDelay = 1.2f;

    [Header("Voice")]
    [Tooltip("The Voice Sound Area to play (empty = the Voice area the player starts in).")]
    public SoundArea voiceArea;
    [Tooltip("Seconds after the eyes start opening before the voice starts.")]
    [Min(0f)] public float voiceDelay = 1.0f;
    [Tooltip("Keep the player still until the voice has finished.")]
    public bool waitForVoice = true;
    [Tooltip("Never wait longer than this for the voice (seconds).")]
    [Min(1f)] public float maxVoiceWait = 60f;

    [Header("Control")]
    [Tooltip("Seconds after everything is over before the player can move.")]
    [Min(0f)] public float controlDelay = 0.6f;
    [Tooltip("Hide the HUD (bars, hotbar, quest panels) during the intro.")]
    public bool hideHud = true;
    [Tooltip("Hold this key to skip the intro (None = can't skip).")]
    public KeyCode skipKey = KeyCode.Space;
    [Min(0.1f)] public float skipHoldSeconds = 1f;

    [Header("Events")]
    public UnityEvent onFinished;

    /// <summary>True while the intro has the player (input locked).</summary>
    public static bool Playing { get; private set; }
    /// <summary>Set by the save system: the next scene start is a loaded game, so no intro.</summary>
    public static bool SkipNext;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Playing = false; SkipNext = false; }

    Image topLid, bottomLid, topSoft, bottomSoft;
    Canvas canvas;
    Volume blurVolume;
    float eyesOpen;
    bool skipped;
    float skipHeld;

    void Awake()
    {
        bool fromMenu = GameLoader.Busy;   // New Game from the main menu: the loader is still running
        if (SkipNext || (!fromMenu && !playInEditor && Application.isEditor))
        {
            SkipNext = false;
            enabled = false;
            return;
        }
        if (voiceArea == null) voiceArea = FindStartVoice();
        if (voiceArea != null) voiceArea.HoldBack();   // it plays when the intro says so, not as soon as the map starts
        BuildEyes();
        SetEyes(0f);
        Playing = true;
        Lock(true);
    }

    void Start() { if (enabled) StartCoroutine(Run()); }

    SoundArea FindStartVoice()
    {
        var player = FindAnyObjectByType<Cube_Player_Movement>();
        if (player == null) return null;
        foreach (var a in FindObjectsByType<SoundArea>(FindObjectsSortMode.None))
            if (a.kind == SoundArea.Kind.Voice && a.Contains(player.transform.position)) return a;
        return null;
    }

    void Lock(bool on)
    {
        InventoryUI.OtherMenuOpen = on;
        if (hideHud) { if (on) MenuHud.Covered(this); else MenuHud.Closed(this); }
        if (on) { Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; }
    }

    void Update()
    {
        if (!Playing) return;
        if (Time.timeScale > 0f) InventoryUI.OtherMenuOpen = true;   // a menu closing in between must not hand control back early
        if (skipKey != KeyCode.None && !GameLoader.Busy && Time.timeScale > 0f)
        {
            skipHeld = GameInput.GetKey(skipKey) ? skipHeld + Time.unscaledDeltaTime : 0f;
            if (skipHeld >= skipHoldSeconds) skipped = true;
        }
    }

    IEnumerator Run()
    {
        while (GameLoader.Busy) yield return null;   // loading screen / cutscene first (eyes stay shut under it)
        yield return Wait(startDelay);

        float t0 = Time.time;
        StartCoroutine(Blinks());
        StartCoroutine(LookAround(lookDelay));
        if (blur) StartCoroutine(ClearBlur());

        yield return Wait(voiceDelay);
        if (voiceArea != null && !skipped)
        {
            voiceArea.PlayVoiceNow();
            float waited = 0f;
            yield return null;
            while (waitForVoice && !skipped && voiceArea.VoiceBusy && waited < maxVoiceWait) { waited += Time.deltaTime; yield return null; }
        }
        while (!skipped && (blinking || looking)) yield return null;
        if (!skipped) yield return Wait(controlDelay);
        Finish();
    }

    bool blinking, looking;

    IEnumerator Wait(float seconds)
    {
        for (float t = 0f; t < seconds && !skipped; t += Time.deltaTime) yield return null;
    }

    IEnumerator Blinks()
    {
        blinking = true;
        foreach (Blink b in blinks)
        {
            float from = eyesOpen;
            for (float t = 0f; t < b.seconds && !skipped; t += Time.deltaTime)
            {
                SetEyes(Mathf.Lerp(from, b.open, Mathf.SmoothStep(0f, 1f, t / b.seconds)));
                yield return null;
            }
            SetEyes(b.open);
            yield return Wait(b.hold);
            if (skipped) break;
        }
        SetEyes(1f);
        blinking = false;
    }

    IEnumerator LookAround(float delay)
    {
        looking = true;
        yield return Wait(delay);
        Vector2 cur = ThirdPerson_Camera.LookOffset;
        foreach (Look l in lookAround)
        {
            Vector2 from = cur;
            for (float t = 0f; t < l.seconds && !skipped; t += Time.deltaTime)
            {
                cur = Vector2.Lerp(from, l.offset, Mathf.SmoothStep(0f, 1f, t / l.seconds));
                ThirdPerson_Camera.LookOffset = cur;
                yield return null;
            }
            cur = l.offset;
            ThirdPerson_Camera.LookOffset = cur;
            yield return Wait(l.hold);
            if (skipped) break;
        }
        // always end looking where the player faces, so taking control doesn't jump the view
        Vector2 end = ThirdPerson_Camera.LookOffset;
        for (float t = 0f; t < 0.6f && end.sqrMagnitude > 0.01f; t += Time.deltaTime)
        {
            ThirdPerson_Camera.LookOffset = Vector2.Lerp(end, Vector2.zero, Mathf.SmoothStep(0f, 1f, t / 0.6f));
            yield return null;
        }
        ThirdPerson_Camera.LookOffset = Vector2.zero;
        looking = false;
    }

    IEnumerator ClearBlur()
    {
        if (blurVolume == null)
        {
            var go = new GameObject("Wake-Up Blur");
            go.transform.SetParent(transform, false);
            blurVolume = go.AddComponent<Volume>();
            blurVolume.isGlobal = true; blurVolume.priority = 90f;
            blurVolume.profile = ScriptableObject.CreateInstance<VolumeProfile>();
            var dof = blurVolume.profile.Add<DepthOfField>(true);
            dof.mode.Override(DepthOfFieldMode.Gaussian);
            dof.gaussianStart.Override(0f); dof.gaussianEnd.Override(0.6f); dof.gaussianMaxRadius.Override(1.5f);
            dof.highQualitySampling.Override(true);
        }
        blurVolume.weight = 1f;
        while (eyesOpen < 0.05f && !skipped) yield return null;
        for (float t = 0f; t < blurClearSeconds && !skipped; t += Time.deltaTime)
        {
            blurVolume.weight = 1f - Mathf.SmoothStep(0f, 1f, t / blurClearSeconds);
            yield return null;
        }
        blurVolume.weight = 0f;
    }

    void Finish()
    {
        StopAllCoroutines();
        SetEyes(1f);
        if (blurVolume != null) blurVolume.weight = 0f;
        ThirdPerson_Camera.LookOffset = Vector2.zero;
        if (skipped && voiceArea != null && !voiceArea.Triggered) voiceArea.PlayVoiceNow();   // skipping still plays the line
        Playing = false;
        Lock(false);
        if (canvas != null) canvas.gameObject.SetActive(false);
        StoryAutoSave.Reach(StoryAutoSave.NewGame);   // first autosave: right after waking up
        onFinished?.Invoke();
    }

    void OnDisable()
    {
        if (!Playing) return;   // stopped mid-way (scene change, play mode stopped): give control back
        Playing = false;
        ThirdPerson_Camera.LookOffset = Vector2.zero;
        Lock(false);
    }

    // ------------------------------------------------------------------ eyelids

    void BuildEyes()
    {
        var cgo = new GameObject("Wake-Up Eyes");
        cgo.transform.SetParent(transform, false);
        canvas = cgo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 900;   // over the HUD and messages, under the loading screen (1000) and menus
        var soft = SoftTexture();
        topLid = Part("Top Lid", cgo.transform, null);
        bottomLid = Part("Bottom Lid", cgo.transform, null);
        topSoft = Part("Top Edge", cgo.transform, soft);
        bottomSoft = Part("Bottom Edge", cgo.transform, soft);
        bottomSoft.rectTransform.localScale = new Vector3(1f, -1f, 1f);   // fade the other way
    }

    Image Part(string name, Transform parent, Texture2D tex)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        Image img;
        if (tex != null)
        {
            var raw = go.AddComponent<Image>();
            raw.sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f));
            img = raw;
        }
        else img = go.AddComponent<Image>();
        img.color = eyelidColor; img.raycastTarget = false;
        var r = img.rectTransform; r.pivot = new Vector2(0.5f, 0.5f); r.offsetMin = r.offsetMax = Vector2.zero;
        return img;
    }

    static Texture2D SoftTexture()
    {
        // top = solid, bottom = clear (smooth)
        var t = new Texture2D(1, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < 64; y++) { float a = Mathf.SmoothStep(0f, 1f, y / 63f); t.SetPixel(0, y, new Color(1, 1, 1, a)); }
        t.Apply();
        return t;
    }

    /// <summary>0 = shut (black), 1 = fully open (lids off screen).</summary>
    void SetEyes(float open)
    {
        eyesOpen = open;
        if (topLid == null) return;
        float soft = eyelidSoftness;
        // edge of each lid, from the screen middle (0) to past the screen edge when open
        float half = Mathf.Lerp(0f, 0.5f + soft, open);
        float topEdge = 0.5f + half, bottomEdge = 0.5f - half;
        Set(topLid, topEdge, 1.5f);
        Set(topSoft, topEdge - soft, topEdge);
        Set(bottomLid, -0.5f, bottomEdge);
        Set(bottomSoft, bottomEdge, bottomEdge + soft);
        foreach (var i in new[] { topLid, topSoft, bottomLid, bottomSoft }) i.color = eyelidColor;
        bool shut = open <= 0.001f;
        topSoft.enabled = bottomSoft.enabled = !shut;
        if (shut) { Set(topLid, 0.5f, 1.5f); Set(bottomLid, -0.5f, 0.5f); }
    }

    static void Set(Image img, float yMin, float yMax)
    {
        var r = img.rectTransform;
        r.anchorMin = new Vector2(0f, yMin); r.anchorMax = new Vector2(1f, yMax);
        r.offsetMin = r.offsetMax = Vector2.zero;
    }
}

using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Every UI sound (Resources/Audio/UI/...). Nothing to set up: it finds every button / slider / toggle / dropdown in
/// the open scenes and gives it a small UISoundHook, sorted by where it sits:
///
///   Backpack (Tab)     Bag/Open, Bag/Close when the window opens / closes
///                      Bag/Pocket     choosing one of the bag's pockets (6 variants, random)
///                      Button/Press   pressing any other button in the bag (an item, Info, Use...)
///                      Button/Release letting go of it. A quick click = both halves = the whole click sound;
///                                     holding = the press now, the release when you let go.
///   Journal (B)        Journal/Open, Journal/Close, Journal/Flip on every page turn (6 flips, random),
///                      the same Press / Release for its buttons, Journal/Crafting while an item is being crafted,
///                      Journal/Done when it is crafted.
///   Main / pause menu  Menu/Hover on hovering anything you can click, Menu/Button for buttons and settings tabs,
///                      Menu/Setting for changing a setting (sliders, toggles, dropdowns, key bindings, arrows),
///                      Menu/Start for New Game / Load / Resume / Continue, Menu/Quit for Quit / Main Menu.
///   Anywhere           Error whenever the game says no (not enough materials, slots full, locked, can't...),
///                      ItemBreaks when a tool breaks.
///
/// UI sounds ignore the pause (AudioListener.pause), so the pause menu has its sounds.
/// Hooks: BuildingPlacer.ShowMessage -> UIAudio.Message, CraftFX.Crafted -> UIAudio.CraftDone,
/// ItemDurability.Break -> UIAudio.ItemBreaks, the journal's TurnPage / ShowMessage(error) -> PageFlip / Error,
/// the Quit buttons wait for their sound (AfterQuitSound). Test: Tools > Audio > UI.
/// </summary>
public class UIAudio : MonoBehaviour
{
    public static bool Enabled = true;
    public static float Volume = 0.8f;

    const string F = "UI/";

    static UIAudio instance;
    static bool hooked;

    /// <summary>True while this plays the menu sounds (the old MenuSound then stays quiet).</summary>
    public static bool Handles => Enabled && instance != null;

    AudioSource src, craftSrc;
    float nextScan, lastError = -10f, lastHover = -10f;
    readonly HashSet<Object> watched = new HashSet<Object>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { instance = null; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        Ready();
        if (hooked) return;
        hooked = true;
        SceneManager.sceneLoaded += (s, m) => { if (Application.isPlaying) { Ready(); if (instance != null) instance.nextScan = 0f; } };
    }

    static void Ready()
    {
        if (instance != null || !Application.isPlaying) return;
        var go = new GameObject("UI Audio");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<UIAudio>();
    }

    public static void Ensure() { if (Application.isPlaying) Ready(); }

    void Awake()
    {
        src = gameObject.AddComponent<AudioSource>();
        src.playOnAwake = false;
        src.spatialBlend = 0f;
        src.ignoreListenerPause = true;
        src.priority = 20;
        craftSrc = gameObject.AddComponent<AudioSource>();
        craftSrc.playOnAwake = false;
        craftSrc.spatialBlend = 0f;
        craftSrc.ignoreListenerPause = true;
    }

    void OnDestroy() { if (instance == this) instance = null; }

    // ------------------------------------------------------------------ Playing

    /// <summary>A random clip from UI/&lt;folder&gt;, flat, heard even while paused.</summary>
    public static void Play(string folder, float volume = 1f, float pitchJitter = 0.03f)
    {
        if (!Enabled || !Application.isPlaying) return;
        Ready();
        AudioClip c = SoundBank.Pick(F + folder);
        if (c == null || instance == null) return;
        SoundControl.PlayOneShot(instance.src, c, Volume * volume, 1f + Random.Range(-pitchJitter, pitchJitter));
    }

    public static void Hover()
    {
        if (instance == null || Time.unscaledTime - instance.lastHover < 0.06f) return;
        instance.lastHover = Time.unscaledTime;
        Play("Menu/Hover", 0.45f, 0.02f);
    }

    /// <summary>The game said no (not enough materials, wrong pocket, slots full...).</summary>
    public static void Error()
    {
        if (instance == null) Ready();
        if (instance == null || Time.unscaledTime - instance.lastError < 0.25f) return;
        instance.lastError = Time.unscaledTime;
        Play("Error", 0.85f, 0f);
    }

    /// <summary>Every on-screen message (BuildingPlacer.ShowMessage): the ones that refuse something get the error sound.</summary>
    public static void Message(string text)
    {
        if (IsRejection(text)) Error();
    }

    static readonly string[] NoWords =
    {
        "can't", "cannot", "can not", "not enough", "no room", "no space", "locked", "is full", "are full", "slots full",
        "nothing to", "too far", "first", "you need", "needs ", "need a", "need an", "need the", "must ", "only ", "isn't",
        "doesn't", "won't", "missing", "already", "requires", "take the", "no ", "not "
    };

    public static bool IsRejection(string text)
    {
        if (string.IsNullOrEmpty(text)) return false;
        string t = text.ToLowerInvariant();
        if (t.Contains("broke") || t.Contains("about to break") || t.StartsWith("crafted") || t.StartsWith("dropped") || t.Contains("you feel")) return false;
        foreach (string w in NoWords)
            if (w == "no " || w == "not " ? t.StartsWith(w) || t.Contains(" " + w) : t.Contains(w)) return true;
        return false;
    }

    public static void ItemBreaks() => Play("ItemBreaks", 1f, 0.02f);
    public static void PageFlip() => Play("Journal/Flip", 0.8f, 0.04f);

    /// <summary>The crafted item is done (CraftFX.Crafted).</summary>
    public static void CraftDone()
    {
        if (instance != null && instance.craftSrc.isPlaying) instance.StartCoroutine(instance.FadeCraft());
        Play("Journal/Done", 1f, 0.02f);
    }

    /// <summary>Plays the quit sound's length before quitting, so it is heard (Application.Quit cuts every sound).</summary>
    public static void AfterQuitSound(System.Action quit)
    {
        if (!Handles || SoundBank.Count(F + "Menu/Quit") == 0) { quit(); return; }
        instance.StartCoroutine(instance.QuitLater(quit));
    }

    IEnumerator QuitLater(System.Action quit)
    {
        yield return new WaitForSecondsRealtime(0.4f);
        quit();
    }

    // ------------------------------------------------------------------ Every frame

    void Update()
    {
        if (Time.unscaledTime >= nextScan)
        {
            nextScan = Time.unscaledTime + 2f;   // a scene-wide search (inactive objects too): ~130k objects in MAP_Udula
            Scan();
        }
        Crafting();
    }

    // New buttons appear all the time (menus built in code, rows added): hook every one we haven't seen
    void Scan()
    {
        foreach (var s in FindObjectsByType<Selectable>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (s != null && s.GetComponent<UISoundHook>() == null) s.gameObject.AddComponent<UISoundHook>().Init(s);

        foreach (var inv in FindObjectsByType<LastExpedition.UI.Inventory.InventoryUIController>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (watched.Add(inv)) inv.OpenStateChanged += open => Play(open ? "Bag/Open" : "Bag/Close", 0.9f, 0.02f);
        foreach (var j in FindObjectsByType<LastExpedition.UI.Crafting.CraftingJournalUIController>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (watched.Add(j)) j.OpenStateChanged += open => Play(open ? "Journal/Open" : "Journal/Close", 0.9f, 0.02f);
        watched.RemoveWhere(o => o == null);
    }

    // The crafting sound runs while an item is being crafted (CraftingMenu's progress bar)
    CraftingMenu craftMenu;
    float nextCraftSearch;
    bool craftFading;

    void Crafting()
    {
        if (craftMenu == null && Time.unscaledTime >= nextCraftSearch)
        {
            nextCraftSearch = Time.unscaledTime + 2f;
            craftMenu = FindAnyObjectByType<CraftingMenu>();
        }
        bool crafting = Enabled && craftMenu != null && craftMenu.IsCrafting;
        if (crafting && !craftSrc.isPlaying && !craftFading)
        {
            AudioClip c = SoundBank.Pick(F + "Journal/Crafting");
            if (c == null) return;
            craftSrc.clip = c;
            craftSrc.loop = true;
            craftSrc.time = 0f;
            craftSrc.volume = Volume * 0.9f;
            craftSrc.Play();
        }
        else if (!crafting && craftSrc.isPlaying && !craftFading) StartCoroutine(FadeCraft());
    }

    IEnumerator FadeCraft()
    {
        if (craftFading) yield break;
        craftFading = true;
        float v0 = SoundControl.BaseVolume(craftSrc);
        for (float t = 0f; t < 0.25f; t += Time.unscaledDeltaTime)
        {
            craftSrc.volume = v0 * (1f - t / 0.25f);
            yield return null;
        }
        craftSrc.Stop();
        craftFading = false;
    }
}

/// <summary>
/// Added by UIAudio to every Selectable: plays the right sound for where it sits (backpack, journal, menus).
/// </summary>
public class UISoundHook : MonoBehaviour, IPointerEnterHandler, IPointerDownHandler, IPointerUpHandler, IPointerClickHandler
{
    public enum Kind { Bag, Pocket, Journal, MenuButton, MenuStart, MenuQuit, Setting }
    public Kind kind;
    Selectable sel;
    bool held;
    float lastSetting = -10f;

    public void Init(Selectable s)
    {
        sel = s;
        kind = Classify(s);
        hideFlags = HideFlags.DontSave;
        // A dragged slider ticks as its value moves (toggles, dropdowns, arrows and key fields sound on the press)
        if (kind == Kind.Setting && s is Slider sl) sl.onValueChanged.AddListener(_ => SliderMoved());
    }

    bool Usable => sel != null && sel.IsInteractable() && UIAudio.Enabled;
    bool IsMenu => kind == Kind.MenuButton || kind == Kind.MenuStart || kind == Kind.MenuQuit || kind == Kind.Setting;

    public void OnPointerEnter(PointerEventData e) { if (Usable && IsMenu) UIAudio.Hover(); }

    public void OnPointerDown(PointerEventData e)
    {
        if (!Usable || e.button != PointerEventData.InputButton.Left) return;
        held = true;
        if (kind == Kind.Bag || kind == Kind.Journal) UIAudio.Play("Button/Press", 0.9f, 0.02f);
        else if (kind == Kind.Setting && !(sel is Slider)) { UIAudio.Play("Menu/Setting", 0.9f, 0.04f); lastSetting = Time.unscaledTime; }
    }

    public void OnPointerUp(PointerEventData e)
    {
        if (!held) return;
        held = false;
        if (sel != null && (kind == Kind.Bag || kind == Kind.Journal)) UIAudio.Play("Button/Release", 0.9f, 0.02f);
    }

    public void OnPointerClick(PointerEventData e)
    {
        if (!Usable || e.button != PointerEventData.InputButton.Left) return;
        switch (kind)
        {
            case Kind.Pocket: UIAudio.Play("Bag/Pocket", 0.85f, 0.03f); break;
            case Kind.MenuButton: UIAudio.Play("Menu/Button", 0.9f, 0.02f); break;
            case Kind.MenuStart: UIAudio.Play("Menu/Start", 1f, 0f); break;
            case Kind.MenuQuit: UIAudio.Play("Menu/Quit", 1f, 0f); break;
        }
    }

    void SliderMoved()
    {
        float now = Time.unscaledTime;
        if (!held || now - lastSetting < 0.07f) return;                    // moved by code / a tick, not a buzz
        lastSetting = now;
        UIAudio.Play("Menu/Setting", 0.7f, 0.05f);
    }

    // ------------------------------------------------------------------ Where is it?

    // Matched against the start of each word of the button's name and label ("Resumesid", "NEW GAME", "LoadSave")
    static readonly string[] StartWords = { "resume", "load", "continue", "play", "start" };
    static readonly string[] QuitWords = { "quit", "exit" };

    static List<string> Words(string s)
    {
        var list = new List<string>();
        var cur = new System.Text.StringBuilder();
        for (int i = 0; i < s.Length; i++)
        {
            char ch = s[i];
            bool letter = char.IsLetter(ch);
            bool newWord = !letter || (char.IsUpper(ch) && i > 0 && char.IsLower(s[i - 1]));
            if (newWord && cur.Length > 0) { list.Add(cur.ToString()); cur.Clear(); }
            if (letter) cur.Append(char.ToLowerInvariant(ch));
        }
        if (cur.Length > 0) list.Add(cur.ToString());
        return list;
    }

    static Kind Classify(Selectable s)
    {
        Transform t = s.transform;
        if (s.GetComponentInParent<LastExpedition.UI.Inventory.InventoryPocketButtonUI>(true) != null) return Kind.Pocket;
        if (s.GetComponentInParent<LastExpedition.UI.Inventory.InventoryUIController>(true) != null
            || s.GetComponentInParent<BackpackInventoryBridge>(true) != null) return Kind.Bag;
        if (s.GetComponentInParent<LastExpedition.UI.Crafting.CraftingJournalUIController>(true) != null
            || s.GetComponentInParent<CraftingJournalBridge>(true) != null) return Kind.Journal;

        // Menus: a setting's control, or a button
        if (s is Slider || s is Toggle || s is Dropdown || s is TMPro.TMP_Dropdown || s is Scrollbar) return Kind.Setting;
        if (s.GetComponentInParent<LastExpedition.UI.Settings.SettingsRow>(true) != null || s.GetComponentInParent<RowHover>(true) != null) return Kind.Setting;

        List<string> words = Words(t.name + " " + Label(s));
        for (int i = 0; i < words.Count; i++)
        {
            string w = words[i];
            foreach (string q in QuitWords) if (w.StartsWith(q)) return Kind.MenuQuit;
            if (w == "main" && i + 1 < words.Count && words[i + 1].StartsWith("menu")) return Kind.MenuQuit;   // "Main Menu"
            if (w.StartsWith("mainmenu")) return Kind.MenuQuit;
        }
        for (int i = 0; i < words.Count; i++)
        {
            string w = words[i];
            foreach (string q in StartWords) if (w.StartsWith(q)) return Kind.MenuStart;
            if (w == "new" && i + 1 < words.Count && words[i + 1].StartsWith("game")) return Kind.MenuStart;    // "New Game"
            if (w.StartsWith("newgame")) return Kind.MenuStart;
        }
        return Kind.MenuButton;
    }

    static string Label(Selectable s)
    {
        var tmp = s.GetComponentInChildren<TMPro.TMP_Text>(true);
        if (tmp != null) return tmp.text;
        var txt = s.GetComponentInChildren<Text>(true);
        return txt != null ? txt.text : "";
    }
}

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// The radio repair quest (7 stages) and its tracker in the top-left corner of the screen.
///
/// Shows up by itself in any scene that has the player and the quest models (RadioQuestPart, placed by
/// Tools > The Last Expedition > Radio Quest). It shows the current stage and its objectives with tick boxes;
/// J hides / shows it. Hidden behind the blurred menus.
///
/// An objective is ticked when:
///   - the item is in the inventory (bag or hands): "Find a screwdriver" etc. Once found it stays ticked.
///   - its quest model shows it is done (fixed wires visible, burnt fuse gone, lamp on, antenna straight...).
///   - a gameplay script reports it: RadioQuest.Complete(RadioQuest.GeneratorFueled) etc. (keys below).
/// Stage n+1 starts when every objective of stage n is ticked. Finishing everything shows "Radio restored".
/// </summary>
public static class RadioQuest
{
    // keys for RadioQuest.Complete(...) - call these from the repair interactions
    public const string PanelOpened = "panel_opened";
    public const string WiringFixed = "wiring_fixed";
    public const string FuseReplaced = "fuse_replaced";
    public const string GeneratorFueled = "generator_fueled";
    public const string GeneratorBoltsTight = "generator_bolts_tight";
    public const string GeneratorStarted = "generator_started";
    public const string BatteryInstalled = "battery_installed";
    public const string AntennaStraightened = "antenna_straightened";
    public const string AntennaBoltsTight = "antenna_bolts_tight";
    public const string AntennaCableConnected = "antenna_cable_connected";
    public const string ScriptRead = "radio_script_read";
    public const string RadioTuned = "radio_tuned";
    /// <summary>Intro: "Search the facility" until the player walks up to the radio (set by the tracker).</summary>
    public const string RadioFound = "radio_found";

    static readonly HashSet<string> done = new HashSet<string>();

    /// <summary>Fired when anything gets ticked (key = objective key).</summary>
    public static event System.Action<string> Progress;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { done.Clear(); Progress = null; }

    public static void Complete(string key)
    {
        if (string.IsNullOrEmpty(key) || !done.Add(key)) return;
        Progress?.Invoke(key);
    }

    public static bool IsDone(string key) => done.Contains(key);

    /// <summary>Every ticked key (for saving).</summary>
    public static IEnumerable<string> DoneKeys => done;

    // ------------------------------------------------------------------ the stages
    public enum Kind { Item, Flag }

    public class Objective
    {
        public string text, key; public Kind kind; public string[] items; public string partShown, partHidden;
    }

    public class Stage { public string title, where; public Objective[] objectives; }

    static Objective Find(string text, string key, params string[] items) =>
        new Objective { text = text, key = key, kind = Kind.Item, items = items };
    static Objective Do(string text, string key, string partShown = null, string partHidden = null) =>
        new Objective { text = text, key = key, kind = Kind.Flag, partShown = partShown, partHidden = partHidden };

    public static readonly Stage[] Stages =
    {
        new Stage { title = "Inspect the radio", where = "The MR300 radio on the desk in the station", objectives = new[] {
            Find("Find a screwdriver", "has_screwdriver", "screwdriver"),
            Do("Unscrew the radio's maintenance panel", PanelOpened, partHidden: "Panel") } },
        new Stage { title = "Repair the wiring", where = "Inside the radio: the terminal block under the panel", objectives = new[] {
            Find("Find a power cable", "has_cable", "powercable", "cable"),
            Find("Find duct tape", "has_tape", "ducttape"),
            Do("Reconnect the wires and tape them", WiringFixed, partShown: "WiresFixed") } },
        new Stage { title = "Replace the fuse", where = "The fuse holder inside the radio - a spare fuse lies on the desk", objectives = new[] {
            Find("Find a spare fuse", "has_fuse", "fuse"),
            Do("Swap out the burnt fuse (screwdriver)", FuseReplaced, partHidden: "BurntFuse") } },
        new Stage { title = "Restore generator power", where = "The generator outside the station", objectives = new[] {
            Find("Find gasoline", "has_gasoline", "gasoline"),
            Find("Find a spanner", "has_spanner", "spanner", "wrench"),
            Do("Pour the gasoline into the generator", GeneratorFueled),
            Do("Tighten its loose connections (spanner)", GeneratorBoltsTight),
            Do("Pull the start lever", GeneratorStarted, partShown: "StatusLampOn") } },
        new Stage { title = "Install the radio battery", where = "The battery bay beside the radio", objectives = new[] {
            Find("Find the radio battery", "has_radio_battery", "radiobattery"),
            Do("Fit it in the battery bay and connect it", BatteryInstalled) } },
        new Stage { title = "Repair the antenna", where = "The antenna mast outside, past the generator", objectives = new[] {
            Find("Find a hammer", "has_hammer", "hammer"),
            Do("Straighten the bent support (hammer)", AntennaStraightened, partShown: "AntennaStraight"),
            Do("Tighten the mounting bolts (spanner)", AntennaBoltsTight),
            Do("Plug in the antenna cable and tape it", AntennaCableConnected, partShown: "AntennaCableConnected") } },
        new Stage { title = "Establish communication", where = "Back at the radio desk: the script sheet and the dial", objectives = new[] {
            Do("Read the radio script", ScriptRead),
            Do("Turn the dial to the right frequency", RadioTuned) } },
    };

    /// <summary>Index of the first stage that isn't finished; Stages.Length = all done.</summary>
    public static int CurrentStage
    {
        get
        {
            for (int s = 0; s < Stages.Length; s++)
                foreach (Objective o in Stages[s].objectives)
                    if (!IsDone(o.key)) return s;
            return Stages.Length;
        }
    }

    /// <summary>Ticks whatever the inventory and the quest models already show. Called by the tracker.</summary>
    public static void Refresh(InventoryItemCounter counter)
    {
        foreach (Stage st in Stages)
            foreach (Objective o in st.objectives)
            {
                if (IsDone(o.key)) continue;
                if (o.kind == Kind.Item) { foreach (string w in o.items) if (OwnedName(counter, w) != null) { Complete(o.key); break; } }
                else if (o.partShown != null) { var p = RadioQuestPart.Find(o.partShown); if (p != null && p.gameObject.activeInHierarchy) Complete(o.key); }
                else if (o.partHidden != null) { var p = RadioQuestPart.Find(o.partHidden); if (p != null && !p.gameObject.activeInHierarchy) Complete(o.key); }
            }
    }

    /// <summary>
    /// The name an owned item is counted under, for keywords like "spanner|wrench" (any of them, letters only,
    /// "PowerCable" / "Power Cable" both match "powercable"), or null if none is in the bag or hands.
    /// </summary>
    public static string OwnedName(InventoryItemCounter counter, string words)
    {
        if (counter == null || string.IsNullOrEmpty(words)) return null;
        string[] ws = words.Split('|');
        foreach (var kv in counter.Counts)
        {
            if (kv.Value <= 0) continue;
            string n = Squash(kv.Key);
            foreach (string w in ws) if (w.Length > 0 && n.Contains(w)) return kv.Key;
        }
        return null;
    }

    /// <summary>The player's inventory counter (where pickups go).</summary>
    public static InventoryItemCounter Counter()
    {
        PlayerInventory inv = Object.FindAnyObjectByType<PlayerInventory>();
        InventoryItemCounter c = inv != null ? inv.GetComponent<InventoryItemCounter>() : null;
        return c != null ? c : Object.FindAnyObjectByType<InventoryItemCounter>();
    }

    static string Squash(string s)
    {
        var sb = new System.Text.StringBuilder();
        foreach (char c in (s ?? "").ToLowerInvariant()) if (char.IsLetterOrDigit(c)) sb.Append(c);
        return sb.ToString();
    }

    // ------------------------------------------------------------------ spawning the tracker
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        RadioQuestTracker.SpawnIfNeeded();
    }

    static void OnSceneLoaded(Scene s, LoadSceneMode m) => RadioQuestTracker.SpawnIfNeeded();
}

/// <summary>The quest panel in the top-left corner (built in code, no prefab needed).</summary>
public class RadioQuestTracker : MonoBehaviour
{
    public KeyCode toggleKey = KeyCode.J;
    [Tooltip("The quest shows in the top-left corner while the player is this close (metres) to any radio quest part.")]
    public float discoverDistance = 25f;
    [Tooltip("Extra metres before it hides again when walking away (so it doesn't flicker at the edge).")]
    public float hideMargin = 5f;
    [Tooltip("'Search the facility' turns into the repair stages when the player comes this close (metres) to the radio.")]
    public float radioFoundDistance = 4f;

    /// <summary>The player has reached the facility at least once (the panel then stays).</summary>
    public static bool Discovered { get; private set; }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetDiscovered() => Discovered = false;
    RadioQuestPart[] questParts;
    bool near;

    static readonly Color Orange = new Color(1f, 0.62f, 0.18f);
    static readonly Color TextCol = new Color(0.95f, 0.92f, 0.85f);
    static readonly Color DoneCol = new Color(0.6f, 0.6f, 0.58f, 0.85f);

    Canvas canvas;
    RectTransform panel;
    Text title, stageLine, whereLine, hint;
    Cube_Player_Movement player;
    float nextHint;
    bool screwsWired;
    readonly List<(GameObject row, Image box, Image tick, Text text)> rows = new List<(GameObject, Image, Image, Text)>();
    InventoryItemCounter counter;
    string shownState = "";
    bool hidden;
    float nextRefresh, finishedAt = -1f;
    CanvasGroup group;

    public static void SpawnIfNeeded()
    {
        if (FindAnyObjectByType<RadioQuestTracker>() != null) return;
        if (FindAnyObjectByType<Cube_Player_Movement>() == null) return;                       // menus, scenes without the player
        if (FindAnyObjectByType<RadioQuestPart>(FindObjectsInactive.Include) == null) return;  // no quest models here
        new GameObject("Radio Quest Tracker").AddComponent<RadioQuestTracker>();
    }

    void Awake()
    {
        canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 5;
        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;

        var pgo = new GameObject("Quest Panel", typeof(RectTransform));
        panel = (RectTransform)pgo.transform;
        panel.SetParent(transform, false);
        panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(0f, 1f);
        panel.anchoredPosition = new Vector2(28f, -28f);
        group = pgo.AddComponent<CanvasGroup>();
        group.blocksRaycasts = false; group.interactable = false;
        var bg = pgo.AddComponent<Image>();
        bg.color = new Color(0.04f, 0.04f, 0.04f, 0.55f); bg.raycastTarget = false;
        var v = pgo.AddComponent<VerticalLayoutGroup>();
        v.padding = new RectOffset(18, 22, 14, 16); v.spacing = 6f;
        v.childControlWidth = v.childControlHeight = true; v.childForceExpandWidth = v.childForceExpandHeight = false;
        var fit = pgo.AddComponent<ContentSizeFitter>();
        fit.horizontalFit = fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        // orange bar down the left edge
        var bar = new GameObject("Accent", typeof(RectTransform), typeof(LayoutElement));
        bar.transform.SetParent(panel, false);
        bar.GetComponent<LayoutElement>().ignoreLayout = true;
        var br = (RectTransform)bar.transform;
        br.anchorMin = new Vector2(0f, 0f); br.anchorMax = new Vector2(0f, 1f); br.pivot = new Vector2(0f, 0.5f);
        br.sizeDelta = new Vector2(4f, 0f); br.anchoredPosition = Vector2.zero;
        var bi = bar.AddComponent<Image>(); bi.color = Orange; bi.raycastTarget = false;

        title = MakeText(panel, "Title", 15, Orange);
        title.text = "QUEST  ·  RESTORE THE RADIO";
        stageLine = MakeText(panel, "Stage", 22, TextCol);
        whereLine = MakeText(panel, "Where", 15, new Color(0.75f, 0.75f, 0.7f));
        whereLine.fontStyle = FontStyle.Italic;

        // hover hint under the crosshair: "[F] Unscrew the maintenance panel" / "You need: Screwdriver"
        hint = MakeText(transform, "Repair Hint", 20, TextCol);
        hint.alignment = TextAnchor.UpperCenter;
        var hr = hint.rectTransform;
        hr.anchorMin = hr.anchorMax = new Vector2(0.5f, 0.5f); hr.pivot = new Vector2(0.5f, 1f);
        hr.anchoredPosition = new Vector2(0f, -38f); hr.sizeDelta = new Vector2(900f, 60f);
        hint.supportRichText = true;
    }

    void UpdateHint()
    {
        if (Time.unscaledTime < nextHint) return;
        nextHint = Time.unscaledTime + 0.1f;
        if (player == null) player = FindAnyObjectByType<Cube_Player_Movement>();
        GameObject look = player != null ? player.LookTarget() : null;
        string text = "";
        if (look != null)
        {
            RadioTuningDial dial = look.GetComponentInParent<RadioTuningDial>();
            RadioRepairProxy proxy = look.GetComponentInParent<RadioRepairProxy>();
            if (dial == null && proxy != null && proxy.target != null) dial = proxy.target.GetComponent<RadioTuningDial>();
            if (dial != null)
            {
                string why = RadioQuest.IsDone(RadioQuest.RadioTuned) ? "" : dial.Blocker();
                text = RadioQuest.IsDone(RadioQuest.RadioTuned) ? "Signal locked"
                     : why.Length > 0 ? $"<color=#ff8a5c>{why}</color>" : "<color=#ffa040>[F]</color> Turn the frequency dial";
            }
            else
            {
                RadioRepairStep step = RadioRepairStep.Current(look);
                if (step != null)
                {
                    string why = step.Blocker(out _);
                    string key = "[F]";
                    if (step.leftClick)
                    {
                        key = "[Left click]";
                        RadioScrew screw = step.GetComponent<RadioScrew>();
                        int left = screw != null ? screw.Remaining() : 0;
                        if (why.Length == 0 && left > 0) why = $"{left} screw{(left == 1 ? "" : "s")} left";
                    }
                    text = $"<color=#ffa040>{key}</color> {step.action}" + (why.Length > 0 ? $"\n<size=16><color=#ff8a5c>{why}</color></size>" : "");
                }
            }
        }
        hint.text = text;
    }

    void Update()
    {
        if (toggleKey != KeyCode.None && GameInput.GetKeyDown(toggleKey)) hidden = !hidden;

        if (!screwsWired) { screwsWired = true; RadioScrew.EnsureWired(); }
        if (GameInput.GetMouseButtonDown(0) && Cursor.lockState == CursorLockMode.Locked && !MenuHud.AnyOpen)
        {
            if (player == null) player = FindAnyObjectByType<Cube_Player_Movement>();
            Camera cam = player != null ? player.GetComponentInChildren<Camera>() : null;
            if (cam == null || !cam.isActiveAndEnabled) cam = Camera.main;
            if (player != null && cam != null)
                RadioScrew.Click(player.LookTarget(), cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f)));
        }

        if (Time.unscaledTime >= nextRefresh)
        {
            nextRefresh = Time.unscaledTime + 0.4f;
            if (counter == null)
            {
                PlayerInventory inv = FindAnyObjectByType<PlayerInventory>();
                counter = inv != null ? inv.GetComponent<InventoryItemCounter>() : null;
                if (counter == null) counter = FindAnyObjectByType<InventoryItemCounter>();
            }
            CheckNear();
            int before = RadioQuest.CurrentStage;
            RadioQuest.Refresh(counter);
            int now = RadioQuest.CurrentStage;
            if (Discovered && now > before && before < RadioQuest.Stages.Length)
                BuildingPlacer.ShowMessage(now >= RadioQuest.Stages.Length
                    ? "Radio restored - a signal is coming through"
                    : $"Stage complete: {RadioQuest.Stages[before].title}", 3f);
            Redraw(now);
        }

        bool finished = RadioQuest.CurrentStage >= RadioQuest.Stages.Length;
        if (finished && finishedAt < 0f) finishedAt = Time.unscaledTime;
        float fade = finished ? Mathf.Clamp01(1f - (Time.unscaledTime - finishedAt - 6f) / 2f) : 1f;   // fades away 6 s after the end
        canvas.enabled = !MenuHud.Covering;
        bool showPanel = near && !hidden && fade > 0f;
        if (panel.gameObject.activeSelf != showPanel) panel.gameObject.SetActive(showPanel);
        group.alpha = fade;
        if (canvas.enabled) UpdateHint();
    }

    void CheckNear()
    {
        if (player == null) player = FindAnyObjectByType<Cube_Player_Movement>();
        if (player == null) return;
        if (questParts == null || questParts.Length == 0)
            questParts = FindObjectsByType<RadioQuestPart>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        Vector3 p = player.transform.position;
        float range = near ? discoverDistance + hideMargin : discoverDistance;
        float range2 = range * range;
        bool now = false;
        foreach (RadioQuestPart part in questParts)
            if (part != null && (part.transform.position - p).sqrMagnitude <= range2) { now = true; break; }
        if (now && !near)
        {
            shownState = "";   // draw the current stage fresh
            if (!Discovered) BuildingPlacer.ShowMessage("New objective: Search the facility  (J hides it)", 4f);
            Discovered = true;
        }
        near = now;
        if (near && !RadioQuest.IsDone(RadioQuest.RadioFound)) CheckRadioFound(p);
    }

    Transform radio;

    /// <summary>Close enough to the radio (its service panel, else any stage 1 part) ends "Search the facility".</summary>
    void CheckRadioFound(Vector3 p)
    {
        if (radio == null)
        {
            RadioQuestPart part = RadioQuestPart.Find("Panel");
            if (part == null) foreach (RadioQuestPart q in questParts) if (q != null && q.stage == 1) { part = q; break; }
            if (part == null) return;
            radio = part.transform;
        }
        if ((radio.position - p).sqrMagnitude > radioFoundDistance * radioFoundDistance) return;
        RadioQuest.Complete(RadioQuest.RadioFound);
        shownState = "";
        BuildingPlacer.ShowMessage("You found the radio. It's dead - time to get it working.", 4f);
    }

    void Redraw(int stage)
    {
        if (!RadioQuest.IsDone(RadioQuest.RadioFound) && stage < RadioQuest.Stages.Length)
        {
            if (shownState == "intro") return;
            shownState = "intro";
            stageLine.text = "Search the facility";
            whereLine.text = "Someone left in a hurry. Look around inside.";
            for (int i = 0; i < rows.Count; i++) rows[i].row.SetActive(false);
            var r = Row(0);
            r.row.SetActive(true); r.box.enabled = true; r.tick.enabled = false;
            r.text.text = "Find something that can call for help"; r.text.color = TextCol;
            return;
        }
        var sb = new System.Text.StringBuilder();
        if (stage < RadioQuest.Stages.Length)
            foreach (var o in RadioQuest.Stages[stage].objectives) sb.Append(RadioQuest.IsDone(o.key) ? '1' : '0');
        string state = stage + ":" + sb;
        if (state == shownState) return;
        shownState = state;

        if (stage >= RadioQuest.Stages.Length)
        {
            stageLine.text = "Radio restored";
            whereLine.text = "";
            foreach (var r in rows) r.row.SetActive(false);
            var last = Row(0); last.row.SetActive(true);
            last.text.text = "A distant signal is coming through..."; last.text.color = TextCol;
            last.box.enabled = last.tick.enabled = false;
            return;
        }

        RadioQuest.Stage st = RadioQuest.Stages[stage];
        stageLine.text = $"Stage {stage + 1}/{RadioQuest.Stages.Length}  –  {st.title}";
        whereLine.text = "Go to: " + st.where;
        for (int i = 0; i < rows.Count; i++) rows[i].row.SetActive(i < st.objectives.Length);
        for (int i = 0; i < st.objectives.Length; i++)
        {
            var r = Row(i);
            bool ok = RadioQuest.IsDone(st.objectives[i].key);
            r.row.SetActive(true);
            r.box.enabled = true;
            r.tick.enabled = ok;
            r.text.text = st.objectives[i].text;
            r.text.color = ok ? DoneCol : TextCol;
        }
    }

    (GameObject row, Image box, Image tick, Text text) Row(int i)
    {
        while (rows.Count <= i)
        {
            var go = new GameObject("Objective " + rows.Count, typeof(RectTransform));
            go.transform.SetParent(panel, false);
            var h = go.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 10f; h.childAlignment = TextAnchor.MiddleLeft;
            h.childControlWidth = h.childControlHeight = true; h.childForceExpandWidth = h.childForceExpandHeight = false;

            var boxGo = new GameObject("Box", typeof(RectTransform), typeof(LayoutElement));
            boxGo.transform.SetParent(go.transform, false);
            var le = boxGo.GetComponent<LayoutElement>(); le.preferredWidth = le.preferredHeight = 16f; le.minWidth = le.minHeight = 16f;
            var box = boxGo.AddComponent<Image>(); box.color = new Color(1f, 1f, 1f, 0.12f); box.raycastTarget = false;
            var outline = boxGo.AddComponent<Outline>(); outline.effectColor = new Color(0.95f, 0.92f, 0.85f, 0.7f); outline.effectDistance = new Vector2(1.5f, -1.5f);

            var tickGo = new GameObject("Tick", typeof(RectTransform));
            tickGo.transform.SetParent(boxGo.transform, false);
            var tr = (RectTransform)tickGo.transform;
            tr.anchorMin = Vector2.zero; tr.anchorMax = Vector2.one; tr.offsetMin = new Vector2(3f, 3f); tr.offsetMax = new Vector2(-3f, -3f);
            var tick = tickGo.AddComponent<Image>(); tick.color = Orange; tick.raycastTarget = false;

            var text = MakeText(go.transform, "Text", 18, TextCol);
            rows.Add((go, box, tick, text));
        }
        return rows[i];
    }

    static Text MakeText(Transform parent, string name, int size, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var t = go.AddComponent<Text>();
        t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        t.fontSize = size; t.fontStyle = FontStyle.Bold; t.color = color;
        t.alignment = TextAnchor.MiddleLeft;
        t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false;
        var o = go.AddComponent<Outline>(); o.effectColor = new Color(0f, 0f, 0f, 0.8f); o.effectDistance = new Vector2(1.5f, -1.5f);
        return t;
    }
}

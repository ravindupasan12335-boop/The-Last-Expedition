using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

/// <summary>
/// A quest that lives in an area of the map, e.g. "SEARCH THE SHIPWRECK" on the shore.
/// Walking into the box shows the entry pop-up ("Search the wreck for a backpack, the crafting book...") and the
/// quest panel top-left, in the same look as the facility (radio) quest: title, stage, "Go to:" line and
/// objectives with tick boxes. Stages run in order; a stage is done when all its objectives are ticked.
/// Everything (texts, objectives, area, pop-up, messages, colours, sizes, position) can be changed in the Inspector.
/// Made and managed with Tools > The Last Expedition > Quests > Quest Area Tool. J hides / shows the panel.
/// Other scripts can tick a "Quest Key" objective with AreaQuest.Complete("key") (RadioQuest keys work too).
/// </summary>
public class AreaQuest : MonoBehaviour
{
    public enum ObjectiveType
    {
        [Tooltip("Have this item in the inventory (bag or hands). Uses Item Names + Amount.")] HaveItem,
        [Tooltip("Pick up these objects in the world (done when each is picked up, hidden or destroyed).")] PickUpObjects,
        [Tooltip("Pick up the backpack (unlocks the bag).")] FindBackpack,
        [Tooltip("Pick up the crafting book (unlocks crafting).")] FindCraftingBook,
        [Tooltip("Walk to the Place (within Place Radius).")] ReachPlace,
        [Tooltip("Done when a script calls AreaQuest.Complete(Quest Key) - or the RadioQuest key is done.")] QuestKey,
    }

    [System.Serializable]
    public class Objective
    {
        [Tooltip("Shown next to the tick box.")]
        public string text = "Find something";
        public ObjectiveType type = ObjectiveType.HaveItem;
        [Tooltip("HaveItem: any of these inventory item names counts (e.g. \"Video Camera\").")]
        public string[] itemNames = new string[0];
        [Tooltip("HaveItem: how many are needed.")]
        [Min(1)] public int amount = 1;
        [Tooltip("PickUpObjects: the objects to pick up (story items, inventory items...).")]
        public GameObject[] objects = new GameObject[0];
        [Tooltip("ReachPlace: where to go.")]
        public Transform place;
        [Min(0.5f)] public float placeRadius = 4f;
        [Tooltip("QuestKey: the key a script completes.")]
        public string questKey = "";
        [Tooltip("Adds \"(2/4)\" after the text when there is more than one to get.")]
        public bool showCount = true;
        [Tooltip("Once ticked it stays ticked (e.g. dropping the item later doesn't untick it).")]
        public bool stayDone = true;
        [Tooltip("Optional: finishing this objective also completes this quest key (for other quests / scripts).")]
        public string completesKey = "";
        [System.NonSerialized] public bool done;
    }

    [System.Serializable]
    public class Stage
    {
        [Tooltip("Stage line: \"Stage 1/2 – <title>\".")]
        public string title = "Search the area";
        [Tooltip("The italic \"Go to:\" line under it. Empty = no line.")]
        public string where = "";
        public List<Objective> objectives = new List<Objective>();
    }

    [System.Serializable]
    public class PanelLook
    {
        [Tooltip("Text before the quest title in the panel header.")]
        public string titlePrefix = "QUEST  ·  ";
        [Tooltip("Text before the Where line.")]
        public string wherePrefix = "Go to: ";
        public string stageFormat = "Stage {n}/{total}  –  {title}";
        [Tooltip("Shown in the stage line once everything is done.")]
        public string finishedLine = "Quest complete";
        public string finishedWhere = "";
        [Header("Colours (facility quest look)")]
        public Color accent = new Color(1f, 0.62f, 0.18f);
        public Color text = new Color(0.95f, 0.92f, 0.85f);
        public Color doneText = new Color(0.6f, 0.6f, 0.58f, 0.85f);
        public Color whereText = new Color(0.75f, 0.75f, 0.7f);
        public Color background = new Color(0.04f, 0.04f, 0.04f, 0.55f);
        public Color tickBox = new Color(1f, 1f, 1f, 0.12f);
        [Header("Sizes")]
        [Min(8)] public int titleSize = 15;
        [Min(8)] public int stageSize = 22;
        [Min(8)] public int whereSize = 15;
        [Min(8)] public int objectiveSize = 18;
        [Min(8f)] public float tickBoxSize = 16f;
        [Min(0f)] public float accentWidth = 4f;
        [Header("Place on screen (from the top-left corner)")]
        public Vector2 position = new Vector2(28f, -28f);
        [Tooltip("Empty = the same font as the facility quest panel.")]
        public Font font;
        [Tooltip("Text drop outline (off = flat text).")]
        public bool outline = true;
    }

    [Header("Quest")]
    public string questTitle = "SEARCH THE SHIPWRECK";

    [Header("Area")]
    [Tooltip("Size of the box (metres): width, height, length. Drag the orange handles in the Scene view.")]
    public Vector3 size = new Vector3(60f, 30f, 60f);
    [Tooltip("The panel only shows while the player is inside the area (off = it stays after the first visit until the quest is done).")]
    public bool panelOnlyInside = true;
    [Tooltip("Leaving: the player has to be this far outside the box before the panel hides (stops flicker at the edge).")]
    [Min(0f)] public float leaveMargin = 4f;

    [Header("Entry pop-up (walking into the area)")]
    public bool showEntryPopup = true;
    public string entryTitle = "Search the shipwreck";
    [TextArea(2, 6)]
    public string entryText = "Wreckage is scattered along the shore. Search it for a backpack, the crafting book, a guide book and a video camera.";
    [Tooltip("Look of the pop-up (empty = the default story message look).")]
    public StoryMessageStyle entryStyle;
    [Tooltip("Closes after this long (seconds).")]
    [Min(1f)] public float entrySeconds = 8f;
    [Tooltip("Waits this long after walking in (seconds).")]
    [Min(0f)] public float entryDelay = 0.4f;
    [Tooltip("Shows again every time the player comes back (off = only the first time).")]
    public bool entryEveryTime = false;

    [Header("Stages (in order)")]
    public List<Stage> stages = new List<Stage>();

    [Header("Messages (centre of the screen, like the facility quest)")]
    public bool showStageMessages = true;
    [Tooltip("{done} = finished stage, {next} = new stage.")]
    [TextArea(1, 3)] public string stageCompleteMessage = "Stage complete: {done}\nNew objective: {next}";
    [Tooltip("{quest} = the quest title.")]
    [TextArea(1, 3)] public string questCompleteMessage = "Quest complete: {quest}";
    [Tooltip("Ticking a single objective shows this ({objective} = its text). Empty = no message.")]
    public string objectiveDoneMessage = "";
    [Min(1f)] public float messageSeconds = 4f;
    [Tooltip("Hides the panel this long after the quest is done (seconds).")]
    [Min(0f)] public float hideAfterDone = 6f;

    [Header("Panel look")]
    public PanelLook look = new PanelLook();
    public KeyCode toggleKey = KeyCode.J;

    [Header("Events")]
    public UnityEvent onFirstEnter;
    public UnityEvent onStageComplete;
    public UnityEvent onQuestComplete;

    // ------------------------------------------------------------------ static

    static readonly List<AreaQuest> all = new List<AreaQuest>();
    static readonly HashSet<string> keys = new HashSet<string>();
    static bool hidden;

    /// <summary>True while an area quest panel is on screen (the radio quest panel steps aside).</summary>
    public static bool PanelVisible { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { all.Clear(); keys.Clear(); hidden = false; PanelVisible = false; }

    /// <summary>Ticks every QuestKey objective that waits for this key.</summary>
    public static void Complete(string key) { if (!string.IsNullOrEmpty(key)) keys.Add(key); }
    /// <summary>Keys ticked with Complete (for saving).</summary>
    public static IEnumerable<string> DoneKeys => keys;
    /// <summary>New game / loading a save: forget the ticked keys, then (save) put these back.</summary>
    public static void ResetProgress(IEnumerable<string> restore = null) { keys.Clear(); if (restore != null) foreach (string k in restore) if (!string.IsNullOrEmpty(k)) keys.Add(k); }
    public static bool IsDone(string key) => !string.IsNullOrEmpty(key) && (keys.Contains(key) || RadioQuest.IsDone(key));

    // ------------------------------------------------------------------ state

    public int CurrentStage { get; private set; }
    public bool Finished => CurrentStage >= stages.Count;
    public bool Discovered { get; private set; }
    public bool PlayerInside { get; private set; }

    Cube_Player_Movement player;
    InventoryItemCounter counter;
    float nextRefresh, finishedAt = -1f, enteredAt = -1f;
    bool entryShownThisVisit, wantsPanel;
    string shownState = "";

    Canvas canvas;
    RectTransform panel;
    CanvasGroup group;
    Image background, accentBar;
    Text titleText, stageText, whereText;
    readonly List<(GameObject row, Image box, Image tick, Text text)> rows = new List<(GameObject, Image, Image, Text)>();

    void OnEnable() { if (!all.Contains(this)) all.Add(this); }
    void OnDisable() { all.Remove(this); wantsPanel = false; if (panel != null) panel.gameObject.SetActive(false); }

    void Start() => BuildUI();

    // ------------------------------------------------------------------ area

    public bool Contains(Vector3 p, float margin = 0f)
    {
        Vector3 l = Quaternion.Inverse(transform.rotation) * (p - transform.position);
        Vector3 h = size * 0.5f + Vector3.one * margin;
        return Mathf.Abs(l.x) <= h.x && Mathf.Abs(l.y) <= h.y && Mathf.Abs(l.z) <= h.z;
    }

    // ------------------------------------------------------------------ objectives

    /// <summary>How many of the objective are got, and how many are needed.</summary>
    void Progress(Objective o, out int got, out int need)
    {
        got = 0; need = 1;
        switch (o.type)
        {
            case ObjectiveType.HaveItem:
                need = Mathf.Max(1, o.amount);
                if (counter != null && o.itemNames != null)
                    foreach (string n in o.itemNames) if (!string.IsNullOrWhiteSpace(n)) got += counter.GetCount(n.Trim());
                break;
            case ObjectiveType.PickUpObjects:
                need = 0;
                if (o.objects != null)
                    foreach (GameObject g in o.objects)
                    {
                        if (ReferenceEquals(g, null)) continue;   // empty slot
                        need++;
                        if (PickedUp(g)) got++;
                    }
                if (need == 0) need = 1;   // nothing assigned yet: never ticks (the tool warns about it)
                break;
            case ObjectiveType.FindBackpack: got = BackpackObject.Unlocked ? 1 : 0; break;
            case ObjectiveType.FindCraftingBook: got = CraftingBookObject.Unlocked ? 1 : 0; break;
            case ObjectiveType.ReachPlace:
                if (o.place != null && player != null && Vector3.Distance(player.transform.position, o.place.position) <= o.placeRadius) got = 1;
                break;
            case ObjectiveType.QuestKey: got = IsDone(o.questKey) ? 1 : 0; break;
        }
        got = Mathf.Min(got, need);
    }

    static bool PickedUp(GameObject g)
    {
        if (g == null) return true;   // destroyed = taken
        var zone = g.GetComponent<StoryItemZone>();
        if (zone != null) return zone.Collected;
        return !g.activeInHierarchy;
    }

    bool UpdateObjectives(Stage s)
    {
        bool allDone = true;
        foreach (Objective o in s.objectives)
        {
            Progress(o, out int got, out int need);
            bool now = got >= need;
            if (now && !o.done)
            {
                if (!string.IsNullOrEmpty(o.completesKey)) Complete(o.completesKey);
                if (Discovered && !string.IsNullOrEmpty(objectiveDoneMessage))
                    BuildingPlacer.ShowMessage(objectiveDoneMessage.Replace("{objective}", o.text), Mathf.Min(3f, messageSeconds));
            }
            o.done = o.stayDone ? (o.done || now) : now;
            if (!o.done) allDone = false;
        }
        return allDone;
    }

    void Advance()
    {
        int guard = 0;
        while (!Finished && guard++ < 64 && UpdateObjectives(stages[CurrentStage]))
        {
            int before = CurrentStage;
            CurrentStage++;
            onStageComplete?.Invoke();
            if (!Discovered) continue;
            if (Finished)
            {
                if (!string.IsNullOrEmpty(questCompleteMessage)) BuildingPlacer.ShowMessage(questCompleteMessage.Replace("{quest}", questTitle), messageSeconds + 2f);
                onQuestComplete?.Invoke();
            }
            else if (showStageMessages && !string.IsNullOrEmpty(stageCompleteMessage))
                BuildingPlacer.ShowMessage(stageCompleteMessage.Replace("{done}", stages[before].title).Replace("{next}", stages[CurrentStage].title), messageSeconds);
        }
    }

    // ------------------------------------------------------------------ update

    void Update()
    {
        if (all.Count > 0 && all[0] == this && toggleKey != KeyCode.None && GameInput.GetKeyDown(toggleKey)) hidden = !hidden;

        if (Time.unscaledTime >= nextRefresh)
        {
            nextRefresh = Time.unscaledTime + 0.3f;
            if (player == null) player = FindAnyObjectByType<Cube_Player_Movement>();
            if (counter == null)
            {
                PlayerInventory inv = FindAnyObjectByType<PlayerInventory>();
                counter = inv != null ? inv.GetComponent<InventoryItemCounter>() : null;
                if (counter == null) counter = FindAnyObjectByType<InventoryItemCounter>();
            }
            if (player != null)
            {
                bool inside = Contains(player.transform.position, PlayerInside ? leaveMargin : 0f);
                if (inside && !PlayerInside) { enteredAt = Time.unscaledTime; entryShownThisVisit = false; shownState = ""; }
                PlayerInside = inside;
                if (inside && !Discovered && enteredAt >= 0f && Time.unscaledTime - enteredAt >= entryDelay)
                {
                    Discovered = true;
                    onFirstEnter?.Invoke();
                    ShowEntry();
                }
                else if (inside && Discovered && entryEveryTime && !entryShownThisVisit && !Finished && Time.unscaledTime - enteredAt >= entryDelay)
                    ShowEntry();
            }
            Advance();
            if (canvas != null) Redraw();
        }
        if (canvas == null) return;

        if (Finished && Discovered && finishedAt < 0f) finishedAt = Time.unscaledTime;
        float fade = Finished ? Mathf.Clamp01(1f - (Time.unscaledTime - finishedAt - hideAfterDone) / 2f) : 1f;
        wantsPanel = Discovered && (PlayerInside || !panelOnlyInside) && fade > 0f && stages.Count > 0;

        // only one area quest uses the corner: the first one that wants it; the temple quest has it inside the temple
        AreaQuest owner = null;
        foreach (AreaQuest q in all) if (q != null && q.wantsPanel) { owner = q; break; }
        canvas.enabled = !MenuHud.HideHud;
        bool show = owner == this && !hidden && !TempleQuest.PanelVisible;
        if (panel.gameObject.activeSelf != show) panel.gameObject.SetActive(show);
        group.alpha = fade;
        if (owner == this || owner == null) PanelVisible = show && canvas.enabled;
    }

    void ShowEntry()
    {
        entryShownThisVisit = true;
        if (showEntryPopup && !Finished && (!string.IsNullOrEmpty(entryTitle) || !string.IsNullOrEmpty(entryText)))
            StoryMessageUI.Show(entryTitle, entryText, entryStyle, entrySeconds);
    }

    /// <summary>Shows the entry pop-up now (e.g. from the Quest Area Tool while playing).</summary>
    public void PreviewEntryPopup() { if (showEntryPopup) StoryMessageUI.Show(entryTitle, entryText, entryStyle, entrySeconds); }

    // ------------------------------------------------------------------ panel

    void Redraw()
    {
        string stageLine, where;
        var lines = new List<(string text, bool done)>();
        if (Finished)
        {
            stageLine = look.finishedLine;
            where = look.finishedWhere;
        }
        else
        {
            Stage s = stages[CurrentStage];
            stageLine = look.stageFormat.Replace("{n}", (CurrentStage + 1).ToString()).Replace("{total}", stages.Count.ToString()).Replace("{title}", s.title);
            where = string.IsNullOrEmpty(s.where) ? "" : look.wherePrefix + s.where;
            foreach (Objective o in s.objectives)
            {
                Progress(o, out int got, out int need);
                if (o.done) got = need;
                string t = o.text;
                if (o.showCount && need > 1) t += $"  ({got}/{need})";
                lines.Add((t, o.done));
            }
        }
        var sb = new System.Text.StringBuilder(questTitle).Append('|').Append(stageLine).Append('|').Append(where);
        foreach (var l in lines) sb.Append('|').Append(l.text).Append(l.done);
        string state = sb.ToString();
        if (state == shownState) return;
        shownState = state;

        ApplyLook();
        titleText.text = look.titlePrefix + questTitle;
        stageText.text = stageLine;
        whereText.text = where;
        whereText.gameObject.SetActive(!string.IsNullOrEmpty(where));
        for (int i = 0; i < rows.Count; i++) rows[i].row.SetActive(i < lines.Count);
        for (int i = 0; i < lines.Count; i++)
        {
            var r = Row(i);
            r.row.SetActive(true);
            r.tick.enabled = lines[i].done;
            r.text.text = lines[i].text;
            r.text.color = lines[i].done ? look.doneText : look.text;
        }
    }

    /// <summary>Applies the Panel Look (also picks up changes made in the Inspector while playing).</summary>
    void ApplyLook()
    {
        panel.anchoredPosition = look.position;
        background.color = look.background;
        accentBar.color = look.accent;
        ((RectTransform)accentBar.transform).sizeDelta = new Vector2(look.accentWidth, 0f);
        Style(titleText, look.titleSize, look.accent);
        Style(stageText, look.stageSize, look.text);
        Style(whereText, look.whereSize, look.whereText); whereText.fontStyle = FontStyle.Italic;
        foreach (var r in rows)
        {
            Style(r.text, look.objectiveSize, look.text);
            r.box.color = look.tickBox;
            r.tick.color = look.accent;
            var le = r.box.GetComponent<LayoutElement>();
            le.preferredWidth = le.preferredHeight = le.minWidth = le.minHeight = look.tickBoxSize;
        }
    }

    void Style(Text t, int size, Color c)
    {
        t.font = look.font != null ? look.font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        t.fontSize = size; t.color = c;
        var o = t.GetComponent<Outline>(); if (o != null) o.enabled = look.outline;
    }

    void BuildUI()
    {
        var cgo = new GameObject("Area Quest UI");
        cgo.transform.SetParent(transform, false);
        canvas = cgo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 5;   // same layer as the facility quest panel
        var scaler = cgo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;

        var pgo = new GameObject("Quest Panel", typeof(RectTransform));
        panel = (RectTransform)pgo.transform;
        panel.SetParent(cgo.transform, false);
        panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(0f, 1f);
        group = pgo.AddComponent<CanvasGroup>();
        group.blocksRaycasts = false; group.interactable = false;
        background = pgo.AddComponent<Image>(); background.raycastTarget = false;
        var v = pgo.AddComponent<VerticalLayoutGroup>();
        v.padding = new RectOffset(18, 22, 14, 16); v.spacing = 6f;
        v.childControlWidth = v.childControlHeight = true; v.childForceExpandWidth = v.childForceExpandHeight = false;
        var fit = pgo.AddComponent<ContentSizeFitter>();
        fit.horizontalFit = fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        var bar = new GameObject("Accent", typeof(RectTransform), typeof(LayoutElement));
        bar.transform.SetParent(panel, false);
        bar.GetComponent<LayoutElement>().ignoreLayout = true;
        var br = (RectTransform)bar.transform;
        br.anchorMin = new Vector2(0f, 0f); br.anchorMax = new Vector2(0f, 1f); br.pivot = new Vector2(0f, 0.5f);
        br.anchoredPosition = Vector2.zero;
        accentBar = bar.AddComponent<Image>(); accentBar.raycastTarget = false;

        titleText = MakeText(panel, "Title");
        stageText = MakeText(panel, "Stage");
        whereText = MakeText(panel, "Where");
        ApplyLook();
        pgo.SetActive(false);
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
            var box = boxGo.AddComponent<Image>(); box.raycastTarget = false;
            var outline = boxGo.AddComponent<Outline>(); outline.effectColor = new Color(0.95f, 0.92f, 0.85f, 0.7f); outline.effectDistance = new Vector2(1.5f, -1.5f);

            var tickGo = new GameObject("Tick", typeof(RectTransform));
            tickGo.transform.SetParent(boxGo.transform, false);
            var tr = (RectTransform)tickGo.transform;
            tr.anchorMin = Vector2.zero; tr.anchorMax = Vector2.one; tr.offsetMin = new Vector2(3f, 3f); tr.offsetMax = new Vector2(-3f, -3f);
            var tick = tickGo.AddComponent<Image>(); tick.raycastTarget = false;

            var text = MakeText(go.transform, "Text");
            rows.Add((go, box, tick, text));
            ApplyLook();
        }
        return rows[i];
    }

    static Text MakeText(Transform parent, string name)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var t = go.AddComponent<Text>();
        t.fontStyle = FontStyle.Bold;
        t.alignment = TextAnchor.MiddleLeft;
        t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false;
        var o = go.AddComponent<Outline>(); o.effectColor = new Color(0f, 0f, 0f, 0.8f); o.effectDistance = new Vector2(1.5f, -1.5f);
        return t;
    }

    // ------------------------------------------------------------------ gizmos

    void OnDrawGizmos()
    {
        Gizmos.matrix = Matrix4x4.TRS(transform.position, transform.rotation, Vector3.one);
        Gizmos.color = new Color(look.accent.r, look.accent.g, look.accent.b, 0.9f);
        Gizmos.DrawWireCube(Vector3.zero, size);
        Gizmos.color = new Color(look.accent.r, look.accent.g, look.accent.b, 0.05f);
        Gizmos.DrawCube(Vector3.zero, size);
        Gizmos.matrix = Matrix4x4.identity;
    }

    void OnDrawGizmosSelected()
    {
        // lines to every objective target
        foreach (Stage s in stages)
            foreach (Objective o in s.objectives)
            {
                Gizmos.color = new Color(1f, 0.85f, 0.3f, 0.9f);
                if (o.type == ObjectiveType.PickUpObjects && o.objects != null)
                    foreach (GameObject g in o.objects) if (g != null) Gizmos.DrawLine(transform.position, g.transform.position);
                if (o.type == ObjectiveType.ReachPlace && o.place != null)
                {
                    Gizmos.DrawLine(transform.position, o.place.position);
                    Gizmos.DrawWireSphere(o.place.position, o.placeRadius);
                }
            }
    }
}

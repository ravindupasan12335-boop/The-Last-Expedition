using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Temple questline "THE LOST TEMPLE", shown top-left in the same look as the radio quest:
///   1. Explore the temple       - entering the Temple area. Done on reaching the Key Hall.
///   2. Open the sealed door     - find the temple keys, put them in the carved slots; done when the door opens.
///   3. Go through the tunnel    - done on entering the Treasure Chamber.
///   4. Loot the treasure        - pick up every Gold Coin pile under "Temple Treasure".
/// The panel shows while the player is inside any TempleQuestArea (and hides outside), J hides / shows it.
/// Put this on the "Temple Quest" object (Tools > The Last Expedition > Treasure > Add Temple Quest (open scene)).
/// </summary>
public class TempleQuest : MonoBehaviour
{
    public const string QuestTitle = "THE LOST TEMPLE";

    [Tooltip("The sealed door the temple keys open.")]
    public TempleRingDoubleDoor sealedDoor;
    [Tooltip("Gold Coin piles to loot (every InventoryItemObject under it).")]
    public Transform treasureRoot;
    public KeyCode toggleKey = KeyCode.J;

    [Header("Explore pop-up (on first reaching the temple)")]
    [Tooltip("Show the 'The Lost Temple' pop-up when the player first reaches the temple. Off = only the quest panel.")]
    public bool showExplorePopup = false;
    public string exploreTitle = "The Lost Temple";
    [TextArea(2, 5)]
    public string exploreText = "Ancient ruins rise out of the jungle ahead. Whatever they guarded is still inside.\n<b>Explore the temple.</b>  (J hides the quest)";
    [Tooltip("Look of the pop-up (empty = the default story message look).")]
    public StoryMessageStyle exploreStyle;
    [Min(1f)] public float exploreSeconds = 7f;

    public static int Stage { get; private set; }
    /// <summary>True while this panel is on screen (the radio quest panel steps aside).</summary>
    public static bool PanelVisible { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Stage = 0; PanelVisible = false; }
    /// <summary>New game / loading a save: the stage is worked out again from the temple itself.</summary>
    public static void ResetProgress() => Stage = 0;

    struct StageDef { public string title, where; }
    static readonly StageDef[] Stages =
    {
        new StageDef { title = "Explore the temple",     where = "Something old sleeps deep inside these ruins." },
        new StageDef { title = "Open the sealed door",   where = "The Key Hall - four carved slots wait for their keys." },
        new StageDef { title = "Go through the tunnel",  where = "Beyond the sealed door." },
        new StageDef { title = "Loot the treasure",      where = "The treasure chamber." },
    };

    static readonly Color Orange = new Color(1f, 0.62f, 0.18f);
    static readonly Color TextCol = new Color(0.95f, 0.92f, 0.85f);
    static readonly Color DoneCol = new Color(0.6f, 0.6f, 0.58f, 0.85f);

    TempleKeySlot[] slots = new TempleKeySlot[0];
    readonly List<InventoryItemObject> piles = new List<InventoryItemObject>();
    Cube_Player_Movement player;
    InventoryItemCounter counter;
    bool discovered, near, hidden;
    float nextRefresh, finishedAt = -1f;
    string shownState = "";

    Canvas canvas;
    RectTransform panel;
    CanvasGroup group;
    Text title, stageLine, whereLine;
    readonly List<(GameObject row, Image box, Image tick, Text text)> rows = new List<(GameObject, Image, Image, Text)>();

    void Start()
    {
        if (sealedDoor != null)
        {
            var list = new List<TempleKeySlot>();
            foreach (var s in FindObjectsByType<TempleKeySlot>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (s.door == sealedDoor) list.Add(s);
            slots = list.ToArray();
        }
        if (treasureRoot != null)
            foreach (var p in treasureRoot.GetComponentsInChildren<InventoryItemObject>(true)) piles.Add(p);
        BuildUI();
    }

    // ------------------------------------------------------------------ progress

    int KeysPlaced() { int n = 0; foreach (var s in slots) if (s != null && s.HasKey) n++; return n; }

    int KeysFound()
    {
        int n = 0;
        foreach (var s in slots)
            if (s != null && (s.HasKey || (counter != null && counter.GetCount(s.keyItemName) > 0))) n++;
        return n;
    }

    int PilesTaken() { int n = 0; foreach (var p in piles) if (p == null || !p.gameObject.activeInHierarchy) n++; return n; }

    bool DoorOpen => sealedDoor != null ? sealedDoor.IsOpen : slots.Length > 0 && KeysPlaced() == slots.Length;

    void Advance(Vector3 p)
    {
        int before = Stage;
        bool inHall = TempleQuestArea.Contains(TempleQuestArea.Role.KeyHall, p, 0f);
        bool inChamber = TempleQuestArea.Contains(TempleQuestArea.Role.TreasureChamber, p, 0f);
        if (Stage == 0 && (inHall || DoorOpen)) Stage = 1;
        if (Stage == 1 && DoorOpen) Stage = 2;
        if (Stage <= 2 && inChamber) Stage = 3;
        if (Stage == 3 && piles.Count > 0 && PilesTaken() >= piles.Count) Stage = 4;
        if (Stage == before || !discovered) return;
        if (Stage >= Stages.Length)
            BuildingPlacer.ShowMessage($"Quest complete: {QuestTitle}\nThe ancient gold is yours - a fortune worth millions.", 6f);
        else
            BuildingPlacer.ShowMessage($"Stage complete: {Stages[before].title}\nNew objective: {Stages[Stage].title}", 4f);
    }

    void Update()
    {
        if (toggleKey != KeyCode.None && GameInput.GetKeyDown(toggleKey)) hidden = !hidden;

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
                Vector3 p = player.transform.position;
                bool now = TempleQuestArea.AnyContains(p, near ? 4f : 0f);
                if (now && !near)
                {
                    shownState = "";
                    if (showExplorePopup && !discovered && Stage == 0) StoryMessageUI.Show(exploreTitle, exploreText, exploreStyle, exploreSeconds);
                    discovered = true;
                }
                near = now;
                if (discovered) Advance(p);
            }
            Redraw();
        }

        bool finished = Stage >= Stages.Length;
        if (finished && finishedAt < 0f) finishedAt = Time.unscaledTime;
        float fade = finished ? Mathf.Clamp01(1f - (Time.unscaledTime - finishedAt - 6f) / 2f) : 1f;
        canvas.enabled = !MenuHud.HideHud;
        bool show = discovered && near && !hidden && fade > 0f;
        if (panel.gameObject.activeSelf != show) panel.gameObject.SetActive(show);
        group.alpha = fade;
        PanelVisible = show && canvas.enabled;
    }

    void OnDisable() => PanelVisible = false;

    void Redraw()
    {
        var lines = new List<(string text, bool done)>();
        string stageText, where;
        if (Stage >= Stages.Length)
        {
            stageText = "The treasure is yours";
            where = "Ancient gold, worth millions.";
        }
        else
        {
            stageText = $"Stage {Stage + 1}/{Stages.Length}  –  {Stages[Stage].title}";
            where = "Go to: " + Stages[Stage].where;
            switch (Stage)
            {
                case 0: lines.Add(("Find a way deeper into the temple", false)); break;
                case 1:
                    int found = KeysFound(), placed = KeysPlaced(), n = Mathf.Max(1, slots.Length);
                    lines.Add(($"Find the temple keys  ({found}/{n})", found >= n));
                    lines.Add(($"Place the keys in the carved slots  ({placed}/{n})", placed >= n));
                    lines.Add(("Open the sealed door", DoorOpen));
                    break;
                case 2: lines.Add(("Follow the tunnel to its end", false)); break;
                case 3:
                    int taken = PilesTaken();
                    lines.Add(($"Loot the gold coins  ({taken}/{piles.Count})", taken >= piles.Count));
                    break;
            }
        }
        var sb = new System.Text.StringBuilder(stageText).Append('|').Append(where);
        foreach (var l in lines) sb.Append('|').Append(l.text).Append(l.done);
        string state = sb.ToString();
        if (state == shownState) return;
        shownState = state;

        stageLine.text = stageText;
        whereLine.text = where;
        for (int i = 0; i < rows.Count; i++) rows[i].row.SetActive(i < lines.Count);
        for (int i = 0; i < lines.Count; i++)
        {
            var r = Row(i);
            r.row.SetActive(true);
            r.box.enabled = true;
            r.tick.enabled = lines[i].done;
            r.text.text = lines[i].text;
            r.text.color = lines[i].done ? DoneCol : TextCol;
        }
    }

    // ------------------------------------------------------------------ UI (same look as the radio quest panel)

    void BuildUI()
    {
        var cgo = new GameObject("Temple Quest UI");
        cgo.transform.SetParent(transform, false);
        canvas = cgo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 5;
        var scaler = cgo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;

        var pgo = new GameObject("Quest Panel", typeof(RectTransform));
        panel = (RectTransform)pgo.transform;
        panel.SetParent(cgo.transform, false);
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

        var bar = new GameObject("Accent", typeof(RectTransform), typeof(LayoutElement));
        bar.transform.SetParent(panel, false);
        bar.GetComponent<LayoutElement>().ignoreLayout = true;
        var br = (RectTransform)bar.transform;
        br.anchorMin = new Vector2(0f, 0f); br.anchorMax = new Vector2(0f, 1f); br.pivot = new Vector2(0f, 0.5f);
        br.sizeDelta = new Vector2(4f, 0f); br.anchoredPosition = Vector2.zero;
        var bi = bar.AddComponent<Image>(); bi.color = Orange; bi.raycastTarget = false;

        title = MakeText(panel, "Title", 15, Orange);
        title.text = "QUEST  ·  " + QuestTitle;
        stageLine = MakeText(panel, "Stage", 22, TextCol);
        whereLine = MakeText(panel, "Where", 15, new Color(0.75f, 0.75f, 0.7f));
        whereLine.fontStyle = FontStyle.Italic;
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

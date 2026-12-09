using UnityEngine;

/// <summary>
/// One repair action of the radio quest: look at the part and press F.
///
///   Tools    owned (bag or hands), not used up: "screwdriver", "spanner|wrench" (| = any of these), "hammer", "ducttape"
///   Consume  Consume Items: item + amount used up, e.g. gasoline x 4, "powercable|cable" x 1, "fuse", "radiobattery".
///            Missing ones show as "Gasoline 1/4" in the hint (wording: Missing Message) and in the quest tracker.
///   Requires quest keys that must be done first (inside the same stage, e.g. refuel before starting)
///   then:    hides / shows objects (broken -> fixed), slides bolts in, turns a lever, ticks RadioQuest key.
///
/// Several steps on one object run in order: F does the first one that isn't done yet (the antenna mast:
/// straighten with the hammer, then tighten the bolts with the spanner). Stage 0 = allowed any time.
/// Set up by Tools > The Last Expedition > Radio Quest > Add Interactions.
/// </summary>
public class RadioRepairStep : MonoBehaviour, IInteractable
{
    [Tooltip("RadioQuest key this step ticks, e.g. panel_opened.")]
    public string key = "";
    [Tooltip("Quest stage (1-7) this belongs to; it can only be done once the earlier stages are finished. 0 = any time.")]
    public int stage = 1;
    [Tooltip("What the hover hint says: [F] <action>.")]
    public string action = "Repair";
    [Tooltip("Done with the held tool and the left mouse button (the panel screws), not with F.")]
    public bool leftClick;
    public string[] tools = new string[0];

    [System.Serializable]
    public class ItemAmount
    {
        [Tooltip("Item name word(s), letters only: gasoline, fuse, radiobattery, powercable|cable (| = any of these).")]
        public string item = "";
        [Min(1)] public int amount = 1;
    }
    [Tooltip("Items used up by this step and how many of each (gasoline x 4).")]
    public ItemAmount[] consumeItems = new ItemAmount[0];
    [Tooltip("Shown when an item or tool is missing. {missing} is replaced by the list, e.g. 'Gasoline 1/4'. Empty = 'You need: {missing}'.")]
    public string missingMessage = "";
    [HideInInspector] public string[] consume = new string[0];   // old one-entry-per-item list, merged into Consume Items
    public string[] requires = new string[0];
    [Tooltip("Message for a missing 'requires' key, e.g. 'Refuel the generator first'.")]
    public string requiresMessage = "";

    [Header("Result")]
    public GameObject[] hide = new GameObject[0];
    public GameObject[] show = new GameObject[0];
    [Tooltip("Moved by Slide By (world space) - loose bolts screwed in.")]
    public Transform[] slide = new Transform[0];
    public Vector3 slideBy;
    [Tooltip("Turned by Rotate Degrees around Rotate Axis (its own local axis) - the generator lever.")]
    public Transform rotate;
    public Vector3 rotateAxis = Vector3.right;
    public float rotateDegrees;
    [TextArea(2, 4)] public string doneMessage = "";
    public float messageSeconds = 3.5f;
    public AudioClip sound;

    public bool Done => RadioQuest.IsDone(key);

    // hand tools: a step that needs one is done by holding it and LEFT-CLICKING the part (like the panel screws), not F
    static readonly string[] HandTools = { "screwdriver", "spanner", "wrench", "hammer" };
    [Tooltip("Seconds between the left click and the repair happening (lets the tool swing land).")]
    public float clickDelay = 0.35f;
    bool pending;

    void Awake()
    {
        MergeOldConsume();
        if (HandTool() != null) leftClick = true;
    }

    void OnValidate() => MergeOldConsume();

    /// <summary>Turns the old list (gasoline, gasoline, gasoline, gasoline) into Consume Items (gasoline x 4).</summary>
    void MergeOldConsume()
    {
        if (consume == null || consume.Length == 0) return;
        var list = new System.Collections.Generic.List<ItemAmount>(consumeItems ?? new ItemAmount[0]);
        foreach (string c in consume)
        {
            if (string.IsNullOrEmpty(c)) continue;
            ItemAmount found = list.Find(a => a != null && a.item == c);
            if (found != null) found.amount++;
            else list.Add(new ItemAmount { item = c, amount = 1 });
        }
        consumeItems = list.ToArray();
        consume = new string[0];
    }

    /// <summary>How many of these item words this step uses up (0 = none).</summary>
    public int AmountNeeded(string words)
    {
        int n = 0;
        foreach (ItemAmount a in consumeItems)
            if (a != null && SameItem(a.item, words)) n = Mathf.Max(n, a.amount);
        return n;
    }

    /// <summary>"powercable|cable" and "cable" name the same item (any word in common).</summary>
    public static bool SameItem(string a, string b)
    {
        if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
        foreach (string x in a.Split('|'))
            foreach (string y in b.Split('|'))
                if (x.Length > 0 && x == y) return true;
        return false;
    }

    /// <summary>The hand tool this step needs ("spanner|wrench", "hammer", ...), or null.</summary>
    public string HandTool()
    {
        foreach (string t in tools)
            foreach (string w in t.Split('|'))
                if (System.Array.IndexOf(HandTools, w) >= 0) return t;
        return null;
    }

    /// <summary>Is the player holding one of these tools ("spanner|wrench") in hand right now?</summary>
    public static bool Holding(string toolWords)
    {
        if (string.IsNullOrEmpty(toolWords)) return true;
        var inv = FindAnyObjectByType<PlayerInventory>();
        if (inv == null || !inv.IsSlotInHand(inv.ActiveSlot)) return false;
        LiftableObject item = inv.GetSlotItem(inv.ActiveSlot);
        if (item == null || !item.TryGetComponent(out ToolObject tool)) return false;
        string kind = tool.toolKind.ToString().ToLowerInvariant();
        foreach (string w in toolWords.Split('|')) if (w == kind) return true;
        return false;
    }

    /// <summary>Left click on what the player looks at (called by the quest tracker). True when a tool step took it.</summary>
    public static bool Click(GameObject look)
    {
        RadioRepairStep s = Current(look);
        if (s == null || !s.leftClick || s.GetComponent<RadioScrew>() != null) return false;   // the panel screws handle their own clicks
        if (s.pending) return true;
        string why = s.Blocker(out _);
        if (why.Length > 0) { BuildingPlacer.ShowMessage(why, 2.5f); return true; }
        string tool = s.HandTool();
        if (!Holding(tool)) { BuildingPlacer.ShowMessage($"Take the {Pretty(tool)} in hand", 2f); return true; }
        s.StartCoroutine(s.RunAfterSwing());
        return true;
    }

    System.Collections.IEnumerator RunAfterSwing()
    {
        pending = true;
        if (clickDelay > 0f) yield return new WaitForSeconds(clickDelay);
        pending = false;
        string tool = HandTool() ?? "";
        if (!Done && (tool.Contains("wrench") || tool.Contains("spanner"))) ToolAudio.Wrench(transform.position);
        if (!Done) Run();
    }

    /// <summary>The step F would run on this object now (first not done), or null when all are done.</summary>
    public static RadioRepairStep Current(GameObject go)
    {
        if (go == null) return null;
        RadioRepairProxy proxy = go.GetComponentInParent<RadioRepairProxy>();
        if (proxy != null && proxy.target != null) go = proxy.target;
        RadioRepairStep any = go.GetComponentInParent<RadioRepairStep>();
        if (any == null) return null;
        foreach (RadioRepairStep s in any.GetComponents<RadioRepairStep>())
            if (!s.Done) return s;
        return null;
    }

    public void Interact(Cube_Player_Movement player)
    {
        RadioRepairStep s = Current(gameObject);
        if (s == null) { BuildingPlacer.ShowMessage("Already fixed", 1.5f); return; }
        if (s.leftClick)
        {
            string why = s.Blocker(out _);
            string tool = s.HandTool() ?? (s.tools.Length > 0 ? s.tools[0] : "tool");
            BuildingPlacer.ShowMessage(why.Length > 0 ? why : $"Take the {Pretty(tool)} in hand and left-click", 2.5f);
            return;
        }
        s.Run();
    }

    /// <summary>Why it can't be done right now ("" = it can). Also used by the hover hint.</summary>
    public string Blocker(out string missing)
    {
        missing = "";
        int current = RadioQuest.CurrentStage;
        if (stage > 0 && current < stage - 1)
            return current < RadioQuest.Stages.Length ? $"Not yet - first: {RadioQuest.Stages[current].title}" : "";
        foreach (string r in requires)
            if (!RadioQuest.IsDone(r)) return string.IsNullOrEmpty(requiresMessage) ? "Something else needs doing first" : requiresMessage;
        InventoryItemCounter counter = RadioQuest.Counter();
        var need = new System.Collections.Generic.List<string>();
        foreach (string t in tools) if (RadioQuest.OwnedName(counter, t) == null) need.Add(Pretty(t));
        foreach (ItemAmount a in consumeItems)
        {
            if (a == null || string.IsNullOrEmpty(a.item)) continue;
            int have = RadioQuest.OwnedCount(counter, a.item);
            if (have < a.amount) need.Add(a.amount > 1 ? $"{Pretty(a.item)} {have}/{a.amount}" : Pretty(a.item));
        }
        if (need.Count > 0)
        {
            missing = string.Join(", ", need);
            return string.IsNullOrEmpty(missingMessage) ? "You need: " + missing : missingMessage.Replace("{missing}", missing);
        }
        return "";
    }

    /// <summary>Runs this step now (checks still apply) - RadioScrew calls it after the last screw.</summary>
    public void RunNow() => Run();

    void Run()
    {
        string why = Blocker(out _);
        if (why.Length > 0) { BuildingPlacer.ShowMessage(why, 2.5f); return; }

        InventoryItemCounter counter = RadioQuest.Counter();
        foreach (ItemAmount a in consumeItems)
            if (a != null && !string.IsNullOrEmpty(a.item)) RadioQuest.Take(counter, a.item, a.amount);
        foreach (GameObject g in hide) if (g != null) g.SetActive(false);
        foreach (GameObject g in show) if (g != null) g.SetActive(true);
        foreach (Transform t in slide) if (t != null) t.position += slideBy;
        if (rotate != null && Mathf.Abs(rotateDegrees) > 0.01f) rotate.Rotate(rotateAxis, rotateDegrees, Space.Self);
        if (sound != null) AudioSource.PlayClipAtPoint(sound, transform.position);
        RadioQuest.Complete(key);
        if (!string.IsNullOrEmpty(doneMessage)) BuildingPlacer.ShowMessage(doneMessage, messageSeconds);
    }

    /// <summary>Save games: puts the finished look back (hides / shows / slides / turns) without using items or messages.</summary>
    public void ShowDone()
    {
        foreach (GameObject g in hide) if (g != null) g.SetActive(false);
        foreach (GameObject g in show) if (g != null) g.SetActive(true);
        foreach (Transform t in slide) if (t != null) t.position += slideBy;
        if (rotate != null && Mathf.Abs(rotateDegrees) > 0.01f) rotate.Rotate(rotateAxis, rotateDegrees, Space.Self);
    }

    /// <summary>"spanner|wrench" -> "Spanner", "ducttape" -> "Duct Tape".</summary>
    public static string Pretty(string words)
    {
        string w = words.Split('|')[0];
        switch (w)
        {
            case "ducttape": return "Duct Tape";
            case "powercable": return "Power Cable";
            case "radiobattery": return "Radio Battery";
            default: return w.Length > 0 ? char.ToUpperInvariant(w[0]) + w.Substring(1) : w;
        }
    }
}

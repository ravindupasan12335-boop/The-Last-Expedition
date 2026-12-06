using UnityEngine;

/// <summary>
/// One repair action of the radio quest: look at the part and press F.
///
///   Tools    owned (bag or hands), not used up: "screwdriver", "spanner|wrench" (| = any of these), "hammer", "ducttape"
///   Consume  used up, one of each: "powercable|cable", "fuse", "gasoline", "radiobattery"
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
    public string[] consume = new string[0];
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
            BuildingPlacer.ShowMessage(why.Length > 0 ? why : $"Take the {Pretty(s.tools.Length > 0 ? s.tools[0] : "tool")} in hand and left-click", 2.5f);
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
        foreach (string c in consume) if (RadioQuest.OwnedName(counter, c) == null) need.Add(Pretty(c));
        if (need.Count > 0) { missing = string.Join(", ", need); return "You need: " + missing; }
        return "";
    }

    /// <summary>Runs this step now (checks still apply) - RadioScrew calls it after the last screw.</summary>
    public void RunNow() => Run();

    void Run()
    {
        string why = Blocker(out _);
        if (why.Length > 0) { BuildingPlacer.ShowMessage(why, 2.5f); return; }

        InventoryItemCounter counter = RadioQuest.Counter();
        foreach (string c in consume)
        {
            string name = RadioQuest.OwnedName(counter, c);
            if (name != null) counter.RemoveItem(name, 1);
        }
        foreach (GameObject g in hide) if (g != null) g.SetActive(false);
        foreach (GameObject g in show) if (g != null) g.SetActive(true);
        foreach (Transform t in slide) if (t != null) t.position += slideBy;
        if (rotate != null && Mathf.Abs(rotateDegrees) > 0.01f) rotate.Rotate(rotateAxis, rotateDegrees, Space.Self);
        if (sound != null) AudioSource.PlayClipAtPoint(sound, transform.position);
        RadioQuest.Complete(key);
        if (!string.IsNullOrEmpty(doneMessage)) BuildingPlacer.ShowMessage(doneMessage, messageSeconds);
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

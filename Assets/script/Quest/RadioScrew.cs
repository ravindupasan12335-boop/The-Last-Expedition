using System.Collections;
using UnityEngine;

/// <summary>
/// A screw of the radio maintenance panel. Look at the panel (or a screw) and press the LEFT MOUSE BUTTON
/// while you have a screwdriver: each click backs one screw out (it spins, rises and disappears).
/// When the last one is out, the panel's RadioRepairStep runs (panel off, "panel_opened" ticked).
/// The click is read by RadioQuestTracker (it calls Click). EnsureWired() adds these at play time,
/// so the scene doesn't need the setup menu rerun.
/// </summary>
public class RadioScrew : MonoBehaviour
{
    [Tooltip("The panel whose RadioRepairStep runs once every screw is out.")]
    public RadioRepairStep panelStep;
    [Tooltip("All screws of this panel (the same list on each screw and on the panel).")]
    public GameObject[] screws = new GameObject[0];
    [Tooltip("True on the screws; false on the panel (a click on it takes out the screw nearest the crosshair).")]
    public bool isScrew = true;
    public float unscrewSeconds = 0.45f;
    public float backOut = 0.02f;
    public AudioClip sound;

    bool removing;

    /// <summary>Adds the left-click screws to the radio panel at play time if the scene doesn't have them yet.</summary>
    public static void EnsureWired()
    {
        RadioQuestPart panelPart = RadioQuestPart.Find("Panel");
        if (panelPart == null) return;
        RadioRepairStep step = null;
        foreach (RadioRepairStep s in panelPart.GetComponents<RadioRepairStep>())
            if (s.key == RadioQuest.PanelOpened) step = s;
        if (step == null) return;
        step.leftClick = true;
        if (panelPart.GetComponent<RadioScrew>() != null) return;

        var list = new System.Collections.Generic.List<GameObject>();
        foreach (RadioQuestPart p in RadioQuestPart.FindAll("PanelScrew")) list.Add(p.gameObject);
        GameObject[] screws = list.ToArray();
        foreach (GameObject g in screws) Add(g, step, screws, true);
        Add(panelPart.gameObject, step, screws, false);
    }

    static void Add(GameObject g, RadioRepairStep step, GameObject[] screws, bool isScrew)
    {
        RadioScrew rs = g.GetComponent<RadioScrew>();
        if (rs == null) rs = g.AddComponent<RadioScrew>();
        rs.panelStep = step; rs.screws = screws; rs.isScrew = isScrew;
    }

    /// <summary>Is the player holding a screwdriver in hand right now?</summary>
    public static bool HoldingScrewdriver()
    {
        var inv = FindAnyObjectByType<PlayerInventory>();
        if (inv == null || !inv.IsSlotInHand(inv.ActiveSlot)) return false;
        LiftableObject item = inv.GetSlotItem(inv.ActiveSlot);
        return item != null && item.TryGetComponent(out ToolObject t) && t.toolKind == ToolObject.ToolKind.Screwdriver;
    }

    public int Remaining()
    {
        int n = 0;
        foreach (GameObject s in screws)
        {
            if (s == null || !s.activeInHierarchy) continue;
            RadioScrew rs = s.GetComponent<RadioScrew>();
            if (rs == null || !rs.removing) n++;
        }
        return n;
    }

    /// <summary>Left click on what the player looks at. True when it was a panel screw (handled).</summary>
    public static bool Click(GameObject look, Ray ray)
    {
        if (look == null) return false;
        RadioScrew rs = look.GetComponentInParent<RadioScrew>();
        if (rs == null)
        {
            RadioRepairProxy proxy = look.GetComponentInParent<RadioRepairProxy>();
            if (proxy != null && proxy.target != null) rs = proxy.target.GetComponent<RadioScrew>();
        }
        if (rs == null || rs.panelStep == null || rs.panelStep.Done) return false;

        string why = rs.panelStep.Blocker(out _);
        if (why.Length > 0) { BuildingPlacer.ShowMessage(why, 2.5f); return true; }

        RadioScrew target = rs.isScrew && !rs.removing ? rs : rs.Nearest(ray);
        if (target == null) { rs.panelStep.RunNow(); return true; }
        target.StartCoroutine(target.Unscrew(ray.direction));
        return true;
    }

    RadioScrew Nearest(Ray ray)
    {
        RadioScrew best = null; float bestD = float.MaxValue;
        foreach (GameObject s in screws)
        {
            if (s == null || !s.activeInHierarchy) continue;
            RadioScrew rs = s.GetComponent<RadioScrew>();
            if (rs == null || rs.removing) continue;
            float d = Vector3.Cross(ray.direction, s.transform.position - ray.origin).sqrMagnitude; // distance to the crosshair line
            if (d < bestD) { bestD = d; best = rs; }
        }
        return best;
    }

    IEnumerator Unscrew(Vector3 viewDir)
    {
        if (removing) yield break;
        removing = true;
        if (sound != null) AudioSource.PlayClipAtPoint(sound, transform.position);
        int left = Remaining();
        BuildingPlacer.ShowMessage(left > 0 ? $"Screw out - {left} left" : "Last screw out", 1.5f);

        Vector3 start = transform.position;
        Vector3 axis = -viewDir.normalized; // backs out towards the player
        for (float t = 0; t < unscrewSeconds; t += Time.deltaTime)
        {
            transform.position = start + axis * (backOut * t / unscrewSeconds);
            transform.Rotate(axis, -720f * Time.deltaTime / unscrewSeconds, Space.World);
            yield return null;
        }
        if (left == 0 && panelStep != null && !panelStep.Done) panelStep.RunNow(); // also hides this screw
        gameObject.SetActive(false);
    }
}

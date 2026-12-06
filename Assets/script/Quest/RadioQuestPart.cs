using UnityEngine;

/// <summary>
/// Tags a model of the radio repair quest (7 stages) so the quest scripts can find it:
///   RadioQuestPart.Find("FusePlaced") etc.
/// Stage = which repair stage it belongs to (1 inspect, 2 wiring, 3 fuse, 4 generator, 5 battery, 6 antenna, 7 tuning).
/// Role  = what it is in that stage, e.g. "Panel", "PanelScrew", "WiresBroken", "WiresFixed", "BurntFuse",
///         "GenBolt", "AntennaBent", "AntennaStraight". Placed by Tools > The Last Expedition > Radio Quest.
/// "...Fixed" / "...On" / "...Straight" / "...Connected" versions start hidden: show them, hide the broken one.
/// </summary>
public class RadioQuestPart : MonoBehaviour
{
    [Range(1, 7)] public int stage = 1;
    public string role = "";

    /// <summary>First part with this role in the loaded scenes (hidden ones included), or null.</summary>
    public static RadioQuestPart Find(string role)
    {
        foreach (RadioQuestPart p in FindObjectsByType<RadioQuestPart>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (p.role == role) return p;
        return null;
    }

    /// <summary>All parts with this role (e.g. the four panel screws).</summary>
    public static RadioQuestPart[] FindAll(string role)
    {
        var all = FindObjectsByType<RadioQuestPart>(FindObjectsInactive.Include, FindObjectsSortMode.InstanceID);
        return System.Array.FindAll(all, p => p.role == role);
    }
}

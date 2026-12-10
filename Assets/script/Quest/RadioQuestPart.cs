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

    // FindObjectsByType with inactive objects searches the whole scene (~130k objects in MAP_Udula: several ms), and the
    // quest tracker asks for parts many times a second, so the list is cached. Rebuilt after a scene load, when a cached
    // part was destroyed, or after a few seconds (parts made at runtime still show up).
    static RadioQuestPart[] cache;
    static float cacheTime;
    static UnityEngine.SceneManagement.Scene cacheScene;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { cache = null; cacheScene = default; }

    static RadioQuestPart[] All()
    {
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        bool stale = cache == null || scene != cacheScene || Time.unscaledTime - cacheTime > 5f || Time.unscaledTime < cacheTime;
        if (!stale) foreach (var p in cache) if (p == null) { stale = true; break; }
        if (stale)
        {
            cache = FindObjectsByType<RadioQuestPart>(FindObjectsInactive.Include, FindObjectsSortMode.InstanceID);
            cacheTime = Time.unscaledTime;
            cacheScene = scene;
        }
        return cache;
    }

    /// <summary>First part with this role in the loaded scenes (hidden ones included), or null.</summary>
    public static RadioQuestPart Find(string role)
    {
        foreach (RadioQuestPart p in All())
            if (p != null && p.role == role) return p;
        return null;
    }

    /// <summary>All parts with this role (e.g. the four panel screws).</summary>
    public static RadioQuestPart[] FindAll(string role) => System.Array.FindAll(All(), p => p != null && p.role == role);
}

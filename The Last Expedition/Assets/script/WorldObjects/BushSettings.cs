using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Shared settings for every bush / herb plant that gives the same item.
/// Lives in Assets/Resources/Bush Settings/, named after the item: "Fiber" = every fiber bush, "Herb" = every
/// medicinal herb plant. Change a value here and ALL of those plants use it (in every scene, even while playing).
/// A BushObject with "Use Shared Settings" off keeps its own values instead.
/// Create one: Project window > right click > Create > The Last Expedition > Bush Settings (name it after the item).
/// </summary>
[CreateAssetMenu(menuName = "The Last Expedition/Bush Settings", fileName = "Fiber")]
public class BushSettings : ScriptableObject
{
    [Header("Gathering")]
    [Tooltip("Given per gather (random between X and Y).")]
    public Vector2Int perGather = new Vector2Int(1, 3);
    [Tooltip("How many times it can be gathered before it's picked clean.")]
    [Min(1)] public int gathers = 3;
    [Tooltip("Only picked by hand (F). Hitting it with a tool just shakes it.")]
    public bool handOnly = false;
    [Tooltip("Optional: played on every gather (empty = each plant's own sound).")]
    public AudioClip gatherSound;

    [Header("Picked clean")]
    [Tooltip("Shrinks and sinks away until it's gone, then grows back. Off = it just shrinks to Picked Clean Scale.")]
    public bool vanishWhenPickedClean = true;
    [Tooltip("Seconds it takes to shrink away.")]
    [Min(0.05f)] public float vanishSeconds = 0.8f;
    [Tooltip("Seconds until it grows back. 0 = never (it's removed).")]
    [Min(0f)] public float regrowSeconds = 300f;
    [Tooltip("Seconds it takes to grow back.")]
    [Min(0.05f)] public float growBackSeconds = 3f;
    [Tooltip("Size while picked clean, when Vanish When Picked Clean is off.")]
    [Range(0.3f, 1f)] public float pickedCleanScale = 0.8f;

    public const string Folder = "Bush Settings";

    static Dictionary<string, BushSettings> cache;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ClearCache() => cache = null;

    /// <summary>The shared settings for plants giving this item (Resources/Bush Settings/&lt;item&gt;), or null.</summary>
    public static BushSettings For(string item)
    {
        if (string.IsNullOrWhiteSpace(item)) return null;
        item = item.Trim();
        cache ??= new Dictionary<string, BushSettings>();
        if (!cache.TryGetValue(item, out BushSettings s))
        {
            s = Resources.Load<BushSettings>($"{Folder}/{item}");
            cache[item] = s;
        }
        return s;
    }
}

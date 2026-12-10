using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A ready set of story items (e.g. the Radio Questline): each entry has an object to place (any prefab) or the
/// name of an object already in the scene, and the settings its Story Item Zone gets (area, messages, styles,
/// inventory...). Used by Tools > The Last Expedition > Story Items > Story Item Placer.
/// </summary>
[CreateAssetMenu(fileName = "Story Item Template", menuName = "The Last Expedition/Story Item Template")]
public class StoryItemTemplate : ScriptableObject
{
    [System.Serializable]
    public class Entry
    {
        public string name = "New Story Item";
        [Tooltip("Placed by the tool (any prefab or model).")]
        public GameObject prefab;
        [Tooltip("Or: an object already in the scene with this name gets the zone (Attach To Scene Objects).")]
        public string sceneObjectName = "";
        public StoryZoneSettings settings = new StoryZoneSettings();
    }

    [TextArea(2, 4)] public string notes = "";
    [Tooltip("Message styles used when an entry leaves its own empty.")]
    public StoryMessageStyle nearbyStyle;
    public StoryMessageStyle collectedStyle;
    public List<Entry> entries = new List<Entry>();

    public Entry Find(string entryName)
    {
        foreach (Entry e in entries) if (e != null && e.name == entryName) return e;
        return null;
    }

    /// <summary>The entry's settings with the template's styles filled in where the entry has none.</summary>
    public StoryZoneSettings Resolved(Entry e)
    {
        StoryZoneSettings s = e.settings.Clone();
        if (s.nearbyStyle == null) s.nearbyStyle = nearbyStyle;
        if (s.collectedStyle == null) s.collectedStyle = collectedStyle;
        return s;
    }
}

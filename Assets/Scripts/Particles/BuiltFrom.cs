using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Remembers what a finished structure was built from (how many wood / stone / palm leaf / banana leaf pieces, and their
/// colours), so when it breaks the right debris falls out. Added by itself when a blueprint is completed.
/// Right-click > "Collapse (test, in Play mode)" to see the collapse effect.
/// </summary>
[DisallowMultipleComponent]
public class BuiltFrom : MonoBehaviour
{
    [System.Serializable]
    public struct Entry
    {
        public BuildFX.Stuff stuff;
        public int amount;
        public Color color;
    }

    [SerializeField] List<Entry> entries = new List<Entry>();

    public int Count => entries.Count;
    public BuildFX.Stuff StuffAt(int i) => entries[i].stuff;
    public int AmountAt(int i) => entries[i].amount;
    public Color ColorAt(int i) => entries[i].color;

    public void Clear() => entries.Clear();

    public void Add(BuildFX.Stuff stuff, Color color)
    {
        for (int i = 0; i < entries.Count; i++)
        {
            if (entries[i].stuff != stuff) continue;
            var e = entries[i];
            e.amount++;
            entries[i] = e;
            return;
        }
        entries.Add(new Entry { stuff = stuff, amount = 1, color = color });
    }

    [ContextMenu("Collapse (test, in Play mode)")]
    void CollapseTest()
    {
        if (Application.isPlaying) BuildFX.Collapse(gameObject, true);
    }
}

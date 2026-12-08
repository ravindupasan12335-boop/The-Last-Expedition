using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The radio quest's area: while the player is inside this box the quest panel (top-left) shows.
/// Move / turn it like any object and drag its orange handles (Scene view) to resize it. Several can be used.
/// The quest still also shows near the radio quest parts themselves (Radio Quest Tracker > Discover Distance).
/// Made by Tools > The Last Expedition > Radio Quest > Add Quest Area (Station + Camp).
/// </summary>
public class RadioQuestArea : MonoBehaviour
{
    [Tooltip("Size of the area (metres): width, height, length.")]
    public Vector3 size = new Vector3(80f, 40f, 80f);

    static readonly List<RadioQuestArea> all = new List<RadioQuestArea>();
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => all.Clear();

    void OnEnable() { if (!all.Contains(this)) all.Add(this); }
    void OnDisable() => all.Remove(this);

    /// <summary>Is the point inside (grown by margin metres on every side)?</summary>
    public bool Contains(Vector3 p, float margin = 0f)
    {
        Vector3 l = Quaternion.Inverse(transform.rotation) * (p - transform.position);
        Vector3 h = size * 0.5f + Vector3.one * margin;
        return Mathf.Abs(l.x) <= h.x && Mathf.Abs(l.y) <= h.y && Mathf.Abs(l.z) <= h.z;
    }

    public static bool AnyContains(Vector3 p, float margin = 0f)
    {
        foreach (RadioQuestArea a in all) if (a != null && a.Contains(p, margin)) return true;
        return false;
    }

    public static bool Any => all.Count > 0;

    void OnDrawGizmos()
    {
        Gizmos.matrix = Matrix4x4.TRS(transform.position, transform.rotation, Vector3.one);
        Gizmos.color = new Color(1f, 0.62f, 0.18f, 0.9f);
        Gizmos.DrawWireCube(Vector3.zero, size);
        Gizmos.color = new Color(1f, 0.62f, 0.18f, 0.06f);
        Gizmos.DrawCube(Vector3.zero, size);
        Gizmos.matrix = Matrix4x4.identity;
    }
}

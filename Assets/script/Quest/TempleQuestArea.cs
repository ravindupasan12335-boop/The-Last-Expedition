using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A box for the temple questline (TempleQuest). Temple = the quest panel shows while inside (with the other two);
/// Approach = the way up to the temple (the "Explore the temple" pop-up shows on entering);
/// Key Hall = reaching it starts "Open the sealed door"; Treasure Chamber = reaching it starts "Loot the treasure".
/// The box follows this object's position and rotation; Size is in metres.
/// </summary>
public class TempleQuestArea : MonoBehaviour
{
    public enum Role { Temple, KeyHall, TreasureChamber, Approach }

    public Role role = Role.Temple;
    public Vector3 size = new Vector3(40f, 12f, 40f);

    static readonly List<TempleQuestArea> all = new List<TempleQuestArea>();

    void OnEnable() => all.Add(this);
    void OnDisable() => all.Remove(this);

    public bool Inside(Vector3 p, float margin)
    {
        Vector3 l = Quaternion.Inverse(transform.rotation) * (p - transform.position);
        Vector3 h = size * 0.5f + Vector3.one * margin;
        return Mathf.Abs(l.x) <= h.x && Mathf.Abs(l.y) <= h.y && Mathf.Abs(l.z) <= h.z;
    }

    public static bool Contains(Role role, Vector3 p, float margin)
    {
        foreach (var a in all) if (a != null && a.role == role && a.Inside(p, margin)) return true;
        return false;
    }

    public static bool AnyContains(Vector3 p, float margin)
    {
        foreach (var a in all) if (a != null && a.Inside(p, margin)) return true;
        return false;
    }

    void OnDrawGizmos()
    {
        Gizmos.color = role == Role.Approach ? new Color(0.5f, 1f, 0.5f, 0.8f)
                     : role == Role.Temple ? new Color(1f, 0.62f, 0.18f, 0.5f)
                     : role == Role.KeyHall ? new Color(0.4f, 0.8f, 1f, 0.7f) : new Color(1f, 0.85f, 0.3f, 0.8f);
        Gizmos.matrix = Matrix4x4.TRS(transform.position, transform.rotation, Vector3.one);
        Gizmos.DrawWireCube(Vector3.zero, size);
        Gizmos.matrix = Matrix4x4.identity;
    }
}

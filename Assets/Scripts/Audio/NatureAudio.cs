using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Chopping sounds (Resources/Audio/Trees/...):
///
///   Chop/1, Chop/2, Chop/3   the axe / machete biting into a tree. Every KIND of tree has its own one for good
///                            (Palm = 1, Island Tree = 2, Jacaranda = 3 ...; see TreeSound below). There are more
///                            kinds than sounds, so some kinds share one. A kind not in the list gets one from its name,
///                            which is the same every time the game runs.
///   Fall                     a cut tree falling over (with the falling-leaves effect)
///   Bush                     any bush being cut (every bush kind)
///
/// Hooks (one line each): WorldObject.Hit -> NatureAudio.Hit, HarvestablePalmTree.TakeAxeDamage -> NatureAudio.Chop,
/// WoodChopFX.TreeFalls -> NatureAudio.TreeFalls. Test: Tools > Audio > Trees.
/// </summary>
public static class NatureAudio
{
    public static bool Enabled = true;
    public static float Volume = 1f;
    public static float ChopVolume = 0.9f;
    public static float FallVolume = 1f;
    public static float BushVolume = 0.8f;

    const string F = "Trees/";

    /// <summary>Which chop sound (1..3) each kind of tree has. Change the numbers here to give a kind another sound.</summary>
    public static readonly Dictionary<string, int> TreeSound = new Dictionary<string, int>(System.StringComparer.OrdinalIgnoreCase)
    {
        { "Palm", 1 },
        { "Island Tree", 2 },
        { "Low Island Tree", 2 },
        { "Jacaranda Tree", 3 },
        { "Quiver Tree", 1 },
        { "Apricot Tree", 3 },
        { "Cherry Tree", 2 },
        { "Dead Log", 1 },
    };

    /// <summary>The kind of tree: its display name ("Island Tree"), or for the palm the palm.</summary>
    public static string Kind(GameObject tree)
    {
        if (tree == null) return "Tree";
        if (tree.GetComponentInParent<HarvestablePalmTree>() != null) return "Palm";
        var w = tree.GetComponentInParent<WorldObject>();
        if (w != null && !string.IsNullOrEmpty(w.displayName) && w.displayName != "Tree" && w.displayName != "Object") return w.displayName;
        string n = tree.name.Replace("(Clone)", "");
        int cut = n.IndexOfAny(new[] { '(', '_', ' ' });                // "island_tree_01 (3)" -> "island"
        return (cut > 0 ? n.Substring(0, cut) : n).Trim();
    }

    /// <summary>1..3: the chop sound this kind of tree always uses.</summary>
    public static int SoundOf(GameObject tree)
    {
        string kind = Kind(tree);
        if (TreeSound.TryGetValue(kind, out int s)) return Mathf.Clamp(s, 1, 3);
        int h = 17;                                                      // stable across runs (string.GetHashCode is not)
        foreach (char c in kind.ToLowerInvariant()) h = h * 31 + c;
        return 1 + Mathf.Abs(h % 3);
    }

    /// <summary>Any WorldObject was hit (called from WorldObject.Hit once the hit counts).</summary>
    public static void Hit(WorldObject obj, Vector3 point)
    {
        if (!Enabled || obj == null) return;
        if (obj is TreeObject) Chop(obj.gameObject, point);
        else if (obj is BushObject && WorldObject.CurrentHitSource != WorldObject.HitSource.Other) BushCut(point);   // cut with a tool, not picked by hand
    }

    /// <summary>An axe / machete hit on a tree.</summary>
    public static void Chop(GameObject tree, Vector3 point)
    {
        if (!Enabled || tree == null) return;
        Sfx.Play(F + "Chop/" + SoundOf(tree), point, Volume * ChopVolume, 1f, 0.06f, 3f, 45f);
    }

    /// <summary>A cut tree starts to fall.</summary>
    public static void TreeFalls(GameObject tree)
    {
        if (!Enabled || tree == null) return;
        Vector3 at = tree.transform.position + Vector3.up * 3f;
        foreach (var r in tree.GetComponentsInChildren<Renderer>()) { at = r.bounds.center; break; }
        Sfx.Play(F + "Fall", at, Volume * FallVolume, 1f, 0.05f, 6f, 70f);
    }

    /// <summary>A bush being cut.</summary>
    public static void BushCut(Vector3 point)
    {
        if (!Enabled) return;
        Sfx.Play(F + "Bush", point, Volume * BushVolume, 1f, 0.08f, 2f, 30f);
    }
}

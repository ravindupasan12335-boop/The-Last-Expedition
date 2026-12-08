using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Where the plants and flowers are, for the bugs (Insects, Fireflies) and the plant-cutting effects.
/// Ravindu's plants are found by their scripts, because their meshes are called LOD0 / LOD1 / Model and their
/// names alone don't say "bush":
///   BushObject          Rhapis bushes, strelitzia, othonna (fiber / herbs to gather)
///   BushRustle          bushes you walk through (rose bush)
///   HarvestPlantObject  banana plants and bamboo
/// Flowering ones (a flower mesh, or a rose / strelitzia / othonna / hibiscus...) count as flowers.
/// Dry branches (BushObject that gives sticks) are not plants for the bugs.
/// </summary>
public static class PlantSpots
{
    static readonly string[] FlowerPlantWords = { "rose", "strelitzia", "othonna", "hibiscus", "orchid", "lily", "plumeria",
                                                  "frangipani", "bougainvillea", "flower", "blossom", "bloom", "daisy", "tulip" };

    /// <summary>
    /// Adds a spot for every plant in the scene: flowering ones to <paramref name="flowers"/>, the rest to
    /// <paramref name="plants"/> (pass the same list twice to get all of them in one). <paramref name="tops"/>: the top
    /// of the plant (where a butterfly lands) instead of its middle.
    /// </summary>
    public static void Find(List<Vector3> flowers, List<Vector3> plants, bool tops)
    {
        var seen = new HashSet<GameObject>();
        void Add(Component c)
        {
            if (c == null || !c.gameObject.activeInHierarchy || !seen.Add(c.gameObject)) return;
            if (IsDry(c)) return;
            if (!BoundsOf(c.transform, out Bounds b)) return;
            Vector3 p = tops ? new Vector3(b.center.x, b.max.y, b.center.z) : b.center;
            if (IsFlowering(c.transform)) flowers?.Add(p);
            else plants?.Add(p);
        }
        foreach (var x in Object.FindObjectsByType<BushObject>(FindObjectsSortMode.None)) Add(x);
        foreach (var x in Object.FindObjectsByType<BushRustle>(FindObjectsSortMode.None)) Add(x);
        foreach (var x in Object.FindObjectsByType<HarvestPlantObject>(FindObjectsSortMode.None)) Add(x);
    }

    /// <summary>True if this renderer / collider is part of one of those plants (so name searches can skip it).</summary>
    public static bool Owns(Transform t)
    {
        return t != null && (t.GetComponentInParent<BushObject>() != null || t.GetComponentInParent<BushRustle>() != null
                             || t.GetComponentInParent<HarvestPlantObject>() != null);
    }

    /// <summary>Dry branches / dead stuff (a bush that gives sticks): nothing green to feed on or cut.</summary>
    public static bool IsDry(Component plant)
    {
        if (plant == null) return false;
        string n = plant.name.ToLowerInvariant();
        if (n.Contains("dry") || n.Contains("dead")) return true;
        var bush = plant.GetComponent<BushObject>();
        return bush != null && !string.IsNullOrEmpty(bush.fiberItem) && bush.fiberItem.ToLowerInvariant().Contains("stick");
    }

    /// <summary>A flowering plant: its own name, or one of its meshes (RoseBush_Flowers), says so.</summary>
    public static bool IsFlowering(Transform plant)
    {
        if (plant == null) return false;
        if (IsFlowerName(plant.name)) return true;
        foreach (var r in plant.GetComponentsInChildren<Renderer>(false))
            if (IsFlowerName(r.name)) return true;
        return false;
    }

    public static bool IsFlowerName(string name)
    {
        if (string.IsNullOrEmpty(name)) return false;
        string n = name.ToLowerInvariant();
        foreach (var w in FlowerPlantWords) if (n.Contains(w)) return true;
        return false;
    }

    /// <summary>The visible size of a plant (its enabled renderers, not particles).</summary>
    public static bool BoundsOf(Transform t, out Bounds b)
    {
        b = default;
        bool any = false;
        foreach (var r in t.GetComponentsInChildren<Renderer>(false))
        {
            if (!r.enabled || r is ParticleSystemRenderer) continue;
            if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
        }
        return any;
    }
}

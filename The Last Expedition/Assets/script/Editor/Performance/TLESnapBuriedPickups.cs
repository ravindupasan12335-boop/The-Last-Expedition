using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Tools > The Last Expedition > Performance > Lift Buried Pickups Onto Terrain.
/// Loose physics objects (stones, sticks...) placed just under the terrain surface (e.g. painted before the ground was raised)
/// start inside the ground, fall through it and keep falling forever: lost to the player and simulated by PhysX every step
/// (2026-12-10: 487 of the 772 Stone_10_Rock pickups in MAP_Udula).
/// This lifts loose PICKUPS only (InventoryItemObject / LiftableObject, never trees or plants, which are sunk into the ground
/// on purpose) whose collider dips under the terrain (that can make PhysX push them down through it), at most
/// 6 m deep and with no other collider under them (temple floors / tunnels stay), to sit on the terrain. Safe to rerun.
/// </summary>
static class TLESnapBuriedPickups
{
    [MenuItem("Tools/The Last Expedition/Performance/Lift Buried Pickups Onto Terrain")]
    static void Run()
    {
        var scene = SceneManager.GetActiveScene();
        var terrains = Terrain.activeTerrains;
        Physics.SyncTransforms();
        int lifted = 0, checkedCount = 0;
        var byName = new System.Collections.Generic.Dictionary<string, int>();
        foreach (var rb in scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Rigidbody>(true)))
        {
            if (rb.isKinematic) continue;
            if (rb.GetComponent<InventoryItemObject>() == null && rb.GetComponent<LiftableObject>() == null) continue;
            if (rb.GetComponentInParent<TreeObject>(true) != null) continue;
            checkedCount++;
            Vector3 p = rb.transform.position;
            Terrain t = terrains.FirstOrDefault(tt => Inside(tt, p));
            if (t == null) continue;
            float ground = t.SampleHeight(p) + t.transform.position.y;
            Bounds b = ColliderBounds(rb.gameObject);
            // Any part of a loose pickup's collider under the terrain can make PhysX push it DOWN through the ground
            // (seen with stones whose centre was only just above it), so every one that dips in is set on top.
            float depth = ground - b.min.y;
            if (depth <= 0.01f) continue;
            if (depth > 6f) continue;
            if (SomethingElseBelow(rb, b, ground)) continue;   // rests on a floor / rock / building, not the terrain
            Undo.RecordObject(rb.transform, "Lift buried pickup");
            rb.transform.position += Vector3.up * (depth + 0.02f);
            lifted++;
            string n = rb.name; int i = n.IndexOf(" ("); if (i > 0) n = n.Substring(0, i);
            byName[n] = byName.TryGetValue(n, out int c) ? c + 1 : 1;
        }
        if (lifted > 0) EditorSceneManager.MarkSceneDirty(scene);
        string msg = "Lifted " + lifted + " buried pickup(s) of " + checkedCount + " dynamic bodies: "
                   + string.Join(", ", byName.OrderByDescending(k => k.Value).Select(k => k.Key + " x" + k.Value)) + ". Save the scene to keep it.";
        Debug.Log(msg);
        System.IO.Directory.CreateDirectory("Temp/Perf");
        System.IO.File.WriteAllText("Temp/Perf/lift-pickups.txt", msg);
    }

    static bool Inside(Terrain t, Vector3 p)
    {
        Vector3 l = p - t.transform.position;
        return l.x >= 0 && l.z >= 0 && l.x <= t.terrainData.size.x && l.z <= t.terrainData.size.z;
    }

    static Bounds ColliderBounds(GameObject go)
    {
        var cs = go.GetComponentsInChildren<Collider>(true);
        Bounds b = new Bounds(go.transform.position, Vector3.zero);
        bool any = false;
        foreach (var c in cs)
        {
            if (c.isTrigger) continue;
            if (!any) { b = c.bounds; any = true; } else b.Encapsulate(c.bounds);
        }
        if (!any) { var rs = go.GetComponentsInChildren<Renderer>(true); if (rs.Length > 0) { b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); } }
        return b;
    }

    // A non-terrain collider right under (or around) the object, within the buried depth: it is meant to lie on that.
    static bool SomethingElseBelow(Rigidbody rb, Bounds b, float ground)
    {
        Vector3 from = new Vector3(b.center.x, ground + 2f, b.center.z);
        foreach (var h in Physics.RaycastAll(from, Vector3.down, 2f + (ground - b.min.y) + 1f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (h.collider is TerrainCollider) continue;
            if (h.collider.attachedRigidbody == rb || h.collider.transform.IsChildOf(rb.transform)) continue;
            if (h.collider.attachedRigidbody != null && !h.collider.attachedRigidbody.isKinematic) continue;   // other loose items
            return true;
        }
        return false;
    }
}

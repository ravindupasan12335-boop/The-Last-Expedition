using UnityEngine;

/// <summary>
/// Puts an item that is dropped / put down back into the world at a spot where it can't end up under the ground.
///
/// Drop spots used to be a fixed offset in front of the player (e.g. 1 m up, 1.2 m forward). On an uphill
/// slope, or in front of a rock / wall / tree, that spot is INSIDE the terrain or the obstacle, and an object
/// that starts inside a terrain collider is pushed out the bottom and falls forever. This helper:
///  1. keeps the item on the player's side of anything between the player's eyes and the drop spot,
///  2. lifts it so its bottom sits on top of the ground below (raycast + terrain height, which also works
///     when the spot is already under the terrain surface, where a raycast can't see the terrain),
///  3. syncs the Rigidbody to the new pose and turns on continuous collision so it can't tunnel on landing.
/// </summary>
public static class DropPlacement
{
    const float Skin = 0.05f;

    /// <summary>
    /// Activates <paramref name="obj"/> and places it near <paramref name="desired"/> (its pivot position), safely above the ground.
    /// <paramref name="viewPoint"/> = the player's eyes (camera); <paramref name="ignoreRoot"/> = the player (never counts as ground / wall).
    /// </summary>
    public static void Place(GameObject obj, Vector3 desired, Quaternion rotation, Vector3 velocity,
                             Vector3? viewPoint = null, Transform ignoreRoot = null)
    {
        if (obj == null) return;
        Transform t = obj.transform;
        t.SetPositionAndRotation(desired, rotation);
        if (!obj.activeSelf) obj.SetActive(true);
        Physics.SyncTransforms(); // collider bounds at the new pose

        Bounds b = WorldBounds(obj);
        Vector3 pivotToCenter = b.center - t.position;
        float halfHeight = Mathf.Max(0.05f, b.extents.y);
        float castRadius = Mathf.Clamp(Mathf.Min(b.extents.x, Mathf.Min(b.extents.y, b.extents.z)), 0.05f, 0.25f);
        Vector3 center = desired + pivotToCenter;

        // 1. Not through a wall / rock / slope that is between the player's eyes and the drop spot.
        if (viewPoint.HasValue)
        {
            Vector3 from = viewPoint.Value;
            Vector3 dir = center - from;
            float dist = dir.magnitude;
            if (dist > 0.001f)
            {
                dir /= dist;
                foreach (RaycastHit h in Sorted(Physics.SphereCastAll(from, castRadius, dir, dist, ~0, QueryTriggerInteraction.Ignore)))
                {
                    if (Ignored(h.collider, t, ignoreRoot)) continue;
                    center = from + dir * Mathf.Max(0f, h.distance - Skin);
                    break;
                }
            }
        }

        // 2. Bottom of the item on top of the ground (only ever lifted, never pushed down: if it is above, it just falls).
        float rayStart = Mathf.Max(center.y, viewPoint.HasValue ? viewPoint.Value.y : center.y + 1f) + 0.1f;
        if (TryGroundHeight(center, rayStart, t, ignoreRoot, out float groundY) && center.y - halfHeight < groundY + Skin)
            center.y = groundY + halfHeight + Skin;

        // 3. Physics at the new pose, then let it go.
        Vector3 pos = center - pivotToCenter;
        t.SetPositionAndRotation(pos, rotation);
        if (obj.TryGetComponent(out Rigidbody rb))
        {
            rb.position = pos;
            rb.rotation = rotation;
            if (!rb.isKinematic)
            {
                rb.linearVelocity = velocity;
                rb.angularVelocity = Vector3.zero;
                // Small/thin items on Discrete can sink into a thin ground mesh or the terrain when they land.
                if (rb.collisionDetectionMode == CollisionDetectionMode.Discrete)
                    rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            }
        }
        Physics.SyncTransforms();

        // Hand items: continuous collision for the fall, and "fell through the ground" rescue anchored HERE.
        if (obj.TryGetComponent(out LiftableObject liftable)) liftable.OnPlacedInWorld();
    }

    /// <summary>
    /// Height of the ground under <paramref name="point"/>: the first surface a ray from <paramref name="rayStartY"/> down hits,
    /// or the terrain height there if that is higher (the spot may already be under the terrain, where rays can't see it).
    /// </summary>
    public static bool TryGroundHeight(Vector3 point, float rayStartY, Transform self, Transform ignoreRoot, out float groundY)
    {
        groundY = float.NegativeInfinity;
        Vector3 start = new Vector3(point.x, rayStartY, point.z);
        foreach (RaycastHit h in Sorted(Physics.RaycastAll(start, Vector3.down, 200f, ~0, QueryTriggerInteraction.Ignore)))
        {
            if (Ignored(h.collider, self, ignoreRoot)) continue;
            groundY = h.point.y;
            break;
        }

        foreach (Terrain terrain in Terrain.activeTerrains)
        {
            if (terrain == null || terrain.terrainData == null) continue;
            TerrainCollider tc = terrain.GetComponent<TerrainCollider>();
            if (tc == null || !tc.enabled) continue;
            Vector3 tp = terrain.GetPosition();
            Vector3 size = terrain.terrainData.size;
            if (point.x < tp.x || point.z < tp.z || point.x > tp.x + size.x || point.z > tp.z + size.z) continue;
            float h = terrain.SampleHeight(point) + tp.y;
            if (h > groundY) groundY = h;
        }
        return !float.IsNegativeInfinity(groundY);
    }

    static bool Ignored(Collider c, Transform self, Transform ignoreRoot)
    {
        if (c == null) return true;
        if (self != null && c.transform.IsChildOf(self)) return true;
        if (ignoreRoot != null && c.transform.IsChildOf(ignoreRoot)) return true;
        return false;
    }

    /// <summary>Bounds of the item's solid colliders (what physics uses); its renderers if it has none.</summary>
    static Bounds WorldBounds(GameObject obj)
    {
        bool any = false;
        Bounds b = new Bounds(obj.transform.position, Vector3.zero);
        foreach (Collider c in obj.GetComponentsInChildren<Collider>())
        {
            if (!c.enabled || c.isTrigger) continue;
            if (!any) { b = c.bounds; any = true; } else b.Encapsulate(c.bounds);
        }
        if (any) return b;
        foreach (Renderer r in obj.GetComponentsInChildren<Renderer>())
        {
            if (r is ParticleSystemRenderer) continue; // torch flames etc. aren't solid
            if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
        }
        return b;
    }

    static RaycastHit[] Sorted(RaycastHit[] hits)
    {
        System.Array.Sort(hits, (a, c) => a.distance.CompareTo(c.distance));
        return hits;
    }
}

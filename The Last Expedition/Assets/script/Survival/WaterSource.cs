using UnityEngine;

/// <summary>
/// What kind of water is at / near / in front of the player:
///   Fresh  a clean WaterBody (pond, lake, river): safe to drink, fills the canteen
///   Swamp  a dirty WaterBody (WaterBody > Quality = Dirty): drinking it poisons you, it won't fill the canteen
///   Sea    the ocean (OceanSurface): too salty to drink
/// Used by PlayerWaterUse (drinking with F, filling the canteen from the inventory).
/// </summary>
public static class WaterSource
{
    public enum Kind { None, Fresh, Swamp, Sea }

    public static string Describe(Kind k) =>
        k == Kind.Fresh ? "fresh water" : k == Kind.Swamp ? "swamp water" : k == Kind.Sea ? "sea water" : "no water";

    static Kind KindOf(WaterBody w) => w.IsDrinkable ? Kind.Fresh : Kind.Swamp;

    /// <summary>Better = safer: Fresh beats Swamp beats Sea (standing at a pond on the beach = the pond).</summary>
    static int Rank(Kind k) => k == Kind.Fresh ? 3 : k == Kind.Swamp ? 2 : k == Kind.Sea ? 1 : 0;

    /// <summary>
    /// The water surface the camera ray reaches first (within range, not behind a wall / the ground), or None.
    /// </summary>
    public static Kind Look(Ray ray, float range, Transform ignore, out Vector3 point, out float distance)
    {
        point = default; distance = float.MaxValue;
        Kind best = Kind.None;
        if (ray.direction.y > -0.05f) return Kind.None;
        Vector3 bestPoint = default; float bestDist = float.MaxValue;   // looking up / straight ahead never reaches a surface

        // the nearest solid thing in the way
        float solid = float.MaxValue;
        foreach (RaycastHit h in Physics.RaycastAll(ray, range, ~0, QueryTriggerInteraction.Ignore))
        {
            if (ignore != null && h.collider.transform.IsChildOf(ignore)) continue;
            if (h.distance < solid) solid = h.distance;
        }

        void Try(float surfaceY, System.Func<Vector3, bool> inside, Kind k)
        {
            float t = (surfaceY - ray.origin.y) / ray.direction.y;
            if (t < 0f || t > range || t > solid + 0.05f) return;
            Vector3 p = ray.GetPoint(t);
            if (!inside(p) || !OpenWater(p, surfaceY)) return;
            if (t < bestDist - 0.01f || (Mathf.Abs(t - bestDist) <= 0.01f && Rank(k) > Rank(best)))
            { bestDist = t; bestPoint = p; best = k; }
        }

        var bodies = WaterBody.All;
        for (int i = 0; i < bodies.Count; i++)
        {
            WaterBody w = bodies[i];
            if (w == null || !w.isActiveAndEnabled) continue;
            Try(w.SurfaceHeight, w.ContainsXZ, KindOf(w));
        }
        OceanSurface ocean = OceanSurface.Instance;
        if (ocean != null && ocean.isActiveAndEnabled) Try(ocean.SeaLevel, ocean.ContainsXZ, Kind.Sea);
        point = bestPoint; distance = bestDist;
        return best;
    }

    /// <summary>
    /// The water the player stands in or next to (within radius of its edge, at about the same height), or None.
    /// </summary>
    public static Kind Near(Vector3 feet, float radius)
    {
        Kind best = Kind.None;
        var bodies = WaterBody.All;
        for (int i = 0; i < bodies.Count; i++)
        {
            WaterBody w = bodies[i];
            if (w == null || !w.isActiveAndEnabled) continue;
            float s = w.SurfaceHeight;
            float bottom = s - w.depth * Mathf.Abs(w.transform.lossyScale.y);
            if (feet.y > s + 1.6f || feet.y < bottom - 1f) continue;
            if (AnyAround(feet, radius, p => w.ContainsXZ(p) && OpenWater(p, s)) && Rank(KindOf(w)) > Rank(best)) best = KindOf(w);
        }
        if (best != Kind.None) return best;

        OceanSurface ocean = OceanSurface.Instance;
        if (ocean != null && ocean.isActiveAndEnabled && ocean.ContainsXZ(feet) && feet.y < ocean.SeaLevel + 1.6f)
        {
            float sea = ocean.SeaLevel;
            // sea water here = the ground (or the feet) is below sea level somewhere around
            if (feet.y < sea) return Kind.Sea;
            if (AnyAround(feet, radius, p => GroundY(p) < sea - 0.02f)) return Kind.Sea;
        }
        return Kind.None;
    }

    /// <summary>
    /// Is there really water at this x/z? The water box is a flat rectangle that also runs under the banks, islands
    /// and paths; it only shows where the ground dips below the surface. So: nothing solid (ground, rock, bridge)
    /// at or above the surface here. The player's own colliders and triggers don't count.
    /// </summary>
    public static bool OpenWater(Vector3 p, float surfaceY)
    {
        Vector3 from = new Vector3(p.x, surfaceY + 80f, p.z);
        foreach (RaycastHit h in Physics.RaycastAll(from, Vector3.down, 80f + 0.05f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (h.point.y < surfaceY - 0.05f) continue;
            if (h.collider.GetComponentInParent<Cube_Player_Movement>() != null) continue;
            return false;
        }
        return true;
    }

    static bool AnyAround(Vector3 c, float r, System.Func<Vector3, bool> test)
    {
        if (test(c)) return true;
        for (int ring = 1; ring <= 2; ring++)
        {
            float rr = r * ring / 2f;
            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.PI / 4f;
                if (test(c + new Vector3(Mathf.Cos(a) * rr, 0f, Mathf.Sin(a) * rr))) return true;
            }
        }
        return false;
    }

    static float GroundY(Vector3 p)
    {
        return Physics.Raycast(p + Vector3.up * 3f, Vector3.down, out RaycastHit h, 12f, ~0, QueryTriggerInteraction.Ignore)
            ? h.point.y : float.MaxValue;
    }
}

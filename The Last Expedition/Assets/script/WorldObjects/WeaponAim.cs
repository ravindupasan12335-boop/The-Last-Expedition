using UnityEngine;

/// <summary>
/// Where melee weapons hit: along the ray through the crosshair (middle of the player's view camera).
/// A thin ray first, so the hit is exactly what the crosshair is on; only if it hits nothing a thicker cast
/// (the weapon's hit radius) makes near misses still count.
/// </summary>
public static class WeaponAim
{
    public static Ray CrosshairRay(Cube_Player_Movement player, Transform fallback)
    {
        Camera c = player != null ? player.ViewCamera : null;
        if (c == null) c = Camera.main;
        if (c != null)
        {
            Ray r = c.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            // Third-person camera: start the ray level with the player, so the weapon's range is counted from
            // the player and not from the camera behind them (still exactly on the crosshair line).
            if (player != null)
            {
                float along = Vector3.Dot(player.transform.position - r.origin, r.direction) - 0.3f;
                if (along > 0f) r.origin += r.direction * along;
            }
            return r;
        }
        return new Ray(fallback.position, fallback.forward);
    }

    /// <summary>Hits along the crosshair ray, nearest first (the weapon itself and the player are left out).</summary>
    public static RaycastHit[] Cast(Ray ray, float radius, float range, int mask, Transform self, Transform player)
    {
        RaycastHit[] hits = Physics.RaycastAll(ray, range, mask, QueryTriggerInteraction.Ignore);
        if (!AnyValid(hits, self, player) && radius > 0f)
            hits = Physics.SphereCastAll(ray, radius, range, mask, QueryTriggerInteraction.Ignore);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        return hits;
    }

    static bool AnyValid(RaycastHit[] hits, Transform self, Transform player)
    {
        foreach (RaycastHit h in hits)
        {
            if (self != null && h.transform.IsChildOf(self)) continue;
            if (player != null && h.transform.IsChildOf(player)) continue;
            return true;
        }
        return false;
    }
}

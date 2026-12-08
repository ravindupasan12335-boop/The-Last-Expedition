using System.Collections;
using UnityEngine;

/// <summary>
/// One piece of a ghost blueprint (one stick, one stone, one log...). See-through until filled.
/// Look at it and press F: one Required Item is taken from the inventory (InventoryItemCounter) and the piece
/// turns solid. When every piece of the GhostBuilding is filled, the final structure appears.
/// Needs a collider (a trigger is fine, so you can walk through the blueprint).
///
/// Several items can fill the same piece: write them with " / " between, e.g. "Stick / Bamboo / Wood" or
/// "Palm Leaf / Banana Leaf" (the first one you have is used). "Looks" gives a piece its own material for one
/// of them (a bamboo pole looks like bamboo), and "Finished Part" carries that look onto the finished structure.
/// </summary>
public class GhostSlot : MonoBehaviour, IInteractable
{
    [System.Serializable]
    public class Look
    {
        [Tooltip("When the piece is filled with this item...")]
        public string item = "Bamboo";
        [Tooltip("...it gets these materials (one per material slot of the mesh).")]
        public Material[] materials;
    }

    [Tooltip("Inventory item this piece needs (the Item Name of an InventoryItemObject, e.g. \"Stick\", \"Stone\"). " +
             "Several that all work: \"Stick / Bamboo / Wood\".")]
    public string requiredItemID = "Stick";
    [Tooltip("What it looks like once filled.")]
    public Material solidMaterial;
    [Tooltip("Only for pieces made of several materials (e.g. wood + rope): one per material, in order. Empty = use Solid Material.")]
    public Material[] solidMaterials;
    [Tooltip("Played when the piece is filled.")]
    public AudioClip placeSound;
    [Range(0f, 1f)] public float placeVolume = 1f;
    [Tooltip("Materials for a piece filled with one of the other items (e.g. Bamboo).")]
    public Look[] looks = new Look[0];
    [Tooltip("Name of the part of the finished structure (\"Frame\", \"Roof\") that takes on the look most pieces were filled with.")]
    public string finishedPart = "";

    public bool isFilled { get; private set; }
    /// <summary>The item it was filled with (one of the Required Item options).</summary>
    public string FilledWith { get; private set; }
    /// <summary>The Look used, or null for the normal Solid Material.</summary>
    public Look FilledLook { get; private set; }

    MeshRenderer meshRenderer;
    GhostBuilding parentBuilding;
    bool hovered;

    void Awake()
    {
        meshRenderer = GetComponent<MeshRenderer>();
        parentBuilding = GetComponentInParent<GhostBuilding>();
        if (meshRenderer != null && !isFilled) PaintAll(BuildMaterials.Ghost);
    }

    /// <summary>Fills the piece if the item matches (the item is NOT taken from the inventory here).</summary>
    public bool TryInsertItem(string heldItemID)
    {
        if (isFilled) return false;
        string used = null;
        foreach (string option in Options(requiredItemID)) if (SameItem(heldItemID, option)) { used = option; break; }
        if (used == null) return false;

        isFilled = true;
        FilledWith = used;
        FilledLook = null;
        if (looks != null) foreach (Look l in looks) if (l != null && l.materials != null && l.materials.Length > 0 && SameItem(l.item, used)) { FilledLook = l; break; }
        if (meshRenderer != null)
        {
            if (FilledLook != null) meshRenderer.sharedMaterials = FilledLook.materials;
            else if (solidMaterials != null && solidMaterials.Length > 0) meshRenderer.sharedMaterials = solidMaterials;
            else if (solidMaterial != null) meshRenderer.sharedMaterial = solidMaterial;
            meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        }
        if (placeSound != null) AudioSource.PlayClipAtPoint(placeSound, transform.position, placeVolume);
        if (isActiveAndEnabled) StartCoroutine(Pop());
        BuildFX.PieceFilled(this); // a small puff and bits of what it's made of
        if (parentBuilding != null) parentBuilding.CheckCompletion();
        return true;
    }

    /// <summary>
    /// F on the piece: use one matching item to fill it - a stackable one from the inventory (Stick, Stone...) first,
    /// otherwise a hand item you carry (e.g. a rock you grabbed: "Stone_10" counts as a Stone).
    /// </summary>
    public void Interact(Cube_Player_Movement player)
    {
        if (isFilled) return;
        string used = TakeAny(requiredItemID, player);
        if (used == null)
        {
            BuildingPlacer.ShowMessage($"You need a {string.Join(" or a ", Options(requiredItemID))}");
            return;
        }
        TryInsertItem(used);
        SurvivalStats.SpendWork(); // building is work
    }

    // ---------------------------------------------------------------- item matching (shared with the menu / HUD)

    // Other names that count as the same building material.
    static readonly string[][] Aliases =
    {
        new[] { "stone", "rock", "pebble" },
        new[] { "stick", "branch", "twig" },
        new[] { "log", "wood" },
        new[] { "rope", "liana", "vine" },
        new[] { "leaf", "leaves", "palm" },
    };

    /// <summary>"Stone_10" -> "stone", "Small Rock 2" -> "smallrock".</summary>
    static string Clean(string n)
    {
        var sb = new System.Text.StringBuilder();
        foreach (char c in (n ?? "").ToLowerInvariant()) if (char.IsLetter(c)) sb.Append(c);
        return sb.ToString();
    }

    /// <summary>"Stick / Bamboo / Wood" -> Stick, Bamboo, Wood. A single name -> just that name.</summary>
    public static string[] Options(string itemID)
    {
        if (string.IsNullOrEmpty(itemID) || itemID.IndexOf('/') < 0) return new[] { (itemID ?? "").Trim() };
        var list = new System.Collections.Generic.List<string>();
        foreach (string part in itemID.Split('/')) { string t = part.Trim(); if (t.Length > 0) list.Add(t); }
        return list.Count > 0 ? list.ToArray() : new[] { itemID.Trim() };
    }

    /// <summary>Does this carried hand item count as the building material itemID (any of its options)?</summary>
    public static bool Matches(LiftableObject item, string itemID)
    {
        foreach (string option in Options(itemID)) if (MatchesOne(item, option)) return true;
        return false;
    }

    static bool MatchesOne(LiftableObject item, string itemID)
    {
        if (item == null) return false;
        string id = Clean(itemID);
        if (id.Length == 0) return false;
        string have = Clean(item.objectName);
        foreach (string[] group in Aliases)
        {
            if (System.Array.IndexOf(group, id) < 0) continue;
            foreach (string word in group) if (have.Contains(word)) return true;
            if ((id == "stone" || id == "rock") && item.GetComponent<RockObject>() != null) return true;
            return false;
        }
        return have.Contains(id);
    }

    /// <summary>How many of this building material the player can use (inventory resources + carried hand items).</summary>
    public static int CountAvailable(string itemID)
    {
        int n = 0;
        foreach (string option in Options(itemID)) n += CountOne(option);
        return n;
    }

    static int CountOne(string itemID)
    {
        var counter = FindAnyObjectByType<InventoryItemCounter>();
        var inv = FindAnyObjectByType<PlayerInventory>();
        int n = counter != null ? counter.GetResourceCount(itemID) : 0;
        if (inv != null) n += inv.CountMatching(o => MatchesOne(o, itemID)) + inv.StackCountInSlots(itemID);   // + sticks... stacked in hand slots
        return n;
    }

    /// <summary>Uses up one of this material from the player (any of its options). False if they have none.</summary>
    public static bool TakeOne(string itemID, Cube_Player_Movement player = null) => TakeAny(itemID, player) != null;

    /// <summary>Uses up one of the options (the first one the player has) and says which; null if they have none.</summary>
    public static string TakeAny(string itemID, Cube_Player_Movement player = null)
    {
        foreach (string option in Options(itemID)) if (TakeOneOf(option, player)) return option;
        return null;
    }

    static bool TakeOneOf(string itemID, Cube_Player_Movement player)
    {
        InventoryItemCounter counter = player != null ? player.GetComponent<InventoryItemCounter>() : null;
        if (counter == null) counter = FindAnyObjectByType<InventoryItemCounter>();
        PlayerInventory inv = player != null ? player.GetComponent<PlayerInventory>() : null;
        if (inv == null) inv = FindAnyObjectByType<PlayerInventory>();
        int stacked = inv != null ? inv.StackCountInSlots(itemID) : 0;   // sticks... stacked in hand slots
        if (counter != null && counter.GetResourceCount(itemID) + stacked > 0 && counter.RemoveItem(itemID, 1)) return true;
        return inv != null && inv.TryConsume(o => MatchesOne(o, itemID));
    }

    // ---------------------------------------------------------------- aiming (the hint and F use the same answer)

    /// <summary>
    /// The empty blueprint piece under the crosshair, or null. Filled pieces, bushes and other triggers, and the
    /// built frame under a roof blueprint don't get in the way; a wall or the ground does. Thin poles are also
    /// found when the crosshair is just beside them.
    /// </summary>
    public static GhostSlot FindAimed(Ray ray, float range, Transform ignore = null)
    {
        RaycastHit[] hits = Physics.RaycastAll(ray, range, ~0, QueryTriggerInteraction.Collide);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        float blockedAt = range;
        foreach (RaycastHit h in hits)
        {
            Collider c = h.collider;
            if (ignore != null && c.transform.IsChildOf(ignore)) continue;
            if (c.isTrigger || IsBuildingPart(c)) continue;   // pieces, bushes, the frame under a roof blueprint
            blockedAt = h.distance;   // something solid: nothing behind it
            break;
        }

        // Candidates: every empty piece whose collider is on or near the line. The colliders are only a rough shape,
        // so the piece is chosen by its real triangles: the one the crosshair really meets first...
        var candidates = new System.Collections.Generic.HashSet<GhostSlot>();
        foreach (RaycastHit h in Physics.SphereCastAll(ray, NearMiss, blockedAt, ~0, QueryTriggerInteraction.Collide))
            if (h.collider.TryGetComponent(out GhostSlot s) && !s.isFilled && (ignore == null || !h.collider.transform.IsChildOf(ignore))) candidates.Add(s);
        foreach (RaycastHit h in hits)
            if (h.distance <= blockedAt && h.collider.TryGetComponent(out GhostSlot s) && !s.isFilled) candidates.Add(s);

        GhostSlot best = null; float bestDist = blockedAt;
        foreach (GhostSlot s in candidates)
        {
            float d = s.HitDistance(ray);
            if (d < bestDist) { bestDist = d; best = s; }
        }
        if (best != null) return best;
        // ...or, just beside a thin pole, the one closest to the crosshair.
        float bestMiss = NearMiss;
        foreach (GhostSlot s in candidates)
        {
            float m = s.MissDistance(ray, blockedAt);
            if (m < bestMiss) { bestMiss = m; best = s; }
        }
        return best;
    }

    const float NearMiss = 0.22f;   // metres beside a piece that still counts as aiming at it

    // The piece's triangles in world space (blueprints don't move), for exact aiming.
    Vector3[] worldVerts; int[] tris; Matrix4x4 cachedMatrix; Bounds worldBounds;

    bool Geometry()
    {
        if (worldVerts != null && cachedMatrix == transform.localToWorldMatrix) return worldVerts.Length > 0;
        cachedMatrix = transform.localToWorldMatrix;
        Mesh m = TryGetComponent(out MeshFilter mf) ? mf.sharedMesh : null;
        if (m == null || !m.isReadable) { worldVerts = new Vector3[0]; return false; }
        Vector3[] v = m.vertices;
        tris = m.triangles;
        worldVerts = new Vector3[v.Length];
        for (int i = 0; i < v.Length; i++) worldVerts[i] = cachedMatrix.MultiplyPoint3x4(v[i]);
        worldBounds = GeometryUtility.CalculateBounds(v, cachedMatrix);
        return true;
    }

    /// Distance along the ray to the first triangle of this piece it meets (MaxValue = misses it).
    float HitDistance(Ray r)
    {
        if (!Geometry())
            return TryGetComponent(out Collider c) && c.Raycast(r, out RaycastHit h, 100f) ? h.distance : float.MaxValue;
        Bounds b = worldBounds; b.Expand(0.02f);
        if (!b.IntersectRay(r)) return float.MaxValue;
        float best = float.MaxValue;
        for (int i = 0; i < tris.Length; i += 3)
        {
            Vector3 a = worldVerts[tris[i]], e1 = worldVerts[tris[i + 1]] - a, e2 = worldVerts[tris[i + 2]] - a;
            Vector3 p = Vector3.Cross(r.direction, e2);
            float det = Vector3.Dot(e1, p);
            if (det > -1e-9f && det < 1e-9f) continue;
            float inv = 1f / det; Vector3 s = r.origin - a;
            float u = Vector3.Dot(s, p) * inv; if (u < 0f || u > 1f) continue;
            Vector3 q = Vector3.Cross(s, e1);
            float w = Vector3.Dot(r.direction, q) * inv; if (w < 0f || u + w > 1f) continue;
            float t = Vector3.Dot(e2, q) * inv;
            if (t > 0f && t < best) best = t;
        }
        return best;
    }

    /// How far the ray passes beside this piece (closest vertex in front, within maxDist), plus a little for distance.
    float MissDistance(Ray r, float maxDist)
    {
        if (!Geometry()) return float.MaxValue;
        float best = float.MaxValue;
        foreach (Vector3 v in worldVerts)
        {
            Vector3 d = v - r.origin;
            float along = Vector3.Dot(d, r.direction);
            if (along <= 0f || along > maxDist) continue;
            float off = (d - r.direction * along).magnitude + along * 0.01f;
            if (off < best) best = off;
        }
        return best;
    }

    /// Blueprints, built frames and finished shelters: you aim through their solid parts at the pieces you fill.
    static bool IsBuildingPart(Collider c) =>
        c.GetComponentInParent<GhostBuilding>() != null || c.GetComponentInParent<ShelterObject>() != null ||
        (c.transform.parent != null && c.transform.parent.GetComponentInChildren<SnapPoint>() != null);

    /// <summary>Highlight while the player looks at it (set by BuildingPlacer).</summary>
    public void SetHovered(bool on)
    {
        if (hovered == on || isFilled || meshRenderer == null) return;
        hovered = on;
        PaintAll(on ? BuildMaterials.GhostHover : BuildMaterials.Ghost);
    }

    /// Every material slot of the piece gets the same (ghost / highlight) material.
    void PaintAll(Material m)
    {
        int n = Mathf.Max(1, meshRenderer.sharedMaterials.Length);
        if (n == 1) { meshRenderer.sharedMaterial = m; return; }
        var mats = new Material[n];
        for (int i = 0; i < n; i++) mats[i] = m;
        meshRenderer.sharedMaterials = mats;
    }

    static bool SameItem(string a, string b) =>
        string.Equals((a ?? "").Trim(), (b ?? "").Trim(), System.StringComparison.OrdinalIgnoreCase);

    IEnumerator Pop()
    {
        Vector3 s = transform.localScale;
        for (float t = 0f; t < 0.15f; t += Time.deltaTime)
        {
            transform.localScale = s * (1f + 0.15f * Mathf.Sin(t / 0.15f * Mathf.PI));
            yield return null;
        }
        transform.localScale = s;
    }
}

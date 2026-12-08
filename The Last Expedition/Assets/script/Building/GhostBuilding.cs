using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Root of a ghost blueprint. Tracks its GhostSlot pieces and swaps in the Final Prefab once every piece is filled.
/// </summary>
public class GhostBuilding : MonoBehaviour
{
    public GameObject finalPrefab;
    [Tooltip("Spawned when the structure is finished (optional dust / sound effect).")]
    public GameObject completeEffect;
    public AudioClip completeSound;
    public UnityEvent onCompleted;

    [Tooltip("The finished structure replaces the one this blueprint was snapped onto (a roof on a shelter frame: " +
             "frame + roof become the finished shelter, keeping the frame's look, e.g. bamboo).")]
    public bool replacesSnapped;

    /// <summary>The Snap Point this ghost was placed on (marked occupied by the finished structure).</summary>
    [HideInInspector] public SnapPoint snappedTo;

    GhostSlot[] slots;
    bool done;

    public int SlotCount => Slots.Length;
    public int FilledCount { get { int n = 0; foreach (GhostSlot s in Slots) if (s.isFilled) n++; return n; } }

    GhostSlot[] Slots => slots ??= GetComponentsInChildren<GhostSlot>(true);

    void Awake()
    {
        slots = GetComponentsInChildren<GhostSlot>(true);
    }

    /// <summary>How many more of this item the blueprint still needs.</summary>
    public int Missing(string itemID)
    {
        int n = 0;
        foreach (GhostSlot s in Slots)
            if (!s.isFilled && string.Equals(s.requiredItemID, itemID, System.StringComparison.OrdinalIgnoreCase)) n++;
        return n;
    }

    /// <summary>
    /// The finished structure looks like what it was built from: a part of this blueprint that is already solid
    /// (e.g. the bamboo "Frame") is copied onto the part of the same name, and a part named by the pieces'
    /// "Finished Part" gets the look most of those pieces were filled with (bamboo poles, banana leaves).
    /// </summary>
    void ApplyLooks(GameObject built)
    {
        CopyLooks(gameObject, built);
        // part -> item -> how many pieces of that part were filled with it (only items with a look)
        var votes = new System.Collections.Generic.Dictionary<string, System.Collections.Generic.Dictionary<string, int>>();
        var totals = new System.Collections.Generic.Dictionary<string, int>();
        foreach (GhostSlot s in Slots)
        {
            if (string.IsNullOrEmpty(s.finishedPart)) continue;
            totals[s.finishedPart] = (totals.TryGetValue(s.finishedPart, out int t) ? t : 0) + 1;
            if (s.FilledLook == null) continue;
            if (!votes.TryGetValue(s.finishedPart, out var v)) votes[s.finishedPart] = v = new System.Collections.Generic.Dictionary<string, int>();
            string key = s.FilledLook.item.Trim().ToLowerInvariant();
            v[key] = (v.TryGetValue(key, out int c) ? c : 0) + 1;
        }
        foreach (var part in votes)
        {
            string best = null; int bestCount = 0;
            foreach (var kv in part.Value) if (kv.Value > bestCount) { best = kv.Key; bestCount = kv.Value; }
            if (best == null || bestCount * 2 < totals[part.Key]) continue;   // most pieces were the normal item
            Transform target = built.transform.Find(part.Key);
            if (target == null || !target.TryGetComponent(out MeshRenderer mr)) continue;
            // swap each normal material of the pieces for the look's one (the rope on a frame stays rope)
            var swap = new System.Collections.Generic.Dictionary<Material, Material>();
            foreach (GhostSlot s in Slots)
            {
                if (s.FilledLook == null || s.FilledLook.item.Trim().ToLowerInvariant() != best) continue;
                Material[] normal = s.solidMaterials != null && s.solidMaterials.Length > 0 ? s.solidMaterials : new[] { s.solidMaterial };
                for (int i = 0; i < normal.Length && i < s.FilledLook.materials.Length; i++)
                    if (normal[i] != null && s.FilledLook.materials[i] != null) swap[normal[i]] = s.FilledLook.materials[i];
            }
            Material[] mats = mr.sharedMaterials;
            for (int i = 0; i < mats.Length; i++) if (mats[i] != null && swap.TryGetValue(mats[i], out Material m)) mats[i] = m;
            mr.sharedMaterials = mats;
        }
    }

    /// <summary>Copies the materials of every solid part of "from" (not blueprint pieces) onto the part with the same name in "to".</summary>
    public static void CopyLooks(GameObject from, GameObject to)
    {
        if (from == null || to == null) return;
        foreach (Transform child in from.transform)
        {
            if (child.GetComponent<GhostSlot>() != null || !child.TryGetComponent(out MeshRenderer src)) continue;
            Transform target = to.transform.Find(child.name);
            if (target != null && target.TryGetComponent(out MeshRenderer dst) && dst.sharedMaterials.Length == src.sharedMaterials.Length)
                dst.sharedMaterials = src.sharedMaterials;
        }
    }

    public void CheckCompletion()
    {
        if (done) return;
        foreach (GhostSlot slot in Slots)
        {
            if (!slot.isFilled) return;
        }
        done = true;

        GameObject built = null;
        if (finalPrefab != null)
        {
            built = Instantiate(finalPrefab, transform.position, transform.rotation);
            built.name = finalPrefab.name;
            ApplyLooks(built);
            if (replacesSnapped && snappedTo != null && snappedTo.transform.parent != null)
            {
                GameObject old = snappedTo.transform.parent.gameObject;
                CopyLooks(old, built);
                Destroy(old);
                snappedTo = null;
            }
        }
        BuildFX.Completed(this, built); // dust ring, and remembers what it was built from (for the collapse debris)
        if (snappedTo != null) snappedTo.Occupied = true;
        if (completeEffect != null) Destroy(Instantiate(completeEffect, transform.position, transform.rotation), 5f);
        if (completeSound != null) AudioSource.PlayClipAtPoint(completeSound, transform.position);
        onCompleted.Invoke();
        BuildingPlacer.ShowMessage("Built!");
        Destroy(gameObject);
    }
}

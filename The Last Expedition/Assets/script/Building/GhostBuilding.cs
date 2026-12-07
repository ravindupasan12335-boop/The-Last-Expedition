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

using System.Collections;
using UnityEngine;

/// <summary>
/// BRANCH: a bush you can gather Fiber from (Rhapis palm bushes).
/// Look at it and press F (or hit it with the axe / machete): it shakes and gives "Fibers Per Gather" Fiber,
/// straight into the inventory (no backpack = it has to fit in a hand slot, like every other resource).
/// After "Gathers" times it's picked clean (shrinks a little) and grows back after "Regrow Seconds".
/// The player walks through it: its collider is a trigger, which F still finds.
/// "Hand Only" (herbs like the strelitzia): only F gathers it - an axe or machete hit just shakes it.
///
/// Made by Tools > The Last Expedition > World Objects > Setup Rhapis Bushes.
/// </summary>
public class BushObject : WorldObject, IInteractable
{
    [Header("Bush: Gathering")]
    [Tooltip("Inventory item it gives (stacks with every other item of this name).")]
    public string fiberItem = "Fiber";
    [Tooltip("Fiber given per gather (random between X and Y).")]
    public Vector2Int fibersPerGather = new Vector2Int(1, 3);
    [Tooltip("How many times it can be gathered before it's picked clean.")]
    [Min(1)] public int gathers = 3;
    [Tooltip("Seconds until a picked-clean bush can be gathered again. 0 = never.")]
    public float regrowSeconds = 300f;
    [Tooltip("Size of the bush while picked clean (1 = unchanged).")]
    [Range(0.3f, 1f)] public float pickedCleanScale = 0.8f;
    public AudioClip gatherSound;
    [Tooltip("Only picked by hand (F). Hitting it with a tool just shakes it.")]
    public bool handOnly = false;

    public int GathersLeft { get; private set; }
    public bool PickedClean => GathersLeft <= 0;

    Transform visual;
    Vector3 visualScale;
    Cube_Player_Movement gatherer;

    void Reset()
    {
        displayName = "Bush";
        description = "A dense palm bush. Its leaf stalks can be stripped into fiber.";
        breakable = false;
        hitShakeAngle = 6f;
        hitShakeDuration = 0.3f;
        paintSpacing = 1.5f;
        paintAlignToSurface = false;
        paintRandomTilt = 4f;
        paintSinkDepth = 0.05f;
    }

    void Awake()
    {
        GathersLeft = gathers;
        visual = transform.childCount > 0 ? transform.GetChild(0) : null;
        if (visual != null) visualScale = visual.localScale;
    }

    /// <summary>F on the bush: gather by hand.</summary>
    public void Interact(Cube_Player_Movement player)
    {
        gatherer = player;
        Vector3 from = player != null ? player.transform.position : transform.position - transform.forward;
        Vector3 dir = transform.position - from;
        dir.y = 0f;
        Hit(GetBounds().center, dir.sqrMagnitude > 0.0001f ? dir.normalized : transform.forward, 1);   // shakes, then OnHit gathers
        gatherer = null;
    }

    protected override void OnHit(Vector3 point, Vector3 direction)
    {
        if (handOnly && gatherer == null)   // a tool hit, not F
        {
            BuildingPlacer.ShowMessage($"Pick the {displayName} by hand (F)", 1.5f);
            return;
        }
        Gather();
    }

    void Gather()
    {
        if (PickedClean)
        {
            BuildingPlacer.ShowMessage(regrowSeconds > 0f ? $"No {fiberItem} left here - it grows back" : $"No {fiberItem} left here", 1.5f);
            return;
        }

        InventoryItemCounter counter = gatherer != null ? gatherer.GetComponent<InventoryItemCounter>() : null;
        if (counter == null) counter = FindAnyObjectByType<InventoryItemCounter>();
        if (counter == null) { Debug.LogWarning("BushObject: no InventoryItemCounter in the scene.", this); return; }

        int want = Random.Range(Mathf.Min(fibersPerGather.x, fibersPerGather.y), Mathf.Max(fibersPerGather.x, fibersPerGather.y) + 1);
        int added = counter.AddItem(fiberItem, Mathf.Max(1, want));
        if (added <= 0)
        {
            BuildingPlacer.ShowMessage($"No room for {fiberItem}", 1.5f);
            return;
        }

        PlaySound(gatherSound, transform.position);
        GathersLeft--;
        BuildingPlacer.ShowMessage($"+{added} {fiberItem}  ({counter.GetCount(fiberItem)})", 1.5f);
        Debug.Log($"[Inventory] Gathered {fiberItem} x{added} from {displayName} ({GathersLeft} gathers left)", this);

        if (PickedClean)
        {
            SetPickedLook(true);
            if (regrowSeconds > 0f) StartCoroutine(Regrow());
        }
    }

    IEnumerator Regrow()
    {
        yield return new WaitForSeconds(regrowSeconds);
        GathersLeft = gathers;
        SetPickedLook(false);
    }

    void SetPickedLook(bool picked)
    {
        if (visual != null) visual.localScale = picked ? visualScale * pickedCleanScale : visualScale;
    }
}

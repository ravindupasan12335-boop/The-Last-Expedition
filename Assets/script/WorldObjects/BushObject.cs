using System.Collections;
using UnityEngine;

/// <summary>
/// BRANCH: a bush you can gather Fiber from (Rhapis palm bushes).
/// Look at it and press F (or hit it with the axe / machete): it shakes and gives "Fibers Per Gather" Fiber,
/// straight into the inventory (no backpack = it has to fit in a hand slot, like every other resource).
/// After "Gathers" times it's picked clean: it shrinks and sinks away until it's gone (Vanish When Picked Clean),
/// and grows back after "Regrow Seconds" (0 = it's removed for good).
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
    [Tooltip("Use the shared settings for this item (Assets/Resources/Bush Settings/<Fiber Item>): change that one asset " +
             "and every bush giving this item changes. The values below are then ignored. Off = this bush keeps its own values.")]
    public bool useSharedSettings = true;
    [Tooltip("Fiber given per gather (random between X and Y).")]
    public Vector2Int fibersPerGather = new Vector2Int(1, 3);
    [Tooltip("How many times it can be gathered before it's picked clean.")]
    [Min(1)] public int gathers = 3;
    [Tooltip("Seconds until a picked-clean bush can be gathered again. 0 = never.")]
    public float regrowSeconds = 300f;
    [Tooltip("Picked clean: shrinks and sinks away until it's gone (like a chopped tree), then grows back after Regrow Seconds. Off = it just shrinks to Picked Clean Scale.")]
    public bool vanishWhenPickedClean = true;
    [Tooltip("Seconds it takes to shrink away.")]
    [Min(0.05f)] public float vanishSeconds = 0.8f;
    [Tooltip("Seconds it takes to grow back.")]
    [Min(0.05f)] public float growBackSeconds = 3f;
    [Tooltip("Size of the bush while picked clean (1 = unchanged). Only used when Vanish When Picked Clean is off.")]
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

    /// <summary>The shared settings this bush follows right now (null = its own values).</summary>
    public BushSettings Shared => useSharedSettings ? BushSettings.For(fiberItem) : null;

    /// <summary>Copies the shared settings in (done on start and before every gather, so edits apply while playing).</summary>
    void ApplyShared()
    {
        BushSettings s = Shared;
        if (s == null) return;
        fibersPerGather = s.perGather;
        gathers = s.gathers;
        handOnly = s.handOnly;
        if (s.gatherSound != null) gatherSound = s.gatherSound;
        vanishWhenPickedClean = s.vanishWhenPickedClean;
        vanishSeconds = s.vanishSeconds;
        regrowSeconds = s.regrowSeconds;
        growBackSeconds = s.growBackSeconds;
        pickedCleanScale = s.pickedCleanScale;
    }

    void Awake()
    {
        ApplyShared();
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
        ApplyShared();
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
        PlayerAudio.MutePickup();   // harvesting a bush sounds like the bush, not like grabbing an item
        int added = counter.AddItem(fiberItem, Mathf.Max(1, want));
        if (added <= 0)
        {
            BuildingPlacer.ShowMessage($"No room for {fiberItem}", 1.5f);
            return;
        }

        if (gatherSound != null) PlaySound(gatherSound, transform.position);
        else if (gatherer != null) NatureAudio.BushCut(GetBounds().center);   // by hand (F): the bush-break sound (tool hits already play it)
        if (gatherer != null) PlantCutFX.Pluck(this);   // leaf bits when picked by hand (axe / machete hits get theirs from HitFX)
        GathersLeft--;
        Debug.Log($"[Inventory] Gathered {fiberItem} x{added} from {displayName} ({GathersLeft} gathers left)", this);

        if (PickedClean)
        {
            if (vanishWhenPickedClean) StartCoroutine(VanishAndRegrow());
            else
            {
                SetPickedLook(true);
                if (regrowSeconds > 0f) StartCoroutine(Regrow());
            }
        }
    }

    IEnumerator Regrow()
    {
        yield return new WaitForSeconds(regrowSeconds);
        GathersLeft = gathers;
        SetPickedLook(false);
    }

    /// <summary>Shrinks and sinks into the ground, is gone (no collider, nothing to F), then grows back.</summary>
    IEnumerator VanishAndRegrow()
    {
        Collider[] colliders = GetComponentsInChildren<Collider>(true);
        Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
        foreach (Collider c in colliders) if (c != null) c.enabled = false;

        Transform t = visual != null ? visual : null;
        Vector3 startPos = t != null ? t.localPosition : Vector3.zero;
        float height = Mathf.Max(0.3f, GetBounds().size.y);
        yield return new WaitForSeconds(0.25f); // let the gather shake play first
        if (t != null)
        {
            for (float k = 0f; k < vanishSeconds; k += Time.deltaTime)
            {
                float f = k / vanishSeconds;
                t.localScale = visualScale * Mathf.Lerp(1f, 0.05f, f * f);
                t.localPosition = startPos + Vector3.down * height * 0.3f * f * f;
                yield return null;
            }
            t.gameObject.SetActive(false);
            t.localPosition = startPos;
        }
        else foreach (Renderer r in renderers) if (r != null) r.enabled = false;
        SpawnEffect(breakEffect, transform.position + Vector3.up * 0.2f, Vector3.up);

        if (regrowSeconds <= 0f) { Destroy(gameObject); yield break; }
        yield return new WaitForSeconds(regrowSeconds);

        // grows back from small
        if (t != null)
        {
            t.localScale = visualScale * 0.1f;
            t.gameObject.SetActive(true);
            for (float k = 0f; k < growBackSeconds; k += Time.deltaTime)
            {
                t.localScale = visualScale * Mathf.Lerp(0.1f, 1f, Mathf.SmoothStep(0f, 1f, k / growBackSeconds));
                yield return null;
            }
            t.localScale = visualScale;
        }
        else foreach (Renderer r in renderers) if (r != null) r.enabled = true;
        foreach (Collider c in colliders) if (c != null) c.enabled = true;
        GathersLeft = gathers;
    }

    void SetPickedLook(bool picked)
    {
        if (visual != null) visual.localScale = picked ? visualScale * pickedCleanScale : visualScale;
    }
}

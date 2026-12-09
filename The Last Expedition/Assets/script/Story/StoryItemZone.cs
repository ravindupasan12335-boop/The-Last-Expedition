using UnityEngine;
using UnityEngine.Events;

/// <summary>Everything a placed story item does. Shared by Story Item Zones and the entries of a Story Item Template.</summary>
[System.Serializable]
public class StoryZoneSettings
{
    public enum AreaShape { Sphere, Box }
    public enum PickupMode
    {
        [Tooltip("Uses the object's own pick-up (inventory item, liftable...). If it has none, F picks it up.")] Auto,
        [Tooltip("F picks it up (hides it).")] PressF,
        [Tooltip("Collected as soon as the player walks into the Collect Radius.")] WalkInto,
        [Tooltip("Found when the Quest Key step is done (the object keeps its own use, e.g. a note you read).")] QuestStep,
    }

    [Header("Area (where the 'nearby' message pops up)")]
    public AreaShape shape = AreaShape.Sphere;
    [Min(0.5f)] public float radius = 10f;
    public Vector3 boxSize = new Vector3(14f, 8f, 14f);
    [Tooltip("Moves the area from the item.")]
    public Vector3 areaOffset;

    [Header("Nearby message (inside the area, before it is found)")]
    public bool showNearby = true;
    public string nearbyTitle = "Something is nearby";
    [TextArea(2, 5)] public string nearbyText = "You have a feeling something important is around here...";
    public StoryMessageStyle nearbyStyle;
    [Tooltip("Closes by itself after this long (seconds). 0 = stays until you leave the area.")]
    [Min(0f)] public float nearbyCloseSeconds = 7f;
    [Tooltip("Waits this long after you walk in before it shows (seconds).")]
    [Min(0f)] public float nearbyDelay = 0.3f;
    [Tooltip("Shows again every time you come back into the area (off = only the first time).")]
    public bool nearbyEveryTime = true;

    [Header("Collected message (after picking it up)")]
    public bool showCollected = true;
    public string collectedTitle = "{name} found";
    [TextArea(2, 5)] public string collectedText = "";
    public StoryMessageStyle collectedStyle;
    [Tooltip("Closes after this long (seconds). 0 = 6 s.")]
    [Min(0f)] public float collectedCloseSeconds = 6f;

    [Header("Story item (inventory)")]
    [Tooltip("Goes into STORY ITEMS in the inventory when picked up.")]
    public bool isStoryItem = true;
    [Tooltip("Off = it can't be dropped or thrown.")]
    public bool canBeDropped = false;
    [Tooltip("Name in the inventory and the messages ({name}). Empty = the object's own name.")]
    public string storyName = "";
    [TextArea(2, 6)] public string description = "";
    [Tooltip("Order in the STORY ITEMS row (lower = further left).")]
    public int order = 10;

    [Header("Pick up")]
    public PickupMode pickup = PickupMode.Auto;
    [Tooltip("WalkInto: collected this close to the item (m).")]
    [Min(0.2f)] public float collectRadius = 1.5f;
    [Tooltip("Also adds this inventory item when picked up (e.g. \"Fuse\"). Empty = none.")]
    public string inventoryItem = "";
    [Min(1)] public int inventoryAmount = 1;
    [Tooltip("Quest step finished when it is picked up (e.g. a RadioQuest key). Empty = none. Pick Up = Quest Step: found when this step is done.")]
    public string questKey = "";
    [Tooltip("Plays when the item is picked up, however it is picked up (F, walk into, its own pick-up like the backpack, quest step).")]
    public AudioClip pickupSound;
    [Range(0f, 1f)] public float pickupVolume = 1f;
    [Tooltip("Waits this long after the pick-up before the sound plays (seconds), e.g. for a voice line.")]
    [Min(0f)] public float pickupSoundDelay;

    public StoryZoneSettings Clone()
    {
        var c = (StoryZoneSettings)MemberwiseClone();
        return c;
    }
}

/// <summary>
/// A STORY ITEM in the world with its area. While the player is inside the area (and hasn't found the item) a
/// "nearby" message pops up; it closes when they leave the area or after Close Seconds. When the item is picked
/// up a "collected" message shows, it can go into STORY ITEMS in the inventory (and then can't be dropped),
/// give an inventory item and finish a quest step.
/// Works with any object: point Target at it. Made by Tools > The Last Expedition > Story Items > Story Item Placer.
/// Lives on its own object (not on the item) so it keeps working after the item is picked up and hidden.
/// </summary>
public class StoryItemZone : MonoBehaviour
{
    [Tooltip("The story item object (anything).")]
    public GameObject target;
    public StoryZoneSettings settings = new StoryZoneSettings();
    [Tooltip("Runs when the item is picked up.")]
    public UnityEvent onCollected;

    [HideInInspector] public StoryItemTemplate template;
    [HideInInspector] public string templateEntry;

    public bool Collected { get; private set; }
    public bool PlayerInside { get; private set; }

    Transform player;
    Vector3 areaCentre;
    float enteredAt = -1f, nextCheck;
    int nearbyId;
    bool nearbyShownThisVisit, nearbyEverShown;
    StoryItem story;
    LiftableObject liftable;
    InventoryItemObject invItem;
    StoryPickup pickup;

    /// <summary>The name used in messages and the inventory.</summary>
    public string ItemName
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(settings.storyName)) return settings.storyName.Trim();
            if (story != null) return story.Title;
            if (target == null) return name;
            var w = target.GetComponent<WorldObject>();
            if (w != null && !string.IsNullOrWhiteSpace(w.displayName)) return w.displayName;
            var l = target.GetComponent<LiftableObject>();
            return l != null && !string.IsNullOrWhiteSpace(l.objectName) ? l.objectName : target.name;
        }
    }

    void Start()
    {
        areaCentre = transform.position + settings.areaOffset;
        ApplyToTarget();
        var p = FindAnyObjectByType<Cube_Player_Movement>();
        if (p != null) player = p.transform;
    }

    /// <summary>Puts the Story Item / pick-up scripts on the target to match the settings (also used by the editor tool).</summary>
    public void ApplyToTarget()
    {
        if (target == null) return;
        story = target.GetComponent<StoryItem>();
        if (settings.isStoryItem)
        {
            if (story == null) story = target.AddComponent<StoryItem>();
            story.storyName = settings.storyName;
            story.description = settings.description;
            story.canBeDropped = settings.canBeDropped;
            story.order = settings.order;
        }
        liftable = target.GetComponent<LiftableObject>();
        invItem = target.GetComponent<InventoryItemObject>();
        pickup = target.GetComponent<StoryPickup>();

        bool ownPickup = invItem != null || liftable != null || HasOtherInteractable();
        bool wantF = settings.pickup == StoryZoneSettings.PickupMode.PressF ||
                     (settings.pickup == StoryZoneSettings.PickupMode.Auto && !ownPickup);
        if (wantF && pickup == null) pickup = target.AddComponent<StoryPickup>();
        if (pickup != null) { pickup.zone = this; pickup.enabled = wantF; }
        if (wantF) EnsureCollider(target);
    }

    bool HasOtherInteractable()
    {
        foreach (var mb in target.GetComponentsInChildren<MonoBehaviour>(true))
            if (mb is IInteractable && !(mb is StoryPickup)) return true;
        return false;
    }

    /// <summary>F needs something to look at: a box around the model if the object has no collider.</summary>
    public static void EnsureCollider(GameObject go)
    {
        if (go.GetComponentInChildren<Collider>() != null) return;
        var rs = go.GetComponentsInChildren<Renderer>();
        var box = go.AddComponent<BoxCollider>();
        if (rs.Length == 0) { box.size = Vector3.one * 0.3f; return; }
        Bounds b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        box.center = go.transform.InverseTransformPoint(b.center);
        Vector3 s = go.transform.lossyScale;
        box.size = new Vector3(b.size.x / Mathf.Max(1e-4f, Mathf.Abs(s.x)), b.size.y / Mathf.Max(1e-4f, Mathf.Abs(s.y)), b.size.z / Mathf.Max(1e-4f, Mathf.Abs(s.z)));
    }

    public bool Contains(Vector3 p)
    {
        Vector3 c = Application.isPlaying ? areaCentre : transform.position + settings.areaOffset;
        if (settings.shape == StoryZoneSettings.AreaShape.Sphere) return (p - c).sqrMagnitude <= settings.radius * settings.radius;
        Vector3 l = Quaternion.Inverse(transform.rotation) * (p - c);
        Vector3 h = settings.boxSize * 0.5f;
        return Mathf.Abs(l.x) <= h.x && Mathf.Abs(l.y) <= h.y && Mathf.Abs(l.z) <= h.z;
    }

    void Update()
    {
        if (Collected) return;
        if (player == null)
        {
            var p = FindAnyObjectByType<Cube_Player_Movement>();
            if (p == null) return;
            player = p.transform;
        }

        if (WasPickedUp()) { Collect(); return; }

        if (Time.unscaledTime < nextCheck) { UpdateNearbyTimer(); return; }
        nextCheck = Time.unscaledTime + 0.15f;

        bool inside = Contains(player.position);
        if (inside && !PlayerInside) { enteredAt = Time.time; nearbyShownThisVisit = false; }
        if (!inside && PlayerInside) { StoryMessageUI.Hide(nearbyId); nearbyId = 0; }
        PlayerInside = inside;

        if (inside && settings.pickup == StoryZoneSettings.PickupMode.WalkInto && target != null &&
            (player.position - target.transform.position).sqrMagnitude <= settings.collectRadius * settings.collectRadius)
        {
            GiveTo(player.GetComponent<Cube_Player_Movement>());
            return;
        }
        UpdateNearbyTimer();
    }

    void UpdateNearbyTimer()
    {
        if (!PlayerInside || !settings.showNearby || nearbyShownThisVisit) return;
        if (!settings.nearbyEveryTime && nearbyEverShown) return;
        if (Time.time - enteredAt < settings.nearbyDelay) return;
        nearbyShownThisVisit = nearbyEverShown = true;
        nearbyId = StoryMessageUI.Show(Fill(settings.nearbyTitle), Fill(settings.nearbyText), settings.nearbyStyle, settings.nearbyCloseSeconds);
    }

    bool WasPickedUp()
    {
        if (settings.pickup == StoryZoneSettings.PickupMode.QuestStep)
            return !string.IsNullOrWhiteSpace(settings.questKey) && RadioQuest.IsDone(settings.questKey.Trim());
        if (target == null) return true;                           // destroyed (eaten, used...)
        if (story != null && story.Collected) return true;
        if (liftable != null && liftable.IsHeld) return true;
        if (invItem != null && !target.activeInHierarchy) return true; // picked into the inventory (hidden)
        return false;
    }

    /// <summary>The F pick-up (StoryPickup) and Walk Into: gives the item and hides it.</summary>
    public void GiveTo(Cube_Player_Movement who)
    {
        if (Collected) return;
        if (!string.IsNullOrWhiteSpace(settings.inventoryItem))
        {
            var counter = who != null ? who.GetComponent<InventoryItemCounter>() : null;
            if (counter == null) counter = FindAnyObjectByType<InventoryItemCounter>();
            if (counter != null && counter.AddItem(settings.inventoryItem.Trim(), settings.inventoryAmount) <= 0)
            {
                BuildingPlacer.ShowMessage($"Can't carry more {settings.inventoryItem}", 1.5f);
                return;
            }
        }
        if (target != null) target.SetActive(false);
        Collect();
    }

    void Collect()
    {
        if (Collected) return;
        Collected = true;
        StoryMessageUI.Hide(nearbyId);
        nearbyId = 0;
        if (settings.isStoryItem && story != null) story.MarkCollected();
        if (!string.IsNullOrWhiteSpace(settings.questKey) && settings.pickup != StoryZoneSettings.PickupMode.QuestStep)
            RadioQuest.Complete(settings.questKey.Trim());
        if (settings.showCollected)
            StoryMessageUI.Show(Fill(settings.collectedTitle), Fill(settings.collectedText), settings.collectedStyle,
                                settings.collectedCloseSeconds > 0f ? settings.collectedCloseSeconds : 6f);
        PlayPickupSound();
        onCollected?.Invoke();
    }

    /// <summary>Pick Up Sound, heard the same everywhere (2D, good for voice lines), after Pickup Sound Delay.</summary>
    void PlayPickupSound()
    {
        if (settings.pickupSound == null) return;
        if (Time.timeSinceLevelLoad < 2f) return;   // already collected in a loaded save game: no sound
        var go = new GameObject("Story Pick-up Sound");
        var a = go.AddComponent<AudioSource>();
        a.playOnAwake = false;
        a.spatialBlend = 0f;
        a.clip = settings.pickupSound;
        a.volume = settings.pickupVolume;
        a.PlayDelayed(settings.pickupSoundDelay);
        Destroy(go, settings.pickupSoundDelay + settings.pickupSound.length + 0.5f);
    }

    string Fill(string s) => string.IsNullOrEmpty(s) ? s : s.Replace("{name}", ItemName);

    void OnDisable()
    {
        if (nearbyId != 0) { StoryMessageUI.Hide(nearbyId); nearbyId = 0; }
        PlayerInside = false;
    }

    void OnDrawGizmos()
    {
        Gizmos.color = Collected ? new Color(0.5f, 0.5f, 0.5f, 0.4f) : new Color(0.95f, 0.78f, 0.3f, 0.75f);
        Vector3 c = Application.isPlaying ? areaCentre : transform.position + settings.areaOffset;
        if (settings.shape == StoryZoneSettings.AreaShape.Sphere) Gizmos.DrawWireSphere(c, settings.radius);
        else { Gizmos.matrix = Matrix4x4.TRS(c, transform.rotation, Vector3.one); Gizmos.DrawWireCube(Vector3.zero, settings.boxSize); Gizmos.matrix = Matrix4x4.identity; }
        if (target != null) { Gizmos.color = new Color(0.95f, 0.78f, 0.3f, 1f); Gizmos.DrawLine(transform.position, target.transform.position); }
    }
}

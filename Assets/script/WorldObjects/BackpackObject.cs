using UnityEngine;

/// <summary>
/// BRANCH: the backpack. Look at it and press F to pick it up: the BAG (the inventory grid in the Tab window)
/// is unlocked for the rest of the game (saved with the game). Without it there is no bag: everything you
/// carry has to fit in the 4 hand slots (small items stack, e.g. "Stick x5").
///
/// Put it on the backpack model (Assets/Pickups/backpack) with a Rigidbody; colliders are added if missing.
/// Add a Story Item script too if it should also show up under STORY ITEMS in the inventory.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class BackpackObject : WorldObject, IInteractable
{
    [Header("Backpack")]
    [Tooltip("Shown when you pick the backpack up.")]
    [TextArea(2, 4)] public string foundMessage = DefaultFoundMessage;
    public const string DefaultFoundMessage = "You found a backpack! Now you can carry more in your bag (Tab).";
    public AudioClip pickupSound;

    /// <summary>The backpack has been picked up (this play-through).</summary>
    public static bool Unlocked { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => Unlocked = false;

    void Reset()
    {
        displayName = "Backpack";
        description = "A worn tactical backpack. Room for far more than your hands can carry.";
        breakable = false;
        hitShakeAngle = 0f;
        paintRandomTilt = 0f;
        paintSpacing = 3f;
        paintScaleRange = Vector2.one;
        EnsureGrabbableColliders(gameObject);
    }

    void Awake()
    {
        EnsureGrabbableColliders(gameObject);
        if (Unlocked) { if (!AnyStoryMarked()) MarkStory(); gameObject.SetActive(false); }   // already found (e.g. scene reloaded)
    }

    public void Interact(Cube_Player_Movement player)
    {
        if (Unlocked && !gameObject.activeSelf) return;
        PlaySound(pickupSound, transform.position);
        SetUnlocked(true, this);
        BuildingPlacer.ShowMessage(foundMessage, 5f);
    }

    /// <summary>
    /// Gives (or takes away, for an older save game) the backpack: hides / shows every backpack in the world
    /// and tells the inventory whether it has a bag.
    /// </summary>
    public const string NoBackpackMessage = "You need a backpack to open the inventory";

    /// <summary>
    /// The inventory (Tab) only opens once the backpack is found. False (and a message) without it.
    /// Scenes without a player (UI test scenes) always allow it.
    /// </summary>
    public static bool InventoryAllowed(bool showMessage = true)
    {
        if (Unlocked || FindAnyObjectByType<PlayerInventory>() == null) return true;
        if (showMessage) BuildingPlacer.ShowMessage(NoBackpackMessage, 2f);
        return false;
    }

    public static void SetUnlocked(bool unlocked) => SetUnlocked(unlocked, null);

    /// <summary>pickedUp: the backpack the player took (only that one goes into STORY ITEMS - the map may have more).</summary>
    public static void SetUnlocked(bool unlocked, BackpackObject pickedUp)
    {
        Unlocked = unlocked;
        var all = FindObjectsByType<BackpackObject>(FindObjectsInactive.Include);
        if (unlocked)
        {
            if (pickedUp == null && all.Length > 0) pickedUp = all[0];   // loaded from a save: any one of them
            if (pickedUp != null) pickedUp.MarkStory();
        }
        foreach (var b in all) b.gameObject.SetActive(!unlocked);
        var inv = FindAnyObjectByType<PlayerInventory>();
        if (inv != null) inv.OnBackpackChanged();
    }

    static bool AnyStoryMarked()
    {
        foreach (StoryItem s in StoryItem.All)
            if (s != null && s.Collected && s.GetComponent<BackpackObject>() != null) return true;
        return false;
    }

    /// <summary>The backpack goes into STORY ITEMS in the inventory (if it has a Story Item script).</summary>
    void MarkStory()
    {
        if (TryGetComponent(out StoryItem s)) s.MarkCollected();
    }
}

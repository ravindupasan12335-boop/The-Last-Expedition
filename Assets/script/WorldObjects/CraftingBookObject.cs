using UnityEngine;

/// <summary>
/// BRANCH: the crafting book (an old leather notebook). Look at it and press F to pick it up: it goes into
/// STORY ITEMS in the inventory (with a Story Item script) and the crafting menu
/// (B, or the Crafting button in the Tab inventory) is unlocked for the rest of the game (saved with the game).
///
/// Until the book is found, crafting is locked (B and the inventory's Crafting button only show the locked message).
/// Place it with Tools > Game Items > Place Crafting Book (open scene).
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class CraftingBookObject : WorldObject, IInteractable
{
    [Header("Crafting Book")]
    [Tooltip("Shown when you pick the book up.")]
    [TextArea(2, 4)] public string foundMessage = "You found the crafting book! Press B to open crafting.";
    [Tooltip("Shown when you press B before finding the book.")]
    [TextArea(2, 4)] public string lockedMessage = "You can't craft yet - find the crafting book first.";
    public AudioClip pickupSound;

    /// <summary>The crafting book has been picked up (this play-through).</summary>
    public static bool Unlocked { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => Unlocked = false;
    /// <summary>New game / loading a save made before the book was found.</summary>
    public static void ResetProgress() => Unlocked = false;

    /// <summary>
    /// Off = crafting needs the book in every scene (the game rule). On = scenes without a Crafting Book in them keep
    /// crafting open (handy for test scenes).
    /// </summary>
    public static bool OpenInScenesWithoutBook = false;

    /// <summary>True when crafting is not allowed yet: the book (journal) has not been picked up.</summary>
    public static bool Locked => !Unlocked && (!OpenInScenesWithoutBook || FindAnyObjectByType<CraftingBookObject>(FindObjectsInactive.Include) != null);

    /// <summary>Message for a locked crafting menu (from the book in the scene).</summary>
    public static string LockedMessage
    {
        get
        {
            var b = FindAnyObjectByType<CraftingBookObject>(FindObjectsInactive.Include);
            return b != null && !string.IsNullOrWhiteSpace(b.lockedMessage) ? b.lockedMessage : "Find the crafting book first.";
        }
    }

    void Reset()
    {
        displayName = "Crafting Book";
        description = "An old leather notebook full of drawings: how to make tools, shelters and fires.";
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
        if (Unlocked) { MarkStory(); gameObject.SetActive(false); }   // already found (e.g. scene reloaded)
    }

    public void Interact(Cube_Player_Movement player)
    {
        if (Unlocked && !gameObject.activeSelf) return;
        PlaySound(pickupSound, transform.position);
        Unlock();
        BuildingPlacer.ShowMessage(foundMessage, 5f);
    }

    /// <summary>Unlocks crafting and takes every crafting book out of the world (also used by save games).</summary>
    public static void Unlock()
    {
        Unlocked = true;
        foreach (var b in FindObjectsByType<CraftingBookObject>(FindObjectsInactive.Include)) { b.MarkStory(); b.gameObject.SetActive(false); }
    }

    /// <summary>The book goes into STORY ITEMS in the inventory (if it has a Story Item script).</summary>
    void MarkStory()
    {
        if (TryGetComponent(out StoryItem s)) s.MarkCollected();
    }
}

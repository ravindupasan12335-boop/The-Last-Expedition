using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// BRANCH: a story note (papers, a letter, a page of a diary...). Look at it and press F: it is picked up,
/// it opens in the 3D Inspect view (turn it, zoom, read its text) and goes into the crafting book under the
/// MISSING PAGES bookmark (B), where READ opens it again. It is not listed in the inventory. Found notes are saved
/// with the game.
///
/// Write the story in Note Text. Give every note in a scene its own Note Id (filled in automatically).
/// Needs a Story Item script too (added automatically) - its Description is the note's text.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(StoryItem))]
public class NoteObject : WorldObject, IInteractable
{
    [Header("Note")]
    [Tooltip("Title shown above the text, in the inventory and in the reading view.")]
    public string noteTitle = "Scattered Notes";
    [Tooltip("The story text the player reads.")]
    [TextArea(6, 20)] public string noteText =
        "Day 12.\n\nThe radio died this morning. Whatever we heard last night was not the wind.\n\n" +
        "If anyone finds these pages: do not follow the river north. Keep a fire burning after dark.";
    [Tooltip("Unique per note in the scene (used by save games). Filled in automatically.")]
    public string noteId = "";
    public AudioClip pickupSound;

    [Header("After Reading")]
    [Tooltip("Plays once, when the player closes the note after reading it the first time (e.g. their voice reacting).")]
    public AudioClip afterReadAudio;
    [Range(0f, 1f)] public float afterReadVolume = 1f;
    [Tooltip("Seconds after the note is closed before it plays.")]
    [Min(0f)] public float afterReadDelay = 0.5f;

    /// <summary>How a note is turned in the Inspect view: face to the camera, tipped back a little.</summary>
    public static readonly Vector3 NoteInspectEuler = new Vector3(-75f, 0f, 0f);

    static readonly HashSet<string> found = new HashSet<string>();
    /// <summary>Ids of every note picked up this play-through (saved with the game).</summary>
    public static IEnumerable<string> FoundIds => found;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { found.Clear(); }

    void Reset()
    {
        displayName = "Notes";
        description = "Loose pages, damp and stained. Someone wrote in a hurry.";
        breakable = false;
        hitShakeAngle = 0f;
        paintRandomTilt = 0f;
        paintSpacing = 2f;
        paintScaleRange = Vector2.one;
        noteId = System.Guid.NewGuid().ToString("N").Substring(0, 12);
        EnsureGrabbableColliders(gameObject);
        SyncStoryItem();
    }

    void OnValidate()
    {
        if (string.IsNullOrWhiteSpace(noteId)) noteId = System.Guid.NewGuid().ToString("N").Substring(0, 12);
        SyncStoryItem();
    }

    void Awake()
    {
        EnsureGrabbableColliders(gameObject);
        SyncStoryItem();
        if (found.Contains(noteId)) Collect(false);   // already found (e.g. a save game reloaded the scene)
    }

    void Start()
    {
        // Thin pages: the player walks over them instead of catching on them (picking up uses a ray, not this).
        var player = FindAnyObjectByType<Cube_Player_Movement>();
        if (player == null) return;
        Rigidbody body = player.GetComponentInParent<Rigidbody>();
        Transform root = body != null ? body.transform : player.transform;
        Collider[] mine = GetComponentsInChildren<Collider>(true);
        foreach (Collider p in root.GetComponentsInChildren<Collider>(true))
            foreach (Collider c in mine)
                if (p != null && c != null) Physics.IgnoreCollision(c, p, true);
    }

    /// <summary>The Story Item shows the note's title and text in the inventory.</summary>
    void SyncStoryItem()
    {
        if (!TryGetComponent(out StoryItem s)) return;
        s.storyName = noteTitle;
        s.description = noteText;
        s.canBeDropped = false;
        s.inJournal = true;   // found notes go into the crafting book (MISSING PAGES), not the inventory
        if (s.order == 0) s.order = 10;
        // Show the written side of the page to the Inspect view (the paper lies flat, face up).
        if (s.inspectEuler == new Vector3(20f, 150f, 0f)) s.inspectEuler = NoteInspectEuler;
    }

    public void Interact(Cube_Player_Movement player)
    {
        if (found.Contains(noteId) && !gameObject.activeSelf) return;
        PlaySound(pickupSound, transform.position);
        Collect(true);
        Read(this);
        if (afterReadAudio != null) AfterRead.Begin(afterReadAudio, afterReadVolume, afterReadDelay);
    }

    /// <summary>Waits until the reading view has opened and been closed again, then plays the sound (2D).</summary>
    class AfterRead : MonoBehaviour
    {
        AudioClip clip; float volume, delay;

        public static void Begin(AudioClip clip, float volume, float delay)
        {
            var go = new GameObject("Note - After Reading");
            var a = go.AddComponent<AfterRead>();
            a.clip = clip; a.volume = volume; a.delay = delay;
        }

        System.Collections.IEnumerator Start()
        {
            float wait = 0f;
            while (!StoryItemInspector.IsOpen && wait < 2f) { wait += Time.unscaledDeltaTime; yield return null; }   // the view opens
            while (StoryItemInspector.IsOpen) yield return null;                                                     // reading...
            var src = gameObject.AddComponent<AudioSource>();
            src.playOnAwake = false; src.spatialBlend = 0f;
            src.clip = clip; src.volume = volume;
            src.PlayDelayed(delay);
            Destroy(gameObject, delay + clip.length + 0.5f);
        }
    }

    /// <summary>Takes the note out of the world and into the crafting book (MISSING PAGES).</summary>
    public void Collect(bool showInInventory)
    {
        if (!string.IsNullOrEmpty(noteId)) found.Add(noteId);
        SyncStoryItem();
        if (TryGetComponent(out StoryItem s)) s.MarkCollected();
        gameObject.SetActive(false);
    }

    /// <summary>Save games: the notes with these ids were already found.</summary>
    public static void RestoreFound(IEnumerable<string> ids)
    {
        found.Clear();
        if (ids != null) foreach (string id in ids) found.Add(id);
        foreach (NoteObject n in FindObjectsByType<NoteObject>(FindObjectsInactive.Include))
            if (found.Contains(n.noteId)) n.Collect(false);
    }

    // ------------------------------------------------------------------ reading view

    /// <summary>
    /// Opens the note in the 3D Inspect view (like every story item): the page big in the middle - drag to turn
    /// it, scroll to zoom - with its title and text beside it. F, E or Esc puts it away.
    /// </summary>
    public static void Read(NoteObject note)
    {
        if (note == null || !note.TryGetComponent(out StoryItem s)) return;
        note.SyncStoryItem();   // title, text and viewing angle up to date even if the note never woke up
        StoryItemInspector.OpenFromWorld(s);
    }
}

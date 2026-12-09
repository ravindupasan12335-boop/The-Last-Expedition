using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Video;

/// <summary>
/// BRANCH: a memory chip with an old video on it (found footage). Look at it and press F: it goes into the
/// inventory ("Memory Chip"). Hold the Video Camera and press R: the camera uploads every new chip you carry
/// and you can watch the videos (see VideoCameraObject).
///
/// Put the video in "Video" (an imported .mp4 / .webm clip), or a file name in "Video File" (looked up in
/// Assets/StreamingAssets, or a full path / URL). No video = the camera shows static with the Note text.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class MemoryChipObject : WorldObject, IInteractable
{
    [Header("Memory Chip")]
    [Tooltip("Unique name of this chip (used by save games). Empty = made from the title and position.")]
    public string chipId = "";
    [Tooltip("Title shown on the camera screen, e.g. \"Day 3 - The river\".")]
    public string videoTitle = "Recording";
    [Tooltip("The video on this chip.")]
    public VideoClip video;
    [Tooltip("Or: a video file name in Assets/StreamingAssets (e.g. \"tape1.mp4\"), a full path, or a URL.")]
    public string videoFile = "";
    [Tooltip("Text shown with the video (or instead of it when there is no video).")]
    [TextArea(2, 5)] public string note = "";
    [Tooltip("Inventory name the chip is counted under.")]
    public string itemName = "Memory Chip";
    public AudioClip pickupSound;

    [Header("Playback")]
    [Tooltip("The video starts this many seconds in.")]
    [Min(0f)] public float startAt = 0f;
    [Tooltip("How long the video plays (seconds). 0 = to the end of the video.")]
    [Min(0f)] public float duration = 0f;

    [Header("Old Footage Filter (on the camera screen)")]
    [Tooltip("The picture flickers like old, damaged footage.")]
    public bool flicker = true;
    [Tooltip("How much darker the picture gets in a flicker (0 = none, 1 = to black).")]
    [Range(0f, 1f)] public float flickerStrength = 0.35f;
    [Tooltip("Flickers per second (roughly).")]
    [Range(1f, 30f)] public float flickerSpeed = 12f;
    [Tooltip("Short bursts of static per second (signal drop-outs). 0 = none.")]
    [Range(0f, 2f)] public float dropoutsPerSecond = 0.25f;
    [Tooltip("Colour tint of the picture (white = none; e.g. a warm yellow for old film).")]
    public Color tint = new Color(1f, 0.95f, 0.85f, 1f);

    [Header("After Watching")]
    [Tooltip("Plays once, the first time this video has been watched to the end (e.g. the player's voice reacting).")]
    public AudioClip afterWatchAudio;
    [Range(0f, 1f)] public float afterWatchVolume = 1f;
    [Tooltip("Seconds after the video ends before it plays.")]
    [Min(0f)] public float afterWatchDelay = 0.5f;

    /// <summary>Chips picked up but not uploaded into a camera yet.</summary>
    public static readonly List<MemoryChipObject> Carried = new List<MemoryChipObject>();

    public bool Collected { get; private set; }
    public string Id => string.IsNullOrWhiteSpace(chipId) ? $"{videoTitle}@{Mathf.RoundToInt(startPos.x)},{Mathf.RoundToInt(startPos.z)}" : chipId.Trim();
    Vector3 startPos;

    void Reset()
    {
        displayName = "Memory Chip";
        breakable = false;
        hitShakeAngle = 0f;
        paintRandomTilt = 30f;
        paintSpacing = 2f;
        paintScaleRange = Vector2.one;
        EnsureGrabbableColliders(gameObject);
    }

    void Awake()
    {
        startPos = transform.position;
        EnsureGrabbableColliders(gameObject);
    }

    public void Interact(Cube_Player_Movement player)
    {
        if (Collected) return;
        Collect(true);
        BuildingPlacer.ShowMessage($"Memory chip: \"{videoTitle}\" - hold the video camera and press R to watch it", 4f);
    }

    /// <summary>Takes the chip out of the world. addToInventory = false when a save game puts it back.</summary>
    public void Collect(bool addToInventory)
    {
        if (Collected) return;
        Collected = true;
        if (addToInventory)
        {
            var counter = FindAnyObjectByType<InventoryItemCounter>();
            if (counter != null) counter.AddItem(itemName, 1);
            PlaySound(pickupSound, transform.position);
        }
        if (!Carried.Contains(this)) Carried.Add(this);
        gameObject.SetActive(false);
    }

    /// <summary>Every chip in the loaded scenes (also picked-up, hidden ones), by Id.</summary>
    public static MemoryChipObject Find(string id)
    {
        foreach (var c in FindObjectsByType<MemoryChipObject>(FindObjectsInactive.Include))
            if (c.Id == id) return c;
        return null;
    }
}

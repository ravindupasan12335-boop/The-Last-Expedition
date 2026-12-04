using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// BRANCH: a story note (papers, a letter, a page of a diary...). Look at it and press F: it is picked up,
/// its text opens on the screen to read, and it goes into STORY ITEMS in the inventory (Tab), where it can be
/// read again (click it; double click / Inspect for the big view). Found notes are saved with the game.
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

    static readonly HashSet<string> found = new HashSet<string>();
    /// <summary>Ids of every note picked up this play-through (saved with the game).</summary>
    public static IEnumerable<string> FoundIds => found;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { found.Clear(); reading = null; }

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

    /// <summary>The Story Item shows the note's title and text in the inventory.</summary>
    void SyncStoryItem()
    {
        if (!TryGetComponent(out StoryItem s)) return;
        s.storyName = noteTitle;
        s.description = noteText;
        s.canBeDropped = false;
        if (s.order == 0) s.order = 10;
    }

    public void Interact(Cube_Player_Movement player)
    {
        if (found.Contains(noteId) && !gameObject.activeSelf) return;
        PlaySound(pickupSound, transform.position);
        Collect(true);
        Read(this);
    }

    /// <summary>Takes the note out of the world and into STORY ITEMS.</summary>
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

    static NoteObject reading;
    static GUIStyle titleStyle, bodyStyle, hintStyle;
    static Texture2D paper;
    Vector2 scroll;

    /// <summary>Opens the note's text on the screen (F, E, Esc or a click on Close puts it away).</summary>
    public static void Read(NoteObject note)
    {
        if (note == null) return;
        reading = note;
        note.scroll = Vector2.zero;
        NoteReader.Ensure();
    }

    /// <summary>Draws the open note (a hidden helper object runs this, because the note itself is hidden).</summary>
    class NoteReader : MonoBehaviour
    {
        static NoteReader inst;
        bool menuWasOpen;
        int openedFrame;

        public static void Ensure()
        {
            if (inst == null) inst = new GameObject("Note Reader").AddComponent<NoteReader>();
            inst.openedFrame = Time.frameCount;
            if (!inst.menuWasOpen)
            {
                inst.menuWasOpen = true;
                InventoryUI.OtherMenuOpen = true;   // the player and camera ignore the mouse / keys while reading
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
        }

        void Update()
        {
            if (reading == null) { CloseNow(); return; }
            if (Time.frameCount <= openedFrame) return;   // the F that opened it
            if (GameInput.GetKeyDown(KeyCode.Escape) || GameInput.GetKeyDown(KeyCode.F) || GameInput.GetKeyDown(KeyCode.E))
                CloseNow();
        }

        void CloseNow()
        {
            reading = null;
            if (menuWasOpen)
            {
                menuWasOpen = false;
                InventoryUI.OtherMenuOpen = false;
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
        }

        void OnGUI()
        {
            if (reading == null) return;
            float k = Screen.height / 1080f;
            if (paper == null)
            {
                paper = new Texture2D(1, 1);
                paper.SetPixel(0, 0, new Color(0.86f, 0.80f, 0.66f, 0.97f));
                paper.Apply();
            }
            if (titleStyle == null)
            {
                titleStyle = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, alignment = TextAnchor.UpperCenter, wordWrap = true };
                bodyStyle = new GUIStyle(GUI.skin.label) { wordWrap = true, richText = true };
                hintStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.LowerCenter, fontStyle = FontStyle.Italic };
            }
            Color ink = new Color(0.18f, 0.12f, 0.07f);
            titleStyle.fontSize = Mathf.RoundToInt(36 * k); titleStyle.normal.textColor = ink;
            bodyStyle.fontSize = Mathf.RoundToInt(24 * k); bodyStyle.normal.textColor = ink;
            hintStyle.fontSize = Mathf.RoundToInt(18 * k); hintStyle.normal.textColor = new Color(ink.r, ink.g, ink.b, 0.7f);

            GUI.color = new Color(0f, 0f, 0f, 0.6f);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = Color.white;

            float w = Mathf.Min(Screen.width - 40f, 820f * k), h = Mathf.Min(Screen.height - 40f, 900f * k);
            Rect page = new Rect((Screen.width - w) * 0.5f, (Screen.height - h) * 0.5f, w, h);
            GUI.DrawTexture(page, paper);

            float pad = 48f * k;
            GUI.Label(new Rect(page.x + pad, page.y + pad * 0.7f, page.width - pad * 2f, 50f * k), reading.noteTitle, titleStyle);
            Rect area = new Rect(page.x + pad, page.y + pad * 0.7f + 70f * k, page.width - pad * 2f, page.height - pad * 1.4f - 130f * k);
            float textH = bodyStyle.CalcHeight(new GUIContent(reading.noteText), area.width - 20f);
            reading.scroll = GUI.BeginScrollView(area, reading.scroll, new Rect(0, 0, area.width - 20f, Mathf.Max(textH, area.height)));
            GUI.Label(new Rect(0, 0, area.width - 20f, textH), reading.noteText, bodyStyle);
            GUI.EndScrollView();

            Rect btn = new Rect(page.center.x - 80f * k, page.yMax - pad * 0.7f - 44f * k, 160f * k, 44f * k);
            if (GUI.Button(btn, "Close")) CloseNow();
            GUI.Label(new Rect(page.x, btn.y - 34f * k, page.width, 30f * k), "F / Esc to put it away  -  read it again in the inventory (Tab)", hintStyle);
        }
    }
}

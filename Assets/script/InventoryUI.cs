using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

/// <summary>
/// Press Tab to open / close the inventory and see what you carry (name + count, from InventoryItemCounter).
///
/// Works straight away with a simple built-in panel (no setup).
/// When you build your own UI, fill in "Your UI" and the built-in panel switches off:
///   Panel        = the inventory window (shown / hidden by Tab)
///   List Parent  = where one row per item is created (e.g. a Vertical Layout Group)
///   Row Prefab   = one row. Its text(s) are filled in automatically:
///                    1 text  -> "Rock  x2"
///                    2 texts -> first = name, second = count
///                  (TextMeshPro or legacy UI Text both work)
///   Empty Message = optional object shown when you carry nothing
/// Or skip the rows entirely and build your own list in onRefresh (read counter.ItemNames / counter.GetCount()).
///
/// Put it on the player (or any object). The cursor is freed while the inventory is open so you can click your UI.
/// </summary>
public class InventoryUI : MonoBehaviour
{
    [Header("Key")]
    public KeyCode toggleKey = KeyCode.Tab;

    [Header("Data")]
    [Tooltip("Where the item counts come from. Empty = found automatically.")]
    public InventoryItemCounter counter;

    [Header("Your UI (optional - leave empty to use the built-in panel)")]
    public GameObject panel;
    public Transform listParent;
    public GameObject rowPrefab;
    public GameObject emptyMessage;
    [Tooltip("Text format for a row with a single text. {0} = name, {1} = count.")]
    public string rowFormat = "{0}  x{1}";

    [Header("While open")]
    [Tooltip("Free the mouse cursor (and so stop looking around) while the inventory is open.")]
    public bool unlockCursor = true;
    [Tooltip("Pause the game (Time.timeScale = 0) while the inventory is open.")]
    public bool pauseGame = false;
    [Tooltip("Start with the inventory open.")]
    public bool openOnStart = false;

    [Header("Built-in panel (used when Panel is empty)")]
    public bool useBuiltInPanel = true;
    public Vector2 builtInSize = new Vector2(320f, 360f);
    [Tooltip("Size of the built-in panel. Scales with the screen (designed for 1080p).")]
    [Min(0.2f)] public float builtInScale = 1.3f;
    [Tooltip("Also list the 4 hotbar slots under the item counts.")]
    public bool builtInShowHotbar = true;

    [Header("Events")]
    public UnityEvent onOpened;
    public UnityEvent onClosed;
    [Tooltip("Called every time the list is rebuilt (after opening, and when the inventory changes while open).")]
    public UnityEvent onRefresh;

    public bool IsOpen { get; private set; }
    /// <summary>True while any inventory window is open (other scripts use it to leave the cursor alone).</summary>
    static bool inventoryOpen;
    /// <summary>True while this inventory or another menu (crafting...) is open: the cursor is free for clicking UI.</summary>
    public static bool AnyOpen { get => inventoryOpen || OtherMenuOpen; private set => inventoryOpen = value; }
    /// <summary>Set by other menus (e.g. the crafting menu) so the camera doesn't grab the mouse when you click them.</summary>
    public static bool OtherMenuOpen { get; set; }

    readonly List<GameObject> rows = new List<GameObject>();
    CursorLockMode cursorBefore;
    bool cursorVisibleBefore;
    float timeScaleBefore = 1f;
    PlayerInventory hotbar;
    GUIStyle titleStyle, rowStyle;

    void Start()
    {
        if (counter == null) counter = GetComponent<InventoryItemCounter>();
        if (counter == null) counter = FindAnyObjectByType<InventoryItemCounter>();
        if (counter == null)
        {
            // No counter yet: add one next to the hotbar so the inventory works out of the box.
            hotbar = FindAnyObjectByType<PlayerInventory>();
            GameObject host = hotbar != null ? hotbar.gameObject : gameObject;
            counter = host.AddComponent<InventoryItemCounter>();
        }
        hotbar = counter.hotbar != null ? counter.hotbar : FindAnyObjectByType<PlayerInventory>();
        counter.InventoryChanged += OnInventoryChanged;

        if (panel != null) panel.SetActive(false);
        if (openOnStart) Open(); else IsOpen = false;
    }

    void OnDestroy()
    {
        if (counter != null) counter.InventoryChanged -= OnInventoryChanged;
        if (IsOpen && pauseGame) Time.timeScale = timeScaleBefore;
        if (IsOpen) AnyOpen = false;
    }

    void Update()
    {
        if (toggleKey != KeyCode.None && GameInput.GetKeyDown(toggleKey))
        {
            if (IsOpen) Close(); else Open();
        }
    }

    // ---------------------------------------------------------------- open / close

    public void Toggle() { if (IsOpen) Close(); else Open(); }

    /// <summary>Closes the inventory and opens the crafting menu (hook this to a button in your own UI).</summary>
    public void OpenCrafting()
    {
        Close();
        BackpackInventoryBridge.CloseIfOpen();
        CraftingMenu menu = FindAnyObjectByType<CraftingMenu>();
        if (menu != null) menu.Open();
    }

    public void Open()
    {
        if (IsOpen) return;
        if (Replaced) return; // the new inventory window handles Tab
        if (!BackpackObject.InventoryAllowed()) return;   // no backpack yet
        IsOpen = true;
        AnyOpen = true;
        if (panel != null) panel.SetActive(true);

        if (unlockCursor)
        {
            cursorBefore = Cursor.lockState;
            cursorVisibleBefore = Cursor.visible;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
        if (pauseGame) { timeScaleBefore = Time.timeScale; Time.timeScale = 0f; }

        Refresh();
        onOpened?.Invoke();
    }

    public void Close()
    {
        if (!IsOpen) return;
        IsOpen = false;
        AnyOpen = false;
        if (panel != null) panel.SetActive(false);

        if (unlockCursor)
        {
            Cursor.lockState = cursorBefore;
            Cursor.visible = cursorVisibleBefore;
        }
        if (pauseGame) Time.timeScale = timeScaleBefore;

        onClosed?.Invoke();
    }

    void OnInventoryChanged()
    {
        if (IsOpen) Refresh();
    }

    // ---------------------------------------------------------------- your UI rows

    /// <summary>Rebuilds the rows of your UI (if List Parent + Row Prefab are set) and calls onRefresh.</summary>
    public void Refresh()
    {
        if (counter == null) return;
        List<string> names = counter.ItemNames;

        if (listParent != null && rowPrefab != null)
        {
            foreach (GameObject r in rows) if (r != null) Destroy(r);
            rows.Clear();
            foreach (string itemName in names)
            {
                GameObject row = Instantiate(rowPrefab, listParent);
                row.name = "Row - " + itemName;
                row.SetActive(true);
                FillRow(row, itemName, counter.GetCount(itemName));
                rows.Add(row);
            }
        }
        if (emptyMessage != null) emptyMessage.SetActive(names.Count == 0);
        onRefresh?.Invoke();
    }

    void FillRow(GameObject row, string itemName, int count)
    {
        var tmps = row.GetComponentsInChildren<TMP_Text>(true);
        var texts = row.GetComponentsInChildren<Text>(true);
        if (tmps.Length >= 2) { tmps[0].text = itemName; tmps[1].text = count.ToString(); }
        else if (tmps.Length == 1) tmps[0].text = string.Format(rowFormat, itemName, count);
        else if (texts.Length >= 2) { texts[0].text = itemName; texts[1].text = count.ToString(); }
        else if (texts.Length == 1) texts[0].text = string.Format(rowFormat, itemName, count);
    }

    // ---------------------------------------------------------------- built-in panel (no setup needed)

    /// <summary>The new inventory window (InventoryUIController) is in the scene: this old one stays out of the way.</summary>
    static bool Replaced => BackpackInventoryBridge.Active
                            || FindAnyObjectByType<InventoryUIController>(FindObjectsInactive.Include) != null;

    void OnGUI()
    {
        if (!IsOpen || panel != null || !useBuiltInPanel || counter == null) return;
        if (Replaced) { Close(); return; }

        if (titleStyle == null)
        {
            titleStyle = new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            rowStyle = new GUIStyle(GUI.skin.label) { fontSize = 15 };
        }

        // Same size on every resolution (designed for 1080p).
        float k = Screen.height / 1080f * builtInScale;
        GUI.matrix = Matrix4x4.Scale(new Vector3(k, k, 1f));
        float sw = Screen.width / k, sh = Screen.height / k;
        Rect box = new Rect((sw - builtInSize.x) * 0.5f, (sh - builtInSize.y) * 0.5f, builtInSize.x, builtInSize.y);
        GUI.color = new Color(0f, 0f, 0f, 0.8f);
        GUI.DrawTexture(box, Texture2D.whiteTexture);
        GUI.color = Color.white;

        GUILayout.BeginArea(new Rect(box.x + 16f, box.y + 12f, box.width - 32f, box.height - 24f));
        GUILayout.Label("INVENTORY", titleStyle);
        GUILayout.Space(8f);

        List<string> names = counter.ItemNames;
        if (names.Count == 0) GUILayout.Label("Nothing yet.", rowStyle);
        foreach (string itemName in names)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(itemName, rowStyle);
            GUILayout.FlexibleSpace();
            GUILayout.Label("x" + counter.GetCount(itemName), rowStyle);
            GUILayout.EndHorizontal();
        }

        if (builtInShowHotbar && hotbar != null)
        {
            GUILayout.Space(12f);
            GUILayout.Label("Hotbar", titleStyle);
            for (int i = 0; i < PlayerInventory.SlotCount; i++)
            {
                string slot = hotbar.GetSlotName(i);
                if (hotbar.IsSlotInHand(i)) slot += "  (in hand)";
                GUILayout.Label($"{i + 1}:  {slot}", rowStyle);
            }
        }

        GUILayout.FlexibleSpace();
        if (GUILayout.Button("Crafting  (B)", GUILayout.Height(34f))) OpenCrafting();
        GUILayout.Space(4f);
        GUILayout.Label($"Press {toggleKey} to close", rowStyle);
        GUILayout.EndArea();
        GUI.matrix = Matrix4x4.identity;
    }
}

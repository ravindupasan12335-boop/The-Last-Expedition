using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// Press B (or the Crafting button in the Tab inventory) to open the crafting / building notebook.
/// Locked until the player picks up the Crafting Book, if the scene has one (see CraftingBookObject).
/// Items (axe, spear...) are crafted in your hands: Craft -> materials are used, a progress bar runs for the
/// recipe's Craft Time, then you get the item. Structures (campfire...) are placed as a blueprint instead.
/// It lists every Build Recipe in Resources/Building/Recipes
/// (plus any in the list below), what each one needs and how many you have. "Build" closes the menu and starts
/// placing that structure's preview (BuildingPlacer). Works with no setup (built-in panel).
/// Created automatically at Play together with the BuildingPlacer.
/// </summary>
public class CraftingMenu : MonoBehaviour
{
    [Header("Key")]
    public KeyCode toggleKey = KeyCode.B;

    [Header("Recipes")]
    [Tooltip("Extra recipes (the ones in Resources/Building/Recipes are added by themselves).")]
    public List<BuildRecipe> recipes = new List<BuildRecipe>();
    [Tooltip("Size of the panel (1 = designed for 1080p).")]
    public float scale = 1f;

    public bool IsOpen { get; private set; }
    public bool IsCrafting => crafting != null;

    BuildRecipe crafting;
    float craftT;
    bool inJournal;   // shown in the Crafting Journal (CraftingJournalBridge) instead of the built-in panel

    /// <summary>Every recipe in the menu (Resources/Building/Recipes + the list above), sorted by name.</summary>
    public IReadOnlyList<BuildRecipe> Recipes { get { if (all.Count == 0) LoadRecipes(); return all; } }
    /// <summary>The recipe being crafted right now (null = none).</summary>
    public BuildRecipe CraftingNow => crafting;

    readonly List<BuildRecipe> all = new List<BuildRecipe>();
    InventoryItemCounter counter;
    BuildingPlacer placer;
    string category;
    Vector2 scroll;
    CursorLockMode cursorBefore;
    bool cursorVisibleBefore;
    GUIStyle title, nameStyle, body, req, button, tab;

    void Start() => LoadRecipes();

    void LoadRecipes()
    {
        all.Clear();
        foreach (BuildRecipe r in recipes) if (r != null && !all.Contains(r)) all.Add(r);
        foreach (BuildRecipe r in Resources.LoadAll<BuildRecipe>("Building/Recipes")) if (!all.Contains(r)) all.Add(r);
        all.Sort((a, b) => string.Compare(a.recipeName, b.recipeName, System.StringComparison.OrdinalIgnoreCase));
    }

    void Update()
    {
        if (toggleKey != KeyCode.None && GameInput.GetKeyDown(toggleKey))
        {
            if (IsOpen) Close(); else Open();
        }
        else if (IsOpen && GameInput.GetKeyDown(KeyCode.Escape)) Close();
    }

    public void Open()
    {
        if (!IsOpen && CraftingBookObject.Locked) { BuildingPlacer.ShowMessage(CraftingBookObject.LockedMessage, 3f); return; }   // crafting book not found yet
        InventoryUIController newInventory = FindAnyObjectByType<InventoryUIController>();
        if (newInventory != null && newInventory.IsOpen) newInventory.SetInventoryOpen(false);
        BackpackInventoryBridge.CloseIfOpen();
        if (IsOpen || InventoryUI.AnyOpen) return;
        if (placer == null) placer = FindAnyObjectByType<BuildingPlacer>();
        if (placer != null && placer.IsPlacing) placer.CancelPlacing();
        IsOpen = true;
        InventoryUI.OtherMenuOpen = true;
        cursorBefore = Cursor.lockState;
        cursorVisibleBefore = Cursor.visible;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        inJournal = CraftingJournalBridge.TryOpen(this);   // the Crafting Journal shows the recipes, if the scene has one
    }

    public void Close()
    {
        if (!IsOpen) return;
        IsOpen = false;
        if (inJournal) { inJournal = false; CraftingJournalBridge.CloseJournal(); }
        InventoryUI.OtherMenuOpen = false;
        Cursor.lockState = cursorBefore == CursorLockMode.None ? CursorLockMode.Locked : cursorBefore;
        Cursor.visible = cursorBefore == CursorLockMode.None ? false : cursorVisibleBefore;
    }

    void OnDisable()
    {
        if (IsOpen) Close();
    }

    /// <summary>Craft (Item) or start placing (Structure) this recipe - the menu's Craft / Build button.</summary>
    public void Build(BuildRecipe r)
    {
        if (r.kind == BuildRecipe.Kind.Item) { StartCrafting(r); return; }
        Close();
        if (placer == null) placer = FindAnyObjectByType<BuildingPlacer>();
        if (placer != null) placer.StartPlacing(r);
    }

    /// <summary>True if the player has every material this recipe needs.</summary>
    public static bool HasAll(BuildRecipe r)
    {
        if (r.requirements == null) return true;
        foreach (BuildRecipe.Requirement q in r.requirements)
            if (q != null && !q.Affordable) return false;
        return true;
    }

    /// <summary>Uses the materials now, then gives the item after the recipe's Craft Time.</summary>
    public void StartCrafting(BuildRecipe r)
    {
        if (r == null) return;
        if (IsCrafting) { BuildingPlacer.ShowMessage($"Already crafting {crafting.recipeName}"); return; }
        if (r.resultPrefab == null) { BuildingPlacer.ShowMessage($"{r.recipeName} has no Result Prefab yet"); return; }
        if (!HasAll(r)) { BuildingPlacer.ShowMessage($"Not enough materials for {r.recipeName}"); return; }

        if (r.requirements != null)
            foreach (BuildRecipe.Requirement q in r.requirements)
                if (q != null)
                {
                    q.Pick(out string use, out int count);   // 5 Stick, or 1 Wood instead
                    for (int i = 0; i < count; i++) GhostSlot.TakeOne(use);
                }

        SurvivalStats.SpendWork(); // crafting is work
        Close();
        StartCoroutine(Craft(r));
    }

    System.Collections.IEnumerator Craft(BuildRecipe r)
    {
        crafting = r;
        craftT = 0f;
        while (craftT < r.craftTime)
        {
            craftT += Time.deltaTime;
            yield return null;
        }
        crafting = null;
        var made = new List<GameObject>();
        for (int i = 0; i < r.resultAmount; i++) made.Add(Give(r.resultPrefab, r.durability));
        CraftFX.Crafted(r); // shavings / grit of what it was made from, and a glint
        yield return null; // picked-up world items are removed at the end of the frame
        bool allTaken = true;
        foreach (GameObject go in made)
            allTaken &= go == null || !go.activeInHierarchy || (go.TryGetComponent(out LiftableObject l) && l.IsHeld);
        string count = r.resultAmount > 1 ? $" x{r.resultAmount}" : "";
        BuildingPlacer.ShowMessage(allTaken ? $"Crafted {r.recipeName}{count}" : $"Crafted {r.recipeName}{count} (on the ground next to you)");
    }

    /// <summary>Spawns the item next to the player and picks it up as if they pressed F on it.</summary>
    static GameObject Give(GameObject prefab, int durability = 0)
    {
        var player = FindAnyObjectByType<Cube_Player_Movement>();
        Transform p = player != null ? player.transform : null;
        Vector3 pos = p != null ? p.position + p.forward * 0.8f + Vector3.up * 1f : Vector3.zero;
        GameObject go = Instantiate(prefab, pos, p != null ? p.rotation : Quaternion.identity);
        go.name = prefab.name;
        if (durability > 0)
        {
            var l = go.GetComponentInChildren<LiftableObject>();
            if (l != null) l.SetDurability(durability);
        }

        IInteractable pick = go.GetComponentInChildren<InventoryItemObject>();
        if (pick == null) pick = go.GetComponentInChildren<RockObject>();
        if (pick == null) pick = go.GetComponentInChildren<IInteractable>();
        if (pick != null && player != null) pick.Interact(player);
        return go;
    }

    void OnGUI()
    {
        if (IsCrafting) DrawCraftingBar();
        if (!IsOpen || inJournal) return;
        if (counter == null) counter = FindAnyObjectByType<InventoryItemCounter>();
        MakeStyles();

        float k = Screen.height / 1080f * scale;
        float w = 620f * k, h = 680f * k;
        Rect panel = new Rect((Screen.width - w) * 0.5f, (Screen.height - h) * 0.5f, w, h);

        // Notebook page.
        Color c = GUI.color;
        GUI.color = new Color(0.93f, 0.88f, 0.74f, 0.97f);
        GUI.DrawTexture(panel, Texture2D.whiteTexture);
        GUI.color = new Color(0.35f, 0.25f, 0.15f, 1f);
        GUI.DrawTexture(new Rect(panel.x, panel.y, 8f * k, panel.height), Texture2D.whiteTexture);
        GUI.color = c;

        GUILayout.BeginArea(new Rect(panel.x + 28f * k, panel.y + 18f * k, panel.width - 46f * k, panel.height - 30f * k));
        GUILayout.Label("Crafting", title);
        GUILayout.Label("Pick something to build. Place its blueprint, then fill each piece with F.", body);
        GUILayout.Space(8f * k);

        if (all.Count == 0)
        {
            GUILayout.Label("No recipes found.\nRun Tools > The Last Expedition > Building > Setup Campfire Building.", body);
        }
        else
        {
            // Category tabs.
            var cats = all.Select(r => string.IsNullOrEmpty(r.category) ? "Other" : r.category).Distinct().ToList();
            if (category == null || !cats.Contains(category)) category = cats[0];
            if (cats.Count > 1)
            {
                GUILayout.BeginHorizontal();
                foreach (string cat in cats)
                    if (GUILayout.Toggle(cat == category, cat, tab, GUILayout.Height(30f * k))) category = cat;
                GUILayout.EndHorizontal();
                GUILayout.Space(6f * k);
            }

            scroll = GUILayout.BeginScrollView(scroll);
            foreach (BuildRecipe r in all)
            {
                string cat = string.IsNullOrEmpty(r.category) ? "Other" : r.category;
                if (cat != category) continue;
                DrawRecipe(r, k);
                GUILayout.Space(10f * k);
            }
            GUILayout.EndScrollView();
        }

        GUILayout.FlexibleSpace();
        GUILayout.BeginHorizontal();
        GUILayout.Label($"{KeyName(toggleKey)} / Esc: close", body);
        GUILayout.FlexibleSpace();
        if (GUILayout.Button("Inventory  (Tab)", tab, GUILayout.Width(170f * k), GUILayout.Height(32f * k)))
        {
            Close();
            InventoryUIController newInventory = FindAnyObjectByType<InventoryUIController>(FindObjectsInactive.Include);
            if (newInventory != null) newInventory.SetInventoryOpen(true);
            else
            {
                InventoryUI inv = FindAnyObjectByType<InventoryUI>();
                if (inv != null) inv.Open();
            }
        }
        GUILayout.EndHorizontal();
        GUILayout.EndArea();
    }

    void DrawRecipe(BuildRecipe r, float k)
    {
        GUILayout.BeginHorizontal(GUI.skin.box);
        if (r.icon != null) GUILayout.Label(r.icon, GUILayout.Width(80f * k), GUILayout.Height(80f * k));
        GUILayout.BeginVertical();
        GUILayout.Label(r.recipeName, nameStyle);
        if (!string.IsNullOrEmpty(r.description)) GUILayout.Label(r.description, body);

        bool hasAll = true;
        if (r.requirements != null)
        {
            foreach (BuildRecipe.Requirement q in r.requirements)
            {
                q.Pick(out string use, out int need);
                int have = GhostSlot.CountAvailable(use);
                bool ok = have >= need;
                hasAll &= ok;
                Color c = GUI.contentColor;
                GUI.contentColor = ok ? new Color(0.1f, 0.45f, 0.1f) : new Color(0.65f, 0.1f, 0.05f);
                GUILayout.Label(q.HasAlternative ? $"  {use}   {have} / {need}   ({q.Label})" : $"  {q.itemName}   {have} / {q.amount}", req);
                GUI.contentColor = c;
            }
        }
        bool item = r.kind == BuildRecipe.Kind.Item;
        if (item) GUILayout.Label(hasAll ? $"Takes {r.craftTime:0.#} s to craft." : "Missing materials.", body);
        else GUILayout.Label(hasAll ? "You have everything." : "You can place the blueprint now and fill it later.", body);
        GUILayout.EndVertical();
        GUI.enabled = !item || (hasAll && !IsCrafting);
        if (GUILayout.Button(item ? "Craft" : "Build", button, GUILayout.Width(110f * k), GUILayout.Height(54f * k))) Build(r);
        GUI.enabled = true;
        GUILayout.EndHorizontal();
    }

    void DrawCraftingBar()
    {
        float k = Screen.height / 1080f * scale;
        float w = 420f * k, h = 26f * k;
        Rect r = new Rect((Screen.width - w) * 0.5f, Screen.height * 0.78f, w, h);
        float t = crafting.craftTime > 0f ? Mathf.Clamp01(craftT / crafting.craftTime) : 1f;
        Color c = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, 0.7f);
        GUI.DrawTexture(r, Texture2D.whiteTexture);
        GUI.color = new Color(0.95f, 0.7f, 0.25f, 0.95f);
        GUI.DrawTexture(new Rect(r.x + 3f, r.y + 3f, (r.width - 6f) * t, r.height - 6f), Texture2D.whiteTexture);
        GUI.color = c;
        MakeStyles();
        var style = new GUIStyle(body) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
        style.normal.textColor = Color.white;
        GUI.Label(r, $"Crafting {crafting.recipeName}...  {Mathf.Max(0f, crafting.craftTime - craftT):0.0}s", style);
    }

    void MakeStyles()
    {
        if (title != null) return;
        Color ink = new Color(0.2f, 0.13f, 0.07f);
        title = new GUIStyle(GUI.skin.label) { fontSize = 34, fontStyle = FontStyle.Bold };
        nameStyle = new GUIStyle(GUI.skin.label) { fontSize = 24, fontStyle = FontStyle.Bold };
        body = new GUIStyle(GUI.skin.label) { fontSize = 16, wordWrap = true };
        req = new GUIStyle(GUI.skin.label) { fontSize = 18, fontStyle = FontStyle.Bold };
        button = new GUIStyle(GUI.skin.button) { fontSize = 20, fontStyle = FontStyle.Bold };
        tab = new GUIStyle(GUI.skin.button) { fontSize = 16 };
        title.normal.textColor = nameStyle.normal.textColor = body.normal.textColor = ink;
        req.normal.textColor = Color.white; // tinted by contentColor
        float k = Screen.height / 1080f * scale;
        foreach (GUIStyle s in new[] { title, nameStyle, body, req, button, tab }) s.fontSize = Mathf.RoundToInt(s.fontSize * k);
    }

    static string KeyName(KeyCode key) => key.ToString();
}

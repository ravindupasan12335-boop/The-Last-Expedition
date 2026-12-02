using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// Press B to open the crafting / building notebook. It lists every Build Recipe in Resources/Building/Recipes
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

    readonly List<BuildRecipe> all = new List<BuildRecipe>();
    InventoryItemCounter counter;
    BuildingPlacer placer;
    string category;
    Vector2 scroll;
    CursorLockMode cursorBefore;
    bool cursorVisibleBefore;
    GUIStyle title, nameStyle, body, req, button, tab;

    void Start()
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
        if (IsOpen || InventoryUI.AnyOpen) return;
        if (placer == null) placer = FindAnyObjectByType<BuildingPlacer>();
        if (placer != null && placer.IsPlacing) placer.CancelPlacing();
        IsOpen = true;
        InventoryUI.OtherMenuOpen = true;
        cursorBefore = Cursor.lockState;
        cursorVisibleBefore = Cursor.visible;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    public void Close()
    {
        if (!IsOpen) return;
        IsOpen = false;
        InventoryUI.OtherMenuOpen = false;
        Cursor.lockState = cursorBefore == CursorLockMode.None ? CursorLockMode.Locked : cursorBefore;
        Cursor.visible = cursorBefore == CursorLockMode.None ? false : cursorVisibleBefore;
    }

    void OnDisable()
    {
        if (IsOpen) Close();
    }

    void Build(BuildRecipe r)
    {
        Close();
        if (placer == null) placer = FindAnyObjectByType<BuildingPlacer>();
        if (placer != null) placer.StartPlacing(r);
    }

    void OnGUI()
    {
        if (!IsOpen) return;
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
        GUILayout.Label($"{KeyName(toggleKey)} / Esc: close", body);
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
                int have = GhostSlot.CountAvailable(q.itemName);
                bool ok = have >= q.amount;
                hasAll &= ok;
                Color c = GUI.contentColor;
                GUI.contentColor = ok ? new Color(0.1f, 0.45f, 0.1f) : new Color(0.65f, 0.1f, 0.05f);
                GUILayout.Label($"  {q.itemName}   {have} / {q.amount}", req);
                GUI.contentColor = c;
            }
        }
        GUILayout.Label(hasAll ? "You have everything." : "You can place the blueprint now and fill it later.", body);
        GUILayout.EndVertical();
        if (GUILayout.Button("Build", button, GUILayout.Width(110f * k), GUILayout.Height(54f * k))) Build(r);
        GUILayout.EndHorizontal();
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

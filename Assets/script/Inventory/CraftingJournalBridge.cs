using System.Collections.Generic;
using UnityEngine;
using JournalItem = LastExpedition.UI.Crafting.CraftingRecipeData;
using JournalIngredient = LastExpedition.UI.Crafting.CraftingIngredient;
using BackpackItem = LastExpedition.UI.Inventory.InventoryItemData;

/// <summary>
/// Shows OUR crafting recipes (Build Recipes, the CraftingMenu's list) in the Crafting Journal
/// (LastExpedition.UI.Crafting.CraftingJournalUIController) instead of the old built-in crafting panel.
/// The journal only displays: B / the inventory's Crafting button open it through CraftingMenu (so the
/// Crafting Book lock still applies), the materials are counted like before (GhostSlot.CountAvailable),
/// and the page's button calls CraftingMenu.Build - Craft for items (materials used, progress bar, item given),
/// Build for structures (the blueprint is placed; you can place it before you have every material).
///
/// Added at Play by NewInventoryUISettings (Assets/Resources/NewInventoryUI) next to the journal.
/// </summary>
[DisallowMultipleComponent]
public class CraftingJournalBridge : MonoBehaviour
{
    public static CraftingJournalBridge Instance { get; private set; }

    /// <summary>Called by CraftingMenu.Open: shows the recipes in the journal. False = no journal (use the old panel).</summary>
    public static bool TryOpen(CraftingMenu menu)
    {
        if (Instance == null || !Instance.isActiveAndEnabled || Instance.journal == null || menu == null) return false;
        Instance.Open(menu);
        return true;
    }

    /// <summary>Called by CraftingMenu.Close.</summary>
    public static void CloseJournal()
    {
        if (Instance != null && Instance.journal != null && Instance.journal.IsOpen) Instance.journal.CloseJournal();
    }

    LastExpedition.UI.Crafting.CraftingJournalUIController journal;
    LastExpedition.UI.Crafting.CraftingRecipeDatabase database;
    CraftingMenu menu;
    InventoryItemCounter counter;
    PlayerInventory hotbar;

    readonly Dictionary<JournalItem, BuildRecipe> pageRecipe = new Dictionary<JournalItem, BuildRecipe>();
    readonly Dictionary<BuildRecipe, JournalItem> pages = new Dictionary<BuildRecipe, JournalItem>();
    readonly Dictionary<BackpackItem, string> materialName = new Dictionary<BackpackItem, string>();
    readonly Dictionary<string, BackpackItem> materials = new Dictionary<string, BackpackItem>();
    readonly Dictionary<Texture2D, Sprite> sprites = new Dictionary<Texture2D, Sprite>();

    void Awake()
    {
        Instance = this;
        journal = GetComponent<LastExpedition.UI.Crafting.CraftingJournalUIController>();
        if (journal == null) { enabled = false; return; }
        journal.useToggleKey = false;            // B opens it through the CraftingMenu
        journal.ownedCountOverride = Owned;
        journal.craftOverride = Craft;
        journal.OpenStateChanged += OnJournalOpenChanged;
        FitJournalText();
        BuildBookmarks();
    }

    // ---------------------------------------------------------------- bookmarks (Weapons / Tools / Buildings)

    /// <summary>The bookmark ribbons on the right edge of the book, top to bottom.</summary>
    public enum Bookmark { Weapons, Tools, Buildings, MissingPages }

    static readonly Color[] RibbonColors =
    {
        new Color(0.62f, 0.16f, 0.13f),   // Weapons: deep red
        new Color(0.20f, 0.38f, 0.48f),   // Tools: faded blue
        new Color(0.34f, 0.44f, 0.20f),   // Buildings: moss green
        new Color(0.62f, 0.47f, 0.22f),   // Missing Pages: old ochre
    };

    Bookmark bookmark = Bookmark.Tools;
    bool bookmarkChosen;
    readonly List<(Bookmark mark, RectTransform rect, UnityEngine.UI.Image image, TMPro.TMP_Text label)> ribbons =
        new List<(Bookmark, RectTransform, UnityEngine.UI.Image, TMPro.TMP_Text)>();
    IReadOnlyList<BuildRecipe> allRecipes;

    /// Which bookmark a recipe is under: anything you place in the world = Buildings, weapons = Weapons, the rest = Tools.
    public static Bookmark BookmarkOf(BuildRecipe r)
    {
        if (r.kind == BuildRecipe.Kind.Structure) return Bookmark.Buildings;
        return Category(r).ToLowerInvariant().Contains("weapon") ? Bookmark.Weapons : Bookmark.Tools;
    }

    /// Cloth ribbons tucked under the book's cover on its right edge; the chosen one sticks out further and is brighter.
    void BuildBookmarks()
    {
        RectTransform book = FindDeep(transform, "Book") as RectTransform;
        if (book == null) { Debug.LogWarning("CraftingJournalBridge: no 'Book' in the journal - no bookmarks."); return; }
        TMPro.TMP_Text fontFrom = FindDeep(transform, "JournalTitle")?.GetComponent<TMPro.TMP_Text>();
        Sprite cloth = RibbonSprite();

        string[] names = { "WEAPONS", "TOOLS", "BUILDINGS", "MISSING PAGES" };
        for (int i = 0; i < names.Length; i++)
        {
            var mark = (Bookmark)i;
            var go = new GameObject("Bookmark_" + mark, typeof(RectTransform), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.Button));
            var rt = (RectTransform)go.transform;
            rt.SetParent(book, false);
            rt.SetSiblingIndex(0);                     // drawn under the cover: only the part past the edge shows
            rt.anchorMin = rt.anchorMax = new Vector2(1f, 0.5f);
            rt.pivot = new Vector2(0f, 0.5f);
            var img = go.GetComponent<UnityEngine.UI.Image>();
            img.sprite = cloth; img.type = UnityEngine.UI.Image.Type.Simple;
            var btn = go.GetComponent<UnityEngine.UI.Button>();
            btn.transition = UnityEngine.UI.Selectable.Transition.None;
            btn.onClick.AddListener(() => ChooseBookmark(mark));

            var labelGo = new GameObject("Label", typeof(RectTransform));
            var lrt = (RectTransform)labelGo.transform;
            lrt.SetParent(rt, false);
            lrt.anchorMin = new Vector2(0f, 0f); lrt.anchorMax = new Vector2(1f, 1f);
            lrt.offsetMin = new Vector2(62f, 0f); lrt.offsetMax = new Vector2(-30f, 0f);   // the visible part, before the notch
            var label = labelGo.AddComponent<TMPro.TextMeshProUGUI>();
            if (fontFrom != null) label.font = fontFrom.font;
            label.text = names[i];
            label.fontSize = 19f; label.characterSpacing = 4f;
            label.enableAutoSizing = true; label.fontSizeMin = 12f; label.fontSizeMax = 19f;
            label.alignment = TMPro.TextAlignmentOptions.Center;
            label.raycastTarget = false;
            label.fontStyle = TMPro.FontStyles.Bold;

            ribbons.Add((mark, rt, img, label));
        }
        PaintBookmarks();
    }

    void PaintBookmarks()
    {
        foreach (var (mark, rt, img, label) in ribbons)
        {
            bool on = mark == bookmark;
            int i = (int)mark;
            float stick = on ? 170f : 138f;          // how far past the book's edge
            rt.sizeDelta = new Vector2(60f + stick, on ? 58f : 52f);
            rt.anchoredPosition = new Vector2(-60f, 330f - i * 70f);   // the lowest stays above the > arrow
            Color c = RibbonColors[i];
            img.color = on ? c : Color.Lerp(c, new Color(0.25f, 0.2f, 0.15f), 0.45f);
            label.color = on ? new Color(0.98f, 0.93f, 0.80f) : new Color(0.85f, 0.78f, 0.64f, 0.85f);
            label.fontSizeMax = on ? 20f : 17f;
        }
    }

    void ChooseBookmark(Bookmark mark)
    {
        UIAudio.PageFlip(); // flipping to the bookmark
        bookmark = mark;
        bookmarkChosen = true;
        PaintBookmarks();
        if (allRecipes != null) journal.SetRecipeDatabase(BuildDatabase(allRecipes), firstPage: true);
        NoteLayout(bookmark == Bookmark.MissingPages);
    }

    /// A strip of woven cloth with a V-notch at its right end and a stitched hem (white: tinted per bookmark).
    static Sprite RibbonSprite()
    {
        const int W = 256, H = 64, Notch = 26;
        var tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Bookmark_Ribbon" };
        var rnd = new System.Random(3);
        var px = new Color32[W * H];
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float fy = (y + 0.5f) / H;
                // the notch: a V cut into the right end
                float cut = W - Notch + Mathf.Abs(fy - 0.5f) * 2f * Notch;
                float a = Mathf.Clamp01(cut - x);           // soft 1-pixel edge
                float edge = Mathf.Min(y, H - 1 - y);
                a *= Mathf.Clamp01(edge + 0.5f);
                // cloth: rounded across (folded edges darker), fine weave, a little noise
                float shade = 0.78f + 0.22f * Mathf.Sin(fy * Mathf.PI);
                shade *= 0.94f + 0.06f * ((x + y) % 3 == 0 ? 1f : 0f) + 0.04f * (y % 2);
                shade += ((float)rnd.NextDouble() - 0.5f) * 0.05f;
                // stitched hem: light dashes 6 px from the top and bottom
                bool stitch = (edge == 6) && (x / 6) % 2 == 0 && x < cut - 8;
                float v = stitch ? 1.25f : shade;
                byte g = (byte)Mathf.Clamp(v * 230f, 0f, 255f);
                px[y * W + x] = new Color32(g, g, g, (byte)(a * 255f));
            }
        tex.SetPixels32(px);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, W, H), new Vector2(0.5f, 0.5f), 100f);
    }

    static Transform FindDeep(Transform t, string name)
    {
        if (t.name == name) return t;
        foreach (Transform c in t) { Transform f = FindDeep(c, name); if (f != null) return f; }
        return null;
    }

    /// <summary>Journal text sizes (the prefab's were 19 / 20 / 15 / 16 / 14 / 24 / 19).</summary>
    static readonly Dictionary<string, float> BiggerText = new Dictionary<string, float>
    {
        ["Description"] = 23f, ["Name"] = 23f, ["Required"] = 23f, ["Owned"] = 18f,
        ["MaterialsLabel"] = 19f, ["ResultAmount"] = 17f, ["EmptyText"] = 27f, ["Feedback"] = 22f,
    };

    /// <summary>Extra room for the bigger description: it grows down and the materials list moves down with it
    /// (there is free space above the craft button, even with 4 material rows).</summary>
    const float DescriptionGrow = 100f;

    void GrowDescriptionBoxes()
    {
        foreach (RectTransform content in GetComponentsInChildren<RectTransform>(true))
        {
            if (content.name != "Content" || content.Find("Description") == null || content.Find("IngredientRows") == null) continue;
            foreach (RectTransform child in content)
            {
                if (child.name == "Description")
                {
                    child.sizeDelta += new Vector2(0f, DescriptionGrow);
                    child.anchoredPosition -= new Vector2(0f, DescriptionGrow * (1f - child.pivot.y));   // keep its top where it is
                }
                else if (child.name == "Divider" || child.name == "DividerDiamond" || child.name == "MaterialsLabel" || child.name == "IngredientRows")
                    child.anchoredPosition -= new Vector2(0f, DescriptionGrow);
            }
        }
    }

    /// <summary>Our recipe texts can be longer than the journal's: they shrink to fit. The close key is B here.</summary>
    void FitJournalText()
    {
        GrowDescriptionBoxes();
        foreach (TMPro.TMP_Text text in GetComponentsInChildren<TMPro.TMP_Text>(true))
        {
            // the page text was too small to read: a little bigger (the item title already is big), times the
            // Journal Text Size setting
            if (BiggerText.TryGetValue(text.name, out float size)) baseSizes[text] = size;
            if (text.name == "Description")
            {
                text.enableAutoSizing = true;
                text.overflowMode = TMPro.TextOverflowModes.Ellipsis;
            }
            else if (text.text.Contains("[C]"))
            {
                text.text = text.text.Replace("[C]", "[B]");
            }
        }
        ApplyTextSize();
        TextSizeSettings.Changed += ApplyTextSize;
    }

    readonly Dictionary<TMPro.TMP_Text, float> baseSizes = new Dictionary<TMPro.TMP_Text, float>();

    /// <summary>Settings > Gameplay > Journal Text Size (80% - 150%).</summary>
    void ApplyTextSize()
    {
        float s = TextSizeSettings.Journal;
        foreach (var kv in baseSizes)
        {
            TMPro.TMP_Text t = kv.Key;
            if (t == null) continue;
            float size = kv.Value * s;
            t.fontSize = size;
            if (t.name == "Description") { t.fontSizeMax = size; t.fontSizeMin = Mathf.Min(size, 16f * s); }
        }
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        TextSizeSettings.Changed -= ApplyTextSize;
        if (journal != null) journal.OpenStateChanged -= OnJournalOpenChanged;
        Unhook();
    }

    void Open(CraftingMenu m)
    {
        menu = m;
        allRecipes = m.Recipes;
        // first time: open at the first bookmark that has something in it
        if (!bookmarkChosen)
            foreach (Bookmark b in System.Enum.GetValues(typeof(Bookmark)))
            {
                bool any = false;
                foreach (BuildRecipe r in allRecipes) if (r != null && BookmarkOf(r) == b) { any = true; break; }
                if (any) { bookmark = b; break; }
            }
        PaintBookmarks();
        journal.SetRecipeDatabase(BuildDatabase(allRecipes));
        NoteLayout(bookmark == Bookmark.MissingPages);
        Hook();
        journal.OpenJournal();
    }

    void OnJournalOpenChanged(bool open)
    {
        // Esc / Tab / clicking beside the book closes the journal: close the crafting menu with it.
        if (!open && menu != null && menu.IsOpen) menu.Close();
    }

    // ---------------------------------------------------------------- keeping the owned amounts up to date

    void Hook()
    {
        if (counter == null)
        {
            counter = FindAnyObjectByType<InventoryItemCounter>();
            if (counter != null) counter.InventoryChanged += RefreshIfOpen;
        }
        if (hotbar == null)
        {
            hotbar = counter != null && counter.hotbar != null ? counter.hotbar : FindAnyObjectByType<PlayerInventory>();
            if (hotbar != null) hotbar.Changed += RefreshIfOpen;
        }
    }

    void Unhook()
    {
        if (counter != null) counter.InventoryChanged -= RefreshIfOpen;
        if (hotbar != null) hotbar.Changed -= RefreshIfOpen;
    }

    void RefreshIfOpen()
    {
        if (journal != null && journal.IsOpen) journal.Refresh();
    }

    // ---------------------------------------------------------------- recipes -> journal pages

    LastExpedition.UI.Crafting.CraftingRecipeDatabase BuildDatabase(IReadOnlyList<BuildRecipe> recipes)
    {
        if (database == null) database = ScriptableObject.CreateInstance<LastExpedition.UI.Crafting.CraftingRecipeDatabase>();

        // Grouped by tab (Fire, Shelter, Tools...), then by name.
        var sorted = new List<BuildRecipe>();
        bool filter = ribbons.Count > 0;   // no bookmarks (no Book found) = every recipe
        if (recipes != null) foreach (BuildRecipe r in recipes) if (r != null && (!filter || BookmarkOf(r) == bookmark)) sorted.Add(r);
        sorted.Sort((a, b) =>
        {
            int c = string.Compare(Category(a), Category(b), System.StringComparison.OrdinalIgnoreCase);
            return c != 0 ? c : string.Compare(a.recipeName, b.recipeName, System.StringComparison.OrdinalIgnoreCase);
        });

        var list = new List<JournalItem>();
        if (filter && bookmark == Bookmark.MissingPages)
            foreach (StoryItem s in StoryItem.JournalPages()) list.Add(NotePage(s));
        else
            foreach (BuildRecipe r in sorted) list.Add(Page(r));
        database.SetRecipes(list);
        return database;
    }

    static string Category(BuildRecipe r) => string.IsNullOrEmpty(r.category) ? "Other" : r.category;

    JournalItem Page(BuildRecipe r)
    {
        if (!pages.TryGetValue(r, out JournalItem page) || page == null)
        {
            page = ScriptableObject.CreateInstance<JournalItem>();
            pages[r] = page;
            pageRecipe[page] = r;
        }

        bool item = r.kind == BuildRecipe.Kind.Item;
        string text = $"<b>{Category(r).ToUpperInvariant()}</b>";
        if (!string.IsNullOrWhiteSpace(r.description)) text += "\n" + r.description.Trim();
        if (item) text += $"  <i>({r.craftTime:0.#} s to craft)</i>";

        InventoryItemData data = InventoryItemData.Find(r.recipeName);
        if (data == null && r.resultPrefab != null)   // recipe named differently from what it makes (Fish Stick -> Raw Fish Stick)
        {
            LiftableObject made = r.resultPrefab.GetComponentInChildren<LiftableObject>(true);
            if (made != null && !string.IsNullOrWhiteSpace(made.objectName)) data = InventoryItemData.Find(made.objectName);
        }
        Sprite icon = r.icon != null ? SpriteOf(r.icon) : data != null && data.BookIcon != null ? data.BookIcon : NewInventoryUISettings.MaterialIconFor(r.recipeName);
        BackpackItem result = BackpackItem.CreateRuntime("recipe:" + r.name, r.recipeName, icon, text);

        var ingredients = new List<JournalIngredient>();
        if (r.requirements != null)
            foreach (BuildRecipe.Requirement q in r.requirements)
                if (q != null && !string.IsNullOrWhiteSpace(q.itemName))
                {
                    q.Pick(out string use, out int need);   // shows the way you can pay now (5 Stick or 1 Wood)
                    ingredients.Add(new JournalIngredient(Material(use), need));
                    if (q.HasAlternative) text += $"\n<i>{q.Label}</i>";
                }

        page.Configure(r.name, result, item ? r.resultAmount : 1, text, icon, ingredients);
        page.SetAction(item ? "CRAFT" : "BUILD", !item);   // structures: the blueprint can be placed before you have everything
        return page;
    }

    // ---------------------------------------------------------------- MISSING PAGES (found notes)

    readonly Dictionary<JournalItem, StoryItem> pageNote = new Dictionary<JournalItem, StoryItem>();
    readonly Dictionary<StoryItem, JournalItem> notePages = new Dictionary<StoryItem, JournalItem>();

    /// One found note = one page: its title, its picture and its text; READ opens it to read it whole.
    JournalItem NotePage(StoryItem s)
    {
        if (!notePages.TryGetValue(s, out JournalItem page) || page == null)
        {
            page = ScriptableObject.CreateInstance<JournalItem>();
            notePages[s] = page;
            pageNote[page] = s;
        }
        string text = string.IsNullOrWhiteSpace(s.description) ? "" : s.description.Trim();   // just the story
        Sprite icon = s.Icon != null ? s.Icon : StoryItemInspector.GetIcon(s);
        if (icon == null) icon = PageSprite();
        BackpackItem result = BackpackItem.CreateRuntime("note:" + s.Title, s.Title, icon, text);
        page.Configure("note:" + s.Title, result, 1, text, icon, new List<JournalIngredient>());
        page.SetAction("READ", true);
        return page;
    }

    static Sprite pageSprite;
    /// A small torn page with lines of writing (when the note has no picture).
    static Sprite PageSprite()
    {
        if (pageSprite != null) return pageSprite;
        const int N = 96;
        var tex = new Texture2D(N, N, TextureFormat.RGBA32, false) { name = "MissingPage_Icon" };
        var rnd = new System.Random(11);
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                bool inside = x > 18 && x < 78 && y > 8 && y < 88 - (x % 7 == 0 ? 2 : 0);
                if (!inside) { tex.SetPixel(x, y, new Color(0, 0, 0, 0)); continue; }
                float n = ((float)rnd.NextDouble() - 0.5f) * 0.05f;
                Color c = new Color(0.86f + n, 0.78f + n, 0.60f + n);
                if (y < 78 && y > 16 && (y - 16) % 9 < 2 && x > 24 && x < 72 - ((y / 9) % 3) * 6) c = new Color(0.30f, 0.24f, 0.18f);   // writing
                if (x < 21 || x > 75 || y < 11 || y > 85) c *= 0.85f;   // darker edge
                c.a = 1f;
                tex.SetPixel(x, y, c);
            }
        tex.Apply();
        return pageSprite = Sprite.Create(tex, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f), 100f);
    }

    // Note pages have no materials and no picture: hide those and let the story use the page from just under the
    // title down to the button.
    readonly Dictionary<RectTransform, (Vector2 pos, Vector2 size)> descriptionRects = new Dictionary<RectTransform, (Vector2, Vector2)>();
    readonly List<GameObject> materialParts = new List<GameObject>();
    bool notesLaidOut;
    readonly Dictionary<TMPro.TMP_Text, TMPro.TextAlignmentOptions> descriptionAlign = new Dictionary<TMPro.TMP_Text, TMPro.TextAlignmentOptions>();

    void NoteLayout(bool notes)
    {
        if (notes == notesLaidOut && (notes || descriptionRects.Count == 0)) return;
        if (descriptionRects.Count == 0) FindNoteLayoutParts();
        foreach (GameObject g in materialParts) if (g != null) g.SetActive(!notes);
        foreach (var kv in descriptionRects)
        {
            RectTransform d = kv.Key;
            d.anchoredPosition = kv.Value.pos;
            d.sizeDelta = kv.Value.size;
            if (d.TryGetComponent(out TMPro.TMP_Text dt))
            {
                if (!descriptionAlign.ContainsKey(dt)) descriptionAlign[dt] = dt.alignment;
                dt.alignment = notes ? TMPro.TextAlignmentOptions.Top : descriptionAlign[dt];   // the story starts at the top
            }
            if (!notes) continue;
            // grow upwards to just under the title (the picture is hidden)
            RectTransform title = FindDeep(d.parent, "ItemName") as RectTransform;
            if (title != null)
            {
                var tc = new Vector3[4]; title.GetWorldCorners(tc);
                var top = new Vector3[4]; d.GetWorldCorners(top);
                float s = Mathf.Max(0.0001f, d.lossyScale.y);
                float up = (tc[0].y - top[1].y) / s - 18f;
                if (up > 0f)
                {
                    d.sizeDelta += new Vector2(0f, up);
                    d.anchoredPosition += new Vector2(0f, up * d.pivot.y);
                }
            }
            // grow downwards to just above the button (keeps its top where it is)
            RectTransform button = FindDeep(d.parent, "CraftButton") as RectTransform;
            if (button == null) continue;
            var dc = new Vector3[4]; d.GetWorldCorners(dc);
            var bc = new Vector3[4]; button.GetWorldCorners(bc);
            float scale = Mathf.Max(0.0001f, d.lossyScale.y);
            float extra = (dc[0].y - bc[1].y) / scale - 24f;
            if (extra <= 0f) continue;
            d.sizeDelta += new Vector2(0f, extra);
            d.anchoredPosition -= new Vector2(0f, extra * (1f - d.pivot.y));
        }
        notesLaidOut = notes;
    }

    void FindNoteLayoutParts()
    {
        foreach (var page in GetComponentsInChildren<LastExpedition.UI.Crafting.CraftingPageUI>(true))
        {
            Transform content = page.ContentRect != null ? page.ContentRect : FindDeep(page.transform, "Content");
            RectTransform desc = content != null ? FindDeep(content, "Description") as RectTransform : null;
            if (desc == null) continue;
            descriptionRects[desc] = (desc.anchoredPosition, desc.sizeDelta);
            // the round picture frame (holds ItemIcon)
            Transform iconFrame = FindDeep(content, "IconFrame");
            if (iconFrame == null) { Transform icon = FindDeep(content, "ItemIcon"); if (icon != null) iconFrame = icon.parent != content ? icon.parent : icon; }
            if (iconFrame != null) materialParts.Add(iconFrame.gameObject);
            var dc = new Vector3[4]; desc.GetWorldCorners(dc);
            foreach (Transform child in content)
            {
                string n = child.name;
                bool materialsPart = n == "MaterialsLabel" || n == "IngredientRows" ||
                                     ((n == "Separator" || n == "Divider" || n == "DividerDiamond") && child.position.y < dc[0].y);
                if (materialsPart) materialParts.Add(child.gameObject);
            }
        }
    }

    BackpackItem Material(string itemName)
    {
        string key = itemName.Trim();
        if (!materials.TryGetValue(key, out BackpackItem m) || m == null)
        {
            InventoryItemData data = InventoryItemData.Find(key);
            Sprite icon = data != null && data.BookIcon != null ? data.BookIcon : NewInventoryUISettings.MaterialIconFor(key);
            m = BackpackItem.CreateRuntime("material:" + key, data != null ? data.itemName : key, icon, data != null ? data.description : "");
            materials[key] = m;
            materialName[m] = key;
        }
        return m;
    }

    Sprite SpriteOf(Texture2D tex)
    {
        if (!sprites.TryGetValue(tex, out Sprite s) || s == null)
        {
            s = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
            sprites[tex] = s;
        }
        return s;
    }

    // ---------------------------------------------------------------- counting and crafting (our rules)

    int Owned(BackpackItem material)
    {
        if (material == null) return 0;
        string n = materialName.TryGetValue(material, out string name) ? name : material.ItemName;
        return GhostSlot.CountAvailable(n);
    }

    void Craft(JournalItem page)
    {
        if (page != null && pageNote.TryGetValue(page, out StoryItem note) && note != null)
        {
            // READ: put the book away and open the page in the reading / inspect view
            if (menu != null && menu.IsOpen) menu.Close(); else journal.CloseJournal();
            StoryItemInspector.OpenFromJournal(note);   // B / Esc on the page comes back here
            return;
        }
        if (page == null || menu == null || !pageRecipe.TryGetValue(page, out BuildRecipe r) || r == null) return;

        if (r.kind == BuildRecipe.Kind.Item)
        {
            // The same checks as CraftingMenu.StartCrafting, shown on the journal page instead of behind it.
            if (menu.IsCrafting) { journal.ShowMessage($"Already crafting {menu.CraftingNow.recipeName}", true); return; }
            if (r.resultPrefab == null) { journal.ShowMessage($"{r.recipeName} has no Result Prefab yet", true); return; }
            if (!CraftingMenu.HasAll(r)) { journal.ShowMessage($"Not enough materials for {r.recipeName}", true); return; }
        }
        menu.Build(r);   // Item: craft (closes the journal, progress bar). Structure: close and place the blueprint.
    }
}

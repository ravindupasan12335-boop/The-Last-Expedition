using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Imports the painted item pictures (G:/Gmora-game Assets/ui icons) as inventory icons and makes a pencil-sketch
/// copy of each for the crafting book. The dark background is cut out of both.
/// Add a line to Map to give another item a picture, then run the menu again.
/// </summary>
public static class ItemIconsSetup
{
    const string Source = "G:/Gmora-game Assets/ui icons";
    const string IconDir = "Assets/UI/Inventory/Sprites/Icons/Items";
    const string SketchDir = "Assets/UI/Inventory/Sprites/Icons/Sketches";
    const int Size = 256;

    // item name -> start of the picture's file name
    static readonly Dictionary<string, string> Map = new Dictionary<string, string>
    {
        { "9V Battery", "9V_battery" }, { "Banana Leaf", "Banana_leaves" }, { "Bandage", "Bandage_and_splint" },
        { "Milk", "Blue_and_white_milk" }, { "Fresh Coconut", "Brown_coconut" }, { "Palm Leaf", "Coconut_palm_frond" },
        { "Rope", "Coiled_hemp_rope" }, { "Cherry", "Dark_red_cherries" }, { "Video Camera", "Digital_camcorder" },
        { "Duct Tape", "Grey_duct_tape" }, { "Herb", "Herb_leaves" }, { "Pipe Wrench", "Iron_pipe_wrench" },
        { "Wrench", "Iron_pipe_wrench" }, { "Spanner", "Wrench_angled_diagonally" }, { "Canteen", "Military_canteen" },
        { "Splint", "Orange_medical_splint" }, { "Medical Supplies", "Prescription_pill_bottle" },
        { "Spear", "Primitive_wooden_hunting_spear" }, { "Raw Meat", "Raw_red_meat" }, { "Ham", "Raw_red_meat" },
        { "Fresh Fish", "Raw_river_fish_icon_48ed" }, { "Canned Food", "Red_and_white_food_tin" },
        { "Fire Axe", "Red_fire_axe" }, { "Fried Fish", "Roasted_fish" }, { "Raw Fish Stick", "Roasted_fish" },
        { "Raw Meat Stick", "Roasted_meat_on_wooden_stick" }, { "Bolt", "Steel_bolt" }, { "Hammer", "Steel_claw_hammer" },
        { "Axe", "Stone_axe" }, { "Rock", "Survival_rock" }, { "Stone", "Survival_rock" },
        { "Flashlight", "Tactical_flashlight" }, { "Bamboo", "Three_bamboo_poles" }, { "Apricot", "Tropical_mango_inventory" },
        { "Fiber", "Twisted_plant_fiber" }, { "Wood", "Two_chopped_hardwood_logs" }, { "Food", "Wild_forest_apple" },
        { "Torch", "Wooden_survival_torch" }, { "Stick", "Wooden_twigs" }, { "Machete", "Worn_steel_survival_machete" },
        { "Cooked Meat", "cooked_meat" }, { "Fried Ham", "cooked_meat" },
        { "Cylinder", "Grey_duct_tape" }, { "Cable", "Coiled_electrical_wire" }, { "Screwdriver", "Screwdriver_inventory" },
        { "sm_fire_axe", "Red_fire_axe" },
        { "Power Cable", "Coiled_electrical_wire" }, { "Gasoline", "Metal_jerry_can_gasoline" }, { "Radio Battery", "Military_radio_battery" }, { "Fuse", "Glass_cartridge_fuse" },
        { "Walkie Talkie", "Military_walkie_talkie" },
        { "Lighter", "Gemini_Generated_Image_pw8b" }, { "Nut", "Metallic_silver_hex_nut" }, { "Memory Chip", "Memory_card_chip" },
        { "Gold Coins", "Ancient_gold_temple_coin" },
    };

    [MenuItem("Tools/The Last Expedition/Import Item Icons + Sketches")]
    public static void Run()
    {
        if (!Directory.Exists(Source)) { Debug.LogError("ItemIconsSetup: missing folder " + Source); return; }
        Directory.CreateDirectory(IconDir); Directory.CreateDirectory(SketchDir);
        string[] files = System.Array.FindAll(Directory.GetFiles(Source), f => f.EndsWith(".jpg", System.StringComparison.OrdinalIgnoreCase) || f.EndsWith(".jpeg", System.StringComparison.OrdinalIgnoreCase) || f.EndsWith(".png", System.StringComparison.OrdinalIgnoreCase));

        var made = new Dictionary<string, (string icon, string sketch)>();
        foreach (string f in files)
        {
            string name = Clean(Path.GetFileNameWithoutExtension(f));
            var src = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            src.LoadImage(File.ReadAllBytes(f));
            Color[] px = Shrink(src, Size);
            Object.DestroyImmediate(src);
            string ip = $"{IconDir}/{name}.png", sp = $"{SketchDir}/{name}_Sketch.png";
            WritePng(ip, CutOut(px));
            WritePng(sp, Sketch(px));
            made[Path.GetFileNameWithoutExtension(f)] = (ip, sp);
        }
        AssetDatabase.Refresh();
        foreach (var v in made.Values) { MakeSprite(v.icon); MakeSprite(v.sketch); }

        var log = new List<string>();
        foreach (var kv in Map)
        {
            string key = null;
            foreach (string k in made.Keys) if (k.StartsWith(kv.Value)) { key = k; break; }
            if (key == null) { log.Add("no picture for " + kv.Key); continue; }
            string path = $"Assets/Resources/Items/{kv.Key}.asset";
            var data = AssetDatabase.LoadAssetAtPath<InventoryItemData>(path);
            if (data == null)
            {
                data = ScriptableObject.CreateInstance<InventoryItemData>();
                data.itemName = kv.Key; data.description = "";
                AssetDatabase.CreateAsset(data, path);
            }
            data.icon = AssetDatabase.LoadAssetAtPath<Sprite>(made[key].icon);
            data.sketch = AssetDatabase.LoadAssetAtPath<Sprite>(made[key].sketch);
            EditorUtility.SetDirty(data);
            log.Add(kv.Key + " <- " + key);
        }
        AssetDatabase.SaveAssets();
        Debug.Log($"ItemIconsSetup: {made.Count} pictures, {Map.Count} items\n" + string.Join("\n", log));
    }

    static string Clean(string n)
    {
        int cut = n.LastIndexOf('_');
        return cut > 0 && n.Length - cut == 9 ? n.Substring(0, cut) + n.Substring(cut, 5) : n;   // keep 4 hash chars so twins stay apart
    }

    internal static Color[] Shrink(Texture2D t, int n)
    {
        Color32[] s = t.GetPixels32(); int w = t.width, h = t.height;
        var o = new Color[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                int x0 = x * w / n, x1 = Mathf.Max(x0 + 1, (x + 1) * w / n), y0 = y * h / n, y1 = Mathf.Max(y0 + 1, (y + 1) * h / n);
                Color c = Color.clear; int k = 0;
                for (int yy = y0; yy < y1; yy++) for (int xx = x0; xx < x1; xx++) { c += (Color)s[yy * w + xx]; k++; }
                o[y * n + x] = c / k;
            }
        return o;
    }

    static Color Background(Color[] p)
    {
        int n = Size, m = 6; Color c = Color.clear; int k = 0;
        foreach (var (cx, cy) in new[] { (0, 0), (n - m, 0), (0, n - m), (n - m, n - m) })
            for (int y = cy; y < cy + m; y++) for (int x = cx; x < cx + m; x++) { c += p[y * n + x]; k++; }
        return c / k;
    }

    static float[] Mask(Color[] p, Color bg)
    {
        var a = new float[p.Length];
        for (int i = 0; i < p.Length; i++)
        {
            Color d = p[i] - bg;
            float dist = Mathf.Sqrt(d.r * d.r + d.g * d.g + d.b * d.b);
            a[i] = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.05f, 0.13f, dist));
        }
        return a;
    }

    internal static Color[] CutOut(Color[] p)
    {
        Color bg = Background(p); float[] a = Mask(p, bg);
        var o = new Color[p.Length];
        for (int i = 0; i < p.Length; i++)
        {
            float al = a[i];
            Color c = al > 0.02f ? (p[i] - bg * (1f - al)) / al : p[i];   // take the dark edge fringe back out
            o[i] = new Color(Mathf.Clamp01(c.r), Mathf.Clamp01(c.g), Mathf.Clamp01(c.b), al);
        }
        return o;
    }

    /// <summary>Graphite lines with see-through paper: outline + pencil dodge shading + light hatching.</summary>
    internal static Color[] Sketch(Color[] p)
    {
        int n = Size; Color bg = Background(p); float[] a = Mask(p, bg);
        var lum = new float[p.Length];
        for (int i = 0; i < p.Length; i++)
        {
            float l = p[i].r * 0.3f + p[i].g * 0.59f + p[i].b * 0.11f;
            lum[i] = Mathf.Lerp(1f, Mathf.Clamp01(0.25f + l * 1.3f), a[i]);   // background = white paper
        }
        float[] blur = Blur(Invert(lum), 4);
        var o = new Color[p.Length];
        var ink = new Color(0.17f, 0.15f, 0.13f);
        var rnd = new System.Random(7);
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                int i = y * n + x;
                float dodge = Mathf.Clamp01(lum[i] / Mathf.Max(0.02f, 1f - blur[i]));
                float pencil = Mathf.Pow(1f - dodge, 0.8f) * 1.6f;
                float edge = Mathf.Clamp01(Sobel(a, x, y, n) * 1.6f);
                float shade = (1f - lum[i]) * a[i];
                float hatch = ((x + y) % 5 == 0 ? 1f : 0f) * Mathf.InverseLerp(0.25f, 0.6f, shade) * 0.45f
                            + ((x - y + 1000) % 7 == 0 ? 1f : 0f) * Mathf.InverseLerp(0.45f, 0.75f, shade) * 0.35f;
                float d = Mathf.Max(pencil, edge * 0.85f, hatch);
                d *= 0.8f + 0.2f * (float)rnd.NextDouble();   // pencil grain
                o[i] = new Color(ink.r, ink.g, ink.b, Mathf.Clamp01(d));
            }
        return o;
    }

    static float[] Invert(float[] v) { var o = new float[v.Length]; for (int i = 0; i < v.Length; i++) o[i] = 1f - v[i]; return o; }

    static float[] Blur(float[] v, int r)
    {
        int n = Size; var t = new float[v.Length]; var o = new float[v.Length];
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
        { float s = 0; int k = 0; for (int d = -r; d <= r; d++) { int xx = x + d; if (xx < 0 || xx >= n) continue; s += v[y * n + xx]; k++; } t[y * n + x] = s / k; }
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
        { float s = 0; int k = 0; for (int d = -r; d <= r; d++) { int yy = y + d; if (yy < 0 || yy >= n) continue; s += t[yy * n + x]; k++; } o[y * n + x] = s / k; }
        return o;
    }

    static float Sobel(float[] a, int x, int y, int n)
    {
        float A(int xx, int yy) => a[Mathf.Clamp(yy, 0, n - 1) * n + Mathf.Clamp(xx, 0, n - 1)];
        float gx = -A(x - 1, y - 1) - 2 * A(x - 1, y) - A(x - 1, y + 1) + A(x + 1, y - 1) + 2 * A(x + 1, y) + A(x + 1, y + 1);
        float gy = -A(x - 1, y - 1) - 2 * A(x, y - 1) - A(x + 1, y - 1) + A(x - 1, y + 1) + 2 * A(x, y + 1) + A(x + 1, y + 1);
        return Mathf.Sqrt(gx * gx + gy * gy);
    }

    internal static void WritePng(string path, Color[] px)
    {
        var t = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
        t.SetPixels(px); t.Apply();
        File.WriteAllBytes(path, t.EncodeToPNG());
        Object.DestroyImmediate(t);
    }

    internal static void MakeSprite(string path)
    {
        var imp = AssetImporter.GetAtPath(path) as TextureImporter;
        if (imp == null) return;
        imp.textureType = TextureImporterType.Sprite;
        imp.spriteImportMode = SpriteImportMode.Single;
        imp.alphaIsTransparency = true;
        imp.mipmapEnabled = false;
        imp.SaveAndReimport();
    }

    const string BuildSketchDir = "Assets/UI/Inventory/Sprites/Icons/Sketches/Buildings";

    /// <summary>Renders each building recipe's model and turns it into a pencil sketch for the crafting book.</summary>
    [MenuItem("Tools/The Last Expedition/Make Building Sketches")]
    public static void BuildingSketches()
    {
        Directory.CreateDirectory(BuildSketchDir);
        var log = new List<string>();
        var done = new List<(BuildRecipe r, string path)>();
        foreach (string guid in AssetDatabase.FindAssets("t:BuildRecipe", new[] { "Assets/Resources/Building/Recipes" }))
        {
            var r = AssetDatabase.LoadAssetAtPath<BuildRecipe>(AssetDatabase.GUIDToAssetPath(guid));
            if (r == null || r.kind != BuildRecipe.Kind.Structure) continue;
            if (r.icon != null && r.icon.name.EndsWith("_Art_Sketch")) { log.Add(r.name + " keeps its painted sketch (BedSetup)"); continue; }
            GameObject prefab = r.finalPrefab != null ? r.finalPrefab : r.previewPrefab != null ? r.previewPrefab : r.ghostPrefab;
            if (prefab == null) { log.Add("no model for " + r.name); continue; }
            Color[] px = null;
            foreach (GameObject candidate in new[] { prefab, r.previewPrefab, r.ghostPrefab })   // a blank render (e.g. a frame not loaded yet): try the next model
            {
                if (candidate == null) continue;
                Texture2D shot = Render(candidate);
                if (shot == null) continue;
                Color[] got = Shrink(shot, Size);
                Object.DestroyImmediate(shot);
                if (Visible(got)) { px = got; break; }
            }
            if (px == null) { log.Add("nothing visible in " + prefab.name); continue; }
            Color key = Background(px);
            for (int i = 0; i < px.Length; i++) { Color d = px[i] - key; if (d.r * d.r + d.g * d.g + d.b * d.b > 0.02f) px[i] = new Color(px[i].r * 0.5f, px[i].g * 0.5f, px[i].b * 0.5f, 1f); }   // the preview light is bright: darken so the pencil shading shows
            string path = $"{BuildSketchDir}/{r.name}_Sketch.png";
            WritePng(path, Sketch(px));
            done.Add((r, path));
        }
        AssetDatabase.Refresh();
        foreach (var (r, path) in done)
        {
            MakeSprite(path);
            r.icon = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            EditorUtility.SetDirty(r);
            log.Add(r.name + " <- " + Path.GetFileName(path));
        }
        AssetDatabase.SaveAssets();
        Debug.Log("ItemIconsSetup: building sketches\n" + string.Join("\n", log));
    }

    static bool Visible(Color[] px)
    {
        Color key = Background(px); int n = 0;
        foreach (Color c in px) { Color d = c - key; if (d.r * d.r + d.g * d.g + d.b * d.b > 0.02f) n++; }
        return n > px.Length / 200;
    }

    static Texture2D Render(GameObject prefab)
    {
        var pru = new PreviewRenderUtility();
        try
        {
            GameObject go = pru.InstantiatePrefabInScene(prefab);
            var rends = go.GetComponentsInChildren<Renderer>();
            if (rends.Length == 0) return null;
            Bounds b = default; bool any = false;
            foreach (Renderer rd in rends)
            {
                if (rd is ParticleSystemRenderer || rd is TrailRenderer || rd is LineRenderer) { rd.enabled = false; continue; }
                if (!any) { b = rd.bounds; any = true; } else b.Encapsulate(rd.bounds);
            }
            if (!any) return null;
            float radius = b.extents.magnitude;
            Camera cam = pru.camera;
            cam.fieldOfView = 30f;
            cam.nearClipPlane = 0.01f; cam.farClipPlane = radius * 10f + 10f;
            Vector3 dir = Quaternion.Euler(25f, -35f, 0f) * Vector3.back;
            cam.transform.position = b.center + dir * (radius / Mathf.Sin(15f * Mathf.Deg2Rad) * 1.05f);
            cam.transform.LookAt(b.center);
            pru.lights[0].intensity = 1.3f; pru.lights[0].transform.rotation = Quaternion.Euler(40f, -60f, 0f);
            pru.lights[1].intensity = 0.6f;
            pru.ambientColor = new Color(0.35f, 0.35f, 0.35f);
            pru.BeginStaticPreview(new Rect(0, 0, 512, 512));
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(1f, 0f, 1f, 1f);   // magenta: cut out by the sketch filter
            pru.Render(true);
            return pru.EndStaticPreview();
        }
        finally { pru.Cleanup(); }
    }
}

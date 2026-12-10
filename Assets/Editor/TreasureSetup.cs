using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Temple treasure chamber: chests full of gold, pick-up "Gold Coins" piles and wall torches.
///
/// Models come from Blender/Treasure/build_treasure.py (+ make_treasure_textures.py), made from the downloaded
/// G:/Gmora-game Assets/temple prop files (treasure+chest.fbx, roman_coins.glb, Wall_Sconce_FBX.fbx).
///
/// 1. Tools > The Last Expedition > Treasure > Set Up Treasure Assets
///      URP materials, model import, prefabs (Assets/Environment/Treasure/Prefabs), the "Gold Coins" inventory item
///      (Resources/Items, icon + sketch from Ancient_gold_temple_coin_icon.jpg) and the gold pop-up look.
/// 2. Tools > The Last Expedition > Treasure > Place Treasure In Chamber (open scene)
///      Select something inside the chamber (e.g. the pedestal) first; with nothing selected it uses the
///      "Artifact" object. Raycasts find the floor and walls: the hoard goes against the deepest wall facing the
///      centre, coin piles around the room, torches on the walls. Everything sits under the "Temple Treasure" root,
///      rebuilt each run. Save the scene yourself. Report: Temp/TreasureSetup.txt
/// </summary>
public static class TreasureSetup
{
    const string Root = "Assets/Environment/Treasure";
    const string ModelDir = Root + "/Models", TexDir = Root + "/Textures", MatDir = Root + "/Materials", PrefabDir = Root + "/Prefabs";
    const string IconSource = "G:/Gmora-game Assets/temple prop/Ancient_gold_temple_coin_icon_51be2e61.jpg";
    const string IconPath = "Assets/UI/Inventory/Sprites/Icons/Items/Ancient_gold_temple_coin_icon_51be.png";
    const string SketchPath = "Assets/UI/Inventory/Sprites/Icons/Sketches/Ancient_gold_temple_coin_icon_51be_Sketch.png";
    const string FlamePrefab = "Assets/UnityTechnologies/ParticlePack/EffectExamples/Fire & Explosion Effects/Prefabs/TinyFlames.prefab";

    public const string ItemName = "Gold Coins";
    const int CoinsPerPile = 25;
    const string ItemDescription =
        "Ancient gold coins from the lost temple, stamped with a blazing sun and old runes. " +
        "Each one would fetch a fortune from a collector - the whole hoard is worth millions.";

    static readonly (string mat, string tex)[] Mats =
    {
        ("M_TreasureChest", "T_TreasureChest"), ("M_TreasureGold", "T_TreasureGold"),
        ("M_CoinPile", "T_CoinPile"), ("M_WallSconce", "T_WallSconce"),
    };

    static StringBuilder log;

    // ================================================================== 1. assets

    [MenuItem("Tools/The Last Expedition/Treasure/Set Up Treasure Assets")]
    public static void SetUpAssets()
    {
        if (EditorApplication.isPlaying) { Dialog("Treasure", "Exit Play mode first.", "OK"); return; }
        log = new StringBuilder("Treasure assets\n");
        foreach (string d in new[] { MatDir, PrefabDir }) Directory.CreateDirectory(d);
        AssetDatabase.Refresh();

        ImportTextures();
        var mats = MakeMaterials();
        ImportModels(mats);
        MakeItem();
        MakePrefabs();

        AssetDatabase.SaveAssets();
        WriteLog();
        Dialog("Treasure", "Treasure assets ready.\n\nPrefabs: " + PrefabDir +
            "\nItem: Resources/Items/Gold Coins\n\nNext: select the chamber pedestal and run\nTreasure > Place Treasure In Chamber.", "OK");
    }

    static void ImportTextures()
    {
        foreach (string f in Directory.GetFiles(TexDir, "*.png"))
        {
            string p = f.Replace('\\', '/');
            var imp = AssetImporter.GetAtPath(p) as TextureImporter;
            if (imp == null) continue;
            bool normal = p.EndsWith("_Normal.png"), mask = p.EndsWith("_MetallicSmoothness.png");
            imp.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            imp.sRGBTexture = !(normal || mask);
            imp.alphaSource = mask ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
            imp.maxTextureSize = p.Contains("CoinPile") ? 1024 : 2048;
            imp.mipmapEnabled = true;
            imp.textureCompression = TextureImporterCompression.Compressed;
            imp.SaveAndReimport();
        }
    }

    static Dictionary<string, Material> MakeMaterials()
    {
        Shader lit = Shader.Find("Universal Render Pipeline/Lit");
        var result = new Dictionary<string, Material>();
        foreach (var (matName, tex) in Mats)
        {
            string path = $"{MatDir}/{matName}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool isNew = m == null;
            if (isNew) m = new Material(lit); else m.shader = lit;
            var baseMap = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexDir}/{tex}_BaseColor.png");
            var normal = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexDir}/{tex}_Normal.png");
            var ms = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexDir}/{tex}_MetallicSmoothness.png");
            m.SetTexture("_BaseMap", baseMap); m.SetTexture("_MainTex", baseMap);
            m.SetColor("_BaseColor", Color.white);
            if (normal != null) { m.SetTexture("_BumpMap", normal); m.SetFloat("_BumpScale", 1f); m.EnableKeyword("_NORMALMAP"); }
            if (ms != null) { m.SetTexture("_MetallicGlossMap", ms); m.EnableKeyword("_METALLICSPECGLOSSMAP"); }
            m.SetFloat("_Metallic", 1f);
            m.SetFloat("_Smoothness", matName == "M_TreasureChest" ? 0.8f : 1f);
            m.SetFloat("_SmoothnessTextureChannel", 0f);
            m.enableInstancing = true;
            if (matName == "M_TreasureGold" || matName == "M_CoinPile")
            {
                // a little self-glow so the gold still reads as gold in the dark temple (metal mirrors the dark room)
                m.EnableKeyword("_EMISSION");
                m.SetTexture("_EmissionMap", baseMap);
                m.SetColor("_EmissionColor", new Color(0.55f, 0.42f, 0.2f));
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            if (isNew) AssetDatabase.CreateAsset(m, path); else EditorUtility.SetDirty(m);
            result[matName] = m;
            log.AppendLine($"  material {matName}: base {(baseMap != null)} normal {(normal != null)} mask {(ms != null)}");
        }
        return result;
    }

    static void ImportModels(Dictionary<string, Material> mats)
    {
        foreach (string name in new[] { "SM_TreasureHoard", "SM_CoinPile", "SM_WallSconce" })
        {
            string path = $"{ModelDir}/{name}.fbx";
            var imp = AssetImporter.GetAtPath(path) as ModelImporter;
            if (imp == null) { log.AppendLine("MISSING " + path + " (run Blender/Treasure/build_treasure.py)"); continue; }
            imp.useFileScale = true; imp.globalScale = 1f;
            imp.importCameras = false; imp.importLights = false;
            imp.animationType = ModelImporterAnimationType.None; imp.importAnimation = false;
            imp.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            foreach (var kv in mats) imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key), kv.Value);
            imp.SaveAndReimport();
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (model != null) log.AppendLine($"  model {name}: size {WorldBounds(model).size:F3}");
        }
    }

    static void MakeItem()
    {
        // icon + crafting-book sketch, cut out of the black background the same way as every other item icon
        if (File.Exists(IconSource))
        {
            var src = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            src.LoadImage(File.ReadAllBytes(IconSource));
            Color[] px = ItemIconsSetup.Shrink(src, 256);
            Object.DestroyImmediate(src);
            Directory.CreateDirectory(Path.GetDirectoryName(IconPath));
            Directory.CreateDirectory(Path.GetDirectoryName(SketchPath));
            ItemIconsSetup.WritePng(IconPath, ItemIconsSetup.CutOut(px));
            ItemIconsSetup.WritePng(SketchPath, ItemIconsSetup.Sketch(px));
            AssetDatabase.Refresh();
            ItemIconsSetup.MakeSprite(IconPath);
            ItemIconsSetup.MakeSprite(SketchPath);
        }
        else log.AppendLine("MISSING icon picture " + IconSource);

        string path = $"Assets/Resources/Items/{ItemName}.asset";
        var data = AssetDatabase.LoadAssetAtPath<InventoryItemData>(path);
        if (data == null)
        {
            data = ScriptableObject.CreateInstance<InventoryItemData>();
            AssetDatabase.CreateAsset(data, path);
        }
        data.itemName = ItemName;
        data.icon = AssetDatabase.LoadAssetAtPath<Sprite>(IconPath);
        data.sketch = AssetDatabase.LoadAssetAtPath<Sprite>(SketchPath);
        data.description = ItemDescription;
        data.consumable = false;
        data.worldPrefab = null;   // a dropped pile is the picked-up object itself; never spawn new gold
        EditorUtility.SetDirty(data);
        log.AppendLine($"  item {path}: icon {(data.icon != null)} sketch {(data.sketch != null)}");
    }

    static void MakePrefabs()
    {
        // ---- hoard: chests get box colliders, the spilled coins are just decoration
        var hoardModel = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelDir}/SM_TreasureHoard.fbx");
        if (hoardModel != null)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(hoardModel);
            foreach (MeshFilter mf in go.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!mf.name.StartsWith("Chest")) continue;
                var box = mf.gameObject.AddComponent<BoxCollider>();
                box.center = mf.sharedMesh.bounds.center; box.size = mf.sharedMesh.bounds.size;
            }
            Save(go, "PF_TreasureHoard");
        }

        // ---- coin pile pickup
        var pileModel = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelDir}/SM_CoinPile.fbx");
        if (pileModel != null)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(pileModel);
            go.name = "Gold Coin Pile";
            Bounds b = LocalBounds(go);
            var box = go.AddComponent<BoxCollider>();
            box.center = new Vector3(b.center.x, Mathf.Max(b.center.y, 0.04f), b.center.z);
            box.size = new Vector3(b.size.x, Mathf.Max(b.size.y, 0.08f), b.size.z);
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 3f;
            var item = go.AddComponent<InventoryItemObject>();
            item.displayName = ItemName;
            item.itemName = ItemName;
            item.description = ItemDescription;
            item.amount = CoinsPerPile;
            item.breakable = false;
            item.hitShakeAngle = 0f;
            foreach (var r in go.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Save(go, "PF_GoldCoinPile");
        }

        // ---- wall torch: light + flicker + small flame at the FLAME marker
        var sconceModel = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelDir}/SM_WallSconce.fbx");
        if (sconceModel != null)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(sconceModel);
            Transform flame = Find(go.transform, "FLAME");
            Vector3 at = flame != null ? flame.localPosition : new Vector3(0f, 0.2f, 0.2f);
            var lightGo = new GameObject("Torch Light");
            lightGo.transform.SetParent(go.transform, false);
            lightGo.transform.localPosition = at + Vector3.up * 0.15f;
            var l = lightGo.AddComponent<Light>();
            l.type = LightType.Point; l.color = new Color(1f, 0.6f, 0.28f); l.range = 9f; l.intensity = 3f;
            l.shadows = LightShadows.None;
            var flick = lightGo.AddComponent<TempleTorchFlicker>();
            flick.flicker = 0.3f; flick.cullDistance = 40f;
            var fx = AssetDatabase.LoadAssetAtPath<GameObject>(FlamePrefab);
            if (fx != null)
            {
                var f = (GameObject)PrefabUtility.InstantiatePrefab(fx);
                f.transform.SetParent(go.transform, false);
                f.transform.localPosition = at;
                f.transform.localScale = Vector3.one * 0.6f;
                foreach (var fl in f.GetComponentsInChildren<Light>(true)) Object.DestroyImmediate(fl);   // ours flickers
            }
            else log.AppendLine("  (no TinyFlames prefab - torch without flame particles)");
            Save(go, "PF_WallSconce");
        }
    }

    static void Save(GameObject go, string name)
    {
        go.name = name;
        string path = $"{PrefabDir}/{name}.prefab";
        PrefabUtility.SaveAsPrefabAsset(go, path);
        Object.DestroyImmediate(go);
        log.AppendLine("  prefab " + path);
    }

    // ================================================================== 2. placement

    [MenuItem("Tools/The Last Expedition/Treasure/Place Treasure In Chamber (open scene)")]
    public static void PlaceInChamber()
    {
        if (EditorApplication.isPlaying) { Dialog("Treasure", "Exit Play mode first.", "OK"); return; }
        log = new StringBuilder("Treasure placement\n");
        var hoardPf = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabDir}/PF_TreasureHoard.prefab");
        var pilePf = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabDir}/PF_GoldCoinPile.prefab");
        var sconcePf = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabDir}/PF_WallSconce.prefab");
        if (hoardPf == null || pilePf == null) { Dialog("Treasure", "Run Treasure > Set Up Treasure Assets first.", "OK"); return; }

        // ---- the old root goes first so its colliders don't block the raycasts
        var old = GameObject.Find("Temple Treasure");
        Vector3? oldCentre = null;
        if (old != null) { oldCentre = old.transform.position; Undo.DestroyObjectImmediate(old); }

        GameObject anchor = Selection.activeGameObject;
        if (anchor == null || !anchor.scene.IsValid()) anchor = FindInScene("Artifact");
        Vector3 a;
        if (anchor != null) a = anchor.transform.position;
        else if (oldCentre.HasValue) a = oldCentre.Value;
        else { Dialog("Treasure", "Select an object inside the chamber (e.g. the pedestal) and run again.", "OK"); return; }
        log.AppendLine($"anchor {(anchor != null ? anchor.name : "previous treasure")} at {a:F2}");
        Physics.SyncTransforms();

        // ---- floor: the lowest of the hits around the pedestal (the pedestal top itself is higher)
        float floorY = float.MaxValue;
        for (int i = 0; i < 8; i++)
        {
            Vector3 dir = Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward;
            if (Down(a + dir * 2.5f + Vector3.up * 0.5f, 6f, out RaycastHit h)) floorY = Mathf.Min(floorY, h.point.y);
        }
        if (floorY == float.MaxValue) { Dialog("Treasure", "No floor found under/around the selected object.", "OK"); return; }
        Vector3 c = new Vector3(a.x, floorY, a.z);
        log.AppendLine($"floor y {floorY:F2}");

        // ---- walls: distance in 24 directions at chest height (smoothed with the neighbours so doorways don't win)
        const int N = 24;
        float[] raw = new float[N], dist = new float[N];
        for (int i = 0; i < N; i++) raw[i] = Horizontal(c + Vector3.up * 1.0f, DirOf(i, N), 30f);
        for (int i = 0; i < N; i++) dist[i] = Mathf.Min(raw[i], Mathf.Min(raw[(i + 1) % N], raw[(i + N - 1) % N]));
        // the room's 4 main directions (the grid the walls follow); the longest one is the way in (doorway),
        // the treasure goes against the wall opposite it so it is the first thing you see walking in
        int door = 0;
        for (int k = 1; k < 4; k++) if (raw[k * N / 4] > raw[door * N / 4]) door = k;
        // opposite wall first, then the side walls; skip any that is a door or gate
        int best = -1;
        foreach (int k in new[] { (door + 2) % 4, (door + 1) % 4, (door + 3) % 4 })
        {
            int i = k * N / 4;
            if (IsDoorWall(c, DirOf(i, N))) { log.AppendLine($"wall {k * 90} deg has a door/gate - skipped"); continue; }
            best = i; break;
        }
        if (best < 0) best = ((door + 2) % 4) * N / 4;
        log.AppendLine("wall distances: " + string.Join(" ", System.Array.ConvertAll(raw, d => d.ToString("F1"))));
        log.AppendLine($"entrance side {door * 90} deg, treasure wall {best * 360 / N} deg");

        var root = new GameObject("Temple Treasure");
        Undo.RegisterCreatedObjectUndo(root, "Place Treasure");
        root.transform.position = c;

        // ---- hoard against the deepest wall, chests facing the centre
        Vector3 hDir = DirOf(best, N);
        Bounds hb = LocalBounds(hoardPf);
        float hDist = Mathf.Max(2.2f, raw[best] - hb.extents.z - 0.5f);
        Vector3 hPos = Snap(c + hDir * hDist, floorY);
        var hoard = Spawn(hoardPf, root.transform, "Treasure Hoard");
        hoard.transform.position = hPos;
        hoard.transform.rotation = Facing(hoardPf, -hDir);
        log.AppendLine($"hoard at {hPos:F2} (dir {best * 360 / N} deg, wall {dist[best]:F1} m)");

        // a warm glow over the gold
        var glow = new GameObject("Gold Glow");
        glow.transform.SetParent(hoard.transform, false);
        glow.transform.localPosition = new Vector3(0f, 1.6f, 0f);
        var gl = glow.AddComponent<Light>();
        gl.type = LightType.Point; gl.color = new Color(1f, 0.78f, 0.38f); gl.range = 6f; gl.intensity = 2.2f; gl.shadows = LightShadows.None;

        // ---- coin piles: two at the hoard's sides, the rest spread round the room near the walls
        var piles = new List<Vector3>();
        Vector3 side = Vector3.Cross(Vector3.up, hDir).normalized;
        float sideOff = Mathf.Max(hb.extents.x, hb.extents.z) + 0.6f;
        TryPile(pilePf, root.transform, hPos + side * sideOff - hDir * 0.6f, floorY, piles);
        TryPile(pilePf, root.transform, hPos - side * sideOff - hDir * 0.6f, floorY, piles);
        TryPile(pilePf, root.transform, hPos - hDir * (hb.extents.z + 1.4f) + side * 0.9f, floorY, piles);
        int[] around = { N / 4, N / 2 - 2, N / 2 + 2, 3 * N / 4 };
        foreach (int k in around)
        {
            int i = (best + k) % N;
            float r = Mathf.Clamp(dist[i] - 1.2f, 1.8f, 10f);
            TryPile(pilePf, root.transform, c + DirOf(i, N) * r, floorY, piles);
        }
        log.AppendLine($"{piles.Count} coin piles ({piles.Count * CoinsPerPile} coins)");

        // ---- torches: two on the wall behind the hoard, one on each side wall
        int torches = 0;
        if (sconcePf != null)
        {
            var casts = new List<(Vector3 from, Vector3 dir)>
            {
                (c + side * 3.2f, hDir), (c - side * 3.2f, hDir),
                (c + hDir * hDist * 0.6f, side), (c + hDir * hDist * 0.6f, -side),
            };
            foreach (var (from0, d) in casts)
            {
                Vector3 from = from0 + Vector3.up * 2.3f;
                if (!Physics.Raycast(from, d, out RaycastHit h, 30f, ~0, QueryTriggerInteraction.Ignore)) continue;
                Vector3 n = new Vector3(h.normal.x, 0f, h.normal.z);
                if (n.sqrMagnitude < 0.5f) continue;   // not a wall
                n.Normalize();
                var s = Spawn(sconcePf, root.transform, "Wall Torch " + (torches + 1));
                s.transform.rotation = Facing(sconcePf, n);
                s.transform.position = h.point + n * 0.02f;
                torches++;
                log.AppendLine($"torch at {s.transform.position:F2}");
            }
        }

        EditorSceneManager.MarkSceneDirty(root.scene);
        Selection.activeGameObject = root;
        WriteLog();
        Dialog("Treasure",
            $"Placed the treasure hoard, {piles.Count} Gold Coin piles ({CoinsPerPile} coins each) and {torches} wall torches " +
            "under \"Temple Treasure\".\n\nMove anything you like, then save the scene (Ctrl+S).", "OK");
    }

    // ================================================================== 3. temple questline

    /// <summary>
    /// "Temple Quest" object with the TempleQuest tracker + three area boxes: Temple (from Temple Darkness),
    /// Key Hall (round room of the key-slot door), Treasure Chamber (around Temple Treasure). Rebuilt each run.
    /// </summary>
    [MenuItem("Tools/The Last Expedition/Treasure/Add Temple Quest (open scene)")]
    public static void AddTempleQuest()
    {
        if (EditorApplication.isPlaying) { Dialog("Temple Quest", "Exit Play mode first.", "OK"); return; }
        log = new StringBuilder("Temple quest\n");
        var old = GameObject.Find("Temple Quest");
        if (old != null) Undo.DestroyObjectImmediate(old);

        TempleKeySlot slot = Object.FindAnyObjectByType<TempleKeySlot>(FindObjectsInactive.Include);
        TempleRingDoubleDoor door = slot != null ? slot.door : Object.FindAnyObjectByType<TempleRingDoubleDoor>(FindObjectsInactive.Include);
        GameObject treasure = GameObject.Find("Temple Treasure");
        TempleDarkness dark = Object.FindAnyObjectByType<TempleDarkness>(FindObjectsInactive.Include);
        if (door == null || treasure == null) { Dialog("Temple Quest", "Needs the key-slot door and \"Temple Treasure\" in the open scene.", "OK"); return; }

        var root = new GameObject("Temple Quest");
        Undo.RegisterCreatedObjectUndo(root, "Temple Quest");
        var q = root.AddComponent<TempleQuest>();
        q.sealedDoor = door;
        q.treasureRoot = treasure.transform;

        if (dark != null) Area(root, "Area - Temple", TempleQuestArea.Role.Temple, dark.transform.position, dark.transform.rotation, dark.size);
        AddApproach(root, dark);
        // the round hall: the slots sit in its wall, the door object is at its centre
        Vector3 hall = door.transform.position;
        float r = 20f;
        if (slot != null) r = new Vector2(slot.transform.position.x - hall.x, slot.transform.position.z - hall.z).magnitude + 2f;
        Area(root, "Area - Key Hall", TempleQuestArea.Role.KeyHall, hall + Vector3.up * 5f, Quaternion.identity, new Vector3(r * 2f, 14f, r * 2f));
        // the treasure chamber: Temple_Square_Room if there is one, else 44 m around the treasure
        Vector3 c = treasure.transform.position;
        Vector3 size = new Vector3(44f, 12f, 44f);
        var room = GameObject.Find("Temple_Square_Room");
        if (room != null) { c = room.transform.position; }
        Area(root, "Area - Treasure Chamber", TempleQuestArea.Role.TreasureChamber, c + Vector3.up * 5f, Quaternion.identity, size);
        // the treasure hall is outside the darkness box: one more Temple box spanning the tunnel to the chamber
        Vector3 a0 = hall, a1 = c;
        Vector3 mid = (a0 + a1) * 0.5f;
        Vector3 d = new Vector3(a1.x - a0.x, 0f, a1.z - a0.z);
        Area(root, "Area - Tunnel", TempleQuestArea.Role.Temple, mid + Vector3.up * 5f, Quaternion.LookRotation(d.normalized), new Vector3(24f, 16f, d.magnitude + 10f));

        // no more coin pop-ups: strip the old TreasureCoinPile from the pile prefab
        RemoveCoinPopups();

        EditorSceneManager.MarkSceneDirty(root.scene);
        Selection.activeGameObject = root;
        WriteLog();
        Dialog("Temple Quest", "Added \"Temple Quest\" with its area boxes (Temple, Key Hall, Tunnel, Treasure Chamber).\nAdjust the boxes if needed, then save the scene.", "OK");
    }

    /// <summary>
    /// The way up to the front gate (the gate that closes again, Stay Open off): a box over the low ground in front
    /// of it, centred across the path, where the "Explore the temple" pop-up shows.
    /// </summary>
    static void AddApproach(GameObject root, TempleDarkness dark)
    {
        TempleGateOpener gate = null;
        foreach (var g in Object.FindObjectsByType<TempleGateOpener>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (!g.stayOpen) { gate = g; break; }
        if (gate == null) { log.AppendLine("  no front gate (Temple Gate Opener with Stay Open off) - no Approach area"); return; }
        Vector3 g0 = gate.transform.position;
        Vector3 inside = dark != null ? dark.transform.position : g0 + Vector3.back;
        Vector3 outDir = new Vector3(g0.x - inside.x, 0f, g0.z - inside.z).normalized;
        Vector3 across = Vector3.Cross(Vector3.up, outDir);
        const float length = 40f;
        Physics.SyncTransforms();
        // find the path: the low ground across the middle of the box
        Vector3 mid = g0 + outDir * (length * 0.5f + 1f);
        float sum = 0f; int n = 0;
        for (float o = -24f; o <= 24f; o += 2f)
            if (Down(mid + across * o + Vector3.up * 100f, 200f, out RaycastHit h) && h.point.y < g0.y + 3f) { sum += o; n++; }
        float width = Mathf.Clamp(n * 2f, 16f, 40f);
        if (n > 0) mid += across * (sum / n);
        float floorY = Down(mid + Vector3.up * 100f, 200f, out RaycastHit f) ? f.point.y : g0.y;
        Area(root, "Area - Temple Approach", TempleQuestArea.Role.Approach, new Vector3(mid.x, floorY + 6f, mid.z),
             Quaternion.LookRotation(outDir), new Vector3(width, 14f, length));
    }

    static void Area(GameObject root, string name, TempleQuestArea.Role role, Vector3 pos, Quaternion rot, Vector3 size)
    {
        var go = new GameObject(name);
        go.transform.SetParent(root.transform, false);
        go.transform.SetPositionAndRotation(pos, rot);
        var a = go.AddComponent<TempleQuestArea>();
        a.role = role; a.size = size;
        log.AppendLine($"  {name}: {pos:F1} size {size:F1} rot {rot.eulerAngles.y:F0}");
    }

    static void RemoveCoinPopups()
    {
        string path = $"{PrefabDir}/PF_GoldCoinPile.prefab";
        if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null) return;
        var go = PrefabUtility.LoadPrefabContents(path);
        bool changed = false;
        foreach (var mb in go.GetComponents<MonoBehaviour>())
            if (mb == null || mb.GetType().Name == "TreasureCoinPile") { Object.DestroyImmediate(mb); changed = true; }
        if (changed) PrefabUtility.SaveAsPrefabAsset(go, path);
        PrefabUtility.UnloadPrefabContents(go);
        log.AppendLine(changed ? "  removed coin pop-ups from PF_GoldCoinPile" : "  PF_GoldCoinPile has no coin pop-ups");
    }

    /// <summary>True when rays at the hoard's width hit a door/gate (by name or a *Door*/*Gate* script) on that wall.</summary>
    static bool IsDoorWall(Vector3 c, Vector3 dir)
    {
        Vector3 side = Vector3.Cross(Vector3.up, dir);
        foreach (float off in new[] { -2.5f, -1.2f, 0f, 1.2f, 2.5f })
            foreach (float up in new[] { 0.8f, 2f })
            {
                if (!Physics.Raycast(c + side * off + Vector3.up * up, dir, out RaycastHit h, 40f, ~0, QueryTriggerInteraction.Ignore)) continue;
                for (Transform t = h.collider.transform; t != null; t = t.parent)
                {
                    string n = t.name.ToLowerInvariant();
                    if (n.Contains("door") || n.Contains("gate")) return true;
                    foreach (var mb in t.GetComponents<MonoBehaviour>())
                    {
                        if (mb == null) continue;
                        string tn = mb.GetType().Name;
                        if (tn.Contains("Door") || tn.Contains("Gate")) return true;
                    }
                    if (t.name == "temple parts" || t.parent == null) break;
                }
            }
        return false;
    }

    /// <summary>Scene view camera looks at the hoard from the middle of the chamber.</summary>
    [MenuItem("Tools/The Last Expedition/Treasure/Frame Treasure (Scene view)")]
    public static void FrameTreasure()
    {
        var root = GameObject.Find("Temple Treasure");
        var sv = SceneView.lastActiveSceneView;
        if (root == null || sv == null) return;
        Transform hoard = root.transform.Find("Treasure Hoard");
        Vector3 target = (hoard != null ? hoard.position : root.transform.position) + Vector3.up * 0.6f;
        Vector3 dir = target - (root.transform.position + Vector3.up * 2.2f);
        dir = new Vector3(dir.x, 0f, dir.z).normalized;
        sv.LookAt(target, Quaternion.LookRotation(dir + Vector3.down * 0.3f), 5f);
        sv.Repaint();
    }

    static void TryPile(GameObject pf, Transform root, Vector3 at, float floorY, List<Vector3> placed)
    {
        // skip spots on top of something (pedestal, rubble) or too close to another pile
        if (!Down(new Vector3(at.x, floorY + 1.2f, at.z), 2.5f, out RaycastHit h)) return;
        if (Mathf.Abs(h.point.y - floorY) > 0.25f) return;
        foreach (Vector3 p in placed) if ((p - h.point).sqrMagnitude < 1f) return;
        var go = Spawn(pf, root, "Gold Coin Pile " + (placed.Count + 1));
        go.transform.position = h.point + Vector3.up * 0.005f;
        go.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
        placed.Add(h.point);
    }

    // ================================================================== helpers

    static GameObject Spawn(GameObject pf, Transform parent, string name)
    {
        var go = (GameObject)PrefabUtility.InstantiatePrefab(pf, parent.gameObject.scene);
        go.transform.SetParent(parent, false);
        go.name = name;
        Undo.RegisterCreatedObjectUndo(go, "Place Treasure");
        return go;
    }

    /// <summary>Y rotation that turns the prefab's FRONT marker towards a world direction.</summary>
    static Quaternion Facing(GameObject pf, Vector3 worldDir)
    {
        Transform f = Find(pf.transform, "FRONT");
        Vector3 local = f != null ? pf.transform.InverseTransformPoint(f.position) : Vector3.forward;
        local.y = 0f; worldDir.y = 0f;
        if (local.sqrMagnitude < 1e-6f || worldDir.sqrMagnitude < 1e-6f) return Quaternion.identity;
        return Quaternion.Euler(0f, Vector3.SignedAngle(local, worldDir, Vector3.up), 0f);
    }

    static Vector3 DirOf(int i, int n) => Quaternion.Euler(0f, i * 360f / n, 0f) * Vector3.forward;

    static bool Down(Vector3 from, float len, out RaycastHit hit) =>
        Physics.Raycast(from, Vector3.down, out hit, len, ~0, QueryTriggerInteraction.Ignore);

    static float Horizontal(Vector3 from, Vector3 dir, float max) =>
        Physics.Raycast(from, dir, out RaycastHit h, max, ~0, QueryTriggerInteraction.Ignore) ? h.distance : max;

    static Vector3 Snap(Vector3 p, float floorY) =>
        Down(new Vector3(p.x, floorY + 1.5f, p.z), 3f, out RaycastHit h) && Mathf.Abs(h.point.y - floorY) < 0.3f ? h.point : new Vector3(p.x, floorY, p.z);

    static Transform Find(Transform t, string name)
    {
        if (t.name == name) return t;
        foreach (Transform c in t) { var r = Find(c, name); if (r != null) return r; }
        return null;
    }

    static GameObject FindInScene(string name)
    {
        foreach (Transform t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            if (t.name == name) return t.gameObject;
        return null;
    }

    /// <summary>Bounds of all meshes in the object's own space.</summary>
    static Bounds LocalBounds(GameObject go)
    {
        Transform root = go.transform;
        bool any = false; Bounds b = default;
        foreach (MeshFilter mf in go.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.sharedMesh == null) continue;
            Matrix4x4 m = root.worldToLocalMatrix * mf.transform.localToWorldMatrix;
            Bounds mb = mf.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 p = m.MultiplyPoint3x4(mb.center + Vector3.Scale(mb.extents,
                    new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
                if (!any) { b = new Bounds(p, Vector3.zero); any = true; } else b.Encapsulate(p);
            }
        }
        return b;
    }

    static Bounds WorldBounds(GameObject go) => LocalBounds(go);

    /// <summary>Message box, skipped when a script runs the menu (TLEScenePerformanceTool "menu" command).</summary>
    static void Dialog(string title, string text, string ok)
    {
        if (SessionState.GetBool("TLE.QuietDialogs", false)) { Debug.Log($"[{title}] {text}"); return; }
        EditorUtility.DisplayDialog(title, text, ok);
    }

    static void WriteLog()
    {
        Directory.CreateDirectory("Temp");
        File.WriteAllText("Temp/TreasureSetup.txt", log.ToString());
        Debug.Log("[Treasure] " + log);
    }
}

using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools > The Last Expedition > Item &amp; Object Editor
///
/// One place for every item (Resources/Items) and every game prefab (world objects, tools / weapons, creatures):
///   Title &amp; UI        name, description, inventory icon, crafting-book sketch
///   Consumable          eat / drink / use it? how much food, water, health, stamina; sickness; use sound
///   Story Item          is it a story item (journal, can't be dropped)?
///   Health &amp; Breaking  hits to break, Damaged By (axe swing / spear stab / thrown / other), creature health
///   Damage Taken        how much each weapon type hurts a creature
///   Weapon / Tool       attack power, durability
///   Sounds              every sound of the item and its scripts
///   All Script Fields   the full Inspector of every script, for anything else
///
/// Changes are saved into the item / prefab asset, so every copy in every scene changes too. With
/// "Apply To World Copies" on, the same values are also pushed onto copies in the open scene that had their own
/// value (prefab overrides) or aren't prefab copies at all (matched by script + name), and onto live copies in Play mode.
/// </summary>
public class ItemObjectEditorWindow : EditorWindow
{
    class Entry
    {
        public string name;
        public InventoryItemData data;
        public GameObject prefab;
        public string kind;
        public string Key => Norm(name);
    }

    static readonly string[] DefaultFolders = { "Assets/PREFABS", "Assets/Resources", "Assets/3d-mesh" };
    static readonly string[] Kinds = { "All", "Items", "Weapons & Tools", "World Objects", "Creatures", "Story Items" };

    [SerializeField] int kindFilter;
    [SerializeField] string search = "";
    [SerializeField] bool applyToWorld = true;
    [SerializeField] List<string> folders = new List<string>(DefaultFolders);

    List<Entry> entries;
    Entry selected;
    Vector2 listScroll, detailScroll;
    readonly Dictionary<Object, SerializedObject> sos = new Dictionary<Object, SerializedObject>();
    readonly Dictionary<string, bool> fold = new Dictionary<string, bool>();
    readonly Dictionary<Object, Editor> editors = new Dictionary<Object, Editor>();
    int pushed;

    [MenuItem("Tools/The Last Expedition/Item & Object Editor")]
    public static void Open() => GetWindow<ItemObjectEditorWindow>("Item & Object Editor").minSize = new Vector2(860f, 520f);

    void OnEnable() { titleContent = new GUIContent("Item & Object Editor"); minSize = new Vector2(860f, 520f); }

    void OnDisable()
    {
        foreach (var e in editors.Values) if (e != null) DestroyImmediate(e);
        editors.Clear();
    }

    static string Norm(string n)
    {
        var sb = new System.Text.StringBuilder();
        foreach (char c in (n ?? "").ToLowerInvariant()) if (char.IsLetterOrDigit(c)) sb.Append(c);
        return sb.ToString();
    }

    // ------------------------------------------------------------------ scan

    void Scan()
    {
        var list = new List<Entry>();
        var byKey = new Dictionary<string, Entry>();
        foreach (string g in AssetDatabase.FindAssets("t:InventoryItemData"))
        {
            var d = AssetDatabase.LoadAssetAtPath<InventoryItemData>(AssetDatabase.GUIDToAssetPath(g));
            if (d == null) continue;
            var e = new Entry { name = string.IsNullOrEmpty(d.itemName) ? d.name : d.itemName, data = d, prefab = d.worldPrefab };
            list.Add(e);
            byKey[e.Key] = e;
        }
        string[] dirs = folders.Where(f => AssetDatabase.IsValidFolder(f)).ToArray();
        if (dirs.Length > 0)
            foreach (string g in AssetDatabase.FindAssets("t:Prefab", dirs))
            {
                var p = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(g));
                if (p == null || !Relevant(p)) continue;
                // the same thing as an item? (pickup item name, hand item name, world prefab)
                Entry match = list.FirstOrDefault(x => x.prefab == p);
                if (match == null)
                    foreach (string n in NamesOf(p))
                        if (byKey.TryGetValue(Norm(n), out match) && match.prefab == null) break;
                        else match = null;
                if (match != null) { match.prefab = p; continue; }
                list.Add(new Entry { name = p.name, prefab = p });
            }
        foreach (Entry e in list) e.kind = KindOf(e);
        entries = list.OrderBy(e => e.name, System.StringComparer.OrdinalIgnoreCase).ToList();
        sos.Clear();
    }

    static IEnumerable<string> NamesOf(GameObject p)
    {
        var iio = p.GetComponentInChildren<InventoryItemObject>(true);
        if (iio != null) yield return iio.ItemName;
        var lo = p.GetComponentInChildren<LiftableObject>(true);
        if (lo != null) yield return lo.objectName;
        var wo = p.GetComponentInChildren<WorldObject>(true);
        if (wo != null) yield return wo.displayName;
        yield return p.name;
    }

    static bool Relevant(GameObject p) =>
        p.GetComponentInChildren<WorldObject>(true) != null || p.GetComponentInChildren<LiftableObject>(true) != null ||
        p.GetComponentInChildren<StoryItem>(true) != null || HealthScript(p) != null;

    /// <summary>The creature script (any script with Max Health + Health), or null.</summary>
    static MonoBehaviour HealthScript(GameObject p)
    {
        foreach (MonoBehaviour m in p.GetComponentsInChildren<MonoBehaviour>(true))
        {
            if (m == null) continue;
            var so = new SerializedObject(m);
            if (so.FindProperty("maxHealth") != null && so.FindProperty("health") != null) return m;
        }
        return null;
    }

    static string KindOf(Entry e)
    {
        GameObject p = e.prefab;
        if (p != null && p.GetComponentInChildren<StoryItem>(true) != null) return "Story Items";
        if (p != null && HealthScript(p) != null && p.GetComponentInChildren<LiftableObject>(true) == null) return "Creatures";
        LiftableObject lo = p != null ? p.GetComponentInChildren<LiftableObject>(true) : null;
        if (lo != null && (lo.attackPower > 0f || lo.maxDurability > 0 ||
            p.GetComponentInChildren<FireaxeObject>(true) != null || p.GetComponentInChildren<SpearObject>(true) != null ||
            p.GetComponentInChildren<MacheteObject>(true) != null || p.GetComponentInChildren<ToolObject>(true) != null ||
            p.GetComponentInChildren<FirstPersonViewModel>(true) != null || Norm(e.name).Contains("axe")))
            return "Weapons & Tools";
        if (e.data != null) return "Items";
        return "World Objects";
    }

    // ------------------------------------------------------------------ window

    void OnGUI()
    {
        if (entries == null) Scan();
        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
        kindFilter = GUILayout.Toolbar(kindFilter, Kinds, EditorStyles.toolbarButton);
        GUILayout.FlexibleSpace();
        applyToWorld = GUILayout.Toggle(applyToWorld, new GUIContent("Apply To World Copies", "Also push changes onto copies in the open scene (and live ones in Play mode)."), EditorStyles.toolbarButton);
        if (GUILayout.Button("Rescan", EditorStyles.toolbarButton, GUILayout.Width(60))) Scan();
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.BeginHorizontal();
        // ---- list
        EditorGUILayout.BeginVertical(GUILayout.Width(260));
        search = EditorGUILayout.TextField(search, EditorStyles.toolbarSearchField);
        listScroll = EditorGUILayout.BeginScrollView(listScroll);
        string s = search.ToLowerInvariant();
        foreach (Entry e in entries)
        {
            if (kindFilter > 0 && e.kind != Kinds[kindFilter]) continue;
            if (s.Length > 0 && !e.name.ToLowerInvariant().Contains(s)) continue;
            EditorGUILayout.BeginHorizontal();
            Texture icon = e.data != null && e.data.icon != null ? AssetPreview.GetAssetPreview(e.data.icon) ?? e.data.icon.texture
                         : e.prefab != null ? AssetPreview.GetMiniThumbnail(e.prefab) : null;
            GUILayout.Label(icon, GUILayout.Width(22), GUILayout.Height(22));
            var style = new GUIStyle(EditorStyles.label) { fontStyle = selected == e ? FontStyle.Bold : FontStyle.Normal };
            if (GUILayout.Button(new GUIContent(e.name, e.kind), style, GUILayout.Height(22))) { selected = e; GUI.FocusControl(null); }
            EditorGUILayout.EndHorizontal();
        }
        EditorGUILayout.EndScrollView();
        EditorGUILayout.EndVertical();

        // ---- details
        EditorGUILayout.BeginVertical();
        detailScroll = EditorGUILayout.BeginScrollView(detailScroll);
        if (selected == null) EditorGUILayout.HelpBox("Pick an item, tool, object or creature on the left.", MessageType.Info);
        else DrawEntry(selected);
        EditorGUILayout.EndScrollView();
        EditorGUILayout.EndVertical();
        EditorGUILayout.EndHorizontal();
    }

    SerializedObject SO(Object o)
    {
        if (o == null) return null;
        if (!sos.TryGetValue(o, out var so) || so == null || so.targetObject == null) sos[o] = so = new SerializedObject(o);
        so.Update();
        return so;
    }

    bool Section(string title, bool defaultOpen = true)
    {
        if (!fold.TryGetValue(title, out bool open)) open = defaultOpen;
        EditorGUILayout.Space(4);
        open = EditorGUILayout.Foldout(open, title, true, EditorStyles.foldoutHeader);
        fold[title] = open;
        return open;
    }

    /// <summary>Draws one field of a script / asset; saved at once and pushed to the world copies.</summary>
    void Field(Object target, string path, string label = null, string tip = null)
    {
        SerializedObject so = SO(target);
        SerializedProperty p = so?.FindProperty(path);
        if (p == null) return;
        EditorGUI.BeginChangeCheck();
        EditorGUILayout.PropertyField(p, new GUIContent(label ?? p.displayName, tip ?? p.tooltip), true);
        if (EditorGUI.EndChangeCheck())
        {
            so.ApplyModifiedProperties();
            EditorUtility.SetDirty(target);
            if (applyToWorld && target is Component c) PushToWorld(c, path);
        }
    }

    void DrawEntry(Entry e)
    {
        GameObject p = e.prefab;
        EditorGUILayout.BeginHorizontal();
        Texture big = e.data != null && e.data.icon != null ? e.data.icon.texture : (p != null ? AssetPreview.GetAssetPreview(p) : null);
        if (big != null) GUILayout.Label(big, GUILayout.Width(72), GUILayout.Height(72));
        EditorGUILayout.BeginVertical();
        EditorGUILayout.LabelField(e.name, EditorStyles.largeLabel);
        EditorGUILayout.LabelField(e.kind, EditorStyles.miniLabel);
        EditorGUILayout.BeginHorizontal();
        if (e.data != null && GUILayout.Button("Item Asset", GUILayout.Width(80))) { Selection.activeObject = e.data; EditorGUIUtility.PingObject(e.data); }
        if (p != null && GUILayout.Button("Prefab", GUILayout.Width(60))) { Selection.activeObject = p; EditorGUIUtility.PingObject(p); }
        if (p != null && GUILayout.Button("Find In Scene", GUILayout.Width(95))) SelectInScene(p);
        EditorGUILayout.EndHorizontal();
        EditorGUILayout.EndVertical();
        EditorGUILayout.EndHorizontal();

        WorldObject wo = p != null ? p.GetComponentInChildren<WorldObject>(true) : null;
        LiftableObject lo = p != null ? p.GetComponentInChildren<LiftableObject>(true) : null;
        InventoryItemObject iio = p != null ? p.GetComponentInChildren<InventoryItemObject>(true) : null;
        StoryItem story = p != null ? p.GetComponentInChildren<StoryItem>(true) : null;
        MonoBehaviour creature = p != null ? HealthScript(p) : null;

        // ---- title & UI
        if (Section("Title & UI Image"))
        {
            if (e.data != null)
            {
                Field(e.data, "itemName", "Item Name (inventory)");
                Field(e.data, "icon", "UI Icon");
                Field(e.data, "sketch", "Crafting Book Sketch");
                Field(e.data, "description", "Description");
            }
            if (wo != null) { Field(wo, "displayName", "World Name"); Field(wo, "description", "World Description"); }
            if (lo != null) Field(lo, "objectName", "Hand Item Name");
            if (iio != null) Field(iio, "itemName", "Pickup Item Name");
            if (e.data == null)
            {
                EditorGUILayout.HelpBox("No inventory item data yet (no UI icon / description in the inventory).", MessageType.None);
                if (GUILayout.Button("Create Item Data For This")) CreateData(e);
            }
        }

        // ---- consumable
        if (e.data != null && Section("Consumable"))
        {
            Field(e.data, "consumable", "Consumable", "Can be eaten / drunk / used from the inventory (one is used up).");
            if (e.data.consumable)
            {
                Field(e.data, "useVerb", "Use Word (Eat / Drink...)");
                Field(e.data, "hungerRestore", "Food +");
                Field(e.data, "waterRestore", "Water +");
                Field(e.data, "healthRestore", "Health +");
                Field(e.data, "staminaRestore", "Stamina +");
                Field(e.data, "sicknessChance", "Sickness Chance");
                if (e.data.sicknessChance > 0f) Field(e.data, "sicknessSeconds", "Sickness Seconds");
                Field(e.data, "curesSickness", "Cures Sickness");
                Field(e.data, "useSound", "Use Sound");
                EditorGUILayout.LabelField("Effect: " + e.data.EffectsText, EditorStyles.miniLabel);
            }
        }

        // ---- story item
        if (p != null && Section("Story Item"))
        {
            bool isStory = story != null;
            bool want = EditorGUILayout.Toggle(new GUIContent("Is Story Item", "Goes into STORY ITEMS / the journal and can't be dropped."), isStory);
            if (want != isStory) SetStory(p, want);
            if (story != null)
            {
                Field(story, "storyName", "Story Title");
                Field(story, "description", "Story Text");
                Field(story, "canBeDropped");
                Field(story, "inJournal");
                Field(story, "order");
            }
        }

        // ---- health & breaking
        if ((wo != null || creature != null) && Section("Health & Breaking"))
        {
            if (wo != null)
            {
                Field(wo, "breakable");
                if (wo.breakable) Field(wo, "hitsToBreak", "Hits To Break (health)");
                Field(wo, "damagedBy", "Damaged By", "Which weapons / things can damage it.");
                if (wo is TreeObject) EditorGUILayout.HelpBox("Trees are only chopped by the stone axe, the fire axe and the machete.", MessageType.None);
                if (wo.breakable) { Field(wo, "spawnOnBreak", "Drops When Broken"); Field(wo, "spawnCount", "How Many Drops"); }
            }
            if (creature != null) { Field(creature, "maxHealth", "Max Health"); Field(creature, "health", "Health At Start"); }
        }

        // ---- damage taken (creatures)
        if (creature != null && Section("Damage Taken By Weapon"))
        {
            Field(creature, "swingDamage", "Axe / Machete Swing", "Used when the weapon has no Attack Power.");
            Field(creature, "stabDamage", "Spear Stab");
            Field(creature, "thrownDamage", "Thrown (stone, spear)");
            Field(creature, "minThrownSpeed", "Min Thrown Speed");
            EditorGUILayout.HelpBox("A weapon with an Attack Power uses that instead (Weapon / Tool section on the weapon).", MessageType.None);
            DrawDealtDamage(creature);
        }

        // ---- weapon / tool
        if (lo != null && Section("Weapon / Tool & Durability"))
        {
            Field(lo, "attackPower", "Attack Power", "Damage to animals per hit (0 = the animal's own value).");
            Field(lo, "maxDurability", "Max Durability", "Hits before it breaks (0 = never).");
            Field(lo, "durability", "Durability At Start", "-1 = full.");
            Field(lo, "weight");
            Field(lo, "holdInHand", "Hold In Hand");
        }

        // ---- sounds
        if (p != null || e.data != null)
            if (Section("Sound Effects"))
            {
                if (e.data != null) Field(e.data, "useSound", "Use Sound (item)");
                if (p != null) foreach (MonoBehaviour m in p.GetComponentsInChildren<MonoBehaviour>(true)) DrawFieldsOfType(m, SerializedPropertyType.ObjectReference, "AudioClip");
            }

        // ---- everything else
        if (p != null && Section("All Script Fields", false))
            foreach (MonoBehaviour m in p.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (m == null) continue;
                if (!editors.TryGetValue(m, out Editor ed) || ed == null) editors[m] = ed = Editor.CreateEditor(m);
                EditorGUILayout.LabelField(ObjectNames.NicifyVariableName(m.GetType().Name), EditorStyles.boldLabel);
                EditorGUI.BeginChangeCheck();
                ed.OnInspectorGUI();
                if (EditorGUI.EndChangeCheck())
                {
                    EditorUtility.SetDirty(m);
                    if (applyToWorld) PushAll(m);
                }
            }

        EditorGUILayout.Space(8);
        if (p != null)
        {
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button(new GUIContent("Push Everything To World Copies Now", "Copies of this prefab in the open scene lose their own values for its scripts and take the prefab's.")))
                foreach (MonoBehaviour m in p.GetComponentsInChildren<MonoBehaviour>(true)) if (m != null) PushAll(m);
            EditorGUILayout.EndHorizontal();
            if (pushed > 0) EditorGUILayout.LabelField($"Last push changed {pushed} world copies.", EditorStyles.miniLabel);
        }
        if (GUI.changed) AssetDatabase.SaveAssetIfDirty(e.data != null ? (Object)e.data : p);
    }

    void DrawDealtDamage(MonoBehaviour creature)
    {
        var so = SO(creature);
        var it = so.GetIterator();
        bool any = false;
        bool enter = true;
        while (it.NextVisible(enter))
        {
            enter = false;
            if (it.propertyType != SerializedPropertyType.Float || !it.name.EndsWith("Damage")) continue;
            if (it.name == "swingDamage" || it.name == "stabDamage" || it.name == "thrownDamage") continue;
            if (!any) { EditorGUILayout.LabelField("Damage It Deals", EditorStyles.boldLabel); any = true; }
            Field(creature, it.propertyPath);
        }
    }

    void DrawFieldsOfType(MonoBehaviour m, SerializedPropertyType type, string typeName)
    {
        if (m == null) return;
        var so = SO(m);
        var it = so.GetIterator();
        bool enter = true;
        bool header = false;
        var paths = new List<(string path, string label)>();
        while (it.NextVisible(enter))
        {
            enter = false;
            if (it.propertyType == type && it.type.Contains(typeName)) paths.Add((it.propertyPath, it.displayName));
        }
        foreach (var (path, label) in paths)
        {
            if (!header) { EditorGUILayout.LabelField(ObjectNames.NicifyVariableName(m.GetType().Name), EditorStyles.miniBoldLabel); header = true; }
            Field(m, path, label);
        }
    }

    // ------------------------------------------------------------------ actions

    void CreateData(Entry e)
    {
        string dir = "Assets/Resources/Items";
        if (!AssetDatabase.IsValidFolder(dir)) AssetDatabase.CreateFolder("Assets/Resources", "Items");
        var d = CreateInstance<InventoryItemData>();
        d.itemName = e.name;
        d.description = "";
        d.worldPrefab = e.prefab;
        AssetDatabase.CreateAsset(d, AssetDatabase.GenerateUniqueAssetPath($"{dir}/{e.name}.asset"));
        AssetDatabase.SaveAssets();
        InventoryItemData.ClearLookup();
        e.data = d;
        e.kind = KindOf(e);
    }

    void SetStory(GameObject prefab, bool on)
    {
        string path = AssetDatabase.GetAssetPath(prefab);
        GameObject root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            StoryItem s = root.GetComponentInChildren<StoryItem>(true);
            if (on && s == null) { s = root.AddComponent<StoryItem>(); s.storyName = prefab.name; }
            else if (!on && s != null) DestroyImmediate(s);
            PrefabUtility.SaveAsPrefabAsset(root, path);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
        sos.Clear();
        if (selected != null) selected.kind = KindOf(selected);
    }

    void SelectInScene(GameObject prefab)
    {
        var found = new List<Object>();
        foreach (GameObject g in AllSceneObjects())
            if (PrefabUtility.GetCorrespondingObjectFromSource(g) == prefab && PrefabUtility.IsOutermostPrefabInstanceRoot(g)) found.Add(g);
        Selection.objects = found.ToArray();
        ShowNotification(new GUIContent($"{found.Count} copies in the open scene"));
    }

    static IEnumerable<GameObject> AllSceneObjects()
    {
        for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
        {
            var scene = UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);
            if (!scene.isLoaded) continue;
            foreach (GameObject r in scene.GetRootGameObjects())
                foreach (Transform t in r.GetComponentsInChildren<Transform>(true)) yield return t.gameObject;
        }
    }

    /// <summary>Every field of this prefab script onto the world copies.</summary>
    void PushAll(MonoBehaviour assetComp)
    {
        var so = new SerializedObject(assetComp);
        var it = so.GetIterator();
        bool enter = true;
        var paths = new List<string>();
        while (it.NextVisible(enter)) { enter = false; if (it.name != "m_Script") paths.Add(it.propertyPath); }
        pushed = 0;
        foreach (string path in paths) PushToWorld(assetComp, path, false);
        Repaint();
    }

    /// <summary>
    /// One field of a prefab script onto the open scene: prefab copies drop their own value (override) for it;
    /// non-prefab objects with the same script and name get the value copied; in Play mode live copies are set too.
    /// </summary>
    void PushToWorld(Component assetComp, string path, bool resetCount = true)
    {
        if (resetCount) pushed = 0;
        GameObject prefabRoot = assetComp.transform.root.gameObject;
        System.Type type = assetComp.GetType();
        var src = new SerializedObject(assetComp).FindProperty(path);
        if (src == null) return;
        string assetName = prefabRoot.name;
        foreach (Object o in Object.FindObjectsByType(type, FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            Component c = o as Component;
            if (c == null || EditorUtility.IsPersistent(c)) continue;
            GameObject g = c.gameObject;
            Component source = PrefabUtility.GetCorrespondingObjectFromOriginalSource(c);
            bool samePrefab = source == assetComp;
            bool sameName = !PrefabUtility.IsPartOfPrefabInstance(g) && (g.name == assetName || g.name.StartsWith(assetName + " ") || g.name.StartsWith(assetName + "("));
            if (!samePrefab && !sameName) continue;
            var so = new SerializedObject(c);
            var dst = so.FindProperty(path);
            if (dst == null) continue;
            if (samePrefab && !Application.isPlaying)
            {
                if (dst.prefabOverride) { PrefabUtility.RevertPropertyOverride(dst, InteractionMode.AutomatedAction); pushed++; }
                continue;
            }
            so.CopyFromSerializedPropertyIfDifferent(src);
            if (so.ApplyModifiedProperties()) pushed++;
        }
        if (pushed > 0 && !Application.isPlaying) EditorSceneManager.MarkAllScenesDirty();
    }
}

using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Which stick model the world uses, switchable both ways (the choice is still to be agreed with the team):
///
///   PALM  (now)  Assets/Prefabs/Wood_Stick.prefab - the stick a palm tree drops. Every tree drops it, and the loose
///                sticks lying in the open scene (old Pickup_Stick_1..6 and the plain Stick_Item cylinders) are
///                replaced by it, sitting on the ground, in random sizes.
///   OLD          Assets/Pickups/Prefabs/Pickup_Stick_1..6 - the six old stick models, picked at random by the trees.
///                Switching back puts every replaced scene stick back exactly where it was (from the backup file).
///
/// Tools > The Last Expedition > Sticks > Use Palm Sticks / Use Old Sticks.
/// The choice and the scene backup live in Assets/script/Editor/StickStyle.json (commit it).
/// The tree setup tools (Nature Scans, Fruit Trees) ask TreeSticks() so a rebuild keeps the chosen style.
/// </summary>
public static class StickStyle
{
    public enum Style { Palm, Old }

    const string Menu = "Tools/The Last Expedition/Sticks/";
    const string DataPath = "Assets/script/Editor/StickStyle.json";
    public const string PalmStickPath = "Assets/Prefabs/Wood_Stick.prefab";
    const string OldStickFormat = "Assets/Pickups/Prefabs/Pickup_Stick_{0}.prefab";
    const string StickItemPath = "Assets/Prefabs/WorldObjects/Stick_Item.prefab";
    const string ReplacedName = "Stick (palm)";
    static readonly Vector2 ReplacedScale = new Vector2(0.75f, 1.35f);   // random size of the replaced scene sticks

    [System.Serializable]
    class SceneStick
    {
        public string scene, prefab, parent, name;
        public Vector3 localPosition, localScale;
        public Quaternion localRotation;
        public int sibling;
    }

    [System.Serializable]
    class Data
    {
        public string style = "Old";
        public List<SceneStick> replaced = new List<SceneStick>();
    }

    static Data Load()
    {
        if (!File.Exists(DataPath)) return new Data();
        return JsonUtility.FromJson<Data>(File.ReadAllText(DataPath)) ?? new Data();
    }

    static void Save(Data d)
    {
        File.WriteAllText(DataPath, JsonUtility.ToJson(d, true));
        AssetDatabase.ImportAsset(DataPath);
    }

    public static Style Current => Load().style == "Palm" ? Style.Palm : Style.Old;

    /// <summary>The stick prefabs trees drop in the current style.</summary>
    public static List<GameObject> TreeSticks() => SticksFor(Current);

    static List<GameObject> SticksFor(Style s)
    {
        var list = new List<GameObject>();
        if (s == Style.Palm)
        {
            var p = AssetDatabase.LoadAssetAtPath<GameObject>(PalmStickPath);
            if (p != null) list.Add(p);
        }
        else
            for (int i = 1; i <= 6; i++)
            {
                var p = AssetDatabase.LoadAssetAtPath<GameObject>(string.Format(OldStickFormat, i));
                if (p != null) list.Add(p);
            }
        return list;
    }

    static HashSet<string> AllStickPaths()
    {
        var set = new HashSet<string> { PalmStickPath };
        for (int i = 1; i <= 6; i++) set.Add(string.Format(OldStickFormat, i));
        return set;
    }

    [MenuItem(Menu + "Use Palm Sticks")]
    static void UsePalm() => Apply(Style.Palm);

    [MenuItem(Menu + "Use Old Sticks")]
    static void UseOld() => Apply(Style.Old);

    [MenuItem(Menu + "Use Palm Sticks", true)]
    static bool UsePalmCheck() { Menu_Check(); return !Application.isPlaying; }

    [MenuItem(Menu + "Use Old Sticks", true)]
    static bool UseOldCheck() { Menu_Check(); return !Application.isPlaying; }

    static void Menu_Check()
    {
        Style s = Current;
        UnityEditor.Menu.SetChecked(Menu + "Use Palm Sticks", s == Style.Palm);
        UnityEditor.Menu.SetChecked(Menu + "Use Old Sticks", s == Style.Old);
    }

    public static void Apply(Style style)
    {
        Data d = Load();
        int trees = SetTreeSticks(style);
        int scene = style == Style.Palm ? ReplaceSceneSticks(d) : RestoreSceneSticks(d);
        d.style = style.ToString();
        Save(d);
        string msg = $"Sticks: {style}. {trees} tree prefabs drop them; {scene} sticks changed in the open scene" +
                     (scene > 0 ? " (save the scene)." : ".");
        Debug.Log("[StickStyle] " + msg);
        TLEStatus($"{style} trees={trees} scene={scene}");
    }

    // ------------------------------------------------------------------ trees

    static int SetTreeSticks(Style style)
    {
        List<GameObject> sticks = SticksFor(style);
        if (sticks.Count == 0) { Debug.LogWarning("[StickStyle] stick prefabs missing"); return 0; }
        HashSet<string> stickPaths = AllStickPaths();
        int changed = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (asset == null) continue;
            var t = asset.GetComponent<TreeObject>();
            if (t == null || t.spawnOnBreak == null || t.spawnOnBreak.Length == 0) continue;
            // only trees that drop sticks (not ones made to drop something else)
            if (!t.spawnOnBreak.All(p => p != null && stickPaths.Contains(AssetDatabase.GetAssetPath(p)))) continue;
            if (t.spawnOnBreak.SequenceEqual(sticks)) continue;

            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var tree = root.GetComponent<TreeObject>();
                tree.spawnOnBreak = sticks.ToArray();
                PrefabUtility.SaveAsPrefabAsset(root, path);
                changed++;
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
        return changed;
    }

    // ------------------------------------------------------------------ the open scene's loose sticks

    static int ReplaceSceneSticks(Data d)
    {
        var scene = EditorSceneManager.GetActiveScene();
        var oldPaths = new HashSet<string> { StickItemPath };
        for (int i = 1; i <= 6; i++) oldPaths.Add(string.Format(OldStickFormat, i));
        var palm = AssetDatabase.LoadAssetAtPath<GameObject>(PalmStickPath);
        if (palm == null) return 0;

        var found = new List<GameObject>();
        foreach (GameObject root in scene.GetRootGameObjects())
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (!PrefabUtility.IsOutermostPrefabInstanceRoot(t.gameObject)) continue;
                string src = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(t.gameObject);
                if (oldPaths.Contains(src)) found.Add(t.gameObject);
            }

        var rng = new System.Random(1234);
        int n = 0;
        foreach (GameObject old in found)
        {
            Transform tr = old.transform;
            d.replaced.Add(new SceneStick
            {
                scene = scene.path,
                prefab = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(old),
                parent = tr.parent != null ? PathOf(tr.parent) : "",
                name = old.name,
                localPosition = tr.localPosition, localRotation = tr.localRotation, localScale = tr.localScale,
                sibling = tr.GetSiblingIndex(),
            });

            Vector3 at = tr.position;
            var stick = (GameObject)PrefabUtility.InstantiatePrefab(palm, scene);
            Undo.RegisterCreatedObjectUndo(stick, "Palm sticks");
            if (tr.parent != null) stick.transform.SetParent(tr.parent, true);
            stick.name = ReplacedName;
            float size = Mathf.Lerp(ReplacedScale.x, ReplacedScale.y, (float)rng.NextDouble());
            stick.transform.localScale = palm.transform.localScale * size;
            stick.transform.rotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f) * palm.transform.rotation;
            LayFlat(stick);
            stick.transform.position = at;
            SitOnGround(stick);
            Undo.DestroyObjectImmediate(old);
            n++;
        }
        if (n > 0) EditorSceneManager.MarkSceneDirty(scene);
        return n;
    }

    static int RestoreSceneSticks(Data d)
    {
        var scene = EditorSceneManager.GetActiveScene();
        int n = 0;
        // remove the palm sticks this tool put there
        foreach (GameObject root in scene.GetRootGameObjects())
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true).ToArray())
                if (t != null && t.name == ReplacedName && PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(t.gameObject) == PalmStickPath)
                    Undo.DestroyObjectImmediate(t.gameObject);

        var keep = new List<SceneStick>();
        foreach (SceneStick s in d.replaced)
        {
            if (s.scene != scene.path) { keep.Add(s); continue; }
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(s.prefab);
            if (prefab == null) { keep.Add(s); continue; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            Undo.RegisterCreatedObjectUndo(go, "Old sticks");
            Transform parent = string.IsNullOrEmpty(s.parent) ? null : Find(scene, s.parent);
            if (parent != null) go.transform.SetParent(parent, false);
            go.name = s.name;
            go.transform.localPosition = s.localPosition;
            go.transform.localRotation = s.localRotation;
            go.transform.localScale = s.localScale;
            go.transform.SetSiblingIndex(s.sibling);
            n++;
        }
        d.replaced = keep;
        if (n > 0) EditorSceneManager.MarkSceneDirty(scene);
        return n;
    }

    /// Long side horizontal (the model may stand on its end).
    static void LayFlat(GameObject go)
    {
        Bounds b = BoundsOf(go);
        if (b.size.y > Mathf.Max(b.size.x, b.size.z)) go.transform.rotation = Quaternion.Euler(90f, 0f, 0f) * go.transform.rotation;
    }

    static void SitOnGround(GameObject go)
    {
        Bounds b = BoundsOf(go);
        Vector3 c = b.center;
        float best = float.MaxValue, groundY = b.min.y;
        foreach (RaycastHit h in Physics.RaycastAll(c + Vector3.up * 3f, Vector3.down, 12f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (h.transform.IsChildOf(go.transform)) continue;
            if (h.rigidbody != null && !h.rigidbody.isKinematic) continue;
            if (h.distance < best) { best = h.distance; groundY = h.point.y; }
        }
        go.transform.position += Vector3.up * (groundY - b.min.y - 0.01f);
    }

    static Bounds BoundsOf(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.one * 0.1f);
        Bounds b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    static string PathOf(Transform t) => t.parent == null ? t.name : PathOf(t.parent) + "/" + t.name;

    static Transform Find(UnityEngine.SceneManagement.Scene scene, string path)
    {
        string[] parts = path.Split('/');
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (root.name != parts[0]) continue;
            Transform t = root.transform;
            for (int i = 1; i < parts.Length && t != null; i++) t = t.Find(parts[i]);
            if (t != null) return t;
        }
        return null;
    }

    static void TLEStatus(string line)
    {
        try { Directory.CreateDirectory("Temp"); File.WriteAllText("Temp/stickstyle.txt", line + "\n"); } catch { }
    }
}

using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools > The Last Expedition > Balance > Apply Balance Spec
/// Writes the balance spec's numbers onto the prefabs and onto every animal / weapon in the open scenes
/// (the Animal Brush gives each painted animal its own health, so the scene copies need it too).
/// Safe to run again: it only sets these numbers, nothing is rebuilt or moved.
/// </summary>
public static class BalanceSpecSetup
{
    // Weapon fallbacks on the animals: used when the hitting item has no Attack Power of its own
    // (the stone axe in the first-person hand, a spear without a value...).
    const float SurvivalAxeDamage = 27f;   // spec 24-30
    const float SpearThrust = 25f;         // spec 22-28
    const float SpearThrown = 38f;         // spec 34-42

    [MenuItem("Tools/The Last Expedition/Balance/Apply Balance Spec")]
    public static void Apply()
    {
        var log = new List<string>();
        int prefabs = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (path.StartsWith("Packages")) continue;
            GameObject root = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (root == null || !Relevant(root)) continue;
            GameObject edit = PrefabUtility.LoadPrefabContents(path);
            bool changed = false;
            try
            {
                foreach (MonoBehaviour mb in edit.GetComponentsInChildren<MonoBehaviour>(true)) changed |= ApplyTo(mb, edit.name);
                if (changed) { PrefabUtility.SaveAsPrefabAsset(edit, path); prefabs++; log.Add(path); }
            }
            finally { PrefabUtility.UnloadPrefabContents(edit); }
        }

        int sceneObjects = 0;
        for (int i = 0; i < EditorSceneManager.sceneCount; i++)
        {
            var scene = EditorSceneManager.GetSceneAt(i);
            if (!scene.isLoaded) continue;
            bool dirty = false;
            foreach (GameObject go in scene.GetRootGameObjects())
                foreach (MonoBehaviour mb in go.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    if (mb == null) continue;
                    GameObject owner = PrefabUtility.GetOutermostPrefabInstanceRoot(mb.gameObject);
                    if (ApplyTo(mb, owner != null ? owner.name : mb.gameObject.name)) { sceneObjects++; dirty = true; }
                }
            if (dirty) EditorSceneManager.MarkSceneDirty(scene);
        }

        foreach (var (recipe, uses) in new[] { ("Axe", 50), ("Spear", 45) })
        {
            var r = AssetDatabase.LoadAssetAtPath<ScriptableObject>($"Assets/Resources/Building/Recipes/{recipe}.asset");
            if (r == null) continue;
            var so = new SerializedObject(r);
            if (Set(so, "durability", uses)) { so.ApplyModifiedPropertiesWithoutUndo(); EditorUtility.SetDirty(r); log.Add($"Recipe {recipe}: durability {uses}"); }
        }
        AssetDatabase.SaveAssets();

        string msg = $"Balance spec applied: {prefabs} prefabs, {sceneObjects} scene objects. Save the scene to keep the scene changes.";
        Debug.Log("[Balance] " + msg + "\n" + string.Join("\n", log));
        if (!Application.isBatchMode && !SessionState.GetBool("TLE.QuietDialogs", false))
            EditorUtility.DisplayDialog("Balance Spec", msg, "OK");
    }

    static bool Relevant(GameObject root)
    {
        foreach (MonoBehaviour mb in root.GetComponentsInChildren<MonoBehaviour>(true))
            if (mb != null && Kind(mb) != null) return true;
        return false;
    }

    static string Kind(MonoBehaviour mb)
    {
        switch (mb)
        {
            case SnakeAI _: return "snake";
            case LeopardAI _: return "leopard";
            case AlligatorAI _: return "alligator";
            case PreyAI _: return "prey";
            case PerchedBirdAI _: return "bird";
            case SpearObject _: return "spear";
            case MacheteObject _: return null;
            case ToolObject _: return null;
            case FireaxeObject _: return "fireaxe";
            case VideoCameraObject _: return "camera";
            case tourchObject t: return t.usesBatteries ? "flashlight" : null;
            default: return null;
        }
    }

    /// <summary>Sets this component's spec numbers. True when something changed.</summary>
    static bool ApplyTo(MonoBehaviour mb, string name)
    {
        string kind = Kind(mb);
        if (kind == null) return false;
        var so = new SerializedObject(mb);
        bool c = false;
        string n = name.ToLowerInvariant();
        void Health(float h) { c |= Set(so, "maxHealth", h); c |= Set(so, "health", h); }
        void Fallbacks() { c |= Set(so, "swingDamage", SurvivalAxeDamage); c |= Set(so, "stabDamage", SpearThrust); c |= Set(so, "thrownDamage", SpearThrown); }

        switch (kind)
        {
            case "bird": Health(14f); Fallbacks(); break;                                   // spec 12-15
            case "prey":
                if (n.Contains("crab")) Health(22f);                                       // 20-25
                else if (n.Contains("frog")) Health(10f);                                  // 10
                else if (n.Contains("capybara")) Health(70f);                              // 65-75
                else if (n.Contains("deer")) Health(88f);                                  // 80-95
                Fallbacks(); break;
            case "snake":
                Health(28f); Fallbacks();                                                  // 25-30
                c |= Set(so, "attackDamage", 12f);                                         // 10-14
                c |= Set(so, "venomSeconds", 300f); c |= Set(so, "venomHealthPerMinute", 4f); c |= Set(so, "venomWaterPerMinute", 5f);
                break;
            case "leopard":
                Health(150f); Fallbacks();                                                 // 140-160, hits 26-35
                c |= Set(so, "swipeDamage", 26f); c |= Set(so, "lungeDamage", 30f); c |= Set(so, "slamDamage", 33f); c |= Set(so, "pounceDamage", 35f);
                break;
            case "alligator":
                Health(195f); Fallbacks();                                                 // 180-210, hits 32-42
                c |= Set(so, "snapDamage", 32f); c |= Set(so, "tailDamage", 35f); c |= Set(so, "biteDamage", 40f); c |= Set(so, "lungeDamage", 42f);
                break;
            case "spear": c |= SetLiftable(mb, 25f, 45); break;                            // 22-28, 45 uses
            case "fireaxe": c |= SetLiftable(mb, 42f, 85); break;                          // 38-46, 85 uses
            case "camera": c |= Set(so, "secondsPerBattery", 1500f); c |= Set(so, "batteryFill", 0.5f); break;
            case "flashlight": c |= Set(so, "batteryTime", 1410f); c |= Set(so, "batteryFill", 0.5f); break;
        }
        if (c) so.ApplyModifiedPropertiesWithoutUndo();
        return c;
    }

    static bool SetLiftable(MonoBehaviour mb, float attack, int uses)
    {
        LiftableObject l = mb.GetComponentInParent<LiftableObject>();
        if (l == null) l = mb.GetComponent<LiftableObject>();
        if (l == null) return false;
        var so = new SerializedObject(l);
        bool c = Set(so, "attackPower", attack) | Set(so, "maxDurability", uses);
        if (c) so.ApplyModifiedPropertiesWithoutUndo();
        return c;
    }

    static bool Set(SerializedObject so, string field, float value)
    {
        SerializedProperty p = so.FindProperty(field);
        if (p == null) return false;
        if (p.propertyType == SerializedPropertyType.Integer) { if (p.intValue == Mathf.RoundToInt(value)) return false; p.intValue = Mathf.RoundToInt(value); return true; }
        if (p.propertyType != SerializedPropertyType.Float || Mathf.Approximately(p.floatValue, value)) return false;
        p.floatValue = value;
        return true;
    }
}

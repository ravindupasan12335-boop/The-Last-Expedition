using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Tools > The Last Expedition > Performance > Thin Out Shipwreck Beach Animals.
/// 62 animals were painted within 80 m of the shipwreck (19 crabs, 15 geese, 14 eagles, 13 falcons, 1 snake):
/// together ~8 ms of CPU a frame there. This keeps an even spread of them (KeepEvery) and moves the rest, switched
/// off, under the scene root "Removed - Shipwreck Beach Animals (performance)" so they can be dragged back.
/// Safe to rerun (only active animals near the wreck are counted). Undo works.
/// </summary>
static class TLEThinShipwreckAnimals
{
    static readonly Vector3 Wreck = new Vector3(579f, 14f, 10f);
    const float Radius = 80f;
    const string HolderName = "Removed - Shipwreck Beach Animals (performance)";

    // keep 1 of every N of each kind
    static readonly Dictionary<string, int> KeepEvery = new Dictionary<string, int>
    {
        { "Crab", 2 }, { "Goose", 3 }, { "Eagle", 3 }, { "Falcon", 3 },
    };

    [MenuItem("Tools/The Last Expedition/Performance/Thin Out Shipwreck Beach Animals")]
    static void Run()
    {
        var scene = SceneManager.GetActiveScene();
        var roots = new List<GameObject>();
        foreach (var a in scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Animator>(false)))
        {
            if (a.GetComponentInParent<CreatureRagdoll>(true) == null) continue;
            var root = PrefabUtility.GetNearestPrefabInstanceRoot(a.gameObject) ?? a.transform.root.gameObject;
            Vector3 p = root.transform.position;
            if (new Vector2(p.x - Wreck.x, p.z - Wreck.z).magnitude > Radius) continue;
            if (!roots.Contains(root)) roots.Add(root);
        }

        GameObject holder = scene.GetRootGameObjects().FirstOrDefault(g => g.name == HolderName);
        if (holder == null)
        {
            holder = new GameObject(HolderName);
            Undo.RegisterCreatedObjectUndo(holder, "Thin out animals");
        }
        holder.SetActive(false);

        var report = new List<string>();
        foreach (var g in roots.GroupBy(Kind))
        {
            if (!KeepEvery.TryGetValue(g.Key, out int every)) { report.Add($"{g.Key}: kept all {g.Count()}"); continue; }
            // sort around the wreck so the kept ones are spread out, not bunched
            var list = g.OrderBy(r => Mathf.Atan2(r.transform.position.z - Wreck.z, r.transform.position.x - Wreck.x)).ToList();
            int removed = 0;
            for (int i = 0; i < list.Count; i++)
            {
                if (i % every == 0) continue;
                Undo.SetTransformParent(list[i].transform, holder.transform, "Thin out animals");
                removed++;
            }
            report.Add($"{g.Key}: kept {list.Count - removed} of {list.Count}");
        }
        EditorSceneManager.MarkSceneDirty(scene);
        string msg = "Thin Out Shipwreck Beach Animals: " + string.Join("; ", report) + ". Save the scene to keep it.";
        Debug.Log(msg);
        System.IO.Directory.CreateDirectory("Temp/Perf");
        System.IO.File.WriteAllText("Temp/Perf/thin-animals.txt", msg);
    }

    static string Kind(GameObject root)
    {
        var src = PrefabUtility.GetCorrespondingObjectFromSource(root);
        string n = src != null ? src.name : root.name;
        int i = n.IndexOf(" ("); return i > 0 ? n.Substring(0, i) : n;
    }
}

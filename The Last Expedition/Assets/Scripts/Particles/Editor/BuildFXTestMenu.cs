using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Test buttons for the building effects (Tools > Particles > Building Test). All work in Play mode.
///   Place Blueprint      - drops the campfire blueprint where the Scene view looks (with the placing dust puff)
///   Fill Next Piece      - fills the next piece of the selected / nearest blueprint, no items needed
///                          (sticks give wood bits, stones give stone bits; the last piece finishes it)
///   Place Test Shelter   - a stand-in shelter made of wood and palm leaves (change to banana leaves on its Built From)
///   Collapse Selected    - breaks the selected structure (or the nearest built one) with debris and a dust cloud
/// </summary>
public static class BuildFXTestMenu
{
    const string CampfireGhost = "Assets/Prefabs/Building/Campfire_Ghost.prefab";

    [MenuItem("Tools/Particles/Building Test/Place Blueprint (Play mode)", false, 40)]
    static void PlaceBlueprint()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CampfireGhost);
        if (prefab == null) { Debug.LogWarning("Building test: no campfire blueprint at " + CampfireGhost); return; }
        Vector3 at = GroundInView();
        var ghost = Object.Instantiate(prefab, at, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
        ghost.name = "Campfire (Blueprint, test)";
        var gb = ghost.GetComponent<GhostBuilding>();
        if (gb != null && gb.finalPrefab == null)
            gb.finalPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Building/Campfire_Final.prefab");
        BuildFX.Placed(ghost);
        Selection.activeGameObject = ghost;
    }

    [MenuItem("Tools/Particles/Building Test/Fill Next Piece (Play mode)", false, 41)]
    static void FillNextPiece()
    {
        GhostBuilding gb = Selection.activeGameObject != null ? Selection.activeGameObject.GetComponentInParent<GhostBuilding>() : null;
        if (gb == null) gb = Nearest<GhostBuilding>();
        if (gb == null) { Debug.Log("Building test: no blueprint in the scene. Use Place Blueprint first."); return; }
        foreach (var slot in gb.GetComponentsInChildren<GhostSlot>(true))
        {
            if (slot.isFilled) continue;
            slot.TryInsertItem(slot.requiredItemID);
            return;
        }
    }

    [MenuItem("Tools/Particles/Building Test/Place Test Shelter (Play mode)", false, 42)]
    static void PlaceTestShelter()
    {
        Vector3 at = GroundInView();
        var shelter = new GameObject("Test Shelter (particles)");
        shelter.transform.position = at;
        shelter.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);

        Shader lit = Shader.Find("Universal Render Pipeline/Lit");
        var woodMat = new Material(lit) { name = "Test Shelter Wood" };
        woodMat.SetColor("_BaseColor", new Color(0.45f, 0.33f, 0.21f));
        var leafMat = new Material(lit) { name = "Test Shelter Palm Leaf" };
        leafMat.SetColor("_BaseColor", new Color(0.5f, 0.52f, 0.24f));

        void Part(string n, Vector3 pos, Vector3 scale, Vector3 euler, Material m)
        {
            var p = GameObject.CreatePrimitive(PrimitiveType.Cube);
            p.name = n;
            p.transform.SetParent(shelter.transform, false);
            p.transform.localPosition = pos;
            p.transform.localScale = scale;
            p.transform.localEulerAngles = euler;
            p.GetComponent<Renderer>().sharedMaterial = m;
        }
        // A lean-to: two front poles, two short back poles, a crossbar and a sloping roof of leaves
        Part("Pole", new Vector3(-0.9f, 0.8f, 0.7f), new Vector3(0.08f, 1.6f, 0.08f), Vector3.zero, woodMat);
        Part("Pole", new Vector3(0.9f, 0.8f, 0.7f), new Vector3(0.08f, 1.6f, 0.08f), Vector3.zero, woodMat);
        Part("Pole", new Vector3(-0.9f, 0.3f, -0.7f), new Vector3(0.08f, 0.6f, 0.08f), Vector3.zero, woodMat);
        Part("Pole", new Vector3(0.9f, 0.3f, -0.7f), new Vector3(0.08f, 0.6f, 0.08f), Vector3.zero, woodMat);
        Part("Crossbar", new Vector3(0f, 1.6f, 0.7f), new Vector3(1.9f, 0.07f, 0.07f), Vector3.zero, woodMat);
        Part("Roof", new Vector3(0f, 1.1f, 0f), new Vector3(2f, 0.06f, 1.75f), new Vector3(-35f, 0f, 0f), leafMat);

        var from = shelter.AddComponent<BuiltFrom>();
        for (int i = 0; i < 6; i++) from.Add(BuildFX.Stuff.Wood, woodMat.GetColor("_BaseColor"));
        for (int i = 0; i < 8; i++) from.Add(BuildFX.Stuff.PalmLeaf, leafMat.GetColor("_BaseColor"));

        BuildFX.Placed(shelter);
        Selection.activeGameObject = shelter;
        Debug.Log("Test shelter placed (wood + palm leaves). Collapse it with Tools > Particles > Building Test > Collapse Selected. " +
                  "For banana leaves, change the leaf entry on its Built From component to Banana Leaf first.", shelter);
    }

    [MenuItem("Tools/Particles/Building Test/Collapse Selected (Play mode)", false, 43)]
    static void CollapseSelected()
    {
        GameObject target = null;
        if (Selection.activeGameObject != null)
        {
            var from = Selection.activeGameObject.GetComponentInParent<BuiltFrom>();
            target = from != null ? from.gameObject : Selection.activeGameObject.transform.root.gameObject;
        }
        if (target == null) { var from = Nearest<BuiltFrom>(); if (from != null) target = from.gameObject; }
        if (target == null) { Debug.Log("Building test: select the structure to collapse (or build / place a test one first)."); return; }
        BuildFX.Collapse(target, true);
    }

    [MenuItem("Tools/Particles/Building Test/Place Blueprint (Play mode)", true)]
    [MenuItem("Tools/Particles/Building Test/Fill Next Piece (Play mode)", true)]
    [MenuItem("Tools/Particles/Building Test/Place Test Shelter (Play mode)", true)]
    [MenuItem("Tools/Particles/Building Test/Collapse Selected (Play mode)", true)]
    static bool PlayModeOnly() => Application.isPlaying;

    static Vector3 GroundInView()
    {
        var view = SceneView.lastActiveSceneView;
        Vector3 at = view != null ? view.pivot : Vector3.zero;
        Camera cam = Camera.main;
        if (cam != null && Physics.Raycast(cam.transform.position, cam.transform.forward, out RaycastHit aim, 8f, ~(1 << 2), QueryTriggerInteraction.Ignore))
            at = aim.point;                                     // where the player is looking, when close enough
        else if (Physics.Raycast(at + Vector3.up * 200f, Vector3.down, out RaycastHit hit, 400f, ~(1 << 2), QueryTriggerInteraction.Ignore))
            at = hit.point;
        return at;
    }

    static T Nearest<T>() where T : Component
    {
        Vector3 from = Camera.main != null ? Camera.main.transform.position : Vector3.zero;
        T best = null;
        float bestD = float.MaxValue;
        foreach (var c in Object.FindObjectsByType<T>(FindObjectsSortMode.None))
        {
            float d = (c.transform.position - from).sqrMagnitude;
            if (d < bestD) { bestD = d; best = c; }
        }
        return best;
    }
}

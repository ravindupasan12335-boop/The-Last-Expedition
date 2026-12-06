using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools > The Last Expedition > Radio Quest > Place Facility Loot (open scene)
///
/// Scatters weapons, tools and supplies for the radio mission around the facility in MAP_Udula, under a
/// "Facility Loot" root (rebuilt each run, so rerun it to reshuffle - change Seed below for another layout):
///   radio station (the PF_ResearchStation nearest the radio)
///       ground floor: screwdriver, cable, food, medical, battery, lighter, flare ammo
///       first floor:  duct tape, machete, canteen, medical
///   second station (if within 60 m)
///       ground floor: spanner, wrench, bolts, nuts, fire axe, food, matches, rope
///       first floor:  hammer, splint, medical
///   camp (tents / water tower, "Facility Props (Camp)"): axe, spear, torch, sticks, canteen, food, bolts, flare ammo
/// Items are dropped onto the floor / ground with a raycast and a random turn. Report: Temp/FacilityLootPlacer.txt
/// </summary>
public static class FacilityLootPlacer
{
    const string RootName = "Facility Loot";
    const string Items = "Assets/PREFABS/Game Items/";
    const int Seed = 1207;

    enum Zone { RadioGround, RadioFirst, OtherGround, OtherFirst, Camp }

    static readonly (Zone zone, string prefab)[] Loot =
    {
        (Zone.RadioGround, Items + "Screwdriver_Tool.prefab"),
        (Zone.RadioGround, Items + "Cable.prefab"),
        (Zone.RadioGround, Items + "Canned Food.prefab"),
        (Zone.RadioGround, Items + "Medical Supplies.prefab"),
        (Zone.RadioGround, Items + "Battery.prefab"),
        (Zone.RadioGround, Items + "Lighter.prefab"),
        (Zone.RadioGround, Items + "Flare Ammo.prefab"),

        (Zone.RadioFirst, Items + "DuctTape_Item.prefab"),
        (Zone.RadioFirst, Items + "machete_Machete.prefab"),
        (Zone.RadioFirst, Items + "Canteen.prefab"),
        (Zone.RadioFirst, Items + "Medical Supplies 1.prefab"),

        (Zone.OtherGround, Items + "Spanner_Tool.prefab"),
        (Zone.OtherGround, Items + "Wrench_Tool.prefab"),
        (Zone.OtherGround, Items + "Bolt_Item.prefab"),
        (Zone.OtherGround, Items + "Nut_Item.prefab"),
        (Zone.OtherGround, Items + "FireAxe.prefab"),
        (Zone.OtherGround, Items + "Food 1.prefab"),
        (Zone.OtherGround, Items + "Matches.prefab"),
        (Zone.OtherGround, "Assets/PREFABS/Crafted/Rope.prefab"),

        (Zone.OtherFirst, Items + "Hammer_Tool.prefab"),
        (Zone.OtherFirst, Items + "Splint.prefab"),
        (Zone.OtherFirst, Items + "Medical Supplies 2.prefab"),

        (Zone.Camp, Items + "Axe.prefab"),
        (Zone.Camp, "Assets/PREFABS/WorldObjects/Spear.prefab"),
        (Zone.Camp, Items + "FireTorch_Tool.prefab"),
        (Zone.Camp, "Assets/PREFABS/Wood_Stick.prefab"),
        (Zone.Camp, "Assets/PREFABS/Wood_Stick.prefab"),
        (Zone.Camp, "Assets/PREFABS/Wood_Stick.prefab"),
        (Zone.Camp, Items + "Canteen.prefab"),
        (Zone.Camp, Items + "Food 2.prefab"),
        (Zone.Camp, Items + "Bolt_Item.prefab"),
        (Zone.Camp, Items + "Flare Ammo.prefab"),
        (Zone.Camp, Items + "Canned Food.prefab"),
    };

    class Station
    {
        public Transform t;
        public Bounds lb;     // local bounds
        public float k;       // local units per metre
        public bool longIsX;
    }

    [MenuItem("Tools/The Last Expedition/Radio Quest/Place Facility Loot (open scene)")]
    public static void Run()
    {
        if (EditorApplication.isPlaying) { EditorUtility.DisplayDialog("Facility Loot", "Exit Play mode first.", "OK"); return; }
        var log = new StringBuilder();
        string result;
        try { result = Place(log); }
        catch (System.Exception e) { result = "Error: " + e.Message; log.AppendLine(e.ToString()); }
        File.WriteAllText("Temp/FacilityLootPlacer.txt", log.ToString());
        Debug.Log("[Facility Loot] " + result + "\n" + log);
        EditorUtility.DisplayDialog("Facility Loot", result + "\n\nCheck the items, move any you like, then save the scene (Ctrl+S).", "OK");
    }

    static string Place(StringBuilder log)
    {
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        foreach (GameObject go in scene.GetRootGameObjects())
            if (go.name == RootName) Undo.DestroyObjectImmediate(go);

        // ---- the stations, nearest the radio first
        var stations = new List<Transform>();
        foreach (Transform t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            if (t.name.StartsWith("PF_ResearchStation") && (t.parent == null || !t.parent.name.StartsWith("PF_ResearchStation")))
                stations.Add(t);
        if (stations.Count == 0) return "No PF_ResearchStation in the open scene.";
        RadioQuestPart radioPart = RadioQuestPart.Find("Panel");
        Vector3 near = radioPart != null ? radioPart.transform.position : stations[0].position;
        stations.Sort((a, b) => (a.position - near).sqrMagnitude.CompareTo((b.position - near).sqrMagnitude));
        Station radio = Measure(stations[0]);
        Station other = stations.Count > 1 && (stations[1].position - stations[0].position).magnitude < 60f ? Measure(stations[1]) : null;
        log.AppendLine($"radio station: {radio.t.name}" + (other != null ? $", second station: {other.t.name}" : ", no second station nearby"));

        // ---- the camp area
        GameObject camp = GameObject.Find("Facility Props (Camp)");
        Bounds campB;
        if (camp != null) campB = WorldBounds(camp);
        else { campB = new Bounds(radio.t.position, new Vector3(40f, 10f, 40f)); log.AppendLine("no 'Facility Props (Camp)' - using 40 m around the station"); }
        var obstacles = new List<Bounds>();
        if (camp != null) foreach (Transform ch in camp.transform) { Bounds b = WorldBounds(ch.gameObject); if (b.size != Vector3.zero) obstacles.Add(b); }
        foreach (Transform s in stations) obstacles.Add(WorldBounds(s.gameObject));

        var root = new GameObject(RootName);
        Undo.RegisterCreatedObjectUndo(root, "Facility Loot");
        root.transform.position = radio.t.position;
        var parents = new Dictionary<Zone, Transform>();
        foreach (Zone z in System.Enum.GetValues(typeof(Zone)))
        {
            var g = new GameObject(z.ToString()); g.transform.SetParent(root.transform, false);
            parents[z] = g.transform;
        }

        Physics.SyncTransforms();
        var rng = new System.Random(Seed);
        var placed = new List<Vector3>();
        int ok = 0, missing = 0, failed = 0;

        foreach (var (zone, path) in Loot)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null) { log.AppendLine($"  MISSING {path}"); missing++; continue; }
            Zone z = zone;
            Station st = z == Zone.RadioGround || z == Zone.RadioFirst ? radio : other;
            if (st == null && z != Zone.Camp) { z = z == Zone.OtherFirst ? Zone.RadioFirst : Zone.RadioGround; st = radio; }

            bool done = false;
            for (int attempt = 0; attempt < 40 && !done; attempt++)
            {
                Vector3 point, normal;
                bool hit = z == Zone.Camp
                    ? CampPoint(rng, campB, obstacles, out point, out normal)
                    : StationPoint(rng, st, z == Zone.RadioFirst || z == Zone.OtherFirst, out point, out normal);
                if (!hit) continue;
                bool crowded = false;
                foreach (Vector3 p in placed) if ((p - point).sqrMagnitude < 0.8f * 0.8f) { crowded = true; break; }
                if (crowded) continue;

                var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                Undo.RegisterCreatedObjectUndo(inst, "Facility Loot");
                inst.transform.SetParent(parents[z], true);
                inst.transform.rotation = Quaternion.FromToRotation(Vector3.up, normal) * Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f) * prefab.transform.rotation;
                inst.transform.position = point;
                Bounds ib = WorldBounds(inst);
                if (ib.size != Vector3.zero) inst.transform.position += Vector3.up * (point.y - ib.min.y + 0.02f);   // rest on the surface
                placed.Add(point);
                log.AppendLine($"  {z,-12} {prefab.name} at {point}");
                ok++; done = true;
            }
            if (!done) { log.AppendLine($"  no free spot for {prefab.name} in {z}"); failed++; }
        }

        EditorSceneManager.MarkSceneDirty(scene);
        Selection.activeGameObject = root;
        return $"Placed {ok} items around the facility" + (missing > 0 ? $", {missing} prefabs missing" : "") + (failed > 0 ? $", {failed} without a free spot" : "") + ".";
    }

    static Station Measure(Transform t)
    {
        var s = new Station { t = t };
        bool any = false;
        foreach (Renderer r in t.GetComponentsInChildren<Renderer>())
        {
            Bounds wb = r.bounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 c = new Vector3(i % 2 == 0 ? wb.min.x : wb.max.x, (i / 2) % 2 == 0 ? wb.min.y : wb.max.y, i / 4 == 0 ? wb.min.z : wb.max.z);
                Vector3 p = t.InverseTransformPoint(c);
                if (!any) { s.lb = new Bounds(p, Vector3.zero); any = true; } else s.lb.Encapsulate(p);
            }
        }
        s.longIsX = s.lb.size.x >= s.lb.size.z;
        s.k = Mathf.Max(s.lb.size.x, s.lb.size.z) / 21.2f;   // the station is ~21.2 m long with the roof overhang
        if (s.k < 0.2f || s.k > 5f) s.k = 1f;
        return s;
    }

    /// <summary>A random spot on the floor inside the station (interior ~19 x 8 m, floors at 0.6 and 3.6 m).</summary>
    static bool StationPoint(System.Random rng, Station s, bool firstFloor, out Vector3 point, out Vector3 normal)
    {
        point = normal = Vector3.zero;
        float along = Lerp(rng, -8.8f, 8.8f), across = Lerp(rng, -3.4f, 3.4f);
        float floor = firstFloor ? 3.6f : 0.6f;
        Vector3 local = new Vector3(s.lb.center.x, s.lb.min.y + (floor + 1.3f) * s.k, s.lb.center.z);
        if (s.longIsX) { local.x += along * s.k; local.z += across * s.k; } else { local.z += along * s.k; local.x += across * s.k; }
        Vector3 start = s.t.TransformPoint(local);
        float metre = s.t.lossyScale.y * s.k;
        // through the stairwell hole the ray misses the first floor and is too short to reach the ground floor
        if (!Physics.Raycast(start, -s.t.up, out RaycastHit hit, 2.2f * metre, ~0, QueryTriggerInteraction.Ignore)) return false;
        if (hit.normal.y < 0.75f || !Usable(hit)) return false;
        if (hit.point.y > start.y - 0.3f * metre) return false;   // floor or a table, not on top of a machine / shelf
        point = hit.point; normal = hit.normal;
        return true;
    }

    /// <summary>A random spot on open ground in the camp, not under or inside a tent / prop.</summary>
    static bool CampPoint(System.Random rng, Bounds area, List<Bounds> obstacles, out Vector3 point, out Vector3 normal)
    {
        point = normal = Vector3.zero;
        Vector3 xz = new Vector3(Lerp(rng, area.min.x - 3f, area.max.x + 3f), 0f, Lerp(rng, area.min.z - 3f, area.max.z + 3f));
        foreach (Bounds b in obstacles)
            if (xz.x > b.min.x - 0.4f && xz.x < b.max.x + 0.4f && xz.z > b.min.z - 0.4f && xz.z < b.max.z + 0.4f) return false;
        Vector3 start = new Vector3(xz.x, area.max.y + 20f, xz.z);
        if (!Physics.Raycast(start, Vector3.down, out RaycastHit hit, 200f, ~0, QueryTriggerInteraction.Ignore)) return false;
        if (hit.normal.y < 0.8f || !Usable(hit)) return false;
        if (!(hit.collider is TerrainCollider))
        {
            Terrain t = Terrain.activeTerrain;
            if (t != null && Mathf.Abs(hit.point.y - t.SampleHeight(hit.point) - t.transform.position.y) > 0.3f) return false;   // on top of something
        }
        if (hit.point.y < area.min.y - 1.5f) return false;   // down by the water
        point = hit.point; normal = hit.normal;
        return true;
    }

    static bool Usable(RaycastHit hit) =>
        hit.collider.GetComponentInParent<RadioQuestPart>() == null &&
        hit.collider.GetComponentInParent<Cube_Player_Movement>() == null &&
        hit.collider.GetComponentInParent<Rigidbody>() == null;   // not on top of another loose item

    static float Lerp(System.Random rng, float a, float b) => a + (float)rng.NextDouble() * (b - a);

    static Bounds WorldBounds(GameObject go)
    {
        Renderer[] rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
        Bounds b = rs[0].bounds;
        foreach (Renderer r in rs) b.Encapsulate(r.bounds);
        return b;
    }
}

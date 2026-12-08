using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Quest 2 "Answer the call": the walkie-talkie item and its two signal spots.
///   Build Walkie Talkie Item   - assembles SM_WalkieTalkie_empty + _battery + _ShortAntenna (textured M_WalkieTalkie)
///                                into Assets/PREFABS/Game Items/Walkie Talkie.prefab (hand item, hotbar) and gives
///                                "Walkie Talkie" its inventory icon (ItemIconsSetup).
///   Place Walkie Talkie On Radio Desk (open scene) - puts one beside the quest radio (replaces an earlier one).
///   Add Signal Point At Scene View 1 / 2 - drops the signal spot where the Scene view is looking (ground below
///                                its centre). Run it once for each place; running it again moves that spot.
/// Report: Temp/WalkieTalkieSetup.txt. Save the scene yourself (Ctrl+S).
/// </summary>
public static class WalkieTalkieSetup
{
    const string Models = "Assets/Building/FacilityProps/Models/";
    const string PrefabPath = "Assets/PREFABS/Game Items/Walkie Talkie.prefab";
    const string ItemName = "Walkie Talkie";
    const string Menu = "Tools/The Last Expedition/Walkie Talkie/";

    [MenuItem(Menu + "Build Walkie Talkie Item")]
    public static void Build()
    {
        var log = new StringBuilder();
        GameObject root = Assemble(log);
        if (!AssetDatabase.IsValidFolder("Assets/PREFABS/Game Items")) AssetDatabase.CreateFolder("Assets/PREFABS", "Game Items");
        PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        Object.DestroyImmediate(root);
        log.AppendLine("saved " + PrefabPath);

        ItemIconsSetup.Run();
        var data = AssetDatabase.LoadAssetAtPath<InventoryItemData>($"Assets/Resources/Items/{ItemName}.asset");
        if (data != null)
        {
            if (string.IsNullOrWhiteSpace(data.description)) data.description = "A military field radio. Base Camp will call on it - find open ground.";
            EditorUtility.SetDirty(data);
            log.AppendLine("icon: " + (data.icon != null ? data.icon.name : "MISSING"));
        }
        else log.AppendLine("no item data for " + ItemName);
        AssetDatabase.SaveAssets();
        Report(log);
    }

    static GameObject Assemble(StringBuilder log)
    {
        var root = new GameObject(ItemName);
        var model = new GameObject("Model").transform;
        model.SetParent(root.transform, false);
        GameObject body = Part("SM_WalkieTalkie_empty", model);
        GameObject battery = Part("SM_WalkieTalkie_battery", model);
        GameObject antenna = Part("SM_WalkieTalkie_ShortAntenna", model);

        // the body's height axis (its longest side, pointing away from the battery) and front (the flat screen plate)
        Bounds bb = LocalBounds(model, body);
        Vector3 up = Longest(bb.size);
        if (Vector3.Dot(bb.center - LocalBounds(model, battery).center, up) < 0f) up = -up;
        Transform plate = FindDeep(body.transform, "HandheltRadio.025_low.004");
        Vector3 front = plate != null ? Flatten(model.InverseTransformPoint(Center(plate)) - bb.center, up) : Vector3.zero;
        if (front.sqrMagnitude < 1e-6f) front = Vector3.Cross(up, Vector3.right).sqrMagnitude > 0.1f ? Vector3.Cross(Vector3.right, up) : Vector3.forward;
        front = Snap(front);

        // antenna on the knob at the top-left (the part with the highest top, above the body's left side)
        Transform knob = FindDeep(body.transform, "HandheltRadio.019_low.004");
        Vector3 top = knob != null ? model.InverseTransformPoint(Center(knob)) : bb.center;
        Vector3 along = Flatten(top, up) + up * (Vector3.Dot(bb.center, up) + Vector3.Dot(bb.extents, Abs(up)) - 0.005f);
        antenna.transform.localPosition = along;
        log.AppendLine($"up {up} front {front} antenna at {along} (body {bb.size})");

        // model upright (+Y) with the screen facing -Z, so it faces the camera in the hand
        model.localRotation = Quaternion.Inverse(Quaternion.LookRotation(-front, up));
        Bounds all = LocalBounds(root.transform, model.gameObject);
        model.localPosition = -new Vector3(all.center.x, all.min.y, all.center.z);   // pivot at the bottom centre

        var rb = root.AddComponent<Rigidbody>();
        rb.mass = 0.8f;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        Bounds b = LocalBounds(root.transform, body);   // body + battery only: the thin antenna doesn't push things
        Bounds bat = LocalBounds(root.transform, battery);
        b.Encapsulate(bat);
        var box = root.AddComponent<BoxCollider>();
        box.center = b.center; box.size = b.size;
        var ant = root.AddComponent<CapsuleCollider>();
        Bounds ab = LocalBounds(root.transform, antenna);
        ant.direction = 1; ant.center = ab.center; ant.height = ab.size.y; ant.radius = 0.012f;

        var lift = root.AddComponent<LiftableObject>();
        lift.objectName = ItemName;
        lift.weight = 0.8f;
        lift.holdInHand = true;
        lift.handPosition = new Vector3(0.19f, -0.3f, 0.5f);
        lift.handPositionWithAxe = new Vector3(-0.21f, -0.3f, 0.5f);
        lift.handEuler = new Vector3(-10f, -20f, 6f);   // screen (-Z) towards the camera
        lift.maxSizeInHand = 0f;
        root.AddComponent<AudioSource>();
        root.AddComponent<WalkieTalkieItem>();
        return root;
    }

    [MenuItem(Menu + "Place Walkie Talkie On Radio Desk (open scene)")]
    public static void PlaceOnDesk()
    {
        if (EditorApplication.isPlaying) { EditorUtility.DisplayDialog("Walkie Talkie", "Exit Play mode first.", "OK"); return; }
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (prefab == null) { Build(); prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath); }
        RadioQuestPart panel = RadioQuestPart.Find("Panel");
        if (panel == null) { EditorUtility.DisplayDialog("Walkie Talkie", "No radio quest radio (RadioQuestPart 'Panel') in the open scene.", "OK"); return; }
        // the SM_Radio closest to the quest's service panel
        Transform radio = panel.transform; float best = 4f;
        foreach (Transform t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
        {
            if (!PrefabUtility.IsOutermostPrefabInstanceRoot(t.gameObject)) continue;
            if (!PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(t.gameObject).EndsWith("/SM_Radio.fbx")) continue;
            float d = Vector3.Distance(t.position, panel.transform.position);
            if (d < best) { best = d; radio = t; }
        }

        foreach (WalkieTalkieItem old in Object.FindObjectsByType<WalkieTalkieItem>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (old.name == ItemName + " (Radio Desk)") Undo.DestroyObjectImmediate(old.gameObject);

        // the radio stands on the desk: its bottom is the desk top. Try spots around it until one has desk under it.
        Bounds rb = WorldBounds(radio.gameObject);
        float deskY = rb.min.y;
        Vector3 right = Flatten(radio.right, Vector3.up).normalized, fwd = Flatten(radio.forward, Vector3.up).normalized;
        Vector3 side = right, spot = rb.center + right * 0.4f;
        float y = deskY;
        bool onDesk = false;
        foreach (Vector3 dir in new[] { right, -right, fwd, -fwd })
            foreach (float dist in new[] { 0.35f, 0.5f, 0.7f })
            {
                if (onDesk) break;
                Vector3 c = rb.center + dir * (Vector3.Dot(rb.extents, Abs(dir)) + dist);
                // the whole length (antenna side too) must be over the desk: check both ends along 'along'
                Vector3 along = Vector3.Cross(Vector3.up, dir).normalized;
                if (Desk(c, deskY) && Desk(c + along * 0.55f, deskY) && Desk(c + along * 0.05f, deskY)) { spot = c; side = along; onDesk = true; }
            }
        if (!onDesk) Debug.LogWarning("[Walkie Talkie] no desk surface found beside the radio - placed at the radio's base height; move it if needed.");

        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, radio.gameObject.scene);
        go.name = ItemName + " (Radio Desk)";
        Undo.RegisterCreatedObjectUndo(go, "Place Walkie Talkie");
        // lying on its back beside the radio, antenna pointing away from it, screen up
        go.transform.SetPositionAndRotation(new Vector3(spot.x, y + 0.03f, spot.z), Quaternion.LookRotation(Vector3.down, side));   // -Z (screen) up
        Bounds gb = WorldBounds(go);
        go.transform.position += Vector3.up * (y + 0.002f - gb.min.y);
        Selection.activeGameObject = go;
        EditorSceneManager.MarkSceneDirty(go.scene);
        Report(new StringBuilder($"walkie talkie placed at {go.transform.position} beside {radio.name} (desk top {deskY:F2}, on desk: {onDesk})\n"));
    }

    [MenuItem(Menu + "Add Signal Point At Scene View 1")]
    public static void Signal1() => AddSignal(1);
    [MenuItem(Menu + "Add Signal Point At Scene View 2")]
    public static void Signal2() => AddSignal(2);

    static readonly string[][] Lines =
    {
        new[] {
            "\"...Expedition, this is Base Camp. We hear you - barely.\"",
            "\"Your signal keeps breaking up. Get higher, find open ground and call again.\"",
            "\"...we'll keep this channel open. Base Camp out.\"" },
        new[] {
            "\"Expedition, Base Camp. Loud and clear now!\"",
            "\"We have your position. Weather's closing in, but a team is on its way.\"",
            "\"Stay alive out there. Base Camp out.\"" },
    };

    static void AddSignal(int n)
    {
        SceneView view = SceneView.lastActiveSceneView;
        if (view == null) { EditorUtility.DisplayDialog("Signal Point", "Open a Scene view and look at the place first.", "OK"); return; }
        string key = n == 1 ? RadioQuest.SignalOne : RadioQuest.SignalTwo;
        Vector3 p = view.pivot;
        Ray ray = new Ray(view.camera.transform.position, view.camera.transform.forward);
        if (Physics.Raycast(ray, out RaycastHit hit, 5000f, ~0, QueryTriggerInteraction.Ignore)) p = hit.point;
        if (Physics.Raycast(p + Vector3.up * 200f, Vector3.down, out RaycastHit down, 1000f, ~0, QueryTriggerInteraction.Ignore)) p = down.point;
        PlaceSignal(n, p);
    }

    /// <summary>Creates (or moves) signal point n at this spot, dropped onto the ground.</summary>
    internal static void PlaceSignal(int n, Vector3 p)
    {
        string key = n == 1 ? RadioQuest.SignalOne : RadioQuest.SignalTwo;
        if (Physics.Raycast(new Vector3(p.x, 2000f, p.z), Vector3.down, out RaycastHit ground, 4000f, ~0, QueryTriggerInteraction.Ignore)
            && Mathf.Abs(ground.point.y - p.y) > 50f) p = ground.point;   // far from the ground (e.g. no hit under the view): drop it
        foreach (Terrain t in Terrain.activeTerrains)
        {
            Vector3 tp = t.transform.position, ts = t.terrainData.size;
            if (p.x >= tp.x && p.x <= tp.x + ts.x && p.z >= tp.z && p.z <= tp.z + ts.z)
                p.y = Mathf.Max(p.y, t.SampleHeight(p) + tp.y);
        }

        WalkieSignalPoint point = null;
        foreach (WalkieSignalPoint s in Object.FindObjectsByType<WalkieSignalPoint>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (s.questKey == key) point = s;
        if (point == null)
        {
            Transform parent = GameObject.Find("Walkie Signal Points")?.transform;
            if (parent == null) { parent = new GameObject("Walkie Signal Points").transform; Undo.RegisterCreatedObjectUndo(parent.gameObject, "Signal Point"); }
            var go = new GameObject("Signal Point " + n);
            Undo.RegisterCreatedObjectUndo(go, "Signal Point");
            go.transform.SetParent(parent, true);
            point = go.AddComponent<WalkieSignalPoint>();
            point.questKey = key;
            point.lines = Lines[n - 1];
            point.placeName = n == 1 ? "The old building by the ravine" : "The big lake in the north";
            point.radius = 25f;
        }
        Undo.RecordObject(point.transform, "Signal Point");
        point.transform.position = p;
        Selection.activeGameObject = point.gameObject;
        EditorSceneManager.MarkSceneDirty(point.gameObject.scene);
        Report(new StringBuilder($"signal point {n} ({key}) at {p}\n"));
    }

    // ---------------------------------------------------------------- helpers
    /// <summary>Is there a solid surface at about desk height under this point?</summary>
    static bool Desk(Vector3 p, float deskY) =>
        Physics.Raycast(new Vector3(p.x, deskY + 0.3f, p.z), Vector3.down, out RaycastHit h, 0.45f, ~0, QueryTriggerInteraction.Ignore)
        && !h.collider.isTrigger && h.collider.GetComponentInParent<WalkieTalkieItem>() == null;

    static GameObject Part(string name, Transform parent)
    {
        var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(Models + name + ".fbx");
        var go = (GameObject)PrefabUtility.InstantiatePrefab(fbx);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = Vector3.zero;
        return go;
    }

    static Bounds LocalBounds(Transform space, GameObject of)
    {
        bool any = false; Bounds b = default;
        foreach (MeshFilter mf in of.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.sharedMesh == null) continue;
            Matrix4x4 m = space.worldToLocalMatrix * mf.transform.localToWorldMatrix;
            Bounds mb = mf.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 c = m.MultiplyPoint3x4(mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
                if (!any) { b = new Bounds(c, Vector3.zero); any = true; } else b.Encapsulate(c);
            }
        }
        return b;
    }

    static Bounds WorldBounds(GameObject go)
    {
        bool any = false; Bounds b = default;
        foreach (Renderer r in go.GetComponentsInChildren<Renderer>())
        { if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds); }
        return any ? b : new Bounds(go.transform.position, Vector3.zero);
    }

    static Vector3 Center(Transform t) { var r = t.GetComponent<Renderer>(); return r != null ? r.bounds.center : t.position; }
    static Transform FindDeep(Transform t, string name)
    {
        foreach (Transform c in t.GetComponentsInChildren<Transform>(true)) if (c.name == name) return c;
        return null;
    }
    static Vector3 Longest(Vector3 s) => s.x >= s.y && s.x >= s.z ? Vector3.right : s.y >= s.z ? Vector3.up : Vector3.forward;
    static Vector3 Abs(Vector3 v) => new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));
    static Vector3 Flatten(Vector3 v, Vector3 axis) => v - axis * Vector3.Dot(v, axis);
    static Vector3 Snap(Vector3 v)
    {
        Vector3 a = Abs(v);
        return a.x >= a.y && a.x >= a.z ? new Vector3(Mathf.Sign(v.x), 0, 0) : a.y >= a.z ? new Vector3(0, Mathf.Sign(v.y), 0) : new Vector3(0, 0, Mathf.Sign(v.z));
    }

    static void Report(StringBuilder log)
    {
        File.AppendAllText("Temp/WalkieTalkieSetup.txt", System.DateTime.Now.ToString("T") + "\n" + log);
        Debug.Log("[Walkie Talkie] " + log);
    }
}

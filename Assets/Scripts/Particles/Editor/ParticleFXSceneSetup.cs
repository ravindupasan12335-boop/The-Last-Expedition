using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Turns on every particle effect made so far in the open scene:
///   - Shore foam & spray along the ocean's edge     (a "Particle FX" object with ShorelineFoam)
///   - Rock splashes on rocks standing in the surf   (RockSplash on each rock that sticks out at the waterline)
///   - On the player: water dripping, footsteps, breath & sweat
///
/// Runs by itself once, the first time the MAP scene is open in the editor after this script arrives
/// (then save the scene to keep it). Run it again any time: Tools > Particles > Turn On All Effects In Open Scene.
/// It never adds anything twice and only adds (nothing is removed or changed). Undo works.
/// </summary>
[InitializeOnLoad]
public static class ParticleFXSceneSetup
{
    const string AutoDoneKey = "TheLastExpedition.ParticleFX.AutoTurnedOn.";
    const string AutoScene = "MAP";

    static readonly GroundSurface.Rule[] RockWords =
    {
        new GroundSurface.Rule("rock", SurfaceType.Stone),
        new GroundSurface.Rule("stone", SurfaceType.Stone),
        new GroundSurface.Rule("boulder", SurfaceType.Stone),
        new GroundSurface.Rule("cliff", SurfaceType.Stone),
        new GroundSurface.Rule("crag", SurfaceType.Stone),
    };

    static ParticleFXSceneSetup()
    {
        EditorApplication.delayCall += TryAutoTurnOn;
        EditorSceneManager.sceneOpened += (scene, mode) => EditorApplication.delayCall += TryAutoTurnOn;
    }

    static void TryAutoTurnOn()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
        var scene = EditorSceneManager.GetActiveScene();
        if (!scene.IsValid() || !scene.isLoaded || scene.name != AutoScene) return;
        string key = AutoDoneKey + scene.path;
        if (EditorPrefs.GetBool(key, false)) return;
        EditorPrefs.SetBool(key, true);

        string report = TurnOn();
        Debug.Log("Particle effects turned on in " + scene.name + ":\n" + report);
        EditorUtility.DisplayDialog("Particle effects turned on",
            "Everything made so far is now on in the " + scene.name + " scene:\n\n" + report + "\nSave the scene (Ctrl+S) to keep it.", "OK");
    }

    [MenuItem("Tools/Particles/Turn On All Effects In Open Scene", false, 0)]
    static void Menu()
    {
        string report = TurnOn();
        Debug.Log("Particle effects:\n" + report);
        EditorUtility.DisplayDialog("Particle effects", report + "\nSave the scene (Ctrl+S) to keep it.", "OK");
    }

    const string CampfirePrefab = "Assets/Prefabs/Building/Campfire_Final.prefab";

    /// <summary>
    /// Puts a burning campfire on the ground in the middle of the Scene view, to look at the fire, embers and smoke
    /// before the real campfire building is in the map. Uses the game's built campfire (it gets the particles by itself);
    /// if that prefab isn't there, an empty object with just the particles. Delete it when done (or Ctrl+Z).
    /// </summary>
    [MenuItem("Tools/Particles/Place Test Campfire", false, 20)]
    static void PlaceTestCampfire()
    {
        var view = SceneView.lastActiveSceneView;
        Vector3 at = view != null ? view.pivot : Vector3.zero;
        if (Physics.Raycast(at + Vector3.up * 200f, Vector3.down, out RaycastHit hit, 400f, ~(1 << 2), QueryTriggerInteraction.Ignore))
            at = hit.point;

        GameObject fire;
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CampfirePrefab);
        if (prefab != null)
        {
            fire = (GameObject)PrefabUtility.InstantiatePrefab(prefab, EditorSceneManager.GetActiveScene());
            fire.transform.position = at;
            var campfire = fire.GetComponent<CampfireObject>();
            if (campfire != null) campfire.litOnStart = true;
        }
        else
        {
            fire = new GameObject();
            fire.transform.position = at;
            fire.AddComponent<CampfireFX>();
        }
        fire.name = "Test Campfire (particles)";
        Undo.RegisterCreatedObjectUndo(fire, "Place Test Campfire");
        Selection.activeGameObject = fire;
        if (view != null) view.Frame(new Bounds(at + Vector3.up, Vector3.one * 4f), false);
        EditorSceneManager.MarkSceneDirty(fire.scene);
        Debug.Log("Test campfire placed. Press Play to see the flames, embers and smoke (they only run in Play mode). " +
                  "Delete it when you're done.", fire);
    }

    /// <summary>
    /// A test campfire with a piece of meat roasting over it on a skewer. The meat cooks by itself (Demo) from raw to
    /// burnt and starts again, so you can see the steam and sizzle, then the dark smoke when it overcooks.
    /// A stand-in until cooking exists. Delete it when done (the meat is part of the campfire).
    /// </summary>
    [MenuItem("Tools/Particles/Place Test Cooking", false, 22)]
    static void PlaceTestCooking()
    {
        PlaceTestCampfire();
        GameObject fire = Selection.activeGameObject;
        if (fire == null) return;
        fire.name = "Test Cooking (particles)";

        Shader lit = Shader.Find("Universal Render Pipeline/Lit");
        var meatMat = new Material(lit) { name = "Test Meat" };
        meatMat.SetColor("_BaseColor", new Color(0.5f, 0.22f, 0.16f));
        meatMat.SetFloat("_Smoothness", 0.45f);
        var woodMat = new Material(lit) { name = "Test Skewer" };
        woodMat.SetColor("_BaseColor", new Color(0.4f, 0.27f, 0.15f));

        var food = new GameObject("Test Meat (cooking)");
        food.transform.SetParent(fire.transform, false);
        food.transform.localPosition = new Vector3(0f, 0.6f, 0f);

        var meat = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        meat.name = "Meat";
        meat.transform.SetParent(food.transform, false);
        meat.transform.localScale = new Vector3(0.22f, 0.13f, 0.15f);
        meat.GetComponent<Renderer>().sharedMaterial = meatMat;
        Object.DestroyImmediate(meat.GetComponent<Collider>());

        var skewer = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        skewer.name = "Skewer";
        skewer.transform.SetParent(fire.transform, false);
        skewer.transform.localPosition = new Vector3(0f, 0.6f, 0f);
        skewer.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
        skewer.transform.localScale = new Vector3(0.015f, 0.55f, 0.015f);
        skewer.GetComponent<Renderer>().sharedMaterial = woodMat;
        Object.DestroyImmediate(skewer.GetComponent<Collider>());

        var fx = food.AddComponent<CookingFX>();
        fx.demo = true;
        fx.demoCookTime = 40f;
        fx.demoBurnTime = 30f;
        fx.doneness = 0f;
        EditorSceneManager.MarkSceneDirty(fire.scene);
        Debug.Log("Test cooking placed: press Play. While the fire burns the meat cooks for 40 s, burns for 30 s and stays burnt " +
                  "(right-click CookingFX > Start Again (Raw) for a new piece); put the fire out (F) and it stops cooking. Delete it when you're done.", fire);
    }

    /// <summary>
    /// Play mode: throws water on the burning fires (campfires and fire torches) to see the steam hiss.
    /// The selected ones if any are selected, otherwise every burning fire in the scene.
    /// </summary>
    [MenuItem("Tools/Particles/Douse Fires With Water (Play mode)", false, 23)]
    static void DouseFires()
    {
        var camps = new List<CampfireFX>();
        var torches = new List<TorchFX>();
        foreach (var go in Selection.gameObjects)
        {
            camps.AddRange(go.GetComponentsInParent<CampfireFX>());
            camps.AddRange(go.GetComponentsInChildren<CampfireFX>());
            torches.AddRange(go.GetComponentsInParent<TorchFX>());
            torches.AddRange(go.GetComponentsInChildren<TorchFX>());
        }
        if (camps.Count == 0 && torches.Count == 0)
        {
            camps.AddRange(Object.FindObjectsByType<CampfireFX>(FindObjectsSortMode.None));
            torches.AddRange(Object.FindObjectsByType<TorchFX>(FindObjectsSortMode.None));
        }
        int n = 0;
        foreach (var c in new HashSet<CampfireFX>(camps)) if (c.IsBurning) { c.Douse(); n++; }
        foreach (var t in new HashSet<TorchFX>(torches)) if (t.IsBurning) { t.Douse(); n++; }
        if (n == 0) Debug.Log("Douse: no burning fire found (place a test campfire or torch and press Play first).");
    }

    [MenuItem("Tools/Particles/Douse Fires With Water (Play mode)", true)]
    static bool DouseFiresValid() => Application.isPlaying;

    /// <summary>
    /// Makes a simple wooden fire torch (a stick with a charred, wrapped head) with the torch flame on it, on the ground in
    /// the middle of the Scene view. You can pick it up (F) like a rock: press Play, grab it and walk / run / turn to see
    /// the flame lean and the sparks trail behind. Only a stand-in until the real torch item exists. Delete it when done.
    /// </summary>
    [MenuItem("Tools/Particles/Place Test Torch", false, 21)]
    static void PlaceTestTorch()
    {
        var view = SceneView.lastActiveSceneView;
        Vector3 at = view != null ? view.pivot : Vector3.zero;
        if (Physics.Raycast(at + Vector3.up * 200f, Vector3.down, out RaycastHit hit, 400f, ~(1 << 2), QueryTriggerInteraction.Ignore))
            at = hit.point;

        const float length = 0.6f;
        var torch = new GameObject("Test Torch (particles)");
        torch.transform.position = at + Vector3.up * 0.05f;
        torch.transform.rotation = Quaternion.Euler(0f, 0f, 80f); // lying on the ground

        Shader lit = Shader.Find("Universal Render Pipeline/Lit");
        var wood = new Material(lit) { name = "Test Torch Wood" };
        wood.SetColor("_BaseColor", new Color(0.36f, 0.23f, 0.13f));
        wood.SetFloat("_Smoothness", 0.15f);
        var charred = new Material(lit) { name = "Test Torch Head" };
        charred.SetColor("_BaseColor", new Color(0.13f, 0.09f, 0.07f));
        charred.SetFloat("_Smoothness", 0.05f);

        var stick = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        stick.name = "Stick";
        stick.transform.SetParent(torch.transform, false);
        stick.transform.localScale = new Vector3(0.04f, length * 0.5f, 0.04f);
        stick.transform.localPosition = new Vector3(0f, length * 0.5f, 0f);
        stick.GetComponent<Renderer>().sharedMaterial = wood;

        var head = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        head.name = "Head";
        head.transform.SetParent(torch.transform, false);
        head.transform.localScale = new Vector3(0.075f, 0.06f, 0.075f);
        head.transform.localPosition = new Vector3(0f, length - 0.05f, 0f);
        head.GetComponent<Renderer>().sharedMaterial = charred;
        Object.DestroyImmediate(head.GetComponent<Collider>());

        var rb = torch.AddComponent<Rigidbody>();
        rb.mass = 1f;
        var lift = torch.AddComponent<LiftableObject>();
        lift.objectName = "Torch (test)";
        lift.weight = 1f;
        lift.holdInHand = true;
        lift.maxSizeInHand = 0f;                                  // real size: a torch is long
        lift.handPosition = new Vector3(0.25f, -0.4f, 0.55f);
        lift.handEuler = new Vector3(-15f, 0f, -10f);             // upright, leaning a little forward

        var fx = torch.AddComponent<TorchFX>();
        fx.flameOffset = new Vector3(0f, length - 0.02f, 0f);

        Undo.RegisterCreatedObjectUndo(torch, "Place Test Torch");
        Selection.activeGameObject = torch;
        if (view != null) view.Frame(new Bounds(at + Vector3.up * 0.5f, Vector3.one * 2f), false);
        EditorSceneManager.MarkSceneDirty(torch.scene);
        Debug.Log("Test torch placed. Press Play, walk up to it and press F to pick it up, then move around. " +
                  "It's only a stand-in for the real torch item: delete it when you're done.", torch);
    }

    /// <summary>Adds whatever is missing. Returns a short report of what is on.</summary>
    static string TurnOn()
    {
        var scene = EditorSceneManager.GetActiveScene();
        var report = new StringBuilder();
        Undo.SetCurrentGroupName("Turn On Particle Effects");
        int undoGroup = Undo.GetCurrentGroup();

        // ---------- Ocean: shore foam & rock splashes ----------
        OceanSurface ocean = Object.FindAnyObjectByType<OceanSurface>();
        if (ocean == null)
        {
            report.AppendLine("• No ocean in this scene: shore foam and rock splashes skipped.");
        }
        else
        {
            if (!ocean.shoreEffects)
            {
                Undo.RecordObject(ocean, "Turn On Particle Effects");
                ocean.shoreEffects = true; // the foam needs the ocean's shore map
                EditorUtility.SetDirty(ocean);
                report.AppendLine("• Ocean: shore effects switched on (the foam needs them).");
            }

            if (Object.FindAnyObjectByType<ShorelineFoam>() == null)
            {
                GameObject fx = GameObject.Find("Particle FX");
                if (fx == null)
                {
                    fx = new GameObject("Particle FX");
                    Undo.RegisterCreatedObjectUndo(fx, "Turn On Particle Effects");
                }
                var foam = Undo.AddComponent<ShorelineFoam>(fx);
                foam.ocean = ocean;
                report.AppendLine("• Shore foam & spray: added (object \"Particle FX\").");
            }
            else report.AppendLine("• Shore foam & spray: already on.");

            List<GameObject> rocks = FindCoastalRocks(ocean);
            foreach (var rock in rocks)
            {
                var splash = Undo.AddComponent<RockSplash>(rock);
                splash.ocean = ocean;
            }
            int total = Object.FindObjectsByType<RockSplash>(FindObjectsSortMode.None).Length;
            report.AppendLine(rocks.Count > 0
                ? $"• Rock splashes: added to {rocks.Count} rock(s) in the surf ({total} in total)."
                : $"• Rock splashes: no new rocks at the waterline ({total} already on).");
            if (rocks.Count > 0 && rocks.Count <= 12)
                foreach (var r in rocks) report.AppendLine("      " + r.name);
        }

        // ---------- Player ----------
        var mover = Object.FindAnyObjectByType<Cube_Player_Movement>();
        if (mover == null)
        {
            report.AppendLine("• No player (Cube_Player_Movement) found: dripping, footsteps, breath skipped.");
        }
        else
        {
            GameObject player = mover.gameObject;
            var added = new List<string>();
            if (Add<PlayerWetness>(player)) added.Add("water dripping");
            if (Add<PlayerFootsteps>(player)) added.Add("footsteps");
            if (Add<PlayerBreath>(player)) added.Add("breath & sweat");
            report.AppendLine(added.Count > 0
                ? $"• Player \"{player.name}\": added {string.Join(", ", added)}."
                : $"• Player \"{player.name}\": dripping, footsteps, breath & sweat already on.");
        }

        // ---------- Anything switched off ----------
        // "On" means allowed to happen: each effect still waits for its own moment (shooting stars only on clear
        // nights, fireflies after dark, rain FX in rain...). Nothing is ever turned off here.
        report.Append(SwitchOnEverything());

        Undo.CollapseUndoOperations(undoGroup);
        EditorSceneManager.MarkSceneDirty(scene);
        return report.ToString();
    }

    /// <summary>
    /// Every effect script in Assets/Scripts/Particles: its "Enabled" switch back on (the ones that start by
    /// themselves), and in the open scene any of its components that are unticked get ticked, and an effect-only
    /// object that is hidden (no model, no collider) is shown again.
    /// </summary>
    static string SwitchOnEverything()
    {
        var switches = new List<string>();
        var components = new List<string>();
        var objects = new List<string>();
        foreach (string guid in AssetDatabase.FindAssets("t:MonoScript", new[] { "Assets/Scripts/Particles" }))
        {
            var script = AssetDatabase.LoadAssetAtPath<MonoScript>(AssetDatabase.GUIDToAssetPath(guid));
            System.Type type = script != null ? script.GetClass() : null;
            if (type == null) continue;

            var field = type.GetField("Enabled", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
            if (field != null && field.FieldType == typeof(bool) && !(bool)field.GetValue(null))
            {
                field.SetValue(null, true);
                switches.Add(type.Name);
            }

            if (!typeof(Behaviour).IsAssignableFrom(type)) continue;
            foreach (Object o in Object.FindObjectsByType(type, FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var b = (Behaviour)o;
                if (!b.enabled)
                {
                    Undo.RecordObject(b, "Turn On Particle Effects");
                    b.enabled = true;
                    EditorUtility.SetDirty(b);
                    components.Add($"{type.Name} on \"{b.name}\"");
                }
                if (!b.gameObject.activeSelf && b.GetComponent<Renderer>() == null && b.GetComponent<Collider>() == null)
                {
                    Undo.RecordObject(b.gameObject, "Turn On Particle Effects");
                    b.gameObject.SetActive(true);
                    objects.Add(b.name);
                }
            }
        }

        var sb = new StringBuilder();
        sb.AppendLine(switches.Count > 0 ? "• Effects switched back on: " + string.Join(", ", switches) + "." : "• Every effect's switch is on.");
        if (components.Count > 0) sb.AppendLine("• Ticked again: " + string.Join(", ", components) + ".");
        if (objects.Count > 0) sb.AppendLine("• Shown again: " + string.Join(", ", objects) + ".");
        if (components.Count == 0 && objects.Count == 0) sb.AppendLine("• No effect in the scene was turned off.");
        return sb.ToString();
    }

    static bool Add<T>(GameObject go) where T : Component
    {
        if (go.GetComponent<T>() != null) return false;
        Undo.AddComponent<T>(go);
        return true;
    }

    // Rocks / boulders / cliffs (by name, mesh or material) that stick out of the sea at the waterline.
    // Skips small things, loose physics objects (stones you can pick up), triggers, the terrain and the player.
    static List<GameObject> FindCoastalRocks(OceanSurface ocean)
    {
        float sea = ocean.SeaLevel;
        var result = new List<GameObject>();
        foreach (var col in Object.FindObjectsByType<Collider>(FindObjectsSortMode.None))
        {
            if (!col.enabled || col.isTrigger || col is TerrainCollider) continue;
            if (!col.gameObject.activeInHierarchy || col.gameObject.layer == 2) continue;
            if (col.attachedRigidbody != null && !col.attachedRigidbody.isKinematic) continue;
            if (col.GetComponentInParent<Cube_Player_Movement>() != null) continue;

            Bounds b = col.bounds;
            if (b.min.y > sea + 0.3f || b.max.y < sea + 0.2f) continue;      // must stand in the water and stick out
            if (Mathf.Max(b.size.x, b.size.z) < 0.8f) continue;               // too small for surf to hit
            if (!ocean.ContainsXZ(b.center)) continue;
            if (!LooksLikeRock(col)) continue;

            GameObject go = col.gameObject;
            if (go.GetComponentInParent<RockSplash>() != null || result.Contains(go)) continue;
            result.Add(go);
        }
        return result;
    }

    static bool LooksLikeRock(Collider col)
    {
        var names = new List<string>();
        for (Transform t = col.transform; t != null; t = t.parent) names.Add(t.name);
        var mf = col.GetComponent<MeshFilter>();
        if (mf != null && mf.sharedMesh != null) names.Add(mf.sharedMesh.name);
        if (col is MeshCollider mc && mc.sharedMesh != null) names.Add(mc.sharedMesh.name);
        var r = col.GetComponent<Renderer>();
        if (r != null && r.sharedMaterial != null) names.Add(r.sharedMaterial.name);
        return GroundSurface.Classify(RockWords, names.ToArray()) == SurfaceType.Stone;
    }
}

using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Menu: Tools > Particles Test > Set Up Test Player
///
/// Makes a walking, jumping player in the particle test scene, set up like the player in MAP:
///   WASD move, Shift sprint, Space jump, C crouch, mouse look, left click as in the game,
///   R = charge and throw what you're holding (tap R = drop), G = put the axe down, F = interact.
/// Also adds the particle effects that live on the player (water dripping off, footsteps, breath and sweat) and points the camera at it.
///
/// Select your "Talking" character first (or have one in the scene). If it is the non-humanoid copy of the model,
/// it is switched off and the humanoid one from Assets/3d-mesh/animations is placed in the same spot instead
/// (the player animations only work on the humanoid one).
/// </summary>
public static class ParticleTestPlayerSetup
{
    const string ModelPath = "Assets/3d-mesh/animations/Talking (1).fbx";
    const string ControllerPath = "Assets/3d-mesh/PlayerAnimator.controller";
    const string NoFrictionPath = "Assets/3d-mesh/PlayerNoFriction.physicMaterial";

    [MenuItem("Tools/Particles Test/Set Up Test Player", false, 0)]
    static void SetUp()
    {
        var scene = EditorSceneManager.GetActiveScene();
        if (scene.name == "MAP")
        {
            EditorUtility.DisplayDialog("Particles Test", "This is the MAP scene, which already has its player. Nothing was changed.", "OK");
            return;
        }

        var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
        var controller = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(ControllerPath);
        var noFriction = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(NoFrictionPath);
        if (model == null || controller == null)
        {
            EditorUtility.DisplayDialog("Particles Test", "Could not find the player model or animator:\n" + ModelPath + "\n" + ControllerPath, "OK");
            return;
        }

        // ---------- Which character ----------
        GameObject chosen = Selection.activeGameObject;
        if (chosen == null || !chosen.scene.IsValid()) chosen = FindByName("Talking");
        if (chosen == null) chosen = FindByName("Player");
        if (chosen != null) chosen = chosen.transform.root.gameObject;

        GameObject player;
        if (chosen != null && IsHumanoidPlayerModel(chosen, model))
        {
            player = chosen;
        }
        else
        {
            player = (GameObject)PrefabUtility.InstantiatePrefab(model, scene);
            Undo.RegisterCreatedObjectUndo(player, "Set Up Test Player");
            if (chosen != null)
            {
                player.transform.SetPositionAndRotation(chosen.transform.position, chosen.transform.rotation);
                Undo.RecordObject(chosen, "Set Up Test Player");
                chosen.SetActive(false);
                Debug.Log($"Particles Test: \"{chosen.name}\" is not the humanoid player model, so it was switched off and replaced.", chosen);
            }
            else
            {
                player.transform.position = SceneView.lastActiveSceneView != null ? SceneView.lastActiveSceneView.pivot : Vector3.zero;
            }
        }
        player.name = "Player (test)";
        Undo.RecordObject(player, "Set Up Test Player");
        player.tag = "Player";

        // ---------- Same parts as the MAP player ----------
        var animator = GetOrAdd<Animator>(player);
        animator.runtimeAnimatorController = controller;
        animator.applyRootMotion = false;

        var rb = GetOrAdd<Rigidbody>(player);
        rb.mass = 1f;
        rb.useGravity = true;
        rb.isKinematic = false;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        rb.constraints = RigidbodyConstraints.FreezeRotation;

        var box = GetOrAdd<BoxCollider>(player);
        box.size = new Vector3(0.5f, 1.8f, 0.4f);
        box.center = new Vector3(0f, 0.88f, 0f);
        box.sharedMaterial = noFriction;

        var body = GetOrAdd<BodyCapsuleColliders>(player);
        body.isTrigger = true;
        body.physicsMaterial = noFriction;

        var move = GetOrAdd<Cube_Player_Movement>(player);
        move.moveSpeed = 4f;
        move.jumpForce = 6f;
        move.chargeThrowKey = KeyCode.R;  // R = charge / throw (tap = drop)
        move.putDownItemKey = KeyCode.G;
        move.interactKey = KeyCode.F;
        move.lowFrictionColliderMaterial = noFriction;
        move.roboAnimator = animator;

        GetOrAdd<PlayerWetness>(player);
        GetOrAdd<PlayerFootsteps>(player);
        GetOrAdd<PlayerBreath>(player);

        // ---------- Camera ----------
        Camera cam = Camera.main != null ? Camera.main : Object.FindAnyObjectByType<Camera>();
        if (cam == null)
        {
            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            Undo.RegisterCreatedObjectUndo(camGo, "Set Up Test Player");
            cam = camGo.AddComponent<Camera>();
        }
        foreach (var fly in Object.FindObjectsByType<WaterTestCamera>(FindObjectsSortMode.None))
        {
            Undo.RecordObject(fly, "Set Up Test Player");
            fly.enabled = false; // the water test fly camera would fight the player camera
        }
        var follow = GetOrAdd<ThirdPerson_Camera>(cam.gameObject);
        follow.target = player.transform;
        follow.firstPersonOffset = new Vector3(0f, 0.06f, 0.09f);
        follow.firstPersonPitchScale = 0.85f;

        foreach (var c in new Component[] { animator, rb, box, body, move, follow }) EditorUtility.SetDirty(c);
        EditorSceneManager.MarkSceneDirty(scene);
        Selection.activeGameObject = player;
        Debug.Log("Particles Test: player ready. WASD move, Space jump, mouse look, R throw, G put down, F interact. Save the scene to keep it.", player);
    }

    static bool IsHumanoidPlayerModel(GameObject go, GameObject model)
    {
        if (PrefabUtility.GetCorrespondingObjectFromSource(go) == model) return true;
        var a = go.GetComponent<Animator>();
        return a != null && a.avatar != null && a.avatar.isHuman;
    }

    static GameObject FindByName(string start)
    {
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            if (t.parent == null && t.name.StartsWith(start)) return t.gameObject;
        return null;
    }

    static T GetOrAdd<T>(GameObject go) where T : Component
    {
        var c = go.GetComponent<T>();
        if (c == null) c = Undo.AddComponent<T>(go);
        else Undo.RecordObject(c, "Set Up Test Player");
        return c;
    }
}

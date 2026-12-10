using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools > The Last Expedition > Game Ending:
///   Add / Move Ending Point To Scene View - puts the Game Ending Point where the Scene view looks (on the ground).
///   Ending Tester - Play mode buttons: finish the quests up to the 2nd walkie call, teleport near / into the
///                   ending point, or play the ending straight away.
/// </summary>
public static class GameEndingSetup
{
    const string Menu = "Tools/The Last Expedition/Game Ending/";
    const string ObjectName = "Game Ending Point";

    [MenuItem(Menu + "Add / Move Ending Point To Scene View", priority = 0)]
    public static void PlaceAtSceneView()
    {
        if (Application.isPlaying) { EditorUtility.DisplayDialog("Game Ending", "Stop Play mode first (changes in Play mode are not kept).", "OK"); return; }
        SceneView view = SceneView.lastActiveSceneView;
        if (view == null) { EditorUtility.DisplayDialog("Game Ending", "Open a Scene view and look at the place first.", "OK"); return; }
        Vector3 p = view.pivot;
        Ray ray = new Ray(view.camera.transform.position, view.camera.transform.forward);
        if (Physics.Raycast(ray, out RaycastHit hit, 5000f, ~0, QueryTriggerInteraction.Ignore)) p = hit.point;
        p = Ground(p);

        GameEnding end = Object.FindAnyObjectByType<GameEnding>(FindObjectsInactive.Include);
        if (end == null)
        {
            var go = new GameObject(ObjectName);
            Undo.RegisterCreatedObjectUndo(go, "Game Ending Point");
            end = go.AddComponent<GameEnding>();
        }
        Undo.RecordObject(end.transform, "Move Game Ending Point");
        end.transform.position = p;
        Selection.activeGameObject = end.gameObject;
        EditorGUIUtility.PingObject(end.gameObject);
        EditorSceneManager.MarkSceneDirty(end.gameObject.scene);
        Debug.Log($"Game Ending Point at {p} (radius {end.radius} m). Save the scene to keep it.");
    }

    [MenuItem(Menu + "Ending Tester", priority = 20)]
    public static void OpenTester() => EditorWindow.GetWindow<GameEndingTester>("Ending Tester").Show();

    /// <summary>The ground under p (terrain or any collider).</summary>
    public static Vector3 Ground(Vector3 p)
    {
        float best = float.NegativeInfinity;
        foreach (RaycastHit h in Physics.RaycastAll(new Vector3(p.x, 2000f, p.z), Vector3.down, 4000f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (h.collider.GetComponentInParent<Cube_Player_Movement>() != null) continue;   // not the player
            if (h.point.y > best) best = h.point.y;
        }
        foreach (Terrain t in Terrain.activeTerrains)
        {
            Vector3 tp = t.transform.position, ts = t.terrainData.size;
            if (p.x >= tp.x && p.x <= tp.x + ts.x && p.z >= tp.z && p.z <= tp.z + ts.z)
                best = Mathf.Max(best, t.SampleHeight(p) + tp.y);
        }
        if (!float.IsNegativeInfinity(best)) p.y = best;
        return p;
    }
}

public class GameEndingTester : EditorWindow
{
    float distance = 30f;
    Vector2 scroll;

    void OnInspectorUpdate() => Repaint();

    void OnGUI()
    {
        scroll = EditorGUILayout.BeginScrollView(scroll);
        GameEnding end = Object.FindAnyObjectByType<GameEnding>(FindObjectsInactive.Include);

        EditorGUILayout.LabelField("GAME ENDING", EditorStyles.boldLabel);
        if (end == null)
        {
            EditorGUILayout.HelpBox("No Game Ending Point in the open scene. Look at the place in the Scene view, then click below (and save the scene).", MessageType.Warning);
            using (new EditorGUI.DisabledScope(Application.isPlaying))
                if (GUILayout.Button("Add Ending Point At Scene View", GUILayout.Height(28))) GameEndingSetup.PlaceAtSceneView();
            EditorGUILayout.EndScrollView();
            return;
        }

        EditorGUILayout.LabelField("Ending point", $"{end.transform.position:F0}   radius {end.radius:0} m");
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Select")) { Selection.activeGameObject = end.gameObject; EditorGUIUtility.PingObject(end.gameObject); }
            if (GUILayout.Button("Show In Scene View"))
            {
                Selection.activeGameObject = end.gameObject;
                if (SceneView.lastActiveSceneView != null) SceneView.lastActiveSceneView.Frame(new Bounds(end.transform.position, Vector3.one * end.radius * 3f), false);
            }
            using (new EditorGUI.DisabledScope(Application.isPlaying))
                if (GUILayout.Button("Move To Scene View")) GameEndingSetup.PlaceAtSceneView();
        }
        bool hasVideo = false;
        if (end.endingCutscene != null) foreach (var c in end.endingCutscene) if (c != null) hasVideo = true;
        if (!hasVideo) EditorGUILayout.HelpBox("No final cutscene video set (Ending Cutscene on the Game Ending Point): it will go straight from the flash to THE END.", MessageType.Info);

        EditorGUILayout.Space(8);
        EditorGUILayout.LabelField("TEST (Play mode)", EditorStyles.boldLabel);
        if (!Application.isPlaying)
        {
            EditorGUILayout.HelpBox("Press Play (MAP_Udula), then use these buttons.", MessageType.Info);
            EditorGUILayout.EndScrollView();
            return;
        }

        var player = Object.FindAnyObjectByType<Cube_Player_Movement>();
        bool unlocked = end.Unlocked;
        EditorGUILayout.LabelField("2nd walkie call done", unlocked ? "yes - the ending can start" : "no - walking in does nothing yet");
        if (player != null) EditorGUILayout.LabelField("Player distance", Mathf.RoundToInt(Vector3.Distance(player.transform.position, end.transform.position)) + " m");
        EditorGUILayout.LabelField("Ending playing", GameEnding.Playing ? "yes" : RadioQuest.IsDone(RadioQuest.EndingReached) ? "already played" : "no");

        EditorGUILayout.Space(4);
        using (new EditorGUI.DisabledScope(unlocked))
            if (GUILayout.Button("1.  Finish all quest steps up to the 2nd walkie call", GUILayout.Height(26))) FinishQuestsToSignalTwo();
        distance = EditorGUILayout.Slider("Teleport distance (m)", distance, end.radius + 2f, 200f);
        using (new EditorGUI.DisabledScope(player == null))
        {
            if (GUILayout.Button($"2.  Teleport {distance:0} m from the ending point (walk in yourself)", GUILayout.Height(26))) Teleport(player, end, distance);
            if (GUILayout.Button("3.  Teleport into the ending point", GUILayout.Height(26))) Teleport(player, end, 0f);
        }
        using (new EditorGUI.DisabledScope(GameEnding.Playing))
            if (GUILayout.Button("Play the ending now (skip walking)", GUILayout.Height(22))) end.Trigger();
        EditorGUILayout.LabelField("Walking in only starts the ending after step 1 (or the real 2nd walkie call).", EditorStyles.wordWrappedMiniLabel);
        EditorGUILayout.EndScrollView();
    }

    static void FinishQuestsToSignalTwo()
    {
        RadioQuest.Complete(RadioQuest.RadioFound);
        int last = RadioQuest.StageOf(RadioQuest.SignalTwo);
        for (int s = 0; s <= last; s++)
            foreach (RadioQuest.Objective o in RadioQuest.Stages[s].objectives) RadioQuest.Complete(o.key);
        Debug.Log("Ending Tester: quest steps finished up to " + RadioQuest.SignalTwo);
    }

    static void Teleport(Cube_Player_Movement player, GameEnding end, float dist)
    {
        Vector3 c = end.transform.position;
        Vector3 dir = player.transform.position - c; dir.y = 0f;
        if (dir.sqrMagnitude < 0.01f) dir = Vector3.back;
        Vector3 p = GameEndingSetup.Ground(c + dir.normalized * dist) + Vector3.up * 1.2f;
        Quaternion face = Quaternion.LookRotation(new Vector3(c.x - p.x, 0f, c.z - p.z).sqrMagnitude > 0.01f ? new Vector3(c.x - p.x, 0f, c.z - p.z) : Vector3.forward);
        if (player.TryGetComponent(out Rigidbody rb)) { rb.position = p; rb.linearVelocity = Vector3.zero; rb.rotation = face; }
        player.transform.SetPositionAndRotation(p, face);
        Debug.Log($"Ending Tester: player teleported to {p} ({dist:0} m from the ending point)");
    }
}

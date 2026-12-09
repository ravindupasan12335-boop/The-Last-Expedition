using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Tools > The Last Expedition > Intro: adds the wake-up intro (blink awake, look around, start voice) to the open scene.</summary>
public static class WakeUpIntroSetup
{
    [MenuItem("Tools/The Last Expedition/Intro/Add Wake-Up Intro (open scene)")]
    public static void Add()
    {
        if (Application.isPlaying) { EditorUtility.DisplayDialog("Wake-Up Intro", "Stop Play mode first.", "OK"); return; }
        var intro = Object.FindAnyObjectByType<WakeUpIntro>(FindObjectsInactive.Include);
        if (intro == null)
        {
            var go = new GameObject("Wake Up Intro");
            Undo.RegisterCreatedObjectUndo(go, "Add Wake-Up Intro");
            intro = go.AddComponent<WakeUpIntro>();
        }
        if (intro.voiceArea == null)
        {
            var player = Object.FindAnyObjectByType<Cube_Player_Movement>();
            if (player != null)
                foreach (var a in Object.FindObjectsByType<SoundArea>(FindObjectsSortMode.None))
                    if (a.kind == SoundArea.Kind.Voice && a.Contains(player.transform.position)) { intro.voiceArea = a; break; }
        }
        EditorUtility.SetDirty(intro);
        Selection.activeObject = intro.gameObject;
        EditorSceneManager.MarkSceneDirty(intro.gameObject.scene);
        Debug.Log("Wake-Up Intro ready" + (intro.voiceArea != null ? " (voice: " + intro.voiceArea.name + ")" : " (no Voice Sound Area at the player start: set Voice Area)") + ". Save the scene.");
    }
}

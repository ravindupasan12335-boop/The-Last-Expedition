using System.Collections.Generic;
using UnityEngine.SceneManagement;

/// <summary>
/// [RuntimeInitializeOnLoadMethod(AfterSceneLoad)] only runs for the FIRST scene of a run. Starting from the main
/// menu, that scene has no player, so anything those methods add to the player / map (survival stats, rain exposure,
/// the building system...) never got added to the map loaded by New Game / Resume: no damage, endless stamina.
/// Call SceneBoot.Every(Method) from such a method: it then also runs after every scene load.
/// The methods must be safe to run again (they all check "already there?" first).
/// </summary>
public static class SceneBoot
{
    static readonly HashSet<System.Action> hooked = new HashSet<System.Action>();

    public static void Every(System.Action boot)
    {
        if (boot == null || !hooked.Add(boot)) return;
        SceneManager.sceneLoaded += (scene, mode) => { if (UnityEngine.Application.isPlaying) boot(); };
    }
}

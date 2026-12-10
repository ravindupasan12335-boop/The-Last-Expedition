using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// The play-through's story progress that lives in static fields (quest keys, backpack / crafting book found,
/// notes, memory chips, videos, autosave milestones). Statics outlive scene loads, so New Game and loading a save
/// call ResetForNewGame first - otherwise a second play-through would start with the first one's quests done.
/// </summary>
public static class GameProgress
{
    /// <summary>Everything back to a fresh start (New Game, restarting the map without a save, before loading a save).</summary>
    public static void ResetForNewGame()
    {
        RadioQuest.ResetProgress();
        RadioQuestTracker.SetDiscovered(false);
        AreaQuest.ResetProgress();
        TempleQuest.ResetProgress();
        BackpackObject.SetUnlocked(false);
        CraftingBookObject.ResetProgress();
        NoteObject.RestoreFound(null);
        MemoryChipObject.Carried.Clear();
        VideoCameraObject.Library.Clear();
        StoryAutoSave.ResetMilestones();
        StoryVoice.ResetProgress();
        MenuHud.CinematicHidden = false;
    }
}

/// <summary>
/// Saves the game by itself once at each story moment (each one only once per play-through):
///   New game (after the wake-up intro), reaching the research facility, the swamp, the temple,
///   and right after the second walkie-talkie call (before the way to the pick-up point / ending).
/// Waits for a quiet moment: not in a menu or cutscene, not dead, on the ground, not in a walkie call.
/// Added by itself to any scene with the player.
/// </summary>
public class StoryAutoSave : MonoBehaviour
{
    public const string NewGame = "new_game", Facility = "facility", Swamp = "swamp", Temple = "temple", SecondCall = "walkie_call_2";

    static readonly HashSet<string> reached = new HashSet<string>();
    static readonly List<string> waiting = new List<string>();
    static bool hooked;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { reached.Clear(); waiting.Clear(); hooked = false; }

    /// <summary>Milestones already saved (stored in the save file, so loading doesn't save the same moment again).</summary>
    public static IEnumerable<string> Reached => reached;
    public static void ResetMilestones(IEnumerable<string> restore = null)
    {
        reached.Clear(); waiting.Clear();
        if (restore != null) foreach (string m in restore) if (!string.IsNullOrEmpty(m)) reached.Add(m);
    }

    /// <summary>Asks for an autosave at this milestone (once per play-through; it waits for a safe moment).</summary>
    public static void Reach(string milestone)
    {
        if (string.IsNullOrEmpty(milestone) || reached.Contains(milestone) || waiting.Contains(milestone)) return;
        waiting.Add(milestone);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Init()
    {
        if (!hooked) { hooked = true; SceneManager.sceneLoaded += (s, m) => AddIfNeeded(); }
        AddIfNeeded();
    }

    static void AddIfNeeded()
    {
        if (FindAnyObjectByType<StoryAutoSave>() != null) return;
        if (FindAnyObjectByType<Cube_Player_Movement>() == null) return;
        new GameObject("Story Auto Save").AddComponent<StoryAutoSave>();
    }

    Cube_Player_Movement player;
    float nextCheck;

    void Update()
    {
        if (Time.unscaledTime < nextCheck) return;
        nextCheck = Time.unscaledTime + 0.5f;
        if (player == null) { player = FindAnyObjectByType<Cube_Player_Movement>(); if (player == null) return; }
        Vector3 p = player.transform.position;

        // story moments (the new game one comes from the wake-up intro, or here when the scene has no intro)
        if (!reached.Contains(NewGame) && !WakeUpIntro.Playing && FindAnyObjectByType<WakeUpIntro>() == null && Time.timeSinceLevelLoad > 3f
            && !RadioQuestTracker.Discovered && RadioQuest.CurrentStage == 0) Reach(NewGame);
        if (RadioQuestTracker.Discovered) Reach(Facility);
        if (AreaAudio.Inside(AreaAudio.Area.Swamp, p) >= 0.99f) Reach(Swamp);
        if (TempleQuestArea.AnyContains(p, 0f)) Reach(Temple);
        if (RadioQuest.IsDone(RadioQuest.SignalTwo) && !RadioQuest.IsDone(RadioQuest.EndingReached)) Reach(SecondCall);

        if (waiting.Count == 0 || !SafeNow()) return;
        foreach (string w in waiting) reached.Add(w);   // several at once (e.g. loading an old save): one save covers them
        waiting.Clear();
        SaveSystem.AutoSave("Game auto-saved");
    }

    bool SafeNow()
    {
        if (Time.timeScale <= 0f || InventoryUI.AnyOpen || PauseMenu.IsPaused) return false;
        if (GameLoader.Busy || CutscenePlayer.IsPlaying || WakeUpIntro.Playing || GameEnding.Playing) return false;
        if (RadioQuest.IsDone(RadioQuest.EndingReached)) return false;
        if (BuildingPlacer.MessageShowing) return false;   // let 'New quest: ...' etc. be read first
        var s = SurvivalStats.Instance;
        if (s != null && s.IsDead) return false;
        if (!player.IsGrounded || player.IsSwimming) return false;
        foreach (WalkieSignalPoint w in FindObjectsByType<WalkieSignalPoint>(FindObjectsSortMode.None)) if (w.InCall) return false;
        return true;
    }
}

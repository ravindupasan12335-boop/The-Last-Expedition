using System.IO;
using UnityEditor;
using UnityEngine;

// TEMPORARY test helper - delete after testing. Play mode only.
public static class TempBushTest
{
    const string Log = "Temp/bushtest.txt";
    static void W(string s) { File.AppendAllText(Log, s + System.Environment.NewLine); }

    [MenuItem("Tools/ZZ Bush/1 Shared settings test")]
    static void Test()
    {
        if (!Application.isPlaying) return;
        BackpackObject.SetUnlocked(true);
        var p = Object.FindAnyObjectByType<Cube_Player_Movement>();
        var all = Object.FindObjectsByType<BushObject>(FindObjectsSortMode.None);
        foreach (var b in all)
            W($"start {b.name} item={b.fiberItem} shared={(b.Shared != null ? b.Shared.name : "none")} gathers={b.gathers} per={b.fibersPerGather} hand={b.handOnly} left={b.GathersLeft}");

        BushSettings fiber = BushSettings.For("Fiber");
        int old = fiber.gathers;
        fiber.gathers = 7; fiber.perGather = new Vector2Int(5, 5);
        foreach (var b in all) if (b.fiberItem == "Fiber") { b.Interact(p); W($"after edit+gather {b.name} gathers={b.gathers} per={b.fibersPerGather}"); }
        fiber.gathers = old; fiber.perGather = new Vector2Int(1, 3); // undo (play-mode edits to assets stick)
        W($"restored Fiber gathers={fiber.gathers} per={fiber.perGather}");
    }
}

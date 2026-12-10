/// <summary>
/// Matches and the lighter: what lights a campfire (F on a cold fire) or a torch (R while holding it).
/// A lighter is kept (never used up); without one, one match is used up per fire.
/// Both are normal inventory items ("Lighter", "Matches"), counted by GhostSlot (bag + hand slots).
/// </summary>
public static class FireStarter
{
    public const string LighterItem = "Lighter";
    public const string MatchesItem = "Matches";

    /// <summary>Text for the message after lighting, e.g. " (used a match, 4 left)".</summary>
    public static string UsedText(string how) =>
        how == "match" ? $" (used a match, {GhostSlot.CountAvailable(MatchesItem)} left)" : how == "lighter" ? " with your lighter" : "";

    /// <summary>True if the player has a lighter or at least one match.</summary>
    public static bool Has() => GhostSlot.CountAvailable(LighterItem) > 0 || GhostSlot.CountAvailable(MatchesItem) > 0;

    /// <summary>
    /// Strikes the lighter, or uses up one match. Returns how ("lighter" / "match"), or null (with a message
    /// if showWhy) when the player has neither.
    /// </summary>
    public static string TryUse(string forWhat, bool showWhy, Cube_Player_Movement player = null)
    {
        if (ToolAudio.Lighting) return null;   // still striking the last one
        if (GhostSlot.CountAvailable(LighterItem) > 0) return "lighter";
        if (GhostSlot.TakeOne(MatchesItem, player))
        {
            return "match";
        }
        if (showWhy) BuildingPlacer.ShowMessage($"You need matches or a lighter to light the {forWhat}", 2.5f);
        return null;
    }
}

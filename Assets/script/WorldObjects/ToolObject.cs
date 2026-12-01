using UnityEngine;

/// <summary>
/// BRANCH: a hand tool (hammer, screwdriver, spanner, wrench...).
/// Works like the fire axe / machete: F picks it up into your hand (it takes a hotbar slot), hold left click to keep
/// swinging (hits WorldObjects / pushes rigidbodies), tap G drop / hold G throw.
/// Tool Kind says what it is, so other scripts can check for it:
///     ToolObject.PlayerHas(ToolKind.Screwdriver)
/// Pose, swing and hit values are this tool's own (the "Fire Axe: ..." sections), set per prefab.
/// </summary>
public class ToolObject : FireaxeObject
{
    public enum ToolKind { Hammer, Screwdriver, Spanner, Wrench, Other }

    [Header("Tool")]
    [Tooltip("What kind of tool this is (used by repair / crafting checks).")]
    public ToolKind toolKind = ToolKind.Other;

    protected override void Reset()
    {
        base.Reset();
        string n = gameObject.name.ToLowerInvariant();
        if (n.Contains("hammer")) toolKind = ToolKind.Hammer;
        else if (n.Contains("screw")) toolKind = ToolKind.Screwdriver;
        else if (n.Contains("spanner")) toolKind = ToolKind.Spanner;
        else if (n.Contains("wrench")) toolKind = ToolKind.Wrench;
        displayName = toolKind == ToolKind.Other ? "Tool" : toolKind.ToString();

        // Small one-handed tools: light, quick, short reach.
        swingDuration = 0.4f;
        swingRange = 1.6f;
        swingForce = 3f;
        hitsPerSwing = 1;
        holdPosition = new Vector3(0.22f, -0.22f, 0.45f);
        holdEuler = new Vector3(60f, -10f, -15f);
        gripPosition = new Vector3(0.02f, -0.08f, -0.03f);

        if (toolKind == ToolKind.Screwdriver)
        {
            // A stab instead of a chop.
            windUpEuler = new Vector3(-10f, 0f, 0f);
            windUpOffset = new Vector3(0f, 0.02f, -0.12f);
            strikeEuler = new Vector3(10f, 0f, 0f);
            strikeOffset = new Vector3(-0.03f, 0f, 0.22f);
        }

        if (TryGetComponent(out LiftableObject l))
        {
            l.weight = toolKind == ToolKind.Hammer || toolKind == ToolKind.Wrench ? 1f : 0.5f;
            l.objectName = displayName;
        }
    }

    /// <summary>Is a tool of this kind in the player's hotbar?</summary>
    public static bool PlayerHas(ToolKind kind)
    {
        var hotbar = FindAnyObjectByType<PlayerInventory>();
        if (hotbar == null) return false;
        for (int i = 0; i < PlayerInventory.SlotCount; i++)
        {
            LiftableObject item = hotbar.GetSlotItem(i);
            if (item != null && item.TryGetComponent(out ToolObject t) && t.toolKind == kind) return true;
        }
        return false;
    }
}

using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Hides the sharp HUD (crosshair, hotbar) while the backpack or the crafting book is open.
/// Open: the crosshair goes at once. Covered: the menu has taken its blurred picture of the screen (which still
/// shows the hotbar, blurred) - from then on the sharp hotbar isn't drawn over it.
/// </summary>
public static class MenuHud
{
    static readonly HashSet<Object> open = new HashSet<Object>();
    static readonly HashSet<Object> covered = new HashSet<Object>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { open.Clear(); covered.Clear(); CinematicHidden = false; }

    public static void Opened(Object menu) { if (menu != null) open.Add(menu); }
    public static void Covered(Object menu) { if (menu != null) { open.Add(menu); covered.Add(menu); } }
    public static void Closed(Object menu) { open.Remove(menu); covered.Remove(menu); }

    /// <summary>A menu is open: no crosshair.</summary>
    public static bool AnyOpen { get { open.RemoveWhere(o => o == null); return open.Count > 0 || InventoryUI.AnyOpen; } }

    /// <summary>A menu shows its blurred background: don't draw the hotbar over it.</summary>
    public static bool Covering { get { covered.RemoveWhere(o => o == null); return covered.Count > 0; } }

    /// <summary>Cinematic mode (Backspace): the HUD is hidden but the game plays on (sounds, pick-ups as normal).</summary>
    public static bool CinematicHidden;

    /// <summary>Don't draw HUD pieces: a menu covers them or cinematic mode hides them.</summary>
    public static bool HideHud => CinematicHidden || Covering;
}

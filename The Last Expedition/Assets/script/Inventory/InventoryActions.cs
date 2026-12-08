using UnityEngine;

/// <summary>
/// The things the inventory window can do with an item: eat / drink / use it, drop it on the ground,
/// move it between the bag and the 4 hand slots. Shared by every inventory screen (the old Tab window,
/// InventoryUIController, and the backpack window, BackpackInventoryBridge) so they behave the same.
/// </summary>
public static class InventoryActions
{
    /// <summary>How far in front of the player dropped items land.</summary>
    public const float DefaultDropDistance = 1.2f;

    // ---------------------------------------------------------------- using

    /// <summary>
    /// Eat / drink / use one of this bag item (food, drink, medicine). Shows a message either way.
    /// Returns true if one was used up.
    /// </summary>
    public static bool UseBagItem(InventoryItemCounter counter, string itemName)
    {
        if (counter == null || string.IsNullOrEmpty(itemName)) return false;
        InventoryItemData data = InventoryItemData.FindOrMake(itemName);
        if (data == null) return false;

        // Empty canteen: "Fill" it at fresh water (PlayerWaterUse).
        if (string.Equals(data.itemName, PlayerWaterUse.EmptyCanteen, System.StringComparison.OrdinalIgnoreCase))
        {
            PlayerWaterUse water = PlayerWaterUse.Instance;
            return water != null && water.TryFillCanteen(counter);
        }

        if (!data.consumable)
        {
            BuildingPlacer.ShowMessage($"{data.itemName} can't be used like that");
            return false;
        }
        if (!RemoveOne(counter, itemName)) return false;

        SurvivalStats stats = SurvivalStats.Instance;
        if (stats != null) stats.Restore(data.hungerRestore, data.waterRestore, data.healthRestore, data.staminaRestore);
        ConsumeFX.Consumed(data.itemName, data.useVerb, data.hungerRestore, data.waterRestore); // crumbs or drink drops
        if (data.useSound != null && Camera.main != null) AudioSource.PlayClipAtPoint(data.useSound, Camera.main.transform.position);
        BuildingPlacer.ShowMessage($"{data.useVerb} {data.itemName}   {data.EffectsText}", 2f);

        // A drunk canteen is kept (empty): fill it again at fresh water.
        if (string.Equals(data.itemName, PlayerWaterUse.FullCanteen, System.StringComparison.OrdinalIgnoreCase))
        {
            counter.AddItem(PlayerWaterUse.EmptyCanteen, 1);
            BuildingPlacer.ShowMessage($"{data.useVerb} {data.itemName}   {data.EffectsText}   (the canteen is empty - fill it at fresh water)", 2.5f);
        }

        // Raw / bad food can make you sick; herbs and medicine cure it. (After the eat message so it stays on screen.)
        if (stats != null)
        {
            if (data.curesSickness && stats.IsSick)
            {
                stats.CureSickness();
                BuildingPlacer.ShowMessage($"{data.useVerb} {data.itemName}   You feel better", 2.5f);
            }
            else if (data.sicknessChance > 0f && Random.value < data.sicknessChance)
                stats.MakeSick(data.sicknessSeconds);
        }
        return true;
    }

    /// <summary>Takes one of this item out of the bag (it is used up).</summary>
    public static bool RemoveOne(InventoryItemCounter counter, string itemName)
    {
        if (counter == null || counter.GetResourceCount(itemName) <= 0) return false;
        if (!counter.RemoveItem(itemName, 1)) return false;
        GameObject kept = counter.TakeCarriedObject(itemName);
        if (kept != null) Object.Destroy(kept);
        return true;
    }

    // ---------------------------------------------------------------- dropping on the ground

    /// <summary>Drops everything of this bag item on the ground in front of the player. Returns how many.</summary>
    public static int DropBagItem(InventoryItemCounter counter, string itemName, float forwardDistance = DefaultDropDistance)
    {
        if (counter == null || string.IsNullOrEmpty(itemName)) return 0;
        int total = counter.GetResourceCount(itemName);
        int dropped = 0;
        for (int i = 0; i < total; i++)
        {
            if (!DropOne(counter, itemName, dropped, forwardDistance)) break;
            dropped++;
        }

        if (dropped > 0) BuildingPlacer.ShowMessage(dropped > 1 ? $"Dropped {itemName} x{dropped}" : $"Dropped {itemName}", 1.5f);
        else BuildingPlacer.ShowMessage($"{itemName} can't be dropped");
        return dropped;
    }

    /// <summary>Drops whatever is in this hand slot (0-3) on the ground in front of the player.</summary>
    public static int DropHandSlot(PlayerInventory hotbar, InventoryItemCounter counter, int hand, float forwardDistance = DefaultDropDistance)
    {
        if (hotbar == null || hotbar.IsSlotEmpty(hand)) return 0;
        string itemName = hotbar.GetSlotName(hand);
        Transform player = counter != null ? counter.transform : hotbar.transform;
        GetDropPoint(player, 0, forwardDistance, out _, out _, out Vector3 velocity);
        int dropped = hotbar.DropSlot(hand, n => { GetDropPoint(player, n, forwardDistance, out Vector3 p, out _, out _); return p; }, velocity);
        if (dropped > 0) BuildingPlacer.ShowMessage(dropped > 1 ? $"Dropped {itemName} x{dropped}" : $"Dropped {itemName}", 1.5f);
        else BuildingPlacer.ShowMessage($"{itemName} can't be dropped");
        return dropped;
    }

    /// <summary>Drops one bag item (the same object that was picked up, or its World Prefab).</summary>
    static bool DropOne(InventoryItemCounter counter, string itemName, int n, float forwardDistance)
    {
        if (counter.GetResourceCount(itemName) <= 0) return false;
        GetDropPoint(counter.transform, n, forwardDistance, out Vector3 pos, out Quaternion rot, out Vector3 vel);

        GameObject kept = counter.TakeCarriedObject(itemName);
        if (kept != null && StoryItem.BlocksDrop(kept.transform)) { counter.RegisterCarriedObject(itemName, kept); return false; }   // story items stay
        if (kept != null)
        {
            int amount = 1;
            InventoryItemObject pickup = kept.GetComponent<InventoryItemObject>();
            if (pickup != null) amount = Mathf.Max(1, pickup.amount);
            amount = Mathf.Min(amount, counter.GetResourceCount(itemName));
            if (!counter.RemoveItem(itemName, amount)) { counter.RegisterCarriedObject(itemName, kept); return false; }
            if (pickup != null) { pickup.amount = amount; pickup.ReturnToWorld(pos, rot, vel, PlayerOf(counter.transform)); }
            else DropPlacement.Place(kept, pos, rot, vel, ViewPoint(), PlayerOf(counter.transform));
            return true;
        }

        // Nothing was kept (e.g. wood from a chopped tree): spawn the item's World Prefab if it has one.
        InventoryItemData data = InventoryItemData.Find(itemName);
        if (data != null && data.worldPrefab != null && counter.RemoveItem(itemName, 1))
        {
            GameObject spawned = Object.Instantiate(data.worldPrefab, pos, rot);
            DropPlacement.Place(spawned, pos, rot, vel, ViewPoint(), PlayerOf(counter.transform));
            return true;
        }
        return false;
    }

    /// <summary>The player (its colliders never count as ground or wall for a drop).</summary>
    static Transform PlayerOf(Transform t)
    {
        Cube_Player_Movement p = t.GetComponentInParent<Cube_Player_Movement>();
        if (p == null) p = Object.FindFirstObjectByType<Cube_Player_Movement>();
        return p != null ? p.transform : t;
    }

    /// <summary>The player's eyes, so a drop never ends up on the far side of a wall / slope.</summary>
    static Vector3? ViewPoint() => Camera.main != null ? Camera.main.transform.position : (Vector3?)null;

    /// <summary>Where the n-th dropped item lands: in front of the player, spread a little so they don't overlap.</summary>
    public static void GetDropPoint(Transform player, int n, float forwardDistance, out Vector3 pos, out Quaternion rot, out Vector3 vel)
    {
        Transform view = Camera.main != null ? Camera.main.transform : player;
        Vector3 fwd = Vector3.ProjectOnPlane(view.forward, Vector3.up);
        if (fwd.sqrMagnitude < 0.0001f) fwd = player.forward;
        fwd.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, fwd);

        float side = ((n % 5) - 2) * 0.25f;
        float back = (n / 5) * 0.3f;
        pos = player.position + Vector3.up * 1.0f + fwd * (forwardDistance + back) + right * side;
        rot = Quaternion.LookRotation(fwd, Vector3.up);
        vel = fwd * 1.5f;
    }

    // ---------------------------------------------------------------- moving between the bag and the hand slots

    /// <summary>
    /// Bag -> a hand slot: the first empty one, or the selected one (whatever is there goes back to the bag).
    /// A hand item moves one, anything else its whole stack. Returns the hand slot used, or -1.
    /// </summary>
    public static int MoveBagToHand(PlayerInventory hotbar, string itemName)
    {
        if (hotbar == null || string.IsNullOrEmpty(itemName)) return -1;
        int target = -1;
        for (int i = 0; i < PlayerInventory.SlotCount; i++)
            if (hotbar.IsSlotEmpty(i)) { target = i; break; }
        if (target < 0) target = Mathf.Clamp(hotbar.ActiveSlot, 0, PlayerInventory.SlotCount - 1);
        return hotbar.MoveBagToSlot(itemName, target) ? target : -1;
    }

    // ---------------------------------------------------------------- text

    /// <summary>The details text of an item: its description, plus what using it does for food / drink / medicine.</summary>
    public static string DescribeItem(InventoryItemData item, bool inHandSlot, KeyCode useKey)
    {
        if (item == null) return string.Empty;
        string text = item.description;
        if (item.consumable && !inHandSlot)
        {
            string effects = item.EffectsText;
            if (!string.IsNullOrEmpty(effects)) text += (string.IsNullOrEmpty(text) ? "" : "\n\n") + effects;
            if (useKey != KeyCode.None) text += $"\n\n[{useKey}]: {item.useVerb}";
        }
        return text;
    }
}

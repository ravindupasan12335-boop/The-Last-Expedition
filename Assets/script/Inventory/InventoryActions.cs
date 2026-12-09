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
        if (stats != null)
        {
            float v = data.restoreVariance;
            float k() => 1f + Random.Range(-v, v);   // spec: +/-10-15% on food restore
            stats.Restore(data.hungerRestore > 0f ? data.hungerRestore * k() : data.hungerRestore,
                          data.waterRestore > 0f ? data.waterRestore * k() : data.waterRestore,
                          data.healthRestore > 0f ? data.healthRestore * k() : data.healthRestore,
                          data.staminaRestore);
        }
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
            if (data.curesSickness && (stats.IsSick || stats.IsPoisoned))
            {
                stats.CureSickness();
                stats.CurePoison();
                BuildingPlacer.ShowMessage($"{data.useVerb} {data.itemName}   You feel better", 2.5f);
            }
            else if (data.sicknessChance > 0f && Random.value < data.sicknessChance)
                stats.MakeSick(data.sicknessSeconds, data.sicknessHealthPerMinute, data.sicknessWaterPerMinute);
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
        if (hotbar.IsSlotStack(hand))
        {
            // A stack: its own hidden objects, and the World Prefab for any without one (like the bag drops)
            var objects = new System.Collections.Generic.List<GameObject>();
            int taken = hotbar.TakeFromStack(hand, hotbar.GetSlotCount(hand), objects);
            int left = DropTaken(player, itemName, taken, objects, forwardDistance);
            if (left > 0) { hotbar.PutStack(hand, itemName, left, null); if (left == taken) BuildingPlacer.ShowMessage($"{itemName} can't be dropped"); }
            return taken - left;
        }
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

    // ---------------------------------------------------------------- part of a stack (backpack shortcuts)

    /// <summary>How many items one hidden world object stands for (a pickup can be "3 sticks").</summary>
    public static int AmountOf(GameObject o)
    {
        InventoryItemObject p = o != null ? o.GetComponent<InventoryItemObject>() : null;
        return p != null ? Mathf.Max(1, p.amount) : 1;
    }

    /// <summary>
    /// Moves hidden world objects worth exactly <paramref name="amount"/> items from <paramref name="pool"/> into
    /// <paramref name="taken"/>. A pickup worth more than is still needed is split in two (a hidden copy with the
    /// rest), so the counts and the objects always match. Returns how many items the taken objects stand for.
    /// </summary>
    public static int TakeObjects(System.Collections.Generic.List<GameObject> pool, int amount, System.Collections.Generic.List<GameObject> taken)
    {
        int got = 0;
        pool.RemoveAll(o => o == null);
        while (got < amount && pool.Count > 0)
        {
            GameObject o = pool[pool.Count - 1];
            int a = AmountOf(o);
            int need = amount - got;
            if (a <= need) { pool.RemoveAt(pool.Count - 1); taken.Add(o); got += a; continue; }
            // worth more than needed: split it
            InventoryItemObject pickup = o.GetComponent<InventoryItemObject>();
            GameObject part = Object.Instantiate(o, o.transform.parent);
            part.name = o.name;
            part.SetActive(false);
            part.GetComponent<InventoryItemObject>().amount = need;
            pickup.amount = a - need;
            taken.Add(part);
            got += need;
        }
        return got;
    }

    /// <summary>Takes <paramref name="amount"/> of a bag item out of the bag, with its hidden world objects. False if the bag has fewer.</summary>
    public static bool TakeFromBag(InventoryItemCounter counter, string itemName, int amount, System.Collections.Generic.List<GameObject> objectsOut)
    {
        if (counter == null || amount <= 0 || counter.GetResourceCount(itemName) < amount) return false;
        var pool = new System.Collections.Generic.List<GameObject>();
        GameObject g;
        while ((g = counter.TakeCarriedObject(itemName)) != null) pool.Add(g);
        int whole = counter.GetResourceCount(itemName);
        if (amount >= whole) objectsOut.AddRange(pool);   // all of it: every object goes along
        else
        {
            TakeObjects(pool, amount, objectsOut);
            foreach (GameObject rest in pool) counter.RegisterCarriedObject(itemName, rest);   // the rest stays in the bag
        }
        counter.RemoveItem(itemName, amount);
        return true;
    }

    /// <summary>
    /// Drops <paramref name="amount"/> items (taken out of the inventory already) in front of the player: their own
    /// hidden objects, and the item's World Prefab for any without one. Returns how many could NOT be dropped
    /// (no object and no World Prefab): the caller puts those back.
    /// </summary>
    public static int DropTaken(Transform player, string itemName, int amount, System.Collections.Generic.List<GameObject> objects, float forwardDistance = DefaultDropDistance)
    {
        int n = 0, left = amount;
        foreach (GameObject o in objects)
        {
            if (o == null || left <= 0) continue;
            GetDropPoint(player, n++, forwardDistance, out Vector3 pos, out Quaternion rot, out Vector3 vel);
            InventoryItemObject pickup = o.GetComponent<InventoryItemObject>();
            left -= AmountOf(o);
            if (pickup != null) pickup.ReturnToWorld(pos, rot, vel, PlayerOf(player));
            else DropPlacement.Place(o, pos, rot, vel, ViewPoint(), PlayerOf(player));
        }
        InventoryItemData data = InventoryItemData.Find(itemName);
        while (left > 0 && data != null && data.worldPrefab != null)
        {
            GetDropPoint(player, n++, forwardDistance, out Vector3 pos, out Quaternion rot, out Vector3 vel);
            GameObject spawned = Object.Instantiate(data.worldPrefab, pos, rot);
            DropPlacement.Place(spawned, pos, rot, vel, ViewPoint(), PlayerOf(player));
            left--;
        }
        int dropped = amount - Mathf.Max(0, left);
        if (dropped > 0) BuildingPlacer.ShowMessage(dropped > 1 ? $"Dropped {itemName} x{dropped}" : $"Dropped {itemName}", 1.5f);
        return Mathf.Max(0, left);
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

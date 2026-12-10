using UnityEngine;

/// <summary>
/// Item stats in use (the values are on each item's LiftableObject: Attack Power, Max Durability, Durability).
///   Wear:   one hit that landed uses one durability; at 0 the item breaks (removed from the hand / inventory).
///   Damage: the attack power of the weapon that is hitting right now, for the animals (else their own default).
/// </summary>
public static class ItemDurability
{
    static float attack; static int attackFrame = -1;
    static bool chops; static int chopFrame = -1;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { attack = 0f; attackFrame = -1; chops = false; chopFrame = -1; }

    /// <summary>Call right before sending OnAxeHit / OnSpearHit: the animals then take this item's Attack Power.</summary>
    public static void BeginHit(GameObject weapon)
    {
        LiftableObject l = weapon != null ? weapon.GetComponentInParent<LiftableObject>() : null;
        attack = l != null ? l.attackPower : 0f;
        attackFrame = Time.frameCount;
        FireaxeObject axe = weapon != null ? weapon.GetComponentInParent<FireaxeObject>() : null;
        chops = axe != null && axe.CanChopTrees;
        chopFrame = Time.frameCount;
    }

    /// <summary>The stone axe (first-person view model) is swinging: it may chop trees.</summary>
    public static void BeginChop() { chops = true; chopFrame = Time.frameCount; }

    /// <summary>A hand weapon swung / stabbed this frame (so a tree it can't chop says why).</summary>
    public static bool HandHitNow => chopFrame == Time.frameCount;

    /// <summary>The hit happening now is from the stone axe, the fire axe or the machete (only they damage trees).</summary>
    public static bool CanChopNow => chopFrame == Time.frameCount && chops;

    /// <summary>Damage of the current swing / stab (the weapon's Attack Power, or fallback when it has none).</summary>
    public static float Damage(float fallback) => Balance.Vary(attackFrame == Time.frameCount && attack > 0f ? attack : fallback);

    /// <summary>Damage of a thrown item that hit (its Attack Power, or fallback).</summary>
    public static float Thrown(Collision c, float fallback)
    {
        LiftableObject l = c != null && c.collider != null ? c.collider.GetComponentInParent<LiftableObject>() : null;
        return Balance.Vary(l != null && l.attackPower > 0f ? l.attackPower * Balance.ThrownMultiplier : fallback);   // spec: thrown x1.5
    }

    /// <summary>One use of this item (does nothing if it has no durability).</summary>
    public static void Wear(GameObject tool, int uses = 1)
    {
        LiftableObject d = tool != null ? tool.GetComponentInParent<LiftableObject>() : null;
        if (d == null || !d.HasDurability || d.durability <= 0) return;
        int before = d.durability;
        d.durability = Mathf.Max(0, d.durability - Mathf.Max(1, uses));
        string label = Label(d);
        if (d.durability <= 0) { Break(d, label); return; }
        int warnAt = Mathf.CeilToInt(d.maxDurability * 0.1f);
        if (before > warnAt && d.durability <= warnAt) BuildingPlacer.ShowMessage($"Your {label} is about to break", 2f);
    }

    static string Label(LiftableObject l)
    {
        var w = l.GetComponent<WorldObject>();
        return w != null && !string.IsNullOrEmpty(w.displayName) ? w.displayName : l.objectName;
    }

    static void Break(LiftableObject l, string label)
    {
        BuildingPlacer.ShowMessage($"Your {label} broke", 2.5f);
        UIAudio.ItemBreaks(); // the item-breaks sound
        var inv = Object.FindAnyObjectByType<PlayerInventory>();
        if (inv != null && inv.TryConsume(o => o == l)) return;
        Object.Destroy(l.gameObject);
    }
}

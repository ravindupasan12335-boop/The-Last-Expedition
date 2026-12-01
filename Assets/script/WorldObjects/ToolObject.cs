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
    public enum UseMotion { Auto, Chop, Hammering, Screwing }

    [Header("Tool")]
    [Tooltip("What kind of tool this is (used by repair / crafting checks).")]
    public ToolKind toolKind = ToolKind.Other;

    [Header("Tool: Use Animation (left click, hold to repeat)")]
    [Tooltip("Auto = Hammer hammers, Screwdriver screws, other tools chop (the Fire Axe: Swing values).")]
    public UseMotion useMotion = UseMotion.Auto;

    [Header("Tool: Hammering")]
    [Tooltip("How far the head is lifted before each blow (degrees).")]
    public float hammerRaiseAngle = 55f;
    [Tooltip("How far past the rest pose the blow goes (degrees).")]
    public float hammerStrikeAngle = 15f;
    [Tooltip("Hand moves up / back while raising (camera space).")]
    public Vector3 hammerRaiseOffset = new Vector3(0.01f, 0.07f, -0.04f);
    [Tooltip("Hand moves down / forward on the blow (camera space).")]
    public Vector3 hammerStrikeOffset = new Vector3(0f, -0.03f, 0.05f);
    [Tooltip("Part of each blow spent raising (slow), the rest is the fast strike and the bounce back.")]
    [Range(0.2f, 0.8f)] public float hammerRaisePortion = 0.55f;
    [Tooltip("Part of each blow spent striking down (fast).")]
    [Range(0.05f, 0.4f)] public float hammerStrikePortion = 0.15f;
    [Tooltip("Turns the blow sideways if the head isn't coming down straight (degrees around the view).")]
    public float hammerSwingTilt = 0f;

    [Header("Tool: Screwing")]
    [Tooltip("How far the screwdriver turns each way (degrees around its own length).")]
    public float screwTwistAngle = 75f;
    [Tooltip("Twists (turn right + back) per use. Holding the button keeps screwing.")]
    [Min(1)] public int screwTwistsPerUse = 2;
    [Tooltip("Pushed forward into the screw while turning (metres).")]
    public float screwPushForward = 0.07f;
    [Tooltip("Turn quickly one way and slowly back (like a real hand), instead of evenly.")]
    public bool screwRatchet = true;

    [Header("Tool: Pivot")]
    [Tooltip("Rotate around where the hand holds it (Grip Position), so the handle stays in the hand.")]
    public bool rotateAroundGrip = true;

    // Tool geometry in the tool's own space (found from its mesh).
    Vector3 lengthAxisLocal = Vector3.up;
    Vector3 centerLocal;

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

        if (toolKind == ToolKind.Hammer) swingDuration = 0.45f;
        if (toolKind == ToolKind.Screwdriver) swingDuration = 0.8f;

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

    protected override void Awake()
    {
        base.Awake();
        MeasureTool();
    }

    UseMotion Motion => useMotion != UseMotion.Auto ? useMotion
        : toolKind == ToolKind.Hammer ? UseMotion.Hammering
        : toolKind == ToolKind.Screwdriver ? UseMotion.Screwing
        : UseMotion.Chop;

    /// <summary>Finds the tool's length direction and centre from its mesh (in this object's own space).</summary>
    void MeasureTool()
    {
        bool first = true;
        Bounds b = new Bounds();
        foreach (MeshFilter mf in GetComponentsInChildren<MeshFilter>())
        {
            if (mf.sharedMesh == null) continue;
            Bounds mb = mf.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 c = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                Vector3 p = transform.InverseTransformPoint(mf.transform.TransformPoint(c));
                if (first) { b = new Bounds(p, Vector3.zero); first = false; } else b.Encapsulate(p);
            }
        }
        if (first) return;
        centerLocal = b.center;
        Vector3 size = b.size;
        lengthAxisLocal = size.x >= size.y && size.x >= size.z ? Vector3.right : (size.y >= size.z ? Vector3.up : Vector3.forward);
    }

    protected override bool EvaluateSwing(float t, out Quaternion cameraRotation, out Vector3 offset)
    {
        switch (Motion)
        {
            case UseMotion.Hammering: return Hammering(t, out cameraRotation, out offset);
            case UseMotion.Screwing: return Screwing(t, out cameraRotation, out offset);
            default: return base.EvaluateSwing(t, out cameraRotation, out offset);
        }
    }

    /// <summary>Hammer blow: lift the head slowly, strike down fast, small bounce, back to rest.</summary>
    bool Hammering(float t, out Quaternion rot, out Vector3 offset)
    {
        float raiseEnd = hammerRaisePortion;
        float strikeEnd = Mathf.Min(0.95f, raiseEnd + hammerStrikePortion);
        float angle; // + = head up / back, - = head down / forward (camera pitch)
        bool hit = false;
        if (t < raiseEnd)
        {
            float k = Smooth(t / raiseEnd);
            angle = hammerRaiseAngle * k;
            offset = hammerRaiseOffset * k;
        }
        else if (t < strikeEnd)
        {
            float k = (t - raiseEnd) / (strikeEnd - raiseEnd);
            k = k * k; // accelerates into the blow
            angle = Mathf.Lerp(hammerRaiseAngle, -hammerStrikeAngle, k);
            offset = Vector3.Lerp(hammerRaiseOffset, hammerStrikeOffset, k);
            hit = k >= 0.9f;
        }
        else
        {
            float k = Smooth((t - strikeEnd) / (1f - strikeEnd));
            float bounce = Mathf.Sin(k * Mathf.PI) * hammerStrikeAngle * 0.25f;
            angle = Mathf.Lerp(-hammerStrikeAngle, 0f, k) + bounce;
            offset = Vector3.Lerp(hammerStrikeOffset, Vector3.zero, k);
            hit = true;
        }
        rot = Quaternion.AngleAxis(hammerSwingTilt, Vector3.forward) * Quaternion.AngleAxis(-angle, Vector3.right);
        offset += PivotCorrection(rot);
        return hit;
    }

    /// <summary>Screwdriver: push in and twist around its own length, a few times per use.</summary>
    bool Screwing(float t, out Quaternion rot, out Vector3 offset)
    {
        // In and out once per use, twisting while in.
        float push = Mathf.Sin(Mathf.Clamp01(t) * Mathf.PI);
        float phase = t * screwTwistsPerUse;            // one twist per whole number
        float f = phase - Mathf.Floor(phase);           // 0..1 inside this twist
        float twist;
        if (screwRatchet)
            twist = f < 0.35f ? Smooth(f / 0.35f) : 1f - Smooth((f - 0.35f) / 0.65f); // quick turn, slow return
        else
            twist = Mathf.Sin(f * Mathf.PI);
        float angle = twist * screwTwistAngle * push;

        Vector3 axisCam = Quaternion.Euler(holdEuler) * lengthAxisLocal;
        rot = Quaternion.AngleAxis(angle, axisCam.normalized);
        // Spin around the shaft itself (its centre line), not around the hand: it turns in place.
        offset = new Vector3(0f, 0f, screwPushForward * push) + PivotCorrection(rot, centerLocal);
        return t >= 0.5f; // "hit" (use) at the deepest point
    }

    /// <summary>Extra offset so a rotation turns around the hand (Grip Position) instead of the object's origin.</summary>
    Vector3 PivotCorrection(Quaternion rot)
    {
        if (!rotateAroundGrip) return Vector3.zero;
        return PivotCorrection(rot, centerLocal + gripPosition);
    }

    /// <summary>Extra offset so a rotation turns around this point (in the tool's own space).</summary>
    Vector3 PivotCorrection(Quaternion rot, Vector3 pivotLocal)
    {
        Vector3 pivotCam = Quaternion.Euler(holdEuler) * pivotLocal;
        return pivotCam - rot * pivotCam;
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

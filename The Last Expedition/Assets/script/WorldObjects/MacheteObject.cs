using UnityEngine;

/// <summary>
/// BRANCH: a machete. Same as the fire axe (F picks it up into your hand, hold left click to keep slashing,
/// hits chop trees / hit WorldObjects, bob while walking, tap G drop / hold G throw), with machete defaults:
/// lighter, faster, a sideways slash instead of an overhead chop.
/// Every value (Fire Axe: Pose / Swing / Hit / Bob sections) is this machete's own: changing it here
/// does not change the fire axe or the main axe.
/// </summary>
public class MacheteObject : FireaxeObject
{
    protected override void Reset()
    {
        base.Reset();
        displayName = "Machete";

        // Lighter and faster than the fire axe.
        swingDuration = 0.38f;
        windUpPortion = 0.28f;
        strikeEndPortion = 0.5f;
        hitMoment = 0.55f;
        swingRange = 1.8f;
        swingHitRadius = 0.25f;     // a slash sweeps wider
        swingForce = 4f;
        hitsPerSwing = 1;

        // Sideways slash: wind up to the right, cut across to the left.
        windUpEuler = new Vector3(-15f, 45f, 35f);
        windUpOffset = new Vector3(0.12f, 0.06f, -0.05f);
        strikeEuler = new Vector3(35f, -70f, -25f);
        strikeOffset = new Vector3(-0.22f, -0.06f, 0.12f);

        // Held like a blade, tip forward and up.
        holdPosition = new Vector3(0.22f, -0.22f, 0.5f);
        holdEuler = new Vector3(55f, -5f, -10f);
        gripPosition = new Vector3(0.02f, -0.02f, -0.18f);
        gripRotation = new Vector3(0f, 0f, 90f);

        if (TryGetComponent(out LiftableObject l)) l.weight = 1.2f;
    }
}

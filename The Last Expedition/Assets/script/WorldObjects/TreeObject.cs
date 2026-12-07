using System.Collections;
using UnityEngine;

/// <summary>
/// BRANCH: a tree. Chop it with the axe (or hit it with thrown rocks): it shakes on every hit,
/// falls over after "Hits To Break", then turns into its "Spawn On Break" pieces (logs) and disappears.
/// Not grabbable.
/// </summary>
public class TreeObject : WorldObject
{
    [Header("Tree: Falling")]
    [Tooltip("Fall over before turning into logs. Off = break instantly.")]
    public bool fallWhenChopped = true;
    [Tooltip("Mass while falling (heavier = slower, heavier landing).")]
    public float fallMass = 150f;
    [Tooltip("Push that starts the fall, away from the hit.")]
    public float fallPush = 4f;
    [Tooltip("Seconds lying on the ground before it turns into logs.")]
    public float timeOnGround = 4f;
    public AudioClip fallSound;

    bool falling;

    void Reset()
    {
        displayName = "Tree";
        breakable = true;
        hitsToBreak = 5;
        hitShakeAngle = 2f;
        paintSpacing = 3f;
        paintRandomTilt = 3f;
        paintAlignToSurface = false; // trees grow straight up, even on slopes
        paintSinkDepth = 0.1f;
    }

    protected override void OnBreak(Vector3 point, Vector3 direction)
    {
        if (!fallWhenChopped || falling)
        {
            Shatter();
            return;
        }
        StartCoroutine(Fall(direction));
    }

    IEnumerator Fall(Vector3 direction)
    {
        falling = true;
        PlaySound(fallSound, transform.position);
        WoodChopFX.TreeFalls(gameObject); // leaves shower off the canopy as it falls

        foreach (MeshCollider mc in GetComponentsInChildren<MeshCollider>()) mc.convex = true; // a moving body needs convex colliders
        if (!TryGetComponent(out Rigidbody rb)) rb = gameObject.AddComponent<Rigidbody>();
        rb.isKinematic = false;
        rb.mass = fallMass;
        rb.interpolation = RigidbodyInterpolation.Interpolate;

        Vector3 push = Vector3.ProjectOnPlane(direction, Vector3.up);
        if (push.sqrMagnitude < 0.0001f) push = transform.forward;
        Bounds b = GetBounds();
        rb.AddForceAtPosition(push.normalized * fallPush * fallMass, new Vector3(b.center.x, b.max.y, b.center.z), ForceMode.Impulse);

        yield return new WaitForSeconds(timeOnGround);
        Shatter();
    }
}

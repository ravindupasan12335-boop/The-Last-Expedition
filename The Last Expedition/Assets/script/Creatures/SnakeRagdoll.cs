using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Snake ragdoll. While the snake is alive nothing changes: the Animator drives the bones, and the bone colliders
/// ("SnakeCollider" children of the spine / tail / head bones) belong to the snake's kinematic root Rigidbody, so
/// weapon hits still reach SnakeAI. When Activate() is called (SnakeAI does it on death):
///
///   - the Animator is switched off, so the body keeps its last pose and then goes limp,
///   - every spine / neck / head / tail bone gets a Rigidbody, chained to the bone before it with a CharacterJoint
///     (limited bend and twist, so it flops like a snake instead of folding into a knot),
///   - an optional push is applied where it was hit.
///
/// Freeze() makes it static again (SnakeAI calls it before sinking the body into the ground).
/// Added automatically by SnakeAI if missing; add it yourself to tune the values.
/// </summary>
[DisallowMultipleComponent]
public class SnakeRagdoll : MonoBehaviour
{
    [Tooltip("Total mass of the snake's body (kg), shared over the bones.")]
    [Min(0.01f)] public float totalMass = 3f;
    [Tooltip("How far each joint can bend sideways / up-down (degrees).")]
    [Range(1f, 90f)] public float bendLimit = 35f;
    [Tooltip("How far each joint can twist around the body (degrees).")]
    [Range(0f, 90f)] public float twistLimit = 15f;
    [Tooltip("Slows the flopping down (air drag on each bone).")]
    [Min(0f)] public float linearDamping = 0.6f;
    [Min(0f)] public float angularDamping = 2f;
    [Tooltip("Joint springiness: higher = the body tends back to the pose it died in (0 = fully limp).")]
    [Min(0f)] public float stiffness = 0f;
    [Tooltip("Multiplies the push given by the killing blow.")]
    [Min(0f)] public float hitForceMultiplier = 1f;
    [Tooltip("Physics solver iterations per bone (higher = steadier chain).")]
    [Range(4, 30)] public int solverIterations = 12;

    public bool IsActive { get; private set; }

    // Bones in chain order. Each one's ragdoll parent is the nearest earlier bone above it in the hierarchy.
    static readonly string[] BoneNames =
    {
        "Hips",
        "BN_Spine_01", "BN_Spine_02", "BN_Spine_03", "BN__Neck_01", "BN__Neck_02", "BN_Head_01",
        "BN_Tail_01", "BN_Tail_02", "BN_Tail_03", "BN_Tail_04", "BN_Tail_05", "BN_Tail_06",
    };

    readonly List<Rigidbody> bodies = new List<Rigidbody>();
    readonly List<Collider> addedColliders = new List<Collider>();
    Animator animator;

    void Awake()
    {
        animator = GetComponentInChildren<Animator>();
    }

    /// <summary>Goes limp. hitPoint / force: the killing blow (force in N·s, world space; zero = none).</summary>
    public void Activate(Vector3 hitPoint, Vector3 force)
    {
        if (IsActive) return;
        IsActive = true;

        if (animator != null) animator.enabled = false;

        var bones = new List<Transform>();
        foreach (string n in BoneNames)
        {
            Transform b = Find(n);
            if (b != null) bones.Add(b);
        }
        if (bones.Count == 0) { Debug.LogWarning($"SnakeRagdoll ({name}): no snake bones found.", this); return; }

        float boneMass = totalMass / bones.Count;
        float size = Mathf.Max(0.01f, transform.lossyScale.y);
        var bodyOf = new Dictionary<Transform, Rigidbody>();

        foreach (Transform bone in bones)
        {
            // A bone without its own collider (e.g. the hips) still needs one so it can't sink through the ground.
            if (bone.GetComponentInChildren<Collider>() == null || !HasOwnCollider(bone))
            {
                var s = bone.gameObject.AddComponent<SphereCollider>();
                s.radius = 0.08f * size / AvgScale(bone);
                addedColliders.Add(s);
            }

            var rb = bone.gameObject.AddComponent<Rigidbody>();
            rb.mass = boneMass;
            rb.linearDamping = linearDamping;
            rb.angularDamping = angularDamping;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            rb.solverIterations = solverIterations;
            rb.solverVelocityIterations = Mathf.Max(2, solverIterations / 3);
            bodies.Add(rb);
            bodyOf[bone] = rb;
        }

        foreach (Transform bone in bones)
        {
            Rigidbody parentBody = null;
            for (Transform p = bone.parent; p != null && p != transform; p = p.parent)
                if (bodyOf.TryGetValue(p, out parentBody)) break;
            if (parentBody == null) continue; // the hips: free

            var joint = bone.gameObject.AddComponent<CharacterJoint>();
            joint.connectedBody = parentBody;
            joint.enableCollision = false;
            joint.enablePreprocessing = false;

            // Twist axis = along the bone (towards its first ragdoll child, else away from its parent).
            Vector3 along = Vector3.zero;
            foreach (Transform c in bone)
                if (bodyOf.ContainsKey(c)) { along = bone.InverseTransformDirection(c.position - bone.position); break; }
            if (along.sqrMagnitude < 1e-8f) along = bone.InverseTransformDirection(bone.position - parentBody.position);
            if (along.sqrMagnitude < 1e-8f) along = Vector3.up;
            along.Normalize();
            Vector3 swing = Vector3.Cross(along, Mathf.Abs(Vector3.Dot(along, Vector3.up)) > 0.9f ? Vector3.right : Vector3.up).normalized;
            joint.axis = along;
            joint.swingAxis = swing;

            var twistSpring = new SoftJointLimitSpring { spring = stiffness, damper = stiffness * 0.1f };
            joint.twistLimitSpring = twistSpring;
            joint.swingLimitSpring = twistSpring;
            joint.lowTwistLimit = new SoftJointLimit { limit = -twistLimit };
            joint.highTwistLimit = new SoftJointLimit { limit = twistLimit };
            joint.swing1Limit = new SoftJointLimit { limit = bendLimit };
            joint.swing2Limit = new SoftJointLimit { limit = bendLimit };
        }

        if (force.sqrMagnitude > 0f && hitForceMultiplier > 0f)
        {
            Rigidbody nearest = null;
            float best = float.MaxValue;
            foreach (var rb in bodies)
            {
                float d = (rb.worldCenterOfMass - hitPoint).sqrMagnitude;
                if (d < best) { best = d; nearest = rb; }
            }
            if (nearest != null) nearest.AddForceAtPosition(force * hitForceMultiplier, hitPoint, ForceMode.Impulse);
        }
    }

    /// <summary>Stops the physics (bodies kinematic, colliders off) so the body can be moved / sunk by script.</summary>
    public void Freeze()
    {
        foreach (var rb in bodies)
        {
            if (rb == null) continue;
            rb.isKinematic = true;
            foreach (var c in rb.GetComponentsInChildren<Collider>()) c.enabled = false;
        }
    }

    bool HasOwnCollider(Transform bone)
    {
        // Colliders on the bone itself or on its "SnakeCollider" holder (not on child bones further down).
        if (bone.GetComponent<Collider>() != null) return true;
        foreach (Transform c in bone)
            if (c.name == "SnakeCollider" && c.GetComponent<Collider>() != null) return true;
        return false;
    }

    Transform Find(string prefix)
    {
        foreach (Transform t in GetComponentsInChildren<Transform>(true))
            if (t.name.StartsWith(prefix)) return t;
        return null;
    }

    static float AvgScale(Transform t)
    {
        Vector3 s = t.lossyScale;
        return Mathf.Max(1e-5f, (Mathf.Abs(s.x) + Mathf.Abs(s.y) + Mathf.Abs(s.z)) / 3f);
    }
}

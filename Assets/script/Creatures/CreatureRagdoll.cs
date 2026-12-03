using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Ragdoll for animals. Nothing changes while the animal is alive. Activate() (called by its AI on death) switches the
/// Animator and the living colliders off, and gives every bone in Parts a Rigidbody, a collider and a joint, so the
/// body goes limp from the pose it died in. The parts' shapes were measured from the mesh and saved in the prefab.
/// </summary>
[DisallowMultipleComponent]
public class CreatureRagdoll : MonoBehaviour
{
    [Serializable]
    public class Part
    {
        public Transform bone;
        [Tooltip("Centre, rotation and size of the collider, in the bone's own space. Size z is the long side.")]
        public Vector3 center;
        public Quaternion rotation = Quaternion.identity;
        public Vector3 size;
        [Tooltip("Box for flat parts such as wings, otherwise a capsule.")]
        public bool box;
        public float mass = 1f;
        [Tooltip("How far the joint can bend (degrees).")]
        public float bend = 35f;
        [Tooltip("How far the joint can twist (degrees).")]
        public float twist = 15f;
    }

    [Tooltip("Parents must come before their children.")]
    public List<Part> parts = new List<Part>();
    [Tooltip("Speed given to the body by the killing blow (m/s).")]
    [Min(0f)] public float hitSpeed = 1.5f;
    [Tooltip("Rolls the body over onto its side when it dies (turning speed, radians per second). 0 = off.")]
    [Min(0f)] public float topple = 0f;
    [Min(0f)] public float linearDamping = 0.1f;
    [Min(0f)] public float angularDamping = 1.5f;
    [Range(4, 30)] public int solverIterations = 14;

    public bool IsActive { get; private set; }
    public IReadOnlyList<Rigidbody> Bodies => bodies;

    readonly List<Rigidbody> bodies = new List<Rigidbody>();

    /// <summary>Goes limp. velocity: how it was moving (m/s). push: direction of the killing blow (zero = none).</summary>
    public bool Activate(Vector3 velocity, Vector3 push)
    {
        if (IsActive) return true;
        parts.RemoveAll(p => p == null || p.bone == null);
        if (parts.Count == 0) return false;
        IsActive = true;

        foreach (Animator a in GetComponentsInChildren<Animator>()) a.enabled = false;
        foreach (Collider c in GetComponentsInChildren<Collider>()) c.enabled = false;
        foreach (SkinnedMeshRenderer r in GetComponentsInChildren<SkinnedMeshRenderer>()) r.updateWhenOffscreen = true;
        if (TryGetComponent(out Rigidbody root)) { root.isKinematic = true; root.detectCollisions = false; }

        var bodyOf = new Dictionary<Transform, Rigidbody>();
        var colliders = new List<Collider>();
        foreach (Part p in parts)
        {
            colliders.Add(AddCollider(p));
            var rb = p.bone.gameObject.AddComponent<Rigidbody>();
            rb.mass = Mathf.Max(0.02f, p.mass);
            rb.linearDamping = linearDamping;
            rb.angularDamping = angularDamping;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            rb.solverIterations = solverIterations;
            rb.solverVelocityIterations = 4;
            rb.maxDepenetrationVelocity = 1.5f; // overlapping parts ease apart instead of exploding
            bodies.Add(rb);
            bodyOf[p.bone] = rb;
        }
        foreach (Part p in parts)
        {
            Rigidbody parent = null;
            for (Transform t = p.bone.parent; t != null && t != transform; t = t.parent)
                if (bodyOf.TryGetValue(t, out parent)) break;
            if (parent != null) AddJoint(p, parent);
        }
        // Parts that already touch in the living pose (thigh and belly, folded wings...) never fight each other.
        for (int i = 0; i < colliders.Count; i++)
            for (int j = i + 1; j < colliders.Count; j++)
                if (Physics.ComputePenetration(
                        colliders[i], colliders[i].transform.position, colliders[i].transform.rotation,
                        colliders[j], colliders[j].transform.position, colliders[j].transform.rotation, out _, out _))
                    Physics.IgnoreCollision(colliders[i], colliders[j]);

        Vector3 kick = push.sqrMagnitude > 0.0001f ? (push.normalized + Vector3.up * 0.25f) * hitSpeed : Vector3.zero;
        Vector3 side = Vector3.Project(push, transform.right);
        if (side.sqrMagnitude < 0.01f) side = transform.right * (UnityEngine.Random.value < 0.5f ? -1f : 1f);
        Vector3 spin = Vector3.Cross(Vector3.up, side.normalized) * topple;
        foreach (Rigidbody rb in bodies)
        {
            rb.linearVelocity = velocity + kick + Vector3.Cross(spin, rb.worldCenterOfMass - transform.position);
            rb.angularVelocity = spin;
        }
        return true;
    }

    static Collider AddCollider(Part p)
    {
        var holder = new GameObject("RagdollCollider").transform;
        holder.gameObject.layer = p.bone.gameObject.layer;
        holder.SetParent(p.bone, false);
        holder.localPosition = p.center;
        holder.localRotation = p.rotation;
        if (p.box)
        {
            var b = holder.gameObject.AddComponent<BoxCollider>();
            b.size = p.size;
            return b;
        }
        var c = holder.gameObject.AddComponent<CapsuleCollider>();
        c.direction = 2;
        c.radius = (p.size.x + p.size.y) * 0.25f;
        c.height = p.size.z;
        return c;
    }

    static void AddJoint(Part p, Rigidbody parent)
    {
        var j = p.bone.gameObject.AddComponent<CharacterJoint>();
        j.connectedBody = parent;
        j.enableCollision = false;
        j.enablePreprocessing = false;
        j.enableProjection = true;
        Vector3 along = p.center.sqrMagnitude > 1e-8f ? p.center.normalized : Vector3.up;
        j.axis = along;
        j.swingAxis = Vector3.Cross(along, Mathf.Abs(along.y) > 0.9f ? Vector3.right : Vector3.up).normalized;
        j.lowTwistLimit = new SoftJointLimit { limit = -p.twist };
        j.highTwistLimit = new SoftJointLimit { limit = p.twist };
        j.swing1Limit = new SoftJointLimit { limit = p.bend };
        j.swing2Limit = new SoftJointLimit { limit = p.bend };
    }
}

using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Ragdoll for the serpent boss. Its bones are not parented to each other, so each one is joined to the next along the body.
/// </summary>
[DisallowMultipleComponent]
public class SerpentRagdoll : MonoBehaviour
{
    [Min(0.1f)] public float totalMass = 250f;
    [Tooltip("How far each joint can bend (degrees).")]
    public float bend = 60f;
    public float twist = 35f;
    [Tooltip("Speed given to the front of the body by the killing blow (m/s).")]
    public float hitSpeed = 4f;
    public float linearDamping = 0.15f, angularDamping = 0.6f;

    public bool IsActive { get; private set; }
    public IReadOnlyList<Rigidbody> Bodies => bodies;
    readonly List<Rigidbody> bodies = new List<Rigidbody>();

    /// Head, then body bones 2 to 28 (bone 1 sits in the same place as the head).
    public static Transform[] FindChain(Transform root)
    {
        var byName = new Dictionary<string, Transform>();
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true)) byName[t.name] = t;
        var list = new List<Transform> { byName["b_f_head_01"] };
        for (int i = 2; i <= 28; i++) list.Add(byName["b_f_body_" + i.ToString("00")]);
        return list.ToArray();
    }

    /// Thickness of the body at each bone (metres, size 1).
    public static float Radius(int i) => i == 0 ? 0.5f : i <= 14 ? 0.42f : Mathf.Lerp(0.42f, 0.08f, (i - 14) / 13f);

    /// Which way the snout points: from the head to the tip of the tongue.
    static Vector3 HeadForward(Transform head)
    {
        foreach (Transform t in head.GetComponentsInChildren<Transform>())
            if (t.name == "b_f_tongue_02") return (t.position - head.position).normalized;
        return head.forward;
    }

    public void Activate(Vector3 push)
    {
        if (IsActive) return;
        IsActive = true;
        foreach (Animator a in GetComponentsInChildren<Animator>()) a.enabled = false;
        foreach (Collider c in GetComponentsInChildren<Collider>()) c.enabled = false;
        if (TryGetComponent(out Rigidbody root)) { root.isKinematic = true; root.detectCollisions = false; }

        Transform[] chain = FindChain(transform);
        foreach (Transform t in GetComponentsInChildren<Transform>())
            if (t.name == "b_f_body_01") { t.SetParent(chain[0], true); break; }

        float size = Mathf.Max(0.01f, transform.lossyScale.y);
        var cols = new List<Collider>();
        for (int i = 0; i < chain.Length; i++)
        {
            var holder = new GameObject("RagdollCollider").transform;
            holder.gameObject.layer = gameObject.layer;
            holder.SetParent(chain[i], false);
            var s = holder.gameObject.AddComponent<SphereCollider>();
            s.radius = Mathf.Max(0.12f, Radius(i)) * size / Mathf.Max(1e-4f, chain[i].lossyScale.x);
            cols.Add(s);
        }
        // The head is long: a second ball for the snout.
        var snout = new GameObject("RagdollCollider").transform;
        snout.gameObject.layer = gameObject.layer;
        snout.SetParent(chain[0], false);
        snout.position = chain[0].position + HeadForward(chain[0]) * (0.75f * size);
        var ball = snout.gameObject.AddComponent<SphereCollider>();
        ball.radius = 0.35f * size / Mathf.Max(1e-4f, chain[0].lossyScale.x);
        for (int i = 0; i < chain.Length; i++)
        {
            var rb = chain[i].gameObject.AddComponent<Rigidbody>();
            rb.mass = totalMass / chain.Length;
            rb.linearDamping = linearDamping;
            rb.angularDamping = angularDamping;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            rb.solverIterations = 20;
            rb.solverVelocityIterations = 6;
            rb.maxDepenetrationVelocity = 1.5f; // overlapping parts ease apart instead of exploding
            bodies.Add(rb);
        }
        for (int i = 1; i < chain.Length; i++)
        {
            var j = chain[i].gameObject.AddComponent<CharacterJoint>();
            j.connectedBody = bodies[i - 1];
            j.enableCollision = false;
            j.enablePreprocessing = false;
            j.enableProjection = true;
            Vector3 along = chain[i].InverseTransformDirection(chain[i - 1].position - chain[i].position).normalized;
            j.axis = along;
            j.swingAxis = Vector3.Cross(along, Mathf.Abs(along.y) > 0.9f ? Vector3.right : Vector3.up).normalized;
            j.lowTwistLimit = new SoftJointLimit { limit = -twist };
            j.highTwistLimit = new SoftJointLimit { limit = twist };
            j.swing1Limit = new SoftJointLimit { limit = bend };
            j.swing2Limit = new SoftJointLimit { limit = bend };
        }
        for (int i = 0; i <= 2; i++) Physics.IgnoreCollision(ball, cols[i]);
        // Neighbours, and parts that already touch in this pose, never fight each other.
        for (int i = 0; i < cols.Count; i++)
            for (int k = i + 1; k < cols.Count; k++)
                if (k - i <= 4 || Physics.ComputePenetration(cols[i], cols[i].transform.position, cols[i].transform.rotation,
                        cols[k], cols[k].transform.position, cols[k].transform.rotation, out _, out _))
                    Physics.IgnoreCollision(cols[i], cols[k]);
        // The raised front always tips over, outwards: away from its own coils.
        Vector3 middle = Vector3.zero;
        for (int i = 10; i < bodies.Count; i++) middle += bodies[i].position / (bodies.Count - 10);
        Vector3 dir = push * 0.3f + bodies[4].position - middle;
        dir.y = 0f;
        dir = dir.sqrMagnitude > 1e-4f ? dir.normalized : transform.right;
        float ground = bodies[bodies.Count - 1].position.y;
        for (int i = 0; i < 10; i++)
            bodies[i].linearVelocity = dir * (hitSpeed * Mathf.Clamp01((bodies[i].position.y - ground) / (2f * size)));
    }
}

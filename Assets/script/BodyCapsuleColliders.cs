using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// Adds 5 capsule colliders to a Mixamo-rigged character: body, left/right arm (forearm + hand),
/// left/right leg. Each capsule is a child of the matching bone so it follows the animation.
/// Put this on the character root, then right-click the component header > "Build Capsule Colliders"
/// (or leave Build On Awake ticked and they are created when Play starts).
/// </summary>
[DisallowMultipleComponent]
public class BodyCapsuleColliders : MonoBehaviour
{
    const string ContainerPrefix = "Capsule_";

    [Tooltip("Create the colliders automatically at runtime if they don't exist yet.")]
    public bool buildOnAwake = true;
    public bool isTrigger = false;
    public PhysicsMaterial physicsMaterial;

    [Header("Global Multipliers")]
    [Min(0.01f)] public float sizeMultiplier = 1f;
    [Min(0.01f)] public float heightMultiplier = 1f;

    [Header("Radius (meters)")]
    [Min(0.001f)] public float bodyRadius = 0.18f;
    [Min(0.001f)] public float armRadius = 0.06f;
    [Min(0.001f)] public float legRadius = 0.09f;

    [Header("Height Override (meters, 0 = auto from bones)")]
    [Min(0f)] public float bodyHeight = 0f;
    [Min(0f)] public float armHeight = 0f;
    [Min(0f)] public float legHeight = 0f;

    void Awake()
    {
        if (buildOnAwake && !HasColliders()) Build();
    }

    bool HasColliders()
    {
        foreach (Transform t in GetComponentsInChildren<Transform>(true))
            if (t.name.StartsWith(ContainerPrefix)) return true;
        return false;
    }

    [ContextMenu("Build Capsule Colliders")]
    public void Build()
    {
        Clear();

        // Body: hips -> top of head, follows the spine.
        Make("Body", "Spine", "Hips", First("HeadTop_End", "Head"), bodyRadius, bodyHeight);

        // Arms: forearm -> fingertips (covers the hand).
        Make("LeftArm", "LeftForeArm", "LeftForeArm", First("LeftHandIndex4", "LeftHandIndex3", "LeftHand"), armRadius, armHeight);
        Make("RightArm", "RightForeArm", "RightForeArm", First("RightHandIndex4", "RightHandIndex3", "RightHand"), armRadius, armHeight);

        // Legs: thigh -> ankle.
        Make("LeftLeg", "LeftUpLeg", "LeftUpLeg", "LeftFoot", legRadius, legHeight);
        Make("RightLeg", "RightUpLeg", "RightUpLeg", "RightFoot", legRadius, legHeight);
    }

    [ContextMenu("Remove Capsule Colliders")]
    public void Clear()
    {
        foreach (Transform t in GetComponentsInChildren<Transform>(true))
        {
            if (t == null || !t.name.StartsWith(ContainerPrefix)) continue;
#if UNITY_EDITOR
            if (!Application.isPlaying) { Undo.DestroyObjectImmediate(t.gameObject); continue; }
#endif
            Destroy(t.gameObject);
        }
    }

    string First(params string[] names)
    {
        foreach (string n in names) if (FindBone(n) != null) return n;
        return names[names.Length - 1];
    }

    Transform FindBone(string boneName)
    {
        foreach (Transform t in GetComponentsInChildren<Transform>(true))
        {
            string n = t.name;
            int colon = n.LastIndexOf(':');
            if (colon >= 0) n = n.Substring(colon + 1);
            if (n == boneName) return t;
        }
        return null;
    }

    void Make(string label, string parentBone, string startBone, string endBone, float radius, float heightOverride)
    {
        Transform parent = FindBone(parentBone);
        Transform start = FindBone(startBone);
        Transform end = FindBone(endBone);
        if (parent == null || start == null || end == null)
        {
            Debug.LogWarning($"BodyCapsuleColliders: missing bone for {label} ({parentBone}/{startBone}/{endBone})", this);
            return;
        }

        Vector3 a = start.position;
        Vector3 b = end.position;
        float length = Vector3.Distance(a, b);
        if (length < 0.0001f) return;

        var go = new GameObject(ContainerPrefix + label);
        go.layer = gameObject.layer;
        go.transform.SetParent(parent, false);
        go.transform.position = (a + b) * 0.5f;
        go.transform.rotation = Quaternion.FromToRotation(Vector3.up, (b - a) / length);

        // Apply multipliers and optional height override.
        float finalRadius = radius * sizeMultiplier;
        float baseHeight = heightOverride > 0f ? heightOverride : (length + finalRadius * 2f);
        float finalHeight = Mathf.Max(baseHeight * heightMultiplier, finalRadius * 2f);

        // Bones of imported Mixamo rigs are often scaled (e.g. 0.01), so convert meters into local units.
        float scale = Mathf.Max(go.transform.lossyScale.y, 0.0001f);
        var cap = go.AddComponent<CapsuleCollider>();
        cap.direction = 1; // Y axis, aligned with the bone segment
        cap.radius = finalRadius / scale;
        cap.height = finalHeight / scale;
        cap.center = Vector3.zero;
        cap.isTrigger = isTrigger;
        cap.sharedMaterial = physicsMaterial;

#if UNITY_EDITOR
        if (!Application.isPlaying) Undo.RegisterCreatedObjectUndo(go, "Build Capsule Colliders");
#endif
    }
}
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

    // Bone-segment lengths measured when the colliders were built (index matches Specs), so sizes can be
    // re-applied later without depending on the current animation pose.
    [SerializeField, HideInInspector] float[] segmentLengths = new float[5];

    struct Spec
    {
        public string label, parentBone, startBone;
        public string[] endBones;
        public Spec(string label, string parentBone, string startBone, params string[] endBones)
        { this.label = label; this.parentBone = parentBone; this.startBone = startBone; this.endBones = endBones; }
    }

    static readonly Spec[] Specs =
    {
        new Spec("Body", "Spine", "Hips", "HeadTop_End", "Head"),                                   // hips -> top of head
        new Spec("LeftArm", "LeftForeArm", "LeftForeArm", "LeftHandIndex4", "LeftHandIndex3", "LeftHand"),     // forearm -> fingertips
        new Spec("RightArm", "RightForeArm", "RightForeArm", "RightHandIndex4", "RightHandIndex3", "RightHand"),
        new Spec("LeftLeg", "LeftUpLeg", "LeftUpLeg", "LeftFoot"),                                  // thigh -> ankle
        new Spec("RightLeg", "RightUpLeg", "RightUpLeg", "RightFoot"),
    };

    void Awake()
    {
        if (buildOnAwake && !HasColliders()) Build();
    }

#if UNITY_EDITOR
    // Changing a value in the Inspector resizes the existing colliders straight away (edit and Play mode).
    void OnValidate()
    {
        EditorApplication.delayCall += () =>
        {
            if (this != null && HasColliders()) ApplySizes();
        };
    }
#endif

    void GetSize(int index, out float radius, out float heightOverride)
    {
        switch (index)
        {
            case 0: radius = bodyRadius; heightOverride = bodyHeight; break;
            case 1: case 2: radius = armRadius; heightOverride = armHeight; break;
            default: radius = legRadius; heightOverride = legHeight; break;
        }
    }

    /// <summary>Re-applies radius/height/trigger/material to the colliders that already exist.</summary>
    [ContextMenu("Apply Sizes To Existing Colliders")]
    public void ApplySizes()
    {
        if (segmentLengths == null || segmentLengths.Length != Specs.Length) segmentLengths = new float[Specs.Length];

        for (int i = 0; i < Specs.Length; i++)
        {
            Transform container = FindContainer(Specs[i].label);
            if (container == null) continue;
            CapsuleCollider cap = container.GetComponent<CapsuleCollider>();
            if (cap == null) continue;

            if (segmentLengths[i] <= 0f)
            {
                // Colliders built by an older version: measure the bones now.
                Transform start = FindBone(Specs[i].startBone);
                Transform end = FindBone(First(Specs[i].endBones));
                if (start == null || end == null) continue;
                segmentLengths[i] = Vector3.Distance(start.position, end.position);
            }

            GetSize(i, out float radius, out float heightOverride);
#if UNITY_EDITOR
            if (!Application.isPlaying) Undo.RecordObject(cap, "Resize Capsule Collider");
#endif
            SetCapsule(cap, segmentLengths[i], radius, heightOverride);
        }
    }

    void SetCapsule(CapsuleCollider cap, float length, float radius, float heightOverride)
    {
        float finalRadius = radius * sizeMultiplier;
        float baseHeight = heightOverride > 0f ? heightOverride : (length + finalRadius * 2f);
        float finalHeight = Mathf.Max(baseHeight * heightMultiplier, finalRadius * 2f);

        // Bones of imported Mixamo rigs are often scaled (e.g. 0.01), so convert meters into local units.
        float scale = Mathf.Max(cap.transform.lossyScale.y, 0.0001f);
        cap.direction = 1; // Y axis, aligned with the bone segment
        cap.radius = finalRadius / scale;
        cap.height = finalHeight / scale;
        cap.center = Vector3.zero;
        cap.isTrigger = isTrigger;
        cap.sharedMaterial = physicsMaterial;
    }

    Transform FindContainer(string label)
    {
        foreach (Transform t in GetComponentsInChildren<Transform>(true))
            if (t.name == ContainerPrefix + label) return t;
        return null;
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
        if (segmentLengths == null || segmentLengths.Length != Specs.Length) segmentLengths = new float[Specs.Length];

        for (int i = 0; i < Specs.Length; i++)
        {
            GetSize(i, out float radius, out float heightOverride);
            segmentLengths[i] = Make(Specs[i].label, Specs[i].parentBone, Specs[i].startBone, First(Specs[i].endBones), radius, heightOverride);
        }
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

    float Make(string label, string parentBone, string startBone, string endBone, float radius, float heightOverride)
    {
        Transform parent = FindBone(parentBone);
        Transform start = FindBone(startBone);
        Transform end = FindBone(endBone);
        if (parent == null || start == null || end == null)
        {
            Debug.LogWarning($"BodyCapsuleColliders: missing bone for {label} ({parentBone}/{startBone}/{endBone})", this);
            return 0f;
        }

        Vector3 a = start.position;
        Vector3 b = end.position;
        float length = Vector3.Distance(a, b);
        if (length < 0.0001f) return 0f;

        var go = new GameObject(ContainerPrefix + label);
        go.layer = gameObject.layer;
        go.transform.SetParent(parent, false);
        go.transform.position = (a + b) * 0.5f;
        go.transform.rotation = Quaternion.FromToRotation(Vector3.up, (b - a) / length);

        var cap = go.AddComponent<CapsuleCollider>();
        SetCapsule(cap, length, radius, heightOverride);

#if UNITY_EDITOR
        if (!Application.isPlaying) Undo.RegisterCreatedObjectUndo(go, "Build Capsule Colliders");
#endif
        return length;
    }
}

using UnityEngine;

/// <summary>
/// While the first-person item (axe) is equipped, the character's real right arm reaches for it with IK:
/// the wrist goes to the handle, the elbow bends down/outward and the fingers curl into a fist around it.
/// Follows sway, bob and the swing because it tracks the item every frame.
///
/// Also drives the "Axe" animator layer (Tools > The Last Expedition > Add Axe Animator Layer): it fades the
/// layer in while the axe is held, plays its swing on left click and sets the clip speeds.
/// Everything is editable live in Play mode.
///
/// Put this on the same GameObject as the character's Animator, and tick "IK Pass" on the Base Layer
/// (Tools > The Last Expedition > Setup First-Person Axe does both).
/// </summary>
[DefaultExecutionOrder(100)] // LateUpdate after the camera has moved, so the target is this frame's axe pose
public class FirstPersonArmIK : MonoBehaviour
{
    public FirstPersonViewModel viewModel;

    [Header("Hand on the handle (edit live in Play mode)")]
    [Tooltip("Where the wrist sits, in the axe holder's space (x right, y up the handle, z blade side).")]
    public Vector3 handPositionOffset = new Vector3(0.035f, 0f, -0.07f);
    [Tooltip("Hand rotation relative to the axe holder (degrees). (0,0,90) = thumb up, palm facing the handle.")]
    public Vector3 handRotationOffset = new Vector3(0f, 0f, 90f);
    [Tooltip("Where the elbow points, relative to the camera (x right, y up, z forward).")]
    public Vector3 elbowHint = new Vector3(0.45f, -0.45f, 0.05f);

    [Header("Hand during the swing (added on top, fades in/out with the swing)")]
    [Tooltip("Extra wrist offset in the axe holder's space while swinging.")]
    public Vector3 swingHandPositionOffset = Vector3.zero;
    [Tooltip("Extra hand rotation while swinging (degrees).")]
    public Vector3 swingHandRotationOffset = Vector3.zero;
    [Tooltip("Extra elbow hint offset (camera space) while swinging. E.g. (0, 0.3, 0) lifts the elbow on the chop.")]
    public Vector3 swingElbowHintOffset = new Vector3(0f, 0.15f, 0f);
    [Tooltip("How fast the swing extras fade in and out.")]
    public float swingBlendSpeed = 12f;

    [Header("Fist (degrees per joint: base, middle, tip)")]
    public Vector3 fingerCurl = new Vector3(60f, 80f, 55f);
    public Vector3 thumbCurl = new Vector3(15f, 30f, 35f);

    [Header("Blend: IK vs animation")]
    [Tooltip("How fast the arm reaches for the axe after pick up (and lets go after putting it down).")]
    public float blendSpeed = 8f;
    [Tooltip("How much the IK hand-on-handle pose wins over the Axe layer animation. 1 = IK only, 0 = animation only.")]
    [Range(0f, 1f)] public float armIKWeight = 1f;
    [Tooltip("Arm IK weight while swinging (lower it to let the Axe Swing clip move the arm).")]
    [Range(0f, 1f)] public float armIKWeightWhileSwinging = 1f;
    [Tooltip("Elbow hint strength (0 = the elbow goes where the animation puts it).")]
    [Range(0f, 1f)] public float elbowHintWeight = 1f;
    [Tooltip("How much the fingers curl (0 = animation fingers).")]
    [Range(0f, 1f)] public float fingerCurlWeight = 1f;

    [Header("Axe animator layer")]
    public string axeLayerName = "Axe";
    [Tooltip("Weight of the Axe layer while the axe is held idle.")]
    [Range(0f, 1f)] public float axeLayerWeight = 1f;
    [Tooltip("Weight of the Axe layer while swinging.")]
    [Range(0f, 1f)] public float axeLayerWeightWhileSwinging = 1f;
    [Tooltip("How fast the Axe layer fades in after pick up / out after putting down.")]
    public float axeLayerBlendSpeed = 4f;
    [Tooltip("Playback speed of the Axe Idle clip.")]
    public float axeIdleSpeed = 1f;
    [Tooltip("Playback speed of the Axe Swing clip.")]
    public float axeSwingSpeed = 1f;

    [Header("Animator parameter names")]
    public string hasAxeParameter = "HasAxe";
    public string swingTriggerParameter = "AxeSwing";
    public string idleSpeedParameter = "AxeIdleSpeed";
    public string swingSpeedParameter = "AxeSwingSpeed";

    Animator animator;
    Camera cam;
    float weight, layerWeight, swingBlend;
    bool hasTarget;
    // Stored in the player's local space: the camera moves after the Animator runs, so world positions from
    // last frame would lag behind while running. Local space follows the body.
    Vector3 handLocal, hintLocal;
    Quaternion handRotLocal = Quaternion.identity;
    Vector3 camLocalPos;
    Quaternion camLocalRot = Quaternion.identity;
    bool hasCamPose;
    int axeLayer = -1;
    bool wasSwinging;

    static readonly HumanBodyBones[][] Fingers =
    {
        new[] { HumanBodyBones.RightIndexProximal, HumanBodyBones.RightIndexIntermediate, HumanBodyBones.RightIndexDistal },
        new[] { HumanBodyBones.RightMiddleProximal, HumanBodyBones.RightMiddleIntermediate, HumanBodyBones.RightMiddleDistal },
        new[] { HumanBodyBones.RightRingProximal, HumanBodyBones.RightRingIntermediate, HumanBodyBones.RightRingDistal },
        new[] { HumanBodyBones.RightLittleProximal, HumanBodyBones.RightLittleIntermediate, HumanBodyBones.RightLittleDistal },
    };
    static readonly HumanBodyBones[] Thumb =
        { HumanBodyBones.RightThumbProximal, HumanBodyBones.RightThumbIntermediate, HumanBodyBones.RightThumbDistal };

    void Awake()
    {
        animator = GetComponent<Animator>();
        if (viewModel == null) viewModel = FindFirstObjectByType<FirstPersonViewModel>(FindObjectsInactive.Include);
        if (animator != null) axeLayer = animator.GetLayerIndex(axeLayerName);
    }

    bool Equipped => viewModel != null && viewModel.IsEquipped && viewModel.itemHolder != null;
    bool Swinging => Equipped && viewModel.IsSwinging;

    void Update()
    {
        float dt = Time.deltaTime;
        weight = Mathf.MoveTowards(weight, Equipped && hasTarget ? 1f : 0f, blendSpeed * dt);
        swingBlend = Mathf.MoveTowards(swingBlend, Swinging ? 1f : 0f, swingBlendSpeed * dt);
        UpdateAxeLayer(dt);
    }

    /// <summary>Blends the Axe animator layer over the normal animation while the axe is held, and plays its swing.</summary>
    void UpdateAxeLayer(float dt)
    {
        if (animator == null || animator.runtimeAnimatorController == null) return;
        bool equipped = Equipped;

        if (axeLayer < 0 || axeLayer >= animator.layerCount || animator.GetLayerName(axeLayer) != axeLayerName)
            axeLayer = animator.GetLayerIndex(axeLayerName);
        if (axeLayer >= 0)
        {
            float target = equipped ? Mathf.Lerp(axeLayerWeight, axeLayerWeightWhileSwinging, SwingBlendSmooth) : 0f;
            layerWeight = Mathf.MoveTowards(layerWeight, target, axeLayerBlendSpeed * dt);
            animator.SetLayerWeight(axeLayer, layerWeight);
        }

        SetParam(hasAxeParameter, AnimatorControllerParameterType.Bool, equipped ? 1f : 0f);
        SetParam(idleSpeedParameter, AnimatorControllerParameterType.Float, axeIdleSpeed);
        SetParam(swingSpeedParameter, AnimatorControllerParameterType.Float, axeSwingSpeed);

        bool swinging = Swinging;
        if (swinging && !wasSwinging) SetParam(swingTriggerParameter, AnimatorControllerParameterType.Trigger, 1f);
        wasSwinging = swinging;
    }

    /// <summary>Sets a parameter only if the controller has it, so a missing/renamed parameter never spams warnings.</summary>
    void SetParam(string name, AnimatorControllerParameterType type, float value)
    {
        if (string.IsNullOrEmpty(name)) return;
        foreach (AnimatorControllerParameter p in animator.parameters)
        {
            if (p.name != name || p.type != type) continue;
            switch (type)
            {
                case AnimatorControllerParameterType.Bool: animator.SetBool(p.nameHash, value > 0.5f); break;
                case AnimatorControllerParameterType.Float: animator.SetFloat(p.nameHash, value); break;
                case AnimatorControllerParameterType.Trigger: animator.SetTrigger(p.nameHash); break;
            }
            return;
        }
    }

    void LateUpdate()
    {
        if (weight > 0f && fingerCurlWeight > 0f) CurlFingers();

        if (!Equipped)
        {
            hasTarget = false;
            hasCamPose = false;
            return;
        }
        if (cam == null) cam = viewModel.GetComponentInParent<Camera>();

        ComputeTarget(out Vector3 hand, out Quaternion handRot, out Vector3 hint);
        handLocal = transform.InverseTransformPoint(hand);
        handRotLocal = Quaternion.Inverse(transform.rotation) * handRot;
        hintLocal = transform.InverseTransformPoint(hint);
        if (cam != null)
        {
            camLocalPos = transform.InverseTransformPoint(cam.transform.position);
            camLocalRot = Quaternion.Inverse(transform.rotation) * cam.transform.rotation;
            hasCamPose = true;
        }
        hasTarget = true;
    }

    float SwingBlendSmooth => Smoother(swingBlend);

    /// <summary>Hand / elbow targets in world space from the axe holder's current pose.</summary>
    void ComputeTarget(out Vector3 hand, out Quaternion handRot, out Vector3 hint)
    {
        float sb = SwingBlendSmooth;
        Transform holder = viewModel.itemHolder;
        hand = holder.TransformPoint(handPositionOffset + swingHandPositionOffset * sb);
        handRot = holder.rotation * Quaternion.Euler(handRotationOffset + swingHandRotationOffset * sb);
        Vector3 hintCam = elbowHint + swingElbowHintOffset * sb;
        hint = cam != null ? cam.transform.TransformPoint(hintCam) : hand + transform.right * 0.3f - Vector3.up * 0.3f;
    }

    /// <summary>
    /// The IK runs before the camera moves this frame, but after the view model has posed the axe for this frame.
    /// So: take the axe pose relative to the camera NOW (no one-frame lag during the fast swing), and place the
    /// camera where it sits relative to the body (from last LateUpdate, which follows the body while running).
    /// </summary>
    bool TryCurrentTarget(out Vector3 hand, out Quaternion handRot, out Vector3 hint)
    {
        hand = hint = Vector3.zero; handRot = Quaternion.identity;
        if (!hasCamPose || cam == null || !Equipped) return false;

        ComputeTarget(out Vector3 h, out Quaternion r, out Vector3 e);
        Transform c = cam.transform;
        Quaternion camRotNow = transform.rotation * camLocalRot;
        Vector3 camPosNow = transform.TransformPoint(camLocalPos);
        Quaternion camInv = Quaternion.Inverse(c.rotation);

        hand = camPosNow + camRotNow * (camInv * (h - c.position));
        handRot = camRotNow * (camInv * r);
        hint = camPosNow + camRotNow * (camInv * (e - c.position));
        return true;
    }

    static float Smoother(float x)
    {
        x = Mathf.Clamp01(x);
        return x * x * x * (x * (x * 6f - 15f) + 10f);
    }

    void OnAnimatorIK(int layerIndex)
    {
        if (animator == null || layerIndex != 0) return;

        float ik = Smoother(weight) * Mathf.Lerp(armIKWeight, armIKWeightWhileSwinging, SwingBlendSmooth);
        animator.SetIKPositionWeight(AvatarIKGoal.RightHand, ik);
        animator.SetIKRotationWeight(AvatarIKGoal.RightHand, ik);
        animator.SetIKHintPositionWeight(AvatarIKHint.RightElbow, ik * elbowHintWeight);
        if (ik <= 0f || !hasTarget) return;

        if (!TryCurrentTarget(out Vector3 hand, out Quaternion handRot, out Vector3 hint))
        {
            hand = transform.TransformPoint(handLocal);
            handRot = transform.rotation * handRotLocal;
            hint = transform.TransformPoint(hintLocal);
        }
        animator.SetIKPosition(AvatarIKGoal.RightHand, hand);
        animator.SetIKRotation(AvatarIKGoal.RightHand, handRot);
        animator.SetIKHintPosition(AvatarIKHint.RightElbow, hint);
    }

    /// <summary>Bends every finger joint toward the palm (on top of the animated pose, which resets each frame).</summary>
    void CurlFingers()
    {
        Transform hand = animator.GetBoneTransform(HumanBodyBones.RightHand);
        Transform index = animator.GetBoneTransform(HumanBodyBones.RightIndexProximal);
        Transform middle = animator.GetBoneTransform(HumanBodyBones.RightMiddleProximal);
        Transform little = animator.GetBoneTransform(HumanBodyBones.RightLittleProximal);
        if (hand == null || index == null || middle == null || little == null) return;

        Vector3 across = (little.position - index.position).normalized;   // index side -> little-finger side
        Vector3 fingersDir = (middle.position - hand.position).normalized; // wrist -> knuckles
        Vector3 palm = Vector3.Cross(across, fingersDir).normalized;      // out of the right palm

        float k = Smoother(weight) * fingerCurlWeight;
        foreach (HumanBodyBones[] finger in Fingers) Curl(finger, palm, fingerCurl * k);
        Curl(Thumb, palm, thumbCurl * k);
    }

    void Curl(HumanBodyBones[] joints, Vector3 palm, Vector3 angles)
    {
        for (int i = 0; i < joints.Length; i++)
        {
            Transform bone = animator.GetBoneTransform(joints[i]);
            if (bone == null || bone.childCount == 0) continue;
            Vector3 dir = (bone.GetChild(0).position - bone.position).normalized;
            Vector3 axis = Vector3.Cross(dir, palm);
            if (axis.sqrMagnitude < 1e-6f) continue;
            float angle = i == 0 ? angles.x : (i == 1 ? angles.y : angles.z);
            bone.rotation = Quaternion.AngleAxis(angle, axis.normalized) * bone.rotation; // turns dir toward the palm
        }
    }
}

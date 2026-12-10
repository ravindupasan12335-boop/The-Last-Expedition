using UnityEngine;

/// <summary>
/// The character's real arms reach for what is held in first person, with IK:
///   - the axe (FirstPersonViewModel): right hand on the handle, fist around it
///   - a rock / object held in hand (LiftableObject with "Hold In Hand"): right hand under it,
///     or the LEFT hand when the axe is also out
/// The wrist goes to the target, the elbow bends down/outward and the fingers curl. Follows sway, bob,
/// the swing and the throw wind-up because it tracks the item every frame.
///
/// Also drives the "Axe" animator layer (Tools > The Last Expedition > Add Axe Animator Layer): it fades the
/// layer in while the axe is held, plays its swing on left click and sets the clip speeds.
/// Everything is editable live in Play mode.
///
/// Put this on the same GameObject as the character's Animator, and tick "IK Pass" on the Base Layer
/// (Tools > The Last Expedition > Setup First-Person Axe does both).
/// </summary>
[DefaultExecutionOrder(100)] // LateUpdate after the camera has moved, so the target is this frame's item pose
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

    [Header("Holding a rock / object in hand (edit live in Play mode)")]
    [Tooltip("Reach for objects held with 'Hold In Hand' (rocks).")]
    public bool reachForHeldObjects = true;
    [Tooltip("Where the wrist sits, relative to the object's centre in its own rotation (metres, not scaled). Right hand; the left hand mirrors X.")]
    public Vector3 objectHandPositionOffset = new Vector3(0.03f, -0.07f, -0.08f);
    [Tooltip("Hand rotation relative to the object (degrees). Right hand; the left hand mirrors it.")]
    public Vector3 objectHandRotationOffset = new Vector3(0f, 0f, 90f);
    [Tooltip("Where the elbow points while holding an object, relative to the camera. Right hand; the left hand mirrors X.")]
    public Vector3 objectElbowHint = new Vector3(0.45f, -0.5f, 0.05f);
    [Tooltip("Finger curl around the object (degrees per joint: base, middle, tip). Less than a fist = an open grip.")]
    public Vector3 objectFingerCurl = new Vector3(35f, 45f, 30f);
    public Vector3 objectThumbCurl = new Vector3(10f, 20f, 20f);

    [Header("Blend: IK vs animation")]
    [Tooltip("How fast an arm reaches for an item after pick up (and lets go after putting it down / throwing).")]
    public float blendSpeed = 8f;
    [Tooltip("How much the IK hand-on-handle pose wins over the Axe layer animation. 1 = IK only, 0 = animation only.")]
    [Range(0f, 1f)] public float armIKWeight = 1f;
    [Tooltip("Arm IK weight while swinging (lower it to let the Axe Swing clip move the arm).")]
    [Range(0f, 1f)] public float armIKWeightWhileSwinging = 1f;
    [Tooltip("Arm IK weight while holding an object.")]
    [Range(0f, 1f)] public float objectArmIKWeight = 1f;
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

    enum Grip { None, Axe, Object }

    /// <summary>One arm's IK state (right or left).</summary>
    class Arm
    {
        public bool left;
        public Grip grip, lastGrip;
        public float weight;
        public bool hasTarget;
        // Stored in the player's local space: the camera moves after the Animator runs, so world positions from
        // last frame would lag behind while running. Local space follows the body.
        public Vector3 handLocal, hintLocal;
        public Quaternion handRotLocal = Quaternion.identity;
        public AvatarIKGoal Goal => left ? AvatarIKGoal.LeftHand : AvatarIKGoal.RightHand;
        public AvatarIKHint Hint => left ? AvatarIKHint.LeftElbow : AvatarIKHint.RightElbow;
    }

    readonly Arm right = new Arm { left = false };
    readonly Arm leftArm = new Arm { left = true };

    Animator animator;
    Camera cam;
    Cube_Player_Movement player;
    float layerWeight, swingBlend;
    Vector3 camLocalPos;
    Quaternion camLocalRot = Quaternion.identity;
    bool hasCamPose;
    int axeLayer = -1;
    bool wasSwinging;
    int lastSwingCount;

    static readonly HumanBodyBones[][] RightFingers =
    {
        new[] { HumanBodyBones.RightIndexProximal, HumanBodyBones.RightIndexIntermediate, HumanBodyBones.RightIndexDistal },
        new[] { HumanBodyBones.RightMiddleProximal, HumanBodyBones.RightMiddleIntermediate, HumanBodyBones.RightMiddleDistal },
        new[] { HumanBodyBones.RightRingProximal, HumanBodyBones.RightRingIntermediate, HumanBodyBones.RightRingDistal },
        new[] { HumanBodyBones.RightLittleProximal, HumanBodyBones.RightLittleIntermediate, HumanBodyBones.RightLittleDistal },
    };
    static readonly HumanBodyBones[] RightThumb =
        { HumanBodyBones.RightThumbProximal, HumanBodyBones.RightThumbIntermediate, HumanBodyBones.RightThumbDistal };
    static readonly HumanBodyBones[][] LeftFingers =
    {
        new[] { HumanBodyBones.LeftIndexProximal, HumanBodyBones.LeftIndexIntermediate, HumanBodyBones.LeftIndexDistal },
        new[] { HumanBodyBones.LeftMiddleProximal, HumanBodyBones.LeftMiddleIntermediate, HumanBodyBones.LeftMiddleDistal },
        new[] { HumanBodyBones.LeftRingProximal, HumanBodyBones.LeftRingIntermediate, HumanBodyBones.LeftRingDistal },
        new[] { HumanBodyBones.LeftLittleProximal, HumanBodyBones.LeftLittleIntermediate, HumanBodyBones.LeftLittleDistal },
    };
    static readonly HumanBodyBones[] LeftThumb =
        { HumanBodyBones.LeftThumbProximal, HumanBodyBones.LeftThumbIntermediate, HumanBodyBones.LeftThumbDistal };

    void Awake()
    {
        animator = GetComponent<Animator>();
        if (viewModel == null) viewModel = FindFirstObjectByType<FirstPersonViewModel>(FindObjectsInactive.Include);
        player = GetComponentInParent<Cube_Player_Movement>();
        if (player == null) player = FindFirstObjectByType<Cube_Player_Movement>();
        if (animator != null) axeLayer = animator.GetLayerIndex(axeLayerName);
    }

    bool Equipped => viewModel != null && viewModel.IsEquipped && viewModel.itemHolder != null;
    bool Swinging => Equipped && viewModel.IsSwinging;

    /// <summary>The object held in hand (rock), or null.</summary>
    LiftableObject HeldInHand
    {
        get
        {
            if (!reachForHeldObjects || player == null) return null;
            Transform t = player.HeldObjectTransform;
            if (t == null) return null;
            LiftableObject l = t.GetComponent<LiftableObject>();
            return l != null && l.IsInHand ? l : null;
        }
    }

    void Update()
    {
        float dt = Time.deltaTime;
        LiftableObject held = HeldInHand;
        right.grip = Equipped ? Grip.Axe : (held != null && !held.IsInLeftHand ? Grip.Object : Grip.None);
        leftArm.grip = held != null && held.IsInLeftHand ? Grip.Object : Grip.None;

        foreach (Arm a in Arms)
        {
            // Switching straight from one item to another: let go first, then reach again.
            if (a.grip != Grip.None && a.lastGrip != Grip.None && a.grip != a.lastGrip) a.weight = 0f;
            if (a.grip != Grip.None) a.lastGrip = a.grip;
            bool reaching = a.grip != Grip.None && (a.hasTarget || a.weight <= 0f);
            a.weight = Mathf.MoveTowards(a.weight, reaching && a.hasTarget ? 1f : 0f, blendSpeed * dt);
            if (a.weight <= 0f && a.grip == Grip.None) a.lastGrip = Grip.None;
        }
        swingBlend = Mathf.MoveTowards(swingBlend, Swinging ? 1f : 0f, swingBlendSpeed * dt);
        UpdateAxeLayer(dt);
    }

    Arm[] arms;
    Arm[] Arms => arms ??= new[] { right, leftArm };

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
        // Fire the swing animation on every new swing (also back-to-back swings while the button is held).
        int count = viewModel != null ? viewModel.SwingCount : 0;
        if ((swinging && !wasSwinging) || (swinging && count != lastSwingCount)) SetParam(swingTriggerParameter, AnimatorControllerParameterType.Trigger, 1f);
        wasSwinging = swinging;
        lastSwingCount = count;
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
        foreach (Arm a in Arms)
        {
            if (a.weight > 0f && fingerCurlWeight > 0f) CurlFingers(a);
        }

        if (right.grip == Grip.None && leftArm.grip == Grip.None)
        {
            // Nothing held: keep the last target while the arm lets go, forget it once fully released.
            foreach (Arm a in Arms) if (a.weight <= 0f) a.hasTarget = false;
            hasCamPose = false;
            return;
        }
        if (cam == null) cam = viewModel != null ? viewModel.GetComponentInParent<Camera>() : null;
        if (cam == null) cam = Camera.main;

        foreach (Arm a in Arms)
        {
            if (!ComputeTarget(a, out Vector3 hand, out Quaternion handRot, out Vector3 hint))
            {
                if (a.weight <= 0f) a.hasTarget = false; // keep the last target while letting go
                continue;
            }
            a.handLocal = transform.InverseTransformPoint(hand);
            a.handRotLocal = Quaternion.Inverse(transform.rotation) * handRot;
            a.hintLocal = transform.InverseTransformPoint(hint);
            a.hasTarget = true;
        }
        if (cam != null)
        {
            camLocalPos = transform.InverseTransformPoint(cam.transform.position);
            camLocalRot = Quaternion.Inverse(transform.rotation) * cam.transform.rotation;
            hasCamPose = true;
        }
    }

    float SwingBlendSmooth => Smoother(swingBlend);

    static Vector3 MirrorPos(Vector3 v) => new Vector3(-v.x, v.y, v.z);
    static Vector3 MirrorEuler(Vector3 e) => new Vector3(e.x, -e.y, -e.z);

    /// <summary>Hand / elbow targets in world space from the held item's current pose.</summary>
    bool ComputeTarget(Arm a, out Vector3 hand, out Quaternion handRot, out Vector3 hint)
    {
        hand = hint = Vector3.zero; handRot = Quaternion.identity;
        Vector3 hintCam;
        if (a.grip == Grip.Axe && Equipped)
        {
            float sb = SwingBlendSmooth;
            Transform holder = viewModel.itemHolder;
            hand = holder.TransformPoint(handPositionOffset + swingHandPositionOffset * sb);
            handRot = holder.rotation * Quaternion.Euler(handRotationOffset + swingHandRotationOffset * sb);
            hintCam = elbowHint + swingElbowHintOffset * sb;
        }
        else if (a.grip == Grip.Object)
        {
            LiftableObject held = HeldInHand;
            if (held == null) return false;
            Transform t = held.transform;
            Vector3 center = ObjectCenter(t);
            Vector3 gripPos = held.useOwnGrip ? held.gripPositionOffset : objectHandPositionOffset;
            Vector3 gripRot = held.useOwnGrip ? held.gripRotationOffset : objectHandRotationOffset;
            Vector3 off = a.left ? MirrorPos(gripPos) : gripPos;
            Vector3 rot = a.left ? MirrorEuler(gripRot) : gripRot;
            hand = center + t.rotation * off; // not scaled: the object may be shrunk in hand
            handRot = t.rotation * Quaternion.Euler(rot);
            Vector3 elbow = held.useOwnArmPose ? held.ownElbowHint : objectElbowHint;
            hintCam = a.left ? MirrorPos(elbow) : elbow;
        }
        else return false;

        Vector3 side = a.left ? -transform.right : transform.right;
        hint = cam != null ? cam.transform.TransformPoint(hintCam) : hand + side * 0.3f - Vector3.up * 0.3f;
        return true;
    }

    static Vector3 ObjectCenter(Transform t)
    {
        Renderer[] rs = t.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return t.position;
        Bounds b = rs[0].bounds;
        for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
        return b.center;
    }

    /// <summary>
    /// The IK runs before the camera moves this frame, but after the item has been posed for this frame.
    /// So: take the item pose relative to the camera NOW (no one-frame lag during the fast swing), and place the
    /// camera where it sits relative to the body (from last LateUpdate, which follows the body while running).
    /// </summary>
    bool TryCurrentTarget(Arm a, out Vector3 hand, out Quaternion handRot, out Vector3 hint)
    {
        hand = hint = Vector3.zero; handRot = Quaternion.identity;
        if (!hasCamPose || cam == null) return false;
        if (!ComputeTarget(a, out Vector3 h, out Quaternion r, out Vector3 e)) return false;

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
        foreach (Arm a in Arms) ApplyIK(a);
    }

    void ApplyIK(Arm a)
    {
        Grip g = a.grip != Grip.None ? a.grip : a.lastGrip;
        LiftableObject own = g == Grip.Object ? HeldInHand : null;
        float objWeight = own != null && own.useOwnArmPose ? own.ownArmIKWeight : objectArmIKWeight;
        float armWeight = g == Grip.Object ? objWeight : Mathf.Lerp(armIKWeight, armIKWeightWhileSwinging, SwingBlendSmooth);
        float ik = a.hasTarget ? Smoother(a.weight) * armWeight : 0f;
        animator.SetIKPositionWeight(a.Goal, ik);
        animator.SetIKRotationWeight(a.Goal, ik);
        animator.SetIKHintPositionWeight(a.Hint, ik * elbowHintWeight);
        if (ik <= 0f || !a.hasTarget) return;

        if (!TryCurrentTarget(a, out Vector3 hand, out Quaternion handRot, out Vector3 hint))
        {
            hand = transform.TransformPoint(a.handLocal);
            handRot = transform.rotation * a.handRotLocal;
            hint = transform.TransformPoint(a.hintLocal);
        }
        animator.SetIKPosition(a.Goal, hand);
        animator.SetIKRotation(a.Goal, handRot);
        animator.SetIKHintPosition(a.Hint, hint);
    }

    /// <summary>Bends every finger joint toward the palm (on top of the animated pose, which resets each frame).</summary>
    void CurlFingers(Arm a)
    {
        bool l = a.left;
        Transform hand = animator.GetBoneTransform(l ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
        Transform index = animator.GetBoneTransform(l ? HumanBodyBones.LeftIndexProximal : HumanBodyBones.RightIndexProximal);
        Transform middle = animator.GetBoneTransform(l ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
        Transform little = animator.GetBoneTransform(l ? HumanBodyBones.LeftLittleProximal : HumanBodyBones.RightLittleProximal);
        if (hand == null || index == null || middle == null || little == null) return;

        Vector3 across = (little.position - index.position).normalized;   // index side -> little-finger side
        Vector3 fingersDir = (middle.position - hand.position).normalized; // wrist -> knuckles
        Vector3 palm = Vector3.Cross(across, fingersDir).normalized;      // out of the palm (right hand)
        if (l) palm = -palm;                                               // the left hand is mirrored

        Grip g = a.grip != Grip.None ? a.grip : a.lastGrip;
        LiftableObject own = g == Grip.Object ? HeldInHand : null;
        bool ownPose = own != null && own.useOwnArmPose;
        Vector3 fc = g == Grip.Object ? (ownPose ? own.ownFingerCurl : objectFingerCurl) : fingerCurl;
        Vector3 tc = g == Grip.Object ? (ownPose ? own.ownThumbCurl : objectThumbCurl) : thumbCurl;
        float k = Smoother(a.weight) * fingerCurlWeight;
        foreach (HumanBodyBones[] finger in l ? LeftFingers : RightFingers) Curl(finger, palm, fc * k);
        Curl(l ? LeftThumb : RightThumb, palm, tc * k);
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

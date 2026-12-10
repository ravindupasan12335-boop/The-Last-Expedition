using UnityEngine;

/// <summary>
/// First-person camera. Sits just in front of the character's eyes, following the Humanoid head bone,
/// so it moves with crouching, jumping and other animations. Turning the player left/right is done by
/// Cube_Player_Movement; this script only follows that heading and handles looking up/down.
/// </summary>
public class ThirdPerson_Camera : MonoBehaviour
{
    /// <summary>Extra look (degrees: x = left/right, y = down/up) on top of the player's view, e.g. the wake-up intro looking around.</summary>
    public static Vector2 LookOffset;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetLookOffset() => LookOffset = Vector2.zero;

    [Header("Target & Framing")]
    public Transform target;
    [Tooltip("Used only when the character has no Humanoid head bone: eye point above the player's feet.")]
    public Vector3 pivotOffset = new Vector3(0f, 1.5f, 0f);
    public float faceYawOffset = 0f;

    [Header("Head Follow (first person)")]
    [Tooltip("Follow the Humanoid head bone, so the view drops when crouching and follows animations.")]
    public bool followHeadBone = true;
    [Tooltip("Eye position relative to the head bone, in the player's facing direction (x right, y up, z forward). " +
             "Keep z in front of the face so the camera never renders the inside of the head.")]
    public Vector3 eyeOffset = new Vector3(0f, 0.09f, 0.14f);
    [Tooltip("How quickly the camera follows the head moving forward/back (e.g. leaning into a run or crouch).")]
    public float headFollowSmooth = 12f;
    [Tooltip("How far the view drops when crouching (metres, negative = down).")]
    public float crouchEyeDrop = -0.55f;
    [Tooltip("How quickly the view moves down/up when crouching or standing.")]
    public float crouchHeightSmooth = 8f;
    [Tooltip("How far in front of the neck/chest bones the camera must stay, so looking down never shows the inside of the body.")]
    public float bodyClearance = 0.22f;
    [Tooltip("Extra forward push when looking straight down (scaled by how far down you look).")]
    public float lookDownForwardPush = 0.15f;
    [Tooltip("Optional head-bob while moving on the ground (0 = none).")]
    [Range(0f, 1f)] public float headBobAmount = 0f;
    [Tooltip("Camera near clip plane. Small values stop nearby body parts from being cut open.")]
    public float nearClipPlane = 0.05f;

    [Header("First-Person Settings")]
    public Vector3 firstPersonOffset = new Vector3(0f, 0.25f, 0.65f);
    public float firstPersonYawOffset = 0f;
    public float firstPersonPitchScale = 1f;
    public bool firstPersonAvoidObstacles = false;

    [Header("Camera Collision (Anti-Wall Clip)")]
    public LayerMask collisionMask = ~0;
    public float collisionRadius = 0.25f;
    public float collisionBuffer = 0.2f;
    public float minDistance = 0.5f;

    [Header("Mouse Look & Vertical Limits")]
    public float mouseSensitivity = 2.5f;
    [Range(0f, 89f)]
    public float maxLookUpAngle = 55f;
    [Range(0f, 89f)]
    public float maxLookDownAngle = 65f;
    public bool lockCursor = true;
    public float smoothSpeed = 14f;

    private float yaw = 0f;
    private float pitch = 0f;
    private Cube_Player_Movement playerMovement;
    private Transform headBone;
    private Transform[] upperBodyBones = new Transform[0];
    private Vector3 smoothedEyeLocal;
    private bool hasEyeLocal;
    private float standingEyeHeight;   // eye height above the player's feet in the idle pose (local space)
    private float headLocalYAtRest;    // head bone height used to measure standingEyeHeight
    private float currentEyeHeight;
    private float smoothedHeadForward;

    public Vector3 FlatForward => Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
    public Vector3 FlatRight => Quaternion.Euler(0f, yaw, 0f) * Vector3.right;

    void Start()
    {
        Camera cam = GetComponent<Camera>();
        if (cam != null)
        {
            cam.nearClipPlane = nearClipPlane;
        }

        if (target != null)
        {
            playerMovement = target.GetComponent<Cube_Player_Movement>();
            Rigidbody targetRb = target.GetComponent<Rigidbody>();
            if (targetRb != null)
            {
                targetRb.interpolation = RigidbodyInterpolation.Interpolate;
            }

            FindHeadBone();
            yaw = target.eulerAngles.y - faceYawOffset;
            transform.position = EyeWorldPosition(snap: true);
            transform.rotation = Quaternion.Euler(0f, yaw + faceYawOffset + firstPersonYawOffset, 0f);
        }

        if (lockCursor)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }

    void FindHeadBone()
    {
        headBone = null;
        if (!followHeadBone || target == null) return;

        Animator animator = target.GetComponentInChildren<Animator>();
        if (animator != null && animator.isHuman)
        {
            headBone = animator.GetBoneTransform(HumanBodyBones.Head);
            var bones = new System.Collections.Generic.List<Transform>();
            foreach (HumanBodyBones b in new[] { HumanBodyBones.Neck, HumanBodyBones.UpperChest, HumanBodyBones.Chest, HumanBodyBones.Spine })
            {
                Transform t = animator.GetBoneTransform(b);
                if (t != null) bones.Add(t);
            }
            upperBodyBones = bones.ToArray();
        }
    }

    void OnValidate()
    {
        maxLookUpAngle = Mathf.Clamp(maxLookUpAngle, 0f, 89f);
        maxLookDownAngle = Mathf.Clamp(maxLookDownAngle, 0f, 89f);
        nearClipPlane = Mathf.Max(0.01f, nearClipPlane);
        Camera cam = GetComponent<Camera>();
        if (cam != null && Application.isPlaying)
        {
            cam.nearClipPlane = nearClipPlane;
        }
    }

    void Update()
    {
        if (target == null) return;

        if (playerMovement == null)
        {
            playerMovement = target.GetComponent<Cube_Player_Movement>();
        }

        if (GameInput.GetKeyDown(KeyCode.Escape))
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
        else if (lockCursor && !InventoryUI.AnyOpen && GameInput.GetMouseButtonDown(0) && Cursor.lockState != CursorLockMode.Locked && ClickIsInsideGameView())
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        // Left/right turning is owned by Cube_Player_Movement (it rotates the player); here we only look up/down.
        if (!InventoryUI.AnyOpen && (!lockCursor || Cursor.lockState == CursorLockMode.Locked))
        {
            float mouseY = GameInput.GetAxis("Mouse Y") * mouseSensitivity;
            pitch -= mouseY;
            pitch = Mathf.Clamp(pitch, -maxLookUpAngle, maxLookDownAngle);
        }
    }

    /// <summary>Eye position: head bone (smoothed in the player's local space) or the fixed pivot as a fallback.</summary>
    Vector3 EyeWorldPosition(bool snap)
    {
        Quaternion heading = Quaternion.Euler(0f, yaw + faceYawOffset, 0f);

        if (headBone == null)
        {
            Vector3 focusPoint = target.position + pivotOffset;
            return focusPoint + heading * firstPersonOffset;
        }

        // Work in the player's local space (x right, y up, z forward), so the camera rides the body's physics
        // exactly (no lag when running or falling) and only the animation-driven part is filtered.
        Vector3 headLocal = target.InverseTransformPoint(headBone.position);
        float dt = Time.deltaTime;

        bool grounded = playerMovement == null || playerMovement.IsGrounded;
        bool crouching = playerMovement != null && playerMovement.IsCrouching;
        bool moving = playerMovement != null && playerMovement.IsMovingInput;

        // Height: the animation's head bob / jump tuck is ignored. Use the idle-pose eye height, lowered when crouching.
        if (snap || !hasEyeLocal)
        {
            headLocalYAtRest = headLocal.y;
            standingEyeHeight = headLocal.y + eyeOffset.y;
            currentEyeHeight = standingEyeHeight;
            smoothedHeadForward = headLocal.z;
            hasEyeLocal = true;
        }
        else if (grounded && !crouching && !moving)
        {
            // Keep re-measuring while standing still, so it settles on the idle pose (not the T-pose at start).
            headLocalYAtRest = Mathf.Lerp(headLocalYAtRest, headLocal.y, 1f - Mathf.Exp(-4f * dt));
            standingEyeHeight = headLocalYAtRest + eyeOffset.y;
        }

        float targetHeight = standingEyeHeight + (crouching ? crouchEyeDrop : 0f);
        if (headBobAmount > 0f && grounded && moving)
        {
            targetHeight += (headLocal.y - headLocalYAtRest - (crouching ? crouchEyeDrop : 0f)) * headBobAmount;
        }
        currentEyeHeight = snap ? targetHeight : Mathf.Lerp(currentEyeHeight, targetHeight, 1f - Mathf.Exp(-crouchHeightSmooth * dt));

        // Forward/back: follow the head (running and crouching lean it forward) so the camera stays in front of
        // the face. Side-to-side sway is ignored.
        // The camera must stay in front of the face AND of the neck/chest (running and jumping lean them forward).
        float requiredForward = headLocal.z + eyeOffset.z;
        for (int i = 0; i < upperBodyBones.Length; i++)
        {
            if (upperBodyBones[i] == null) continue;
            float boneZ = target.InverseTransformPoint(upperBodyBones[i].position).z;
            requiredForward = Mathf.Max(requiredForward, boneZ + bodyClearance);
        }
        // Looking down brings the chest into view: push forward a little more the further down we look.
        float lookDown01 = maxLookDownAngle > 0f ? Mathf.Clamp01(pitch * firstPersonPitchScale / maxLookDownAngle) : 0f;
        requiredForward += lookDown01 * lookDownForwardPush;

        if (snap || requiredForward > smoothedHeadForward)
        {
            // Moving forward is instant, so the body can never get in front of the lens.
            smoothedHeadForward = requiredForward;
        }
        else
        {
            // Easing back is smoothed, to keep the view steady.
            smoothedHeadForward = Mathf.Lerp(smoothedHeadForward, requiredForward, 1f - Mathf.Exp(-headFollowSmooth * dt));
        }

        smoothedEyeLocal = new Vector3(eyeOffset.x, currentEyeHeight, smoothedHeadForward);
        return target.TransformPoint(smoothedEyeLocal);
    }

    /// <summary>World-space offset other scripts add to the eye (e.g. PlayerSwimming's stroke sway). Reset at Play.</summary>
    public static Vector3 ExtraOffset;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetExtraOffset() => ExtraOffset = Vector3.zero;

    void LateUpdate()
    {
        if (target == null) return;

        if (followHeadBone && headBone == null)
        {
            FindHeadBone();
        }

        yaw = target.eulerAngles.y - faceYawOffset;

        bool isPushingBox = playerMovement != null && playerMovement.IsPushingOrPullingObject;
        Vector3 desiredFpPos = EyeWorldPosition(snap: false);

        if (firstPersonAvoidObstacles)
        {
            Vector3 origin = headBone != null ? headBone.position : target.position + pivotOffset;
            desiredFpPos = ResolveCameraCollision(origin, desiredFpPos);
        }

        transform.position = desiredFpPos + ExtraOffset;

        float fpPitch = Mathf.Clamp(pitch * firstPersonPitchScale, -maxLookUpAngle, maxLookDownAngle);

        if (isPushingBox && playerMovement.PushedObjectTransform != null)
        {
            Vector3 lookTarget = playerMovement.PushedObjectTransform.position + Vector3.up * 0.6f;
            Vector3 dirToBox = lookTarget - transform.position;
            if (dirToBox.sqrMagnitude > 0.0001f)
            {
                float boxYaw = Quaternion.LookRotation(dirToBox.normalized, Vector3.up).eulerAngles.y;
                Quaternion boxLookRot = Quaternion.Euler(fpPitch, boxYaw, 0f);
                transform.rotation = Quaternion.Slerp(transform.rotation, boxLookRot, Time.deltaTime * smoothSpeed);
            }
        }
        else
        {
            // Follow the player's heading directly: smoothing yaw here would make the view lag behind the body.
            transform.rotation = Quaternion.Euler(Mathf.Clamp(fpPitch + LookOffset.y, -89f, 89f), yaw + faceYawOffset + firstPersonYawOffset + LookOffset.x, 0f);
        }
    }

    Vector3 ResolveCameraCollision(Vector3 origin, Vector3 targetPos)
    {
        Vector3 toTarget = targetPos - origin;
        float maxDist = toTarget.magnitude;
        if (maxDist <= 0.001f) return targetPos;

        Vector3 dir = toTarget / maxDist;
        RaycastHit[] hits = Physics.SphereCastAll(origin, collisionRadius, dir, maxDist, collisionMask, QueryTriggerInteraction.Ignore);

        float closestHitDist = maxDist;
        for (int i = 0; i < hits.Length; i++)
        {
            Transform hitTransform = hits[i].transform;
            if (hitTransform == transform || hitTransform == target || hitTransform.IsChildOf(target))
            {
                continue;
            }

            if (hits[i].distance < closestHitDist)
            {
                closestHitDist = hits[i].distance;
            }
        }

        if (closestHitDist < maxDist)
        {
            float safeDist = Mathf.Clamp(closestHitDist - collisionBuffer, Mathf.Min(minDistance, maxDist), maxDist);
            return origin + dir * safeDist;
        }

        return targetPos;
    }

    /// <summary>
    /// Only re-lock the cursor for clicks on the game picture itself. In the Editor a click on the Inspector or
    /// Hierarchy during Play would otherwise lock the mouse and steal it from the editor.
    /// </summary>
    static bool ClickIsInsideGameView()
    {
        var mouse = UnityEngine.InputSystem.Mouse.current;
        if (mouse == null) return true;
        Vector2 p = mouse.position.ReadValue();
        return p.x >= 0f && p.y >= 0f && p.x <= Screen.width && p.y <= Screen.height;
    }
}

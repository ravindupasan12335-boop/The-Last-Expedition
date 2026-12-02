using UnityEngine;

/// <summary>
/// Placeholder walk / crouch / jump poses for a Mixamo-rigged character that has no
/// walk or crouch animation clips yet. Runs after the Animator (LateUpdate) and bends
/// the leg, spine and arm bones on top of whatever the Animator is playing.
/// Turn it off once you add real Walking / Crouch clips to the Animator Controller.
/// </summary>
[DefaultExecutionOrder(100)]
public class ProceduralLocomotion : MonoBehaviour
{
    public Cube_Player_Movement movement;
    public Rigidbody body;

    [Header("Walk")]
    public float strideAngle = 28f;
    public float kneeBendOnSwing = 35f;
    public float armSwingAngle = 22f;
    [Tooltip("Steps per meter travelled.")]
    public float cadence = 1.4f;

    [Header("Crouch")]
    [Range(0f, 85f)] public float crouchThighAngle = 65f;
    public float crouchSpineLean = 18f;
    public float blendSpeed = 10f;

    [Header("Jump / fall")]
    public float airTuckAngle = 25f;

    Transform hips, spine, lUpLeg, rUpLeg, lLeg, rLeg, lFoot, rFoot, lArm, rArm;
    Animator animator;
    float thighLen, shinLen;
    float phase, crouchW, walkW, airW;

    // Rest pose, used to reset bones each frame when no Animator is driving them.
    Transform[] bones;
    Quaternion[] restRot;
    Vector3 hipsRestLocalPos;

    void Awake()
    {
        if (movement == null) movement = GetComponent<Cube_Player_Movement>();
        if (body == null) body = GetComponent<Rigidbody>();
        animator = GetComponentInChildren<Animator>();

        hips = Find("Hips"); spine = Find("Spine");
        lUpLeg = Find("LeftUpLeg"); rUpLeg = Find("RightUpLeg");
        lLeg = Find("LeftLeg"); rLeg = Find("RightLeg");
        lFoot = Find("LeftFoot"); rFoot = Find("RightFoot");
        lArm = Find("LeftArm"); rArm = Find("RightArm");

        if (hips == null || lUpLeg == null || rUpLeg == null || lLeg == null || rLeg == null)
        {
            Debug.LogWarning("ProceduralLocomotion: Mixamo leg bones not found, disabling.", this);
            enabled = false;
            return;
        }

        thighLen = Vector3.Distance(lUpLeg.position, lLeg.position);
        shinLen = lFoot != null ? Vector3.Distance(lLeg.position, lFoot.position) : thighLen;

        bones = new[] { hips, spine, lUpLeg, rUpLeg, lLeg, rLeg, lFoot, rFoot, lArm, rArm };
        restRot = new Quaternion[bones.Length];
        for (int i = 0; i < bones.Length; i++) if (bones[i] != null) restRot[i] = bones[i].localRotation;
        hipsRestLocalPos = hips.localPosition;
    }

    Transform Find(string bone)
    {
        foreach (Transform t in GetComponentsInChildren<Transform>(true))
        {
            string n = t.name;
            int c = n.LastIndexOf(':');
            if (c >= 0) n = n.Substring(c + 1);
            if (n == bone) return t;
        }
        return null;
    }

    void LateUpdate()
    {
        bool animatorDrives = animator != null && animator.isActiveAndEnabled && animator.runtimeAnimatorController != null;
        if (!animatorDrives)
        {
            for (int i = 0; i < bones.Length; i++) if (bones[i] != null) bones[i].localRotation = restRot[i];
            hips.localPosition = hipsRestLocalPos;
        }

        Vector3 vel = body != null ? body.linearVelocity : Vector3.zero;
        float speed = new Vector3(vel.x, 0f, vel.z).magnitude;
        bool crouching = movement != null && movement.IsCrouching;
        bool airborne = body != null && Mathf.Abs(vel.y) > 1.5f;

        float k = 1f - Mathf.Exp(-blendSpeed * Time.deltaTime);
        crouchW = Mathf.Lerp(crouchW, crouching ? 1f : 0f, k);
        walkW = Mathf.Lerp(walkW, speed > 0.2f && !airborne ? Mathf.Clamp01(speed / 3f) : 0f, k);
        airW = Mathf.Lerp(airW, airborne ? 1f : 0f, k);

        phase += speed * cadence * Mathf.PI * Time.deltaTime;
        float s = Mathf.Sin(phase);

        Vector3 right = transform.right;

        // Positive angle around "right" swings a downward-pointing bone backwards, so negate for forward.
        float crouchA = crouchThighAngle * crouchW;
        float stride = strideAngle * walkW * (crouching ? 0.6f : 1f);

        float lThigh = -crouchA - stride * s - airTuckAngle * airW;
        float rThigh = -crouchA + stride * s - airTuckAngle * airW * 0.6f;
        float lKnee = 2f * crouchA + kneeBendOnSwing * walkW * Mathf.Max(0f, s) + airTuckAngle * 1.6f * airW;
        float rKnee = 2f * crouchA + kneeBendOnSwing * walkW * Mathf.Max(0f, -s) + airTuckAngle * 1.2f * airW;

        Rotate(lUpLeg, right, lThigh);
        Rotate(rUpLeg, right, rThigh);
        Rotate(lLeg, right, lKnee);
        Rotate(rLeg, right, rKnee);
        Rotate(lFoot, right, -(lThigh + lKnee));
        Rotate(rFoot, right, -(rThigh + rKnee));

        // Lower the hips so the feet stay on the ground while crouching.
        float drop = (thighLen + shinLen) * (1f - Mathf.Cos(crouchA * Mathf.Deg2Rad));
        hips.position += Vector3.down * drop;
        Rotate(spine, right, crouchSpineLean * crouchW);

        // Arms swing opposite to the legs (rotate around the body's right axis).
        float arm = armSwingAngle * walkW * s;
        Rotate(lArm, right, arm);
        Rotate(rArm, right, -arm);
    }

    static void Rotate(Transform t, Vector3 worldAxis, float degrees)
    {
        if (t == null || Mathf.Abs(degrees) < 0.001f) return;
        t.rotation = Quaternion.AngleAxis(degrees, worldAxis) * t.rotation;
    }
}

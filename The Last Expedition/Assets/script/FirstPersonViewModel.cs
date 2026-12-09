using UnityEngine;

/// <summary>
/// First-person "view model": the item (axe) shown in the lower right of the screen, attached to the camera.
/// Lives on Main Camera > ViewModel. The item itself sits under <see cref="itemHolder"/>, on the ViewModel layer,
/// drawn by an overlay camera so it never clips into walls or the player's body.
///
/// Adds a raise-on-pickup, mouse sway, walk/run bob, a crouch dip and a left-click swing.
/// G puts the item down as a world object, F on that object picks it back up (see HandHeldItem / Cube_Player_Movement).
/// Every number that shapes the motion is in the Inspector and can be tuned live in Play mode.
/// </summary>
public class FirstPersonViewModel : MonoBehaviour
{
    [Header("Item")]
    [Tooltip("The holder object with the visible item (e.g. AxeHolder).")]
    public Transform itemHolder;
    [Tooltip("World pickup spawned when putting the item down (e.g. Axe.prefab).")]
    public GameObject worldItemPrefab;
    [Tooltip("Off = the axe starts on the ground and must be picked up with F.")]
    public bool startEquipped = false;

    [Header("Rest Pose (edit live in Play mode)")]
    [Tooltip("Where the item sits in view, relative to the camera (x right, y up, z forward).")]
    public Vector3 restPosition = new Vector3(0.2f, -0.17f, 0.55f);
    [Tooltip("Item angle in view (degrees).")]
    public Vector3 restEuler = new Vector3(30f, -10f, -35f);

    [Header("Pick Up (raise into view)")]
    [Tooltip("Seconds the item takes to come up into view after pressing F.")]
    public float equipDuration = 0.35f;
    [Tooltip("Start offset of the raise, added to the rest position.")]
    public Vector3 equipFromOffset = new Vector3(0.05f, -0.35f, -0.1f);
    [Tooltip("Start angle of the raise, added to the rest angle.")]
    public Vector3 equipFromEuler = new Vector3(40f, 0f, 20f);

    [Header("Put Down (G)")]
    [Tooltip("How far in front of the camera the item is placed.")]
    public float dropForwardDistance = 0.7f;
    [Tooltip("How far below the camera the item is placed.")]
    public float dropDownDistance = 0.3f;
    [Tooltip("Forward speed given to the item when put down (0 = just let it fall).")]
    public float dropForwardSpeed = 0.5f;
    [Tooltip("Spin of the dropped item (degrees, relative to the camera).")]
    public Vector3 dropEuler = new Vector3(0f, 90f, 0f);

    [Header("Sway (mouse)")]
    public float swayAmount = 1.6f;
    public float maxSway = 6f;
    [Tooltip("How much horizontal mouse movement also rolls the item.")]
    public float swayRoll = 0.5f;
    public float swaySmooth = 8f;

    [Header("Bob (moving)")]
    public float bobFrequency = 9f;
    public float bobHorizontal = 0.012f;
    public float bobVertical = 0.018f;
    public float sprintBobMultiplier = 1.6f;
    public float crouchBobMultiplier = 0.6f;
    public float bobSmooth = 10f;

    [Header("Crouch / Air")]
    public float crouchDip = 0.03f;
    public float airLift = 0.02f;

    [Header("Swing (left mouse)")]
    public float swingDuration = 0.5f;
    [Tooltip("Keep swinging (and hitting) while the left mouse button is held. Let go = the current swing finishes and the arm comes back.")]
    public bool holdToKeepSwinging = true;
    [Tooltip("Pause between swings while holding (seconds). 0 = the next swing starts right away.")]
    [Min(0f)] public float delayBetweenSwings = 0f;
    [Tooltip("Fraction of the swing spent winding up (0-1).")]
    [Range(0.05f, 0.9f)] public float windUpPortion = 0.3f;
    [Tooltip("Fraction of the swing at which the strike ends (must be after the wind-up).")]
    [Range(0.1f, 0.95f)] public float strikeEndPortion = 0.5f;
    [Tooltip("Point during the strike (0-1) when the hit is checked.")]
    [Range(0f, 1f)] public float hitMoment = 0.6f;
    [Tooltip("Reach from the eyes (metres). Never less than 2.2 (the fire axe's reach), or it can't reach the ground.")]
    public float swingRange = 2.2f;
    const float MinReach = 2.2f;
    public float swingHitRadius = 0.15f;
    public float swingForce = 6f;
    public LayerMask swingHitMask = ~0;
    [Tooltip("Damage one axe hit does to a palm tree (random between min and max, both included).")]
    public int minTreeDamage = 20;
    public int maxTreeDamage = 30;
    public Vector3 windUpEuler = new Vector3(-35f, 15f, 10f);
    public Vector3 windUpOffset = new Vector3(0.05f, 0.08f, -0.05f);
    public Vector3 strikeEuler = new Vector3(75f, -25f, -15f);
    public Vector3 strikeOffset = new Vector3(-0.12f, -0.12f, 0.15f);

    Vector3 swayEuler;
    Vector3 bobOffset;
    float bobTime;
    float swingT = -1f;
    float equipT = 1f;
    bool hitDone;
    Cube_Player_Movement player;
    Camera cam;

    public bool IsEquipped { get; private set; }
    /// <summary>Carried in the inventory but put away (hidden). See PlayerInventory.</summary>
    public bool IsStowed { get; private set; }
    public bool IsSwinging => swingT >= 0f;
    /// <summary>Goes up by one every time a swing starts (used to replay the swing animation on every swing).</summary>
    public int SwingCount { get; private set; }
    float lastSwingEnd = -10f;

    /// <summary>Click = swing; holding the button = keep swinging (after Delay Between Swings).</summary>
    bool WantsSwing()
    {
        if (GameInput.GetMouseButtonDown(0)) return true;
        return holdToKeepSwinging && GameInput.GetMouseButton(0) && Time.time - lastSwingEnd >= delayBetweenSwings;
    }
    /// <summary>0..1 through the current swing (0 when not swinging).</summary>
    public float SwingProgress => IsSwinging ? Mathf.Clamp01(swingT) : 0f;

    void Awake()
    {
        player = GetComponentInParent<Cube_Player_Movement>();
        if (player == null) player = FindFirstObjectByType<Cube_Player_Movement>();
        cam = GetComponentInParent<Camera>();
        SetVisible(startEquipped);
        equipT = 1f;
    }

    void SetVisible(bool on)
    {
        IsEquipped = on;
        if (itemHolder != null) itemHolder.gameObject.SetActive(on);
        swingT = -1f;
    }

    /// <summary>Picks up a world item: the world object is removed and the item rises into view.</summary>
    public void Equip(HandHeldItem worldItem)
    {
        if (IsEquipped) return;
        if (worldItem != null) Destroy(worldItem.gameObject);
        IsStowed = false;
        SetVisible(true);
        equipT = 0f;
    }

    /// <summary>Puts the item away into the inventory: it disappears from view but is still carried.</summary>
    public void Stow()
    {
        if (!IsEquipped) return;
        SetVisible(false);
        IsStowed = true;
    }

    /// <summary>Takes a stowed item back out (it rises into view).</summary>
    public void TakeOut()
    {
        if (!IsStowed) return;
        IsStowed = false;
        SetVisible(true);
        equipT = 0f;
    }

    /// <summary>Puts the item down in front of the player as a world object.</summary>
    public void Drop(Vector3 inheritVelocity)
    {
        if (!IsEquipped) return;
        SetVisible(false);
        IsStowed = false;
        if (worldItemPrefab == null) return;

        Transform from = cam != null ? cam.transform : transform;
        Vector3 flatForward = Vector3.ProjectOnPlane(from.forward, Vector3.up).normalized;
        Vector3 pos = from.position + flatForward * dropForwardDistance - Vector3.up * dropDownDistance;
        Quaternion rot = Quaternion.LookRotation(flatForward, Vector3.up) * Quaternion.Euler(dropEuler);
        GameObject dropped = Instantiate(worldItemPrefab, pos, rot);
        // The fixed offset can be inside an uphill slope / rock / wall: place it safely on top of the ground instead.
        DropPlacement.Place(dropped, pos, rot, inheritVelocity + flatForward * dropForwardSpeed,
                            from.position, player != null ? player.transform : null);
    }

    void Update()
    {
        if (!IsEquipped || itemHolder == null) return;
        float dt = Time.deltaTime;
        bool cursorLocked = Cursor.lockState == CursorLockMode.Locked;

        // Swing (not while still raising the item)
        if (cursorLocked && !IsSwinging && equipT >= 1f && WantsSwing() && SurvivalStats.SpendAttack())
        {
            swingT = 0f;
            hitDone = false;
            SwingCount++;
            PlayerAudio.Effort();
        }

        // Sway: the item lags behind the mouse a little.
        Vector3 targetSway = Vector3.zero;
        if (cursorLocked)
        {
            float mx = GameInput.GetAxis("Mouse X") * swayAmount;
            float my = GameInput.GetAxis("Mouse Y") * swayAmount;
            float yaw = Mathf.Clamp(-mx, -maxSway, maxSway);
            targetSway = new Vector3(Mathf.Clamp(my, -maxSway, maxSway), yaw, yaw * swayRoll);
        }
        swayEuler = Vector3.Lerp(swayEuler, targetSway, 1f - Mathf.Exp(-swaySmooth * dt));

        // Bob while moving on the ground.
        bool grounded = player == null || player.IsGrounded;
        bool moving = player != null && player.IsMovingInput && grounded;
        Vector3 targetBob = Vector3.zero;
        if (moving)
        {
            float speed = player.IsSprinting ? sprintBobMultiplier : (player.IsCrouching ? crouchBobMultiplier : 1f);
            bobTime += dt * bobFrequency * speed;
            targetBob = new Vector3(Mathf.Sin(bobTime) * bobHorizontal * speed, -Mathf.Abs(Mathf.Cos(bobTime)) * bobVertical * speed, 0f);
        }
        else
        {
            bobTime = 0f;
        }
        if (player != null && player.IsCrouching) targetBob.y -= crouchDip;
        if (!grounded) targetBob.y += airLift;
        bobOffset = Vector3.Lerp(bobOffset, targetBob, 1f - Mathf.Exp(-bobSmooth * dt));

        // Swing pose: rest -> wind up -> strike -> back to rest.
        Vector3 swingEuler = Vector3.zero, swingOffset = Vector3.zero;
        if (IsSwinging)
        {
            float windEnd = Mathf.Clamp(windUpPortion, 0.05f, 0.9f);
            float strikeEnd = Mathf.Clamp(strikeEndPortion, windEnd + 0.01f, 0.99f);
            swingT += dt / Mathf.Max(0.1f, swingDuration);
            float t = swingT;
            if (t < windEnd)
            {
                float k = Smooth(t / windEnd);
                swingEuler = windUpEuler * k; swingOffset = windUpOffset * k;
            }
            else if (t < strikeEnd)
            {
                float k = Smooth((t - windEnd) / (strikeEnd - windEnd));
                swingEuler = Vector3.Lerp(windUpEuler, strikeEuler, k); swingOffset = Vector3.Lerp(windUpOffset, strikeOffset, k);
                if (!hitDone && k >= hitMoment) { hitDone = true; DoHit(); }
            }
            else if (t < 1f)
            {
                float k = Smooth((t - strikeEnd) / (1f - strikeEnd));
                swingEuler = Vector3.Lerp(strikeEuler, Vector3.zero, k); swingOffset = Vector3.Lerp(strikeOffset, Vector3.zero, k);
            }
            else
            {
                swingT = -1f;
                lastSwingEnd = Time.time;
            }
        }

        // Raise into view after pickup.
        Vector3 equipOffset = Vector3.zero, equipEuler = Vector3.zero;
        if (equipT < 1f)
        {
            equipT = Mathf.Min(1f, equipT + dt / Mathf.Max(0.01f, equipDuration));
            float k = 1f - Smooth(equipT);
            equipOffset = equipFromOffset * k;
            equipEuler = equipFromEuler * k;
        }

        itemHolder.localPosition = restPosition + bobOffset + swingOffset + equipOffset;
        itemHolder.localRotation = Quaternion.Euler(restEuler) * Quaternion.Euler(equipEuler) * Quaternion.Euler(swayEuler) * Quaternion.Euler(swingEuler);
    }

    // Quintic "smootherstep": zero speed AND zero acceleration at both ends, so the swing flows from one
    // phase into the next (rest -> wind up -> strike -> rest) without the small snap a cubic ease leaves.
    static float Smooth(float x)
    {
        x = Mathf.Clamp01(x);
        return x * x * x * (x * (x * 6f - 15f) + 10f);
    }

    void DoHit()
    {
        // Same aim and reach as the fire axe: through the crosshair, at least Min Reach from the eyes, so it
        // reaches things on the ground (a snake) and animals a step away, not only what is right under your nose.
        Ray ray = WeaponAim.CrosshairRay(player, cam != null ? cam.transform : transform);
        float reach = Mathf.Max(swingRange, MinReach);
        RaycastHit[] hits = WeaponAim.Cast(ray, swingHitRadius, reach, swingHitMask, itemHolder != null ? itemHolder : transform, player != null ? player.transform : null);
        foreach (RaycastHit h in hits)
        {
            if (player != null && h.transform.IsChildOf(player.transform)) continue;
            if (itemHolder != null && h.transform.IsChildOf(itemHolder)) continue;   // not the axe itself
            if (h.rigidbody != null && !h.rigidbody.isKinematic)
            {
                h.rigidbody.AddForceAtPosition(ray.direction * swingForce, h.point, ForceMode.Impulse);
            }
            WoodChopFX.AxeHit(h, ray.origin, ray.direction); // wood chips and sawdust when it's a tree
            HitFX.MeleeHit(h, ray.origin, ray.direction); // blood, sparks or dust: what it hit
            ItemDurability.BeginChop();   // the stone axe can chop trees
            WorldObject.SetHitSource(WorldObject.HitSource.Swing);
            HarvestablePalmTree tree = h.collider.GetComponentInParent<HarvestablePalmTree>();
            if (tree != null)
            {
                // Int Random.Range excludes the max, so +1 makes e.g. 20-30 include 30.
                tree.TakeAxeDamage(Random.Range(minTreeDamage, maxTreeDamage + 1));
                break;
            }
            h.collider.SendMessageUpwards("OnAxeHit", h, SendMessageOptions.DontRequireReceiver);
            break;
        }
    }
}

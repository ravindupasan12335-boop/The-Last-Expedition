using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// A bird sitting on a branch (eagle, condor, falcon, goose, mallard).
///   Perched: plays "Idle" (wings folded, looks around).
///   Flee:    when the player comes within Alert Range, or the bird is hit, it takes off and flies away from the
///            player ("Flee" = flapping), climbing steeply at first and then levelling out.
///            After Flight Time it either comes back to its perch (Return After > 0) or is removed.
///   Dead:    at 0 health it goes limp (CreatureRagdoll) and drops to the ground.
/// Put the prefab's root exactly where the feet should rest on the branch.
/// </summary>
[DisallowMultipleComponent]
public class PerchedBirdAI : MonoBehaviour
{
    [Header("Health")]
    [Min(1f)] public float maxHealth = 10f;
    public float health = 10f;
    public float swingDamage = 20f;
    public float stabDamage = 25f;
    public float thrownDamage = 15f;
    [Tooltip("A thrown object must hit at least this fast (m/s) to hurt.")]
    public float minThrownSpeed = 4f;

    [Header("Spooking")]
    [Tooltip("Takes off when the player gets this close (metres, flat distance).")]
    [Min(0f)] public float alertRange = 8f;
    [Tooltip("Random delay before taking off, so a flock doesn't leave all on the same frame.")]
    public Vector2 reactionDelay = new Vector2(0f, 0.35f);

    [Header("Flight")]
    [Tooltip("Top flying speed (m/s).")]
    [Min(0.1f)] public float flySpeed = 7f;
    [Tooltip("Seconds to reach top speed after taking off.")]
    [Min(0.05f)] public float accelerationTime = 1.2f;
    [Tooltip("Climb angle at take-off (degrees), easing down to Cruise Climb Angle.")]
    [Range(0f, 80f)] public float takeOffClimbAngle = 45f;
    [Range(-10f, 45f)] public float cruiseClimbAngle = 12f;
    [Tooltip("How fast it turns while flying (degrees/second).")]
    public float turnSpeed = 90f;
    [Tooltip("Spread of the escape direction (degrees) so birds don't all fly the same way.")]
    [Range(0f, 90f)] public float directionSpread = 35f;
    [Tooltip("Seconds of flying before it is gone.")]
    [Min(0.5f)] public float flightTime = 8f;
    [Tooltip("Seconds after flying off before it reappears on its perch (0 = never comes back, removed).")]
    [Min(0f)] public float returnAfter = 25f;
    [Tooltip("Flap animation speed while flying.")]
    [Range(0.25f, 3f)] public float flapSpeed = 1f;
    public LayerMask obstacleMask = ~0;

    [Header("Death")]
    [Tooltip("Seconds the body stays after dying (0 = forever).")]
    public float removeAfter = 12f;

    [Header("Animation")]
    [Tooltip("Assigned to the Animator if it has none.")]
    public RuntimeAnimatorController animatorController;

    public UnityEvent onFlee;
    public UnityEvent onHurt;
    public UnityEvent onDeath;

    enum State { Perched, Flee, Away, Dead }
    State state = State.Perched;

    static readonly int FleeHash = Animator.StringToHash("Flee");

    Animator animator;
    Transform player;
    Rigidbody body;
    Collider[] ownColliders;
    Renderer[] renderers;
    Vector3 perchPos;
    Quaternion perchRot;
    Vector3 flyDir;
    float speed, stateTime, takeOffAt = -1f, lastHealth;

    public bool IsFlying => state == State.Flee;
    public bool IsDead => state == State.Dead;

    void Awake()
    {
        Balance.RollHealth(ref maxHealth, ref health);   // balance spec: +/-12% per animal
        animator = GetComponentInChildren<Animator>();
        if (animator != null && animator.runtimeAnimatorController == null && animatorController != null)
            animator.runtimeAnimatorController = animatorController;
        if (animator != null) animator.applyRootMotion = false;

        body = GetComponent<Rigidbody>();
        if (body == null) body = gameObject.AddComponent<Rigidbody>();
        body.isKinematic = true;
        body.useGravity = false;
        body.interpolation = RigidbodyInterpolation.None; // moved by script: interpolation would fight it

        ownColliders = GetComponentsInChildren<Collider>(true);
        renderers = GetComponentsInChildren<Renderer>(true);
        perchPos = transform.position;
        perchRot = transform.rotation;
        health = Mathf.Clamp(health, 0f, maxHealth);
        lastHealth = health;
        // Don't all breathe / look around in sync.
        if (animator != null && animator.isActiveAndEnabled && animator.runtimeAnimatorController != null)
            animator.Play(0, 0, Random.value);
    }

    void OnValidate() => health = Mathf.Clamp(health, 0f, maxHealth);

    Transform FindPlayer()
    {
        if (player == null)
        {
            var p = FindAnyObjectByType<Cube_Player_Movement>();
            if (p != null) player = p.transform;
        }
        return player;
    }

    float FlatDistance(Vector3 p)
    {
        Vector3 d = p - transform.position;
        d.y = 0f;
        return d.magnitude;
    }

    void Update()
    {
        stateTime += Time.deltaTime;
        if (state == State.Dead)
        {
            if (removeAfter > 0f && stateTime > removeAfter && !AnimalCarcass.KeepsBody(gameObject)) Destroy(gameObject);
            return;
        }
        if (health <= 0f) { Die(Vector3.zero); return; }
        if (health < lastHealth - 0.001f) Spook(0f); // lowered from the Inspector in Play mode
        lastHealth = health;

        Transform p = FindPlayer();
        switch (state)
        {
            case State.Perched:
                if (takeOffAt < 0f && p != null && FlatDistance(p.position) <= alertRange)
                    Spook(Random.Range(reactionDelay.x, Mathf.Max(reactionDelay.x, reactionDelay.y)));
                if (takeOffAt >= 0f && Time.time >= takeOffAt) TakeOff();
                break;

            case State.Flee:
                Fly();
                if (stateTime >= flightTime) GoAway();
                break;

            case State.Away:
                if (returnAfter > 0f && stateTime >= returnAfter) ComeBack();
                break;
        }
    }

    void Spook(float delay)
    {
        if (state != State.Perched) return;
        if (takeOffAt < 0f || Time.time + delay < takeOffAt) takeOffAt = Time.time + delay;
    }

    void TakeOff()
    {
        takeOffAt = -1f;
        state = State.Flee;
        stateTime = 0f;
        speed = flySpeed * 0.25f;

        Vector3 away = player != null ? transform.position - player.position : transform.forward;
        away.y = 0f;
        if (away.sqrMagnitude < 0.01f) away = transform.forward;
        away = Quaternion.Euler(0f, Random.Range(-directionSpread, directionSpread), 0f) * away.normalized;
        flyDir = away;

        if (animator != null && animator.runtimeAnimatorController != null)
        {
            animator.SetBool(FleeHash, true);
            animator.speed = flapSpeed;
        }
        onFlee?.Invoke();
    }

    void Fly()
    {
        speed = Mathf.MoveTowards(speed, flySpeed, flySpeed / accelerationTime * Time.deltaTime);

        // Climb steeply off the branch, then level out.
        float climb = Mathf.Lerp(takeOffClimbAngle, cruiseClimbAngle, Mathf.SmoothStep(0f, 1f, stateTime / 2.5f));

        // Something ahead? Climb over it / veer off.
        Vector3 flat = flyDir;
        if (Physics.SphereCast(transform.position + Vector3.up * 0.3f, 0.3f, flat, out RaycastHit hit, speed * 1.5f + 1f,
                obstacleMask, QueryTriggerInteraction.Ignore) && !hit.transform.IsChildOf(transform)
            && (player == null || !hit.transform.IsChildOf(player.root)))
        {
            climb = Mathf.Max(climb, 55f);
            flyDir = Quaternion.Euler(0f, turnSpeed * 0.5f * Time.deltaTime, 0f) * flyDir;
        }

        Vector3 dir = Quaternion.AngleAxis(-climb, Vector3.Cross(Vector3.up, flat)) * flat;
        transform.position += dir * (speed * Time.deltaTime);

        // Face the flight direction (level body, with a little pitch up while climbing).
        Quaternion want = Quaternion.LookRotation(flat, Vector3.up) * Quaternion.Euler(-climb * 0.35f, 0f, 0f);
        transform.rotation = Quaternion.RotateTowards(transform.rotation, want, turnSpeed * 2f * Time.deltaTime);
    }

    void GoAway()
    {
        state = State.Away;
        stateTime = 0f;
        if (returnAfter <= 0f) { Destroy(gameObject); return; }
        SetVisible(false);
    }

    void ComeBack()
    {
        transform.SetPositionAndRotation(perchPos, perchRot);
        health = maxHealth;
        lastHealth = health;
        state = State.Perched;
        stateTime = 0f;
        takeOffAt = -1f;
        SetVisible(true);
        if (animator != null && animator.runtimeAnimatorController != null)
        {
            animator.SetBool(FleeHash, false);
            animator.speed = 1f;
            animator.Play("Idle", 0, Random.value);
        }
    }

    void SetVisible(bool on)
    {
        foreach (var r in renderers) if (r != null) r.enabled = on;
        foreach (var c in ownColliders) if (c != null) c.enabled = on;
        if (animator != null) animator.enabled = on;
    }

    // ------------------------------------------------------------------ damage

    [ContextMenu("Test: Scare")]
    void TestScare() => Spook(0f);

    public void TakeDamage(float amount, Vector3 hitDirection)
    {
        if (state == State.Dead || state == State.Away || amount <= 0f) return;
        health = Mathf.Max(0f, health - amount);
        lastHealth = health;
        onHurt?.Invoke();
        if (health <= 0f) { Die(hitDirection); return; }
        if (state == State.Perched) { takeOffAt = -1f; TakeOff(); }
    }

    public void TakeDamage(float amount) => TakeDamage(amount, Vector3.zero);

    void Die(Vector3 push)
    {
        if (state == State.Dead) return;
        AnimalCarcass.OnAnimalDied(gameObject);
        bool wasFlying = state == State.Flee;
        health = 0f;
        state = State.Dead;
        stateTime = 0f;
        if (animator != null) animator.speed = 0f; // keeps the pose it was in
        if (TryGetComponent(out CreatureRagdoll ragdoll) && ragdoll.Activate(wasFlying ? transform.forward * speed : Vector3.zero, push))
        {
            onDeath?.Invoke();
            return;
        }
        body.isKinematic = false;
        body.useGravity = true;
        body.linearDamping = 0.3f;
        body.angularDamping = 0.5f;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        Vector3 v = wasFlying ? transform.forward * speed : Vector3.zero;
        body.linearVelocity = v + push * 2f;
        body.angularVelocity = Random.insideUnitSphere * 3f;
        onDeath?.Invoke();
    }

    // Axe / machete swings (FirstPersonViewModel, FireaxeObject) and spear stabs (SpearObject).
    void OnAxeHit(RaycastHit hit) => TakeDamage(ItemDurability.Damage(swingDamage), HitDir(hit));
    void OnSpearHit(RaycastHit hit) => TakeDamage(ItemDurability.Damage(stabDamage), HitDir(hit));

    Vector3 HitDir(RaycastHit hit)
    {
        Vector3 from = player != null ? player.position : hit.point + hit.normal;
        Vector3 d = hit.point - from;
        return d.sqrMagnitude > 1e-6f ? d.normalized : -hit.normal;
    }

    // Thrown rocks / spears.
    void OnCollisionEnter(Collision collision)
    {
        if (state == State.Dead) return;
        if (collision.rigidbody == null || collision.rigidbody.isKinematic) return;
        if (collision.collider.GetComponentInParent<Cube_Player_Movement>() != null) return;
        if (collision.relativeVelocity.magnitude < minThrownSpeed) return;
        TakeDamage(ItemDurability.Thrown(collision, thrownDamage), -collision.relativeVelocity.normalized);
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.55f, 0f);
        Gizmos.DrawWireSphere(transform.position, alertRange);
    }
}

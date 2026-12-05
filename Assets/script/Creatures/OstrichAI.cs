using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Ostrich.
///   Idle / Walk: stands around, then wanders to a random spot near where it started.
///   Attack:      when the player comes within Aggro Range it runs at them and kicks (forward kick, hits at
///                Kick Hit Moment if the player is within Kick Reach), then kicks again every Attack Cooldown.
///                It gives up when the player gets further than Lose Range.
///   Flee:        when hit it runs away from the player for Flee Duration.
///   Dead:        goes limp (CreatureRagdoll) at 0 health.
/// Animator parameters (OstrichAnimator.controller): Walk (bool), Run (bool), Attack (trigger).
/// </summary>
[DisallowMultipleComponent]
public class OstrichAI : MonoBehaviour
{
    [Header("Health")]
    [Min(1f)] public float maxHealth = 60f;
    public float health = 60f;
    public float swingDamage = 15f;
    public float stabDamage = 20f;
    public float thrownDamage = 10f;
    public float minThrownSpeed = 4f;

    [Header("Wander")]
    [Tooltip("Wanders around inside this radius from where it started (metres).")]
    [Min(0f)] public float wanderRadius = 12f;
    [Tooltip("Seconds it stands still between walks (random between x and y).")]
    public Vector2 idleTime = new Vector2(3f, 8f);
    [Tooltip("Walking speed (m/s). 0 = match the walk animation exactly (no foot sliding).")]
    [Min(0f)] public float walkSpeed = 0f;

    [Header("Attack")]
    [Tooltip("Starts attacking when the player gets this close.")]
    [Min(0f)] public float aggroRange = 7f;
    [Tooltip("Stops chasing when the player is further than this.")]
    [Min(0f)] public float loseRange = 14f;
    [Tooltip("Kicks when the player is this close.")]
    [Min(0.1f)] public float kickRange = 2.2f;
    [Tooltip("The kick only hurts if the player is within this distance at the hit moment.")]
    [Min(0.1f)] public float kickReach = 2.8f;
    public float attackDamage = 18f;
    [Tooltip("Seconds between kicks.")]
    [Min(0f)] public float attackCooldown = 1.4f;
    [Range(0f, 1f)] public float kickHitMoment = 0.42f;
    [Tooltip("Pushes the player away when the kick lands (0 = off).")]
    public float knockback = 5f;
    [Tooltip("Chasing speed (m/s). 0 = match the run animation.")]
    [Min(0f)] public float chaseSpeed = 0f;

    [Header("Flee")]
    [Tooltip("Running-away speed (m/s). 0 = match the run animation.")]
    [Min(0f)] public float fleeSpeed = 0f;
    [Min(0f)] public float fleeDuration = 6f;

    [Header("Movement")]
    public float turnSpeed = 150f;
    [Min(0.05f)] public float accelerationTime = 0.5f;
    public LayerMask groundMask = ~0;

    [Header("Death")]
    public float removeAfter = 15f;

    [Header("Animation")]
    public RuntimeAnimatorController animatorController;

    public UnityEvent onHurt;
    public UnityEvent onDeath;

    // Speeds of the animations at scale 1 (metres per second) and the kick clip length (seconds).
    const float WalkClipSpeed = 0.726f;
    const float RunClipSpeed = 2.857f;
    const float KickClipLength = 28f / 24f;

    enum State { Idle, Walk, Chase, Kick, Flee, Dead }
    State state = State.Idle;

    static readonly int WalkHash = Animator.StringToHash("Walk");
    static readonly int RunHash = Animator.StringToHash("Run");
    static readonly int AttackHash = Animator.StringToHash("Attack");

    Animator animator;
    Transform player;
    Rigidbody body;
    Collider[] ownColliders;
    Vector3 home, walkTarget;
    float stateTime, waitFor, speed, nextKick, fleeUntil, lastHealth, groundY;
    bool kickDone, haveGround;

    float Size => Mathf.Max(0.01f, transform.lossyScale.y);
    float WalkSpeed => walkSpeed > 0f ? walkSpeed : WalkClipSpeed * Size;
    float ChaseSpeed => chaseSpeed > 0f ? chaseSpeed : RunClipSpeed * Size;
    float FleeSpeed => fleeSpeed > 0f ? fleeSpeed : RunClipSpeed * Size;

    void Awake()
    {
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
        home = transform.position;
        health = Mathf.Clamp(health, 0f, maxHealth);
        lastHealth = health;
        waitFor = Random.Range(idleTime.x, idleTime.y);
    }

    void OnValidate()
    {
        health = Mathf.Clamp(health, 0f, maxHealth);
        if (loseRange < aggroRange) loseRange = aggroRange;
    }

    Transform FindPlayer()
    {
        if (player == null)
        {
            var p = FindAnyObjectByType<Cube_Player_Movement>();
            if (p != null) player = p.transform;
        }
        return player;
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
        if (health < lastHealth - 0.001f) StartFlee();
        lastHealth = health;

        Transform p = FindPlayer();
        float dist = p != null ? FlatDistance(p.position) : float.MaxValue;

        // Player came close: go for them (unless running away).
        if ((state == State.Idle || state == State.Walk) && dist <= aggroRange) SetState(State.Chase);

        switch (state)
        {
            case State.Idle:
                Move(0f);
                if (stateTime >= waitFor) PickWalkTarget();
                break;

            case State.Walk:
            {
                Vector3 to = walkTarget - transform.position;
                to.y = 0f;
                if (to.magnitude < 0.5f * Size + 0.3f || stateTime > 20f)
                {
                    waitFor = Random.Range(idleTime.x, idleTime.y);
                    SetState(State.Idle);
                    break;
                }
                float off = Face(to);
                Move(WalkSpeed * Mathf.Lerp(0.2f, 1f, Mathf.Clamp01(1f - off / 90f)));
                break;
            }

            case State.Chase:
            {
                if (dist > loseRange) { waitFor = Random.Range(idleTime.x, idleTime.y); SetState(State.Idle); break; }
                Vector3 to = p.position - transform.position;
                float off = Face(to);
                if (dist <= kickRange)
                {
                    Move(0f);
                    if (off < 30f && Time.time >= nextKick) StartKick();
                }
                else Move(ChaseSpeed * Mathf.Lerp(0.3f, 1f, Mathf.Clamp01(1f - off / 90f)));
                break;
            }

            case State.Kick:
            {
                float phase = stateTime / KickClipLength;
                if (p != null && phase < 0.3f) Face(p.position - transform.position, turnSpeed * 0.5f);
                Move(0f);
                if (!kickDone && phase >= kickHitMoment)
                {
                    kickDone = true;
                    if (p != null && dist <= kickReach) HitPlayer();
                }
                if (phase >= 1f)
                {
                    nextKick = Time.time + attackCooldown;
                    SetState(State.Chase);
                }
                break;
            }

            case State.Flee:
            {
                Vector3 away = p != null ? transform.position - p.position : transform.forward;
                // Don't run off forever: lean back towards home when far from it.
                Vector3 toHome = home - transform.position;
                toHome.y = 0f;
                if (toHome.magnitude > wanderRadius * 2f) away += toHome.normalized * 0.7f * away.magnitude;
                float off = Face(away);
                bool still = Time.time < fleeUntil;
                Move(still ? FleeSpeed * Mathf.Lerp(0.4f, 1f, Mathf.Clamp01(1f - off / 120f)) : 0f);
                if (!still && speed <= 0.05f) { waitFor = Random.Range(idleTime.x, idleTime.y); SetState(State.Idle); }
                break;
            }
        }
    }

    void SetState(State s)
    {
        state = s;
        stateTime = 0f;
        if (animator == null || animator.runtimeAnimatorController == null) return;
        animator.SetBool(WalkHash, s == State.Walk);
        animator.SetBool(RunHash, s == State.Chase || s == State.Flee);
        if (s != State.Kick) animator.ResetTrigger(AttackHash);
        animator.speed = s == State.Dead ? 0f : 1f;
    }

    void PickWalkTarget()
    {
        Vector2 r = Random.insideUnitCircle * wanderRadius;
        walkTarget = home + new Vector3(r.x, 0f, r.y);
        SetState(State.Walk);
    }

    void StartKick()
    {
        SetState(State.Kick);
        kickDone = false;
        if (animator != null && animator.runtimeAnimatorController != null) animator.SetTrigger(AttackHash);
    }

    void StartFlee()
    {
        fleeUntil = Time.time + fleeDuration;
        if (state != State.Flee) SetState(State.Flee);
    }

    void HitPlayer()
    {
        SurvivalStats stats = SurvivalStats.Instance != null ? SurvivalStats.Instance
                              : player != null ? player.GetComponentInParent<SurvivalStats>() : null;
        if (stats == null || stats.IsDead) return;
        stats.Damage(attackDamage);
        if (knockback > 0f && player != null)
        {
            Rigidbody rb = player.GetComponentInParent<Rigidbody>();
            if (rb != null && !rb.isKinematic)
            {
                Vector3 away = player.position - transform.position;
                away.y = 0f;
                if (away.sqrMagnitude < 0.0001f) away = transform.forward;
                rb.AddForce((away.normalized + Vector3.up * 0.25f) * knockback, ForceMode.VelocityChange);
            }
        }
    }

    // ------------------------------------------------------------------ movement

    float Face(Vector3 dir) => Face(dir, turnSpeed);

    float Face(Vector3 dir, float degreesPerSecond)
    {
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.0001f) return 0f;
        Quaternion want = Quaternion.LookRotation(dir.normalized, Vector3.up);
        float left = Quaternion.Angle(transform.rotation, want);
        float rate = degreesPerSecond * Mathf.Lerp(0.3f, 1f, Mathf.Clamp01(left / 45f));
        transform.rotation = Quaternion.RotateTowards(transform.rotation, want, rate * Time.deltaTime);
        return left;
    }

    void Move(float targetSpeed)
    {
        float top = Mathf.Max(WalkSpeed, ChaseSpeed, FleeSpeed);
        speed = Mathf.MoveTowards(speed, targetSpeed, top / accelerationTime * Time.deltaTime);

        Vector3 pos = transform.position;
        if (speed > 0.001f)
        {
            Vector3 fwd = transform.forward;
            fwd.y = 0f;
            fwd.Normalize();
            // Blocked ahead? Turn away.
            if (Physics.Raycast(pos + Vector3.up * 0.6f * Size, fwd, out RaycastHit wall, 1.2f * Size + speed * 0.3f,
                    groundMask, QueryTriggerInteraction.Ignore)
                && !wall.transform.IsChildOf(transform) && Vector3.Angle(wall.normal, Vector3.up) > 50f
                && (player == null || !wall.transform.IsChildOf(player.root)))
            {
                transform.Rotate(0f, turnSpeed * Time.deltaTime, 0f, Space.World);
                if (state == State.Walk) walkTarget = home;
            }
            pos += fwd * (speed * Time.deltaTime);
        }
        transform.position = GroundFollow(pos);

        // Match the leg animation to the ground speed (no sliding feet).
        if (animator != null && (state == State.Walk || state == State.Chase || state == State.Flee))
        {
            float clip = state == State.Walk ? WalkClipSpeed * Size : RunClipSpeed * Size;
            animator.speed = Mathf.Clamp(speed / clip, 0.3f, 2f);
        }
        else if (animator != null && state != State.Dead) animator.speed = 1f;
    }

    Vector3 GroundFollow(Vector3 pos)
    {
        float up = 1f * Size;
        float best = float.MaxValue;
        bool found = false;
        float y = pos.y;
        foreach (RaycastHit h in Physics.RaycastAll(pos + Vector3.up * up, Vector3.down, up + 3f, groundMask, QueryTriggerInteraction.Ignore))
        {
            if (h.transform.IsChildOf(transform)) continue;
            if (player != null && h.transform.IsChildOf(player.root)) continue;
            if (h.rigidbody != null && !h.rigidbody.isKinematic) continue;
            if (h.distance < best) { best = h.distance; y = h.point.y; found = true; }
        }
        if (found) { groundY = y; haveGround = true; }
        if (haveGround) pos.y = Mathf.Lerp(pos.y, groundY, 1f - Mathf.Exp(-12f * Time.deltaTime));
        return pos;
    }

    float FlatDistance(Vector3 p)
    {
        Vector3 d = p - transform.position;
        d.y = 0f;
        return d.magnitude;
    }

    // ------------------------------------------------------------------ damage

    [ContextMenu("Test: Hurt (makes it flee)")]
    void TestHurt() => TakeDamage(Mathf.Min(swingDamage, Mathf.Max(0.01f, health - 1f)));

    public void TakeDamage(float amount, Vector3 hitDirection)
    {
        if (state == State.Dead || amount <= 0f) return;
        health = Mathf.Max(0f, health - amount);
        lastHealth = health;
        onHurt?.Invoke();
        if (health <= 0f) { Die(hitDirection); return; }
        StartFlee();
    }

    public void TakeDamage(float amount) => TakeDamage(amount, Vector3.zero);

    void Die(Vector3 push)
    {
        if (state == State.Dead) return;
        AnimalCarcass.OnAnimalDied(gameObject);
        health = 0f;
        SetState(State.Dead);
        if (TryGetComponent(out CreatureRagdoll ragdoll) && ragdoll.Activate(transform.forward * speed, push))
        {
            onDeath?.Invoke();
            return;
        }
        body.isKinematic = false;
        body.useGravity = true;
        body.mass = 80f;
        body.angularDamping = 1f;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        // Topple over sideways / away from the hit.
        Vector3 side = push.sqrMagnitude > 0.01f ? push.normalized : transform.right;
        body.AddForceAtPosition(side * 120f, transform.position + Vector3.up * 2f * Size, ForceMode.Impulse);
        onDeath?.Invoke();
    }

    void OnAxeHit(RaycastHit hit) => TakeDamage(ItemDurability.Damage(swingDamage), HitDir(hit));
    void OnSpearHit(RaycastHit hit) => TakeDamage(ItemDurability.Damage(stabDamage), HitDir(hit));

    Vector3 HitDir(RaycastHit hit)
    {
        Vector3 from = player != null ? player.position : hit.point + hit.normal;
        Vector3 d = hit.point - from;
        d.y = 0f;
        return d.sqrMagnitude > 1e-6f ? d.normalized : -hit.normal;
    }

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
        Vector3 c = Application.isPlaying ? home : transform.position;
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(c, wanderRadius);
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, kickRange);
        Gizmos.color = new Color(1f, 0.55f, 0f);
        Gizmos.DrawWireSphere(transform.position, aggroRange);
    }
}

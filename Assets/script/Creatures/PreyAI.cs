using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Harmless animals (capybara, deer, frog, crab).
///   Idle / Walk: stands around, then wanders to a random spot near where it started.
///   Flee:        runs from the player when they come within Alert Range, or when hit, until Safe Range is reached.
///   Dead:        goes limp (CreatureRagdoll) at 0 health.
/// Animator parameters: Walk (bool), Flee (bool). The clips play at a speed that matches the ground speed.
/// </summary>
[DisallowMultipleComponent]
public class PreyAI : MonoBehaviour
{
    [Header("Health")]
    [Min(1f)] public float maxHealth = 30f;
    public float health = 30f;
    public float swingDamage = 15f;
    public float stabDamage = 20f;
    public float thrownDamage = 10f;
    public float minThrownSpeed = 4f;

    [Header("Wander")]
    [Tooltip("Wanders around inside this radius from where it started (metres).")]
    [Min(0f)] public float wanderRadius = 8f;
    [Tooltip("Seconds it stands still between walks (random between x and y).")]
    public Vector2 idleTime = new Vector2(3f, 9f);
    [Min(0.01f)] public float walkSpeed = 0.5f;

    [Header("Flee")]
    [Tooltip("Runs away when the player gets this close.")]
    [Min(0f)] public float alertRange = 6f;
    [Tooltip("Calms down when the player is further than this.")]
    [Min(0f)] public float safeRange = 14f;
    [Min(0.01f)] public float fleeSpeed = 3f;
    [Tooltip("Keeps running at least this long (seconds).")]
    [Min(0f)] public float fleeMinTime = 2.5f;

    [Header("Movement")]
    public float turnSpeed = 220f;
    [Min(0.05f)] public float accelerationTime = 0.35f;
    [Tooltip("Turns away from walls closer than this.")]
    [Min(0.05f)] public float lookAhead = 1f;
    [Tooltip("Runs sideways and needs no turning first (crab).")]
    public bool sideways;
    public LayerMask groundMask = ~0;

    [Header("Hopping (frog)")]
    [Tooltip("Only moves forward while the jump is in the air.")]
    public bool hops;
    [Tooltip("The part of the clip (0-1) spent in the air.")]
    public Vector2 airTime = new Vector2(0.2f, 0.66f);

    [Header("Animation")]
    public RuntimeAnimatorController animatorController;
    [Tooltip("Ground speed the clips were made for, at scale 1 (m/s).")]
    [Min(0.01f)] public float walkClipSpeed = 0.5f;
    [Min(0.01f)] public float fleeClipSpeed = 3f;

    [Header("Death")]
    public float removeAfter = 15f;

    public UnityEvent onHurt;
    public UnityEvent onDeath;

    enum State { Idle, Walk, Flee, Dead }
    State state = State.Idle;

    static readonly int WalkHash = Animator.StringToHash("Walk");
    static readonly int FleeHash = Animator.StringToHash("Flee");

    Animator animator;
    Transform player;
    Rigidbody body;
    Vector3 home, walkTarget, fleeDir;
    float stateTime, waitFor, speed, turnVelocity, lastHealth, groundY, steerUntil, steerSide = 1f;
    bool haveGround;

    float Size => Mathf.Max(0.01f, transform.lossyScale.y);
    bool HasAnimator => animator != null && animator.runtimeAnimatorController != null;
    Vector3 FlatForward => Flat(transform.forward).normalized;
    static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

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

        home = transform.position;
        health = Mathf.Clamp(health, 0f, maxHealth);
        lastHealth = health;
        waitFor = Random.Range(idleTime.x, idleTime.y);
        if (HasAnimator && animator.isActiveAndEnabled) animator.Play("Idle", 0, Random.value); // not all in sync
    }

    void OnValidate()
    {
        health = Mathf.Clamp(health, 0f, maxHealth);
        if (safeRange < alertRange) safeRange = alertRange;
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
        float dist = p != null ? Flat(p.position - transform.position).magnitude : float.MaxValue;
        if (state != State.Flee && dist <= alertRange) StartFlee();

        float want = 0f;
        switch (state)
        {
            case State.Idle:
                if (stateTime >= waitFor) PickWalkTarget();
                break;

            case State.Walk:
            {
                Vector3 to = Flat(walkTarget - transform.position);
                if (to.magnitude < Mathf.Max(0.15f, walkSpeed * 0.3f) || stateTime > 20f) { Rest(); break; }
                float off = Turn(Steer(to.normalized), 0.5f);
                want = walkSpeed * Mathf.Clamp01(1f - off / 100f);
                break;
            }

            case State.Flee:
            {
                if (dist > safeRange && stateTime > fleeMinTime) { home = transform.position; Rest(); break; }
                if (p != null)
                {
                    Vector3 away = Flat(transform.position - p.position);
                    if (away.sqrMagnitude > 0.0001f) fleeDir = away.normalized;
                }
                float off = Turn(Steer(fleeDir), 1f);
                want = fleeSpeed * Mathf.Lerp(0.3f, 1f, Mathf.Clamp01(1f - off / 120f));
                break;
            }
        }

        float change = fleeSpeed / accelerationTime * Time.deltaTime;
        speed = hops && want > 0f ? want : Mathf.MoveTowards(speed, want, change);
        Move();
        Animate();
    }

    /// Turns towards dir and returns how many degrees are left.
    float Turn(Vector3 dir, float factor)
    {
        if (dir.sqrMagnitude < 0.0001f) return 0f;
        float want = Quaternion.LookRotation(dir).eulerAngles.y;
        float now = transform.eulerAngles.y;
        // A frog cannot turn in the middle of a jump.
        if (hops && InAir(out _)) { turnVelocity = 0f; return Mathf.Abs(Mathf.DeltaAngle(now, want)); }
        float next = Mathf.SmoothDampAngle(now, want, ref turnVelocity, 0.1f, turnSpeed * factor);
        transform.rotation = Quaternion.Euler(0f, next, 0f);
        return Mathf.Abs(Mathf.DeltaAngle(next, want));
    }

    /// Bends the wanted direction along a wall in front.
    Vector3 Steer(Vector3 dir)
    {
        if (Time.time >= steerUntil && Wall(dir, out RaycastHit hit))
        {
            steerSide = Vector3.Dot(Vector3.Cross(Vector3.up, dir), hit.normal) >= 0f ? 1f : -1f;
            steerUntil = Time.time + 0.8f;
        }
        return Time.time < steerUntil ? Quaternion.AngleAxis(70f * steerSide, Vector3.up) * dir : dir;
    }

    bool Wall(Vector3 dir, out RaycastHit hit)
    {
        return Physics.Raycast(transform.position + Vector3.up * wallHeight * Size, dir, out hit, lookAhead * Size, groundMask, QueryTriggerInteraction.Ignore)
               && !hit.transform.IsChildOf(transform) && Vector3.Angle(hit.normal, Vector3.up) > 50f
               && (player == null || !hit.transform.IsChildOf(player.root));
    }

    [Tooltip("Height of the wall check above the ground (metres).")]
    [Min(0.01f)] public float wallHeight = 0.4f;

    bool InAir(out float phase)
    {
        phase = 0f;
        if (!HasAnimator) return false;
        AnimatorStateInfo info = animator.IsInTransition(0) ? animator.GetNextAnimatorStateInfo(0) : animator.GetCurrentAnimatorStateInfo(0);
        if (!info.IsName("Walk") && !info.IsName("Flee")) return false;
        phase = Mathf.Repeat(info.normalizedTime, 1f);
        return phase >= airTime.x && phase <= airTime.y;
    }

    void Move()
    {
        Vector3 pos = transform.position;
        float step = speed * Time.deltaTime;
        if (hops) step = InAir(out _) ? step / Mathf.Max(0.05f, airTime.y - airTime.x) : 0f;
        if (step > 0f)
        {
            if (Physics.Raycast(pos + Vector3.up * wallHeight * Size, FlatForward, out RaycastHit hit, lookAhead * 0.5f * Size + step, groundMask, QueryTriggerInteraction.Ignore)
                && !hit.transform.IsChildOf(transform) && Vector3.Angle(hit.normal, Vector3.up) > 50f) step = 0f;
            pos += FlatForward * step;
        }
        transform.position = GroundFollow(pos);
    }

    void Animate()
    {
        if (!HasAnimator) return;
        animator.SetBool(WalkHash, state == State.Walk || state == State.Idle && speed > 0.05f);
        animator.SetBool(FleeHash, state == State.Flee);
        float rate = 1f;
        if (state == State.Flee) rate = Mathf.Clamp(speed / (fleeClipSpeed * Size), 0.5f, 1.6f);
        else if (state == State.Walk) rate = Mathf.Clamp(speed / (walkClipSpeed * Size), 0.5f, 1.6f);
        animator.speed = hops ? Mathf.Max(rate, 0.8f) : rate;
    }

    Vector3 GroundFollow(Vector3 pos)
    {
        float up = Mathf.Max(0.5f, 0.8f * Size);
        float best = float.MaxValue, y = pos.y;
        bool found = false;
        foreach (RaycastHit h in Physics.RaycastAll(pos + Vector3.up * up, Vector3.down, up + 3f, groundMask, QueryTriggerInteraction.Ignore))
        {
            if (h.transform.IsChildOf(transform)) continue;
            if (player != null && h.transform.IsChildOf(player.root)) continue;
            if (h.rigidbody != null) continue; // other animals and loose things are not ground
            if (h.distance < best) { best = h.distance; y = h.point.y; found = true; }
        }
        if (found) { groundY = y; haveGround = true; }
        if (haveGround) pos.y = Mathf.Lerp(pos.y, groundY, 1f - Mathf.Exp(-12f * Time.deltaTime));
        return pos;
    }

    void Rest()
    {
        state = State.Idle;
        stateTime = 0f;
        waitFor = Random.Range(idleTime.x, idleTime.y);
    }

    void PickWalkTarget()
    {
        Vector2 r = Random.insideUnitCircle * wanderRadius;
        walkTarget = home + new Vector3(r.x, 0f, r.y);
        state = State.Walk;
        stateTime = 0f;
    }

    void StartFlee()
    {
        if (state == State.Dead) return;
        if (state != State.Flee)
        {
            AnimalVoice.Flee(this); // deer cries as it runs off
            fleeDir = FlatForward;
            // A crab goes off on whichever side faces away from the player.
            if (sideways && player != null && animator != null
                && Vector3.Dot(FlatForward, Flat(transform.position - player.position)) < 0f) FlipSide();
        }
        state = State.Flee;
        stateTime = 0f;
    }

    void FlipSide()
    {
        // Same spot and same look, but "forward" is now the other side. The clip plays for either side.
        transform.rotation *= Quaternion.Euler(0f, 180f, 0f);
        animator.transform.localRotation = Quaternion.Euler(0f, 180f, 0f) * animator.transform.localRotation;
        animator.transform.localPosition = Quaternion.Euler(0f, 180f, 0f) * animator.transform.localPosition;
        animator.SetFloat("Side", animator.GetFloat("Side") * -1f);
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
        state = State.Dead;
        stateTime = 0f;
        if (!(TryGetComponent(out CreatureRagdoll ragdoll) && ragdoll.Activate(FlatForward * speed, push)) && animator != null)
            animator.speed = 0f;
        onDeath?.Invoke();
    }

    void OnAxeHit(RaycastHit hit) => TakeDamage(ItemDurability.Damage(swingDamage), HitDir(hit));
    void OnSpearHit(RaycastHit hit) => TakeDamage(ItemDurability.Damage(stabDamage), HitDir(hit));

    Vector3 HitDir(RaycastHit hit)
    {
        Vector3 from = player != null ? player.position : hit.point + hit.normal;
        Vector3 d = Flat(hit.point - from);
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
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(Application.isPlaying ? home : transform.position, wanderRadius);
        Gizmos.color = new Color(1f, 0.55f, 0f);
        Gizmos.DrawWireSphere(transform.position, alertRange);
    }
}

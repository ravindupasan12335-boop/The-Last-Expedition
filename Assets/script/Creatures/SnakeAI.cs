using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Snake behaviour.
///
///   Idle    default. Sits reared up and sways (its resting pose) for Rest Seconds...
///   Wander  ...then slithers off slowly in a random direction for Wander Seconds (staying within Wander Radius
///           of where it started), and rests again. Seeing the player while wandering = Ready as usual.
///   Ready   the player came within Alert Range: flares its hood, leans back, hisses and keeps turning to face
///           them (Ready clip). Goes back to Idle once the player is further than Calm Range.
///   Strike  the player is within Attack Range (and it is facing them): strikes at once (Strike clip), lunging up
///           to Strike Lunge metres toward them. If the player is within Strike Reach when the bite lands, they
///           lose Attack Damage health. Then back to Ready; it strikes again after Attack Cooldown while the
///           player stays in range, and again every time they step back into range.
///   Flee    the player hurt it (axe / machete swing, spear stab, or a thrown rock / spear): curves away from the
///           player, speeds up smoothly to a speed that matches its slither (scaled with its size), keeps going for
///           Flee Duration seconds, then slows down and goes back to Idle.
///   Dead    Health reached 0: stops, sinks into the ground and is removed.
///
/// Put it on the snake's root object, which also has a collider (and a kinematic Rigidbody so thrown things
/// register). The Animator with SnakeAnimator.controller (Alert / Flee bools, Strike trigger) can be on a child.
/// Tools > The Last Expedition > Setup Snake Animations builds prefabs set up like this.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class SnakeAI : MonoBehaviour
{
    public enum State { Idle, Wander, Ready, Strike, Flee, Dead, Chase }

    [Header("Health")]
    [Min(1f)] public float maxHealth = 40f;
    [Tooltip("Current health. Lowering it in Play mode makes the snake react as if hit (flees).")]
    public float health = 40f;
    [Tooltip("Health lost per axe / machete swing.")]
    [Min(0f)] public float swingDamage = 15f;
    [Tooltip("Health lost per spear stab.")]
    [Min(0f)] public float stabDamage = 20f;
    [Tooltip("Health lost when a thrown rock / spear hits it.")]
    [Min(0f)] public float thrownDamage = 12f;
    [Tooltip("A non-player Rigidbody must hit at least this fast (m/s) to count as a thrown hit.")]
    [Min(0f)] public float minThrownSpeed = 4f;

    [Header("Attack")]
    [Tooltip("The snake rears up into its Ready (threat) pose when the player comes this close (metres).")]
    [Min(0.1f)] public float alertRange = 4f;
    [Tooltip("It strikes as soon as the player is this close (metres). Never further than it can bite " +
             "(Strike Reach + Strike Lunge).")]
    [Min(0.1f)] public float attackRange = 2.5f;
    [Tooltip("It calms down (back to Idle) when the player is further than this.")]
    [Min(0.1f)] public float calmRange = 6f;
    [Tooltip("A strike hurts the player if they are within this distance when the bite lands (after the lunge), or if " +
             "the snake's head touches them.")]
    [Min(0.1f)] public float strikeReach = 1.5f;
    [Tooltip("How far (metres) the snake shoots forward toward the player during a strike.")]
    [Min(0f)] public float strikeLunge = 1f;
    [Tooltip("How fast the strike plays. 1 = normal, 2 = twice as fast.")]
    [Range(0.5f, 4f)] public float strikeSpeed = 1.7f;
    [Tooltip("Seconds between strikes while the player stays in range.")]
    [Min(0f)] public float attackCooldown = 1f;
    [Tooltip("Only strikes when facing the player within this angle (degrees).")]
    [Range(5f, 180f)] public float strikeFacingAngle = 35f;
    [Tooltip("Health taken from the player per strike.")]
    [Min(0f)] public float attackDamage = 12f;
    [Tooltip("Seconds of poison each bite adds (health keeps dropping, HUD poison icon).")]
    [Min(0f)] public float venomSeconds = 10f;
    [Tooltip("Point in the Strike clip (0..1) where the bite lands.")]
    [Range(0f, 1f)] public float strikeHitMoment = 0.42f;
    [Tooltip("Push on the player per strike (0 = none).")]
    [Min(0f)] public float knockback = 4f;
    [Tooltip("How fast it turns to face the player (degrees / second).")]
    [Min(0f)] public float turnSpeed = 240f;

    [Header("Chase")]
    [Tooltip("After threatening for Chase Delay seconds, it slithers after a player who stays within Calm Range " +
             "but out of strike reach.")]
    public bool chase = true;
    [Tooltip("Seconds it rears up and hisses before it comes after the player.")]
    [Min(0f)] public float chaseDelay = 0.6f;
    [Tooltip("Chase speed in body-lengths per second (1 ≈ 2.5 m/s for the scale-1 snake). Slower than a walking player.")]
    [Min(0.05f)] public float chaseBodyLengthsPerSecond = 1f;
    [Tooltip("It gives up the chase this far (metres) from where it started.")]
    [Min(1f)] public float chaseLeash = 20f;

    [Header("Flee")]
    [Tooltip("Top flee speed in snake body-lengths per second (the snake's scale is taken into account). " +
             "1 ≈ the speed its slither animation moves at, so the body doesn't slide.")]
    [Min(0.05f)] public float fleeBodyLengthsPerSecond = 0.9f;
    [Tooltip("Seconds to reach top speed (and to slow down again at the end).")]
    [Min(0.01f)] public float fleeAccelerationTime = 0.6f;
    [Tooltip("How fast it turns while fleeing (degrees / second). Lower = wider, smoother curves.")]
    [Min(1f)] public float fleeTurnSpeed = 140f;
    [Tooltip("Speed the slither animation up / down to match how fast the snake is moving.")]
    public bool syncAnimationToSpeed = true;
    [Tooltip("Seconds it keeps fleeing after the last hit.")]
    [Min(0f)] public float fleeDuration = 1.5f;
    [Tooltip("Layers it walks on / collides with while fleeing.")]
    public LayerMask groundMask = ~0;

    [Header("Wander (when calm)")]
    [Tooltip("Off = it stays in its resting pose where it was placed.")]
    public bool wander = true;
    [Tooltip("Seconds it rests in its idle pose before moving (random between X and Y).")]
    public Vector2 restSeconds = new Vector2(4f, 10f);
    [Tooltip("Seconds it slithers each time (random between X and Y).")]
    public Vector2 wanderSeconds = new Vector2(3f, 7f);
    [Tooltip("Wander speed in body-lengths per second (slower than fleeing).")]
    [Min(0.05f)] public float wanderBodyLengthsPerSecond = 0.35f;
    [Tooltip("It never wanders further than this from where it started (metres).")]
    [Min(0.5f)] public float wanderRadius = 8f;

    [Header("Animation")]
    [Tooltip("SnakeAnimator.controller. Put on the snake's Animator at start if it has none (e.g. the raw FBX " +
             "dragged into the scene).")]
    public RuntimeAnimatorController animatorController;

    [Header("Death")]
    [Tooltip("Go limp with physics (SnakeRagdoll) when it dies, instead of just freezing.")]
    public bool ragdollOnDeath = true;
    [Tooltip("Push given to the body by the killing blow (N·s).")]
    [Min(0f)] public float deathPush = 1.2f;
    [Tooltip("Seconds the body lies there before it sinks into the ground and is removed (0 = keep it).")]
    [Min(0f)] public float removeAfter = 8f;
    [Tooltip("Seconds it takes to sink out of sight.")]
    [Min(0.1f)] public float sinkDuration = 2f;

    [Header("Events")]
    public UnityEvent onHurt;
    public UnityEvent onDeath;

    public State CurrentState => state;
    public bool IsDead => state == State.Dead;

    static readonly int AlertHash = Animator.StringToHash("Alert");
    static readonly int FleeHash = Animator.StringToHash("Flee");
    static readonly int StrikeHash = Animator.StringToHash("Strike");
    const float StrikeClipLength = 22f / 24f; // Strike clip: 22 frames at 24 fps

    State state = State.Idle;
    Animator animator;
    Transform player;
    Collider[] ownColliders;
    float fleeUntil;
    float lastHealth = float.MaxValue;
    float strikeTime;          // seconds into the current strike
    bool strikeHitDone;
    float nextStrikeTime;
    Vector3 lungeStart, lungeTarget;
    float deadTime;
    bool sinking;
    SnakeRagdoll ragdoll;
    Transform headBone;
    Vector3 lastHitPoint, lastHitDir;
    // Which way the head points, in this object's local space (the FBX faces +X, the prefab +Z).
    Vector3 localForward = Vector3.forward;
    Vector3 Forward => transform.TransformDirection(localForward);

    // Wander
    Vector3 home, wanderDir;
    float nextWanderTime, wanderUntil;
    bool TooFarFromHome { get { Vector3 d = transform.position - home; d.y = 0f; return d.magnitude > chaseLeash; } }
    float WanderTopSpeed =>wanderBodyLengthsPerSecond * BodyLengthAtScale1 * SizeScale;

    // Flee movement
    float moveSpeed;           // current, m/s
    float groundY;
    bool haveGround;
    // The Flee clip's body wave travels 62 Blender units per 1 s loop = 1.55 m/s for the 2.5 m snake at scale 1.
    const float ClipSlitherSpeedAtScale1 = 1.55f;
    const float BodyLengthAtScale1 = 2.5f;
    float SizeScale => Mathf.Max(0.01f, transform.lossyScale.y);
    float FleeTopSpeed => fleeBodyLengthsPerSecond * BodyLengthAtScale1 * SizeScale;
    float ChaseTopSpeed => chaseBodyLengthsPerSecond * BodyLengthAtScale1 * SizeScale;
    float stateSince;

    void Reset()
    {
        var rb = GetComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.useGravity = false;
    }

    void Awake()
    {
        var rb = GetComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.useGravity = false;
        animator = GetComponentInChildren<Animator>();
        if (animator != null)
        {
            animator.applyRootMotion = false;
            if (animator.runtimeAnimatorController == null && animatorController != null)
                animator.runtimeAnimatorController = animatorController;
            if (animator.runtimeAnimatorController == null)
                Debug.LogWarning($"SnakeAI ({name}): the Animator has no controller. Assign SnakeAnimator.controller " +
                                 "to Animator Controller on SnakeAI.", this);
        }
        else Debug.LogWarning($"SnakeAI ({name}): no Animator found on the snake.", this);
        ownColliders = GetComponentsInChildren<Collider>();
        ragdoll = GetComponent<SnakeRagdoll>();
        if (ragdoll == null && ragdollOnDeath) ragdoll = gameObject.AddComponent<SnakeRagdoll>();

        // Body direction from the bind pose (before the Animator moves the bones): hips -> head.
        Transform hips = null, head = null;
        foreach (Transform t in GetComponentsInChildren<Transform>(true))
        {
            if (hips == null && t.name.StartsWith("Hips")) hips = t;
            if (head == null && t.name.StartsWith("BN_Head_01")) head = t;
        }
        headBone = head;
        if (hips != null && head != null)
        {
            Vector3 d = transform.InverseTransformDirection(head.position - hips.position);
            d.y = 0f;
            if (d.sqrMagnitude > 1e-6f) localForward = d.normalized;
        }
        health = Mathf.Clamp(health, 0f, maxHealth);
        lastHealth = health;
        home = transform.position;
        nextWanderTime = Time.time + Random.Range(restSeconds.x, restSeconds.y);   // snakes don't all move at once
    }

    void OnValidate()
    {
        if (alertRange < attackRange) alertRange = attackRange;
        if (calmRange < alertRange) calmRange = alertRange;
        health = Mathf.Clamp(health, 0f, maxHealth);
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
        if (state == State.Dead)
        {
            if (removeAfter <= 0f) return;
            float t = Time.time - deadTime;
            if (t < removeAfter || AnimalCarcass.KeepsBody(gameObject)) return; // lying there (ragdoll settling)
            if (!sinking)
            {
                sinking = true;
                if (ragdoll != null && ragdoll.IsActive) ragdoll.Freeze();
                foreach (var c in ownColliders) if (c != null) c.enabled = false;
            }
            float depth = 0.4f * Mathf.Max(0.3f, SizeScale);
            transform.position += Vector3.down * (depth / sinkDuration * Time.deltaTime);
            if (t > removeAfter + sinkDuration) Destroy(gameObject);
            return;
        }

        if (health <= 0f) { Die(); return; }

        // Health lowered from outside (e.g. typed into the Inspector in Play mode): react like a hit.
        if (health < lastHealth - 0.001f)
        {
            fleeUntil = Time.time + fleeDuration;
            if (state != State.Flee) SetState(State.Flee);
        }
        lastHealth = health;

        Transform p = FindPlayer();
        float dist = p != null ? FlatDistance(p.position) : float.MaxValue;

        switch (state)
        {
            case State.Idle:
                if (dist <= alertRange) SetState(State.Ready);
                else if (wander && Time.time >= nextWanderTime) StartWander();
                break;

            case State.Wander:
            {
                if (dist <= alertRange) { SetState(State.Ready); break; }
                bool going = Time.time < wanderUntil;
                Vector3 toHome = home - transform.position; toHome.y = 0f;
                if (toHome.magnitude > wanderRadius) wanderDir = toHome.normalized;   // too far: head back
                float angleOff = Face(wanderDir, fleeTurnSpeed * 0.5f);
                float target = going ? WanderTopSpeed * Mathf.Lerp(0.3f, 1f, Mathf.Clamp01(1f - angleOff / 120f)) : 0f;
                moveSpeed = Mathf.MoveTowards(moveSpeed, target, WanderTopSpeed / fleeAccelerationTime * Time.deltaTime);
                Slither(moveSpeed);
                SyncAnimSpeed();
                if (!going && moveSpeed <= 0.01f)
                {
                    SetState(State.Idle);
                    nextWanderTime = Time.time + Random.Range(restSeconds.x, restSeconds.y);
                }
                break;
            }

            case State.Ready:
            {
                if (dist > calmRange) { SetState(State.Idle); break; }
                float off = Face(p.position - transform.position);
                // Stepped into the attack zone: strike straight away (once facing), then every Attack Cooldown.
                if (dist <= StrikeStartRange && off <= strikeFacingAngle && Time.time >= nextStrikeTime)
                    StartStrike(p, dist);
                // Out of reach but still close: after a short threat, slither after them.
                else if (chase && dist > StrikeStartRange + 0.3f && Time.time - stateSince >= chaseDelay && !TooFarFromHome)
                    SetState(State.Chase);
                break;
            }

            case State.Chase:
            {
                if (dist > calmRange || TooFarFromHome) { SetState(State.Idle); break; }
                if (dist <= StrikeStartRange) { SetState(State.Ready); break; }   // rear up and strike
                float off = Face(p.position - transform.position, fleeTurnSpeed);
                float target = ChaseTopSpeed * Mathf.Lerp(0.35f, 1f, Mathf.Clamp01(1f - off / 120f));
                moveSpeed = Mathf.MoveTowards(moveSpeed, target, ChaseTopSpeed / fleeAccelerationTime * Time.deltaTime);
                Slither(moveSpeed);
                SyncAnimSpeed();
                break;
            }

            case State.Strike:
                UpdateStrike(p);
                break;

            case State.Flee:
            {
                bool stillFleeing = Time.time < fleeUntil;
                Vector3 away = p != null ? transform.position - p.position : Forward;
                float angleOff = Face(away, fleeTurnSpeed);

                // Ease in / out; go slower while still turning away so it curves off instead of spinning.
                float target = stillFleeing ? FleeTopSpeed * Mathf.Lerp(0.35f, 1f, Mathf.Clamp01(1f - angleOff / 120f)) : 0f;
                float accel = FleeTopSpeed / fleeAccelerationTime;
                moveSpeed = Mathf.MoveTowards(moveSpeed, target, accel * Time.deltaTime);
                Slither(moveSpeed);
                SyncAnimSpeed();

                if (!stillFleeing && moveSpeed <= 0.01f)
                    SetState(dist <= alertRange ? State.Ready : State.Idle);
                break;
            }
        }
    }

    // ------------------------------------------------------------------ states

    void StartWander()
    {
        float a = Random.Range(0f, 360f);
        wanderDir = Quaternion.Euler(0f, a, 0f) * Vector3.forward;
        Vector3 toHome = home - transform.position; toHome.y = 0f;
        if (toHome.magnitude > wanderRadius * 0.6f) wanderDir = (toHome.normalized + wanderDir * 0.5f).normalized;   // drift back toward home
        wanderUntil = Time.time + Random.Range(wanderSeconds.x, wanderSeconds.y);
        SetState(State.Wander);
    }

    void SetState(State s)
    {
        if (s != State.Flee && s != State.Chase) moveSpeed = 0f;   // wander -> flee / chase keeps its speed
        if ((s == State.Flee || s == State.Strike || s == State.Wander || s == State.Chase) && state != s) haveGround = false;
        if (state != s) stateSince = Time.time;
        state = s;
        if (animator == null || animator.runtimeAnimatorController == null) return;
        animator.SetBool(AlertHash, s == State.Ready || s == State.Strike);
        animator.SetBool(FleeHash, s == State.Flee || s == State.Wander || s == State.Chase);   // moving uses the slither clip
        if (s != State.Strike) animator.ResetTrigger(StrikeHash);
        animator.speed = s == State.Dead ? 0f : s == State.Strike ? strikeSpeed : 1f;
    }

    void Die()
    {
        if (state == State.Dead) return;
        AnimalCarcass.OnAnimalDied(gameObject);
        health = 0f;
        SetState(State.Dead);
        deadTime = Time.time;
        sinking = false;

        if (ragdollOnDeath && ragdoll != null)
        {
            if (animator != null) animator.speed = 1f;
            Vector3 point = lastHitDir != Vector3.zero ? lastHitPoint : transform.position;
            Vector3 push = lastHitDir != Vector3.zero ? (lastHitDir.normalized + Vector3.up * 0.3f) * deathPush : Vector3.zero;
            ragdoll.Activate(point, push);
        }
        else
        {
            foreach (var c in ownColliders) if (c != null) c.enabled = false;
        }
        onDeath?.Invoke();
    }

    // Right-click the SnakeAI component header in Play mode to try the flee.
    [ContextMenu("Test: Hurt (makes it flee)")]
    void TestHurt() => TakeDamage(Mathf.Min(swingDamage, Mathf.Max(0.01f, health - 1f)));

    /// <summary>Hurts the snake from a direction (used for the ragdoll push if this hit kills it).</summary>
    public void TakeDamage(float amount, Vector3 hitPoint, Vector3 hitDirection)
    {
        lastHitPoint = hitPoint;
        lastHitDir = hitDirection;
        TakeDamage(amount);
    }

    /// <summary>Hurts the snake. It flees from the player afterwards (or dies at 0 health).</summary>
    public void TakeDamage(float amount)
    {
        if (state == State.Dead || amount <= 0f) return;
        health = Mathf.Max(0f, health - amount);
        lastHealth = health;
        onHurt?.Invoke();
        if (health <= 0f) { Die(); return; }
        fleeUntil = Time.time + fleeDuration;
        if (state != State.Flee) SetState(State.Flee);
    }

    // ------------------------------------------------------------------ attack

    // Only strike from where the lunge can bring the player inside the bite (a little spare for a moving player).
    float StrikeStartRange => Mathf.Min(attackRange, (strikeReach + strikeLunge) * 0.95f);

    void StartStrike(Transform p, float dist)
    {
        SetState(State.Strike);
        strikeTime = 0f;
        strikeHitDone = false;
        lungeStart = transform.position;
        Vector3 to = p.position - transform.position;
        to.y = 0f;
        // Lunge just far enough to bring the player inside the reach (never past them).
        float lunge = Mathf.Clamp(dist - strikeReach * 0.9f, 0f, strikeLunge);
        lungeTarget = lungeStart + (to.sqrMagnitude > 1e-6f ? to.normalized : Forward) * lunge;
        if (animator != null && animator.runtimeAnimatorController != null) animator.SetTrigger(StrikeHash);
    }

    void UpdateStrike(Transform p)
    {
        strikeTime += Time.deltaTime * strikeSpeed;
        float phase = strikeTime / StrikeClipLength;

        // Small aim correction during the wind-up only.
        if (p != null && phase < 0.25f) Face(p.position - transform.position, turnSpeed * 0.5f);

        // Lunge forward with the bite (clip: wind-up 0..0.25, shoot 0.25..0.42), eased.
        float k = Mathf.Clamp01((phase - 0.22f) / 0.22f);
        k = k * k * k * (k * (k * 6f - 15f) + 10f);
        Vector3 pos = Vector3.Lerp(lungeStart, lungeTarget, k);
        pos.y = transform.position.y;
        transform.position = GroundFollow(pos, 20f);

        // The bite lands at strikeHitMoment, and keeps counting while the head is stretched out.
        if (!strikeHitDone && p != null && phase >= strikeHitMoment && phase <= strikeHitMoment + 0.2f
            && (FlatDistance(p.position) <= strikeReach || HeadTouches(p)))
        {
            strikeHitDone = true;
            HitPlayer();
        }

        if (phase >= 1f)
        {
            nextStrikeTime = Time.time + attackCooldown;
            SetState(State.Ready);
        }
    }

    const float BiteTouch = 0.2f; // metres from the head bone that still count as touching (the snout sticks out)

    bool HeadTouches(Transform p)
    {
        if (headBone == null) return false;
        foreach (Collider c in p.root.GetComponentsInChildren<Collider>())
        {
            if (!c.enabled || c.isTrigger) continue;
            if ((c.ClosestPoint(headBone.position) - headBone.position).sqrMagnitude <= BiteTouch * BiteTouch) return true;
        }
        return false;
    }

    void HitPlayer()
    {
        SurvivalStats stats = SurvivalStats.Instance != null ? SurvivalStats.Instance
                              : player != null ? player.GetComponentInParent<SurvivalStats>() : null;
        if (stats == null || stats.IsDead) return;
        stats.Damage(attackDamage, DamageKind.Poison);
        stats.Poison(venomSeconds);
        PoisonFX.Poison(venomSeconds); // venom haze while the poison lasts

        if (knockback > 0f && player != null)
        {
            Rigidbody body = player.GetComponentInParent<Rigidbody>();
            if (body != null && !body.isKinematic)
            {
                Vector3 away = player.position - transform.position;
                away.y = 0f;
                if (away.sqrMagnitude < 0.0001f) away = Forward;
                body.AddForce((away.normalized + Vector3.up * 0.2f) * knockback, ForceMode.VelocityChange);
            }
        }
    }

    // ------------------------------------------------------------------ movement

    float Face(Vector3 dir) => Face(dir, turnSpeed);

    /// <summary>Turns toward dir; returns the angle (degrees) still left to turn.</summary>
    float Face(Vector3 dir, float degreesPerSecond)
    {
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.0001f) return 0f;
        // Turn the root so the snake's head (localForward) points along dir.
        Quaternion want = Quaternion.LookRotation(dir.normalized, Vector3.up)
                          * Quaternion.Inverse(Quaternion.LookRotation(localForward, Vector3.up));
        float left = Quaternion.Angle(transform.rotation, want);
        // Ease the turn: full rate for big turns, gentler as it lines up (no snapping at the end).
        float rate = degreesPerSecond * Mathf.Lerp(0.25f, 1f, Mathf.Clamp01(left / 45f));
        transform.rotation = Quaternion.RotateTowards(transform.rotation, want, rate * Time.deltaTime);
        return left;
    }

    void SyncAnimSpeed()
    {
        if (animator == null || !syncAnimationToSpeed) return;
        float clipSpeed = ClipSlitherSpeedAtScale1 * SizeScale;
        animator.speed = Mathf.Clamp(moveSpeed / clipSpeed, 0.25f, 2.5f);
    }

    void Slither(float speed)
    {
        Vector3 fwd = Forward;
        fwd.y = 0f;
        if (fwd.sqrMagnitude < 1e-6f) return;
        fwd.Normalize();
        Vector3 pos = transform.position;
        float size = SizeScale;

        // Blocked ahead? Curve away instead of pushing into it.
        float look = Mathf.Max(0.3f, BodyLengthAtScale1 * size * 0.5f);
        if (Physics.Raycast(pos + Vector3.up * 0.15f, fwd, out RaycastHit wall, look, groundMask, QueryTriggerInteraction.Ignore)
            && !IsOwn(wall.collider) && !wall.transform.IsChildOf(transform) && Vector3.Angle(wall.normal, Vector3.up) > 50f)
        {
            transform.Rotate(0f, fleeTurnSpeed * Time.deltaTime, 0f, Space.World);
            speed *= 0.3f;
        }

        pos += fwd * (speed * Time.deltaTime);
        transform.position = GroundFollow(pos, 10f);
    }

    /// <summary>pos with its height eased onto the ground below it.</summary>
    Vector3 GroundFollow(Vector3 pos, float sharpness)
    {
        float size = SizeScale;
        // Follow the ground, smoothly (no popping up / down on bumps). Only real ground counts: never the snake's
        // own bone colliders or the player, and only a small step up — so it can't climb onto itself.
        float stepUp = Mathf.Max(0.1f, BodyLengthAtScale1 * size * 0.15f);
        float best = float.MaxValue;
        bool found = false;
        float foundY = pos.y;
        foreach (RaycastHit h in Physics.RaycastAll(pos + Vector3.up * stepUp, Vector3.down, stepUp + 2f, groundMask, QueryTriggerInteraction.Ignore))
        {
            if (h.transform.IsChildOf(transform) || IsOwn(h.collider)) continue;
            if (player != null && h.transform.IsChildOf(player.root)) continue;
            if (h.rigidbody != null && !h.rigidbody.isKinematic) continue; // loose rocks / sticks
            if (h.distance < best) { best = h.distance; foundY = h.point.y; found = true; }
        }
        if (found) { groundY = foundY; haveGround = true; }
        if (haveGround) pos.y = Mathf.Lerp(pos.y, groundY, 1f - Mathf.Exp(-sharpness * Time.deltaTime));
        return pos;
    }

    bool IsOwn(Collider c)
    {
        foreach (var o in ownColliders) if (o == c) return true;
        return false;
    }

    float FlatDistance(Vector3 p)
    {
        Vector3 d = p - transform.position;
        d.y = 0f;
        return d.magnitude;
    }

    // ------------------------------------------------------------------ getting hit

    // Sent by FirstPersonViewModel (axe) and FireaxeObject / machete swings.
    void OnAxeHit(RaycastHit hit) => TakeDamage(ItemDurability.Damage(swingDamage), hit.point, HitDir(hit));

    // Sent by SpearObject stabs.
    void OnSpearHit(RaycastHit hit) => TakeDamage(ItemDurability.Damage(stabDamage), hit.point, HitDir(hit));

    // Direction from the player to the hit point (the weapon came from the player).
    Vector3 HitDir(RaycastHit hit)
    {
        Vector3 from = player != null ? player.position : hit.point + hit.normal;
        Vector3 d = hit.point - from;
        d.y = 0f;
        return d.sqrMagnitude > 1e-6f ? d.normalized : -hit.normal;
    }

    // Thrown rocks / spears.
    void OnCollisionEnter(Collision collision)
    {
        if (collision.rigidbody == null || collision.rigidbody.isKinematic) return;
        if (player != null && collision.transform.IsChildOf(player)) return;
        if (collision.collider.GetComponentInParent<Cube_Player_Movement>() != null) return;
        if (collision.relativeVelocity.magnitude < minThrownSpeed) return;
        TakeDamage(ItemDurability.Thrown(collision, thrownDamage), collision.GetContact(0).point, -collision.relativeVelocity.normalized);
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, attackRange);
        Gizmos.color = new Color(1f, 0.55f, 0f);
        Gizmos.DrawWireSphere(transform.position, alertRange);
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, calmRange);
    }
}

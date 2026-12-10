using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Alligator.
///   Idle / Walk: lies still, then crawls to a random spot near where it started.
///   Chase:       when the player comes within Aggro Range (or hits it) it charges, and can lunge from the charge.
///   Ready:       raised, mouth open, for a short moment between attacks.
///   Attack:      bites, side snaps, a lunge, and a tail whip for a player behind it. Each one only hurts
///                the player if they are in reach and on the right side at the hit moment.
///   Dead:        goes limp (CreatureRagdoll) at 0 health; without a ragdoll it plays the death animation.
/// Attack timing is read from the Animator, so hits always match the animation.
/// Animator parameters (AlligatorAnimator.controller): Speed (float), Combat (bool), Dead (bool), Attack (trigger)
/// + AttackType (int: 0 bite, 1 snap left, 2 snap right, 3 lunge, 4 tail left, 5 tail right).
/// </summary>
[DisallowMultipleComponent]
public class AlligatorAI : MonoBehaviour
{
    [Header("Health")]
    [Min(1f)] public float maxHealth = 120f;
    public float health = 120f;
    public float swingDamage = 15f;
    public float stabDamage = 20f;
    public float thrownDamage = 10f;
    public float minThrownSpeed = 4f;

    [Header("Wander")]
    [Tooltip("Wanders around inside this radius from where it started (metres).")]
    [Min(0f)] public float wanderRadius = 5f;
    [Tooltip("Seconds it stands still between walks (random between x and y).")]
    public Vector2 idleTime = new Vector2(5f, 12f);
    [Tooltip("Walking speed (m/s). 0 = match the walk animation exactly (no foot sliding).")]
    [Min(0f)] public float walkSpeed = 0f;

    [Header("Chase")]
    [Tooltip("Starts chasing when the player gets this close.")]
    [Min(0f)] public float aggroRange = 13f;
    [Tooltip("Stops chasing when the player is further than this.")]
    [Min(0f)] public float loseRange = 22f;
    [Min(0.1f)] public float chaseSpeed = 3.4f;
    [Tooltip("Seconds it keeps chasing after being hit, even beyond Lose Range.")]
    [Min(0f)] public float provokedTime = 8f;

    [Header("Attack")]
    [Tooltip("Stops and fights when the player is this close.")]
    [Min(0.1f)] public float fightRange = 2.0f;
    [Tooltip("Starts chasing again beyond this (must be larger than Fight Range).")]
    [Min(0.1f)] public float breakRange = 2.7f;
    [Tooltip("Bites only hurt within this distance (from its middle) at the hit moment.")]
    [Min(0.1f)] public float biteReach = 2.1f;
    [Tooltip("It only tries a tail whip within this distance. The tail must really touch the player to hurt.")]
    [Min(0.1f)] public float tailReach = 2.3f;
    [Tooltip("Lunges from the charge when the player is between x and y metres away.")]
    public Vector2 lungeRange = new Vector2(2.1f, 2.7f);
    [Min(0f)] public float lungeDistance = 0.7f;
    [Tooltip("Seconds between lunges.")]
    [Min(0f)] public float lungeCooldown = 7f;
    [Tooltip("It does not move closer to the player than this.")]
    [Min(0.1f)] public float stopDistance = 1.75f;
    public float biteDamage = 18f;
    public float snapDamage = 12f;
    public float tailDamage = 14f;
    public float lungeDamage = 22f;
    [Tooltip("Pause in the fight-ready crouch between combos (random between x and y).")]
    public Vector2 comboPause = new Vector2(1.2f, 2.2f);
    [Tooltip("Pushes the player away when a heavy attack lands (0 = off).")]
    public float knockback = 4f;

    [Header("Movement")]
    public float turnSpeed = 110f;
    [Min(0.5f)] public float acceleration = 5f;
    [Min(0.5f)] public float braking = 4f;
    public LayerMask groundMask = ~0;

    [Header("Death")]
    public float removeAfter = 15f;

    [Header("Animation")]
    public RuntimeAnimatorController animatorController;

    public UnityEvent onHurt;
    public UnityEvent onDeath;

    const float WalkClipSpeed = 0.31f;  // measured from the walk clip at prefab scale 1 (m/s)
    const float HitAngle = 50f;
    const float TailAngle = 115f;   // the player must be at least this far round for a tail whip
    const float TailTouch = 0.6f;   // how close the tail must come to the player's middle to hurt (metres)
    Transform[] tailBones;
    const float ComboAt = 0.76f;        // a combo's next attack blends in here
    const float AttackEnd = 0.88f;      // the animator starts leaving the attack clips here

    enum State { Idle, Walk, Chase, Ready, Attack, Dead }
    State state = State.Idle;

    enum Strike { Bite, SnapL, SnapR, Lunge, TailL, TailR }
    static readonly string[] AttackStates = { "Bite", "SnapL", "SnapR", "Lunge", "TailL", "TailR" };
    static readonly float[] HitMoment = { 0.5f, 0.5f, 0.5f, 0.48f, 0.52f, 0.52f };
    // How far each attack carries it forward (metres; the lunge uses Lunge Distance) and for how long before the hit (0-1).
    static readonly float[] StepDistance = { 0.35f, 0.25f, 0.25f, 0f, 0f, 0f };
    static readonly float[] StepTime = { 0.15f, 0.15f, 0.15f, 0.17f, 0f, 0f };
    static readonly Strike[][] Combos =
    {
        new[] { Strike.Bite },
        new[] { Strike.SnapL, Strike.SnapR },
        new[] { Strike.SnapR, Strike.SnapL, Strike.Bite },
        new[] { Strike.SnapR, Strike.Bite },
        new[] { Strike.Lunge },
    };
    static readonly Strike[] LungeOnly = { Strike.Lunge }, TailLOnly = { Strike.TailL }, TailROnly = { Strike.TailR };

    static readonly int SpeedHash = Animator.StringToHash("Speed");
    static readonly int CombatHash = Animator.StringToHash("Combat");
    static readonly int AttackHash = Animator.StringToHash("Attack");
    static readonly int DeadHash = Animator.StringToHash("Dead");
    static readonly int TypeHash = Animator.StringToHash("AttackType");

    Animator animator;
    Transform player;
    Rigidbody body;
    Vector3 home, walkTarget;
    Strike[] combo;
    int comboStep, lastCombo = -1;
    float stuckTime, holdUntil;
    float tilt, stateTime, waitFor, speed, turnVelocity, nextAttack, nextLunge, provokedUntil, lastHealth, groundY, attackPhase;
    bool hitDone, haveGround, attackStarted, turning;

    float Size => Mathf.Max(0.01f, transform.lossyScale.y);
    float WalkSpeed => walkSpeed > 0f ? walkSpeed : WalkClipSpeed * Size;
    Strike Current => combo[comboStep];
    bool IsTail => Current == Strike.TailL || Current == Strike.TailR;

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
    }

    void OnValidate()
    {
        health = Mathf.Clamp(health, 0f, maxHealth);
        if (loseRange < aggroRange) loseRange = aggroRange;
        if (breakRange < fightRange + 0.3f) breakRange = fightRange + 0.3f;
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

    SurvivalStats PlayerStats => SurvivalStats.Instance != null ? SurvivalStats.Instance
                                 : player != null ? player.GetComponentInParent<SurvivalStats>() : null;

    void Update()
    {
        stateTime += Time.deltaTime;
        if (state == State.Dead)
        {
            if (removeAfter > 0f && stateTime > removeAfter && !AnimalCarcass.KeepsBody(gameObject)) Destroy(gameObject);
            return;
        }
        if (health <= 0f) { Die(Vector3.zero); return; }
        if (health < lastHealth - 0.001f) Provoke();
        lastHealth = health;

        Transform p = FindPlayer();
        SurvivalStats stats = PlayerStats;
        bool target = p != null && (stats == null || !stats.IsDead);
        float dist = target ? FlatDistance(p.position) : float.MaxValue;
        bool provoked = target && Time.time < provokedUntil;
        Vector3 toPlayer = target ? p.position - transform.position : FlatForward;

        if ((state == State.Idle || state == State.Walk) && (dist <= aggroRange || provoked)) SetState(State.Chase);

        float want = 0f;        // wanted speed
        bool mayTurnStep = false; // may shuffle its feet while turning on the spot
        float off = 0f;

        switch (state)
        {
            case State.Idle:
                if (stateTime >= waitFor) PickWalkTarget();
                break;

            case State.Walk:
            {
                Vector3 to = walkTarget - transform.position;
                to.y = 0f;
                if (to.magnitude < 0.5f || stateTime > 25f) { Rest(); break; }
                bool blocked = Steer(ref to);
                if (blocked && stateTime > 4f || stuckTime > 0.8f) { stuckTime = 0f; Rest(); break; }
                off = Face(to, turnSpeed * 0.4f);
                want = WalkSpeed * Mathf.Lerp(0.3f, 1f, Mathf.Clamp01(1f - off / 90f));
                mayTurnStep = true;
                break;
            }

            case State.Chase:
            {
                if (!target || (dist > loseRange && !provoked)) { Rest(); break; }
                if (dist <= fightRange) { SetState(State.Ready); break; }
                // Can't get up the bank (or round a wall): wait at the edge facing the player, then try again.
                if (stuckTime > 0.7f) { holdUntil = Time.time + Random.Range(1.5f, 2.5f); stuckTime = 0f; }
                if (Time.time < holdUntil) { off = Face(toPlayer, turnSpeed * 0.5f); break; }
                Vector3 to = toPlayer;
                Steer(ref to);
                off = Face(to, turnSpeed);
                if (dist <= fightRange) { SetState(State.Ready); break; }
                if (dist >= lungeRange.x && dist <= lungeRange.y && off < 15f && Time.time >= nextLunge
                    && Mathf.Abs(toPlayer.y) < 1.2f * Size && !WallAhead(dist - 1f))
                {
                    StartCombo(LungeOnly);
                    break;
                }
                // Brake in time instead of stopping dead.
                float room = Mathf.Max(0f, dist - stopDistance);
                want = Mathf.Min(chaseSpeed, Mathf.Sqrt(2f * braking * 0.7f * room) + 0.4f);
                want *= Mathf.Lerp(0.25f, 1f, Mathf.Clamp01(1f - off / 100f));
                mayTurnStep = true;
                break;
            }

            case State.Ready:
            {
                if (!target) { Rest(); break; }
                // Behind it, where the tail can reach: tail whip.
                float side = Vector3.SignedAngle(FlatForward, Flat(toPlayer), Vector3.up);
                if (Mathf.Abs(side) > TailAngle && dist <= tailReach && stateTime > 0.3f && Time.time >= nextAttack)
                {
                    StartCombo(side < 0f ? TailLOnly : TailROnly);
                    break;
                }
                off = Face(toPlayer, turnSpeed * 0.7f);
                mayTurnStep = true;
                if (dist > breakRange) { SetState(State.Chase); break; }
                if (off < 30f && stateTime > 0.3f && Time.time >= nextAttack) StartCombo(PickCombo());
                break;
            }

            case State.Attack:
            {
                ReadAttackPhase();
                int i = (int)Current;
                float hitAt = HitMoment[i];
                if (target && !IsTail && !hitDone && attackPhase < hitAt - 0.08f) Face(toPlayer, turnSpeed * 0.6f);

                // Step / leap into the attack, but never into the player or a wall.
                float from = hitAt - StepTime[i];
                if (attackStarted && attackPhase > from && attackPhase < hitAt && dist > stopDistance && !WallAhead(0.5f))
                {
                    float length = (Current == Strike.Lunge ? lungeDistance : StepDistance[i]) * Size;
                    float seconds = StepTime[i] * AttackSeconds();
                    float step = Mathf.Min(length / Mathf.Max(0.05f, seconds) * Time.deltaTime, dist - stopDistance);
                    transform.position += FlatForward * step;
                }
                if (IsTail)
                {
                    // The tail hurts at any moment of the swing, but only if it really touches the player.
                    if (attackStarted && !hitDone && attackPhase >= hitAt - 0.17f)
                    {
                        if (target && TailTouches()) { hitDone = true; HitPlayer(stats); }
                        else if (attackPhase >= hitAt + 0.15f) hitDone = true;
                    }
                }
                else if (attackStarted && !hitDone && attackPhase >= hitAt)
                {
                    hitDone = true;
                    if (target && CanHit(toPlayer)) HitPlayer(stats);
                }

                bool more = comboStep + 1 < combo.Length && target && dist <= breakRange
                            && Vector3.Angle(FlatForward, Flat(toPlayer)) < 80f;
                if (attackStarted && hitDone && more && attackPhase >= ComboAt) { comboStep++; BeginAttack(); }
                else if (attackStarted && attackPhase >= AttackEnd || stateTime > 4f) EndCombo(target && dist <= breakRange);
                break;
            }
        }
        Move(want);
        // Stuck: it wants to go but a wall or a ledge keeps stopping it.
        if ((state == State.Chase || state == State.Walk) && want > 0.3f && speed < want * 0.25f) stuckTime += Time.deltaTime;
        else if (want > 0.3f) stuckTime = Mathf.Max(0f, stuckTime - Time.deltaTime * 0.5f);
        Animate(off, mayTurnStep);
    }

    void SetState(State s)
    {
        state = s;
        stateTime = 0f;
        AnimalVoice.Hunting(this, s == State.Chase || s == State.Ready || s == State.Attack); // no idle growls while fighting
        if (!HasAnimator) return;
        animator.SetBool(CombatHash, s == State.Chase || s == State.Ready || s == State.Attack);
        if (s != State.Attack) animator.ResetTrigger(AttackHash);
        animator.SetBool(DeadHash, s == State.Dead);
    }

    bool HasAnimator => animator != null && animator.runtimeAnimatorController != null;

    void Rest()
    {
        waitFor = Random.Range(idleTime.x, idleTime.y);
        SetState(State.Idle);
    }

    void PickWalkTarget()
    {
        Vector2 r = Random.insideUnitCircle * wanderRadius;
        walkTarget = home + new Vector3(r.x, 0f, r.y);
        SetState(State.Walk);
    }

    // ------------------------------------------------------------------ attacking

    Strike[] PickCombo()
    {
        int i = Random.Range(0, Combos.Length);
        if (i == lastCombo) i = (i + 1) % Combos.Length;
        lastCombo = i;
        return Combos[i];
    }

    void StartCombo(Strike[] attacks)
    {
        combo = attacks;
        comboStep = 0;
        BeginAttack();
    }

    void BeginAttack()
    {
        AnimalVoice.Attack(this); // attack growl on every strike
        hitDone = false;
        attackStarted = false;
        attackPhase = 0f;
        if (Current == Strike.Lunge) { nextLunge = Time.time + lungeCooldown; speed = 0f; } // the leap carries it, no sliding
        SetState(State.Attack);
        if (!HasAnimator) return;
        animator.SetInteger(TypeHash, (int)Current);
        animator.SetTrigger(AttackHash);
    }

    void EndCombo(bool stay)
    {
        nextAttack = Time.time + Random.Range(comboPause.x, comboPause.y);
        SetState(stay ? State.Ready : State.Chase);
    }

    /// Where the attack animation is (0-1), read from the Animator.
    void ReadAttackPhase()
    {
        if (!HasAnimator) { attackStarted = true; attackPhase = Mathf.Clamp01(stateTime); return; }
        AnimatorStateInfo info = animator.IsInTransition(0) ? animator.GetNextAnimatorStateInfo(0) : animator.GetCurrentAnimatorStateInfo(0);
        if (!info.IsName(AttackStates[(int)Current]))
        {
            if (attackStarted) attackPhase = 1f; // already left the clip
            return;
        }
        float t = info.normalizedTime;
        if (!attackStarted && t > 0.4f) return;  // still the end of the previous one
        attackStarted = true;
        attackPhase = t;
    }

    float AttackSeconds()
    {
        AnimatorStateInfo info = animator.IsInTransition(0) ? animator.GetNextAnimatorStateInfo(0) : animator.GetCurrentAnimatorStateInfo(0);
        return Mathf.Max(0.1f, info.length);
    }

    /// Being hit makes it come for the player.
    void Provoke()
    {
        provokedUntil = Time.time + provokedTime;
        if (state == State.Idle || state == State.Walk) SetState(State.Chase);
    }

    bool CanHit(Vector3 to)
    {
        if (Mathf.Abs(to.y) > 2f * Size) return false;
        to.y = 0f;
        return to.magnitude <= biteReach && Vector3.Angle(FlatForward, to) <= HitAngle;
    }

    bool TailTouches()
    {
        if (tailBones == null)
        {
            var found = new System.Collections.Generic.List<Transform>();
            foreach (Transform t in GetComponentsInChildren<Transform>())
                if (t.name.Replace(' ', '_').StartsWith("bip_tail")) found.Add(t);
            tailBones = found.ToArray();
        }
        foreach (Transform t in tailBones)
        {
            Vector3 gap = player.position - t.position;
            if (Mathf.Abs(gap.y) < 2f * Size && Flat(gap).magnitude <= TailTouch * Size) return true;
        }
        return false;
    }

    void HitPlayer(SurvivalStats stats)
    {
        if (stats == null || stats.IsDead) return;
        float damage = IsTail ? tailDamage : Current == Strike.Lunge ? lungeDamage
                     : Current == Strike.Bite ? biteDamage : snapDamage;
        stats.Damage(Balance.Vary(damage));
        bool heavy = Current == Strike.Lunge || IsTail;
        Rigidbody rb = heavy && knockback > 0f ? player.GetComponentInParent<Rigidbody>() : null;
        if (rb == null || rb.isKinematic) return;
        Vector3 away = Flat(player.position - transform.position);
        if (away.sqrMagnitude < 0.0001f) away = FlatForward;
        rb.AddForce((away.normalized + Vector3.up * 0.25f) * knockback, ForceMode.VelocityChange);
    }

    // ------------------------------------------------------------------ movement

    static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

    Vector3 FlatForward => Flat(transform.forward).normalized;

    /// Turns smoothly towards dir. Returns how many degrees are left.
    float Face(Vector3 dir, float degreesPerSecond)
    {
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.0001f) return 0f;
        float now = transform.eulerAngles.y;
        float want = Quaternion.LookRotation(dir).eulerAngles.y;
        float next = Mathf.SmoothDampAngle(now, want, ref turnVelocity, 0.12f, degreesPerSecond);
        transform.rotation = Quaternion.Euler(0f, next, 0f);
        return Mathf.Abs(Mathf.DeltaAngle(next, want));
    }

    bool Obstacle(float distance, out RaycastHit wall)
    {
        return Physics.Raycast(transform.position + Vector3.up * 0.35f * Size, FlatForward, out wall,
                   1.5f * Size + Mathf.Max(0f, distance), groundMask, QueryTriggerInteraction.Ignore)
               && !wall.transform.IsChildOf(transform) && Vector3.Angle(wall.normal, Vector3.up) > 50f
               && (player == null || !wall.transform.IsChildOf(player.root));
    }

    bool WallAhead(float distance) => Obstacle(distance, out _);

    /// Slides the wanted direction along a wall ahead. True if blocked.
    bool Steer(ref Vector3 dir)
    {
        if (!Obstacle(0.5f + speed * 0.25f, out RaycastHit wall)) return false;
        Vector3 along = Vector3.ProjectOnPlane(dir, Flat(wall.normal).normalized);
        if (Flat(along).sqrMagnitude < 0.01f) along = Vector3.Cross(Vector3.up, wall.normal);
        dir = Flat(along).normalized + Flat(wall.normal).normalized * 0.4f;
        return true;
    }

    void Move(float targetSpeed)
    {
        speed = Mathf.MoveTowards(speed, targetSpeed, (targetSpeed > speed ? acceleration : braking) * Time.deltaTime);
        Vector3 pos = transform.position;
        if (speed > 0.001f)
        {
            float step = speed * Time.deltaTime;
            // Not through walls, and not into the player.
            if (WallAhead(0.05f) || LedgeAhead(pos + FlatForward * (step + 0.5f * Size))) { speed = 0f; step = 0f; }
            if (player != null && step > 0f)
            {
                Vector3 to = Flat(player.position - pos);
                if (to.magnitude < stopDistance && Vector3.Dot(to, FlatForward) > 0f) { speed = 0f; step = 0f; }
            }
            pos += FlatForward * step;
        }
        transform.position = GroundFollow(pos);
        TiltToGround();
    }

    void Animate(float off, bool mayTurnStep)
    {
        if (!HasAnimator) return;
        // Turning on the spot: step with the feet instead of sliding round.
        turning = mayTurnStep && off > (turning ? 8f : 30f);
        float s = speed / Size;
        if (turning) s = Mathf.Max(s, WalkClipSpeed);
        animator.SetFloat(SpeedHash, s, 0.06f, Time.deltaTime);
    }

    Vector3 GroundFollow(Vector3 pos)
    {
        float up = 1f * Size;
        float best = float.MaxValue;
        bool found = false;
        float y = pos.y;
        float maxUp = transform.position.y + MaxStepUp * Size;   // a ledge higher than this is a wall, not ground
        foreach (RaycastHit h in Physics.RaycastAll(pos + Vector3.up * up, Vector3.down, up + 3f, groundMask, QueryTriggerInteraction.Ignore))
        {
            if (h.transform.IsChildOf(transform)) continue;
            if (player != null && h.transform.IsChildOf(player.root)) continue;
            if (h.rigidbody != null && (!h.rigidbody.isKinematic || IsAnimal(h.transform))) continue; // never stand on another animal
            if (h.point.y > maxUp) continue;
            if (h.distance < best) { best = h.distance; y = h.point.y; found = true; }
        }
        if (found) { groundY = y; haveGround = true; }
        if (haveGround) pos.y = Mathf.Lerp(pos.y, groundY, 1f - Mathf.Exp(-12f * Time.deltaTime));
        return pos;
    }

    const float MaxStepUp = 0.5f;    // highest step it climbs in one go (x its size)

    /// The ground at this spot is too high to step up onto (a steep bank).
    bool LedgeAhead(Vector3 at)
    {
        float top = float.MinValue;
        foreach (RaycastHit h in Physics.RaycastAll(at + Vector3.up * 3f * Size, Vector3.down, 6f * Size, groundMask, QueryTriggerInteraction.Ignore))
        {
            if (h.transform.IsChildOf(transform) || player != null && h.transform.IsChildOf(player.root)) continue;
            if (h.rigidbody != null) continue;   // animals, loose things
            top = Mathf.Max(top, h.point.y);
        }
        return top > transform.position.y + MaxStepUp * Size;
    }

    /// Another creature (alive or a ragdoll). Two crocodiles side by side used to stand on each other and climb into the sky.
    static bool IsAnimal(Transform t) =>
        t.GetComponentInParent<AlligatorAI>() != null || t.GetComponentInParent<LeopardAI>() != null
        || t.GetComponentInParent<PreyAI>() != null || t.GetComponentInParent<SnakeAI>() != null
        || t.GetComponentInParent<OstrichAI>() != null || t.GetComponentInParent<CreatureRagdoll>() != null;

    /// It is long: tip the model to the slope under its front and back legs.
    void TiltToGround()
    {
        if (animator == null || animator.transform == transform) return;
        Vector3 half = FlatForward * 0.5f * Size;
        Vector3 f = transform.position + half, b = transform.position - half;
        float df = HeightAt(f), db = HeightAt(b);
        float want = Mathf.Clamp(Mathf.Atan2(db - df, Size) * Mathf.Rad2Deg, -30f, 30f);
        tilt = Mathf.Lerp(tilt, want, 1f - Mathf.Exp(-6f * Time.deltaTime));
        animator.transform.localRotation = Quaternion.Euler(tilt, 0f, 0f);
    }

    float HeightAt(Vector3 at)
    {
        float best = float.MaxValue, y = transform.position.y;
        foreach (RaycastHit h in Physics.RaycastAll(at + Vector3.up * Size, Vector3.down, Size + 2f, groundMask, QueryTriggerInteraction.Ignore))
        {
            if (h.transform.IsChildOf(transform) || player != null && h.transform.IsChildOf(player.root)) continue;
            if (h.rigidbody != null || h.distance >= best) continue;
            best = h.distance;
            y = h.point.y;
        }
        return y;
    }

    float FlatDistance(Vector3 p)
    {
        Vector3 d = p - transform.position;
        d.y = 0f;
        return d.magnitude;
    }

    // ------------------------------------------------------------------ damage

    [ContextMenu("Test: Hurt (makes it attack)")]
    void TestHurt() => TakeDamage(Mathf.Min(swingDamage, Mathf.Max(0.01f, health - 1f)));

    public void TakeDamage(float amount, Vector3 hitDirection)
    {
        if (state == State.Dead || amount <= 0f) return;
        health = Mathf.Max(0f, health - amount);
        lastHealth = health;
        onHurt?.Invoke();
        if (health <= 0f) { Die(hitDirection); return; }
        Provoke();
    }

    public void TakeDamage(float amount) => TakeDamage(amount, Vector3.zero);

    void Die(Vector3 push)
    {
        if (state == State.Dead) return;
        AnimalCarcass.OnAnimalDied(gameObject);
        health = 0f;
        turnVelocity = 0f;
        SetState(State.Dead);
        if (TryGetComponent(out CreatureRagdoll ragdoll) && ragdoll.Activate(transform.forward * speed, push))
        {
            onDeath?.Invoke();
            return;
        }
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
        Gizmos.DrawWireSphere(transform.position, fightRange);
        Gizmos.color = new Color(1f, 0.55f, 0f);
        Gizmos.DrawWireSphere(transform.position, aggroRange);
    }
}

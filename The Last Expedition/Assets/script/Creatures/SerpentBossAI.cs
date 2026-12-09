using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Boss: the golden serpent.
///   Hidden:  waits under the ground until the player comes within Wake Range.
///   Intro:   bursts out of the ground and roars. The boss health bar appears.
///   Fight:   bite, slam, tail sweep, venom spit, and a dive: it leaps underground and bursts out under the player.
///   Phase 2: at half health it roars, then attacks faster and more often.
///   Dead:    plays the death animation, then goes limp (SerpentRagdoll).
/// The attack animations all start and end in the fight stance, so they always blend cleanly.
/// A hit only hurts if the head / body / tail really touches the player at the right moment.
/// </summary>
[DisallowMultipleComponent]
public class SerpentBossAI : MonoBehaviour
{
    [Header("Health")]
    public string bossName = "Golden Serpent";
    [Min(1f)] public float maxHealth = 600f;
    public float health = 600f;
    public float swingDamage = 15f;
    public float stabDamage = 20f;
    public float thrownDamage = 10f;
    public float minThrownSpeed = 4f;

    [Header("Fight")]
    [Tooltip("The intro starts when the player comes this close.")]
    [Min(1f)] public float wakeRange = 16f;
    [Tooltip("It never goes further than this from where it was placed.")]
    [Min(1f)] public float arenaRadius = 30f;
    [Tooltip("Seconds between attacks (random between x and y).")]
    public Vector2 attackPause = new Vector2(1f, 2f);
    [Tooltip("Phase 2 starts at this share of its health.")]
    [Range(0f, 1f)] public float phase2At = 0.5f;
    [Min(1f)] public float phase2Speed = 1.2f;
    [Min(0.1f)] public float slitherSpeed = 3f;
    public float turnSpeed = 75f;
    [Tooltip("Seconds before it can dive again.")]
    [Min(0f)] public float diveCooldown = 14f;
    [Tooltip("Seconds it stays underground (random between x and y).")]
    public Vector2 undergroundTime = new Vector2(1f, 1.8f);

    [Header("Damage to the player")]
    public float biteDamage = 18f;
    public float slamDamage = 28f;
    public float tailDamage = 20f;
    public float diveDamage = 30f;
    public float emergeDamage = 25f;
    public float venomDamage = 10f;
    [Tooltip("Damage per second while standing in a venom pool.")]
    public float poolDamage = 6f;
    public float knockback = 6f;

    [Header("Animation blending")]
    [Tooltip("These clips blend in slowly, over the number of frames below. Every other clip keeps its short blend.")]
    public string[] longBlendClips = { "Bite", "CoilIdle", "CoilShow", "Death", "Dive", "HoleIdle", "Intro" };
    [Min(0f)] public float longBlendFrames = 23f;
    [Tooltip("Frames per second of the serpent's animations.")]
    [Min(1f)] public float clipFrameRate = 25f;

    [Header("Effects")]
    public Material dirtMaterial;
    public Material venomMaterial;
    public Material poolMaterial;

    public LayerMask groundMask = ~0;
    public UnityEvent onWake, onPhase2, onDeath;

    public enum State { Hidden, Intro, Idle, Slither, Attack, Underground, Emerge, Dead }
    public State CurrentState => state;
    public string CurrentMove => move;
    State state = State.Hidden;

    /// One attack: its clip, when it can hurt (0-1 of the clip), and what must touch the player.
    class Strike
    {
        public string clip;
        public float from, to, radius, minRange, maxRange;
        public int firstBone, lastBone; // 0 = head, 27 = tail tip
        public bool heavy;
    }
    static readonly Strike Bite = new Strike { clip = "Bite", from = 0.46f, to = 0.64f, radius = 1.05f, firstBone = 0, lastBone = 2, minRange = 0f, maxRange = 6.5f };
    static readonly Strike Slam = new Strike { clip = "Slam", from = 0.42f, to = 0.55f, radius = 1.0f, firstBone = 0, lastBone = 11, minRange = 4f, maxRange = 10.5f, heavy = true };
    static readonly Strike Tail = new Strike { clip = "TailSweep", from = 0.2f, to = 0.55f, radius = 0.95f, firstBone = 13, lastBone = 27, minRange = 0f, maxRange = 9f, heavy = true };
    static readonly Strike Spit = new Strike { clip = "Spit", minRange = 7f, maxRange = 26f };
    static readonly Strike Dive = new Strike { clip = "Dive", from = 0.45f, to = 0.75f, radius = 1.3f, firstBone = 0, lastBone = 6, minRange = 7f, maxRange = 20f, heavy = true };
    static readonly Strike[] AllStrikes = { Bite, Slam, Tail, Spit, Dive };
    static readonly float[] SpitMoments = { 20f / 64f, 31f / 64f, 42f / 64f };

    const float SlitherClipSpeed = 2.4f;   // speed the slither animation moves at (m/s, size 1)
    const float HeadAhead = 4.2f;          // how far the head is in front of the root in the fight stance
    const float DiveLanding = 11f;         // where the head enters the ground in the dive clip
    const float RagdollAt = 0.56f;         // the raised head starts to fall here in the death clip
    const float HoleAhead = 1f;            // where the body comes out of the ground in the emerge clip

    Animator animator;
    Transform player;
    Transform[] chain;                     // head, body 2..28
    readonly List<Collider> colliders = new List<Collider>();
    readonly List<Collider> playerColliders = new List<Collider>();
    SkinnedMeshRenderer skin;
    Strike strike;
    Vector3 home, deathPush;
    string move = "", lastClip = "";
    float stateTime, nextAttack, nextDive, nextFlinch, turnVelocity, advance, lastHealth, groundY, speed, undergroundFor;
    int spits;
    bool hitDone, phase2, roarPending, dirtDone;

    float Size => Mathf.Max(0.01f, transform.lossyScale.y);
    Vector3 Forward => Flat(transform.forward).normalized;
    static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

    void Awake()
    {
        animator = GetComponentInChildren<Animator>();
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        skin = GetComponentInChildren<SkinnedMeshRenderer>();
        skin.updateWhenOffscreen = true;
        var body = GetComponent<Rigidbody>();
        if (body == null) body = gameObject.AddComponent<Rigidbody>();
        body.isKinematic = true;
        body.useGravity = false;

        home = transform.position;
        groundY = home.y;
        health = Mathf.Clamp(health, 1f, maxHealth);
        lastHealth = health;
        chain = SerpentRagdoll.FindChain(transform);
        AddColliders();
        SetSolid(false, false);
        skin.enabled = false;
        animator.Play("Intro", 0, 0f);
        animator.speed = 0f;
    }

    void AddColliders()
    {
        for (int i = 0; i < chain.Length; i++)
        {
            var go = new GameObject("SerpentCollider");
            go.layer = gameObject.layer;
            go.transform.SetParent(chain[i], false);
            var s = go.AddComponent<SphereCollider>();
            s.radius = SerpentRagdoll.Radius(i) * Size / Mathf.Max(1e-4f, chain[i].lossyScale.x);
            colliders.Add(s);
        }
    }

    Transform FindPlayer()
    {
        if (player == null)
        {
            var p = FindAnyObjectByType<Cube_Player_Movement>();
            if (p != null)
            {
                player = p.transform;
                playerColliders.Clear();
                playerColliders.AddRange(player.root.GetComponentsInChildren<Collider>(true));
            }
        }
        return player;
    }

    SurvivalStats Stats => SurvivalStats.Instance;

    void Update()
    {
        stateTime += Time.deltaTime;
        Transform p = FindPlayer();
        bool target = p != null && (Stats == null || !Stats.IsDead);
        Vector3 to = target ? Flat(p.position - transform.position) : Forward;
        float dist = target ? to.magnitude / Size : float.MaxValue;

        if (health < lastHealth - 0.001f) Hurt();
        lastHealth = health;
        bool onGround = state == State.Idle || state == State.Slither || (state == State.Attack && strike != Dive);
        if (health <= 0f && onGround) { Die(); return; }

        switch (state)
        {
            case State.Hidden:
                if (target && dist <= wakeRange) Wake(to);
                break;

            case State.Intro:
                Burst(0.05f);
                if (ClipTime("Intro") >= 0.97f) { SetSolid(true, true); GoIdle(); }
                break;

            case State.Idle:
            case State.Slither:
                Fight(target, to, dist);
                break;

            case State.Attack:
                Attack(target, to, dist);
                break;

            case State.Underground:
                if (stateTime >= undergroundFor) StartEmerge(target);
                break;

            case State.Emerge:
                Emerge(target);
                break;

            case State.Dead:
                if (animator.enabled && ClipTime("Death") >= RagdollAt)
                    GetComponent<SerpentRagdoll>().Activate(deathPush);
                break;
        }
        if (state == State.Idle || state == State.Slither || state == State.Attack) StayOnGround();
    }

    void Play(string clip, float fade)
    {
        move = clip;
        animator.speed = phase2 && clip != "Death" && clip != "Roar" ? phase2Speed : 1f;
        if (System.Array.IndexOf(longBlendClips, clip) >= 0) fade = longBlendFrames / clipFrameRate;
        animator.CrossFadeInFixedTime(clip, fade, 0, 0f);
    }

    /// Where the given clip is (0-1), or 0 if it is not playing yet.
    float ClipTime(string clip)
    {
        AnimatorStateInfo info = animator.IsInTransition(0) ? animator.GetNextAnimatorStateInfo(0) : animator.GetCurrentAnimatorStateInfo(0);
        return info.IsName(clip) ? info.normalizedTime : 0f;
    }

    void Set(State s) { state = s; stateTime = 0f; }

    // ------------------------------------------------------------------ states

    void Wake(Vector3 to)
    {
        if (to.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(to);
        skin.enabled = true;
        dirtDone = false;
        Play("Intro", 0f);
        Set(State.Intro);
        onWake?.Invoke();
    }

    void GoIdle()
    {
        Vector2 pause = attackPause * (phase2 ? 0.6f : 1f);
        nextAttack = Time.time + Random.Range(pause.x, pause.y);
        Set(State.Idle);
        Play("Idle", 0.25f);
    }

    void Fight(bool target, Vector3 to, float dist)
    {
        if (roarPending)
        {
            roarPending = false;
            phase2 = true;
            onPhase2?.Invoke();
            StartStrike(null, "Roar");
            return;
        }
        if (!target)
        {
            speed = 0f;
            if (state == State.Slither) GoIdle();
            return;
        }

        float off = Face(to, turnSpeed);
        bool canMove = CanAdvance();
        if (state == State.Idle && dist > 7f && canMove) { Set(State.Slither); Play("Slither", 0.45f); }
        else if (state == State.Slither && (dist < 6f || !canMove) && stateTime > 0.5f) { Set(State.Idle); Play("Idle", 0.45f); }

        float want = state == State.Slither ? slitherSpeed * (phase2 ? phase2Speed : 1f) * Mathf.Lerp(0.4f, 1f, 1f - off / 90f) : 0f;
        speed = Mathf.MoveTowards(speed, want, 5f * Time.deltaTime);
        if (speed > 0.01f)
        {
            transform.position += Forward * (speed * Size * Time.deltaTime);
            if (state == State.Slither) animator.speed = Mathf.Max(0.4f, speed / SlitherClipSpeed);
        }
        if (Time.time >= nextAttack && stateTime > 0.3f) PickAttack(dist, off);
    }

    bool CanAdvance()
    {
        Vector3 next = transform.position + Forward;
        float now = Flat(transform.position - home).magnitude, then = Flat(next - home).magnitude;
        if (then > arenaRadius && then > now) return false;
        return !(Physics.Raycast(transform.position + Vector3.up * Size, Forward, out RaycastHit h, 6f * Size, groundMask, QueryTriggerInteraction.Ignore)
                 && !h.transform.IsChildOf(transform) && (player == null || !h.transform.IsChildOf(player.root))
                 && (h.rigidbody == null || h.rigidbody.isKinematic) && Vector3.Angle(h.normal, Vector3.up) > 50f);
    }

    void PickAttack(float dist, float off)
    {
        var options = new List<Strike>();
        if (dist <= Tail.maxRange && (off > 70f || dist < 5f || Random.value < 0.35f)) options.Add(Tail);
        if (off < 25f)
        {
            if (dist <= Bite.maxRange) options.Add(Bite);
            if (dist >= Slam.minRange && dist <= Slam.maxRange) options.Add(Slam);
            if (dist >= Spit.minRange && dist <= Spit.maxRange) options.Add(Spit);
            if (dist >= Dive.minRange && dist <= Dive.maxRange && Time.time >= nextDive) options.Add(Dive);
        }
        // Not the same move twice in a row if there is another choice.
        if (options.Exists(o => o.clip != lastClip)) options.RemoveAll(o => o.clip == lastClip);
        if (options.Count > 0) Begin(options[Random.Range(0, options.Count)], dist);
    }

    void Begin(Strike s, float dist)
    {
        StartStrike(s, s.clip);
        if (s == Bite) advance = Mathf.Clamp(dist - HeadAhead - 0.2f, -1f, 2.2f);
        if (s == Dive) { advance = Mathf.Clamp(dist - DiveLanding, -3f, 8f); nextDive = Time.time + diveCooldown; }
    }

    /// For tests: does one attack now. clip: Bite, Slam, TailSweep, Spit or Dive.
    public void ForceAttack(string clip)
    {
        if (state != State.Idle && state != State.Slither) return;
        foreach (Strike s in AllStrikes)
            if (s.clip == clip) { Begin(s, player != null ? Flat(player.position - transform.position).magnitude / Size : 8f); return; }
    }

    void StartStrike(Strike s, string clip)
    {
        strike = s;
        hitDone = false;
        dirtDone = false;
        spits = 0;
        advance = 0f;
        speed = 0f;
        lastClip = clip;
        Set(State.Attack);
        SetSolid(true, false);   // its moving body never shoves the player around; hits are checked by touch
        Play(clip, 0.15f);
    }

    void Attack(bool target, Vector3 to, float dist)
    {
        float t = ClipTime(move);
        if (strike == null) // roar or flinch
        {
            if (t >= 0.96f || stateTime > 6f) EndStrike();
            return;
        }

        bool aiming = strike == Spit ? t < 0.7f : strike == Dive ? t < 0.3f : t < strike.from - 0.1f;
        if (target && aiming && strike != Tail) Face(to, turnSpeed * 0.8f);

        // Carry the body so the head lands where the player was.
        float a0 = strike == Dive ? 0.3f : 0.15f, a1 = strike == Dive ? 0.58f : strike.from;
        if (advance != 0f && t > a0 && t < a1)
        {
            float seconds = (a1 - a0) * animator.GetCurrentAnimatorStateInfo(0).length;
            transform.position += Forward * (advance * Size / Mathf.Max(0.05f, seconds) * Time.deltaTime);
        }

        if (strike == Spit)
        {
            if (spits < SpitMoments.Length && t >= SpitMoments[spits]) { spits++; if (target) SpitVenom(); }
        }
        else if (target && !hitDone && t >= strike.from && t <= strike.to && Touches(strike.firstBone, strike.lastBone, strike.radius))
        {
            hitDone = true;
            HurtPlayer(strike == Bite ? biteDamage : strike == Slam ? slamDamage : strike == Tail ? tailDamage : diveDamage, strike.heavy);
        }

        if (strike == Slam && !dirtDone && t >= 0.49f) { dirtDone = true; Dirt(chain[0].position, 30); Dirt(chain[5].position, 20); }
        if (strike == Dive)
        {
            if (!dirtDone && t > 0.4f && chain[0].position.y < transform.position.y + 0.3f)
            {
                dirtDone = true;
                Dirt(chain[0].position, 70);
                SetSolid(false, false);
            }
            if (t >= 0.97f || stateTime > 8f) GoUnderground();
            return;
        }
        if (t >= 0.96f || stateTime > 8f) EndStrike();
    }

    void EndStrike()
    {
        GoIdle();
        SetSolid(true, true);
    }

    void GoUnderground()
    {
        skin.enabled = false;
        SetSolid(false, false);
        undergroundFor = Random.Range(undergroundTime.x, undergroundTime.y);
        move = "Underground";
        Set(State.Underground);
    }

    void StartEmerge(bool target)
    {
        Vector3 spot = target ? player.position : home;
        Vector3 fromHome = Flat(spot - home);
        if (fromHome.magnitude > arenaRadius) spot = home + fromHome.normalized * arenaRadius;
        Vector3 dir = Flat(spot - transform.position);
        if (dir.sqrMagnitude < 0.01f) dir = Forward;
        dir.Normalize();
        Vector3 root = spot - dir * (HoleAhead * Size);
        if (GroundAt(new Vector3(root.x, Mathf.Max(groundY, spot.y), root.z), out float y)) groundY = y;
        root.y = groundY;
        transform.SetPositionAndRotation(root, Quaternion.LookRotation(dir));
        hitDone = false;
        dirtDone = false;
        move = "Emerge";
        Dirt(Hole, 25);      // the ground shakes first, so the player can get away
        Set(State.Emerge);
    }

    Vector3 Hole => transform.position + Forward * (HoleAhead * Size);

    void Emerge(bool target)
    {
        const float warning = 0.8f;
        if (!skin.enabled)
        {
            if (Time.frameCount % 6 == 0) Dirt(Hole, 4);
            if (stateTime < warning) return;
            skin.enabled = true;
            animator.speed = phase2 ? phase2Speed : 1f;
            animator.Play("Emerge", 0, 0f);
            return;
        }
        Burst(0.03f);
        float t = ClipTime("Emerge");
        if (target && !hitDone && t > 0.04f && t < 0.3f && Flat(player.position - Hole).magnitude < 2f * Size
            && player.position.y - transform.position.y < 4f * Size)
        {
            hitDone = true;
            HurtPlayer(emergeDamage, true);
        }
        if (t >= 0.97f) EndStrike();
    }

    void Burst(float at)
    {
        if (dirtDone || ClipTime(move) < at) return;
        dirtDone = true;
        Dirt(Hole, 90);
    }

    // ------------------------------------------------------------------ hitting the player

    /// Is one of these body parts touching the player?
    bool Touches(int first, int last, float radius)
    {
        Vector3 feet = player.position;
        for (int i = first; i <= last && i < chain.Length; i++)
        {
            Vector3 b = chain[i].position;
            float y = Mathf.Clamp(b.y, feet.y, feet.y + 1.7f);
            // The thin end of the tail can be jumped over.
            float r = i > 12 ? Mathf.Lerp(radius, radius * 0.55f, (i - 12) / 15f) : radius;
            if ((b - new Vector3(feet.x, y, feet.z)).sqrMagnitude <= r * r * Size * Size) return true;
        }
        return false;
    }

    void HurtPlayer(float damage, bool heavy)
    {
        if (Stats == null || Stats.IsDead) return;
        Stats.Damage(damage);
        Rigidbody rb = knockback > 0f ? player.GetComponentInParent<Rigidbody>() : null;
        if (rb == null || rb.isKinematic) return;
        Vector3 away = Flat(player.position - transform.position);
        if (away.sqrMagnitude < 0.01f) away = Forward;
        rb.AddForce((away.normalized + Vector3.up * 0.35f) * (heavy ? knockback : knockback * 0.5f), ForceMode.VelocityChange);
    }

    void SpitVenom()
    {
        Vector3 mouth = chain[0].position + Forward * (1.2f * Size);
        Vector3 aim = player.position + Vector3.up * 0.4f;
        float flight = Mathf.Clamp(Vector3.Distance(mouth, aim) / 16f, 0.4f, 1.6f);
        var rb = player.GetComponentInParent<Rigidbody>();
        if (rb != null) aim += Flat(rb.linearVelocity) * (flight * 0.6f);
        SerpentVenom.Throw(mouth, aim, flight, this);
    }

    // ------------------------------------------------------------------ movement

    /// Turns smoothly towards dir. Returns how many degrees are left.
    float Face(Vector3 dir, float degreesPerSecond)
    {
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.0001f) return 0f;
        float now = transform.eulerAngles.y;
        float want = Quaternion.LookRotation(dir).eulerAngles.y;
        float next = Mathf.SmoothDampAngle(now, want, ref turnVelocity, 0.2f, degreesPerSecond);
        transform.rotation = Quaternion.Euler(0f, next, 0f);
        return Mathf.Abs(Mathf.DeltaAngle(next, want));
    }

    bool GroundAt(Vector3 at, out float y)
    {
        float best = float.MaxValue;
        y = at.y;
        foreach (RaycastHit h in Physics.RaycastAll(at + Vector3.up * 2f, Vector3.down, 8f, groundMask, QueryTriggerInteraction.Ignore))
        {
            if (h.transform.IsChildOf(transform) || player != null && h.transform.IsChildOf(player.root)) continue;
            if (h.rigidbody != null) continue; // loose things and other animals
            if (h.distance < best) { best = h.distance; y = h.point.y; }
        }
        return best < float.MaxValue;
    }

    void StayOnGround()
    {
        if (GroundAt(transform.position, out float y)) groundY = y;
        Vector3 pos = transform.position;
        pos.y = Mathf.Lerp(pos.y, groundY, 1f - Mathf.Exp(-8f * Time.deltaTime));
        transform.position = pos;
    }

    /// hittable: weapons can hit it. blocks: the player cannot walk through it.
    void SetSolid(bool hittable, bool blocks)
    {
        foreach (Collider c in colliders)
        {
            if (c == null) continue;
            c.enabled = hittable;
            if (!hittable) continue;
            foreach (Collider pc in playerColliders)
                if (pc != null && pc.enabled && pc.gameObject.activeInHierarchy) Physics.IgnoreCollision(c, pc, !blocks);
        }
    }

    // ------------------------------------------------------------------ being hit

    [ContextMenu("Test: Hurt")]
    void TestHurt() => TakeDamage(swingDamage, Vector3.zero);

    public void TakeDamage(float amount) => TakeDamage(amount, Vector3.zero);

    public void TakeDamage(float amount, Vector3 direction)
    {
        if (state == State.Dead || state == State.Hidden || state == State.Intro || state == State.Underground || amount <= 0f) return;
        health = Mathf.Max(0f, health - amount);
        deathPush = direction;
        Hurt();
        lastHealth = health;
    }

    void Hurt()
    {
        if (state == State.Dead || health <= 0f) return;
        if (!phase2 && health <= maxHealth * phase2At) roarPending = true;
        // Flinches now and then, but an attack is never cancelled by a hit.
        if (state == State.Idle && !roarPending && Time.time >= nextFlinch)
        {
            nextFlinch = Time.time + 4f;
            string last = lastClip;
            StartStrike(null, "Hit");
            lastClip = last;
        }
    }

    void Die()
    {
        health = 0f;
        speed = 0f;
        Set(State.Dead);
        SetSolid(false, false);
        Play("Death", 0.3f);
        onDeath?.Invoke();
    }

    void OnAxeHit(RaycastHit hit) => TakeDamage(ItemDurability.Damage(swingDamage), HitDir(hit));
    void OnSpearHit(RaycastHit hit) => TakeDamage(ItemDurability.Damage(stabDamage), HitDir(hit));

    Vector3 HitDir(RaycastHit hit)
    {
        Vector3 d = Flat(hit.point - (player != null ? player.position : hit.point + hit.normal));
        return d.sqrMagnitude > 1e-6f ? d.normalized : -hit.normal;
    }

    void OnCollisionEnter(Collision c)
    {
        if (c.rigidbody == null || c.rigidbody.isKinematic) return;
        if (c.collider.GetComponentInParent<Cube_Player_Movement>() != null) return;
        if (c.relativeVelocity.magnitude < minThrownSpeed) return;
        TakeDamage(ItemDurability.Thrown(c, thrownDamage), -c.relativeVelocity.normalized);
    }

    // ------------------------------------------------------------------ effects

    ParticleSystem dirt;

    void Dirt(Vector3 at, int count)
    {
        at.y = groundY + 0.05f;
        if (dirt == null)
        {
            var go = new GameObject("SerpentDirt");
            dirt = go.AddComponent<ParticleSystem>();
            dirt.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = dirt.main;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.4f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2f, 7f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.35f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.25f, 0.18f, 0.11f), new Color(0.42f, 0.33f, 0.22f));
            main.gravityModifier = 1.4f;
            main.maxParticles = 400;
            var em = dirt.emission;
            em.enabled = false;
            var shape = dirt.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 35f;
            shape.radius = 0.8f * Size;
            shape.rotation = new Vector3(-90f, 0f, 0f);
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Mesh;
            r.mesh = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");
            if (dirtMaterial != null) r.sharedMaterial = dirtMaterial;
        }
        dirt.transform.position = at;
        dirt.Emit(count);
    }

    void OnDestroy() { if (dirt != null) Destroy(dirt.gameObject); }

    // ------------------------------------------------------------------ health bar

    float shown = 1f;
    GUIStyle nameStyle;

    void OnGUI()
    {
        if (MenuHud.CinematicHidden || state == State.Hidden || (state == State.Dead && stateTime > 4f) || Event.current.type != EventType.Repaint) return;
        shown = Mathf.MoveTowards(shown, health / maxHealth, Time.unscaledDeltaTime * 0.6f);
        float w = Mathf.Min(720f, Screen.width * 0.6f), h = 16f, x = (Screen.width - w) * 0.5f, y = 54f;
        nameStyle ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 22, fontStyle = FontStyle.Bold };
        Color old = GUI.color;
        GUI.color = new Color(1f, 0.85f, 0.45f);
        GUI.Label(new Rect(x, y - 34f, w, 32f), bossName, nameStyle);
        GUI.color = new Color(0f, 0f, 0f, 0.75f);
        GUI.DrawTexture(new Rect(x - 3f, y - 3f, w + 6f, h + 6f), Texture2D.whiteTexture);
        GUI.color = new Color(0.95f, 0.75f, 0.3f);
        GUI.DrawTexture(new Rect(x, y, w * shown, h), Texture2D.whiteTexture);
        GUI.color = new Color(0.75f, 0.08f, 0.06f);
        GUI.DrawTexture(new Rect(x, y, w * Mathf.Clamp01(health / maxHealth), h), Texture2D.whiteTexture);
        GUI.color = old;
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, wakeRange * Size);
        Gizmos.color = new Color(1f, 0.6f, 0f);
        Gizmos.DrawWireSphere(Application.isPlaying ? home : transform.position, arenaRadius);
    }
}

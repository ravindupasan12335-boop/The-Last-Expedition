using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Stone wall full of small holes that shoots arrows out of its front (the blue Z arrow) when a pressure plate
/// it is linked to is stepped on. It never fires by itself. Every arrow that hits the player takes 1% of their
/// max health (Damage Percent). Arrows that miss stick into whatever they hit for a while.
/// The pivot is the bottom centre of the wall. The wall is generated from the settings (not saved).
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer), typeof(BoxCollider))]
public class TempleArrowWall : MonoBehaviour
{
    [Header("Wall")]
    [Min(0.3f)] public float width = 3f;
    [Min(0.3f)] public float height = 2.4f;
    [Min(0.1f)] public float thickness = 0.4f;
    [Tooltip("Metres covered by one repeat of the wall texture.")]
    [Min(0.1f)] public float textureSize = 1.5f;

    [Header("Holes")]
    [Min(1)] public int rows = 3;
    [Min(1)] public int columns = 9;
    [Tooltip("Size of each hole (metres). Keep it small, they're arrow slits.")]
    [Range(0.02f, 0.2f)] public float holeSize = 0.05f;
    [Tooltip("How deep the holes go into the wall (metres).")]
    [Min(0.02f)] public float holeDepth = 0.15f;
    [Tooltip("Height of the lowest row of holes (metres above the wall's bottom).")]
    [Min(0f)] public float lowestRow = 0.5f;
    [Tooltip("Height of the highest row of holes.")]
    [Min(0f)] public float highestRow = 1.7f;
    [Tooltip("Gap between the outer holes and the wall's sides (metres).")]
    [Min(0f)] public float sideMargin = 0.3f;
    [Tooltip("Every other row shifted half a step (brick pattern).")]
    public bool staggered = true;
    [Tooltip("Share of holes left out at random, so it looks less like a grid.")]
    [Range(0f, 0.9f)] public float missingHoles = 0.1f;
    [Tooltip("Change to reshuffle which holes are left out.")]
    public int seed = 1;

    [Header("Firing (only when a linked pressure plate is pressed)")]
    [Tooltip("Pause between stepping on the plate and the first arrows (seconds).")]
    [Min(0f)] public float fireDelay = 0.3f;
    [Tooltip("How many volleys each press fires.")]
    [Min(1)] public int volleys = 3;
    [Tooltip("Seconds between volleys.")]
    [Min(0.05f)] public float timeBetweenVolleys = 0.35f;
    [Tooltip("Share of the holes that shoot in each volley (picked at random).")]
    [Range(0.05f, 1f)] public float holesPerVolley = 0.6f;
    [Tooltip("Random extra delay per arrow, so a volley ripples instead of firing in one go (seconds).")]
    [Min(0f)] public float randomDelayPerArrow = 0.12f;
    [Tooltip("Seconds after the last volley before the plate can set it off again.")]
    [Min(0f)] public float cooldown = 1.5f;
    [Tooltip("Keep firing volleys for as long as something stands on the plate.")]
    public bool keepFiringWhilePressed = false;

    [Header("Arrows")]
    [Tooltip("Arrow speed (metres per second).")]
    [Min(1f)] public float arrowSpeed = 20f;
    [Tooltip("Random spread of the arrows (degrees).")]
    [Range(0f, 15f)] public float spread = 1.5f;
    [Tooltip("How much the arrows drop over distance (0 = dead straight).")]
    [Range(0f, 2f)] public float arrowGravity = 0.15f;
    [Tooltip("Arrows vanish after flying this far (metres).")]
    [Min(1f)] public float maxRange = 35f;
    [Tooltip("Arrow size (1 = about 60 cm long).")]
    [Range(0.3f, 3f)] public float arrowSize = 1f;
    [Tooltip("Arrows that miss stick into walls / floor.")]
    public bool stickIntoSurfaces = true;
    [Tooltip("Seconds a stuck arrow stays before it disappears.")]
    [Min(0f)] public float stickTime = 8f;

    [Header("Damage")]
    [Tooltip("Share of the player's MAX health taken by each arrow (%).")]
    [Range(0f, 100f)] public float damagePercent = 1f;
    [Tooltip("Small shove per arrow hit (metres per second, 0 = none).")]
    [Min(0f)] public float knockback = 0f;

    [Header("Sound (optional)")]
    [Tooltip("Plays at the wall when the plate sets it off (click / grinding mechanism).")]
    public AudioClip mechanismSound;
    [Tooltip("One plays at random for every volley (twang / whoosh).")]
    public AudioClip[] volleySounds;
    [Tooltip("One plays at random when an arrow hits the player.")]
    public AudioClip[] hitPlayerSounds;
    [Tooltip("One plays at random when an arrow sticks into something (thunk).")]
    public AudioClip[] hitSurfaceSounds;
    [Range(0f, 1f)] public float volume = 1f;
    [Min(1f)] public float soundRange = 30f;

    [Header("Materials (filled in by the setup tool)")]
    public Material wallMaterial;
    public Material holeMaterial;
    public Material arrowShaftMaterial;
    public Material arrowHeadMaterial;
    public Material arrowFeatherMaterial;

    // ---------------------------------------------------------------- state

    struct Shot { public float time; public int hole; }   // hole -1 = volley sound
    class Flying { public Transform t; public Vector3 v; public float travelled; }
    class Stuck { public Transform t; public float until; }

    readonly List<Shot> pending = new List<Shot>();
    readonly List<Flying> flying = new List<Flying>();
    readonly List<Stuck> stuck = new List<Stuck>();
    readonly Stack<Transform> pool = new Stack<Transform>();
    List<Vector2> holes;
    Collider[] ownColliders;
    Transform arrowRoot;
    Mesh mesh;
    float readyAt;
    bool held;
    bool dirty = true;

    public IReadOnlyList<Vector2> Holes { get { if (holes == null) holes = LayOutHoles(); return holes; } }
    float Front => thickness * 0.5f;

    // ---------------------------------------------------------------- pressure plate API

    /// <summary>Set off the trap (called by a pressure plate). Ignored while cooling down.</summary>
    public void Activate()
    {
        if (!Application.isPlaying || Time.time < readyAt) return;
        Play(mechanismSound, transform.TransformPoint(0f, height * 0.5f, Front), volume);
        Schedule(Time.time + fireDelay);
    }

    /// <summary>Tells the wall whether something is standing on its plate (for Keep Firing While Pressed).</summary>
    public void SetHeld(bool isHeld) => held = isHeld;

    // ---------------------------------------------------------------- lifecycle

    void OnValidate() { dirty = true; holes = null; }

    void OnEnable()
    {
        dirty = true;
        holes = null;
        ownColliders = GetComponentsInChildren<Collider>(true);
    }

    void OnDisable()
    {
        pending.Clear(); flying.Clear(); stuck.Clear(); pool.Clear();
        if (arrowRoot != null) { if (Application.isPlaying) Destroy(arrowRoot.gameObject); else DestroyImmediate(arrowRoot.gameObject); }
    }

    void Update()
    {
        var mf = GetComponent<MeshFilter>();
        if (dirty || mf.sharedMesh == null || mf.sharedMesh != mesh) { dirty = false; Rebuild(); }
        if (!Application.isPlaying) return;

        float now = Time.time;
        for (int i = pending.Count - 1; i >= 0; i--)
        {
            if (pending[i].time > now) continue;
            int h = pending[i].hole;
            pending.RemoveAt(i);
            if (h < 0) Play(Pick(volleySounds), transform.TransformPoint(0f, (lowestRow + highestRow) * 0.5f, Front), volume);
            else Shoot(h);
        }
        if (held && keepFiringWhilePressed && pending.Count == 0 && now >= readyAt - cooldown) Schedule(now + timeBetweenVolleys);

        MoveArrows(Time.deltaTime);
        for (int i = stuck.Count - 1; i >= 0; i--)
        {
            if (stuck[i].t == null) { stuck.RemoveAt(i); continue; }
            if (now >= stuck[i].until) { Recycle(stuck[i].t); stuck.RemoveAt(i); }
        }
    }

    // ---------------------------------------------------------------- firing

    void Schedule(float start)
    {
        var hs = Holes;
        if (hs.Count == 0) return;
        float end = start;
        for (int v = 0; v < volleys; v++)
        {
            float t0 = start + v * timeBetweenVolleys;
            pending.Add(new Shot { time = t0, hole = -1 });
            int count = Mathf.Max(1, Mathf.RoundToInt(hs.Count * holesPerVolley));
            foreach (int h in RandomHoles(hs.Count, count))
            {
                float t = t0 + Random.value * randomDelayPerArrow;
                pending.Add(new Shot { time = t, hole = h });
                end = Mathf.Max(end, t);
            }
        }
        readyAt = end + cooldown;
    }

    static IEnumerable<int> RandomHoles(int total, int count)
    {
        var all = new List<int>(total);
        for (int i = 0; i < total; i++) all.Add(i);
        for (int i = 0; i < count && i < total; i++)
        {
            int j = Random.Range(i, total);
            (all[i], all[j]) = (all[j], all[i]);
            yield return all[i];
        }
    }

    void Shoot(int hole)
    {
        if (hole >= Holes.Count) return;
        Vector2 h = Holes[hole];
        Vector3 start = transform.TransformPoint(new Vector3(h.x, h.y, Front - 0.02f));
        Quaternion aim = transform.rotation * Quaternion.Euler(Random.Range(-spread, spread), Random.Range(-spread, spread), 0f);
        Transform a = GetArrow();
        a.SetParent(arrowRoot, false);
        a.SetPositionAndRotation(start, aim);
        a.localScale = Vector3.one * arrowSize;
        a.gameObject.SetActive(true);
        flying.Add(new Flying { t = a, v = aim * Vector3.forward * arrowSpeed });
    }

    void MoveArrows(float dt)
    {
        for (int i = flying.Count - 1; i >= 0; i--)
        {
            var f = flying[i];
            if (f.t == null) { flying.RemoveAt(i); continue; }
            Vector3 p = f.t.position;
            Vector3 v1 = f.v + Physics.gravity * arrowGravity * dt;
            Vector3 step = (f.v + v1) * 0.5f * dt;
            f.v = v1;
            float dist = step.magnitude;
            if (dist < 1e-6f) continue;
            Vector3 dir = step / dist;

            if (Cast(p, dir, dist, out RaycastHit hit))
            {
                flying.RemoveAt(i);
                Hit(f, hit, dir);
                continue;
            }
            f.t.SetPositionAndRotation(p + step, Quaternion.LookRotation(f.v));
            f.travelled += dist;
            if (f.travelled > maxRange) { flying.RemoveAt(i); Recycle(f.t); }
        }
    }

    bool Cast(Vector3 from, Vector3 dir, float dist, out RaycastHit best)
    {
        best = default;
        float bestDist = float.MaxValue;
        var hits = Physics.SphereCastAll(from, 0.012f * arrowSize, dir, dist, ~0, QueryTriggerInteraction.Ignore);
        foreach (var h in hits)
        {
            if (h.distance >= bestDist || IsOwn(h.collider)) continue;
            if (h.distance <= 0f && h.point == Vector3.zero) continue;   // was already overlapping at the start
            best = h; bestDist = h.distance;
        }
        return bestDist < float.MaxValue;
    }

    void Hit(Flying f, RaycastHit hit, Vector3 dir)
    {
        var player = hit.collider.GetComponentInParent<Cube_Player_Movement>();
        if (player != null)
        {
            var stats = TempleTrapHit.StatsOf(player);
            if (stats != null && !stats.IsDead)
            {
                stats.Damage(stats.maxHealth * damagePercent / 100f);
                if (knockback > 0f) player.ApplyKnockback(new Vector3(dir.x, 0f, dir.z).normalized * knockback, 0f, 0.2f);
            }
            Play(Pick(hitPlayerSounds), hit.point, volume);
            Recycle(f.t);
            return;
        }

        Play(Pick(hitSurfaceSounds), hit.point, volume);
        if (!stickIntoSurfaces || stickTime <= 0f) { Recycle(f.t); return; }
        f.t.SetPositionAndRotation(hit.point + dir * 0.05f * arrowSize, Quaternion.LookRotation(dir));   // tip sunk in a bit
        if (hit.rigidbody != null) f.t.SetParent(hit.rigidbody.transform, true);                        // ride along on moving things
        stuck.Add(new Stuck { t = f.t, until = Time.time + stickTime });
    }

    bool IsOwn(Collider c)
    {
        if (ownColliders == null) return false;
        foreach (var o in ownColliders) if (o == c) return true;
        return false;
    }

    Transform GetArrow()
    {
        if (arrowRoot == null)
        {
            arrowRoot = new GameObject("Arrows (" + name + ")").transform;   // scene root, so arrows don't follow the wall
            pool.Clear();
        }
        while (pool.Count > 0)
        {
            var t = pool.Pop();
            if (t != null) return t;
        }
        var go = new GameObject("Arrow");
        go.AddComponent<MeshFilter>().sharedMesh = TempleTrapMeshes.Arrow();
        go.AddComponent<MeshRenderer>().sharedMaterials = new[] { arrowShaftMaterial, arrowHeadMaterial, arrowFeatherMaterial };
        ProjectileTrailFX.Attach(go.transform, 0.8f * arrowSize); // faint air trail while it flies
        go.SetActive(false);
        return go.transform;
    }

    void Recycle(Transform t)
    {
        if (t == null) return;
        t.gameObject.SetActive(false);
        if (arrowRoot != null) t.SetParent(arrowRoot, false);
        pool.Push(t);
    }

    static AudioClip Pick(AudioClip[] clips) => clips != null && clips.Length > 0 ? clips[Random.Range(0, clips.Length)] : null;

    void Play(AudioClip clip, Vector3 at, float vol)
    {
        if (clip == null) return;
        var go = new GameObject("Arrow Trap Sound");
        go.transform.position = at;
        var s = go.AddComponent<AudioSource>();
        s.clip = clip; s.volume = vol; s.spatialBlend = 1f; s.maxDistance = soundRange; s.rolloffMode = AudioRolloffMode.Linear;
        s.Play();
        Destroy(go, clip.length + 0.1f);
    }

    // ---------------------------------------------------------------- the wall

    List<Vector2> LayOutHoles()
    {
        var list = new List<Vector2>();
        var rng = new System.Random(seed);
        float x0 = -width * 0.5f + sideMargin, x1 = width * 0.5f - sideMargin;
        float y0 = Mathf.Clamp(lowestRow, holeSize, height - holeSize), y1 = Mathf.Clamp(highestRow, y0, height - holeSize);
        for (int r = 0; r < rows; r++)
        {
            float y = rows == 1 ? (y0 + y1) * 0.5f : Mathf.Lerp(y0, y1, r / (float)(rows - 1));
            bool shifted = staggered && r % 2 == 1 && columns > 1;
            int cols = shifted ? columns - 1 : columns;
            for (int c = 0; c < cols; c++)
            {
                float k = shifted ? c + 0.5f : c;
                float x = columns == 1 ? 0f : Mathf.Lerp(x0, x1, k / (columns - 1));
                if (rng.NextDouble() < missingHoles) continue;
                list.Add(new Vector2(x, y));
            }
        }
        return list;
    }

    [ContextMenu("Rebuild")]
    public void Rebuild()
    {
        holes = LayOutHoles();
        float w2 = width * 0.5f, t2 = thickness * 0.5f, s2 = holeSize * 0.5f, depth = Mathf.Min(holeDepth, thickness - 0.02f);
        var b = new TempleTrapMeshes.Builder(2) { uvScale = 1f / textureSize };

        // front face, cut around the holes
        var xs = new List<float> { -w2, w2 };
        var ys = new List<float> { 0f, height };
        foreach (var h in holes) { xs.Add(h.x - s2); xs.Add(h.x + s2); ys.Add(h.y - s2); ys.Add(h.y + s2); }
        xs = Unique(xs, -w2, w2); ys = Unique(ys, 0f, height);
        for (int i = 0; i + 1 < xs.Count; i++)
            for (int j = 0; j + 1 < ys.Count; j++)
            {
                float cx = (xs[i] + xs[i + 1]) * 0.5f, cy = (ys[j] + ys[j + 1]) * 0.5f;
                if (InHole(cx, cy, s2)) continue;
                b.Quad(0, new Vector3(xs[i], ys[j], t2), new Vector3(xs[i + 1], ys[j], t2),
                          new Vector3(xs[i + 1], ys[j + 1], t2), new Vector3(xs[i], ys[j + 1], t2), Vector3.forward);
            }

        // the holes: dark tunnels into the stone
        foreach (var h in holes)
        {
            float l = h.x - s2, r = h.x + s2, d = h.y - s2, u = h.y + s2, zb = t2 - depth;
            b.Quad(1, new Vector3(l, d, t2), new Vector3(l, u, t2), new Vector3(l, u, zb), new Vector3(l, d, zb), Vector3.right);
            b.Quad(1, new Vector3(r, d, t2), new Vector3(r, u, t2), new Vector3(r, u, zb), new Vector3(r, d, zb), Vector3.left);
            b.Quad(1, new Vector3(l, d, t2), new Vector3(r, d, t2), new Vector3(r, d, zb), new Vector3(l, d, zb), Vector3.up);
            b.Quad(1, new Vector3(l, u, t2), new Vector3(r, u, t2), new Vector3(r, u, zb), new Vector3(l, u, zb), Vector3.down);
            b.Quad(1, new Vector3(l, d, zb), new Vector3(r, d, zb), new Vector3(r, u, zb), new Vector3(l, u, zb), Vector3.forward);
        }

        // back, sides, top, bottom
        b.Quad(0, new Vector3(-w2, 0, -t2), new Vector3(w2, 0, -t2), new Vector3(w2, height, -t2), new Vector3(-w2, height, -t2), Vector3.back);
        b.Quad(0, new Vector3(-w2, 0, -t2), new Vector3(-w2, 0, t2), new Vector3(-w2, height, t2), new Vector3(-w2, height, -t2), Vector3.left);
        b.Quad(0, new Vector3(w2, 0, -t2), new Vector3(w2, 0, t2), new Vector3(w2, height, t2), new Vector3(w2, height, -t2), Vector3.right);
        b.Quad(0, new Vector3(-w2, height, -t2), new Vector3(w2, height, -t2), new Vector3(w2, height, t2), new Vector3(-w2, height, t2), Vector3.up);
        b.Quad(0, new Vector3(-w2, 0, -t2), new Vector3(w2, 0, -t2), new Vector3(w2, 0, t2), new Vector3(-w2, 0, t2), Vector3.down);

        mesh = b.ToMesh("Temple Arrow Wall", mesh);
        GetComponent<MeshFilter>().sharedMesh = mesh;
        GetComponent<MeshRenderer>().sharedMaterials = new[] { wallMaterial, holeMaterial != null ? holeMaterial : wallMaterial };
        var box = GetComponent<BoxCollider>();
        box.center = new Vector3(0f, height * 0.5f, 0f);
        box.size = new Vector3(width, height, thickness);
        ownColliders = GetComponentsInChildren<Collider>(true);
    }

    bool InHole(float x, float y, float s2)
    {
        foreach (var h in holes)
            if (x > h.x - s2 && x < h.x + s2 && y > h.y - s2 && y < h.y + s2) return true;
        return false;
    }

    static List<float> Unique(List<float> v, float min, float max)
    {
        v.Sort();
        var o = new List<float>();
        foreach (float f in v)
        {
            float c = Mathf.Clamp(f, min, max);
            if (o.Count == 0 || c - o[o.Count - 1] > 1e-4f) o.Add(c);
        }
        return o;
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.85f, 0.2f, 0.8f);
        foreach (var h in Holes)
        {
            Vector3 p = transform.TransformPoint(new Vector3(h.x, h.y, Front));
            Gizmos.DrawLine(p, p + transform.forward * 1.5f);
        }
    }
}

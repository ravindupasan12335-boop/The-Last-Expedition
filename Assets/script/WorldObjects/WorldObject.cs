using System.Collections;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// MAIN BRANCH for every object you place or paint in the world (rocks, trees, bushes, crates...).
/// Holds what all of them share:
///   - a name/description
///   - getting hit (axe swing, a thrown rock...) and breaking after N hits
///   - spawning pieces / effects / sounds when hit or broken
///   - how the Object Painter tool places it (scale, rotation, spacing)
///
/// Don't put this on objects directly: use a branch like RockObject or TreeObject,
/// or make your own: "public class BushObject : WorldObject { ... }".
/// </summary>
public abstract class WorldObject : MonoBehaviour
{
    /// <summary>What a hit came from (for Damaged By). Callers set it right before calling Hit.</summary>
    [System.Flags]
    public enum HitSource { None = 0, Swing = 1, Stab = 2, Thrown = 4, Other = 8 }

    static HitSource nextSource = HitSource.Other;
    static int nextSourceFrame = -1;

    /// <summary>Call right before Hit(): what is hitting (an axe swing, a spear stab, a thrown stone...).</summary>
    public static void SetHitSource(HitSource source) { nextSource = source; nextSourceFrame = Time.frameCount; }

    /// <summary>The source of the hit happening now (Other when nobody said).</summary>
    public static HitSource CurrentHitSource => nextSourceFrame == Time.frameCount ? nextSource : HitSource.Other;

    [Header("Info")]
    public string displayName = "Object";
    [TextArea(2, 4)] public string description;

    [Header("Hits & Breaking")]
    [Tooltip("Can this object be destroyed by hits (axe, thrown rocks)?")]
    public bool breakable = false;
    [Tooltip("How many hits it takes to break.")]
    [Min(1)] public int hitsToBreak = 3;
    [Tooltip("What can damage it: Swing = axes / machete, Stab = spear, Thrown = thrown stones / spears, Other = anything else.")]
    public HitSource damagedBy = HitSource.Swing | HitSource.Stab | HitSource.Thrown | HitSource.Other;
    [Tooltip("Prefabs spawned when it breaks (e.g. small stones, logs). One is picked at random for each piece.")]
    public GameObject[] spawnOnBreak;
    [Tooltip("How many pieces are spawned (random between X and Y).")]
    public Vector2Int spawnCount = new Vector2Int(2, 4);
    [Tooltip("How far apart the spawned pieces start (metres).")]
    public float spawnScatter = 0.3f;
    [Tooltip("Outward speed given to spawned pieces that have a Rigidbody.")]
    public float spawnBurstSpeed = 2f;

    [Header("Effects & Sounds")]
    [Tooltip("Spawned at the hit point on every hit (e.g. dust or wood chips particle prefab).")]
    public GameObject hitEffect;
    [Tooltip("Spawned where the object was when it breaks.")]
    public GameObject breakEffect;
    [Tooltip("Seconds before spawned effects are removed.")]
    public float effectLifetime = 3f;
    public AudioClip hitSound;
    public AudioClip breakSound;
    [Range(0f, 1f)] public float soundVolume = 1f;

    [Header("Hit Shake")]
    [Tooltip("Small wobble on every hit (degrees). 0 = none.")]
    public float hitShakeAngle = 2f;
    public float hitShakeDuration = 0.2f;

    [Header("Painting (Tools > The Last Expedition > Object Painter)")]
    [Tooltip("Random size when painted (multiplies the prefab's scale).")]
    public Vector2 paintScaleRange = new Vector2(0.8f, 1.2f);
    [Tooltip("Spin around the up axis randomly when painted.")]
    public bool paintRandomYRotation = true;
    [Tooltip("Random lean when painted (degrees).")]
    public float paintRandomTilt = 0f;
    [Tooltip("Stand along the slope of the ground instead of straight up.")]
    public bool paintAlignToSurface = true;
    [Tooltip("Push it into the ground by this much (metres) so it doesn't float.")]
    public float paintSinkDepth = 0f;
    [Tooltip("Minimum distance between painted copies (metres).")]
    public float paintSpacing = 1f;

    [Header("Events (hook up sounds, quests, score... without code)")]
    public UnityEvent onHit;
    public UnityEvent onBreak;

    public int HitsTaken { get; protected set; }
    public bool IsBroken { get; protected set; }
    public int HitsLeft => Mathf.Max(0, hitsToBreak - HitsTaken);

    Coroutine shakeRoutine;

    /// <summary>Hit this object (called by the axe swing and by thrown rocks).</summary>
    public virtual void Hit(Vector3 point, Vector3 direction, int amount = 1)
    {
        if (IsBroken) return;
        if ((damagedBy & CurrentHitSource) == 0) return;   // this weapon / thing can't hurt it (Damaged By)
        HitsTaken += amount;
        NatureAudio.Hit(this, point); // chop sound of this kind of tree / bush cut

        SpawnEffect(hitEffect, point, direction);
        PlaySound(hitSound, point);
        if (hitShakeAngle > 0f && isActiveAndEnabled)
        {
            if (shakeRoutine != null) StopCoroutine(shakeRoutine);
            shakeRoutine = StartCoroutine(Shake(direction));
        }

        onHit.Invoke();
        OnHit(point, direction);

        if (breakable && HitsTaken >= hitsToBreak) Break(point, direction);
    }

    /// <summary>Breaks the object now. By default: effects, pieces, then it's removed.</summary>
    public virtual void Break(Vector3 point, Vector3 direction)
    {
        if (IsBroken) return;
        IsBroken = true;
        onBreak.Invoke();
        OnBreak(point, direction);
    }

    /// <summary>Override in a branch to add your own reaction to a hit.</summary>
    protected virtual void OnHit(Vector3 point, Vector3 direction) { }

    /// <summary>Override in a branch to change what breaking does (a tree falls over first, for example).</summary>
    protected virtual void OnBreak(Vector3 point, Vector3 direction) => Shatter();

    /// <summary>Break effect, sound and pieces, then removes this object.</summary>
    protected void Shatter()
    {
        Bounds b = GetBounds();
        SpawnEffect(breakEffect, b.center, Vector3.up);
        PlaySound(breakSound, b.center);

        if (spawnOnBreak != null && spawnOnBreak.Length > 0)
        {
            int count = Random.Range(Mathf.Min(spawnCount.x, spawnCount.y), Mathf.Max(spawnCount.x, spawnCount.y) + 1);
            for (int i = 0; i < count; i++)
            {
                GameObject prefab = spawnOnBreak[Random.Range(0, spawnOnBreak.Length)];
                if (prefab == null) continue;
                Vector3 offset = Random.insideUnitSphere * spawnScatter;
                offset.y = Mathf.Abs(offset.y);
                GameObject piece = Instantiate(prefab, b.center + offset, Random.rotation);
                if (piece.TryGetComponent(out Rigidbody prb))
                {
                    prb.linearVelocity = (offset.normalized + Vector3.up * 0.5f) * spawnBurstSpeed;
                }
            }
        }
        RemoveAfterBreak();
    }

    /// <summary>The broken object goes away. A branch can keep it instead (trees hide and grow back later).</summary>
    protected virtual void RemoveAfterBreak() => Destroy(gameObject);

    /// <summary>Called by FirstPersonViewModel when the axe swing hits this object.</summary>
    protected virtual void OnAxeHit(RaycastHit hit)
    {
        Hit(hit.point, -hit.normal, 1);
    }

    protected void SpawnEffect(GameObject prefab, Vector3 point, Vector3 direction)
    {
        if (prefab == null) return;
        Quaternion rot = direction.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(-direction) : Quaternion.identity;
        GameObject fx = Instantiate(prefab, point, rot);
        if (effectLifetime > 0f) Destroy(fx, effectLifetime);
    }

    protected void PlaySound(AudioClip clip, Vector3 point)
    {
        if (clip != null) AudioSource.PlayClipAtPoint(clip, point, soundVolume);
    }

    /// <summary>
    /// Makes sure a grabbable object has colliders a Rigidbody can use: every mesh without a collider gets a
    /// convex Mesh Collider, existing Mesh Colliders are made convex (a non-convex one on a moving Rigidbody is
    /// ignored by physics, so the object falls through the ground). Nothing at all = a Box Collider on the root.
    /// Thin objects get continuous collision so they don't fall through thin ground.
    /// A Box / Sphere / Capsule Collider on the root itself is kept as the only one.
    /// </summary>
    public static void EnsureGrabbableColliders(GameObject root)
    {
        bool any = false;
        // A collider on the root itself (e.g. one box fitted around food) already covers the model: no extra mesh colliders.
        bool rootCovers = root.TryGetComponent(out Collider rootCol) && !(rootCol is MeshCollider);
        foreach (MeshFilter mf in root.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.sharedMesh == null || rootCovers) continue;
            if (mf.TryGetComponent(out Collider existing)) { any = true; continue; }
            var mc = mf.gameObject.AddComponent<MeshCollider>();
            mc.sharedMesh = mf.sharedMesh;
            mc.convex = true;
            any = true;
        }
        foreach (MeshCollider mc in root.GetComponentsInChildren<MeshCollider>(true))
        {
            if (mc.sharedMesh == null && mc.TryGetComponent(out MeshFilter f)) mc.sharedMesh = f.sharedMesh;
            mc.convex = true;
            any = true;
        }
        if (!any && root.GetComponentInChildren<Collider>(true) == null)
        {
            var box = root.AddComponent<BoxCollider>();
            Renderer[] rs = root.GetComponentsInChildren<Renderer>();
            if (rs.Length > 0)
            {
                Bounds b = rs[0].bounds;
                for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
                box.center = root.transform.InverseTransformPoint(b.center);
                Vector3 s = root.transform.lossyScale;
                box.size = new Vector3(b.size.x / Mathf.Max(0.0001f, Mathf.Abs(s.x)), b.size.y / Mathf.Max(0.0001f, Mathf.Abs(s.y)), b.size.z / Mathf.Max(0.0001f, Mathf.Abs(s.z)));
            }
        }
        if (root.TryGetComponent(out Rigidbody body))
        {
            Renderer[] rs = root.GetComponentsInChildren<Renderer>();
            if (rs.Length > 0)
            {
                Bounds b = rs[0].bounds;
                for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
                if (Mathf.Min(b.size.x, Mathf.Min(b.size.y, b.size.z)) < 0.06f) body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            }
        }
    }

    protected Bounds GetBounds()
    {
        Renderer[] rs = GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(transform.position, Vector3.one * 0.5f);
        Bounds b = rs[0].bounds;
        for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
        return b;
    }

    IEnumerator Shake(Vector3 direction)
    {
        Transform visual = transform.childCount > 0 ? transform.GetChild(0) : null; // shake the model, not the physics root
        if (visual == null) yield break;
        Quaternion start = visual.localRotation;
        Vector3 axis = Vector3.Cross(Vector3.up, direction);
        if (axis.sqrMagnitude < 0.0001f) axis = Vector3.right;
        axis = transform.InverseTransformDirection(axis.normalized);

        for (float t = 0f; t < hitShakeDuration; t += Time.deltaTime)
        {
            float k = 1f - t / hitShakeDuration;
            visual.localRotation = start * Quaternion.AngleAxis(Mathf.Sin(t * 60f) * hitShakeAngle * k, axis);
            yield return null;
        }
        visual.localRotation = start;
        shakeRoutine = null;
    }
}

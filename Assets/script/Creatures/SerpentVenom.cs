using UnityEngine;

/// <summary>A ball of venom spat by the serpent boss. Hurts on a direct hit, and leaves a pool that burns for a few seconds.</summary>
public class SerpentVenom : MonoBehaviour
{
    SerpentBossAI owner;
    Transform player;
    Vector3 velocity;
    float age, poolTime = -1f;
    static int poolFrame = -1;   // standing in several pools hurts no more than one
    const float PoolSeconds = 5f, PoolRadius = 1.6f, HitRadius = 0.8f;

    public static void Throw(Vector3 from, Vector3 to, float flight, SerpentBossAI owner)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.name = "SerpentVenom";
        Destroy(go.GetComponent<Collider>());
        go.transform.position = from;
        go.transform.localScale = Vector3.one * 0.45f;
        if (owner.venomMaterial != null) go.GetComponent<Renderer>().sharedMaterial = owner.venomMaterial;
        var trail = go.AddComponent<TrailRenderer>();
        trail.time = 0.25f;
        trail.startWidth = 0.35f;
        trail.endWidth = 0f;
        if (owner.venomMaterial != null) trail.sharedMaterial = owner.venomMaterial;
        var v = go.AddComponent<SerpentVenom>();
        v.owner = owner;
        v.velocity = (to - from) / flight - Physics.gravity * (0.5f * flight);
        var p = FindAnyObjectByType<Cube_Player_Movement>();
        if (p != null) v.player = p.transform;
    }

    void Update()
    {
        if (poolTime >= 0f) { Pool(); return; }
        age += Time.deltaTime;
        if (age > 6f) { Destroy(gameObject); return; }
        Vector3 step = velocity * Time.deltaTime;
        velocity += Physics.gravity * Time.deltaTime;
        if (player != null)
        {
            Vector3 f = player.position, at = transform.position;
            Vector3 near = new Vector3(f.x, Mathf.Clamp(at.y, f.y, f.y + 1.7f), f.z);
            if ((at - near).sqrMagnitude < HitRadius * HitRadius)
            {
                Hurt(owner != null ? owner.venomDamage : 10f);
                SurvivalStats.Instance?.Poison(120f, true, 8f, 5f);   // balance spec: tier 3 venom (-8 HP / min)
                Land(f);
                return;
            }
        }
        foreach (RaycastHit h in Physics.RaycastAll(transform.position, step.normalized, step.magnitude + 0.1f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (owner != null && h.transform.IsChildOf(owner.transform)) continue;
            if (player != null && h.transform.IsChildOf(player.root)) continue;
            if (h.rigidbody != null && !h.rigidbody.isKinematic) continue;
            Land(h.point);
            return;
        }
        transform.position += step;
    }

    void Land(Vector3 point)
    {
        poolTime = 0f;
        if (TryGetComponent(out TrailRenderer t)) Destroy(t);
        if (owner != null && owner.poolMaterial != null) GetComponent<Renderer>().sharedMaterial = owner.poolMaterial;
        transform.SetPositionAndRotation(point + Vector3.up * 0.02f, Quaternion.identity);
    }

    void Pool()
    {
        poolTime += Time.deltaTime;
        float grow = Mathf.Clamp01(poolTime / 0.25f) * Mathf.Clamp01((PoolSeconds - poolTime) / 0.8f);
        transform.localScale = new Vector3(PoolRadius * 2f * grow, 0.08f, PoolRadius * 2f * grow);
        if (poolTime > PoolSeconds) { Destroy(gameObject); return; }
        if (player == null || grow < 0.5f || poolFrame == Time.frameCount) return;
        Vector3 d = player.position - transform.position;
        if (Mathf.Abs(d.y) < 0.6f && new Vector2(d.x, d.z).magnitude < PoolRadius * grow)
        {
            poolFrame = Time.frameCount;
            Hurt((owner != null ? owner.poolDamage : 6f) * Time.deltaTime);
            SurvivalStats.Instance?.Poison(30f, false, 8f, 5f);   // standing in the pool keeps you poisoned
        }
    }

    static void Hurt(float amount)
    {
        if (SurvivalStats.Instance != null && !SurvivalStats.Instance.IsDead) SurvivalStats.Instance.Damage(amount);
    }
}

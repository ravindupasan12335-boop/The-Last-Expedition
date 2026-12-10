using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Water dripping off the character after coming out of the sea (or a pond, puddle...).
///
/// The body is split into parts (head, chest, arms, hands, legs... from the Humanoid skeleton; a few slices
/// of the collider if the model isn't Humanoid). Every part that goes under the water gets soaked. Once it is
/// back in the air it drips: lots of drops right away, fewer and fewer as it dries (Dry Time).
/// So wading only drips from the legs, a full swim drips from everywhere, and the drops come exactly from
/// the parts that just came out of the water. Running shakes off extra drops. Drops make tiny splashes where they land.
///
/// Put it on the player (the object with the Animator). Works with the ocean and with WaterBody water.
/// Other scripts can read Wetness (0 - 1) or call Soak() (rain, a bucket of water...).
/// </summary>
[DisallowMultipleComponent]
public class PlayerWetness : MonoBehaviour
{
    [Header("Water")]
    [Tooltip("Leave empty to use the ocean in the scene. Ponds and puddles (WaterBody) are found by themselves.")]
    public OceanSurface ocean;

    [Header("Drying")]
    [Tooltip("Seconds a body part keeps dripping after it comes out of the water.")]
    [Min(0.5f)] public float dryTime = 5f;

    [Header("Drips")]
    [Tooltip("Drops per second from the whole body, soaking wet, the moment it comes out.")]
    [Range(0f, 400f)] public float dripsPerSecond = 150f;
    [Tooltip("Extra drops shaken off while running (0 = none).")]
    [Range(0f, 2f)] public float runShake = 0.6f;
    public Vector2 dropSize = new Vector2(0.012f, 0.028f);
    [Tooltip("Short-lived: drops only fall a little way before they're gone.")]
    public Vector2 dropLifetime = new Vector2(0.35f, 0.8f);
    public Color dropColor = new Color(0.86f, 0.94f, 1f, 0.75f);
    [Tooltip("Darken drops with the scene's light (so they don't glow at night).")]
    public bool matchSceneLight = true;
    [Tooltip("Tiny splashes where drops hit the ground.")]
    public bool groundSplashes = true;
    [Range(100, 3000)] public int maxDrops = 800;

    [Header("Debug")]
    [Tooltip("Select the player in Play mode: body parts show blue when wet.")]
    public bool showWetParts = true;

    /// <summary>How wet the character is overall, 0 (dry) to 1 (soaked).</summary>
    public float Wetness { get; private set; }

    class Part
    {
        public Transform a, b, dirFrom; // b == null: the part sticks out from a, away from dirFrom, by tipLength
        public Vector3 localA, localB;  // used when a == null (non-Humanoid model): points on this object
        public float radius, tipLength, wet, rate;
    }

    const int MaxEmitsPerFrame = 60;

    readonly List<Part> parts = new List<Part>();
    ParticleSystem drops, splashes;
    Rigidbody body;
    float budget;
    Vector3 lastPosition;

    // ------------------------------------------------------------------ Unity

    void Start()
    {
        body = GetComponentInParent<Rigidbody>();
        BuildParts();
        lastPosition = transform.position;

        Material mat = ParticleFX.GetMaterial("FX Droplets", ParticleFX.DropTexture(), 0f);
        drops = ParticleFX.NewSystem("Water Drips", transform, mat, maxDrops);
        var main = drops.main;
        main.gravityModifier = 1f;
        var col = drops.colorOverLifetime;
        col.enabled = true;
        col.color = ParticleFX.AlphaFade(0f, 0.75f, 1f, 1f);
        var r = drops.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Stretch; // falling drops streak a little
        r.velocityScale = 0.03f;
        r.lengthScale = 1.2f;

        splashes = MakeSplashes(mat);
        ApplySettings();
        drops.Play();
    }

    void OnValidate()
    {
        if (dropSize.y < dropSize.x) dropSize.y = dropSize.x;
        if (dropLifetime.y < dropLifetime.x) dropLifetime.y = dropLifetime.x;
        if (drops != null) ApplySettings();
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f || parts.Count == 0) return;

        Vector3 velocity = body != null ? body.linearVelocity : (transform.position - lastPosition) / dt;
        lastPosition = transform.position;
        float speed = new Vector2(velocity.x, velocity.z).magnitude;

        // One water height for the whole body (the water around the player)
        Vector3 centre = transform.position + Vector3.up;
        float water = WaterLevelAt(centre);

        // Soak the parts under water, dry the rest
        float total = 0f, wetSum = 0f, weightSum = 0f;
        foreach (var p in parts)
        {
            Ends(p, out Vector3 a, out Vector3 b);
            float lowest = Mathf.Min(a.y, b.y), highest = Mathf.Max(a.y, b.y);
            if (lowest < water) p.wet = 1f;
            else p.wet = Mathf.Max(0f, p.wet - dt / dryTime);

            float weight = Vector3.Distance(a, b) * p.radius;
            float inAir = highest <= lowest ? (lowest > water ? 1f : 0f) : Mathf.Clamp01((highest - water) / (highest - lowest));
            p.rate = weight * p.wet * p.wet * inAir; // fast at first, then a trickle; only the part out of the water drips
            total += p.rate;
            wetSum += p.wet * weight;
            weightSum += weight;
        }
        Wetness = weightSum > 0f ? wetSum / weightSum : 0f;
        if (total <= 0f || drops == null) return;

        // Spend the drop budget: pick parts by how much they drip
        float shake = 1f + runShake * Mathf.Clamp01((speed - 1.5f) / 4f);
        budget = Mathf.Min(budget + dripsPerSecond * shake * (total / Mathf.Max(weightSum, 0.0001f)) * dt, MaxEmitsPerFrame);
        if (budget < 1f) return;

        Color tint = matchSceneLight ? ParticleFX.Lit(dropColor, ParticleFX.SceneBrightness()) : dropColor;
        var ep = new ParticleSystem.EmitParams();
        while (budget >= 1f)
        {
            budget -= 1f;
            Part p = PickPart(total);
            if (p == null) break;
            if (!PointOnPart(p, water, out Vector3 pos, out Vector3 outward)) continue;

            Vector3 v = velocity * 0.7f + Vector3.down * Random.Range(0f, 0.4f) + outward * Random.Range(0f, 0.3f);
            if (speed > 2f) // running flings drops off sideways and back
                v += Random.insideUnitSphere * runShake * Mathf.Min(speed, 8f) * 0.15f;

            ep.position = pos;
            ep.velocity = v;
            ep.startSize = Random.Range(dropSize.x, dropSize.y);
            ep.startLifetime = Random.Range(dropLifetime.x, dropLifetime.y);
            ep.startColor = new Color(tint.r, tint.g, tint.b, tint.a * Random.Range(0.7f, 1f));
            drops.Emit(ep, 1);
        }
    }

    /// <summary>Make the character wet without water around (rain, a splash...). 1 = soaked everywhere.</summary>
    public void Soak(float amount = 1f)
    {
        foreach (var p in parts) p.wet = Mathf.Max(p.wet, Mathf.Clamp01(amount));
    }

    // ------------------------------------------------------------------ Water

    float WaterLevelAt(Vector3 p)
    {
        float best = float.NegativeInfinity;
        if (ocean == null) ocean = OceanSurface.Instance;
        if (ocean != null && ocean.isActiveAndEnabled && ocean.ContainsXZ(p) && p.y > ocean.SeaLevel - ocean.WorldDepth)
            best = ocean.GetWaterHeight(p);
        WaterBody pond = WaterBody.FindAt(p, 3f);
        if (pond != null) best = Mathf.Max(best, pond.SurfaceHeight);
        return best;
    }

    // ------------------------------------------------------------------ Body parts

    void BuildParts()
    {
        parts.Clear();
        Animator anim = GetComponentInChildren<Animator>();
        if (anim != null && anim.isHuman)
        {
            Transform B(HumanBodyBones bone) => anim.GetBoneTransform(bone);
            Transform chest = B(HumanBodyBones.UpperChest) != null ? B(HumanBodyBones.UpperChest) : B(HumanBodyBones.Chest);

            AddBone(B(HumanBodyBones.Hips), B(HumanBodyBones.Spine), 0.16f);
            AddBone(B(HumanBodyBones.Spine), chest, 0.16f);
            AddBone(chest, B(HumanBodyBones.Neck), 0.15f);
            AddBone(B(HumanBodyBones.Neck), B(HumanBodyBones.Head), 0.06f);
            AddTip(B(HumanBodyBones.Head), B(HumanBodyBones.Neck), 0.2f, 0.1f);  // head and hair: drips the longest

            foreach (bool left in new[] { true, false })
            {
                Transform upperArm = B(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
                Transform lowerArm = B(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
                Transform hand = B(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                Transform upperLeg = B(left ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg);
                Transform lowerLeg = B(left ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg);
                Transform foot = B(left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);

                AddBone(upperArm, lowerArm, 0.055f);
                AddBone(lowerArm, hand, 0.045f);
                AddTip(hand, lowerArm, 0.14f, 0.04f);  // fingers: drops gather and fall from the fingertips
                AddBone(upperLeg, lowerLeg, 0.085f);
                AddBone(lowerLeg, foot, 0.06f);
            }
        }

        if (parts.Count == 0) BuildSlices();
    }

    void AddBone(Transform a, Transform b, float radius)
    {
        if (a == null || b == null) return;
        parts.Add(new Part { a = a, b = b, radius = radius });
    }

    void AddTip(Transform a, Transform dirFrom, float length, float radius)
    {
        if (a == null || dirFrom == null) return;
        parts.Add(new Part { a = a, dirFrom = dirFrom, tipLength = length, radius = radius });
    }

    // Not Humanoid: five stacked slices of the character's collider (or a 1.8 m tall body)
    void BuildSlices()
    {
        Bounds local = new Bounds(new Vector3(0f, 0.9f, 0f), new Vector3(0.5f, 1.8f, 0.4f));
        var box = GetComponent<BoxCollider>();
        var capsule = GetComponent<CapsuleCollider>();
        if (box != null) local = new Bounds(box.center, box.size);
        else if (capsule != null) local = new Bounds(capsule.center, new Vector3(capsule.radius * 2f, capsule.height, capsule.radius * 2f));

        const int slices = 5;
        float radius = Mathf.Max(0.05f, Mathf.Min(local.extents.x, local.extents.z));
        for (int i = 0; i < slices; i++)
        {
            float y0 = local.min.y + local.size.y * i / slices;
            float y1 = local.min.y + local.size.y * (i + 1) / slices;
            parts.Add(new Part
            {
                localA = new Vector3(local.center.x, y0, local.center.z),
                localB = new Vector3(local.center.x, y1, local.center.z),
                radius = radius,
            });
        }
    }

    void Ends(Part p, out Vector3 a, out Vector3 b)
    {
        if (p.a == null)
        {
            a = transform.TransformPoint(p.localA);
            b = transform.TransformPoint(p.localB);
            return;
        }
        a = p.a.position;
        if (p.b != null) b = p.b.position;
        else
        {
            Vector3 dir = a - p.dirFrom.position;
            b = a + (dir.sqrMagnitude > 1e-6f ? dir.normalized : Vector3.up) * p.tipLength;
        }
    }

    Part PickPart(float total)
    {
        float pick = Random.value * total;
        foreach (var p in parts)
        {
            pick -= p.rate;
            if (pick <= 0f && p.rate > 0f) return p;
        }
        for (int i = parts.Count - 1; i >= 0; i--) if (parts[i].rate > 0f) return parts[i];
        return null;
    }

    // A spot on the surface of this body part that is out of the water (drops mostly leave from the underside)
    bool PointOnPart(Part p, float water, out Vector3 pos, out Vector3 outward)
    {
        Ends(p, out Vector3 a, out Vector3 b);
        Vector3 axis = b - a;
        for (int tries = 0; tries < 4; tries++)
        {
            Vector3 centre = a + axis * Random.value;
            Vector3 dir = Vector3.ProjectOnPlane(Random.onUnitSphere, axis.sqrMagnitude > 1e-6f ? axis.normalized : Vector3.up);
            if (dir.sqrMagnitude < 1e-4f) continue;
            dir.Normalize();
            if (dir.y > 0f) dir.y *= 0.3f; // fewer drops from the tops of things
            dir.Normalize();
            pos = centre + dir * p.radius * Random.Range(0.85f, 1.1f);
            if (pos.y <= water) continue;
            outward = dir;
            return true;
        }
        pos = outward = Vector3.zero;
        return false;
    }

    // ------------------------------------------------------------------ Particles

    ParticleSystem MakeSplashes(Material mat)
    {
        var ps = ParticleFX.NewSystem("Drip Splashes", drops.transform, mat, 600);
        var main = ps.main;
        main.loop = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.12f, 0.25f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 1.1f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.006f, 0.013f);
        main.gravityModifier = 1f;

        var emission = ps.emission;
        emission.enabled = true;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 2, 4) });

        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Hemisphere;
        shape.radius = 0.01f;
        shape.rotation = new Vector3(-90f, 0f, 0f); // splash upwards

        var col = ps.colorOverLifetime;
        col.enabled = true;
        col.color = ParticleFX.AlphaFade(0f, 0.5f, 1f, 1f);

        var r = ps.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Stretch;
        r.velocityScale = 0.04f;
        r.lengthScale = 1f;
        return ps;
    }

    void ApplySettings()
    {
        var main = drops.main;
        main.maxParticles = maxDrops;

        // Drops stop where they hit the ground (not the player's own body, not water), with a tiny splash
        var col = drops.collision;
        col.enabled = groundSplashes;
        col.type = ParticleSystemCollisionType.World;
        col.mode = ParticleSystemCollisionMode.Collision3D;
        col.quality = ParticleSystemCollisionQuality.Medium;
        col.collidesWith = ~(1 << 2);        // not "Ignore Raycast" (the ocean)
        col.enableDynamicColliders = false;  // not the player's own collider
        col.lifetimeLoss = 1f;
        col.bounce = 0f;
        col.radiusScale = 0.5f;

        var sub = drops.subEmitters;
        sub.enabled = groundSplashes;
        if (sub.subEmittersCount == 0)
            sub.AddSubEmitter(splashes, ParticleSystemSubEmitterType.Collision, ParticleSystemSubEmitterProperties.InheritColor);
    }

    // ------------------------------------------------------------------ Gizmos

    void OnDrawGizmosSelected()
    {
        if (!showWetParts || parts.Count == 0) return;
        foreach (var p in parts)
        {
            Ends(p, out Vector3 a, out Vector3 b);
            Gizmos.color = Color.Lerp(new Color(1f, 0.85f, 0.5f), new Color(0.2f, 0.5f, 1f), p.wet);
            Gizmos.DrawLine(a, b);
            Gizmos.DrawWireSphere(b, p.radius);
        }
    }
}

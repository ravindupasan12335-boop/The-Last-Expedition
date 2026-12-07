using UnityEngine;

/// <summary>
/// A built campfire. Look at it and press F to light it / put it out.
/// While lit: the flame meshes (children named "fire_part...") and their animation show, the light flickers,
/// and the wood uses the burning material. Out: flames hidden, light off, cold material.
/// </summary>
public class CampfireObject : MonoBehaviour, IInteractable
{
    [Header("Fire")]
    public bool litOnStart = true;
    [Tooltip("The fire's light. Empty = one is created above the fire.")]
    public Light fireLight;
    public Color lightColor = new Color(1f, 0.55f, 0.2f);
    [Min(0f)] public float intensity = 4f;
    [Min(0f)] public float range = 10f;
    [Range(0f, 1f)] public float flickerAmount = 0.3f;
    public float flickerSpeed = 7f;
    public LightShadows shadows = LightShadows.Soft;

    [Header("Flames (change live, also in Play mode)")]
    [Tooltip("The animated flames object (child \"Flames\"). Empty = found by name.")]
    public Transform flamesRoot;
    [Tooltip("Overall flame size (1 = the asset's own, very tall fire).")]
    [Range(0.05f, 2f)] public float flameSize = 0.45f;
    [Tooltip("Stretches the flames up / squashes them down (1 = normal shape).")]
    [Range(0.1f, 2f)] public float flameHeight = 0.55f;
    [Tooltip("Flame width multiplier (1 = normal).")]
    [Range(0.1f, 3f)] public float flameWidth = 1.2f;
    [Tooltip("Animation speed (1 = normal, 2 = flickers twice as fast).")]
    [Range(0f, 4f)] public float flameSpeed = 1f;
    [Tooltip("Moves the flames (metres; Y = up / down).")]
    public Vector3 flameOffset = Vector3.zero;
    [Tooltip("Colour tint of the flames (white = the texture's own colours).")]
    public Color flameColor = Color.white;
    [Tooltip("Flame brightness (above 1 glows more with bloom).")]
    [Range(0f, 5f)] public float flameBrightness = 1f;
    [Tooltip("Where the bottom of the fire sits (local, the middle of the fire pit). Set by the setup tool.")]
    public Vector3 flameAnchor = new Vector3(0f, 0.04f, 0f);
    [Tooltip("Lowest point of the flame animation at size 1 (metres below the Flames object). Set by the setup tool.")]
    public float flameAnimBottom = 0.78f;

    [Header("Look")]
    [Tooltip("Wood / stones material while burning (Campfire_MAT).")]
    public Material litMaterial;
    [Tooltip("Wood / stones material when out (Campfire_MAT_nofire).")]
    public Material coldMaterial;
    [Tooltip("Objects shown only while burning. Empty = every child whose name starts with \"fire_part\".")]
    public GameObject[] flames;

    [Header("Sounds")]
    public AudioClip igniteSound;
    public AudioClip extinguishSound;
    [Tooltip("Looping crackle while lit (optional).")]
    public AudioClip crackleLoop;

    public bool IsLit { get; private set; }

    Animator animator;
    AudioSource loop;
    float seed;

    void Awake()
    {
        animator = GetComponentInChildren<Animator>();
        ApplyFlames();
        seed = Random.value * 100f;
        if (flames == null || flames.Length == 0)
        {
            var list = new System.Collections.Generic.List<GameObject>();
            foreach (Transform t in GetComponentsInChildren<Transform>(true))
                if (t.name.StartsWith("fire_part")) list.Add(t.gameObject);
            flames = list.ToArray();
        }
        if (fireLight == null)
        {
            var go = new GameObject("Fire Light");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, FireHeight(), 0f);
            fireLight = go.AddComponent<Light>();
            fireLight.type = LightType.Point;
        }
        if (crackleLoop != null)
        {
            loop = gameObject.AddComponent<AudioSource>();
            loop.clip = crackleLoop;
            loop.loop = true;
            loop.spatialBlend = 1f;
        }
        SetLit(litOnStart, false);
        if (GetComponent<CampfireFX>() == null) gameObject.AddComponent<CampfireFX>(); // particle flames, embers and smoke
    }

    float FireHeight()
    {
        Renderer[] rs = GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return 0.5f;
        Bounds b = rs[0].bounds;
        foreach (Renderer r in rs) b.Encapsulate(r.bounds);
        return transform.InverseTransformPoint(b.center).y + b.extents.y * 0.3f;
    }

    void OnValidate() => ApplyFlames();

    /// <summary>Applies the flame size / height / position / speed / colour settings.</summary>
    public void ApplyFlames()
    {
        if (flamesRoot == null) flamesRoot = transform.Find("Flames");
        if (flamesRoot == null) return;
        float h = flameSize * flameHeight;
        float w = flameSize * flameWidth;
        flamesRoot.localScale = new Vector3(w, h, w);
        // Keep the bottom of the fire in the pit whatever the size.
        flamesRoot.localPosition = flameAnchor + Vector3.up * (flameAnimBottom * h) + flameOffset;

        if (animator == null) animator = flamesRoot.GetComponentInChildren<Animator>();
        if (animator != null) animator.speed = flameSpeed;

        var block = new MaterialPropertyBlock();
        Color c = flameColor * flameBrightness;
        c.a = flameColor.a;
        foreach (Renderer r in flamesRoot.GetComponentsInChildren<Renderer>(true))
        {
            r.GetPropertyBlock(block);
            block.SetColor("_BaseColor", c);
            r.SetPropertyBlock(block);
        }
        if (fireLight != null) fireLight.transform.localPosition = flameAnchor + flameOffset + Vector3.up * Mathf.Max(0.2f, h * 0.6f);
    }

    public void Interact(Cube_Player_Movement player)
    {
        SetLit(!IsLit, true);
        BuildingPlacer.ShowMessage(IsLit ? "Fire lit" : "Fire put out", 1.5f);
    }

    public void SetLit(bool on, bool sound)
    {
        if (sound && on != IsLit)
        {
            AudioClip clip = on ? igniteSound : extinguishSound;
            if (clip != null) AudioSource.PlayClipAtPoint(clip, transform.position);
        }
        IsLit = on;
        foreach (GameObject f in flames) if (f != null) f.SetActive(on);
        if (animator != null) animator.enabled = on;
        if (fireLight != null)
        {
            fireLight.enabled = on;
            fireLight.color = lightColor;
            fireLight.range = range;
            fireLight.shadows = shadows;
        }
        if (loop != null) { if (on) loop.Play(); else loop.Stop(); }

        Material m = on ? litMaterial : coldMaterial;
        if (m != null)
        {
            foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
            {
                if (r.gameObject.name.StartsWith("fire_part")) continue;
                Material[] mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                    if (mats[i] == litMaterial || mats[i] == coldMaterial) mats[i] = m;
                r.sharedMaterials = mats;
            }
        }
    }

    void Update()
    {
        if (!IsLit || fireLight == null) return;
        float n = Mathf.PerlinNoise(seed, Time.time * flickerSpeed);
        fireLight.intensity = intensity * (1f - flickerAmount + flickerAmount * 2f * n);
    }
}

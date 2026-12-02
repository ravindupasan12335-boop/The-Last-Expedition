using System.Collections;
using UnityEngine;

/// <summary>
/// BRANCH: a flare gun. Grab it with F (it goes into your hand like the torch / fire axe), tap G drop, hold G throw.
/// Left click fires a flare: a glowing red ball with a light and a smoke/fire trail that flies up and arcs,
/// burns for a while, then goes out. Each shot needs one "Flare Ammo" from the inventory (pick up FlareAmmo items with F);
/// untick Needs Ammo to fire without ammo. Reload Key (R) reloads by hand; Auto Reload reloads after each shot.
/// Hand position / angle / grip / arm pose are on the Liftable Object (Hold In Hand, Hand Position, Hand Euler,
/// Use Own Grip, Use Own Arm Pose): change them there, also live in Play mode.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(LiftableObject))]
[DefaultExecutionOrder(-200)] // Awake before LiftableObject, so it sees the colliders added here
public class FlareGunObject : WorldObject
{
    [Header("Flare Gun: Shooting (left mouse)")]
    [Tooltip("Where the flare leaves the gun, relative to the gun. Ticked 'Auto Muzzle' finds the barrel end from the mesh instead.")]
    public Transform muzzle;
    [Tooltip("Find the muzzle automatically: the end of the gun's longest side, in the direction the camera looks when held.")]
    public bool autoMuzzle = true;
    [Tooltip("Flare speed (m/s).")]
    public float flareSpeed = 35f;
    [Tooltip("Aim a bit above the crosshair (degrees) so the flare arcs nicely.")]
    public float aimUpAngle = 3f;
    [Tooltip("Gravity on the flare (1 = normal, lower = floats longer like a real signal flare).")]
    [Range(0f, 1f)] public float flareGravity = 0.35f;
    [Tooltip("Seconds between shots.")]
    [Min(0.05f)] public float fireCooldown = 0.6f;

    [Header("Flare Gun: Ammo")]
    [Tooltip("Each shot uses one of this item from the inventory.")]
    public bool needsAmmo = true;
    [Tooltip("Inventory item name used as ammo (InventoryItemObject Item Name on the FlareAmmo).")]
    public string ammoItemName = "Flare Ammo";
    [Tooltip("Shells it holds (a classic flare gun holds 1).")]
    [Min(1)] public int capacity = 1;
    [Tooltip("Shells loaded at the start.")]
    [Min(0)] public int loaded = 1;
    [Tooltip("Reload from the inventory by itself after a shot.")]
    public bool autoReload = true;
    [Tooltip("While holding the gun, this key reloads. None = only auto reload.")]
    public KeyCode reloadKey = KeyCode.R;
    [Tooltip("Seconds a reload takes.")]
    [Min(0f)] public float reloadTime = 1.2f;

    [Header("Flare Gun: Flare")]
    [Tooltip("Optional flare prefab (needs a Rigidbody). Empty = a glowing ball with a light and trail is made for you.")]
    public GameObject flarePrefab;
    public Color flareColor = new Color(1f, 0.15f, 0.1f);
    [Min(0f)] public float flareLightIntensity = 8f;
    [Min(0f)] public float flareLightRange = 25f;
    [Tooltip("Seconds the flare burns before it goes out.")]
    [Min(0.1f)] public float flareBurnTime = 12f;
    [Tooltip("Light fades over this many seconds at the end.")]
    [Min(0f)] public float flareFadeTime = 2f;
    [Tooltip("Size of the auto-made flare ball (metres).")]
    [Min(0.01f)] public float flareSize = 0.06f;

    [Header("Flare Gun: Recoil")]
    public Vector3 recoilOffset = new Vector3(0f, 0.02f, -0.06f);
    public Vector3 recoilEuler = new Vector3(-18f, 0f, 0f);
    [Tooltip("Seconds the gun takes to come back from the recoil.")]
    [Min(0.01f)] public float recoilRecover = 0.25f;

    [Header("Flare Gun: Effects")]
    public AudioClip fireSound;
    public AudioClip emptySound;
    public AudioClip reloadSound;
    [Tooltip("Spawned at the muzzle when firing (optional).")]
    public GameObject muzzleEffect;

    LiftableObject liftable;
    Camera cam;
    float nextFireTime;
    float recoilT = 1f;
    bool reloading;

    public int Loaded => loaded;
    public bool IsReloading => reloading;

    void Reset()
    {
        displayName = "Flare Gun";
        breakable = false;
        hitShakeAngle = 0f;
        paintRandomTilt = 0f;
        paintScaleRange = Vector2.one;
        paintSpacing = 1.5f;
        if (TryGetComponent(out LiftableObject l))
        {
            // Starting values only: after this, the hand position / grip / arm pose are yours to change on the Liftable Object.
            l.objectName = displayName;
            l.weight = 1f;
            l.holdInHand = true;
            l.maxSizeInHand = 0f;                                // real size in hand
            l.handPosition = new Vector3(0.2f, -0.2f, 0.45f);
            l.handPositionWithAxe = new Vector3(-0.22f, -0.2f, 0.45f);
            l.handEuler = new Vector3(0f, 180f, 0f);
            l.useOwnGrip = true;
            l.gripPositionOffset = new Vector3(0f, -0.05f, -0.03f);
            l.gripRotationOffset = new Vector3(0f, 0f, 90f);
            l.useOwnArmPose = true;
            l.ownElbowHint = new Vector3(0.4f, -0.5f, 0.05f);
            l.ownFingerCurl = new Vector3(60f, 75f, 50f);         // fist around the grip
            l.ownThumbCurl = new Vector3(15f, 25f, 25f);
        }
        EnsureGrabbableColliders(gameObject);
    }

    void Awake()
    {
        EnsureGrabbableColliders(gameObject); // no colliders = it falls through the ground and F can't find it
        liftable = GetComponent<LiftableObject>();
        if (liftable != null) liftable.holdInHand = true; // a gun always goes into the hand
        loaded = Mathf.Clamp(loaded, 0, capacity);
    }

    void OnValidate()
    {
        loaded = Mathf.Clamp(loaded, 0, capacity);
    }

    void Update()
    {
        bool inHand = liftable != null && liftable.IsInHand;
        if (!inHand)
        {
            recoilT = 1f;
            if (liftable != null) { liftable.AttackOffset = Vector3.zero; liftable.AttackEuler = Vector3.zero; }
            return;
        }
        if (cam == null) cam = transform.GetComponentInParent<Camera>();
        if (cam == null) cam = Camera.main;

        bool cursorLocked = Cursor.lockState == CursorLockMode.Locked;
        bool ready = cursorLocked && liftable.IsSettledInHand && liftable.ThrowCharge <= 0f && !reloading;

        if (ready && reloadKey != KeyCode.None && GameInput.GetKeyDown(reloadKey) && loaded < capacity) StartReload();
        if (ready && Time.time >= nextFireTime && GameInput.GetMouseButtonDown(0))
        {
            if (loaded > 0 || !needsAmmo) Fire();
            else
            {
                PlaySound(emptySound, transform.position);
                nextFireTime = Time.time + fireCooldown;
                if (autoReload) StartReload();
            }
        }

        // Recoil kick, easing back.
        recoilT = Mathf.Min(1f, recoilT + Time.deltaTime / recoilRecover);
        float k = 1f - Smooth(recoilT);
        liftable.AttackOffset = recoilOffset * k;
        liftable.AttackEuler = recoilEuler * k;
    }

    void Fire()
    {
        if (needsAmmo) loaded--;
        nextFireTime = Time.time + fireCooldown;
        recoilT = 0f;

        Vector3 dir = cam != null ? cam.transform.forward : transform.forward;
        Vector3 right = cam != null ? cam.transform.right : transform.right;
        dir = Quaternion.AngleAxis(-aimUpAngle, right) * dir;
        Vector3 pos = MuzzlePosition(dir);

        PlaySound(fireSound, pos);
        SpawnEffect(muzzleEffect, pos, -dir);
        SpawnFlare(pos, dir);

        if (needsAmmo && loaded <= 0 && autoReload) StartReload();
    }

    Vector3 MuzzlePosition(Vector3 aimDir)
    {
        if (muzzle != null) return muzzle.position;
        Bounds b = GetBounds();
        if (!autoMuzzle) return b.center + aimDir * 0.1f;
        // Front of the gun along the aim direction.
        return b.center + aimDir * (Vector3.Dot(b.extents, new Vector3(Mathf.Abs(aimDir.x), Mathf.Abs(aimDir.y), Mathf.Abs(aimDir.z))) + 0.05f);
    }

    void SpawnFlare(Vector3 pos, Vector3 dir)
    {
        GameObject flare;
        if (flarePrefab != null) flare = Instantiate(flarePrefab, pos, Quaternion.LookRotation(dir));
        else flare = MakeFlare(pos, dir);

        Rigidbody rb = flare.GetComponent<Rigidbody>();
        if (rb == null) rb = flare.AddComponent<Rigidbody>();
        rb.useGravity = false; // gravity is scaled by FlareProjectile
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        rb.linearVelocity = dir * flareSpeed;

        // Don't hit the gun or the player who fired it.
        Collider[] flareCols = flare.GetComponentsInChildren<Collider>();
        Transform owner = cam != null ? cam.transform.root : transform.root;
        foreach (Collider own in owner.GetComponentsInChildren<Collider>())
            foreach (Collider fc in flareCols) Physics.IgnoreCollision(fc, own);
        foreach (Collider own in GetComponentsInChildren<Collider>())
            foreach (Collider fc in flareCols) Physics.IgnoreCollision(fc, own);

        var p = flare.GetComponent<FlareProjectile>();
        if (p == null) p = flare.AddComponent<FlareProjectile>();
        p.gravityScale = flareGravity;
        p.burnTime = flareBurnTime;
        p.fadeTime = flareFadeTime;
        p.intensity = flareLightIntensity;
    }

    GameObject MakeFlare(Vector3 pos, Vector3 dir)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.name = "Flare";
        go.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(dir));
        go.transform.localScale = Vector3.one * flareSize;

        // Glowing material (URP Lit with emission, falls back to the default shader).
        var r = go.GetComponent<Renderer>();
        Shader lit = Shader.Find("Universal Render Pipeline/Lit");
        if (lit != null)
        {
            var mat = new Material(lit);
            mat.SetColor("_BaseColor", flareColor);
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", flareColor * 8f);
            r.sharedMaterial = mat;
        }
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        var light = new GameObject("Flare Light").AddComponent<Light>();
        light.transform.SetParent(go.transform, false);
        light.type = LightType.Point;
        light.color = flareColor;
        light.intensity = flareLightIntensity;
        light.range = flareLightRange;

        var trail = go.AddComponent<TrailRenderer>();
        trail.time = 0.6f;
        trail.startWidth = flareSize * 1.5f;
        trail.endWidth = 0f;
        trail.minVertexDistance = 0.1f;
        trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        Shader unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
        if (unlit != null) trail.sharedMaterial = new Material(unlit) { color = flareColor };
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.Lerp(flareColor, Color.white, 0.5f), 0f), new GradientColorKey(flareColor, 1f) },
                  new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
        trail.colorGradient = g;
        return go;
    }

    void StartReload()
    {
        if (reloading || loaded >= capacity) return;
        if (needsAmmo && !HasAmmo()) return;
        StartCoroutine(Reload());
    }

    IEnumerator Reload()
    {
        reloading = true;
        PlaySound(reloadSound, transform.position);
        yield return new WaitForSeconds(reloadTime);
        reloading = false;
        if (!isActiveAndEnabled) yield break;
        while (loaded < capacity)
        {
            if (needsAmmo)
            {
                InventoryItemCounter counter = Counter();
                if (counter == null || !counter.RemoveItem(ammoItemName, 1)) break;
            }
            loaded++;
        }
    }

    bool HasAmmo()
    {
        InventoryItemCounter counter = Counter();
        return counter != null && counter.HasItem(ammoItemName, 1);
    }

    static InventoryItemCounter Counter() => FindAnyObjectByType<InventoryItemCounter>();

    static float Smooth(float x)
    {
        x = Mathf.Clamp01(x);
        return x * x * (3f - 2f * x);
    }

    void OnDisable()
    {
        reloading = false;
        if (liftable != null) { liftable.AttackOffset = Vector3.zero; liftable.AttackEuler = Vector3.zero; }
    }
}

/// <summary>A fired flare: lighter gravity, burns for a while, the light fades, then it is removed.</summary>
public class FlareProjectile : MonoBehaviour
{
    public float gravityScale = 0.35f;
    public float burnTime = 12f;
    public float fadeTime = 2f;
    public float intensity = 8f;

    Rigidbody rb;
    Light lt;
    TrailRenderer trail;
    float age;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        lt = GetComponentInChildren<Light>();
        trail = GetComponent<TrailRenderer>();
    }

    void FixedUpdate()
    {
        if (rb != null && !rb.isKinematic) rb.AddForce(Physics.gravity * gravityScale, ForceMode.Acceleration);
    }

    void Update()
    {
        age += Time.deltaTime;
        float left = burnTime - age;
        if (lt != null)
        {
            float fade = fadeTime > 0f ? Mathf.Clamp01(left / fadeTime) : 1f;
            lt.intensity = intensity * fade * (0.85f + 0.3f * Mathf.PerlinNoise(age * 12f, 0f));
        }
        if (left <= 0f) Destroy(gameObject);
    }

    void OnCollisionEnter(Collision c)
    {
        // Lands and keeps burning, slowing down quickly.
        if (rb != null) rb.linearVelocity *= 0.3f;
        if (trail != null) trail.emitting = false;
    }
}

using UnityEngine;

/// <summary>What a cooking stick is: its own item name and the food it turns into.</summary>
[System.Serializable]
public class SkewerFood
{
    [Tooltip("The stick item itself (crafted: Stick + the raw food).")]
    public string stickItem = "Raw Meat Stick";
    [Tooltip("The raw food on it (its look while raw; carrying only this at a fire tells you to make a stick).")]
    public string rawItem = "Raw Meat";
    public string cookedItem = "Cooked Meat";
    public string burntItem = "Burnt Meat";

    /// <summary>"Raw Meat Stick" -> "Meat Stick" (the recipe's name).</summary>
    public string RecipeName => stickItem.StartsWith("Raw ") ? stickItem.Substring(4) : stickItem;

    public string ItemFor(CookingMeat.Stage s) => s == CookingMeat.Stage.Raw ? stickItem : s == CookingMeat.Stage.Cooked ? cookedItem : burntItem;
    /// <summary>Whose World Prefab shows the food at this stage.</summary>
    public string ModelFor(CookingMeat.Stage s) => s == CookingMeat.Stage.Raw ? rawItem : ItemFor(s);
}

/// <summary>
/// A meat / fish stick you hold in your hand (crafted: Stick + Raw Meat / Fresh Fish).
///   Hold RIGHT MOUSE at a burning campfire (stand close): the stick reaches over the flames and the food cooks.
///   A bar shows how far: Raw -> Cooked (green) -> Burnt.
///   Let go once it's cooked (or burnt): you get the Cooked / Burnt food and the stick is used up.
///   Let go while it's still raw: it keeps what it has cooked so far.
/// F on a burning fire still hangs it over the flames instead (CookingFire), keeping its progress.
/// Made by Tools > The Last Expedition > Food > Setup Cooking.
/// </summary>
[RequireComponent(typeof(LiftableObject))]
public class CookingSkewer : MonoBehaviour
{
    [Header("Food")]
    public SkewerFood food = new SkewerFood();
    [Tooltip("The food on the stick (child object): re-skinned and tinted as it cooks.")]
    public Transform foodModel;

    [Header("Cooking in your hand (hold right mouse at a burning campfire)")]
    [Tooltip("Seconds over the flames until it's cooked.")]
    [Min(1f)] public float cookSeconds = 12f;
    [Tooltip("Seconds more until it burns (how long you have to let go).")]
    [Min(1f)] public float burnSeconds = 10f;
    [Tooltip("How close (metres, from your eyes to the flames) you must be to cook.")]
    [Min(0.5f)] public float fireReach = 2.6f;
    [Tooltip("How the stick moves out over the fire while cooking (hand space).")]
    public Vector3 reachOffset = new Vector3(0f, -0.14f, 0.25f);
    public Vector3 reachEuler = new Vector3(22f, 0f, 0f);

    [Tooltip("Raw: 0 -> 1 (cooked at 1). Cooked: 1 -> 2 (burnt at 2).")]
    public float progress;

    [Header("Look")]
    public Color almostCookedTint = new Color(0.85f, 0.62f, 0.5f);
    public Color almostBurntTint = new Color(0.3f, 0.22f, 0.18f);

    [Header("Sounds (optional)")]
    public AudioClip sizzleLoop;
    public AudioClip cookedSound;
    public AudioClip burntSound;
    [Range(0f, 1f)] public float soundVolume = 1f;

    public CookingMeat.Stage Stage => StageOf(progress);
    public static CookingMeat.Stage StageOf(float p) => p < 1f ? CookingMeat.Stage.Raw : p < 2f ? CookingMeat.Stage.Cooked : CookingMeat.Stage.Burnt;
    public bool IsCooking { get; private set; }

    LiftableObject liftable;
    AudioSource sizzle;
    Renderer[] foodRenderers;
    MaterialPropertyBlock block;
    Mesh rawMesh;
    Material[] rawMaterials;
    Quaternion rawRotation;
    Vector3 rawScale, foodCentreLocal;
    CookingMeat.Stage shownStage = CookingMeat.Stage.Raw;
    float reach, barUntil;
    bool posed;

    static bool hintShown;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetHint() => hintShown = false;

    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    static readonly int ColorId = Shader.PropertyToID("_Color");

    void Awake()
    {
        liftable = GetComponent<LiftableObject>();
        block = new MaterialPropertyBlock();
        if (foodModel == null) foodModel = transform.Find("Food");
        if (foodModel != null)
        {
            foodRenderers = foodModel.GetComponentsInChildren<Renderer>(true);
            if (foodModel.TryGetComponent(out MeshFilter mf)) rawMesh = mf.sharedMesh;
            if (foodModel.TryGetComponent(out Renderer r)) rawMaterials = r.sharedMaterials;
            rawRotation = foodModel.localRotation;
            rawScale = foodModel.localScale;
            foodCentreLocal = transform.InverseTransformPoint(FoodBounds().center);
        }
        if (sizzleLoop != null)
        {
            sizzle = gameObject.AddComponent<AudioSource>();
            sizzle.clip = sizzleLoop;
            sizzle.loop = true;
            sizzle.playOnAwake = false;
            sizzle.spatialBlend = 0f;
            sizzle.volume = soundVolume;
        }
        liftable.PickedUp += OnPickedUp;
    }

    void Start() => Refresh();

    void OnDestroy()
    {
        if (liftable != null) liftable.PickedUp -= OnPickedUp;
    }

    void OnPickedUp()
    {
        if (hintShown) return;
        hintShown = true;
        BuildingPlacer.ShowMessage($"Hold RIGHT MOUSE at a burning campfire to cook the {food.rawItem.ToLowerInvariant()}", 3f);
    }

    void Update()
    {
        bool inHand = liftable.IsHeld && liftable.IsInHand;
        bool rmb = inHand && Cursor.lockState == CursorLockMode.Locked && Time.timeScale > 0f && GameInput.GetMouseButton(1);
        CampfireObject fire = rmb ? FireInReach() : null;
        if (inHand && fire == null && Cursor.lockState == CursorLockMode.Locked && GameInput.GetMouseButtonDown(1))
            BuildingPlacer.ShowMessage("Hold it over a burning campfire - stand close and hold right mouse", 2f);

        IsCooking = fire != null;
        if (IsCooking)
        {
            progress += Time.deltaTime / (progress < 1f ? cookSeconds : burnSeconds);
            progress = Mathf.Min(progress, 2.05f);
            barUntil = Time.unscaledTime + 0.6f;
            if (Stage != shownStage)
            {
                Refresh();
                if (Stage == CookingMeat.Stage.Cooked)
                {
                    Play(cookedSound);
                    BuildingPlacer.ShowMessage($"Cooked! Let go of right mouse before it burns", 2.5f);
                }
                else
                {
                    Play(burntSound);
                    BuildingPlacer.ShowMessage($"It burnt!", 2f);
                }
            }
            ApplyTint();
        }
        if (sizzle != null)
        {
            bool want = IsCooking && Stage != CookingMeat.Stage.Burnt;
            if (want && !sizzle.isPlaying) sizzle.Play();
            else if (!want && sizzle.isPlaying) sizzle.Stop();
        }

        // Reach out over the flames while cooking.
        reach = Mathf.MoveTowards(reach, IsCooking ? 1f : 0f, Time.deltaTime * 4f);
        if (inHand && (reach > 0f || posed))
        {
            float k = Mathf.SmoothStep(0f, 1f, reach);
            liftable.AttackOffset = reachOffset * k;
            liftable.AttackEuler = reachEuler * k;
            posed = reach > 0f;
        }

        // Done: cooked / burnt and not over the fire any more -> the food comes off the stick.
        if (inHand && !rmb && Stage != CookingMeat.Stage.Raw) TakeFoodOff();
    }

    CampfireObject FireInReach()
    {
        Camera cam = Camera.main;
        Vector3 eye = cam != null ? cam.transform.position : transform.position;
        CampfireObject fire = CampfireObject.LitFireNear(eye, fireReach);
        if (fire == null) return null;
        if (cam != null)
        {
            Vector3 to = fire.FlamePosition - eye;
            to.y = 0f;
            Vector3 fwd = cam.transform.forward; fwd.y = 0f;
            if (to.sqrMagnitude > 0.04f && Vector3.Dot(fwd.normalized, to.normalized) < 0.35f) return null; // must face the fire
        }
        return fire;
    }

    /// <summary>Cooked / Burnt food into the bag; the stick is used up.</summary>
    void TakeFoodOff()
    {
        string item = food.ItemFor(Stage);
        liftable.AttackOffset = Vector3.zero;
        liftable.AttackEuler = Vector3.zero;
        PlayerInventory inv = FindAnyObjectByType<PlayerInventory>();
        if (inv == null || !inv.TryConsume(o => o == liftable)) Destroy(gameObject); // frees its hand slot first
        enabled = false;

        InventoryItemCounter counter = FindAnyObjectByType<InventoryItemCounter>();
        int added = counter != null ? counter.AddItem(item, 1) : 0;
        if (added > 0)
        {
            if (Stage == CookingMeat.Stage.Burnt) BuildingPlacer.ShowMessage("It's burnt", 2f);   // no "+1 item" pickup text
            return;
        }
        // No room: put it on the ground in front of the player.
        InventoryItemData data = InventoryItemData.Find(item);
        Camera cam = Camera.main;
        if (data != null && data.worldPrefab != null && cam != null)
        {
            Vector3 at = cam.transform.position + cam.transform.forward * 0.8f;
            GameObject go = Instantiate(data.worldPrefab, at, Quaternion.identity);
            go.name = data.worldPrefab.name;
        }
        BuildingPlacer.ShowMessage($"No room for the {item} - dropped it", 2f);
    }

    // ---------------------------------------------------------------- looks

    /// <summary>Shows the food for the current stage (raw / cooked / burnt model) and its tint.</summary>
    public void Refresh()
    {
        if (foodModel == null) return;
        shownStage = Stage;
        if (foodModel.TryGetComponent(out MeshFilter mf) && foodModel.TryGetComponent(out Renderer r))
        {
            Mesh mesh = rawMesh; Material[] mats = rawMaterials;
            Quaternion rot = rawRotation; Vector3 scale = rawScale;
            if (shownStage != CookingMeat.Stage.Raw && StageModel(food.ModelFor(shownStage), out Mesh m2, out Material[] mt2, out Quaternion r2, out Vector3 s2)
                && StageModel(food.rawItem, out _, out _, out Quaternion r1, out Vector3 s1))
            {
                mesh = m2; mats = mt2;
                rot = rawRotation * Quaternion.Inverse(r1) * r2;
                scale = Vector3.Scale(rawScale, new Vector3(s2.x / Mathf.Max(1e-5f, s1.x), s2.y / Mathf.Max(1e-5f, s1.y), s2.z / Mathf.Max(1e-5f, s1.z)));
            }
            mf.sharedMesh = mesh;
            r.sharedMaterials = mats;
            foodModel.localRotation = rot;
            foodModel.localScale = scale;
            foodModel.position += transform.TransformPoint(foodCentreLocal) - FoodBounds().center; // stays on the tip
        }
        ApplyTint();
    }

    /// <summary>The mesh / materials / pose of an item's World Prefab model (made by the cooking setup).</summary>
    static bool StageModel(string item, out Mesh mesh, out Material[] mats, out Quaternion rot, out Vector3 scale)
    {
        mesh = null; mats = null; rot = Quaternion.identity; scale = Vector3.one;
        InventoryItemData d = InventoryItemData.Find(item);
        MeshFilter mf = d != null && d.worldPrefab != null ? d.worldPrefab.GetComponentInChildren<MeshFilter>(true) : null;
        Renderer r = mf != null ? mf.GetComponent<Renderer>() : null;
        if (mf == null || r == null || mf.sharedMesh == null) return false;
        foreach (Material m in r.sharedMaterials) if (m == null) return false;
        mesh = mf.sharedMesh; mats = r.sharedMaterials;
        rot = mf.transform.localRotation; scale = mf.transform.localScale;
        return true;
    }

    Bounds FoodBounds()
    {
        Renderer r = foodModel.GetComponent<Renderer>();
        if (r is MeshRenderer && foodModel.TryGetComponent(out MeshFilter mf) && mf.sharedMesh != null)
        {
            // From the mesh (works while the object is hidden in the bag too).
            Bounds lb = mf.sharedMesh.bounds;
            return new Bounds(foodModel.TransformPoint(lb.center), Vector3.zero);
        }
        return r != null ? r.bounds : new Bounds(foodModel.position, Vector3.zero);
    }

    void ApplyTint()
    {
        if (foodRenderers == null) return;
        Color tint;
        if (progress < 1f) tint = Color.Lerp(Color.white, almostCookedTint, progress);
        else if (progress < 2f) { float t = progress - 1f; tint = Color.Lerp(Color.white, almostBurntTint, t * t); }
        else
        {
            // Burnt: its own dark model if there is one, else a dark tint.
            bool ownModel = StageModel(food.burntItem, out _, out _, out _, out _);
            if (ownModel) { foreach (Renderer r in foodRenderers) if (r != null) r.SetPropertyBlock(null); return; }
            tint = almostBurntTint * 0.6f;
        }
        if (progress <= 0f) { foreach (Renderer r in foodRenderers) if (r != null) r.SetPropertyBlock(null); return; }
        tint.a = 1f;
        foreach (Renderer r in foodRenderers)
        {
            if (r == null) continue;
            r.GetPropertyBlock(block);
            block.SetColor(BaseColorId, tint);
            block.SetColor(ColorId, tint);
            r.SetPropertyBlock(block);
        }
    }

    void Play(AudioClip clip)
    {
        if (clip == null) return;
        Vector3 at = Camera.main != null ? Camera.main.transform.position : transform.position;
        AudioSource.PlayClipAtPoint(clip, at, soundVolume);
    }

    // ---------------------------------------------------------------- cook bar

    void OnGUI()
    {
        if (Time.unscaledTime > barUntil || !liftable.IsHeld || MenuHud.CinematicHidden) return;
        const float w = 240f, h = 14f;
        float x = (Screen.width - w) * 0.5f, y = Screen.height * 0.5f + 46f;
        Texture2D tex = Texture2D.whiteTexture;
        Color old = GUI.color;
        // Background: raw half, cooked half (green zone), burnt edge.
        GUI.color = new Color(0f, 0f, 0f, 0.55f); GUI.DrawTexture(new Rect(x - 2, y - 2, w + 4, h + 4), tex);
        GUI.color = new Color(0.35f, 0.25f, 0.2f, 0.8f); GUI.DrawTexture(new Rect(x, y, w * 0.5f, h), tex);
        GUI.color = new Color(0.2f, 0.55f, 0.2f, 0.9f); GUI.DrawTexture(new Rect(x + w * 0.5f, y, w * 0.5f, h), tex);
        // Fill
        float p = Mathf.Clamp01(progress / 2f);
        Color fill = progress < 1f ? new Color(0.95f, 0.55f, 0.3f) : progress < 2f ? new Color(0.55f, 0.95f, 0.45f) : new Color(0.15f, 0.12f, 0.1f);
        GUI.color = fill; GUI.DrawTexture(new Rect(x, y + 3f, w * p, h - 6f), tex);
        GUI.color = Color.white; GUI.DrawTexture(new Rect(x + w * 0.5f - 1f, y - 3f, 2f, h + 6f), tex); // "cooked" mark
        GUI.color = old;
        string label = Stage == CookingMeat.Stage.Raw ? "Cooking..." : Stage == CookingMeat.Stage.Cooked ? "Cooked - let go!" : "Burnt";
        var style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
        GUI.Label(new Rect(x, y + h + 2f, w, 20f), label, style);
    }

    // ---------------------------------------------------------------- helpers for CookingFire

    /// <summary>The stick prefab's settings for this stick item (null if it isn't a cooking stick).</summary>
    public static CookingSkewer PrefabOf(string stickItem)
    {
        InventoryItemData d = InventoryItemData.Find(stickItem);
        return d != null && d.worldPrefab != null ? d.worldPrefab.GetComponent<CookingSkewer>() : null;
    }

    /// <summary>Gives the player a stick back (taken off a fire before it was cooked), keeping its progress.</summary>
    public static void GiveStick(string stickItem, float progress, Cube_Player_Movement player)
    {
        if (player == null) player = FindAnyObjectByType<Cube_Player_Movement>();
        InventoryItemData d = InventoryItemData.Find(stickItem);
        if (d == null || d.worldPrefab == null)
        {
            InventoryItemCounter c = FindAnyObjectByType<InventoryItemCounter>();
            if (c != null) c.AddItem(stickItem, 1);
            return;
        }
        Transform p = player != null ? player.transform : null;
        Vector3 at = p != null ? p.position + p.forward * 0.8f + Vector3.up : Vector3.zero;
        GameObject go = Instantiate(d.worldPrefab, at, p != null ? p.rotation : Quaternion.identity);
        go.name = d.worldPrefab.name;
        if (go.TryGetComponent(out CookingSkewer s)) { s.progress = progress; s.Refresh(); }
        if (player != null && go.TryGetComponent(out LiftableObject l)) l.Interact(player); // into the hand / hotbar
    }
}

using UnityEngine;

/// <summary>
/// One piece of meat cooking over a campfire (made by CookingFire, don't add it yourself).
/// Cooks only while the fire burns: Raw -> Cooked -> Burnt. F on it takes it off (CookingFire.TakeOff).
/// </summary>
public class CookingMeat : MonoBehaviour, IInteractable
{
    public enum Stage { Raw, Cooked, Burnt }

    [Tooltip("Seconds it has spent over the burning fire.")]
    public float cookedFor;

    public Stage CurrentStage { get; private set; } = Stage.Raw;

    /// <summary>What's on this stick (meat, fish...) and what it turns into.</summary>
    public SkewerFood food = new SkewerFood();

    CookingFire owner;
    Transform visual;
    Renderer[] renderers;
    AudioSource sizzle;
    MaterialPropertyBlock block;

    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    static readonly int ColorId = Shader.PropertyToID("_Color");

    /// <summary>centre: bottom middle of the fire. outward: from the middle towards this piece.</summary>
    public void Init(CookingFire fire, Vector3 centre, Vector3 outward, SkewerFood what, float alreadyCooked)
    {
        owner = fire;
        if (what != null) food = what;
        cookedFor = Mathf.Max(0f, alreadyCooked);
        block = new MaterialPropertyBlock();
        if (fire.showSticks) MakeStick(centre, outward, fire.stickColor);

        // Bigger aim target than the small mesh (the player's F ray also hits triggers).
        var aim = gameObject.AddComponent<BoxCollider>();
        aim.isTrigger = true;
        aim.size = new Vector3(0.18f, 0.12f, 0.18f);

        if (fire.sizzleLoop != null)
        {
            sizzle = gameObject.AddComponent<AudioSource>();
            sizzle.clip = fire.sizzleLoop;
            sizzle.loop = true;
            sizzle.spatialBlend = 1f;
            sizzle.maxDistance = 12f;
            sizzle.volume = fire.soundVolume;
        }
        ShowStage(StageAt(cookedFor));
    }

    Stage StageAt(float t) => t < owner.cookSeconds ? Stage.Raw : t < owner.cookSeconds + owner.burnSeconds ? Stage.Cooked : Stage.Burnt;

    void Update()
    {
        if (owner == null) { if (sizzle != null) sizzle.Stop(); return; } // fire gone: stays as it is
        bool cooking = owner.IsLit;
        if (sizzle != null)
        {
            bool want = cooking && CurrentStage != Stage.Burnt;
            if (want && !sizzle.isPlaying) sizzle.Play();
            else if (!want && sizzle.isPlaying) sizzle.Stop();
        }
        if (!cooking) return;

        cookedFor += Time.deltaTime;
        Stage now = StageAt(cookedFor);
        if (now != CurrentStage)
        {
            ShowStage(now);
            if (now == Stage.Cooked)
            {
                owner.Play(owner.cookedSound, transform.position);
                if (PlayerNear(20f)) BuildingPlacer.ShowMessage($"The {food.cookedItem} is cooked - take it off (F) before it burns!", 3f);
            }
            else if (now == Stage.Burnt)
            {
                owner.Play(owner.burntSound, transform.position);
                if (PlayerNear(20f)) BuildingPlacer.ShowMessage($"The {food.rawItem} burnt!", 2.5f);
            }
        }
        ApplyTint();
    }

    public void Interact(Cube_Player_Movement player)
    {
        if (owner != null) { owner.TakeOff(this, player); return; }
        // The fire was removed: just pick it up.
        if (CurrentStage == Stage.Raw) { CookingSkewer.GiveStick(food.stickItem, cookedFor / 25f, player); Destroy(gameObject); return; }
        InventoryItemCounter c = player != null ? player.GetComponent<InventoryItemCounter>() : FindAnyObjectByType<InventoryItemCounter>();
        if (c != null && c.AddItem(food.ItemFor(CurrentStage), 1) > 0) Destroy(gameObject);
    }

    void OnDestroy()
    {
        if (owner != null) owner.Forget(this);
    }

    // ---------------------------------------------------------------- looks

    void ApplyTint()
    {
        Color tint = Color.white;
        if (CurrentStage == Stage.Raw)
            tint = Color.Lerp(Color.white, owner.almostCookedTint, cookedFor / owner.cookSeconds);
        else if (CurrentStage == Stage.Cooked)
        {
            float t = (cookedFor - owner.cookSeconds) / owner.burnSeconds;
            tint = Color.Lerp(Color.white, owner.almostBurntTint, t * t); // stays nice for a while, then goes dark fast
        }
        else if (usingFallbackBurnt) tint = owner.almostBurntTint * 0.6f;
        else { ClearTint(); return; } // the burnt model's own dark material
        SetTint(tint);
    }

    void ClearTint()
    {
        if (renderers == null) return;
        foreach (Renderer r in renderers) if (r != null) r.SetPropertyBlock(null);
    }

    void SetTint(Color c)
    {
        if (renderers == null) return;
        c.a = 1f;
        foreach (Renderer r in renderers)
        {
            if (r == null) continue;
            r.GetPropertyBlock(block);
            block.SetColor(BaseColorId, c);
            block.SetColor(ColorId, c);
            r.SetPropertyBlock(block);
        }
    }

    bool usingFallbackBurnt;

    /// <summary>Swaps the model for this stage's item (its World Prefab), centred on this piece.</summary>
    void ShowStage(Stage stage)
    {
        CurrentStage = stage;
        if (visual != null) Destroy(visual.gameObject);
        string item = food.ModelFor(stage); // the food's look; the stick is drawn by MakeStick
        name = $"Cooking {item}";

        InventoryItemData data = InventoryItemData.Find(item);
        GameObject prefab = data != null ? data.worldPrefab : null;
        if (prefab != null && HasMissingMaterial(prefab)) prefab = null; // would show pink: use the fallback
        // No burnt model: use the cooked one, darkened.
        usingFallbackBurnt = prefab == null && stage == Stage.Burnt;
        if (usingFallbackBurnt)
        {
            InventoryItemData cooked = InventoryItemData.Find(food.cookedItem);
            prefab = cooked != null ? cooked.worldPrefab : null;
        }

        GameObject go;
        if (prefab != null)
        {
            // Made under an inactive holder so the prefab's pick-up scripts never wake up; then stripped to a model.
            var holder = new GameObject("holder");
            holder.SetActive(false);
            go = Instantiate(prefab, holder.transform);
            StripToModel(go);
            go.transform.SetParent(transform, false);
            Destroy(holder);
        }
        else
        {
            go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(transform, false);
            go.transform.localScale = new Vector3(0.12f, 0.05f, 0.09f);
            Color c = stage == Stage.Raw ? new Color(0.75f, 0.2f, 0.2f) : stage == Stage.Cooked ? new Color(0.5f, 0.3f, 0.15f) : new Color(0.12f, 0.1f, 0.08f);
            var r0 = go.GetComponent<Renderer>();
            var b = new MaterialPropertyBlock();
            b.SetColor(BaseColorId, c); b.SetColor(ColorId, c);
            r0.SetPropertyBlock(b);
        }
        go.name = "Model";
        go.transform.localPosition = Vector3.zero;
        go.transform.localRotation = Quaternion.identity;
        visual = go.transform;
        renderers = go.GetComponentsInChildren<Renderer>(true);

        // Centre the model on this piece.
        if (renderers.Length > 0)
        {
            Bounds bounds = renderers[0].bounds;
            foreach (Renderer r in renderers) bounds.Encapsulate(r.bounds);
            visual.position += transform.position - bounds.center;
        }
        go.SetActive(true);
        if (renderers != null && prefab == null) renderers = new Renderer[0]; // primitive keeps its own colour
        ApplyTint();
    }

    static bool HasMissingMaterial(GameObject prefab)
    {
        foreach (Renderer r in prefab.GetComponentsInChildren<Renderer>(true))
            foreach (Material m in r.sharedMaterials)
                if (m == null) return true;
        return false;
    }

    static void StripToModel(GameObject go)
    {
        // Scripts first (some need the Rigidbody), then physics.
        foreach (MonoBehaviour m in go.GetComponentsInChildren<MonoBehaviour>(true)) DestroyImmediate(m);
        foreach (Joint j in go.GetComponentsInChildren<Joint>(true)) DestroyImmediate(j);
        foreach (Rigidbody rb in go.GetComponentsInChildren<Rigidbody>(true)) DestroyImmediate(rb);
        foreach (Collider c in go.GetComponentsInChildren<Collider>(true)) DestroyImmediate(c);
    }

    void MakeStick(Vector3 centre, Vector3 outward, Color colour)
    {
        // Pushed into the ground at the edge of the fire, leaning in to hold the meat.
        Vector3 top = transform.position - outward * 0.05f;
        Vector3 bottom = centre + outward * (owner.spotRadius + 0.32f);
        Vector3 dir = top - bottom;
        var stick = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        stick.name = "Stick";
        Destroy(stick.GetComponent<Collider>());
        stick.transform.SetParent(transform, true);
        stick.transform.position = (top + bottom) * 0.5f;
        stick.transform.rotation = Quaternion.FromToRotation(Vector3.up, dir.normalized);
        stick.transform.localScale = new Vector3(0.018f, dir.magnitude * 0.5f, 0.018f); // cylinder is 2 m tall at scale 1
        var r = stick.GetComponent<Renderer>();
        var b = new MaterialPropertyBlock();
        b.SetColor(BaseColorId, colour); b.SetColor(ColorId, colour);
        r.SetPropertyBlock(b);
    }

    bool PlayerNear(float distance)
    {
        var p = FindAnyObjectByType<Cube_Player_Movement>();
        return p != null && (p.transform.position - transform.position).sqrMagnitude < distance * distance;
    }
}

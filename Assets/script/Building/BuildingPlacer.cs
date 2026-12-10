using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Green Hell style placement. Started from the crafting menu (B):
///   1. A green / red Preview follows your aim on the ground (or locks onto a matching Snap Point).
///      Mouse wheel rotates it. Left click places the Ghost blueprint, right click / Esc cancels.
///   2. Look at a see-through piece of the ghost and press F to fill it with an item from your inventory.
///   3. When every piece is filled, the final structure appears.
/// Created automatically at Play (on a "Building System" object) if the scene doesn't have one.
/// </summary>
public class BuildingPlacer : MonoBehaviour
{
    [Header("Camera (empty = the player's camera / Main Camera)")]
    public Camera playerCamera;

    [Header("Placement")]
    [Tooltip("Layers the preview can stand on.")]
    public LayerMask groundLayer = ~0;
    [Tooltip("Layers that block placement (rocks, trees, walls...).")]
    public LayerMask obstacleLayer = ~0;
    [Tooltip("Degrees per mouse wheel notch.")]
    public float rotateStep = 15f;

    [Header("Filling the blueprint")]
    [Tooltip("How far you can reach a blueprint piece to show its hint (metres).")]
    public float hintRange = 4f;

    static BuildingPlacer instance;
    static string message;
    static float messageUntil;

    // Enter Play Mode Options keep statics between plays: without this, a message from the end of the last play
    // (e.g. a memory chip pick-up) came back at the start of the next one, because Time.unscaledTime starts at 0 again.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { instance = null; message = null; messageUntil = 0f; }

    BuildRecipe recipe;
    GameObject currentPreview;
    float currentRotationY;
    bool canPlace;
    bool paintedValid;
    SnapPoint snapTarget;
    string invalidReason;
    Cube_Player_Movement player;
    GhostSlot hoveredSlot;
    GUIStyle hintStyle;
    GameObject previewSource;

    public bool IsPlacing => currentPreview != null;
    /// <summary>The blueprint piece highlighted right now (F fills exactly this one).</summary>
    public GhostSlot HoveredSlot => hoveredSlot != null && !hoveredSlot.isFilled ? hoveredSlot : null;
    public static BuildingPlacer Instance => instance;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void CreateIfMissing()
    {
        SceneBoot.Every(CreateIfMissing);   // also for the map loaded from the main menu
        if (FindAnyObjectByType<BuildingPlacer>() != null) return;
        var go = new GameObject("Building System");
        go.AddComponent<BuildingPlacer>();
        if (FindAnyObjectByType<CraftingMenu>() == null) go.AddComponent<CraftingMenu>();
    }

    void Awake()
    {
        instance = this;
    }

    /// <summary>A centre message is on screen right now.</summary>
    public static bool MessageShowing => message != null && Time.unscaledTime < messageUntil;

    /// <summary>Short text in the middle of the screen for a moment.</summary>
    public static void ShowMessage(string text, float seconds = 2.5f)
    {
        message = text;
        messageUntil = Time.unscaledTime + seconds;
        UIAudio.Message(text); // the error sound when the game refuses something
    }

    Camera Cam
    {
        get
        {
            if (playerCamera != null && playerCamera.isActiveAndEnabled) return playerCamera;
            if (player == null) player = FindAnyObjectByType<Cube_Player_Movement>();
            Camera c = player != null ? player.GetComponentInChildren<Camera>() : null;
            return c != null && c.isActiveAndEnabled ? c : Camera.main;
        }
    }

    public void StartPlacing(BuildRecipe r)
    {
        CancelPlacing();
        if (r == null || r.previewPrefab == null || r.ghostPrefab == null)
        {
            ShowMessage("This recipe has no preview / ghost prefab yet");
            return;
        }
        recipe = r;
        UsePreview(r.previewPrefab);
        canPlace = false;

        // Free hands (like Green Hell) so left click places instead of swinging a tool.
        var inv = FindAnyObjectByType<PlayerInventory>();
        if (inv != null) inv.PutAwayActive();

        if (player == null) player = FindAnyObjectByType<Cube_Player_Movement>();
        currentRotationY = player != null ? player.transform.eulerAngles.y + 180f : 0f; // face the player
        ShowMessage($"Place {r.recipeName}: left click place, mouse wheel rotate, right click cancel", 4f);
    }

    /// Shows this prefab as the preview (a snap point can offer its own, e.g. a roof made for that frame).
    void UsePreview(GameObject prefab)
    {
        if (currentPreview != null && previewSource == prefab) return;
        bool wasActive = currentPreview == null || currentPreview.activeSelf;
        if (currentPreview != null) Destroy(currentPreview);
        previewSource = prefab;
        currentPreview = Instantiate(prefab);
        currentPreview.name = recipe.recipeName + " (Preview)";
        // A preview never collides or gets hit by rays.
        foreach (Collider c in currentPreview.GetComponentsInChildren<Collider>(true)) Destroy(c);
        foreach (MonoBehaviour m in currentPreview.GetComponentsInChildren<MonoBehaviour>(true)) m.enabled = false;
        currentPreview.layer = 2; // Ignore Raycast
        foreach (Transform t in currentPreview.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 2;
        BuildMaterials.Paint(currentPreview, BuildMaterials.Invalid);
        paintedValid = false;
        currentPreview.SetActive(wasActive);
    }

    public void CancelPlacing()
    {
        if (currentPreview != null) Destroy(currentPreview);
        currentPreview = null;
        previewSource = null;
        recipe = null;
        snapTarget = null;
    }

    void Update()
    {
        if (currentPreview == null)
        {
            UpdateHoveredSlot();
            return;
        }

        UpdatePreviewPosition();

        bool cursorLocked = Cursor.lockState == CursorLockMode.Locked;
        if (cursorLocked && GameInput.GetMouseButtonDown(0))
        {
            if (canPlace) Place();
            else ShowMessage(invalidReason ?? "Can't place here");
        }
        else if (GameInput.GetMouseButtonDown(1) || GameInput.GetKeyDown(KeyCode.Escape))
        {
            CancelPlacing();
            ShowMessage("Cancelled");
        }
    }

    void Place()
    {
        if (!PayWhenPlaced(recipe)) return;   // the ropes are tied on now (they have no blueprint piece)
        SnapPoint.Option option = snapTarget != null ? snapTarget.For(recipe) : null;
        GameObject ghostPrefab = option != null && option.ghostPrefab != null ? option.ghostPrefab : recipe.ghostPrefab;
        GameObject ghost = Instantiate(ghostPrefab, currentPreview.transform.position, currentPreview.transform.rotation);
        ghost.name = recipe.recipeName + " (Blueprint)";
        if (ghost.TryGetComponent(out GhostBuilding gb))
        {
            gb.snappedTo = snapTarget;
            if (gb.finalPrefab == null) gb.finalPrefab = recipe.finalPrefab;
        }
        if (snapTarget != null) snapTarget.Occupied = true;
        BuildFX.Placed(ghost); // dust puff around the footprint
        ShowMessage("Blueprint placed: look at a piece and press F to add the item it needs", 4f);
        CancelPlacing();
    }

    /// <summary>Takes the needs marked Paid When Placed (ropes). False, with a message, if the player is short.</summary>
    static bool PayWhenPlaced(BuildRecipe r)
    {
        if (r == null || r.requirements == null) return true;
        foreach (BuildRecipe.Requirement q in r.requirements)
            if (q != null && q.paidWhenPlaced && !q.Affordable)
            {
                ShowMessage($"You need {q.Label} to tie the {r.recipeName} together", 3f);
                return false;
            }
        foreach (BuildRecipe.Requirement q in r.requirements)
            if (q != null && q.paidWhenPlaced)
            {
                q.Pick(out string use, out int count);
                for (int i = 0; i < count; i++) GhostSlot.TakeOne(use);
            }
        return true;
    }

    void UpdatePreviewPosition()
    {
        float scroll = GameInput.GetAxisRaw("Mouse ScrollWheel");
        if (Mathf.Abs(scroll) > 0.01f) currentRotationY += Mathf.Sign(scroll) * rotateStep;

        Camera cam = Cam;
        if (cam == null) return;
        Ray ray = new Ray(cam.transform.position, cam.transform.forward);
        float maxDist = recipe.maxPlaceDistance;
        Transform playerRoot = player != null ? player.transform : null;

        // 1. Snap points (frames, walls, roofs).
        snapTarget = null;
        if (recipe.snapType != SnapType.None)
        {
            foreach (RaycastHit h in Sorted(Physics.RaycastAll(ray, maxDist, ~0, QueryTriggerInteraction.Collide)))
            {
                SnapPoint sp = SnapPoint.Of(h.collider);
                if (sp == null || sp.Occupied || !sp.Fits(recipe)) continue;
                SnapTo(sp);
                return;
            }
            // standing inside a big snap target (a shelter frame): the ray starts inside it and doesn't report it
            foreach (Collider c in Physics.OverlapSphere(ray.GetPoint(1f), 0.05f, ~0, QueryTriggerInteraction.Collide))
            {
                SnapPoint sp = SnapPoint.Of(c);
                if (sp == null || sp.Occupied || !sp.Fits(recipe)) continue;
                SnapTo(sp);
                return;
            }
        }

        // 2. Ground.
        RaycastHit ground = default;
        bool found = false;
        foreach (RaycastHit h in Sorted(Physics.RaycastAll(ray, maxDist, groundLayer, QueryTriggerInteraction.Ignore)))
        {
            if (playerRoot != null && h.collider.transform.IsChildOf(playerRoot)) continue;
            if (h.collider.attachedRigidbody != null && !h.collider.attachedRigidbody.isKinematic) continue; // not on loose items
            ground = h;
            found = true;
            break;
        }
        if (!found)
        {
            currentPreview.SetActive(false);
            canPlace = false;
            invalidReason = "Aim at the ground closer to you";
            return;
        }

        currentPreview.SetActive(true);
        Quaternion rot = Quaternion.Euler(0f, currentRotationY, 0f);
        currentPreview.transform.SetPositionAndRotation(ground.point, rot);

        if (recipe.snapType != SnapType.None)
        {
            SetValid(false, recipe.snapType == SnapType.Roof ? "Aim at a finished shelter frame (build the frame first)"
                                                             : $"Aim at a {recipe.snapType} snap point of a built frame");
            return;
        }
        if (Vector3.Angle(ground.normal, Vector3.up) > recipe.maxSlope) { SetValid(false, "Too steep"); return; }

        // 3. Is the space free? (ignores the ground itself, the player and see-through blueprints)
        Vector3 half = recipe.clearanceHalfSize;
        Vector3 center = ground.point + Vector3.up * (half.y + 0.05f);
        foreach (Collider c in Physics.OverlapBox(center, half, rot, obstacleLayer, QueryTriggerInteraction.Ignore))
        {
            if (c == ground.collider) continue;
            if (playerRoot != null && c.transform.IsChildOf(playerRoot)) continue;
            if (c is TerrainCollider) continue;
            SetValid(false, $"Blocked by {c.name}");
            return;
        }
        SetValid(true, null);
    }

    void SetValid(bool ok, string reason)
    {
        if (ok != paintedValid)
        {
            BuildMaterials.Paint(currentPreview, ok ? BuildMaterials.Valid : BuildMaterials.Invalid);
            paintedValid = ok;
        }
        canPlace = ok;
        invalidReason = reason;
    }

    /// <summary>Highlights the blueprint piece you look at and remembers it for the hint.</summary>
    void UpdateHoveredSlot()
    {
        GhostSlot slot = null;
        Camera cam = Cam;
        if (cam != null && Cursor.lockState == CursorLockMode.Locked)
        {
            if (player == null) player = FindAnyObjectByType<Cube_Player_Movement>();
            Ray ray = new Ray(cam.transform.position, cam.transform.forward);
            slot = GhostSlot.FindAimed(ray, hintRange, player != null ? player.transform : null);
        }
        if (slot != hoveredSlot)
        {
            if (hoveredSlot != null) hoveredSlot.SetHovered(false);
            hoveredSlot = slot;
            if (hoveredSlot != null) hoveredSlot.SetHovered(true);
        }
    }

    void SnapTo(SnapPoint sp)
    {
        snapTarget = sp;
        SnapPoint.Option o = sp.For(recipe);
        UsePreview(o != null && o.previewPrefab != null ? o.previewPrefab : recipe.previewPrefab);
        currentPreview.SetActive(true);
        currentPreview.transform.SetPositionAndRotation(sp.transform.position, sp.transform.rotation);
        SetValid(true, null);
    }

    static RaycastHit[] Sorted(RaycastHit[] hits)
    {
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        return hits;
    }

    void OnGUI()
    {
        if (MenuHud.CinematicHidden) return;
        if (hintStyle == null)
        {
            hintStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, wordWrap = true };
        }
        float k = Screen.height / 1080f;
        hintStyle.fontSize = Mathf.RoundToInt(20 * k);
        Rect line = new Rect(Screen.width * 0.2f, Screen.height * 0.58f, Screen.width * 0.6f, 34f * k);

        string text = null;
        if (IsPlacing)
        {
            text = canPlace ? $"{recipe.recipeName}: left click to place   (wheel rotate, right click cancel)"
                            : (invalidReason ?? "Can't place here");
        }
        else if (hoveredSlot != null)
        {
            int have = GhostSlot.CountAvailable(hoveredSlot.requiredItemID);
            var building = hoveredSlot.GetComponentInParent<GhostBuilding>();
            string progress = building != null ? $"   [{building.FilledCount}/{building.SlotCount}]" : "";
            text = $"F: add {hoveredSlot.requiredItemID}  (you have {have}){progress}";
        }
        if (text != null) DrawShadowed(line, text);

        if (message != null && Time.unscaledTime < messageUntil)
        {
            // grows downwards for long / multi-line messages (the radio script has two lines)
            float h = Mathf.Max(line.height, hintStyle.CalcHeight(new GUIContent(message), line.width) + 6f * k);
            DrawShadowed(new Rect(line.x, line.y + 40f * k, line.width, h), message);
        }
    }

    void DrawShadowed(Rect r, string text)
    {
        Color c = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, 0.8f);
        GUI.Label(new Rect(r.x + 2f, r.y + 2f, r.width, r.height), text, hintStyle);
        GUI.color = Color.white;
        GUI.Label(r, text, hintStyle);
        GUI.color = c;
    }
}

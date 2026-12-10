using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A finished shelter (frame + leaf roof). Built from the crafting menu (B > Shelter) in two steps, like Green Hell:
/// first the frame blueprint (sticks, bamboo or wood), then leaves on the roof (palm or banana).
///
///   Keeps Rain Off  standing under the roof keeps you dry (see RainExposure).
///   Can Sleep       F > Sleep: skips to the next morning (or rests a few hours by day), refills stamina, heals a bit,
///                   and you get hungry / thirsty for the time that passed.
///   Can Save        F > Save Game (SaveSystem). F9 loads the last save.
///   Durability      wears out over the in-game days, faster in rain. F > Repair with a Palm Leaf or a Banana Leaf.
///                   At zero the roof falls apart and only the frame is left (fill its leaves again).
/// </summary>
public class ShelterObject : MonoBehaviour, IInteractable
{
    [Header("Shelter")]
    public string shelterName = "Shelter";
    [Tooltip("Name of this prefab in Resources/Building/Shelters (used to rebuild it when a save is loaded).")]
    public string saveId = "";
    public bool keepsRainOff = true;
    public bool canSleep = false;
    public bool canSave = false;

    [Header("Durability")]
    [Tooltip("How many in-game days (day + night) it lasts in dry weather.")]
    [Min(0.05f)] public float durabilityDays = 3f;
    [Tooltip("It wears this many times faster while it rains.")]
    [Min(1f)] public float rainWearMultiplier = 2f;
    [Tooltip("For wear, one in-game day counts as at least this many real minutes (so a very fast test day/night cycle can't wreck shelters in seconds).")]
    [Min(1f)] public float minDayMinutes = 20f;
    [Range(0f, 1f)] public float durability = 1f;
    [Tooltip("What is left when it falls apart (the frame with an empty leaf blueprint). Empty = nothing is left.")]
    public GameObject brokenPrefab;
    [Tooltip("Item used to repair it, and how much one item repairs (0..1). Several: \"Palm Leaf / Banana Leaf\".")]
    public string repairItem = "Palm Leaf / Banana Leaf";
    [Range(0.05f, 1f)] public float repairAmount = 0.35f;

    [Header("Area under the roof (local, filled in by the setup tool)")]
    public Vector3 coverCenter = new Vector3(0f, 1f, 0f);
    public Vector3 coverHalfSize = new Vector3(1.5f, 1f, 1.5f);

    [Header("Sleeping")]
    [Tooltip("Hours of rest when you sleep during the day.")]
    [Min(0.5f)] public float dayRestHours = 3f;
    [Tooltip("Health healed by a full night of sleep.")]
    public float healPerNight = 30f;
    [Tooltip("Hunger and water lost by a full night of sleep.")]
    public float hungerPerNight = 20f, waterPerNight = 25f;

    static readonly List<ShelterObject> all = new List<ShelterObject>();
    public static IReadOnlyList<ShelterObject> All => all;

    bool menuOpen, sleeping;
    int savePage;        // 0 = the shelter menu, 1 = pick a save slot, 2 = "overwrite slot N?"
    int saveSlot;
    float fade;
    CursorLockMode cursorBefore;
    bool cursorVisibleBefore;
    GUIStyle box, title, button;
    static WeatherController weather;
    static DayNightCycle dayNight;

    void OnEnable() => all.Add(this);
    void OnDisable() { all.Remove(this); if (menuOpen) CloseMenu(); }

    /// <summary>Is this point under the roof of a shelter that keeps the rain off?</summary>
    public static bool IsSheltered(Vector3 point)
    {
        foreach (ShelterObject s in all)
        {
            if (s == null || !s.keepsRainOff) continue;
            Vector3 p = s.transform.InverseTransformPoint(point) - s.coverCenter;
            Vector3 h = s.coverHalfSize;
            if (Mathf.Abs(p.x) <= h.x && Mathf.Abs(p.y) <= h.y && Mathf.Abs(p.z) <= h.z) return true;
        }
        return false;
    }

    public static float RainNow()
    {
        if (weather == null) weather = FindAnyObjectByType<WeatherController>();
        return weather != null && weather.Current != null ? weather.Current.rainIntensity : 0f;
    }

    float DaySeconds()
    {
        if (dayNight == null) dayNight = FindAnyObjectByType<DayNightCycle>();
        return Mathf.Max(dayNight != null ? dayNight.FullDaySeconds : 30f * 60f, minDayMinutes * 60f);
    }

    void Update()
    {
        Wear(Time.deltaTime);
        if (menuOpen && (GameInput.GetKeyDown(KeyCode.Escape) || GameInput.GetKeyDown(KeyCode.Tab))) CloseMenu();
    }

    /// <summary>Wears it for this many seconds of game time.</summary>
    public void Wear(float seconds)
    {
        if (durability <= 0f) return;
        float k = Mathf.Lerp(1f, rainWearMultiplier, Mathf.Clamp01(RainNow()));
        durability -= seconds * k / (durabilityDays * DaySeconds());
        if (durability <= 0f) FallApart();
    }

    void FallApart()
    {
        durability = 0f;
        if (brokenPrefab != null)
        {
            GameObject left = Instantiate(brokenPrefab, transform.position, transform.rotation);
            left.name = brokenPrefab.name;
            GhostBuilding.CopyLooks(gameObject, left);   // a bamboo frame stays bamboo
        }
        BuildingPlacer.ShowMessage($"Your {shelterName} fell apart: add new leaves to the roof", 4f);
        Destroy(gameObject);
    }

    // ------------------------------------------------------------------ menu (F)

    public void Interact(Cube_Player_Movement player)
    {
        if (sleeping || InventoryUI.AnyOpen) return;
        menuOpen = true;
        savePage = 0;
        InventoryUI.OtherMenuOpen = true;
        cursorBefore = Cursor.lockState;
        cursorVisibleBefore = Cursor.visible;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    void CloseMenu()
    {
        if (!menuOpen) return;
        menuOpen = false;
        InventoryUI.OtherMenuOpen = false;
        Cursor.lockState = cursorBefore == CursorLockMode.None ? CursorLockMode.Locked : cursorBefore;
        Cursor.visible = cursorBefore == CursorLockMode.None ? false : cursorVisibleBefore;
    }

    void Repair()
    {
        if (durability >= 0.999f) { BuildingPlacer.ShowMessage("It doesn't need repairing"); return; }
        if (!GhostSlot.TakeOne(repairItem)) { BuildingPlacer.ShowMessage($"You need a {string.Join(" or a ", GhostSlot.Options(repairItem))} to repair it"); return; }
        durability = Mathf.Min(1f, durability + repairAmount);
        SurvivalStats.SpendWork();
        BuildingPlacer.ShowMessage($"Repaired ({Mathf.RoundToInt(durability * 100f)}%)");
    }

    IEnumerator Sleep()
    {
        sleeping = true;
        CloseMenu();
        InventoryUI.OtherMenuOpen = true;   // no walking around while asleep
        for (fade = 0f; fade < 1f; fade += Time.unscaledDeltaTime / 1.2f) yield return null;
        fade = 1f;

        if (dayNight == null) dayNight = FindAnyObjectByType<DayNightCycle>();
        float hours;
        if (dayNight != null)
        {
            float now = dayNight.CycleProgress, wake = 0.02f;      // just after sunrise
            float pass = dayNight.IsNight || now < wake ? Mathf.Repeat(wake - now, 1f) : dayRestHours / 24f;
            dayNight.SetCycleProgress(now + pass);
            hours = pass * 24f;
            Wear(pass * DaySeconds());
        }
        else hours = 8f;

        var s = SurvivalStats.Instance;
        if (s != null && !s.IsDead)
        {
            float k = Mathf.Clamp01(hours / 9f);
            s.Rested();   // not tired any more (before Restore so the stamina refill isn't capped)
            s.Restore(-hungerPerNight * k, -waterPerNight * k, healPerNight * k, s.maxStamina);
        }
        var rain = FindAnyObjectByType<RainExposure>();
        if (rain != null) rain.wetness = 0f;   // you dry off while sleeping under a roof

        yield return new WaitForSecondsRealtime(0.8f);
        for (; fade > 0f; fade -= Time.unscaledDeltaTime / 1.2f) yield return null;
        fade = 0f;
        InventoryUI.OtherMenuOpen = false;
        sleeping = false;
        BuildingPlacer.ShowMessage($"You slept {Mathf.RoundToInt(hours)} hours", 3f);
    }

    void OnGUI()
    {
        if (fade > 0f)
        {
            Color c = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, fade);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = c;
        }
        if (!menuOpen) return;

        float k = Screen.height / 1080f;
        if (box == null)
        {
            box = new GUIStyle(GUI.skin.box);
            title = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            button = new GUIStyle(GUI.skin.button);
        }
        title.fontSize = Mathf.RoundToInt(26 * k);
        button.fontSize = Mathf.RoundToInt(20 * k);

        if (savePage > 0) { SaveSlotsGUI(k); return; }

        int rows = 2 + (canSleep ? 1 : 0) + (canSave ? 1 : 0) + (canSave ? 1 : 0);
        float w = 420f * k, bh = 52f * k, gap = 10f * k, h = 90f * k + rows * (bh + gap) + 40f * k;
        Rect r = new Rect((Screen.width - w) / 2f, (Screen.height - h) / 2f, w, h);
        GUI.Box(r, GUIContent.none, box);
        GUI.Box(r, GUIContent.none, box);
        GUI.Label(new Rect(r.x, r.y + 10f * k, w, 36f * k), shelterName, title);

        // durability bar
        Rect bar = new Rect(r.x + 30f * k, r.y + 56f * k, w - 60f * k, 18f * k);
        GUI.color = new Color(0f, 0f, 0f, 0.6f); GUI.DrawTexture(bar, Texture2D.whiteTexture);
        GUI.color = Color.Lerp(new Color(0.9f, 0.25f, 0.15f), new Color(0.35f, 0.85f, 0.3f), durability);
        GUI.DrawTexture(new Rect(bar.x, bar.y, bar.width * durability, bar.height), Texture2D.whiteTexture);
        GUI.color = Color.white;
        GUI.Label(new Rect(bar.x, bar.yMax, bar.width, 24f * k), $"Durability {Mathf.RoundToInt(durability * 100f)}%");

        float y = bar.yMax + 34f * k;
        Rect Row() { Rect b = new Rect(r.x + 30f * k, y, w - 60f * k, bh); y += bh + gap; return b; }
        bool night = dayNight != null ? dayNight.IsNight : (dayNight = FindAnyObjectByType<DayNightCycle>()) != null && dayNight.IsNight;
        if (canSleep && GUI.Button(Row(), night ? "Sleep until morning" : $"Rest {dayRestHours:0} hours", button)) StartCoroutine(Sleep());
        if (canSave && GUI.Button(Row(), "Save game", button)) savePage = 1;   // pick one of the 5 save slots
        if (canSave && GUI.Button(Row(), SaveSystem.HasSave() ? "Load last save" : "Load last save (none yet)", button))
        { if (SaveSystem.HasSave()) { CloseMenu(); SaveSystem.Load(); } }
        if (GUI.Button(Row(), $"Repair (1 {repairItem}, you have {GhostSlot.CountAvailable(repairItem)})", button)) Repair();
        if (GUI.Button(Row(), "Close", button)) CloseMenu();
    }

    /// <summary>The 5 save slots: click one to save there (a used one asks first). Shelter saves only go in slots.</summary>
    void SaveSlotsGUI(float k)
    {
        string scene = gameObject.scene.name;
        float w = 520f * k, bh = 52f * k, gap = 10f * k;
        int rows = savePage == 1 ? SaveSystem.SlotCount + 1 : 2;
        float h = 80f * k + rows * (bh + gap) + (savePage == 2 ? 40f * k : 20f * k);
        Rect r = new Rect((Screen.width - w) / 2f, (Screen.height - h) / 2f, w, h);
        GUI.Box(r, GUIContent.none, box);
        GUI.Box(r, GUIContent.none, box);
        float y = r.y + 70f * k;
        Rect Row() { Rect b = new Rect(r.x + 30f * k, y, w - 60f * k, bh); y += bh + gap; return b; }

        if (savePage == 1)
        {
            GUI.Label(new Rect(r.x, r.y + 14f * k, w, 40f * k), "Save game: pick a slot", title);
            for (int i = 1; i <= SaveSystem.SlotCount; i++)
            {
                bool used = SaveSystem.SlotInfo(scene, i, out string at, out _);
                if (!GUI.Button(Row(), used ? $"Slot {i}     {at}" : $"Slot {i}     (empty)", button)) continue;
                saveSlot = i;
                if (used) savePage = 2;
                else { CloseMenu(); SaveSystem.SaveToSlot(i); }
            }
            if (GUI.Button(Row(), "Back", button)) savePage = 0;
        }
        else
        {
            GUI.Label(new Rect(r.x, r.y + 14f * k, w, 40f * k), $"Overwrite slot {saveSlot}?", title);
            GUI.Label(new Rect(r.x + 30f * k, r.y + 50f * k, w - 60f * k, 24f * k), "The game saved there will be replaced.");
            y += 20f * k;
            if (GUI.Button(Row(), $"Yes, save in slot {saveSlot}", button)) { CloseMenu(); SaveSystem.SaveToSlot(saveSlot); }
            if (GUI.Button(Row(), "No", button)) savePage = 1;
        }
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.color = new Color(0.3f, 0.6f, 1f, 0.5f);
        Gizmos.DrawWireCube(coverCenter, coverHalfSize * 2f);
    }
}

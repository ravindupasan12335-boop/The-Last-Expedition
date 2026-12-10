using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Simple save game (one slot per scene), used by shelters (F > Save game) and loaded with F9 or from a shelter.
/// Saves: where the player is, health / hunger / water / stamina, the stackable inventory items (Stick x5, Stone x3...),
/// the time of day, the weather, and every finished shelter (with its durability).
/// Also: whether the crafting book was found, memory chips picked up, videos uploaded into the video camera and its battery charge.
/// Also: the tools in the 4 hand slots and in the bag (axe, spear, torch...) with their durability.
/// Also the story: radio / walkie-talkie quest keys (and the repaired radio parts), area quest keys, whether the
/// facility was found, voice lines already heard, and the autosave milestones (StoryAutoSave).
/// Not saved (yet): items lying in the world, unfinished blueprints, temple keys placed in their slots.
/// Files (Application.persistentDataPath; in a built game on Windows: %USERPROFILE%/AppData/LocalLow/[company]/[product]):
///   save_[scene].json          the AUTOSAVE: the timed auto-save (every AutoSaveMinutes) and the story auto-saves
///                              (StoryAutoSave milestones) both write here, each time over the last one.
///   save_[scene]_slot1..5.json the 5 SAVE SLOTS: only manual saves, made in a shelter (F > Save game > pick a slot).
/// Continue / "Load last save" / F9 / the death screen load whichever of these is newest. The main menu's
/// LOAD GAME lists the 5 slots.
/// In the Editor every file name starts with "editor_" (editor_save_[scene].json, editor_save_[scene]_slot1..5.json),
/// so Play-mode testing never leaves a save behind that makes a built game show RESUME on its first launch
/// (the editor and the built game share that folder on one PC).
/// Auto-save: every AutoSaveMinutes of play (set on the MainMenu component; 0 = off). Not while dead, paused or in the New Game intro.
/// </summary>
public static class SaveSystem
{
    [Serializable] class Stack { public string item; public int amount; }
    [Serializable] class Shelter { public string id; public Vector3 position; public Quaternion rotation; public float durability; }
    [Serializable] class Video { public string id, title, file, note; public bool heard; }
    [Serializable] class Tool { public string name; public bool axe, inBag; public int maxDurability, durability = -1; public float charge = -1f; }
    [Serializable] class Data
    {
        public string scene, savedAt;
        public Vector3 playerPosition; public Quaternion playerRotation;
        public float health, hunger, water, stamina, wetness;
        public float dayProgress = -1f; public int weather = -1;
        public List<Stack> items = new List<Stack>();
        public List<Tool> tools = new List<Tool>();
        public List<Shelter> shelters = new List<Shelter>();
        public List<string> chipsCarried = new List<string>();
        public List<Video> videos = new List<Video>();
        public float cameraCharge = -1f;
        public bool craftingUnlocked;
        public bool backpackUnlocked;
        public List<string> notesFound = new List<string>();
        // story
        public List<string> questKeys = new List<string>();
        public List<string> areaQuestKeys = new List<string>();
        public bool facilityDiscovered;
        public List<string> voicesHeard = new List<string>();
        public List<string> milestones = new List<string>();
    }

    static Data pending;

    /// <summary>Manual save slots (shelter saves). Slot 0 is the autosave.</summary>
    public const int SlotCount = 5;

    static string PathFor(string scene, int slot = 0) =>
        Path.Combine(Application.persistentDataPath,
            (Application.isEditor ? "editor_save_" : "save_") + scene + (slot > 0 ? "_slot" + slot : "") + ".json");

    /// <summary>Is there any save of the open scene (autosave or a slot)?</summary>
    public static bool HasSave() => HasSave(SceneManager.GetActiveScene().name);
    /// <summary>Is there any save of that scene (autosave or a slot)?</summary>
    public static bool HasSave(string scene) => LatestSlot(scene) >= 0;
    /// <summary>Is there something in this slot (0 = autosave, 1..5 = save slots)?</summary>
    public static bool HasSlot(string scene, int slot) => File.Exists(PathFor(scene, slot));
    /// <summary>Is at least one of the 5 manual save slots used?</summary>
    public static bool HasSlotSaves(string scene)
    {
        for (int i = 1; i <= SlotCount; i++) if (HasSlot(scene, i)) return true;
        return false;
    }

    /// <summary>The newest save of that scene: 0 = autosave, 1..5 = a slot, -1 = none.</summary>
    public static int LatestSlot(string scene)
    {
        int best = -1; DateTime bestTime = DateTime.MinValue;
        for (int i = 0; i <= SlotCount; i++)
        {
            string p = PathFor(scene, i);
            if (!File.Exists(p)) continue;
            DateTime w = File.GetLastWriteTimeUtc(p);
            if (best < 0 || w > bestTime) { best = i; bestTime = w; }
        }
        return best;
    }

    /// <summary>When that slot was saved ("2026-12-10 14:22"), its health share; false if the slot is empty.</summary>
    public static bool SlotInfo(string scene, int slot, out string savedAt, out float health)
    {
        savedAt = ""; health = 0f;
        string p = PathFor(scene, slot);
        if (!File.Exists(p)) return false;
        try
        {
            Data d = JsonUtility.FromJson<Data>(File.ReadAllText(p));
            savedAt = !string.IsNullOrEmpty(d.savedAt) ? d.savedAt : File.GetLastWriteTime(p).ToString("yyyy-MM-dd HH:mm");
            health = d.health;
        }
        catch { savedAt = File.GetLastWriteTime(p).ToString("yyyy-MM-dd HH:mm"); }
        return true;
    }

    /// <summary>Minutes of play between auto-saves (0 = off). Set from MainMenu's "Auto Save Minutes".</summary>
    public static float AutoSaveMinutes = 5f;

    /// <summary>Saves into the autosave (slot 0).</summary>
    public static bool Save() => Save("Game saved", 0);

    /// <summary>Saves with this message instead of "Game saved" (StoryAutoSave). Goes in the autosave, never in a slot.</summary>
    public static bool AutoSave(string message) => Save(message, 0);

    /// <summary>A manual save (shelter) into save slot 1..5.</summary>
    public static bool SaveToSlot(int slot)
    {
        slot = Mathf.Clamp(slot, 1, SlotCount);
        return Save($"Game saved in slot {slot}", slot);
    }

    static bool Save(string message, int slot)
    {
        var player = UnityEngine.Object.FindAnyObjectByType<Cube_Player_Movement>();
        if (player == null) { BuildingPlacer.ShowMessage("Can't save: no player"); return false; }
        var d = new Data { scene = SceneManager.GetActiveScene().name, savedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm") };
        d.playerPosition = player.transform.position;
        d.playerRotation = player.transform.rotation;
        var s = SurvivalStats.Instance;
        if (s != null) { d.health = s.health; d.hunger = s.hunger; d.water = s.water; d.stamina = s.stamina; }
        var wet = player.GetComponent<RainExposure>();
        if (wet != null) d.wetness = wet.wetness;
        var day = UnityEngine.Object.FindAnyObjectByType<DayNightCycle>();
        if (day != null) d.dayProgress = day.CycleProgress;
        var weather = UnityEngine.Object.FindAnyObjectByType<WeatherController>();
        if (weather != null) d.weather = (int)weather.currentWeather;
        var counter = UnityEngine.Object.FindAnyObjectByType<InventoryItemCounter>();
        if (counter != null)
            foreach (InventoryItemCounter.ItemStack st in counter.resources)
                if (st != null && st.amount > 0) d.items.Add(new Stack { item = st.itemName, amount = st.amount });
        var hotbar = UnityEngine.Object.FindAnyObjectByType<PlayerInventory>();
        if (hotbar != null)   // stacks sitting in hand slots (sticks x5...): the only place they can be without a backpack
            for (int i = 0; i < PlayerInventory.SlotCount; i++)
                if (!hotbar.IsSlotEmpty(i) && !hotbar.IsSlotHoldable(i))
                    d.items.Add(new Stack { item = hotbar.GetSlotName(i), amount = hotbar.GetSlotCount(i) });
        SaveTools(d, hotbar, counter);
        foreach (ShelterObject sh in ShelterObject.All)
            if (sh != null && !string.IsNullOrEmpty(sh.saveId))
                d.shelters.Add(new Shelter { id = sh.saveId, position = sh.transform.position, rotation = sh.transform.rotation, durability = sh.durability });
        foreach (MemoryChipObject c in MemoryChipObject.Carried) if (c != null) d.chipsCarried.Add(c.Id);
        foreach (VideoCameraObject.Recording r in VideoCameraObject.Library) d.videos.Add(new Video { id = r.id, title = r.title, file = r.file, note = r.note, heard = r.afterPlayed });
        var cam = UnityEngine.Object.FindAnyObjectByType<VideoCameraObject>(FindObjectsInactive.Include);
        if (cam != null) d.cameraCharge = cam.Charge;
        d.craftingUnlocked = CraftingBookObject.Unlocked;
        d.backpackUnlocked = BackpackObject.Unlocked;
        d.notesFound.AddRange(NoteObject.FoundIds);
        d.questKeys.AddRange(RadioQuest.DoneKeys);
        d.areaQuestKeys.AddRange(AreaQuest.DoneKeys);
        d.facilityDiscovered = RadioQuestTracker.Discovered;
        foreach (SoundArea a in UnityEngine.Object.FindObjectsByType<SoundArea>(FindObjectsSortMode.None))
            if (a.kind == SoundArea.Kind.Voice && a.playOnce && a.Triggered) d.voicesHeard.Add(PathOf(a.transform));
        d.milestones.AddRange(StoryAutoSave.Reached);
        d.voicesHeard.AddRange(StoryVoice.SaidKeys);   // story voice lines already spoken
        try
        {
            File.WriteAllText(PathFor(d.scene, slot), JsonUtility.ToJson(d, true));
            BuildingPlacer.ShowMessage(message);
            AutoSaver.ResetTimer();
            return true;
        }
        catch (Exception e)
        {
            Debug.LogError("SaveSystem: could not save: " + e.Message);
            BuildingPlacer.ShowMessage("Could not save the game");
            return false;
        }
    }

    /// <summary>Reloads the scene and puts everything back the way it was saved.</summary>
    public static void Load() => LoadScene(SceneManager.GetActiveScene().name);

    /// <summary>Loads that scene and puts back its newest save (autosave or slot): Continue, F9, the death screen.</summary>
    public static void LoadScene(string scene) => LoadSlot(scene, LatestSlot(scene));

    /// <summary>Loads that scene and puts back the save in this slot (0 = autosave, 1..5 = save slots).</summary>
    public static void LoadSlot(string scene, int slot)
    {
        if (slot < 0) { BuildingPlacer.ShowMessage("No saved game yet: save in a shelter"); return; }
        string path = PathFor(scene, slot);
        if (!File.Exists(path)) { BuildingPlacer.ShowMessage("No saved game yet: save in a shelter"); return; }
        try { pending = JsonUtility.FromJson<Data>(File.ReadAllText(path)); }
        catch (Exception e) { Debug.LogError("SaveSystem: bad save file: " + e.Message); return; }
        InventoryUI.OtherMenuOpen = false;
        WakeUpIntro.SkipNext = true;   // a loaded game doesn't wake up on the beach again
        SceneManager.sceneLoaded -= Apply;
        SceneManager.sceneLoaded += Apply;
        SceneManager.LoadScene(scene);
    }

    static void Apply(Scene scene, LoadSceneMode mode)
    {
        SceneManager.sceneLoaded -= Apply;
        Data d = pending;
        pending = null;
        if (d == null) return;
        // The story first, before any Start() runs: the generator lights, the walkie-talkie lock etc. read it there.
        GameProgress.ResetForNewGame();
        RadioQuest.Restore(d.questKeys);
        AreaQuest.ResetProgress(d.areaQuestKeys);
        RadioQuestTracker.SetDiscovered(d.facilityDiscovered || (d.questKeys != null && d.questKeys.Count > 0));
        StoryAutoSave.ResetMilestones(d.milestones);
        StoryVoice.Restore(d.voicesHeard);
        if (d.voicesHeard != null)
            foreach (SoundArea a in UnityEngine.Object.FindObjectsByType<SoundArea>(FindObjectsSortMode.None))
                if (d.voicesHeard.Contains(PathOf(a.transform))) a.HoldBack();   // heard before saving: not again
        RerunStartupHooks();
        var helper = new GameObject("Save Loader").AddComponent<SaveLoader>();
        helper.Run(() => ApplyNow(d));   // one frame later, when every Awake / Start has run
    }

    /// Unity runs "after scene load" startup code only once per Play. A reloaded scene needs it again
    /// (Building System, Survival Stats, Rain Exposure...); each of them only adds what is missing.
    static void RerunStartupHooks()
    {
        foreach (Type type in typeof(SaveSystem).Assembly.GetTypes())
            foreach (var m in type.GetMethods(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic))
            {
                var a = (RuntimeInitializeOnLoadMethodAttribute)Attribute.GetCustomAttribute(m, typeof(RuntimeInitializeOnLoadMethodAttribute));
                if (a == null || a.loadType != RuntimeInitializeLoadType.AfterSceneLoad || m.GetParameters().Length != 0) continue;
                try { m.Invoke(null, null); }
                catch (Exception e) { Debug.LogWarning($"SaveSystem: {type.Name}.{m.Name} after load: {e.InnerException?.Message ?? e.Message}"); }
            }
    }

    static void ApplyNow(Data d)
    {
        var player = UnityEngine.Object.FindAnyObjectByType<Cube_Player_Movement>();
        if (player != null)
        {
            if (player.TryGetComponent(out Rigidbody rb)) { rb.position = d.playerPosition; rb.rotation = d.playerRotation; rb.linearVelocity = Vector3.zero; }
            player.transform.SetPositionAndRotation(d.playerPosition, d.playerRotation);
            var wet = player.GetComponent<RainExposure>();
            if (wet != null) wet.wetness = d.wetness;
        }
        var s = SurvivalStats.Instance;
        if (s != null) { s.health = d.health; s.hunger = d.hunger; s.water = d.water; s.stamina = d.stamina; }
        var day = UnityEngine.Object.FindAnyObjectByType<DayNightCycle>();
        if (day != null && d.dayProgress >= 0f) day.SetCycleProgress(d.dayProgress);
        var weather = UnityEngine.Object.FindAnyObjectByType<WeatherController>();
        if (weather != null && d.weather >= 0) weather.SetWeather((WeatherType)d.weather, true);
        // The backpack first: without it the items go into the hand slots instead of the bag.
        BackpackObject.SetUnlocked(d.backpackUnlocked);
        var counter = UnityEngine.Object.FindAnyObjectByType<InventoryItemCounter>();
        if (counter != null)
        {
            foreach (string name in new List<string>(counter.BagItemNames)) counter.SetItem(name, 0);
            foreach (Stack st in d.items) counter.AddItem(st.item, st.amount);
        }
        LoadTools(d, player, counter);
        // memory chips and the videos already uploaded into the camera
        MemoryChipObject.Carried.Clear();
        VideoCameraObject.Library.Clear();
        foreach (Video v in d.videos)
        {
            MemoryChipObject c = MemoryChipObject.Find(v.id);
            if (c != null)
            {
                c.Collect(false);
                MemoryChipObject.Carried.Remove(c);
                VideoCameraObject.AddToLibrary(c, false);
            }
            else VideoCameraObject.Library.Add(new VideoCameraObject.Recording { id = v.id, title = v.title, file = v.file, note = v.note, isNew = false });
            var rec = VideoCameraObject.Library.Find(x => x.id == v.id);
            if (rec != null) rec.afterPlayed = v.heard;   // the after-watching sound doesn't play twice
        }
        foreach (string id in d.chipsCarried) { MemoryChipObject c = MemoryChipObject.Find(id); if (c != null) c.Collect(false); }
        var cam = UnityEngine.Object.FindAnyObjectByType<VideoCameraObject>(FindObjectsInactive.Include);
        if (cam != null && d.cameraCharge >= 0f) cam.Charge = d.cameraCharge;
        if (d.craftingUnlocked) CraftingBookObject.Unlock();
        NoteObject.RestoreFound(d.notesFound);
        RestoreRepairs();
        foreach (Shelter sh in d.shelters)
        {
            var prefab = Resources.Load<GameObject>("Building/Shelters/" + sh.id);
            if (prefab == null) { Debug.LogWarning("SaveSystem: no shelter prefab Resources/Building/Shelters/" + sh.id); continue; }
            GameObject g = UnityEngine.Object.Instantiate(prefab, sh.position, sh.rotation);
            g.name = prefab.name;
            if (g.TryGetComponent(out ShelterObject so)) so.durability = sh.durability;
        }
        BuildingPlacer.ShowMessage("Game loaded (" + d.savedAt + ")", 3f);
    }

    /// <summary>The radio quest's repaired parts look repaired again (panel off, new wires, lever pulled...).</summary>
    static void RestoreRepairs()
    {
        foreach (RadioRepairStep s in UnityEngine.Object.FindObjectsByType<RadioRepairStep>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (s.Done) s.ShowDone();
    }

    static string PathOf(Transform t)
    {
        string p = t.name;
        for (Transform x = t.parent; x != null; x = x.parent) p = x.name + "/" + p;
        return p;
    }

    // ------------------------------------------------------------------ tools (hand slots + bag)

    static void SaveTools(Data d, PlayerInventory hotbar, InventoryItemCounter counter)
    {
        if (hotbar != null)
            for (int i = 0; i < PlayerInventory.SlotCount; i++)
            {
                if (!hotbar.IsSlotHoldable(i)) continue;
                LiftableObject it = hotbar.GetSlotItem(i);
                if (it == null) d.tools.Add(new Tool { name = "Axe", axe = true });   // the stone axe (view model)
                else d.tools.Add(ToolOf(it, false));
            }
        if (counter != null)
            foreach (GameObject g in counter.AllCarriedObjects())
                if (g.TryGetComponent(out LiftableObject l)) d.tools.Add(ToolOf(l, true));
    }

    static Tool ToolOf(LiftableObject l, bool inBag)
    {
        var t = new Tool { name = l.objectName, inBag = inBag, maxDurability = l.maxDurability, durability = l.durability };
        if (l.TryGetComponent(out tourchObject flashlight)) t.charge = flashlight.Charge;   // flashlight battery
        return t;
    }

    /// <summary>
    /// Gives the saved tools back. The reloaded scene's own copy is used when there is one (it was picked up before
    /// saving, so it mustn't lie in the world twice); otherwise a new one is made from its crafting recipe / item prefab.
    /// Bag tools: their count is already back (the bag stacks); this adds the real object behind it.
    /// </summary>
    static void LoadTools(Data d, Cube_Player_Movement player, InventoryItemCounter counter)
    {
        var inv = UnityEngine.Object.FindAnyObjectByType<PlayerInventory>();
        if (inv == null || d.tools == null) return;
        var used = new HashSet<LiftableObject>();
        foreach (Tool t in d.tools)
        {
            if (t.axe)
            {
                HandHeldItem axe = UnityEngine.Object.FindAnyObjectByType<HandHeldItem>();
                if (axe != null) inv.TryPickUpAxe(axe);
                continue;
            }
            LiftableObject obj = SceneCopy(t.name, used) ?? Spawn(t.name, player);
            if (obj == null) { Debug.LogWarning("SaveSystem: can't give back the tool " + t.name); continue; }
            used.Add(obj);
            if (t.charge >= 0f && obj.TryGetComponent(out tourchObject flashlight)) flashlight.Charge = t.charge;
            if (t.maxDurability > 0) { obj.maxDurability = t.maxDurability; obj.durability = Mathf.Clamp(t.durability, 0, t.maxDurability); }
            if (t.inBag && counter != null)
            {
                obj.gameObject.SetActive(false);
                counter.RegisterCarriedObject(t.name, obj.gameObject);
            }
            else if (!inv.TryPickUp(obj)) Debug.LogWarning("SaveSystem: no room for the tool " + t.name);
        }
        inv.PutAwayActive();
    }

    static LiftableObject SceneCopy(string name, HashSet<LiftableObject> used)
    {
        foreach (LiftableObject l in UnityEngine.Object.FindObjectsByType<LiftableObject>(FindObjectsSortMode.None))
            if (!used.Contains(l) && !l.IsHeld && l.objectName == name) return l;
        return null;
    }

    static LiftableObject Spawn(string name, Cube_Player_Movement player)
    {
        GameObject prefab = null;
        foreach (BuildRecipe r in Resources.LoadAll<BuildRecipe>("Building/Recipes"))
        {
            if (r == null || r.resultPrefab == null) continue;
            var l = r.resultPrefab.GetComponentInChildren<LiftableObject>();
            if ((l != null && l.objectName == name) || r.resultPrefab.name == name) { prefab = r.resultPrefab; break; }
        }
        if (prefab == null) { InventoryItemData data = InventoryItemData.Find(name); if (data != null) prefab = data.worldPrefab; }
        if (prefab == null) return null;
        Vector3 at = player != null ? player.transform.position + Vector3.up * 1.5f : Vector3.zero;
        GameObject g = UnityEngine.Object.Instantiate(prefab, at, Quaternion.identity);
        g.name = prefab.name;
        return g.GetComponentInChildren<LiftableObject>();
    }

    /// <summary>Runs something one frame later, then removes itself.</summary>
    class SaveLoader : MonoBehaviour
    {
        Action job;
        public void Run(Action a) => job = a;
        System.Collections.IEnumerator Start()
        {
            yield return null;
            job?.Invoke();
            Destroy(gameObject);
        }
    }

    /// <summary>Saves every AutoSaveMinutes of real play time (not while paused, dead or in the New Game intro).</summary>
    class AutoSaver : MonoBehaviour
    {
        static float timer;
        public static void ResetTimer() => timer = 0f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => timer = 0f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            if (UnityEngine.Object.FindAnyObjectByType<AutoSaver>() != null) return;
            var go = new GameObject("Auto Saver");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<AutoSaver>();
        }

        Cube_Player_Movement player;
        float nextPlayerLook;

        void Update()
        {
            if (AutoSaveMinutes <= 0f || Time.timeScale <= 0f) return;            // off, or paused
            if (GameLoader.Busy || CutscenePlayer.IsPlaying) return;               // New Game intro
            if (player == null && Time.unscaledTime >= nextPlayerLook)   // (a scene search: not every frame)
            {
                nextPlayerLook = Time.unscaledTime + 1f;
                player = UnityEngine.Object.FindAnyObjectByType<Cube_Player_Movement>();
            }
            if (player == null) { timer = 0f; return; }   // main menu
            var s = SurvivalStats.Instance;
            if (s != null && s.IsDead) return;
            timer += Time.unscaledDeltaTime;
            if (timer >= AutoSaveMinutes * 60f) Save("Game auto-saved", 0);
        }
    }

    // F9 = load the last save (anywhere, also after dying).
    class Hotkeys : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            if (UnityEngine.Object.FindAnyObjectByType<Hotkeys>() != null) return;
            var go = new GameObject("Save Hotkeys");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<Hotkeys>();
        }

        void Update()
        {
            if (GameInput.GetKeyDown(KeyCode.F9)) Load();
        }
    }
}

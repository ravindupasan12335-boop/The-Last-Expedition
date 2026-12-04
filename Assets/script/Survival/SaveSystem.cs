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
/// Not saved (yet): hand / hotbar tools, items lying in the world, unfinished blueprints.
/// File: Application.persistentDataPath/save_[scene].json
/// </summary>
public static class SaveSystem
{
    [Serializable] class Stack { public string item; public int amount; }
    [Serializable] class Shelter { public string id; public Vector3 position; public Quaternion rotation; public float durability; }
    [Serializable] class Video { public string id, title, file, note; }
    [Serializable] class Data
    {
        public string scene, savedAt;
        public Vector3 playerPosition; public Quaternion playerRotation;
        public float health, hunger, water, stamina, wetness;
        public float dayProgress = -1f; public int weather = -1;
        public List<Stack> items = new List<Stack>();
        public List<Shelter> shelters = new List<Shelter>();
        public List<string> chipsCarried = new List<string>();
        public List<Video> videos = new List<Video>();
        public float cameraCharge = -1f;
        public bool craftingUnlocked;
        public bool backpackUnlocked;
        public List<string> notesFound = new List<string>();
    }

    static Data pending;

    static string PathFor(string scene) => Path.Combine(Application.persistentDataPath, "save_" + scene + ".json");
    public static bool HasSave() => File.Exists(PathFor(SceneManager.GetActiveScene().name));

    public static bool Save()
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
        foreach (ShelterObject sh in ShelterObject.All)
            if (sh != null && !string.IsNullOrEmpty(sh.saveId))
                d.shelters.Add(new Shelter { id = sh.saveId, position = sh.transform.position, rotation = sh.transform.rotation, durability = sh.durability });
        foreach (MemoryChipObject c in MemoryChipObject.Carried) if (c != null) d.chipsCarried.Add(c.Id);
        foreach (VideoCameraObject.Recording r in VideoCameraObject.Library) d.videos.Add(new Video { id = r.id, title = r.title, file = r.file, note = r.note });
        var cam = UnityEngine.Object.FindAnyObjectByType<VideoCameraObject>(FindObjectsInactive.Include);
        if (cam != null) d.cameraCharge = cam.Charge;
        d.craftingUnlocked = CraftingBookObject.Unlocked;
        d.backpackUnlocked = BackpackObject.Unlocked;
        d.notesFound.AddRange(NoteObject.FoundIds);
        try
        {
            File.WriteAllText(PathFor(d.scene), JsonUtility.ToJson(d, true));
            BuildingPlacer.ShowMessage("Game saved");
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
    public static void Load()
    {
        string scene = SceneManager.GetActiveScene().name, path = PathFor(scene);
        if (!File.Exists(path)) { BuildingPlacer.ShowMessage("No saved game yet: save in a shelter"); return; }
        try { pending = JsonUtility.FromJson<Data>(File.ReadAllText(path)); }
        catch (Exception e) { Debug.LogError("SaveSystem: bad save file: " + e.Message); return; }
        InventoryUI.OtherMenuOpen = false;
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
        }
        foreach (string id in d.chipsCarried) { MemoryChipObject c = MemoryChipObject.Find(id); if (c != null) c.Collect(false); }
        var cam = UnityEngine.Object.FindAnyObjectByType<VideoCameraObject>(FindObjectsInactive.Include);
        if (cam != null && d.cameraCharge >= 0f) cam.Charge = d.cameraCharge;
        if (d.craftingUnlocked) CraftingBookObject.Unlock();
        NoteObject.RestoreFound(d.notesFound);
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

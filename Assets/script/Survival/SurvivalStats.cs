using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// The player's survival bars: Health, Hunger (food), Water and Stamina (0..max), shown on the PlayerStatusHUD.
///
///   Hunger / Water   drain to zero over "Hunger Drain Minutes" / "Water Drain Minutes" (faster while sprinting).
///                    Eat / drink items (InventoryItemData: Hunger Restore / Water Restore) to fill them again.
///   Health           goes down while Hunger or Water is empty (per second values below), and slowly heals
///                    while both are well fed. Medicine items (Health Restore) heal it.
///   Sick             (raw meat and other bad food) for a while: health slowly drops (never below Sick Min Health),
///                    hunger / water drain faster, no health regen, slower stamina. Herbs / medicine cure it.
///   Poisoned         snake bites / venom: health drops for a while (HUD poison icon, also shown while food-sick).
///   Burning          standing in a lit campfire, fire traps: health drops for a few seconds (HUD fire icon).
///   Electrocuted     electric traps: health drops for a few seconds (HUD electricity icon).
///   Cold / Tired     soaked by the rain (RainExposure) or too long without sleep: NO health loss, stamina is
///                    held lower (it drains down to a cap and can't refill past it). Sleep or dry off to fix it.
///   Stamina          used by sprinting, jumping, swinging / stabbing / throwing (fighting) and work
///                    (building, crafting); it refills after a short rest. Empty = you can't sprint or swing.
///
/// Created on the player automatically at Play if it isn't there. Other scripts: SurvivalStats.Instance.
/// </summary>
[DisallowMultipleComponent]
public class SurvivalStats : MonoBehaviour
{
    [Header("Maximums")]
    [Min(1f)] public float maxHealth = 100f;
    [Min(1f)] public float maxHunger = 100f;
    [Min(1f)] public float maxWater = 100f;
    [Min(1f)] public float maxStamina = 100f;

    [Header("Current (change live to test)")]
    public float health = 100f;
    public float hunger = 100f;
    public float water = 100f;
    public float stamina = 100f;

    [Header("Hunger & Water drain")]
    [Tooltip("Minutes for a full hunger bar to drain to zero.")]
    [Min(0.1f)] public float hungerDrainMinutes = 35.7f;    // balance spec: -2.8 / min idle
    [Tooltip("Minutes for a full water bar to drain to zero.")]
    [Min(0.1f)] public float waterDrainMinutes = 25f;       // balance spec: -4.0 / min idle
    [Tooltip("Hunger drains this many times faster while sprinting (spec: -4.0 / min = x1.43).")]
    [Min(1f)] public float sprintDrainMultiplier = 1.43f;
    [Tooltip("Water drains this many times faster while sprinting (spec: -6.0 / min = x1.5).")]
    [Min(1f)] public float waterSprintDrainMultiplier = 1.5f;

    [Header("Health")]
    [Tooltip("Health lost per second while the hunger bar is empty.")]
    [Min(0f)] public float starvingDamagePerSecond = 2f / 60f;     // spec: -2.0 HP / min
    [Tooltip("Health lost per second while the water bar is empty.")]
    [Min(0f)] public float thirstDamagePerSecond = 3.5f / 60f;     // spec: -3.5 HP / min
    [Tooltip("Health gained per second while hunger and water are both above Regen Above.")]
    [Min(0f)] public float healthRegenPerSecond = 0.5f / 60f;      // spec: +0.5 HP / min
    [Range(0f, 1f)] public float regenAbove = 0.75f;

    [Header("Stamina")]
    [Tooltip("Stamina used per second while sprinting.")]
    [Min(0f)] public float sprintCostPerSecond = 8f;    // spec: -8 SP / sec
    [Min(0f)] public float jumpCost = 8f;
    [Tooltip("Light attack: spear thrust, axe / machete swing (spec: -10 SP).")]
    [Min(0f)] public float attackCost = 10f;
    [Tooltip("Heavy attack: Fire Axe swing (spec: -22 SP).")]
    [Min(0f)] public float heavyAttackCost = 22f;
    [Min(0f)] public float throwCost = 10f;
    [Tooltip("Filling a blueprint piece, crafting (work).")]
    [Min(0f)] public float workCost = 4f;
    [Tooltip("Stamina refilled per second while resting.")]
    [Min(0f)] public float staminaRegenPerSecond = 12f;  // spec: +12 SP / sec
    [Tooltip("Seconds without using stamina before it refills.")]
    [Min(0f)] public float staminaRegenDelay = 1.2f;
    [Tooltip("Ran out completely: seconds before it starts refilling (spec: 2.5 s exhaustion lockout).")]
    [Min(0f)] public float exhaustedLockout = 2.5f;
    [Tooltip("Stamina regen is slower when hungry / thirsty (x this at empty bars).")]
    [Range(0f, 1f)] public float regenWhenStarving = 0.4f;
    [Tooltip("After running out, stamina must refill to this much before you can sprint again.")]
    [Min(0f)] public float sprintAgainAt = 20f;

    [Header("Food sickness (raw meat...)")]
    [Tooltip("Seconds of sickness left (0 = well). Change live to test.")]
    [Min(0f)] public float sickTimeLeft;
    [Tooltip("Health lost per second while sick.")]
    [Min(0f)] public float sickDamagePerSecond = 4f / 60f;   // spec poison tier 2 (raw meat): -4 HP / min; food items can set their own
    [Tooltip("Sickness alone never takes health below this (it makes you weak, it doesn't kill you).")]
    [Min(0f)] public float sickMinHealth = 10f;
    [Tooltip("Hunger and water drain this many times faster while sick (the spec uses Sick Water Per Minute instead).")]
    [Min(1f)] public float sickDrainMultiplier = 1f;
    [Tooltip("Extra water lost per minute while sick (spec tier 2: -5 / min); food items can set their own.")]
    [Min(0f)] public float sickWaterPerMinute = 5f;
    [Tooltip("Stamina refills this much slower while sick (x this).")]
    [Range(0f, 1f)] public float sickStaminaRegen = 0.5f;
    [Tooltip("Sickness can't pile up past this many seconds.")]
    [Min(1f)] public float maxSickSeconds = 600f;
    [Tooltip("Reminder message every this many seconds while sick.")]
    [Min(1f)] public float sickReminderEvery = 25f;

    [Header("Poison (snake bites, venom)")]
    [Min(0f)] public float poisonTimeLeft;
    [Tooltip("Spec poison tier 2 (snake bite): -4 HP / min.")]
    [Min(0f)] public float poisonDamagePerSecond = 4f / 60f;
    [Tooltip("Water lost per minute while poisoned (spec: -5 / min).")]
    [Min(0f)] public float poisonWaterPerMinute = 5f;
    [Min(1f)] public float maxPoisonSeconds = 600f;

    [Header("Burning (fire)")]
    [Min(0f)] public float burnTimeLeft;
    [Tooltip("Lingering burn after leaving the fire (spec: 3 DMG / sec for 5 s).")]
    [Min(0f)] public float burnDamagePerSecond = 3f;
    [Min(1f)] public float maxBurnSeconds = 5f;
    [Tooltip("Standing in a lit campfire's flames: damage per second while touching them (spec: 12-16).")]
    public Vector2 fireContactDamagePerSecond = new Vector2(12f, 16f);
    [Tooltip("Seconds in the flames before the lingering burn starts (spec: 1.5 s).")]
    [Min(0f)] public float fireContactBeforeBurn = 1.5f;
    [Tooltip("Lingering burn after that (seconds, spec: 5). 0 = campfires don't burn you.")]
    [Min(0f)] public float campfireBurnSeconds = 5f;

    [Header("Electrocuted")]
    [Min(0f)] public float shockTimeLeft;
    [Tooltip("Damage over time while shocked (the spec uses the burst below instead).")]
    [Min(0f)] public float shockDamagePerSecond = 0f;
    [Tooltip("Electricity hit: one burst of damage (spec: 22-30).")]
    public Vector2 shockBurstDamage = new Vector2(22f, 30f);
    [Tooltip("Stamina lost at once by a shock (spec: 40).")]
    [Min(0f)] public float shockStaminaDrain = 40f;
    [Tooltip("Shocked status length (spec: 1.5 s stun).")]
    [Min(0.1f)] public float maxShockSeconds = 1.5f;

    [Header("Cold & tiredness (stamina only, never health)")]
    [Tooltip("While cold (soaked by the rain) stamina can't go above this part of its max; above it, it drains.")]
    [Range(0.1f, 1f)] public float coldStaminaCap = 0.6f;
    [Tooltip("Real minutes awake before you get tired (sleep in a shelter or bed resets it).")]
    [Min(0.5f)] public float tiredAfterMinutes = 30f;
    [Tooltip("Seconds awake so far. Change live to test.")]
    [Min(0f)] public float awakeSeconds;
    [Tooltip("While tired, stamina can't go above this part of its max.")]
    [Range(0.1f, 1f)] public float tiredStaminaCap = 0.6f;   // spec "Exhausted" (30 min awake): 60 SP
    [Tooltip("Stamina lost per second while it is above the cold / tired cap.")]
    [Min(0f)] public float capDrainPerSecond = 3f;

    [Header("Events")]
    public UnityEvent onDied;
    public UnityEvent onGotSick;
    public UnityEvent onRecovered;

    public bool IsSick => sickTimeLeft > 0f;
    public bool IsPoisoned => poisonTimeLeft > 0f;
    public bool IsBurning => burnTimeLeft > 0f;
    public bool IsShocked => shockTimeLeft > 0f;
    public bool IsTired => awakeSeconds >= tiredAfterMinutes * 60f;
    public bool IsCold => rain != null && rain.IsCold;

    public static SurvivalStats Instance { get; private set; }
    public bool IsDead { get; private set; }
    /// <summary>False while out of breath (stamina ran out and hasn't refilled to Sprint Again At).</summary>
    public bool CanSprint => !exhausted && stamina > 0f;
    public bool HasStamina(float amount) => stamina >= Mathf.Min(amount, maxStamina) * 0.5f;

    Cube_Player_Movement player;
    PlayerStatusHUD hud;
    RainExposure rain;
    float lastStaminaUse = -10f;
    bool exhausted, exhaustedLockoutActive;
    float sickRate = -1f, sickWater;   // this sickness' damage / min and extra water / min (from the food)
    float inFireFor;
    float poisonRate = -1f, poisonWater = -1f;   // this poison's damage / sec and water / min

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void CreateIfMissing()
    {
        SceneBoot.Every(CreateIfMissing);   // also for the map loaded from the main menu
        if (FindAnyObjectByType<SurvivalStats>() != null) return;
        var p = FindAnyObjectByType<Cube_Player_Movement>();
        if (p != null) p.gameObject.AddComponent<SurvivalStats>();
        else if (FindAnyObjectByType<PlayerStatusHUD>() != null) new GameObject("Survival Stats").AddComponent<SurvivalStats>();
    }

    void Awake()
    {
        Instance = this;
        player = GetComponent<Cube_Player_Movement>();
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f || IsDead) { PushToHud(); return; }
        if (player == null) player = FindAnyObjectByType<Cube_Player_Movement>();

        bool sprinting = player != null && player.IsSprinting && player.IsMovingInput && player.IsGrounded;
        bool sick = IsSick;
        float sickK = sick ? sickDrainMultiplier : 1f;
        hunger = Mathf.Max(0f, hunger - maxHunger / (hungerDrainMinutes * 60f) * (sprinting ? sprintDrainMultiplier : 1f) * sickK * dt);
        float extraWater = (sick ? sickWater : 0f) + (IsPoisoned ? (poisonWater >= 0f ? poisonWater : poisonWaterPerMinute) : 0f);   // per minute
        water = Mathf.Max(0f, water - (maxWater / (waterDrainMinutes * 60f) * (sprinting ? waterSprintDrainMultiplier : 1f) * sickK + extraWater / 60f) * dt);

        // Health: hurt while starving / thirsty, heal slowly while well fed (not while sick).
        float hurt = (hunger <= 0f ? starvingDamagePerSecond : 0f) + (water <= 0f ? thirstDamagePerSecond : 0f);
        if (hurt > 0f) Damage(hurt * dt);
        else if (!sick && !IsPoisoned && !IsBurning && hunger >= maxHunger * regenAbove && water >= maxWater * regenAbove)
            health = Mathf.Min(maxHealth, health + healthRegenPerSecond * dt);
        if (sick) UpdateSickness(dt);
        UpdateEffects(dt);

        // Stamina: sprinting uses it, resting refills it.
        if (sprinting) UseStamina(sprintCostPerSecond * dt);
        else if (Time.time - lastStaminaUse >= (stamina <= 0f || exhaustedLockoutActive ? Mathf.Max(staminaRegenDelay, exhaustedLockout) : staminaRegenDelay))
        {
            float fed = Mathf.Min(hunger / maxHunger, water / maxWater);
            float k = Mathf.Lerp(regenWhenStarving, 1f, Mathf.Clamp01(fed * 2f)) * (sick ? sickStaminaRegen : 1f);
            if (stamina < StaminaCap) stamina = Mathf.Min(StaminaCap, stamina + staminaRegenPerSecond * k * dt);
        }
        if (stamina > StaminaCap) stamina = Mathf.Max(StaminaCap, stamina - capDrainPerSecond * dt);   // cold / tired: drains down to the cap
        if (exhausted && stamina >= sprintAgainAt) exhausted = false;
        if (stamina > 0.5f) exhaustedLockoutActive = false;

        PushToHud();
    }

    /// <summary>Uses stamina (sprint / jump / attack / throw / work). Returns false if there wasn't enough.</summary>
    public bool UseStamina(float amount)
    {
        if (amount <= 0f) return true;
        lastStaminaUse = Time.time;
        bool enough = stamina >= amount;
        stamina = Mathf.Max(0f, stamina - amount);
        if (stamina <= 0f) { exhausted = true; exhaustedLockoutActive = true; }
        return enough;
    }

    /// <summary>Takes health. <paramref name="kind"/> picks the hurt sound (fall, fire, poison...).</summary>
    public void Damage(float amount, DamageKind kind = DamageKind.Normal)
    {
        if (IsDead || amount <= 0f) return;
        health = Mathf.Max(0f, health - amount);
        DamageFX.Hit(amount, health / maxHealth); // blood drops on the screen
        PlayerAudio.Hurt(amount, health / maxHealth, kind); // hurt sound
        if (health <= 0f)
        {
            IsDead = true;
            Debug.Log("[Survival] The player died.", this);
            onDied.Invoke();
        }
    }

    /// <summary>Eat / drink / use medicine. Positive values restore, negative ones take away.</summary>
    public void Restore(float hungerAmount, float waterAmount, float healthAmount, float staminaAmount)
    {
        hunger = Mathf.Clamp(hunger + hungerAmount, 0f, maxHunger);
        water = Mathf.Clamp(water + waterAmount, 0f, maxWater);
        stamina = Mathf.Clamp(stamina + staminaAmount, 0f, maxStamina);
        if (healthAmount < 0f) Damage(-healthAmount);
        else if (!IsDead)
        {
            float before = health;
            health = Mathf.Min(maxHealth, health + healthAmount);
            if (health > before) HealFX.Flash(health - before); // white healing flash on the screen
        }
    }

    // ---------------------------------------------------------------- poison, fire, electricity, cold, tiredness

    /// <summary>Most stamina you can have now (lower while cold or tired).</summary>
    public float StaminaCap => maxStamina * (IsCold ? coldStaminaCap : 1f) * (IsTired ? tiredStaminaCap : 1f);

    /// <summary>Snake bite / venom: poisoned for this many more seconds (stack = add, else at least this long).</summary>
    public void Poison(float seconds, bool stack = true) => Poison(seconds, stack, -1f, -1f);

    /// <summary>Poisoned with a strength: health and water lost per minute (below 0 = the defaults above).
    /// Spec tiers: 1 = 1.5 HP + 3 water / min, 2 = 4 + 5, 3 = 8 + 5. A stronger poison on top takes over.</summary>
    public void Poison(float seconds, bool stack, float hpPerMinute, float waterPerMinute)
    {
        if (IsDead || seconds <= 0f) return;
        float rate = hpPerMinute >= 0f ? hpPerMinute / 60f : poisonDamagePerSecond;
        float w = waterPerMinute >= 0f ? waterPerMinute : poisonWaterPerMinute;
        if (!IsPoisoned) { BuildingPlacer.ShowMessage("You've been poisoned!", 2.5f); poisonRate = rate; poisonWater = w; }
        else { poisonRate = Mathf.Max(poisonRate, rate); poisonWater = Mathf.Max(poisonWater, w); }
        poisonTimeLeft = Mathf.Min(maxPoisonSeconds, stack ? poisonTimeLeft + seconds : Mathf.Max(poisonTimeLeft, seconds));
    }

    /// <summary>Ends the poison (Antibiotics, Painkillers).</summary>
    public void CurePoison()
    {
        if (!IsPoisoned) return;
        poisonTimeLeft = 0f;
        poisonRate = poisonWater = -1f;
        PoisonFX.Cure();
    }

    /// <summary>Fire: burning for at least this many seconds.</summary>
    public void Burn(float seconds)
    {
        if (IsDead || seconds <= 0f) return;
        if (!IsBurning) BuildingPlacer.ShowMessage("You're burning!", 2f);
        burnTimeLeft = Mathf.Min(maxBurnSeconds, Mathf.Max(burnTimeLeft, seconds));
    }

    /// <summary>Electricity: electrocuted for at least this many seconds.</summary>
    public void Shock(float seconds)
    {
        if (IsDead || seconds <= 0f) return;
        if (!IsShocked)
        {
            BuildingPlacer.ShowMessage("You got electrocuted!", 2f);
            float burst = Random.Range(Mathf.Min(shockBurstDamage.x, shockBurstDamage.y), Mathf.Max(shockBurstDamage.x, shockBurstDamage.y));
            stamina = Mathf.Max(0f, stamina - shockStaminaDrain);
            lastStaminaUse = Time.time;
            shockTimeLeft = Mathf.Min(maxShockSeconds, Mathf.Max(shockTimeLeft, seconds));
            Damage(burst);
            return;
        }
        shockTimeLeft = Mathf.Min(maxShockSeconds, Mathf.Max(shockTimeLeft, seconds));
    }

    /// <summary>Slept (shelter / bed): no longer tired.</summary>
    public void Rested()
    {
        awakeSeconds = 0f;
        tiredWarned = false;
    }

    bool tiredWarned, coldWarned;

    void UpdateEffects(float dt)
    {
        if (rain == null) rain = GetComponent<RainExposure>();
        if (rain == null) rain = FindAnyObjectByType<RainExposure>();
        if (player != null && campfireBurnSeconds > 0f)
        {
            Vector3 p = player.transform.position;
            bool inFire = CampfireObject.LitFireNear(p + Vector3.up * 0.2f, 0.45f) != null || CampfireObject.LitFireNear(p + Vector3.up * 0.8f, 0.45f) != null;
            if (inFire)
            {
                if (inFireFor <= 0f) BuildingPlacer.ShowMessage("You're in the fire!", 1.5f);
                inFireFor += dt;
                Damage(Random.Range(Mathf.Min(fireContactDamagePerSecond.x, fireContactDamagePerSecond.y), Mathf.Max(fireContactDamagePerSecond.x, fireContactDamagePerSecond.y)) * dt, DamageKind.Fire);
                if (inFireFor >= fireContactBeforeBurn) Burn(campfireBurnSeconds);
            }
            else inFireFor = 0f;
        }
        if (IsPoisoned) { Damage((poisonRate >= 0f ? poisonRate : poisonDamagePerSecond) * dt, DamageKind.Poison); poisonTimeLeft = Mathf.Max(0f, poisonTimeLeft - dt); }
        if (IsBurning) { Damage(burnDamagePerSecond * dt); burnTimeLeft = Mathf.Max(0f, burnTimeLeft - dt); }
        if (IsShocked) { Damage(shockDamagePerSecond * dt); shockTimeLeft = Mathf.Max(0f, shockTimeLeft - dt); }

        awakeSeconds += dt;
        if (IsTired && !tiredWarned) { tiredWarned = true; BuildingPlacer.ShowMessage("You're tired. Sleep in a shelter or bed", 3f); }
        bool cold = IsCold;
        if (cold && !coldWarned) BuildingPlacer.ShowMessage("You're cold and soaked. Get under a roof", 3f);
        coldWarned = cold;
    }

    // ---------------------------------------------------------------- food sickness

    float nextSickReminder;

    /// <summary>Makes the player sick (raw / bad food) for this many more seconds.</summary>
    public void MakeSick(float seconds) => MakeSick(seconds, -1f, -1f);

    /// <summary>Sick for this many more seconds, losing hpPerMinute health and waterPerMinute water (below 0 = the defaults above).</summary>
    public void MakeSick(float seconds, float hpPerMinute, float waterPerMinute)
    {
        if (IsDead || seconds <= 0f) return;
        bool was = IsSick;
        float rate = hpPerMinute >= 0f ? hpPerMinute / 60f : sickDamagePerSecond;
        float w = waterPerMinute >= 0f ? waterPerMinute : sickWaterPerMinute;
        sickRate = was ? Mathf.Max(sickRate, rate) : rate;   // a worse food on top makes it worse, never milder
        sickWater = was ? Mathf.Max(sickWater, w) : w;
        sickTimeLeft = Mathf.Min(maxSickSeconds, sickTimeLeft + seconds);
        nextSickReminder = Time.time + sickReminderEvery;
        BuildingPlacer.ShowMessage(was ? "You feel even sicker..." : "You feel sick... that food was bad", 3f);
        if (!was) onGotSick.Invoke();
    }

    /// <summary>Ends the sickness (medicine, herbs).</summary>
    public void CureSickness()
    {
        if (!IsSick) return;
        sickTimeLeft = 0f;
        onRecovered.Invoke();
    }

    void UpdateSickness(float dt)
    {
        float rate = sickRate >= 0f ? sickRate : sickDamagePerSecond;
        if (health > sickMinHealth) Damage(Mathf.Min(rate * dt, health - sickMinHealth), DamageKind.Poison);
        sickTimeLeft = Mathf.Max(0f, sickTimeLeft - dt);
        if (sickTimeLeft <= 0f)
        {
            BuildingPlacer.ShowMessage("You feel better", 2f);
            onRecovered.Invoke();
        }
        else if (Time.time >= nextSickReminder)
        {
            nextSickReminder = Time.time + sickReminderEvery;
            BuildingPlacer.ShowMessage("You feel sick", 2f);
        }
    }

    // Called by the game's actions. Each returns false (and shows "Too tired") when there isn't enough stamina.
    public static bool SpendJump() => Spend(s => s.jumpCost, true);
    public static bool SpendAttack() => Spend(s => s.attackCost, true);
    /// <summary>Heavy swing (Fire Axe).</summary>
    public static bool SpendHeavyAttack() => Spend(s => s.heavyAttackCost, true);
    /// <summary>Throws and work always happen; they just use stamina.</summary>
    public static void SpendThrow() => Spend(s => s.throwCost, false);
    public static void SpendWork() => Spend(s => s.workCost, false);

    static bool Spend(System.Func<SurvivalStats, float> cost, bool canRefuse)
    {
        SurvivalStats s = Instance;
        if (s == null || s.IsDead && !canRefuse) return true;
        float c = cost(s);
        if (canRefuse && (s.IsDead || !s.HasStamina(c)))
        {
            BuildingPlacer.ShowMessage("Too tired", 1f);
            return false;
        }
        s.UseStamina(c);
        return true;
    }

    /// <summary>Static helpers so other scripts don't need to check for null.</summary>
    public static bool TryUse(float amount) => Instance == null || Instance.UseStamina(amount);
    public static bool Has(float amount) => Instance == null || Instance.HasStamina(amount);

    void PushToHud()
    {
        if (hud == null) hud = FindAnyObjectByType<PlayerStatusHUD>(FindObjectsInactive.Include);
        if (hud == null) return;
        hud.SetHealth(health, maxHealth);
        hud.SetStamina(stamina, maxStamina);
        hud.SetHydration(water, maxWater);
        hud.SetHunger(hunger, maxHunger);
    }

    void OnValidate()
    {
        health = Mathf.Clamp(health, 0f, maxHealth);
        hunger = Mathf.Clamp(hunger, 0f, maxHunger);
        water = Mathf.Clamp(water, 0f, maxWater);
        stamina = Mathf.Clamp(stamina, 0f, maxStamina);
        sickTimeLeft = Mathf.Clamp(sickTimeLeft, 0f, maxSickSeconds);
    }
}

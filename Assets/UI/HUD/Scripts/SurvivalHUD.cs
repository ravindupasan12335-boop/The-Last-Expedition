using UnityEngine;
using UnityEngine.UI;

public class SurvivalHUD : MonoBehaviour
{
    [Header("1. Core Stat UI References")]
    public Image hydrationFill;
    public Image hungerFill;
    public Image healthFill;
    public Image staminaFill;

    [Header("2. Status Effect Containers (Root GameObjects)")]
    public GameObject poisonGroup;
    public GameObject fireGroup;
    public GameObject electricityGroup;
    public GameObject coldGroup;

    [Header("3. Status Effect Fill Images")]
    public Image poisonFill;
    public Image fireFill;
    public Image electricityFill;
    public Image coldFill;

    [Header("4. Core Stat Test Sliders")]
    public bool enableTestMode = true;
    [Range(0f, 100f)] public float health = 100f;
    [Range(0f, 100f)] public float stamina = 100f;
    [Range(0f, 100f)] public float hydration = 100f;
    [Range(0f, 100f)] public float hunger = 100f;

    [Header("5. Status Condition Test Toggles & Meters")]
    public bool isBittenBySnake = false;
    [Range(0f, 100f)] public float poisonMeter = 0f;

    public bool isBurning = false;
    [Range(0f, 100f)] public float fireMeter = 0f;

    public bool isElectrocuted = false;
    [Range(0f, 100f)] public float electricityMeter = 0f;

    public bool isBodyTempDropping = false;
    [Range(0f, 100f)] public float coldMeter = 0f;

    [Header("6. Auto-Fill/Drain Simulation (Play Mode)")]
    public bool simulateStatusAccumulation = true;
    public float statusBuildUpRate = 15f;
    public float statusRecoveryRate = 20f;

    private const float MaxStat = 100f;

    private void Update()
    {
        if (!enableTestMode) return;

        if (simulateStatusAccumulation)
        {
            // Simulate meter rising while condition is active, and cooling down when condition ends
            poisonMeter = UpdateConditionMeter(isBittenBySnake, poisonMeter);
            fireMeter = UpdateConditionMeter(isBurning, fireMeter);
            electricityMeter = UpdateConditionMeter(isElectrocuted, electricityMeter);
            coldMeter = UpdateConditionMeter(isBodyTempDropping, coldMeter);
        }

        ApplyAllUI();
    }

    private float UpdateConditionMeter(bool conditionActive, float currentMeter)
    {
        if (conditionActive)
            return Mathf.Clamp(currentMeter + statusBuildUpRate * Time.deltaTime, 0f, MaxStat);
        else
            return Mathf.Clamp(currentMeter - statusRecoveryRate * Time.deltaTime, 0f, MaxStat);
    }

    private void OnValidate()
    {
        ApplyAllUI();
    }

    private void ApplyAllUI()
    {
        // Core stats
        if (healthFill != null) healthFill.fillAmount = Mathf.Clamp01(health / MaxStat);
        if (staminaFill != null) staminaFill.fillAmount = Mathf.Clamp01(stamina / MaxStat);
        if (hydrationFill != null) hydrationFill.fillAmount = Mathf.Clamp01(hydration / MaxStat);
        if (hungerFill != null) hungerFill.fillAmount = Mathf.Clamp01(hunger / MaxStat);

        // Status visibility & fill amounts (visible if condition is active OR meter hasn't drained to 0 yet)
        UpdateStatusElement(poisonGroup, poisonFill, isBittenBySnake || poisonMeter > 0.01f, poisonMeter, MaxStat);
        UpdateStatusElement(fireGroup, fireFill, isBurning || fireMeter > 0.01f, fireMeter, MaxStat);
        UpdateStatusElement(electricityGroup, electricityFill, isElectrocuted || electricityMeter > 0.01f, electricityMeter, MaxStat);
        UpdateStatusElement(coldGroup, coldFill, isBodyTempDropping || coldMeter > 0.01f, coldMeter, MaxStat);
    }

    private void UpdateStatusElement(GameObject groupObj, Image fillImg, bool shouldShow, float currentVal, float maxVal)
    {
        if (groupObj != null && groupObj.activeSelf != shouldShow)
        {
            groupObj.SetActive(shouldShow);
        }

        if (fillImg != null)
        {
            fillImg.fillAmount = Mathf.Clamp01(currentVal / maxVal);
        }
    }

    // --- CLICKABLE INSPECTOR TEST TRIGGERS (Click '⋮' on SurvivalHUD component) ---

    [ContextMenu("Test Condition: Toggle Snake Bite (Poison)")]
    public void ToggleSnakeBite()
    {
        isBittenBySnake = !isBittenBySnake;
        if (isBittenBySnake && poisonMeter <= 0f) poisonMeter = 35f;
        ApplyAllUI();
    }

    [ContextMenu("Test Condition: Toggle Burning (Fire)")]
    public void ToggleBurning()
    {
        isBurning = !isBurning;
        if (isBurning && fireMeter <= 0f) fireMeter = 35f;
        ApplyAllUI();
    }

    [ContextMenu("Test Condition: Toggle Electrocuted (Electricity)")]
    public void ToggleElectrocuted()
    {
        isElectrocuted = !isElectrocuted;
        if (isElectrocuted && electricityMeter <= 0f) electricityMeter = 35f;
        ApplyAllUI();
    }

    [ContextMenu("Test Condition: Toggle Freezing (Cold)")]
    public void ToggleCold()
    {
        isBodyTempDropping = !isBodyTempDropping;
        if (isBodyTempDropping && coldMeter <= 0f) coldMeter = 35f;
        ApplyAllUI();
    }

    [ContextMenu("Test: Clear All Status Effects")]
    public void ClearAllStatuses()
    {
        isBittenBySnake = isBurning = isElectrocuted = isBodyTempDropping = false;
        poisonMeter = fireMeter = electricityMeter = coldMeter = 0f;
        ApplyAllUI();
    }

    // --- PUBLIC API FOR YOUR GAMEPLAY SCRIPTS ---

    public void UpdateCoreStats(float currentHealth, float maxHealth, float currentStamina, float maxStamina, float currentHydration, float maxHydration, float currentHunger, float maxHunger)
    {
        healthFill.fillAmount = Mathf.Clamp01(currentHealth / maxHealth);
        staminaFill.fillAmount = Mathf.Clamp01(currentStamina / maxStamina);
        hydrationFill.fillAmount = Mathf.Clamp01(currentHydration / maxHydration);
        hungerFill.fillAmount = Mathf.Clamp01(currentHunger / maxHunger);
    }

    public void SetPoisonState(bool isPoisoned, float currentPoison, float maxPoison = 100f)
    {
        UpdateStatusElement(poisonGroup, poisonFill, isPoisoned || currentPoison > 0f, currentPoison, maxPoison);
    }

    public void SetFireState(bool onFire, float currentFire, float maxFire = 100f)
    {
        UpdateStatusElement(fireGroup, fireFill, onFire || currentFire > 0f, currentFire, maxFire);
    }

    public void SetElectricityState(bool shocked, float currentShock, float maxShock = 100f)
    {
        UpdateStatusElement(electricityGroup, electricityFill, shocked || currentShock > 0f, currentShock, maxShock);
    }

    public void SetColdState(bool freezing, float currentCold, float maxCold = 100f)
    {
        UpdateStatusElement(coldGroup, coldFill, freezing || currentCold > 0f, currentCold, maxCold);
    }
}
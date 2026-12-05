using UnityEngine;
using UnityEngine.UI;

public class SurvivalHUD : MonoBehaviour
{
    [Header("1. UI Image References")]
    public Image hydrationFill;
    public Image hungerFill;
    public Image healthFill;
    public Image staminaFill;

    [Header("2. Inspector Test Sliders")]
    public bool enableTestMode = true;
    [Range(0f, 100f)] public float health = 100f;
    [Range(0f, 100f)] public float stamina = 100f;
    [Range(0f, 100f)] public float hydration = 100f;
    [Range(0f, 100f)] public float hunger = 100f;

    [Header("3. Auto-Drain Simulation (Play Mode)")]
    public bool simulateSurvivalDrain = false;
    public float hydrationDrainPerSec = 2f;
    public float hungerDrainPerSec = 1.5f;

    private const float MaxStat = 100f;

    private void Update()
    {
        if (!enableTestMode) return;

        if (simulateSurvivalDrain)
        {
            hydration = Mathf.Clamp(hydration - hydrationDrainPerSec * Time.deltaTime, 0f, MaxStat);
            hunger = Mathf.Clamp(hunger - hungerDrainPerSec * Time.deltaTime, 0f, MaxStat);
        }

        ApplyAllStats();
    }

    private void OnValidate()
    {
        ApplyAllStats();
    }

    private void ApplyAllStats()
    {
        if (healthFill != null) healthFill.fillAmount = Mathf.Clamp01(health / MaxStat);
        if (staminaFill != null) staminaFill.fillAmount = Mathf.Clamp01(stamina / MaxStat);
        if (hydrationFill != null) hydrationFill.fillAmount = Mathf.Clamp01(hydration / MaxStat);
        if (hungerFill != null) hungerFill.fillAmount = Mathf.Clamp01(hunger / MaxStat);
    }

    // --- CLICKABLE INSPECTOR BUTTONS (Click the 3 dots '⋮' on the component) ---

    [ContextMenu("Test: Take 25 Damage")]
    public void TestDamage()
    {
        health = Mathf.Clamp(health - 25f, 0f, MaxStat);
        ApplyAllStats();
    }

    [ContextMenu("Test: Use 30 Stamina")]
    public void TestUseStamina()
    {
        stamina = Mathf.Clamp(stamina - 30f, 0f, MaxStat);
        ApplyAllStats();
    }

    [ContextMenu("Test: Drink Water (+25)")]
    public void TestDrink()
    {
        hydration = Mathf.Clamp(hydration + 25f, 0f, MaxStat);
        ApplyAllStats();
    }

    [ContextMenu("Test: Eat Food (+25)")]
    public void TestEat()
    {
        hunger = Mathf.Clamp(hunger + 25f, 0f, MaxStat);
        ApplyAllStats();
    }

    [ContextMenu("Test: Reset All to 100%")]
    public void TestResetAll()
    {
        health = stamina = hydration = hunger = MaxStat;
        ApplyAllStats();
    }

    // --- CALL THIS FROM YOUR REAL PLAYER SCRIPT LATER ---
    public void UpdateStats(float currentHealth, float maxHealth, float currentStamina, float maxStamina, float currentHydration, float maxHydration, float currentHunger, float maxHunger)
    {
        healthFill.fillAmount = Mathf.Clamp01(currentHealth / maxHealth);
        staminaFill.fillAmount = Mathf.Clamp01(currentStamina / maxStamina);
        hydrationFill.fillAmount = Mathf.Clamp01(currentHydration / maxHydration);
        hungerFill.fillAmount = Mathf.Clamp01(currentHunger / maxHunger);
    }
}
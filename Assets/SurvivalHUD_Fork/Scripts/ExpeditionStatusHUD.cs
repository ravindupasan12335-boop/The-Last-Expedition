using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Bottom-left survival HUD used by the independent HUD prefab.
/// Layout: hunger badge on top, hydration badge below it,
/// red health bar and white stamina bar underneath.
///
/// Every visual is an Image with an assignable sprite, so the placeholder
/// art can be replaced with final PNGs at any time.
/// </summary>
public class ExpeditionStatusHUD : MonoBehaviour
{
    [Header("Bar Fill Images")]
    [SerializeField] private Image healthFillImage;
    [SerializeField] private Image staminaFillImage;

    [Header("Status Icon Badges (optional)")]
    [SerializeField] private CanvasGroup hydrationBadge;
    [SerializeField] private CanvasGroup hungerBadge;

    [Header("Animation")]
    [SerializeField] private bool smoothTransitions = true;
    [SerializeField, Min(0.01f)] private float lerpSpeed = 10f;

    [Header("Low Status Warning")]
    [SerializeField] private bool pulseLowStatusIcons = true;
    [SerializeField, Range(0f, 1f)] private float lowThreshold = 0.25f;
    [SerializeField, Min(0f)] private float pulseSpeed = 2f;
    [SerializeField, Range(0f, 1f)] private float pulseMinAlpha = 0.45f;

    [Header("Values (0 = empty, 1 = full)")]
    [Range(0f, 1f)] [SerializeField] private float health = 1f;
    [Range(0f, 1f)] [SerializeField] private float stamina = 1f;
    [Range(0f, 1f)] [SerializeField] private float hydration = 1f;
    [Range(0f, 1f)] [SerializeField] private float hunger = 1f;

    public float Health => health;
    public float Stamina => stamina;
    public float Hydration => hydration;
    public float Hunger => hunger;

    private void OnEnable()
    {
        ApplyImmediate();
    }

    private void OnValidate()
    {
        if (!Application.isPlaying)
        {
            ApplyImmediate();
        }
    }

    private void Update()
    {
        float t = smoothTransitions
            ? 1f - Mathf.Exp(-lerpSpeed * Time.unscaledDeltaTime)
            : 1f;

        UpdateBar(healthFillImage, health, t);
        UpdateBar(staminaFillImage, stamina, t);
        UpdateStatusIcon(hydrationBadge, hydration);
        UpdateStatusIcon(hungerBadge, hunger);
    }

    private void UpdateBar(Image targetImage, float targetValue, float t)
    {
        if (targetImage == null) return;
        targetImage.fillAmount = Mathf.Lerp(targetImage.fillAmount, Mathf.Clamp01(targetValue), t);
    }

    private void UpdateStatusIcon(CanvasGroup badge, float value)
    {
        if (badge == null) return;

        if (!pulseLowStatusIcons || value > lowThreshold)
        {
            badge.alpha = 1f;
            return;
        }

        // Never let a nearly empty stat disappear completely.
        float wave = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * pulseSpeed * Mathf.PI * 2f);
        badge.alpha = Mathf.Lerp(1f, pulseMinAlpha, wave);
    }

    private void ApplyImmediate()
    {
        if (healthFillImage != null) healthFillImage.fillAmount = Mathf.Clamp01(health);
        if (staminaFillImage != null) staminaFillImage.fillAmount = Mathf.Clamp01(stamina);
        if (hydrationBadge != null) hydrationBadge.alpha = 1f;
        if (hungerBadge != null) hungerBadge.alpha = 1f;
    }

    // ---- Normalized setters (0-1) ----

    public void SetHealthNormalized(float value) => health = Mathf.Clamp01(value);
    public void SetStaminaNormalized(float value) => stamina = Mathf.Clamp01(value);
    public void SetHydrationNormalized(float value) => hydration = Mathf.Clamp01(value);
    public void SetHungerNormalized(float value) => hunger = Mathf.Clamp01(value);

    // ---- Current / max setters ----

    public void SetHealth(float current, float max) => SetHealthNormalized(Ratio(current, max));
    public void SetStamina(float current, float max) => SetStaminaNormalized(Ratio(current, max));
    public void SetHydration(float current, float max) => SetHydrationNormalized(Ratio(current, max));
    public void SetHunger(float current, float max) => SetHungerNormalized(Ratio(current, max));

    private static float Ratio(float current, float max)
    {
        return max > 0f ? Mathf.Clamp01(current / max) : 0f;
    }
}

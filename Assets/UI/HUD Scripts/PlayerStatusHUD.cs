using UnityEngine;
using UnityEngine.UI;

public class PlayerStatusHUD : MonoBehaviour
{
    [Header("UI Fill Images")]
    [SerializeField] private Image healthFillImage;
    [SerializeField] private Image staminaFillImage;
    [SerializeField] private Image hydrationFillImage;
    [SerializeField] private Image energyFillImage;

    [Header("Animation Settings")]
    [SerializeField] private bool smoothTransitions = true;
    [SerializeField] private float lerpSpeed = 10f;

    [Header("Debug / Live Preview (0 to 1)")]
    [Range(0f, 1f)] [SerializeField] private float health = 0.50f;
    [Range(0f, 1f)] [SerializeField] private float stamina = 0.85f;
    [Range(0f, 1f)] [SerializeField] private float hydration = 0.50f;
    [Range(0f, 1f)] [SerializeField] private float energy = 0.65f;

    private void Update()
    {
        UpdateVisual(healthFillImage, health);
        UpdateVisual(staminaFillImage, stamina);
        UpdateVisual(hydrationFillImage, hydration);
        UpdateVisual(energyFillImage, energy);
    }

    private void UpdateVisual(Image targetImage, float targetValue)
    {
        if (targetImage == null) return;

        float clamped = Mathf.Clamp01(targetValue);
        if (smoothTransitions && Application.isPlaying)
        {
            targetImage.fillAmount = Mathf.Lerp(targetImage.fillAmount, clamped, Time.deltaTime * lerpSpeed);
        }
        else
        {
            targetImage.fillAmount = clamped;
        }
    }

    // Call these methods from your Player / Survival manager scripts
    public void SetHealth(float current, float max) => health = Mathf.Clamp01(current / max);
    public void SetStamina(float current, float max) => stamina = Mathf.Clamp01(current / max);
    public void SetHydration(float current, float max) => hydration = Mathf.Clamp01(current / max);
    public void SetEnergy(float current, float max) => energy = Mathf.Clamp01(current / max);
}
using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(Image))]
public class LogoGlowPulse : MonoBehaviour
{
    [Header("Glow Pulse Settings")]
    [Tooltip("Match this to your LogoBreathing speed so they pulse in sync.")]
    [SerializeField] private float speed = 1.5f;

    [Tooltip("Minimum opacity of the glow (0 = invisible, 1 = solid).")]
    [Range(0f, 1f)]
    [SerializeField] private float minAlpha = 0.15f;

    [Tooltip("Maximum opacity of the glow.")]
    [Range(0f, 1f)]
    [SerializeField] private float maxAlpha = 0.75f;

    private Image glowImage;
    private Color baseColor;

    private void Awake()
    {
        glowImage = GetComponent<Image>();
        baseColor = glowImage.color;
    }

    private void Update()
    {
        // Remaps the sine wave from [-1, 1] to [0, 1]
        float normalizedWave = (Mathf.Sin(Time.time * speed) + 1f) * 0.5f;

        // Smoothly blends between minAlpha and maxAlpha
        float currentAlpha = Mathf.Lerp(minAlpha, maxAlpha, normalizedWave);

        glowImage.color = new Color(baseColor.r, baseColor.g, baseColor.b, currentAlpha);
    }
}
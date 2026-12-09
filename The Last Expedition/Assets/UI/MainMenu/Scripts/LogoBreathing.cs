using UnityEngine;

public class LogoBreathing : MonoBehaviour
{
    [Header("Breathing Settings")]
    [Tooltip("How fast the logo breathes.")]
    [SerializeField] private float speed = 1.5f;

    [Tooltip("How much the logo grows/shrinks (0.03 = 3% size change).")]
    [SerializeField] private float scaleAmount = 0.03f;

    private Vector3 initialScale;

    private void Start()
    {
        initialScale = transform.localScale;
    }

    private void Update()
    {
        // Creates a smooth wave oscillating between -1 and 1
        float wave = Mathf.Sin(Time.time * speed);

        // Applies the subtle scale offset to the starting size
        float scaleFactor = 1f + (wave * scaleAmount);
        transform.localScale = initialScale * scaleFactor;
    }
}
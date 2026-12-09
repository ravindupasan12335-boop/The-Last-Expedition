using UnityEngine;

/// <summary>
/// Shared randomness from the balance spec: animal health, animal damage, weapon damage and food restore
/// vary by about +/-12% so no two fights or meals feel exactly the same.
/// </summary>
public static class Balance
{
    /// <summary>Spec: +/-10-15% variance.</summary>
    public const float Variance = 0.12f;
    /// <summary>Spec: thrown hits deal x1.5.</summary>
    public const float ThrownMultiplier = 1.5f;

    /// <summary>This value +/- Variance.</summary>
    public static float Vary(float value, float variance = Variance) =>
        value * (1f + Random.Range(-variance, variance));

    /// <summary>Health roll per animal (+/-7% of the spec's middle value stays inside the spec's min-max).</summary>
    public const float HealthVariance = 0.07f;

    /// <summary>Rolls an animal's health once when it spawns (keeps a hurt one hurt).</summary>
    public static void RollHealth(ref float maxHealth, ref float health)
    {
        float k = 1f + Random.Range(-HealthVariance, HealthVariance);
        bool full = health >= maxHealth;
        maxHealth = Mathf.Max(1f, maxHealth * k);
        health = full ? maxHealth : Mathf.Min(health, maxHealth);
    }
}

using UnityEngine;

/// <summary>
/// Lets the temple traps shove the player without changing Cube_Player_Movement.
/// The traps call player.ApplyKnockback(...); that call lands here (an extension method), which adds a
/// TrapKnockbackReceiver to the player. The receiver runs after the player's own FixedUpdate and adds a
/// short, fading push on top of the velocity the movement script just set.
/// </summary>
public static class TrapKnockback
{
    /// <summary>
    /// Shoves the player: 'velocity' (m/s, sideways part) is added to their movement and fades out over
    /// about 'duration' seconds; 'upward' (m/s) lifts them a little.
    /// </summary>
    public static void ApplyKnockback(this Cube_Player_Movement player, Vector3 velocity, float upward = 0f, float duration = 0.35f)
    {
        if (player == null) return;
        var receiver = player.GetComponent<TrapKnockbackReceiver>();
        if (receiver == null) receiver = player.gameObject.AddComponent<TrapKnockbackReceiver>();
        receiver.Push(velocity, upward, duration);
    }
}

/// <summary>Added to the player at runtime by TrapKnockback. Runs after the movement script.</summary>
[DefaultExecutionOrder(1000)]
[DisallowMultipleComponent]
public class TrapKnockbackReceiver : MonoBehaviour
{
    Rigidbody rb;
    Vector3 knockbackVelocity;
    float knockbackFade;
    float pendingUpward;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        if (rb == null) rb = GetComponentInParent<Rigidbody>();
    }

    public void Push(Vector3 velocity, float upward, float duration)
    {
        knockbackVelocity = new Vector3(velocity.x, 0f, velocity.z);
        knockbackFade = knockbackVelocity.magnitude / Mathf.Max(0.05f, duration);
        if (upward > pendingUpward) pendingUpward = upward;
    }

    void FixedUpdate()
    {
        if (rb == null || rb.isKinematic) { knockbackVelocity = Vector3.zero; pendingUpward = 0f; return; }

        Vector3 v = rb.linearVelocity;
        bool changed = false;

        if (knockbackVelocity.sqrMagnitude > 0.0001f)
        {
            v += knockbackVelocity;
            knockbackVelocity = Vector3.MoveTowards(knockbackVelocity, Vector3.zero, knockbackFade * Time.fixedDeltaTime);
            changed = true;
        }

        if (pendingUpward > 0f)
        {
            v.y = Mathf.Max(v.y, pendingUpward);
            pendingUpward = 0f;
            changed = true;
        }

        if (changed)
        {
            rb.WakeUp();
            rb.linearVelocity = v;
        }
    }
}

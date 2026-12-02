using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class RespawningStone : MonoBehaviour
{
    [Header("Stone Pickup Settings")]
    [SerializeField] private int stoneAmount = 1;

    [Header("Respawn Settings")]
    [Tooltip("Minutes until the stone reappears in the same spot (set 0.1 = 6 seconds to test quickly).")]
    [SerializeField] private float respawnTimeMinutes = 60f;
    [Tooltip("Quick pop-in scale animation when respawning (set 0 for instant).")]
    [SerializeField] private float respawnAnimationDuration = 0.35f;

    public bool IsAvailable => !isCollected;
    public int StoneAmount => stoneAmount;

    private bool isCollected = false;
    private Vector3 originalScale;
    private readonly List<Collider> stoneColliders = new List<Collider>();
    private readonly List<Renderer> stoneRenderers = new List<Renderer>();

    private void Awake()
    {
        originalScale = transform.localScale;

        // If the prefab has a Rigidbody, lock it so stones never roll down slopes
        foreach (Rigidbody rb in GetComponentsInChildren<Rigidbody>())
        {
            rb.isKinematic = true;
            rb.useGravity = false;
            rb.constraints = RigidbodyConstraints.FreezeAll;
        }

        foreach (Collider col in GetComponentsInChildren<Collider>())
        {
            if (col.enabled)
            {
                stoneColliders.Add(col);
            }
        }

        foreach (Renderer rend in GetComponentsInChildren<Renderer>())
        {
            if (rend.enabled)
            {
                stoneRenderers.Add(rend);
            }
        }
    }

    public bool TryCollect()
    {
        if (isCollected) return false;

        isCollected = true;
        SetStoneVisibleAndSolid(false);

        // Later: add stoneAmount to your player inventory right here
        Debug.Log($"Collected {stoneAmount} stone from {gameObject.name}. Respawning in {respawnTimeMinutes} min.");

        StartCoroutine(RespawnRoutine());
        return true;
    }

    private IEnumerator RespawnRoutine()
    {
        float waitSeconds = Mathf.Max(0f, respawnTimeMinutes * 60f);
        if (waitSeconds > 0f)
        {
            yield return new WaitForSeconds(waitSeconds);
        }

        // Bring visuals back first
        SetRenderersEnabled(true);

        if (respawnAnimationDuration > 0f)
        {
            float elapsed = 0f;
            Vector3 startScale = originalScale * 0.05f;
            transform.localScale = startScale;

            while (elapsed < respawnAnimationDuration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / respawnAnimationDuration));
                transform.localScale = Vector3.Lerp(startScale, originalScale, t);
                yield return null;
            }
        }

        transform.localScale = originalScale;
        Physics.SyncTransforms();

        SetCollidersEnabled(true);
        isCollected = false;
    }

    private void SetStoneVisibleAndSolid(bool state)
    {
        SetRenderersEnabled(state);
        SetCollidersEnabled(state);
    }

    private void SetRenderersEnabled(bool enabled)
    {
        foreach (Renderer rend in stoneRenderers)
        {
            if (rend != null)
            {
                rend.enabled = enabled;
            }
        }
    }

    private void SetCollidersEnabled(bool enabled)
    {
        foreach (Collider col in stoneColliders)
        {
            if (col != null)
            {
                col.enabled = enabled;
            }
        }
    }
}
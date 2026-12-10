using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Safety net: a loose physics object that has fallen out of the world (below FloorY) would otherwise keep falling forever,
/// and PhysX simulates it every physics step. Once a second this puts such bodies to rest and hides them.
/// (Items with their own rescue - LiftableObject - are put back before they get this far.) Added automatically.
/// </summary>
public class FallenBodyGuard : MonoBehaviour
{
    const float FloorY = -200f;     // the map's ground is far above this
    const float CheckEvery = 1f;
    const float RescanEvery = 10f;  // pick up bodies spawned later (drops, thrown items)

    readonly List<Rigidbody> bodies = new List<Rigidbody>();
    float nextCheck, nextScan;
    int removed;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        if (FindAnyObjectByType<FallenBodyGuard>() != null) return;
        var go = new GameObject("Fallen Body Guard");
        DontDestroyOnLoad(go);
        go.AddComponent<FallenBodyGuard>();
    }

    void OnEnable() => SceneManager.sceneLoaded += OnSceneLoaded;
    void OnDisable() => SceneManager.sceneLoaded -= OnSceneLoaded;
    void OnSceneLoaded(Scene s, LoadSceneMode m) => nextScan = 0f;

    void Update()
    {
        float now = Time.unscaledTime;
        if (now >= nextScan)
        {
            nextScan = now + RescanEvery;
            bodies.Clear();
            bodies.AddRange(FindObjectsByType<Rigidbody>(FindObjectsSortMode.None));
        }
        if (now < nextCheck) return;
        nextCheck = now + CheckEvery;
        for (int i = bodies.Count - 1; i >= 0; i--)
        {
            Rigidbody rb = bodies[i];
            if (rb == null) { bodies.RemoveAt(i); continue; }
            if (rb.isKinematic || rb.position.y > FloorY) continue;
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            rb.isKinematic = true;
            rb.gameObject.SetActive(false);
            bodies.RemoveAt(i);
            removed++;
        }
    }

    /// <summary>How many fallen bodies were taken out this session (for testing).</summary>
    public int Removed => removed;
}

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Animal level-of-detail (added automatically). MAP_Udula has ~340 animated animals and every one evaluated its
/// Animator and skinned mesh every frame, even far away or off screen (~8 ms at the crowded shipwreck beach).
/// - Every animal Animator culls when off screen (CullUpdateTransforms: root motion still runs, bones don't).
/// - Animals further than FarDistance from the camera stop animating (their AI still runs, so they keep moving;
///   at that distance a frozen pose is not visible). They start again a little closer (hysteresis).
/// Ragdolled / dead animals are left alone (CreatureRagdoll turns their Animator off itself).
/// </summary>
public class CreatureLod : MonoBehaviour
{
    const float FarDistance = 70f, NearDistance = 60f;
    const float CheckEvery = 0.25f, RescanEvery = 8f;

    readonly List<Animator> animators = new List<Animator>();
    readonly HashSet<Animator> pausedByUs = new HashSet<Animator>();
    float nextCheck, nextScan;
    int cursor;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        if (FindAnyObjectByType<CreatureLod>() != null) return;
        var go = new GameObject("Creature LOD");
        DontDestroyOnLoad(go);
        go.AddComponent<CreatureLod>();
    }

    void OnEnable() => SceneManager.sceneLoaded += OnSceneLoaded;
    void OnDisable() => SceneManager.sceneLoaded -= OnSceneLoaded;
    void OnSceneLoaded(Scene s, LoadSceneMode m) { nextScan = 0f; pausedByUs.Clear(); }

    void Rescan()
    {
        animators.Clear();
        foreach (CreatureRagdoll c in FindObjectsByType<CreatureRagdoll>(FindObjectsSortMode.None))
            foreach (Animator a in c.GetComponentsInChildren<Animator>(true))
            {
                if (a.cullingMode == AnimatorCullingMode.AlwaysAnimate) a.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
                animators.Add(a);
            }
        // snakes have no ragdoll
        foreach (SnakeAI s in FindObjectsByType<SnakeAI>(FindObjectsSortMode.None))
            foreach (Animator a in s.GetComponentsInChildren<Animator>(true))
            {
                if (a.cullingMode == AnimatorCullingMode.AlwaysAnimate) a.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
                if (!animators.Contains(a)) animators.Add(a);
            }
    }

    void Update()
    {
        float now = Time.unscaledTime;
        if (now >= nextScan) { nextScan = now + RescanEvery; Rescan(); }
        if (now < nextCheck || animators.Count == 0) return;
        nextCheck = now + CheckEvery;

        Camera cam = Camera.main;
        if (cam == null) return;
        Vector3 c = cam.transform.position;
        float far2 = FarDistance * FarDistance, near2 = NearDistance * NearDistance;
        // A quarter of them per check: each animal is looked at once a second.
        int n = animators.Count, step = Mathf.Max(1, (n + 3) / 4);
        for (int k = 0; k < step; k++)
        {
            cursor = (cursor + 1) % n;
            Animator a = animators[cursor];
            if (a == null) continue;
            CreatureRagdoll rag = a.GetComponentInParent<CreatureRagdoll>();
            if (rag != null && rag.IsActive) { pausedByUs.Remove(a); continue; }
            float d2 = (a.transform.position - c).sqrMagnitude;
            if (a.enabled && d2 > far2) { a.enabled = false; pausedByUs.Add(a); }
            else if (!a.enabled && d2 < near2 && pausedByUs.Remove(a)) a.enabled = true;
        }
    }
}

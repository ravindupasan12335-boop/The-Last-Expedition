using System.Collections;
using UnityEngine;

public class TreeRegrowAnchor : MonoBehaviour
{
    [Header("Tree Prefab (From Project Folder)")]
    [Tooltip("Drag your Palm_Tree_Harvestable PREFAB from Assets/Prefabs here.")]
    [SerializeField] private HarvestablePalmTree treePrefab;

    [Header("Optional Existing Tree")]
    [Tooltip("Optional: If a tree is already sitting at this spot in the Scene, drag it here so Start() doesn't spawn a duplicate.")]
    [SerializeField] private HarvestablePalmTree initialSceneTree;

    [Header("Regrowth Settings")]
    [Tooltip("Minutes after chopping before a fresh tree regrows (e.g. 0.1 = 6 seconds for quick testing).")]
    [SerializeField] private float regrowTimeMinutes = 60f;
    [Tooltip("Seconds it takes for the new tree to scale up (set 0 for instant pop-in).")]
    [SerializeField] private float regrowAnimationDuration = 1.0f;

    [Header("Scene View Anchor Box")]
    [SerializeField] private Vector3 gizmoBoxSize = new Vector3(0.6f, 0.6f, 0.6f);

    private HarvestablePalmTree activeTree;
    private Coroutine regrowCoroutine;

    private void Start()
    {
        if (initialSceneTree == null)
        {
            initialSceneTree = GetComponentInChildren<HarvestablePalmTree>();
        }

        if (initialSceneTree != null)
        {
            // Keep the anchor independent so falling never drags the anchor with it
            if (initialSceneTree.transform.parent == transform)
            {
                initialSceneTree.transform.SetParent(null, true);
            }

            activeTree = initialSceneTree;
            activeTree.SetAnchor(this);
        }
        else
        {
            SpawnFreshTree(animateGrowth: false);
        }
    }

    public void NotifyTreeChopped(GameObject spawnedStump)
    {
        activeTree = null;

        if (regrowCoroutine != null)
        {
            StopCoroutine(regrowCoroutine);
        }

        regrowCoroutine = StartCoroutine(RegrowRoutine(spawnedStump));
    }

    private IEnumerator RegrowRoutine(GameObject stump)
    {
        float waitSeconds = Mathf.Max(0f, regrowTimeMinutes * 60f);
        if (waitSeconds > 0f)
        {
            yield return new WaitForSeconds(waitSeconds);
        }

        if (stump != null)
        {
            Destroy(stump);
        }

        SpawnFreshTree(animateGrowth: true);
        regrowCoroutine = null;
    }

    private void SpawnFreshTree(bool animateGrowth)
    {
        if (treePrefab == null)
        {
            Debug.LogWarning($"{name}: Tree Prefab is not assigned on TreeRegrowAnchor!", this);
            return;
        }

        HarvestablePalmTree newTree = Instantiate(treePrefab, transform.position, transform.rotation);
        // Same size as the tree that was planted here: the Tree Brush scales the anchor, so the
        // regrown tree gets the prefab's own scale times the anchor's scale.
        newTree.transform.localScale = Vector3.Scale(treePrefab.transform.localScale, transform.lossyScale);
        newTree.SetAnchor(this);
        activeTree = newTree;

        if (animateGrowth && regrowAnimationDuration > 0f)
        {
            StartCoroutine(AnimateTreeGrowth(newTree));
        }
    }

    private IEnumerator AnimateTreeGrowth(HarvestablePalmTree tree)
    {
        if (tree == null) yield break;

        Vector3 targetScale = tree.transform.localScale;
        Vector3 startScale = targetScale * 0.05f;

        tree.SetInteractable(false);
        tree.transform.localScale = startScale;

        float elapsed = 0f;
        while (elapsed < regrowAnimationDuration)
        {
            if (tree == null) yield break;

            elapsed += Time.deltaTime;
            float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / regrowAnimationDuration));
            tree.transform.localScale = Vector3.Lerp(startScale, targetScale, t);
            yield return null;
        }

        if (tree != null)
        {
            tree.transform.localScale = targetScale;
            Physics.SyncTransforms();
            tree.SetInteractable(true);
        }
    }

    private void OnDrawGizmos()
    {
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.color = new Color(0.15f, 0.9f, 0.3f, 0.35f);
        Gizmos.DrawCube(Vector3.up * (gizmoBoxSize.y * 0.5f), gizmoBoxSize);
        Gizmos.color = new Color(0.15f, 0.9f, 0.3f, 0.9f);
        Gizmos.DrawWireCube(Vector3.up * (gizmoBoxSize.y * 0.5f), gizmoBoxSize);
    }
}
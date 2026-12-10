using UnityEngine;

public class SimpleAxeHit : MonoBehaviour
{
    [SerializeField] private Camera playerCamera;
    [SerializeField] private float reachDistance = 4f;
    [SerializeField] private int minDamage = 10;
    [SerializeField] private int maxDamage = 20;

    [Tooltip("Old temporary 'chop by clicking' test. Off: trees are now chopped with the Axe / Fire Axe.")]
    [SerializeField] private bool handChoppingEnabled = false;

    private void Awake()
    {
        if (!handChoppingEnabled) { enabled = false; return; }
        if (playerCamera == null)
        {
            playerCamera = Camera.main;
        }
    }

    private void Update()
    {
        if (InventoryUI.AnyOpen) return; // the mouse is for the inventory window
        if (Input.GetMouseButtonDown(0))
        {
            TryChop();
        }
    }

    private void TryChop()
    {
        if (playerCamera == null) return;

        Ray ray = playerCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
        if (Physics.Raycast(ray, out RaycastHit hit, reachDistance))
        {
            HarvestablePalmTree tree = hit.collider.GetComponentInParent<HarvestablePalmTree>();
            if (tree != null)
            {
                // Random.Range with ints has an exclusive upper bound, so + 1 includes 20
                int damage = Random.Range(minDamage, maxDamage + 1);
                tree.TakeAxeDamage(damage);
            }
        }
    }
}
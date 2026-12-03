using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

public class StoneCollector : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private Camera playerCamera;

    [Header("Pickup Controls (Temporary)")]
    [SerializeField] private bool allowPressE = true;
    [SerializeField] private bool allowLeftClick = true;
    [SerializeField] private float pickupRange = 4.5f;
    [SerializeField] private LayerMask stoneLayers = ~0;

    private void Awake()
    {
        if (playerCamera == null)
        {
            playerCamera = GetComponent<Camera>();
        }

        if (playerCamera == null)
        {
            playerCamera = Camera.main;
        }
    }

    private void Update()
    {
        if (playerCamera == null) return;
        if (InventoryUI.AnyOpen) return; // E / click belong to the inventory window while it is open

        bool ePressed = IsKeyEPressed();
        bool clickPressed = IsLeftClickPressed();

        if (!ePressed && !clickPressed) return;

        // Use center-screen crosshair when cursor is locked or pressing E; use pointer if clicking unlocked
        Ray ray = (Cursor.lockState == CursorLockMode.Locked || ePressed)
            ? playerCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f))
            : playerCamera.ScreenPointToRay(GetPointerPosition());

        if (Physics.Raycast(ray, out RaycastHit hit, pickupRange, stoneLayers, QueryTriggerInteraction.Ignore))
        {
            RespawningStone stone = hit.collider.GetComponentInParent<RespawningStone>();
            if (stone != null)
            {
                stone.TryCollect();
            }
        }
    }

    private bool IsKeyEPressed()
    {
        if (!allowPressE) return false;
#if ENABLE_INPUT_SYSTEM
        return Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame;
#else
        return Input.GetKeyDown(KeyCode.E);
#endif
    }

    private bool IsLeftClickPressed()
    {
        if (!allowLeftClick) return false;
#if ENABLE_INPUT_SYSTEM
        return Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
#else
        return Input.GetMouseButtonDown(0);
#endif
    }

    private Vector2 GetPointerPosition()
    {
#if ENABLE_INPUT_SYSTEM
        return Mouse.current != null ? Mouse.current.position.ReadValue() : Vector2.zero;
#else
        return Input.mousePosition;
#endif
    }
}
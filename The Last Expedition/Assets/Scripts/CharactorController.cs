using UnityEngine;

[RequireComponent(typeof(CharacterController))]
public class IslandTestController : MonoBehaviour
{
    [Header("Movement")]
    public float walkSpeed = 6f;
    public float sprintSpeed = 10.5f;
    public float jumpHeight = 1.6f;
    public float gravity = -22f;

    [Header("Mouse Look")]
    public Transform cameraHolder;
    public float mouseSensitivity = 2.2f;
    public float maxLookAngle = 85f;
    public bool lockCursorOnStart = true;

    private CharacterController controller;
    private Vector3 velocity;
    private float pitch;
    private bool loggedTimeScaleWarning;

    void Awake()
    {
        controller = GetComponent<CharacterController>();

        // Auto-assign CameraHolder or Main Camera if left blank in Inspector
        if (cameraHolder == null)
        {
            Transform childHolder = transform.Find("CameraHolder");
            if (childHolder != null)
            {
                cameraHolder = childHolder;
            }
            else if (Camera.main != null)
            {
                cameraHolder = Camera.main.transform;
            }
        }

        if (lockCursorOnStart)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }

    void Update()
    {
        // Press Tab in Play mode to toggle cursor lock if needed
        if (Input.GetKeyDown(KeyCode.Tab))
        {
            bool shouldLock = Cursor.lockState != CursorLockMode.Locked;
            Cursor.lockState = shouldLock ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !shouldLock;
        }

        if (Time.timeScale == 0f)
        {
            if (!loggedTimeScaleWarning)
            {
                Debug.LogWarning("IslandTestController: Time.timeScale is 0! Unpause time or set Time.timeScale = 1 to move.");
                loggedTimeScaleWarning = true;
            }
            return;
        }
        loggedTimeScaleWarning = false;

        HandleLook();
        HandleMove();
    }

    void HandleLook()
    {
        float mouseX = Input.GetAxis("Mouse X") * mouseSensitivity;
        float mouseY = Input.GetAxis("Mouse Y") * mouseSensitivity;

        transform.Rotate(Vector3.up * mouseX);

        pitch -= mouseY;
        pitch = Mathf.Clamp(pitch, -maxLookAngle, maxLookAngle);

        if (cameraHolder != null)
        {
            cameraHolder.localRotation = Quaternion.Euler(pitch, 0f, 0f);
        }
    }

    void HandleMove()
    {
        bool isGrounded = controller.isGrounded;
        if (isGrounded && velocity.y < 0f)
        {
            velocity.y = -2f;
        }

        float moveX = Input.GetAxisRaw("Horizontal"); // A / D
        float moveZ = Input.GetAxisRaw("Vertical");   // W / S

        Vector3 moveDir = (transform.right * moveX + transform.forward * moveZ);
        if (moveDir.sqrMagnitude > 1f)
        {
            moveDir.Normalize();
        }

        bool isSprinting = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
        float currentSpeed = isSprinting ? sprintSpeed : walkSpeed;

        controller.Move(moveDir * currentSpeed * Time.deltaTime);

        if (Input.GetKeyDown(KeyCode.Space) && isGrounded)
        {
            velocity.y = Mathf.Sqrt(jumpHeight * -2f * gravity);
        }

        velocity.y += gravity * Time.deltaTime;
        controller.Move(velocity * Time.deltaTime);
    }
}
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// TEST ONLY (Water scene). Fly around and throw things into the water.
///   Hold Right Mouse  - look around
///   W A S D / Q E     - move / down / up   (Shift = fast)
///   Left Click        - throw a floating ball
///   F                 - throw a floating crate
///   R                 - throw a rock (sinks)
/// </summary>
public class WaterTestCamera : MonoBehaviour
{
    public float moveSpeed = 10f;
    public float fastMultiplier = 4f;
    public float lookSensitivity = 0.15f;
    public float throwSpeed = 18f;

    public Material floatMaterial;
    public Material rockMaterial;

    float yaw, pitch;

    void Start()
    {
        // Safety: never take over the camera in the real game map.
        if (gameObject.scene.name == "MAP")
        {
            Debug.LogWarning("[Water] WaterTestCamera is test-only and was turned off in MAP.");
            enabled = false;
            return;
        }

        Vector3 e = transform.eulerAngles;
        yaw = e.y;
        pitch = e.x > 180f ? e.x - 360f : e.x;
    }

    void Update()
    {
        var kb = Keyboard.current;
        var mouse = Mouse.current;
        if (kb == null || mouse == null) return;

        if (mouse.rightButton.isPressed)
        {
            Vector2 d = mouse.delta.ReadValue();
            yaw += d.x * lookSensitivity;
            pitch = Mathf.Clamp(pitch - d.y * lookSensitivity, -89f, 89f);
            transform.rotation = Quaternion.Euler(pitch, yaw, 0f);
        }

        Vector3 move = Vector3.zero;
        if (kb.wKey.isPressed) move += transform.forward;
        if (kb.sKey.isPressed) move -= transform.forward;
        if (kb.dKey.isPressed) move += transform.right;
        if (kb.aKey.isPressed) move -= transform.right;
        if (kb.eKey.isPressed) move += Vector3.up;
        if (kb.qKey.isPressed) move -= Vector3.up;
        float speed = moveSpeed * (kb.leftShiftKey.isPressed ? fastMultiplier : 1f);
        transform.position += move * (speed * Time.deltaTime);

        if (mouse.leftButton.wasPressedThisFrame) Throw(PrimitiveType.Sphere, 0.8f, 5f, true);
        if (kb.fKey.wasPressedThisFrame) Throw(PrimitiveType.Cube, 1f, 15f, true);
        if (kb.rKey.wasPressedThisFrame) Throw(PrimitiveType.Cube, 0.5f, 10f, false);
    }

    void Throw(PrimitiveType shape, float scale, float mass, bool floats)
    {
        GameObject go = GameObject.CreatePrimitive(shape);
        go.name = floats ? "Thrown Floater" : "Thrown Rock";
        go.transform.position = transform.position + transform.forward * 2f;
        go.transform.rotation = Random.rotation;
        go.transform.localScale = Vector3.one * scale;

        var r = go.GetComponent<Renderer>();
        Material m = floats ? floatMaterial : rockMaterial;
        if (m != null) r.sharedMaterial = m;

        var rb = go.AddComponent<Rigidbody>();
        rb.mass = mass;
        rb.linearVelocity = transform.forward * throwSpeed;
        if (floats) go.AddComponent<Buoyancy>();

        Destroy(go, 60f);
    }
}

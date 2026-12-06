using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Pressure plate in the floor. When the player steps on it, it sinks with a click and sets off every trap in
/// "Arrow Walls", brings out every trap in "Hidden Traps" (and anything hooked to On Pressed, e.g. a fire trap's Fire()). Put its pivot on the floor:
/// the plate sticks up a little and sinks flush when pressed. The plate is generated from the settings (not saved).
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(BoxCollider))]
public class TemplePressurePlate : MonoBehaviour
{
    [Header("Traps it sets off")]
    [Tooltip("Arrow walls fired by this plate. One plate can fire several walls, and several plates can fire the same wall.")]
    public List<TempleArrowWall> arrowWalls = new List<TempleArrowWall>();
    [Tooltip("Hidden traps that come out of their hiding spots and start working when this plate is stepped on (once).")]
    public List<TempleHiddenTrap> hiddenTraps = new List<TempleHiddenTrap>();
    [Tooltip("Anything else to run when the plate goes down.")]
    public UnityEvent onPressed = new UnityEvent();
    [Tooltip("Runs when the plate comes back up.")]
    public UnityEvent onReleased = new UnityEvent();

    [Header("Plate")]
    [Tooltip("Width (X) and length (Z) of the plate (metres).")]
    public Vector2 size = new Vector2(0.8f, 0.8f);
    [Tooltip("Stone rim around the plate (metres, 0 = no rim).")]
    [Min(0f)] public float rimWidth = 0.06f;
    [Tooltip("How far the plate sticks up and sinks when stepped on (metres).")]
    [Range(0.005f, 0.1f)] public float pressDepth = 0.03f;
    [Tooltip("How fast it sinks / rises (metres per second).")]
    [Min(0.01f)] public float pressSpeed = 0.25f;
    [Tooltip("Seconds it stays down after the player steps off.")]
    [Min(0f)] public float releaseDelay = 0.3f;
    [Tooltip("Works only once, then stays down for good.")]
    public bool oneShot = false;
    [Tooltip("Also pressed by heavy physics objects (crates, rocks), not only the player.")]
    public bool heavyObjectsToo = false;
    [Min(0.1f)] public float textureSize = 1f;

    [Header("Sound (optional)")]
    [Tooltip("Plays when the plate goes down (click).")]
    public AudioClip pressSound;
    [Tooltip("Plays when it comes back up.")]
    public AudioClip releaseSound;
    [Range(0f, 1f)] public float volume = 1f;

    [Header("Materials (filled in by the setup tool)")]
    public Material plateMaterial;
    public Material rimMaterial;

    readonly HashSet<Collider> onTop = new HashSet<Collider>();
    Transform plate;
    Mesh plateMesh, rimMesh;
    bool pressed, used;
    float releaseAt, depth;
    bool dirty = true;

    public bool IsPressed => pressed;

    void OnValidate() => dirty = true;
    void OnEnable() { dirty = true; onTop.Clear(); pressed = false; depth = 0f; }

    void Update()
    {
        if (dirty || plate == null || plateMesh == null) { dirty = false; Rebuild(); }
        if (!Application.isPlaying) { plate.localPosition = Vector3.zero; return; }

        onTop.RemoveWhere(c => c == null || !c.enabled || !c.gameObject.activeInHierarchy);
        bool someone = onTop.Count > 0;
        if (someone) releaseAt = Time.time + releaseDelay;

        if (!pressed && someone && !used) Press();
        else if (pressed && !someone && !oneShot && Time.time >= releaseAt) Release();

        depth = Mathf.MoveTowards(depth, pressed ? pressDepth : 0f, pressSpeed * Time.deltaTime);
        plate.localPosition = new Vector3(0f, -depth, 0f);
    }

    void Press()
    {
        pressed = true;
        if (oneShot) used = true;
        Play(pressSound);
        foreach (var w in arrowWalls)
            if (w != null) { w.SetHeld(true); w.Activate(); }
        foreach (var h in hiddenTraps) if (h != null) h.Reveal();
        onPressed.Invoke();
    }

    void Release()
    {
        pressed = false;
        Play(releaseSound);
        foreach (var w in arrowWalls) if (w != null) w.SetHeld(false);
        onReleased.Invoke();
    }

    void OnTriggerEnter(Collider other) { if (Counts(other)) onTop.Add(other); }
    void OnTriggerStay(Collider other) { if (Counts(other)) onTop.Add(other); }
    void OnTriggerExit(Collider other) => onTop.Remove(other);

    bool Counts(Collider c)
    {
        if (c.GetComponentInParent<Cube_Player_Movement>() != null) return true;   // any part of the player (its feet sensor too)
        if (c.isTrigger) return false;
        return heavyObjectsToo && c.attachedRigidbody != null && !c.attachedRigidbody.isKinematic;
    }

    void Play(AudioClip clip)
    {
        if (clip != null) AudioSource.PlayClipAtPoint(clip, transform.position, volume);
    }

    [ContextMenu("Rebuild")]
    public void Rebuild()
    {
        float hx = size.x * 0.5f, hz = size.y * 0.5f, gap = 0.006f;

        // the plate: a slab sticking up by pressDepth
        var pb = new TempleTrapMeshes.Builder(1) { uvScale = 1f / textureSize };
        pb.Box(0, new Vector3(-hx + gap, -0.05f, -hz + gap), new Vector3(hx - gap, pressDepth, hz - gap), false);
        plateMesh = pb.ToMesh("Pressure Plate", plateMesh);

        // the rim around it, a touch higher than the plate
        var rb = new TempleTrapMeshes.Builder(1) { uvScale = 1f / textureSize };
        if (rimWidth > 0f)
        {
            float r = rimWidth, top = pressDepth + 0.01f;
            rb.Box(0, new Vector3(-hx - r, -0.02f, hz), new Vector3(hx + r, top, hz + r), false);
            rb.Box(0, new Vector3(-hx - r, -0.02f, -hz - r), new Vector3(hx + r, top, -hz), false);
            rb.Box(0, new Vector3(-hx - r, -0.02f, -hz), new Vector3(-hx, top, hz), false);
            rb.Box(0, new Vector3(hx, -0.02f, -hz), new Vector3(hx + r, top, hz), false);
        }
        rimMesh = rb.ToMesh("Pressure Plate Rim", rimMesh);

        plate = Part("Plate", plateMesh, plateMaterial);
        Part("Rim", rimMesh, rimMaterial != null ? rimMaterial : plateMaterial);

        var box = GetComponent<BoxCollider>();
        box.isTrigger = true;
        box.center = new Vector3(0f, 0.25f, 0f);
        box.size = new Vector3(size.x, 0.5f, size.y);
    }

    Transform Part(string name, Mesh m, Material mat)
    {
        Transform t = transform.Find(name);
        if (t == null)
        {
            var go = new GameObject(name) { hideFlags = HideFlags.DontSave };
            go.layer = gameObject.layer;
            t = go.transform;
            t.SetParent(transform, false);
            go.AddComponent<MeshFilter>();
            go.AddComponent<MeshRenderer>();
        }
        t.GetComponent<MeshFilter>().sharedMesh = m;
        t.GetComponent<MeshRenderer>().sharedMaterial = mat;
        return t;
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.85f, 0.2f, 0.8f);
        foreach (var w in arrowWalls)
            if (w != null) Gizmos.DrawLine(transform.position + Vector3.up * 0.05f, w.transform.TransformPoint(0f, w.height * 0.5f, 0f));
        Gizmos.color = new Color(1f, 0.5f, 0.15f, 0.8f);
        foreach (var h in hiddenTraps)
            if (h != null) Gizmos.DrawLine(transform.position + Vector3.up * 0.05f, h.transform.position);
    }
}

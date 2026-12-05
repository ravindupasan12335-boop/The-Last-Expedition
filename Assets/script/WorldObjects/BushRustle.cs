using UnityEngine;

/// <summary>
/// A decoration bush you walk straight through: no collider, nothing to interact with. When the player moves
/// through it, it leans away and springs back (shakes), and it sways a little in the wind.
/// Only its first child ("Sway", pivot at the bottom of the bush) is rotated, so put the model under that.
///
/// Made by Tools > The Last Expedition > World Objects > Setup Rose Bush.
/// </summary>
[DisallowMultipleComponent]
public class BushRustle : MonoBehaviour
{
    [Header("Walking through")]
    [Tooltip("How close the player has to be to push the bush (metres, from its centre). 0 = from the bush's size.")]
    public float radius = 0f;
    [Tooltip("How hard the player's movement pushes it.")]
    public float pushStrength = 60f;
    [Tooltip("Furthest it leans (degrees).")]
    public float maxLean = 12f;
    [Tooltip("How fast it springs back (higher = stiffer, quicker shake).")]
    public float stiffness = 60f;
    [Tooltip("How quickly the shaking dies down.")]
    public float damping = 5f;
    [Tooltip("Played when the player walks into it (optional).")]
    public AudioClip rustleSound;
    [Range(0f, 1f)] public float rustleVolume = 0.6f;

    [Header("Wind")]
    [Tooltip("Gentle idle sway (degrees). 0 = still.")]
    public float windAngle = 0.6f;
    public float windSpeed = 1.2f;
    [Tooltip("The bush only moves when the player is this close (metres): far bushes cost nothing.")]
    public float activeDistance = 40f;

    static Transform player;
    static float nextPlayerSearch;

    Transform sway;
    Quaternion restRotation;
    Vector2 lean, leanVelocity;   // lean direction on the ground plane (world x, z), in degrees
    Vector3 lastPlayerPos;
    bool playerWasInside;
    float phase;

    void Awake()
    {
        sway = transform.childCount > 0 ? transform.GetChild(0) : null;
        if (sway != null) restRotation = sway.localRotation;
        phase = Random.value * 100f;
        if (radius <= 0f)
        {
            Bounds b = new Bounds(transform.position, Vector3.zero);
            bool first = true;
            foreach (Renderer r in GetComponentsInChildren<Renderer>())
            {
                if (first) { b = r.bounds; first = false; } else b.Encapsulate(r.bounds);
            }
            radius = Mathf.Max(0.3f, Mathf.Max(b.extents.x, b.extents.z) * 0.85f);
        }
    }

    static Transform Player()
    {
        if (player == null && Time.unscaledTime >= nextPlayerSearch)
        {
            nextPlayerSearch = Time.unscaledTime + 1f;
            Cube_Player_Movement p = FindAnyObjectByType<Cube_Player_Movement>();
            if (p != null) player = p.transform;
        }
        return player;
    }

    void Update()
    {
        if (sway == null) return;
        Transform p = Player();
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        Vector3 flat = Vector3.zero;
        float distance = float.MaxValue;
        if (p != null)
        {
            flat = p.position - transform.position;
            flat.y = 0f;
            distance = flat.magnitude;
        }
        bool near = distance < activeDistance;
        if (!near && lean.sqrMagnitude < 0.0001f && leanVelocity.sqrMagnitude < 0.0001f) return;   // far and still

        // The player pushes it the way they're walking, harder the faster they go.
        bool inside = p != null && distance < radius && Mathf.Abs(p.position.y - transform.position.y) < 3f;
        if (inside)
        {
            Vector3 move = (p.position - lastPlayerPos) / dt;
            move.y = 0f;
            float speed = move.magnitude;
            if (speed > 0.2f && speed < 30f)
            {
                Vector3 dir = move / speed;
                leanVelocity += new Vector2(dir.x, dir.z) * pushStrength * Mathf.Min(speed, 8f) * dt;
                if (!playerWasInside && rustleSound != null) AudioSource.PlayClipAtPoint(rustleSound, transform.position, rustleVolume);
            }
        }
        playerWasInside = inside;
        if (p != null) lastPlayerPos = p.position;

        // Spring back to upright, shaking less and less.
        leanVelocity += (-stiffness * lean - damping * leanVelocity) * dt;
        lean += leanVelocity * dt;
        if (lean.magnitude > maxLean) { lean = lean.normalized * maxLean; leanVelocity *= 0.5f; }

        Vector2 total = lean;
        if (near && windAngle > 0f)
        {
            float t = Time.time * windSpeed + phase;
            total += new Vector2(Mathf.Sin(t), Mathf.Sin(t * 0.73f + 1.3f) * 0.6f) * windAngle;
        }

        float angle = total.magnitude;
        if (angle < 0.001f) { sway.localRotation = restRotation; return; }
        Vector3 worldDir = new Vector3(total.x, 0f, total.y) / angle;
        Vector3 worldAxis = Vector3.Cross(Vector3.up, worldDir);   // tip over towards worldDir
        Vector3 localAxis = transform.InverseTransformDirection(worldAxis);
        sway.localRotation = Quaternion.AngleAxis(angle, localAxis) * restRotation;
    }
}

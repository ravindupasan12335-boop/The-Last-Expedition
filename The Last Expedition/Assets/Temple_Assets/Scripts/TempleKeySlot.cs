using System.Collections;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Stone key slot: a temple plaque with one key's exact shape carved into it (made by
/// Tools > Temple > Keys > Create Key Slots For Selected Door). Look at it with the matching key in your inventory and
/// press F: the key is taken from the inventory and pressed into the carving. When every slot of the same door has its
/// key, the door opens (and On All Keys In runs).
/// </summary>
[DisallowMultipleComponent]
public class TempleKeySlot : MonoBehaviour, IInteractable
{
    [Header("Key")]
    [Tooltip("Inventory name of the key that fits (the key's Item Name), e.g. \"Temple Key 1\".")]
    public string keyItemName = "Temple Key 1";

    [Header("What it opens")]
    [Tooltip("Opens when every slot linked to this door has its key.")]
    public TempleRingDoubleDoor door;
    [Tooltip("Wait after the last key goes in before the door opens (seconds).")]
    [Min(0f)] public float openDelay = 0.8f;
    [Tooltip("Runs when every slot of this door has its key (for anything else: lights, a sound, a cutscene...).")]
    public UnityEvent onAllKeysIn = new UnityEvent();
    [Tooltip("Runs when this slot gets its key.")]
    public UnityEvent onKeyIn = new UnityEvent();

    [Header("Glow when the key is in")]
    [Tooltip("The carving lights up behind the key, so the key's shape shows against it.")]
    public bool glow = true;
    public Color glowColor = new Color(1f, 0.97f, 0.9f);
    [Tooltip("How bright the carving shines behind the key (with bloom it glows; 1 = just bright white).")]
    [Range(0f, 10f)] public float carvingGlow = 3f;
    [Tooltip("A small light in front of the slot that lights the key and the plaque (0 = no light).")]
    [Range(0f, 10f)] public float lightIntensity = 1.5f;
    [Tooltip("How far that light reaches (metres).")]
    [Min(0.05f)] public float lightRange = 1.2f;
    [Tooltip("Seconds to fade the glow in.")]
    [Min(0f)] public float glowFadeIn = 0.8f;
    [Tooltip("A short brighter flash when the key goes in, then it settles.")]
    public bool flashOnInsert = true;

    [Header("Sound (optional)")]
    [Tooltip("Plays when the key goes in (stone and metal click).")]
    public AudioClip insertSound;
    [Tooltip("Plays when the last key goes in and the lock opens.")]
    public AudioClip unlockSound;
    [Range(0f, 1f)] public float volume = 1f;
    [Tooltip("Message when you try without the right key.")]
    public string needKeyMessage = "This needs a key with this shape";

    [Header("Made by the setup tool (where the key sits in the carving)")]
    public Vector3 keyLocalPosition;
    public Quaternion keyLocalRotation = Quaternion.identity;
    public Vector3 keyLocalScale = Vector3.one;
    [Tooltip("Used to show the key if the picked-up key object can't be found.")]
    public Mesh keyMesh;
    public Material[] keyMaterials;

    public bool HasKey { get; private set; }

    public void Interact(Cube_Player_Movement player)
    {
        if (HasKey) return;
        GameObject keyObject;
        if (!TakeKey(player, out keyObject))
        {
            BuildingPlacer.ShowMessage(needKeyMessage);
            return;
        }
        HasKey = true;
        StartCoroutine(Insert(keyObject));
    }

    bool TakeKey(Cube_Player_Movement player, out GameObject keyObject)
    {
        keyObject = null;
        InventoryItemCounter counter = player != null ? player.GetComponent<InventoryItemCounter>() : null;
        if (counter == null) counter = FindAnyObjectByType<InventoryItemCounter>();
        if (counter == null || counter.GetCount(keyItemName) <= 0 || !counter.RemoveItem(keyItemName, 1)) return false;
        keyObject = counter.TakeCarriedObject(keyItemName);
        return true;
    }

    IEnumerator Insert(GameObject key)
    {
        if (key == null)
        {
            // the key's own object is gone: show a copy
            key = new GameObject(keyItemName);
            key.AddComponent<MeshFilter>().sharedMesh = keyMesh;
            key.AddComponent<MeshRenderer>().sharedMaterials = keyMaterials;
        }
        // it becomes part of the lock: no physics, can't be picked up again
        foreach (var c in key.GetComponentsInChildren<Collider>(true)) c.enabled = false;
        foreach (var b in key.GetComponentsInChildren<Rigidbody>(true)) { b.isKinematic = true; b.detectCollisions = false; }
        foreach (var item in key.GetComponentsInChildren<InventoryItemObject>(true)) item.enabled = false;

        key.transform.SetParent(transform, false);
        key.transform.localRotation = keyLocalRotation;
        Vector3 s = transform.lossyScale;
        key.transform.localScale = new Vector3(keyLocalScale.x / Mathf.Max(1e-5f, s.x), keyLocalScale.y / Mathf.Max(1e-5f, s.y), keyLocalScale.z / Mathf.Max(1e-5f, s.z));
        key.SetActive(true);

        // slides in from in front of the slot
        Vector3 from = keyLocalPosition + Vector3.forward * 0.25f;
        for (float t = 0f; t < 1f; t += Time.deltaTime / 0.45f)
        {
            key.transform.localPosition = Vector3.Lerp(from, keyLocalPosition, Mathf.SmoothStep(0f, 1f, t));
            yield return null;
        }
        key.transform.localPosition = keyLocalPosition;
        if (insertSound != null) AudioSource.PlayClipAtPoint(insertSound, transform.position, volume);
        if (glow) StartCoroutine(Glow());
        onKeyIn.Invoke();

        if (!AllKeysIn()) yield break;
        if (unlockSound != null) AudioSource.PlayClipAtPoint(unlockSound, transform.position, volume);
        if (openDelay > 0f) yield return new WaitForSeconds(openDelay);
        if (door != null) door.Open();
        foreach (var slot in Linked()) slot.onAllKeysIn.Invoke();
    }

    // The carving (second material of the plaque) shines and a soft light comes on in front of the key.
    IEnumerator Glow()
    {
        var rend = GetComponent<MeshRenderer>();
        int carving = rend != null && rend.sharedMaterials.Length > 1 ? 1 : 0;
        Material mat = rend != null && rend.sharedMaterials.Length > carving ? rend.sharedMaterials[carving] : null;
        if (mat != null) mat.EnableKeyword("_EMISSION");   // (already on for the carving material)
        var block = new MaterialPropertyBlock();
        Color start = mat != null && mat.HasProperty("_EmissionColor") ? mat.GetColor("_EmissionColor") : Color.black;

        Light lamp = null;
        if (lightIntensity > 0f)
        {
            var go = new GameObject("Key Glow");
            go.transform.SetParent(transform, false);
            float front = 0.06f;
            var mf = GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null) front = Mathf.Max(0.05f, mf.sharedMesh.bounds.size.z * 0.6f);
            go.transform.localPosition = keyLocalPosition + Vector3.forward * front;
            lamp = go.AddComponent<Light>();
            lamp.type = LightType.Point;
            lamp.color = glowColor;
            lamp.range = lightRange;
            lamp.shadows = LightShadows.None;
            lamp.intensity = 0f;
        }

        float flash = flashOnInsert ? 2f : 1f;
        for (float t = 0f; ; t += Time.deltaTime)
        {
            float up = glowFadeIn > 0f ? Mathf.Clamp01(t / glowFadeIn) : 1f;
            float k = Mathf.SmoothStep(0f, 1f, up);
            // flash: overshoot to 'flash' times as bright, then settle over half a second
            float settle = flashOnInsert ? Mathf.Lerp(flash, 1f, Mathf.Clamp01((t - glowFadeIn) / 0.5f)) : 1f;
            float level = up < 1f ? k * flash : settle;
            if (rend != null)
            {
                rend.GetPropertyBlock(block, carving);
                block.SetColor("_EmissionColor", Color.Lerp(start, glowColor * carvingGlow, Mathf.Min(level, 1f)) * Mathf.Max(level, 1f));
                rend.SetPropertyBlock(block, carving);
            }
            if (lamp != null) lamp.intensity = lightIntensity * level;
            if (up >= 1f && (!flashOnInsert || t >= glowFadeIn + 0.5f)) break;
            yield return null;
        }
    }

    /// <summary>Every slot that opens the same door (or just this one if it has no door).</summary>
    public TempleKeySlot[] Linked()
    {
        if (door == null) return new[] { this };
        return System.Array.FindAll(FindObjectsByType<TempleKeySlot>(FindObjectsInactive.Include, FindObjectsSortMode.None), s => s.door == door);
    }

    public bool AllKeysIn()
    {
        foreach (var s in Linked()) if (!s.HasKey) return false;
        return true;
    }

    void OnDrawGizmosSelected()
    {
        if (door == null) return;
        Gizmos.color = new Color(1f, 0.8f, 0.2f, 0.8f);
        var wall = door.Wall; var o = door.Opening;
        Vector3 target = wall != null && o != null ? wall.transform.TransformPoint(wall.PointAt(o.angle, 1.5f)) : door.transform.position;
        Gizmos.DrawLine(transform.position, target);
    }
}

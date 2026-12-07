using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Where a group of fish lives. Put it on the water (a pond, a river or the sea): its fish only swim inside
/// this rectangle (seen from above) and only under the water, so they never leave it.
/// It keeps Count fish alive: fish caught or killed come back after Respawn Seconds (out of the player's sight).
/// Place fish in the editor with the "Place Fish Now" button (they are children of the area), or let it
/// spawn them when the game starts. Colours are picked from the fish's Colour Variants.
/// Create one with Tools > The Last Expedition > Fish > Create Fish Area.
/// </summary>
public class FishArea : MonoBehaviour
{
    [Tooltip("The fish prefab (has FishAI).")]
    public GameObject fishPrefab;
    [Tooltip("How many fish live here.")]
    [Range(1, 60)] public int count = 6;
    [Tooltip("Size of the area seen from above (x = width, y = length), turned with this object.")]
    public Vector2 size = new Vector2(10f, 10f);
    [Tooltip("Fish swim at most this deep under the surface (m) - keep it shallow so they can be seen and speared.")]
    [Min(0.3f)] public float maxSwimDepth = 1.2f;
    [Tooltip("Random size of each fish (min-max).")]
    public Vector2 sizeRange = new Vector2(0.8f, 1.3f);
    [Tooltip("A caught / killed fish comes back after this long (seconds). 0 = never.")]
    [Min(0f)] public float respawnSeconds = 120f;
    [Tooltip("New fish only appear when the player is at least this far away (m).")]
    public float respawnHiddenDistance = 18f;
    [Tooltip("Tints for this area's fish (empty = the fish prefab's own Colour Variants).")]
    public Color[] colourVariants = new Color[0];

    readonly List<FishAI> fish = new List<FishAI>();
    readonly List<float> waiting = new List<float>();   // times when a missing fish comes back
    Transform player;

    public IReadOnlyList<FishAI> Fish => fish;

    void Start()
    {
        foreach (FishAI f in GetComponentsInChildren<FishAI>()) Adopt(f);
        for (int i = fish.Count; i < count; i++) Spawn(false);
        var p = FindAnyObjectByType<Cube_Player_Movement>();
        if (p != null) player = p.transform;
    }

    void Adopt(FishAI f)
    {
        if (f == null || fish.Contains(f)) return;
        f.area = this;
        if (colourVariants != null && colourVariants.Length > 0 && f.colourIndex < 0) f.colourVariants = colourVariants;
        fish.Add(f);
    }

    void Update()
    {
        if (waiting.Count == 0) return;
        for (int i = waiting.Count - 1; i >= 0; i--)
        {
            if (Time.time < waiting[i]) continue;
            if (player != null && Vector3.Distance(player.position, transform.position) < respawnHiddenDistance + Mathf.Max(size.x, size.y) * 0.5f)
                continue;
            if (Spawn(false) != null) waiting.RemoveAt(i);
        }
    }

    /// <summary>A dead fish no longer counts: a new one comes later.</summary>
    public void OnFishDied(FishAI f)
    {
        if (!fish.Remove(f)) return;
        if (respawnSeconds > 0f) waiting.Add(Time.time + respawnSeconds);
    }

    public void OnFishGone(FishAI f)
    {
        if (fish.Remove(f) && respawnSeconds > 0f && Application.isPlaying) waiting.Add(Time.time + respawnSeconds);
    }

    // ------------------------------------------------------------------ area

    public bool ContainsXZ(Vector3 p)
    {
        Vector3 l = transform.InverseTransformPoint(p);
        Vector3 s = transform.lossyScale;
        return Mathf.Abs(l.x * s.x) <= size.x * 0.5f && Mathf.Abs(l.z * s.z) <= size.y * 0.5f;
    }

    public Vector3 RandomXZ()
    {
        Vector3 local = new Vector3(Random.Range(-0.5f, 0.5f) * size.x, 0f, Random.Range(-0.5f, 0.5f) * size.y);
        Vector3 s = transform.lossyScale;
        local.x /= Mathf.Max(0.001f, Mathf.Abs(s.x)); local.z /= Mathf.Max(0.001f, Mathf.Abs(s.z));
        return transform.TransformPoint(local);
    }

    /// <summary>A random spot under the water inside the area (false if it found none).</summary>
    public bool RandomWaterPoint(out Vector3 point)
    {
        for (int i = 0; i < 30; i++)
        {
            Vector3 p = RandomXZ();
            if (!FishAI.WaterAt(p, out float surface, out float bottom)) continue;
            bottom = Mathf.Max(bottom, surface - maxSwimDepth);
            float depth = surface - bottom;
            if (depth < 0.15f) continue;
            float m = Mathf.Min(0.2f, depth * 0.3f);
            p.y = Random.Range(bottom + m, surface - m);
            point = p;
            return true;
        }
        point = transform.position;
        return false;
    }

    /// <summary>Makes one fish in the water of this area (in the editor too). Null if there is no water here.</summary>
    public FishAI Spawn(bool inEditor)
    {
        if (fishPrefab == null || !RandomWaterPoint(out Vector3 p)) return null;
        GameObject go;
#if UNITY_EDITOR
        if (inEditor && !Application.isPlaying)
        {
            go = (GameObject)UnityEditor.PrefabUtility.InstantiatePrefab(fishPrefab, transform);
            go.transform.SetPositionAndRotation(p, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
        }
        else
#endif
            go = Instantiate(fishPrefab, p, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f), transform);

        go.transform.localScale = fishPrefab.transform.localScale * Random.Range(sizeRange.x, sizeRange.y);
        FishAI f = go.GetComponent<FishAI>();
        if (f != null)
        {
            if (colourVariants != null && colourVariants.Length > 0) f.colourVariants = (Color[])colourVariants.Clone();
            f.colourIndex = f.colourVariants != null && f.colourVariants.Length > 0 ? Random.Range(0, f.colourVariants.Length) : -1;
            if (Application.isPlaying) Adopt(f);
            else f.ApplyColour();
        }
        return f;
    }

    void OnDrawGizmos()
    {
        Gizmos.matrix = Matrix4x4.TRS(transform.position, transform.rotation, Vector3.one);
        Gizmos.color = new Color(0.1f, 0.75f, 1f, 0.9f);
        Gizmos.DrawWireCube(Vector3.zero, new Vector3(size.x, 0.05f, size.y));
        Gizmos.color = new Color(0.1f, 0.75f, 1f, 0.08f);
        Gizmos.DrawCube(Vector3.zero, new Vector3(size.x, 0.05f, size.y));
        Gizmos.matrix = Matrix4x4.identity;
    }
}

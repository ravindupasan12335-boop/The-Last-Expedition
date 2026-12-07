using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The facility building's power. Every light inside the building (its own ceiling lights plus any other
/// Light inside its bounds) starts OFF; when the generator is started (RadioQuest.GeneratorStarted) they
/// flicker on one after another and the tube fixtures start glowing.
/// Put on the root "Facility Lights" object made by Tools > The Last Expedition > Radio Quest > Add Facility Lights.
/// </summary>
public class FacilityPower : MonoBehaviour
{
    [Tooltip("The building - every Light inside its bounds is powered by the generator.")]
    public Transform building;
    [Tooltip("Ceiling tube fixtures: their material swaps from Off to On.")]
    public Renderer[] fixtures = new Renderer[0];
    public Material offMaterial, onMaterial;
    [Tooltip("Seconds between one light and the next coming on.")]
    public float stagger = 0.35f;
    public AudioClip powerOnSound;

    readonly List<Light> lights = new List<Light>();
    readonly List<float> intensity = new List<float>();
    readonly List<FlickeringLight> flickers = new List<FlickeringLight>();
    bool powered;

    void Start()
    {
        CollectLights();
        if (RadioQuest.IsDone(RadioQuest.GeneratorStarted)) { SetAll(true); powered = true; return; }
        SetAll(false);
        RadioQuest.Progress += OnProgress;
    }

    void OnDestroy() => RadioQuest.Progress -= OnProgress;

    void OnProgress(string key)
    {
        if (key != RadioQuest.GeneratorStarted || powered) return;
        powered = true;
        StartCoroutine(PowerOn());
    }

    void CollectLights()
    {
        // own ceiling lights first, in the same order as the fixtures, then any other light in the building
        var found = new List<Light>(GetComponentsInChildren<Light>(true));
        if (building != null)
        {
            Bounds b = BuildingBounds();
            foreach (Light l in FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (l.type != LightType.Directional && !found.Contains(l) && b.Contains(l.transform.position)
                    && l.GetComponentInParent<Cube_Player_Movement>() == null      // never the player's torch
                    && l.GetComponentInParent<GeneratorPowered>() == null) found.Add(l); // those power themselves
        }
        foreach (Light l in found)
        {
            lights.Add(l);
            intensity.Add(l.intensity);
            FlickeringLight f = l.GetComponent<FlickeringLight>();
            if (f != null) flickers.Add(f);
        }
    }

    Bounds BuildingBounds()
    {
        Renderer[] rs = building.GetComponentsInChildren<Renderer>();
        Bounds b = rs.Length > 0 ? rs[0].bounds : new Bounds(building.position, Vector3.one);
        foreach (Renderer r in rs) b.Encapsulate(r.bounds);
        b.Expand(0.5f);
        return b;
    }

    void SetAll(bool on)
    {
        foreach (FlickeringLight f in flickers) if (f != null) f.enabled = on;
        for (int i = 0; i < lights.Count; i++) if (lights[i] != null) Set(i, on ? 1f : 0f);
        foreach (Renderer r in fixtures) Glow(r, on);
    }

    void Set(int i, float k)
    {
        lights[i].enabled = k > 0.001f;
        lights[i].intensity = intensity[i] * k;
    }

    void Glow(Renderer r, bool on)
    {
        if (r == null) return;
        Material m = on ? onMaterial : offMaterial;
        if (m != null) r.sharedMaterial = m;
    }

    IEnumerator PowerOn()
    {
        if (powerOnSound != null) AudioSource.PlayClipAtPoint(powerOnSound, transform.position);
        yield return new WaitForSeconds(0.6f);
        BuildingPlacer.ShowMessage("The facility lights flicker on", 3f);

        // each light stutters a few times, then stays on
        int count = Mathf.Max(lights.Count, fixtures.Length);
        for (int i = 0; i < count; i++)
        {
            StartCoroutine(Stutter(i));
            yield return new WaitForSeconds(stagger);
        }
    }

    IEnumerator Stutter(int i)
    {
        Renderer fixture = i < fixtures.Length ? fixtures[i] : null;
        bool hasLight = i < lights.Count && lights[i] != null;
        int flashes = Random.Range(2, 5);
        for (int f = 0; f < flashes; f++)
        {
            if (hasLight) Set(i, Random.Range(0.4f, 1f));
            Glow(fixture, true);
            yield return new WaitForSeconds(Random.Range(0.04f, 0.12f));
            if (hasLight) Set(i, 0f);
            Glow(fixture, false);
            yield return new WaitForSeconds(Random.Range(0.05f, 0.2f));
        }
        if (hasLight)
        {
            Set(i, 1f);
            FlickeringLight fl = lights[i].GetComponent<FlickeringLight>();
            if (fl != null) fl.enabled = true;
        }
        Glow(fixture, true);
    }
}

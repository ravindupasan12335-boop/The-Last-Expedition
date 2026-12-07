using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Lights powered by the radio-quest generator. Every Light under this object (itself included) stays OFF,
/// and the glow renderers show no emission, until RadioQuest.GeneratorStarted. Then they stutter on one after
/// another and any FlickeringLight on them starts. A save that already has the generator running starts them on.
/// Added by Tools > The Last Expedition > Research Station > Add Station Lights (open scene).
/// </summary>
public class GeneratorPowered : MonoBehaviour
{
    [Tooltip("Fixture meshes that glow: emission is forced to black while the power is off.")]
    public Renderer[] glowRenderers = new Renderer[0];
    [Tooltip("Wait after the generator starts before the first light comes on.")]
    public float delay = 0.8f;
    [Tooltip("Seconds between one light and the next coming on.")]
    public float stagger = 0.3f;

    static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
    readonly List<Light> lights = new List<Light>();
    readonly List<float> intensity = new List<float>();
    MaterialPropertyBlock mpb;
    bool powered;

    void Start()
    {
        mpb = new MaterialPropertyBlock();
        foreach (Light l in GetComponentsInChildren<Light>(true))
        {
            lights.Add(l);
            intensity.Add(l.intensity);
        }
        if (RadioQuest.IsDone(RadioQuest.GeneratorStarted)) { powered = true; SetAll(true); return; }
        SetAll(false);
        RadioQuest.Progress += OnProgress;
    }

    void OnDestroy() => RadioQuest.Progress -= OnProgress;

    void OnProgress(string key)
    {
        if (key != RadioQuest.GeneratorStarted || powered) return;
        powered = true;
        RadioQuest.Progress -= OnProgress;
        StartCoroutine(PowerOn());
    }

    void SetAll(bool on)
    {
        for (int i = 0; i < lights.Count; i++) Set(i, on ? 1f : 0f);
        Glow(on);
    }

    void Set(int i, float k)
    {
        Light l = lights[i];
        if (l == null) return;
        FlickeringLight f = l.GetComponent<FlickeringLight>();
        if (f != null) f.enabled = k >= 1f;
        l.enabled = k > 0.001f;
        if (l.enabled) l.intensity = intensity[i] * k;   // off = disabled only, so the stored intensity survives
    }

    void Glow(bool on)
    {
        foreach (Renderer r in glowRenderers)
        {
            if (r == null) continue;
            if (on) r.SetPropertyBlock(null);          // back to the material's own emission
            else
            {
                r.GetPropertyBlock(mpb);
                mpb.SetColor(EmissionId, Color.black);
                r.SetPropertyBlock(mpb);
            }
        }
    }

    IEnumerator PowerOn()
    {
        yield return new WaitForSeconds(delay);
        Glow(true);
        for (int i = 0; i < lights.Count; i++)
        {
            StartCoroutine(Stutter(i));
            yield return new WaitForSeconds(stagger);
        }
    }

    IEnumerator Stutter(int i)
    {
        int flashes = Random.Range(2, 5);
        for (int f = 0; f < flashes; f++)
        {
            Set(i, Random.Range(0.4f, 0.9f));
            yield return new WaitForSeconds(Random.Range(0.04f, 0.12f));
            Set(i, 0f);
            yield return new WaitForSeconds(Random.Range(0.05f, 0.2f));
        }
        Set(i, 1f);
    }
}

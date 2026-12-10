using UnityEngine;

// Faulty fluorescent / lamp flicker: the light (and the fixture's emissive glow) mostly stays on,
// then stutters off in short random bursts. Put it on the Light; glowRenderers are the fixture meshes.
[RequireComponent(typeof(Light))]
public class FlickeringLight : MonoBehaviour
{
    public Renderer[] glowRenderers;
    public Color emissionColor = Color.white * 3f;
    [Range(0f, 1f)] public float stutterChance = 0.35f;   // chance per cycle of a burst of flickers
    public Vector2 steadyTime = new Vector2(0.6f, 4f);    // how long it stays lit between bursts
    public Vector2 flickerStep = new Vector2(0.03f, 0.12f);
    [Range(0f, 1f)] public float dimLevel = 0.05f;

    Light lt;
    float baseIntensity, timer;
    int burst;
    MaterialPropertyBlock mpb;
    static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

    void Awake()
    {
        lt = GetComponent<Light>();
        baseIntensity = lt.intensity;
        mpb = new MaterialPropertyBlock();
        timer = Random.Range(steadyTime.x, steadyTime.y);
    }

    void Update()
    {
        timer -= Time.deltaTime;
        if (timer > 0f) return;
        if (burst > 0)
        {
            burst--;
            bool on = burst % 2 == 0;
            Set(on ? Random.Range(0.6f, 1f) : dimLevel);
            timer = Random.Range(flickerStep.x, flickerStep.y);
        }
        else if (Random.value < stutterChance)
        {
            burst = Random.Range(2, 9) * 2;
            Set(dimLevel);
            timer = Random.Range(flickerStep.x, flickerStep.y);
        }
        else
        {
            Set(1f);
            timer = Random.Range(steadyTime.x, steadyTime.y);
        }
    }

    void Set(float k)
    {
        lt.intensity = baseIntensity * k;
        if (glowRenderers == null) return;
        foreach (var r in glowRenderers)
        {
            if (r == null) continue;
            r.GetPropertyBlock(mpb);
            mpb.SetColor(EmissionId, emissionColor * k);
            r.SetPropertyBlock(mpb);
        }
    }
}

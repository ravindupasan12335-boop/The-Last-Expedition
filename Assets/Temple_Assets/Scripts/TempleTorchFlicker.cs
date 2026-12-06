using UnityEngine;

/// <summary>
/// Makes a wall torch's light flicker like a real flame, and switches the light off when the camera is far
/// away so dozens of temple torches stay cheap. Put it on the GameObject that has the torch's Light.
/// </summary>
[RequireComponent(typeof(Light))]
public class TempleTorchFlicker : MonoBehaviour
{
    [Tooltip("How much the brightness wobbles (0 = steady, 0.5 = strong flicker).")]
    [Range(0f, 0.8f)] public float flicker = 0.3f;
    [Tooltip("How fast the flame flickers.")]
    public float speed = 7f;
    [Tooltip("The light is switched off when the camera is further away than this (metres). 0 = never.")]
    public float cullDistance = 45f;

    Light _light;
    float _baseIntensity;
    float _seed;
    Vector3 _basePos;

    void Awake()
    {
        _light = GetComponent<Light>();
        _baseIntensity = _light.intensity;
        _seed = Random.value * 100f;
        _basePos = transform.localPosition;
    }

    void Update()
    {
        var cam = Camera.main;
        if (cam != null && cullDistance > 0f)
        {
            bool near = (cam.transform.position - transform.position).sqrMagnitude < cullDistance * cullDistance;
            if (_light.enabled != near) _light.enabled = near;
            if (!near) return;
        }

        float t = Time.time * speed;
        float n = Mathf.PerlinNoise(_seed, t) * 0.7f + Mathf.PerlinNoise(_seed + 17.3f, t * 2.3f) * 0.3f;
        _light.intensity = _baseIntensity * (1f - flicker + n * flicker * 2f);
        // a tiny wobble of the light makes the shadows on the wall dance a little
        transform.localPosition = _basePos + new Vector3(
            (Mathf.PerlinNoise(_seed + 3f, t * 0.8f) - 0.5f) * 0.04f,
            (Mathf.PerlinNoise(_seed + 7f, t * 0.8f) - 0.5f) * 0.04f, 0f);
    }
}

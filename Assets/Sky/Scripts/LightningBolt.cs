using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The visible bolt of a lightning strike (the LightningController makes and drives one; no setup).
/// Each strike gets a new shape: a main channel zig-zagging down from the clouds to the ground in short kinked
/// steps, with forked branches (and branches of branches) that thin and fade towards their tips. Drawn with
/// LineRenderers and the glowing LightningBolt shader: a white-hot core inside a blue-white halo. The top melts
/// into the cloud base. Brightness follows the flash, so it flickers with every re-stroke and fades with it.
/// </summary>
public class LightningBolt : MonoBehaviour
{
    const int MaxStrokes = 14;

    readonly List<LineRenderer> lines = new List<LineRenderer>();
    readonly float[] baseBright = new float[MaxStrokes];
    readonly float[] flickerBright = new float[MaxStrokes];
    int used;
    Material material;
    float intensity = 10f;
    MaterialPropertyBlock block;

    public void Init(Shader shader, Color color, float glowIntensity)
    {
        if (material == null)
        {
            if (shader == null) shader = Shader.Find("TheLastExpedition/LightningBolt");
            if (shader == null) { Debug.LogWarning("LightningBolt: shader TheLastExpedition/LightningBolt not found, no visible bolts."); return; }
            material = new Material(shader) { name = "Lightning Bolt (runtime)" };
        }
        material.SetColor("_Color", color);
        intensity = glowIntensity;
        for (int i = lines.Count; i < MaxStrokes; i++)
        {
            var go = new GameObject("Stroke " + i);
            go.transform.SetParent(transform, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.sharedMaterial = material;
            lr.useWorldSpace = true;
            lr.textureMode = LineTextureMode.Stretch;
            lr.alignment = LineAlignment.View;
            lr.numCornerVertices = 2;
            lr.numCapVertices = 2;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.enabled = false;
            lines.Add(lr);
        }
    }

    public bool Ready => material != null;

    /// <summary>Make a new bolt from <paramref name="top"/> (cloud base) to <paramref name="bottom"/> (where it hits).</summary>
    public void Strike(Vector3 top, Vector3 bottom, Vector3 side, float width, int seed)
    {
        if (!Ready) return;
        var strokes = LightningBoltShape.Make(top, bottom, side, new System.Random(seed), MaxStrokes);
        used = strokes.Count;
        for (int i = 0; i < lines.Count; i++)
        {
            var lr = lines[i];
            if (i >= used) { lr.enabled = false; continue; }
            var s = strokes[i];
            lr.positionCount = s.points.Length;
            lr.SetPositions(s.points);
            float w = width * s.width;
            lr.widthCurve = s.level == 0
                ? new AnimationCurve(new Keyframe(0f, w * 0.8f), new Keyframe(0.15f, w), new Keyframe(1f, w * 0.75f))
                : new AnimationCurve(new Keyframe(0f, w), new Keyframe(1f, w * 0.25f));
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                s.level == 0
                    ? new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.1f), new GradientAlphaKey(1f, 1f) }   // melts into the cloud
                    : new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.55f, 0.5f), new GradientAlphaKey(0f, 1f) });
            lr.colorGradient = g;
            baseBright[i] = s.brightness;
            flickerBright[i] = 1f;
            lr.enabled = true;
        }
        SetBrightness(0f);
    }

    /// <summary>A re-stroke: the main channel stays, the branches light up a little differently.</summary>
    public void Flicker(System.Random rng)
    {
        for (int i = 1; i < used; i++) flickerBright[i] = rng.NextDouble() < 0.25 ? 0.1f : 0.6f + 0.4f * (float)rng.NextDouble();
    }

    /// <summary>0 hidden .. 1 full brightness.</summary>
    public void SetBrightness(float b)
    {
        if (!Ready) return;
        bool on = b > 0.002f;
        if (block == null) block = new MaterialPropertyBlock();
        for (int i = 0; i < used; i++)
        {
            var lr = lines[i];
            lr.enabled = on;
            if (!on) continue;
            // All strokes share one material: each one's own brightness goes through a property block
            block.SetFloat("_Intensity", intensity * b * baseBright[i] * flickerBright[i]);
            lr.SetPropertyBlock(block);
        }
    }

    public void Hide()
    {
        for (int i = 0; i < lines.Count; i++) lines[i].enabled = false;
        used = 0;
    }

    void OnDestroy()
    {
        if (material != null) Destroy(material);
    }
}

/// <summary>Builds the shape of a lightning bolt: a list of strokes (the main channel first, then branches).</summary>
public static class LightningBoltShape
{
    public struct Stroke
    {
        public Vector3[] points;
        public int level;          // 0 main channel, 1 branch, 2 branch of a branch
        public float width;        // share of the main channel's width
        public float brightness;   // share of the main channel's brightness
    }

    public static List<Stroke> Make(Vector3 top, Vector3 bottom, Vector3 side, System.Random rng, int maxStrokes)
    {
        var strokes = new List<Stroke>();
        side = new Vector3(side.x, 0f, side.z);
        if (side.sqrMagnitude < 1e-6f) side = new Vector3(1f, 0f, 0f);
        side = side.normalized;
        Vector3 depth = new Vector3(-side.z, 0f, side.x);       // towards / away from the viewer: kinks there barely show
        float height = Mathf.Max(1f, top.y - bottom.y);

        // ---- The main channel: a stepped leader walking down to where it strikes
        var main = Walk(top, bottom, height / 38f, 0.55f, side, depth, rng, true);
        strokes.Add(new Stroke { points = main.ToArray(), level = 0, width = 1f, brightness = 1f });

        // ---- Branches forking off the upper part, heading down and outwards
        int wantBranches = 3 + rng.Next(5);
        for (int b = 0; b < wantBranches && strokes.Count < maxStrokes; b++)
        {
            int at = 1 + rng.Next(Mathf.Max(1, (int)(main.Count * 0.7f)));
            Vector3 from = main[at];
            Vector3 along = (main[Mathf.Min(at + 1, main.Count - 1)] - main[at - 1]).normalized;
            float outSign = rng.NextDouble() < 0.5 ? -1f : 1f;
            Vector3 dir = (along + side * outSign * (0.5f + (float)rng.NextDouble() * 0.9f) + depth * Range(rng, -0.3f, 0.3f)).normalized;
            float len = height * Range(rng, 0.1f, 0.38f);
            var pts = Walk(from, from + dir * len, len / 11f, 0.75f, side, depth, rng, false);
            strokes.Add(new Stroke { points = pts.ToArray(), level = 1, width = Range(rng, 0.35f, 0.6f), brightness = Range(rng, 0.45f, 0.75f) });

            // Sometimes a smaller fork off the branch
            if (pts.Count > 4 && rng.NextDouble() < 0.55 && strokes.Count < maxStrokes)
            {
                int at2 = 1 + rng.Next(pts.Count / 2);
                Vector3 from2 = pts[at2];
                Vector3 dir2 = (dir + side * outSign * Range(rng, -0.2f, 0.9f) + Vector3.down * 0.4f).normalized;
                float len2 = len * Range(rng, 0.25f, 0.5f);
                var pts2 = Walk(from2, from2 + dir2 * len2, len2 / 7f, 0.8f, side, depth, rng, false);
                strokes.Add(new Stroke { points = pts2.ToArray(), level = 2, width = Range(rng, 0.2f, 0.35f), brightness = Range(rng, 0.3f, 0.5f) });
            }
        }
        return strokes;
    }

    // A jagged walk from a to b: short steps, each kinked sideways, pulled back towards b more and more
    static List<Vector3> Walk(Vector3 a, Vector3 b, float step, float kink, Vector3 side, Vector3 depth, System.Random rng, bool reachEnd)
    {
        var pts = new List<Vector3> { a };
        Vector3 p = a;
        float total = (b - a).magnitude;
        float drift = Range(rng, -0.25f, 0.25f);            // a slow lean, so it doesn't just zig-zag on a straight line
        int guard = 0;
        while (guard++ < 200)
        {
            Vector3 toEnd = b - p;
            float left = toEnd.magnitude;
            if (left <= step * 1.2f) break;
            float done = 1f - left / Mathf.Max(0.001f, total);
            drift = Mathf.Clamp(drift + Range(rng, -0.12f, 0.12f), -0.45f, 0.45f);
            Vector3 dir = toEnd / left;
            Vector3 jitter = side * (Gauss(rng) * kink + drift) + depth * Gauss(rng) * kink * 0.5f;
            dir = (dir + jitter * (1f - 0.6f * done)).normalized;
            p += dir * step * Range(rng, 0.5f, 1.5f);
            pts.Add(p);
        }
        if (reachEnd) pts.Add(b);
        return pts;
    }

    static float Range(System.Random rng, float min, float max) => min + (float)rng.NextDouble() * (max - min);

    static float Gauss(System.Random rng)
    {
        double u = 1.0 - rng.NextDouble(), v = rng.NextDouble();
        return (float)(System.Math.Sqrt(-2.0 * System.Math.Log(u)) * System.Math.Cos(2.0 * System.Math.PI * v));
    }
}

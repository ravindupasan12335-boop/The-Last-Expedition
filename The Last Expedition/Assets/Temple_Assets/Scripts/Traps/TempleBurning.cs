using UnityEngine;

/// <summary>
/// Added to the player by fire traps. While the player stands in a flame the trap does the damage; once they step
/// out they keep burning for a while ("afterburn"), losing a share of max health per second, with small flames
/// on them. Touching any flame again restarts the afterburn (it never stacks).
/// </summary>
[DisallowMultipleComponent]
public class TempleBurning : MonoBehaviour
{
    float inFlameUntil, burnUntil, nextTick, percentPerSecond, ticksPerSecond = 3f;
    Cube_Player_Movement player;
    ParticleSystem fx;
    AudioSource loop;

    public bool IsBurning => Time.time < burnUntil;

    public static TempleBurning On(Cube_Player_Movement player)
    {
        var b = player.GetComponent<TempleBurning>();
        if (b == null) b = player.gameObject.AddComponent<TempleBurning>();
        b.player = player;
        return b;
    }

    /// <summary>Called by a fire trap every physics step the player is inside its flame.</summary>
    public void Expose(float afterburnPercentPerSecond, float afterburnDuration, float tickRate,
                       Material flameMaterial, bool showFlames, AudioClip burnLoop, float volume)
    {
        float now = Time.time;
        ticksPerSecond = Mathf.Max(0.5f, tickRate);
        inFlameUntil = now + 1f / ticksPerSecond + 0.05f;               // the flame itself is hurting them until then
        burnUntil = afterburnDuration > 0f && afterburnPercentPerSecond > 0f ? inFlameUntil + afterburnDuration : inFlameUntil;
        percentPerSecond = afterburnPercentPerSecond;
        nextTick = inFlameUntil;                                       // afterburn ticks start once they're out

        if (showFlames && fx == null && flameMaterial != null) fx = MakeFlames(flameMaterial);
        if (burnLoop != null)
        {
            if (loop == null) { loop = gameObject.AddComponent<AudioSource>(); loop.loop = true; loop.spatialBlend = 1f; loop.playOnAwake = false; }
            loop.volume = volume;
            if (loop.clip != burnLoop) { loop.clip = burnLoop; loop.Play(); }
            else if (!loop.isPlaying) loop.Play();
        }
    }

    /// <summary>Puts the player out at once (water, death...).</summary>
    public void Extinguish() { burnUntil = 0f; inFlameUntil = 0f; }

    void Update()
    {
        var stats = TempleTrapHit.StatsOf(player);
        if (stats != null && stats.IsDead) Extinguish();

        bool burning = IsBurning;
        if (fx != null)
        {
            var e = fx.emission;
            e.enabled = burning;
        }
        if (loop != null && !burning && loop.isPlaying) loop.Stop();
        if (!burning || Time.time < inFlameUntil) return;

        if (Time.time >= nextTick)
        {
            nextTick = Time.time + 1f / ticksPerSecond;
            if (stats != null) stats.Damage(stats.maxHealth * percentPerSecond / 100f / ticksPerSecond, DamageKind.Fire);
        }
    }

    ParticleSystem MakeFlames(Material mat)
    {
        var go = new GameObject("Burning FX") { hideFlags = HideFlags.DontSave };
        go.transform.SetParent(transform, false);
        var col = GetComponentInChildren<Collider>();
        if (col != null) go.transform.position = col.bounds.center;
        var ps = go.AddComponent<ParticleSystem>();
        var m = ps.main;
        m.loop = true;
        m.simulationSpace = ParticleSystemSimulationSpace.World;
        m.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.6f);
        m.startSpeed = new ParticleSystem.MinMaxCurve(0.2f, 0.6f);
        m.startSize = new ParticleSystem.MinMaxCurve(0.15f, 0.35f);
        m.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        m.gravityModifier = -0.25f;
        m.startColor = new Color(1f, 0.6f, 0.2f, 0.9f);
        var sh = ps.shape;
        sh.shapeType = ParticleSystemShapeType.Box;
        sh.scale = col != null ? Vector3.Scale(col.bounds.size, new Vector3(0.8f, 0.9f, 0.8f)) : new Vector3(0.6f, 1.6f, 0.6f);
        var em = ps.emission;
        em.rateOverTime = 35f;
        var sz = ps.sizeOverLifetime;
        sz.enabled = true;
        sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.6f), new Keyframe(0.3f, 1f), new Keyframe(1f, 0f)));
        var c = ps.colorOverLifetime;
        c.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.85f, 0.4f), 0f), new GradientColorKey(new Color(1f, 0.35f, 0.05f), 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0f, 1f) });
        c.color = g;
        go.GetComponent<ParticleSystemRenderer>().sharedMaterial = mat;
        ps.Play();
        return ps;
    }
}

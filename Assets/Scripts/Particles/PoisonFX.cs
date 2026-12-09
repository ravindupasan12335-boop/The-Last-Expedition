using UnityEngine;

/// <summary>
/// Poison / venom haze: slow-rising green smoke with a few faintly glowing spores, and on the player a
/// green, brush-painted border around the screen.
///
///   On the player   PoisonFX.Poison(seconds)  - green smoke rises around the player's body (look down to see
///                   them), a few faint wisps drift up through the bottom of the view and the screen edge turns
///                   green with painted streaks reaching inwards. It eases off over the
///                   last seconds. Calling it again extends it. PoisonFX.Cure() stops it early.
///                   A snake bite already calls this (venom: green, 8 seconds). It's only the look: no poison
///                   damage exists yet.
///   On a plant      add the PoisonHaze component to any plant (or Tools > Particles > Add Toxic Haze To Selected):
///                   it fits itself to the plant's size and hazes forever.
/// To see it on the player: Play mode, Tools > Particles > Test Poisoned Player.
/// </summary>
public static class PoisonFX
{
    public static bool Enabled = true;

    public static readonly Color Green = new Color(0.42f, 0.9f, 0.22f);

    static PoisonHaze playerHaze;

    /// <summary>The player is poisoned for <paramref name="seconds"/>: toxic haze rises around them.</summary>
    public static void Poison(float seconds, float strength = 1f)
    {
        if (!Enabled || seconds <= 0f) return;
        Transform player = Player();
        if (player == null) return;
        if (playerHaze == null)
        {
            playerHaze = player.GetComponent<PoisonHaze>();
            if (playerHaze == null) playerHaze = player.gameObject.AddComponent<PoisonHaze>();
            playerHaze.onPlayer = true;
        }
        playerHaze.intensity = Mathf.Max(0.2f, strength);
        playerHaze.RunFor(seconds);
    }

    /// <summary>The poison wears off now (the haze fades over a second or two).</summary>
    public static void Cure()
    {
        if (playerHaze != null) playerHaze.RunFor(0.01f);
    }

    /// <summary>Is the player's poison haze showing?</summary>
    public static bool IsPoisoned => playerHaze != null && playerHaze.IsRunning;

    static Transform Player()
    {
        if (SurvivalStats.Instance != null) return SurvivalStats.Instance.transform;
        var p = Object.FindFirstObjectByType<Cube_Player_Movement>();
        return p != null ? p.transform : null;
    }

    // ------------------------------------------------------------------ Shared particle systems

    static GameObject root;
    internal static ParticleSystem wisps, spores;

    internal static bool Ready()
    {
        if (root != null) return true;
        root = new GameObject("Poison FX");

        // Haze: soft coloured wisps, slowly turning and spreading
        var hazeMat = ParticleFX.GetMaterial("FX Poison Haze", ParticleFX.PuffAtlas(), 0.4f);
        ParticleFX.SetCameraFade(hazeMat, 0.15f, 0.6f);
        wisps = ParticleFX.NewSystem("Haze", root.transform, hazeMat, 300);
        ParticleFX.UseAtlas(wisps, ParticleFX.PuffCols, ParticleFX.PuffRows, -1);
        var sz = wisps.sizeOverLifetime;
        sz.enabled = true;
        sz.size = ParticleFX.Curve(0f, 0.5f, 1f, 1.8f);
        var col = wisps.colorOverLifetime;
        col.enabled = true;
        col.color = ParticleFX.AlphaFade(0.25f, 0.45f);
        var rot = wisps.rotationOverLifetime;
        rot.enabled = true;
        rot.z = new ParticleSystem.MinMaxCurve(-0.6f, 0.6f);
        Wobble(wisps, 0.15f, 0.4f);

        // Spores: tiny specks with a faint glow of their own (they show in the dark too)
        var sporeMat = ParticleFX.GetMaterial("FX Poison Spores", ParticleFX.GlowTexture(), 0f);
        ParticleFX.MakeAdditive(sporeMat, 1.6f);
        ParticleFX.SetCameraFade(sporeMat, 0.1f, 0.3f);
        spores = ParticleFX.NewSystem("Spores", root.transform, sporeMat, 300);
        col = spores.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(0.4f, 0.5f),
                          new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0f, 1f) });   // a slow twinkle
        col.color = g;
        Wobble(spores, 0.2f, 0.9f);
        return true;
    }

    static void Wobble(ParticleSystem ps, float strength, float frequency)
    {
        var n = ps.noise;
        n.enabled = true;
        n.strength = strength;
        n.frequency = frequency;
        n.scrollSpeed = 0.3f;
        n.damping = true;
        n.quality = ParticleSystemNoiseQuality.Medium;
    }

}


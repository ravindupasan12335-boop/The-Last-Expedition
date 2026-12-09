using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// The effects that live on scene objects, made sure of every time a scene starts, so they can't get lost in a
/// scene merge again (the shore foam went missing that way more than once):
///   - shore foam &amp; spray along the ocean's edge (ShorelineFoam on a "Particle FX" object), when the scene has an ocean
///   - on the player: water dripping, footsteps, breath &amp; sweat
/// Nothing is added twice: what the scene already has is used as it is. Rock splashes still come from
/// Tools > Particles > Turn On All Effects In Open Scene (finding rocks in the surf is too slow for start-up).
/// </summary>
public static class ParticleFXBoot
{
    static bool hooked;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        Ensure();
        if (hooked) return;
        hooked = true;
        SceneManager.sceneLoaded += (s, m) => { if (Application.isPlaying) Ensure(); };
    }

    public static void Ensure()
    {
        if (!Application.isPlaying) return;

        OceanSurface ocean = Object.FindAnyObjectByType<OceanSurface>();
        if (ocean != null && Object.FindAnyObjectByType<ShorelineFoam>(FindObjectsInactive.Include) == null)
        {
            ocean.shoreEffects = true;   // the foam needs the ocean's shore map
            GameObject fx = GameObject.Find("Particle FX");
            if (fx == null) fx = new GameObject("Particle FX");
            ShorelineFoam foam = fx.AddComponent<ShorelineFoam>();
            foam.ocean = ocean;
        }

        Cube_Player_Movement mover = Object.FindAnyObjectByType<Cube_Player_Movement>();
        if (mover != null)
        {
            GameObject p = mover.gameObject;
            if (p.GetComponent<PlayerWetness>() == null) p.AddComponent<PlayerWetness>();
            if (p.GetComponent<PlayerFootsteps>() == null) p.AddComponent<PlayerFootsteps>();
            if (p.GetComponent<PlayerBreath>() == null) p.AddComponent<PlayerBreath>();
        }
    }
}

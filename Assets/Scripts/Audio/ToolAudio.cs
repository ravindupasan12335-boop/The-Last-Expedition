using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Sounds of the things the player holds and uses (Resources/Audio/Tools/... and Medical/...).
///
///   Axe / machete swing        Tools/Swing (random; not the hand tools)
///   Spear                      Tools/Spear/Throw when thrown; on impact Flesh (any animal), Metal, Wood or Ground
///   Wrench                     Tools/Wrench when a wrench repair step is done
///   Fire torch                 Tools/Torch/Loop crackling while lit; the temple's wall torches crackle too
///   Flashlight                 Tools/Flashlight/On, Off (its empty sound slots), and one flicker piece per blink (FlickerBlink)
///   Lighter                    open "ting", ignite, flame, close - the fire lights on the ignite (FireStarter.Light)
///   Matches                    strike + flare, then it burns a moment and goes out - the fire lights on the flare
///   Bandage / splint           Medical/Bandage (random piece)
///   Medical supplies           a quick bottle opening, then straight into a gulp
///
/// Test: Play mode, Tools > Audio > Tools...
/// </summary>
public static class ToolAudio
{
    const string F = "Tools/";

    public static float Volume = 1f;

    // When the flame starts in the lighter / match sounds (seconds from the start)
    public const float LighterIgnite = 0.55f;
    public const float MatchIgnite = 1.25f;

    // ------------------------------------------------------------------ boot: fill slots, add crackles

    static bool hooked;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        Fill();
        if (hooked) return;
        hooked = true;
        SceneManager.sceneLoaded += (s, m) => { if (Application.isPlaying) Fill(); };
    }

    static void Fill()
    {
        AudioClip on = SoundBank.Pick(F + "Flashlight/On"), off = SoundBank.Pick(F + "Flashlight/Off");
        foreach (var t in Object.FindObjectsByType<tourchObject>(FindObjectsInactive.Include))
        {
            if (t.switchOnSound == null) t.switchOnSound = on;
            if (t.switchOffSound == null) t.switchOffSound = off;
        }
        foreach (var t in Object.FindObjectsByType<TorchObject>(FindObjectsInactive.Include)) Crackle.Add(t.gameObject, t, 0.55f, 12f);
        foreach (var t in Object.FindObjectsByType<TempleTorchFlicker>(FindObjectsInactive.Include)) Crackle.Add(t.gameObject, null, 0.4f, 10f);
    }

    // ------------------------------------------------------------------ weapons and tools

    /// <summary>An axe or machete swing starts (hand tools make no swing sound).</summary>
    public static void Swing(Component weapon)
    {
        if (weapon == null || weapon is ToolObject) return;
        Sfx.Play(F + "Swing", weapon.transform.position, 0.8f * Volume, 1f, 0.07f, 1f, 15f, 0.4f);
    }

    /// <summary>A spear leaves the hand.</summary>
    public static void SpearThrow(Vector3 at) => Sfx.Play(F + "Spear/Throw", at, 0.85f * Volume, 1f, 0.06f, 1f, 15f, 0.4f);

    /// <summary>A spear (thrown or stabbed) hit this. Flesh for animals and people, else metal, wood or ground.</summary>
    public static void SpearHit(Collider target, Vector3 at)
    {
        if (target == null) return;
        string s;
        switch (HitFX.Surface(target, at))
        {
            case "Creature": case "Bird": s = "Spear/Flesh"; break;
            case "Metal": s = "Spear/Metal"; break;
            case "Wood": case "Plant": s = "Spear/Wood"; break;
            default: s = "Spear/Ground"; break;
        }
        if (target.GetComponentInParent<Cube_Player_Movement>() != null) s = "Spear/Flesh";
        Sfx.Play(F + s, at, 0.9f * Volume, 1f, 0.06f, 2f, 25f);
    }

    /// <summary>A wrench / spanner turned something (a repair step).</summary>
    public static void Wrench(Vector3 at) => Sfx.Play(F + "Wrench", at, 0.9f * Volume, 1f, 0.05f, 1.5f, 15f);

    /// <summary>
    /// One blink of a flickering flashlight: a short click / buzz piece (Tools/Flashlight/Flicker, picked at random),
    /// played the moment the light drops, so every blink you see has its own sound.
    /// </summary>
    public static void FlickerBlink(Component flashlight)
    {
        if (flashlight == null || Time.time - lastBlink < 0.05f) return;   // very fast blinks: one sound
        lastBlink = Time.time;
        Sfx.Play(F + "Flashlight/Flicker", flashlight.transform.position, 0.55f * Volume, 1f, 0.07f, 0.8f, 10f, 0.5f);
    }
    static float lastBlink = -10f;

    /// <summary>The flashlight flickers for <paramref name="seconds"/>: electric buzz just as long.</summary>
    public static void Flicker(Component flashlight, float seconds)
    {
        if (flashlight == null || seconds <= 0.02f) return;
        AudioSource a = Sfx.Play(F + "Flashlight/Flicker", flashlight.transform.position, 0.45f * Volume, 1f, 0.08f, 0.8f, 10f, 0.5f);
        if (a == null) return;
        if (a.clip != null && a.clip.length > seconds + 0.1f) a.time = Random.Range(0f, a.clip.length - seconds - 0.1f);
        Sfx.StopAfter(a, Mathf.Max(0f, seconds - 0.06f), 0.06f);
    }

    // ------------------------------------------------------------------ lighter and matches

    /// <summary>Is a lighter / match being struck right now (the fire is not burning yet)?</summary>
    public static bool Lighting => Time.time < lightingUntil;
    static float lightingUntil;

    /// <summary>
    /// Plays the lighter ("lighter") or match ("match") sounds and calls <paramref name="ignite"/> on the moment the
    /// flame catches. Anything else (or no sounds): <paramref name="ignite"/> runs at once.
    /// </summary>
    public static void Light(string how, System.Action ignite)
    {
        Runner r = Runner.Get();
        if (r == null || (how != "lighter" && how != "match")) { ignite?.Invoke(); return; }
        r.StartCoroutine(how == "lighter" ? LighterRoutine(ignite) : MatchRoutine(ignite));
    }

    static IEnumerator LighterRoutine(System.Action ignite)
    {
        lightingUntil = Time.time + LighterIgnite + 0.1f;
        Sfx.Play2D(F + "Lighter/Open", 0.8f * Volume, 1f, 0.03f);
        yield return new WaitForSeconds(LighterIgnite - 0.08f);
        Sfx.Play2D(F + "Lighter/Ignite", 0.8f * Volume, 1f, 0.03f);
        AudioSource flame = Sfx.Play2D(F + "Lighter/Flame", 0.5f * Volume, 1f, 0.03f);
        if (flame != null && flame.clip != null) flame.time = Random.Range(0f, flame.clip.length * 0.8f);
        yield return new WaitForSeconds(0.08f);
        SafeInvoke(ignite);
        yield return new WaitForSeconds(1.3f);   // holds it to the fire a moment
        Sfx.StopAfter(flame, 0f, 0.08f);
        Sfx.Play2D(F + "Lighter/Close", 0.8f * Volume, 1f, 0.03f);
    }

    static IEnumerator MatchRoutine(System.Action ignite)
    {
        lightingUntil = Time.time + MatchIgnite + 0.1f;
        Sfx.Play2D(F + "Matches/Strike", 0.8f * Volume, 1f, 0.03f);   // strike, flare, burns and goes out by itself
        yield return new WaitForSeconds(MatchIgnite);
        SafeInvoke(ignite);
    }

    static void SafeInvoke(System.Action a)
    {
        try { a?.Invoke(); }
        catch (System.Exception e) { Debug.LogException(e); }
    }

    // ------------------------------------------------------------------ medical items

    /// <summary>A bag item was used that is not food or drink: bandage, splint, medicine.</summary>
    public static void UsedItem(string itemName)
    {
        string n = (itemName ?? "").ToLowerInvariant();
        if (n.Contains("bandage") || n.Contains("splint") || n.Contains("gauze"))
        {
            Sfx.Play2D("Medical/Bandage", 0.9f * Volume, 1f, 0.04f);
            return;
        }
        if (n.Contains("medic") || n.Contains("pill") || n.Contains("tablet") || n.Contains("supplies") || n.Contains("antidote"))
        {
            // used at once in the game, so a quick opening and straight into the gulp
            AudioSource open = Sfx.Play2D("Medical/Open", 0.8f * Volume, 1.15f, 0.03f);
            float after = open != null && open.clip != null ? open.clip.length / open.pitch - 0.25f : 0f;
            Runner r = Runner.Get();
            if (r != null) r.StartCoroutine(After(Mathf.Max(0f, after), () => Sfx.Play2D("Medical/Gulp", 0.9f * Volume, 1f, 0.04f)));
        }
    }

    static IEnumerator After(float seconds, System.Action a)
    {
        yield return new WaitForSeconds(seconds);
        SafeInvoke(a);
    }

    // ------------------------------------------------------------------ helpers

    /// <summary>Runs the timed sounds (survives scene loads).</summary>
    class Runner : MonoBehaviour
    {
        static Runner instance;

        public static Runner Get()
        {
            if (!Application.isPlaying) return null;
            if (instance == null)
            {
                var go = new GameObject("ToolAudio");
                Object.DontDestroyOnLoad(go);
                instance = go.AddComponent<Runner>();
            }
            return instance;
        }
    }

    /// <summary>Fire crackling on a torch: while lit (hand torch) or always (temple wall torch). Only plays near the listener.</summary>
    public class Crackle : MonoBehaviour
    {
        TorchObject torch;
        AudioSource src;
        float volume, range, level;

        public static void Add(GameObject go, TorchObject torch, float volume, float range)
        {
            if (go == null || go.GetComponent<Crackle>() != null) return;
            AudioClip clip = SoundBank.Pick(F + "Torch/Loop");
            if (clip == null) return;
            var c = go.AddComponent<Crackle>();
            c.torch = torch;
            c.volume = volume;
            c.range = range;
            c.src = go.AddComponent<AudioSource>();
            c.src.playOnAwake = false;
            c.src.loop = true;
            c.src.clip = clip;
            c.src.spatialBlend = 1f;
            c.src.dopplerLevel = 0f;
            c.src.minDistance = 0.6f;
            c.src.maxDistance = range;
            c.src.rolloffMode = AudioRolloffMode.Custom;
            c.src.SetCustomCurve(AudioSourceCurveType.CustomRolloff, Sfx.Rolloff(0.6f / range));
            c.src.volume = 0f;
        }

        void Update()
        {
            Camera cam = Camera.main;
            bool near = cam == null || (cam.transform.position - transform.position).sqrMagnitude < (range + 2f) * (range + 2f);
            bool on = (torch == null || torch.IsLit) && near;
            level = Mathf.MoveTowards(level, on ? 1f : 0f, Time.deltaTime / (on ? 0.6f : 0.25f));
            src.volume = level * volume * Volume * Sfx.MasterVolume;
            if (level > 0.001f && !src.isPlaying)
            {
                src.time = Random.Range(0f, src.clip.length * 0.9f);   // torches next to each other don't crackle in step
                src.Play();
            }
            else if (level <= 0.001f && src.isPlaying) src.Stop();
        }
    }
}

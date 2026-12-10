using UnityEngine;

/// <summary>
/// A background sound bed: random clips from its folders, one after another with a 4 s crossfade (long clips start
/// at a random point). Set target (0..1, it fades there over 3 s) and volume, and call Tick every frame.
/// Used by WaterAudio (ocean) and AreaAudio (jungle, swamp, beach, temple, facility).
/// </summary>
public class AmbienceBed
{
    const float Crossfade = 4f;
    readonly string[] folders;
    readonly AudioSource[] src = new AudioSource[2];
    int active = -1;
    float xfadeStart = -100f;
    public float target, current, volume = 1f;

    public AmbienceBed(Transform parent, string name, params string[] folders)
    {
        this.folders = folders;
        for (int i = 0; i < 2; i++)
        {
            var go = new GameObject(name + " " + (i + 1));
            go.transform.SetParent(parent, false);
            var a = go.AddComponent<AudioSource>();
            a.playOnAwake = false;
            a.loop = false;
            a.spatialBlend = 0f;
            a.dopplerLevel = 0f;
            a.priority = 40;
            src[i] = a;
        }
    }

    AudioClip Next()
    {
        int total = 0;
        foreach (var f in folders) total += SoundBank.Count(f);
        if (total == 0) return null;
        int r = Random.Range(0, total);
        foreach (var f in folders)
        {
            int c = SoundBank.Count(f);
            if (r < c) return SoundBank.Pick(f);
            r -= c;
        }
        return null;
    }

    public void Tick(float dt, float pan)
    {
        current = Mathf.MoveTowards(current, Mathf.Clamp01(target), dt / 3f);   // 3 s fades
        if (current <= 0.001f)
        {
            if (active >= 0) { src[0].Stop(); src[1].Stop(); active = -1; }
            return;
        }

        float now = Time.time;
        if (active < 0 || !src[active].isPlaying)
        {
            AudioClip c = Next();
            if (c == null) return;
            active = 0;
            src[0].clip = c;
            src[0].time = c.length > 20f ? Random.Range(0f, c.length * 0.6f) : 0f;   // don't always start at the top
            src[0].Play();
            xfadeStart = -100f;
        }
        else if (src[active].clip != null && src[active].clip.length - src[active].time < Crossfade && xfadeStart < 0f)
        {
            AudioClip c = Next();
            if (c != null)
            {
                int other = 1 - active;
                src[other].clip = c;
                src[other].time = 0f;
                src[other].Play();
                active = other;
                xfadeStart = now;
            }
        }

        float k = xfadeStart < 0f ? 1f : Mathf.Clamp01((now - xfadeStart) / Crossfade);
        if (k >= 1f && xfadeStart >= 0f) { src[1 - active].Stop(); xfadeStart = -100f; }
        float v = current * volume;
        src[active].volume = v * Mathf.Sin(k * Mathf.PI * 0.5f);
        src[1 - active].volume = v * Mathf.Cos(k * Mathf.PI * 0.5f);
        src[0].panStereo = src[1].panStereo = pan;
    }
}

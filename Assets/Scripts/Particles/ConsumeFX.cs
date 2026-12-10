using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Eating and drinking, seen from the player's eyes:
///   Eat   - three bites in about a second; each one drops a little shower of crumbs from the mouth
///           that falls out of view and lands on the ground.
///   Drink - a few gulps; drops spill from the mouth, dribble down, and a couple flick out.
/// Colours follow the food or drink: white coconut flesh, browned fish / meat, yellow fruit, clear water, white milk...
///
/// Already called by the coconut (drink / eat) and by using food or drink from the inventory.
/// From other code: ConsumeFX.Eat("Fried Fish"); ConsumeFX.Drink("Canteen");
/// When eating / drinking animations exist, call it as the animation starts (it lasts about a second).
/// To see it: Play mode, Tools > Particles > Test Eating / Test Drinking.
/// </summary>
public static class ConsumeFX
{
    public static bool Enabled = true;

    static GameObject root;
    static ParticleSystem crumbs, drops;
    static Runner runner;

    /// <summary>Eat something: bites and crumbs. The name picks the crumb colour ("Coconut", "Fried Fish", "Banana"...).</summary>
    public static void Eat(string foodName) => Eat(FoodColor(foodName));

    public static void Eat(Color crumbColor)
    {
        if (!Enabled || !Ready()) return;
        runner.Play(false, crumbColor, 3, 0.32f);
        PlayerAudio.Eat();
    }

    /// <summary>Drink something: gulps and spilled drops. The name picks the colour ("Coconut", "Milk", "Canteen"...).</summary>
    public static void Drink(string drinkName) => Drink(DrinkColor(drinkName));

    public static void Drink(Color liquidColor)
    {
        if (!Enabled || !Ready()) return;
        runner.Play(true, liquidColor, 4, 0.28f);
        PlayerAudio.Drink();
    }

    /// <summary>
    /// An item was used from the inventory: eat or drink, decided from its verb ("Eat" / "Drink") or what it restores.
    /// Medicine and other uses show nothing.
    /// </summary>
    public static void Consumed(string itemName, string useVerb, float hunger, float water)
    {
        string verb = (useVerb ?? "").ToLowerInvariant();
        if (verb.Contains("drink") || (!verb.Contains("eat") && water > hunger && water > 0f)) Drink(itemName);
        else if (verb.Contains("eat") || hunger > 0f) Eat(itemName);
        else ToolAudio.UsedItem(itemName); // bandage, splint, medicine
    }

    // ------------------------------------------------------------------ Colours

    public static Color FoodColor(string name)
    {
        string n = (name ?? "").ToLowerInvariant();
        if (n.Contains("coconut")) return new Color(0.95f, 0.93f, 0.87f);
        if (n.Contains("fried") || n.Contains("cooked") || n.Contains("roast") || n.Contains("grilled")) return new Color(0.62f, 0.42f, 0.24f);
        if (n.Contains("fish")) return new Color(0.85f, 0.8f, 0.74f);
        if (n.Contains("meat")) return new Color(0.6f, 0.22f, 0.18f);
        if (n.Contains("banana") || n.Contains("mango") || n.Contains("pineapple")) return new Color(0.95f, 0.85f, 0.5f);
        if (n.Contains("berr")) return new Color(0.5f, 0.1f, 0.25f);
        if (n.Contains("bread") || n.Contains("biscuit") || n.Contains("cracker") || n.Contains("bar")) return new Color(0.8f, 0.62f, 0.38f);
        if (n.Contains("apple")) return new Color(0.95f, 0.92f, 0.75f);
        return new Color(0.78f, 0.64f, 0.45f);
    }

    public static Color DrinkColor(string name)
    {
        string n = (name ?? "").ToLowerInvariant();
        if (n.Contains("milk")) return new Color(0.97f, 0.97f, 0.95f, 0.9f);
        if (n.Contains("coconut")) return new Color(0.93f, 0.95f, 0.95f, 0.65f);
        if (n.Contains("juice")) return new Color(1f, 0.7f, 0.25f, 0.8f);
        if (n.Contains("tea") || n.Contains("coffee")) return new Color(0.45f, 0.28f, 0.15f, 0.8f);
        return new Color(0.82f, 0.9f, 0.97f, 0.6f);   // water
    }

    // ------------------------------------------------------------------ Emitting

    // Just below the camera, a little in front: where the mouth would be, seen from the eyes
    static void Mouth(out Vector3 pos, out Vector3 forward, out Vector3 right)
    {
        Camera cam = Camera.main;
        if (cam == null) { pos = Vector3.zero; forward = Vector3.forward; right = Vector3.right; return; }
        Transform t = cam.transform;
        forward = Vector3.ProjectOnPlane(t.forward, Vector3.up).normalized;
        if (forward.sqrMagnitude < 0.01f) forward = t.up;
        right = t.right;
        pos = t.position + forward * 0.32f - Vector3.up * 0.16f;
    }

    static void Bite(Color c)
    {
        Mouth(out Vector3 at, out Vector3 fwd, out Vector3 right);
        float light = ParticleFX.SceneBrightness();
        var p = new ParticleSystem.EmitParams();
        int n = Random.Range(6, 11);
        for (int i = 0; i < n; i++)
        {
            p.position = at + right * Random.Range(-0.05f, 0.05f) + Random.insideUnitSphere * 0.015f;
            p.velocity = fwd * Random.Range(0.3f, 0.9f) + right * Random.Range(-0.5f, 0.5f) + Vector3.up * Random.Range(-0.3f, 0.6f);
            p.startSize = Random.Range(0.007f, 0.018f);
            p.startLifetime = Random.Range(1.4f, 2.4f);
            p.rotation = Random.value * 360f;
            float k = Random.Range(0.85f, 1.15f);
            p.startColor = ParticleFX.Lit(new Color(Mathf.Clamp01(c.r * k), Mathf.Clamp01(c.g * k), Mathf.Clamp01(c.b * k), 1f), light);
            crumbs.Emit(p, 1);
        }
    }

    static void Gulp(Color c)
    {
        Mouth(out Vector3 at, out Vector3 fwd, out Vector3 right);
        float light = Mathf.Max(0.35f, ParticleFX.SceneBrightness());
        var p = new ParticleSystem.EmitParams();
        int n = Random.Range(4, 8);
        for (int i = 0; i < n; i++)
        {
            bool flick = Random.value < 0.3f;                       // most dribble down, a few flick out
            p.position = at + right * Random.Range(-0.04f, 0.04f);
            p.velocity = flick
                ? fwd * Random.Range(0.6f, 1.3f) + right * Random.Range(-0.7f, 0.7f) + Vector3.up * Random.Range(0.3f, 0.9f)
                : fwd * Random.Range(0.1f, 0.35f) + right * Random.Range(-0.15f, 0.15f) + Vector3.down * Random.Range(0f, 0.3f);
            p.startSize = Random.Range(0.008f, flick ? 0.016f : 0.022f);
            p.startLifetime = Random.Range(0.7f, 1.2f);
            p.rotation = 0f;
            Color col = c;
            col.a = c.a * Random.Range(0.8f, 1f);
            p.startColor = ParticleFX.Lit(col, light);
            drops.Emit(p, 1);
        }
    }

    // ------------------------------------------------------------------ Systems

    static bool Ready()
    {
        if (root != null) return true;
        root = new GameObject("Consume FX");
        runner = root.AddComponent<Runner>();

        var crumbMat = ParticleFX.GetMaterial("FX Crumbs", ParticleFX.ChunkAtlas(), 0f);
        ParticleFX.SetCameraFade(crumbMat, 0.03f, 0.08f);
        crumbs = ParticleFX.NewSystem("Crumbs", root.transform, crumbMat, 200);
        ParticleFX.UseAtlas(crumbs, ParticleFX.ChunkCols, ParticleFX.ChunkRows, -1);
        var main = crumbs.main;
        main.gravityModifier = 1f;
        CampfireFX.Drag(crumbs, 0.6f);
        BuildFX.Collide(crumbs, 0.25f, 0.6f, 0.5f, ParticleSystemCollisionQuality.Medium);
        var rot = crumbs.rotationOverLifetime;
        rot.enabled = true;
        rot.z = new ParticleSystem.MinMaxCurve(-8f, 8f);
        var col = crumbs.colorOverLifetime;
        col.enabled = true;
        col.color = ParticleFX.AlphaFade(0.001f, 0.75f, 1f, 1f);

        var dropMat = ParticleFX.GetMaterial("FX Drink Drops", ParticleFX.DropTexture(), 0f);
        ParticleFX.SetCameraFade(dropMat, 0.03f, 0.08f);
        drops = ParticleFX.NewSystem("Drink Drops", root.transform, dropMat, 200);
        main = drops.main;
        main.gravityModifier = 1f;
        BuildFX.Collide(drops, 0.05f, 0.9f, 0.5f, ParticleSystemCollisionQuality.Medium);
        col = drops.colorOverLifetime;
        col.enabled = true;
        col.color = ParticleFX.AlphaFade(0.001f, 0.7f, 1f, 1f);
        var r = drops.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Stretch;
        r.velocityScale = 0.025f;
        r.lengthScale = 1.3f;
        return true;
    }

    /// <summary>Spreads the bites / gulps over about a second.</summary>
    class Runner : MonoBehaviour
    {
        struct Job { public bool drink; public Color color; public int left; public float gap, wait; }
        readonly List<Job> jobs = new List<Job>();

        public void Play(bool drink, Color color, int times, float gap)
        {
            jobs.Add(new Job { drink = drink, color = color, left = times, gap = gap, wait = 0f });
        }

        void Update()
        {
            for (int i = jobs.Count - 1; i >= 0; i--)
            {
                Job j = jobs[i];
                j.wait -= Time.deltaTime;
                if (j.wait <= 0f)
                {
                    if (j.drink) Gulp(j.color); else Bite(j.color);
                    j.left--;
                    j.wait = j.gap * Random.Range(0.8f, 1.2f);
                }
                if (j.left <= 0) jobs.RemoveAt(i); else jobs[i] = j;
            }
        }
    }
}

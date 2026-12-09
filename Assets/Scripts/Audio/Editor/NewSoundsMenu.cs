using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > Audio > Weather / Trees / Facility / Scary / UI / Player Extras (Play mode): status lines and quick tests
/// for the sounds added on 2026-12-09.
/// </summary>
public static class NewSoundsMenu
{
    const string R = "Tools/Audio/";

    static readonly string[] Folders =
    {
        "Weather/Rain/Outside", "Weather/Rain/Shelter", "Weather/Thunder/Outside", "Weather/Thunder/Shelter", "Weather/SandGust",
        "Trees/Chop/1", "Trees/Chop/2", "Trees/Chop/3", "Trees/Fall", "Trees/Bush",
        "Facility/Oil", "Facility/Radio/Static", "Facility/Wire/Spark", "Facility/Wire/Leak",
        "Scary/Screams", "Scary/Sticks", "Scary/Temple",
        "Player/Footsteps/Concrete", "Player/Pickup", "Player/Idle", "Player/Eat", "Player/Drink",
        "UI/Bag/Open", "UI/Bag/Close", "UI/Bag/Pocket", "UI/Button/Press", "UI/Button/Release",
        "UI/Journal/Open", "UI/Journal/Close", "UI/Journal/Flip", "UI/Journal/Crafting", "UI/Journal/Done",
        "UI/ItemBreaks", "UI/Error", "UI/Menu/Hover", "UI/Menu/Button", "UI/Menu/Setting", "UI/Menu/Start", "UI/Menu/Quit",
    };

    static bool Playing() { if (Application.isPlaying) return true; Debug.Log("Enter Play mode first."); return false; }

    static Vector3 Front(float m)
    {
        Camera c = Camera.main;
        return c != null ? c.transform.position + c.transform.forward * m : Vector3.zero;
    }

    static Vector3 Ear() => Camera.main != null ? Camera.main.transform.position : Vector3.zero;

    [MenuItem(R + "New Sounds Status", false, 120)]
    static void Status()
    {
        var sb = new StringBuilder("New sounds (clips per folder): ");
        foreach (string f in Folders) sb.Append(f).Append('=').Append(SoundBank.Count(f)).Append("  ");
        if (Application.isPlaying)
        {
            sb.Append("| rain heard ").Append(WeatherAudio.RainHeard.ToString("0.00"))
              .Append(", under roof ").Append(WeatherAudio.UnderRoof).Append(" (blend ").Append(WeatherAudio.Sheltered.ToString("0.00")).Append(')')
              .Append(", last thunder ").Append(WeatherAudio.LastThunder)
              .Append(", sand gust ").Append(WeatherAudio.GustHeard.ToString("0.00"))
              .Append(" | standing still ").Append(PlayerAudio.IdleStill.ToString("0")).Append(" s, ground ").Append(PlayerAudio.LastSurface)
              .Append(" | night ").Append(NightClock.Darkness().ToString("0.00"))
              .Append(", temple ").Append(AreaAudio.InTemple.ToString("0.00"));
        }
        Debug.Log(sb.ToString());
    }

    // ---- Weather
    [MenuItem(R + "Weather/Thunder Clap Now (roofed or not by where you stand)", false, 130)]
    static void Thunder() { if (Playing()) WeatherAudio.TestThunder(); }
    [MenuItem(R + "Weather/Lightning Strike Now (flash + synced thunder)", false, 131)]
    static void Strike() { if (Playing()) { var l = Object.FindAnyObjectByType<LightningController>(); if (l != null) l.StrikeNow(); else Debug.Log("No LightningController in the scene."); } }
    [MenuItem(R + "Weather/Sand Gust Now", false, 132)]
    static void Gust() { if (Playing()) { SandWind.Ensure(); SandWind.Gust(60f, 1f); } }

    // ---- Trees
    [MenuItem(R + "Trees/Chop Sound 1", false, 140)] static void Chop1() { if (Playing()) Sfx.Play("Trees/Chop/1", Front(2f)); }
    [MenuItem(R + "Trees/Chop Sound 2", false, 141)] static void Chop2() { if (Playing()) Sfx.Play("Trees/Chop/2", Front(2f)); }
    [MenuItem(R + "Trees/Chop Sound 3", false, 142)] static void Chop3() { if (Playing()) Sfx.Play("Trees/Chop/3", Front(2f)); }
    [MenuItem(R + "Trees/Tree Falls", false, 143)] static void Fall() { if (Playing()) Sfx.Play("Trees/Fall", Front(6f), 1f, 1f, 0.05f, 6f, 70f); }
    [MenuItem(R + "Trees/Bush Cut", false, 144)] static void Bush() { if (Playing()) NatureAudio.BushCut(Front(1.5f)); }
    [MenuItem(R + "Trees/Which Sound Each Tree Kind Has", false, 145)]
    static void Kinds()
    {
        var sb = new StringBuilder("Tree chop sounds: ");
        foreach (var kv in NatureAudio.TreeSound) sb.Append(kv.Key).Append('=').Append(kv.Value).Append("  ");
        if (Application.isPlaying)
        {
            sb.Append("| in this scene: ");
            var seen = new System.Collections.Generic.HashSet<string>();
            foreach (var t in Object.FindObjectsByType<TreeObject>(FindObjectsSortMode.None))
                if (seen.Add(NatureAudio.Kind(t.gameObject))) sb.Append(NatureAudio.Kind(t.gameObject)).Append('=').Append(NatureAudio.SoundOf(t.gameObject)).Append("  ");
            if (Object.FindAnyObjectByType<HarvestablePalmTree>() != null) sb.Append("Palm=").Append(NatureAudio.TreeSound["Palm"]);
        }
        Debug.Log(sb.ToString());
    }

    // ---- Facility
    [MenuItem(R + "Facility/Oil Pour", false, 150)] static void Oil() { if (Playing()) Sfx.Play("Facility/Oil", Front(2f)); }
    [MenuItem(R + "Facility/Radio Static", false, 151)] static void Static() { if (Playing()) FacilityAudio.Static(Front(3f)); }
    [MenuItem(R + "Facility/Spark At Nearest Live Wire", false, 152)]
    static void Spark()
    {
        if (!Playing()) return;
        Transform best = null; float d = float.MaxValue;
        foreach (var w in Object.FindObjectsByType<LiveWire>(FindObjectsSortMode.None))
            foreach (var e in w.ends)
                if (e != null && (e.position - Ear()).sqrMagnitude < d) { d = (e.position - Ear()).sqrMagnitude; best = e; }
        if (best != null) FacilityAudio.Spark(best); else Sfx.Play("Facility/Wire/Spark", Front(2f));
    }

    // ---- Scary
    [MenuItem(R + "Scary/Scream (far away)", false, 160)] static void Scream() { if (Playing()) ScaryAudio.Scream(Ear()); }
    [MenuItem(R + "Scary/Sticks Behind You", false, 161)] static void Sticks() { if (Playing()) ScaryAudio.Sticks(Ear()); }
    [MenuItem(R + "Scary/Temple Ghost Sound", false, 162)] static void Temple() { if (Playing()) ScaryAudio.Temple(Ear()); }

    // ---- Player
    [MenuItem(R + "Player Extras/Idle Sound", false, 170)] static void Idle() { if (Playing()) Sfx.Play2D("Player/Idle", 0.6f); }
    [MenuItem(R + "Player Extras/Pick Up", false, 171)] static void Pick() { if (Playing()) PlayerAudio.Pickup(); }
    [MenuItem(R + "Player Extras/Concrete Step", false, 172)] static void Step() { if (Playing()) Sfx.Play("Player/Footsteps/Concrete", Ear() + Vector3.down * 1.6f); }

    // ---- UI
    [MenuItem(R + "UI/Error", false, 180)] static void Err() { if (Playing()) UIAudio.Error(); }
    [MenuItem(R + "UI/Item Breaks", false, 181)] static void Breaks() { if (Playing()) UIAudio.ItemBreaks(); }
    [MenuItem(R + "UI/Page Flip", false, 182)] static void Flip() { if (Playing()) UIAudio.PageFlip(); }
    [MenuItem(R + "UI/Pocket", false, 183)] static void Pocket() { if (Playing()) UIAudio.Play("Bag/Pocket"); }
    [MenuItem(R + "UI/Button Click (press + release)", false, 184)]
    static void Click() { if (Playing()) { UIAudio.Play("Button/Press"); EditorApplication.delayCall += () => UIAudio.Play("Button/Release"); } }
    [MenuItem(R + "UI/Game Start", false, 185)] static void Start() { if (Playing()) UIAudio.Play("Menu/Start"); }
    [MenuItem(R + "UI/Game Quit", false, 186)] static void Quit() { if (Playing()) UIAudio.Play("Menu/Quit"); }
    [MenuItem(R + "UI/Which Sound Each Button Has", false, 187)]
    static void Buttons()
    {
        if (!Playing()) return;
        var sb = new StringBuilder("UI buttons: ");
        foreach (var h in Object.FindObjectsByType<UISoundHook>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            sb.Append(h.name).Append('=').Append(h.kind).Append("  ");
        Debug.Log(sb.ToString());
    }
}

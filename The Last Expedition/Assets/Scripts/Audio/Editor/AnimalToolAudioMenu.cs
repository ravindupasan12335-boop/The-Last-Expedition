using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > Audio > Animals / Tools (Play mode): how many clips each sound folder has, and quick tests that play
/// them in front of you.
/// </summary>
public static class AnimalToolAudioMenu
{
    const string A = "Tools/Audio/Animals/";
    const string T = "Tools/Audio/Tools/";

    static readonly string[] Folders =
    {
        "Animals/Birds/FlyAway", "Animals/Capybara/Idle", "Animals/Crab/Move", "Animals/Crab/Hurt",
        "Animals/Crocodile/Idle", "Animals/Crocodile/IdleShort", "Animals/Crocodile/Hurt", "Animals/Crocodile/Attack",
        "Animals/Deer/Bark", "Animals/Deer/Silly", "Animals/Deer/Cry", "Animals/Fish/Hurt", "Animals/Frog/Idle", "Animals/Frog/Hurt",
        "Animals/Leopard/Idle", "Animals/Leopard/Attack", "Animals/Leopard/Hurt", "Animals/Leopard/Chase",
        "Animals/Snake/Idle", "Animals/Snake/Hiss", "Animals/Snake/Attack", "Animals/Snake/Hurt",
        "Tools/Swing", "Tools/Spear/Throw", "Tools/Spear/Flesh", "Tools/Spear/Ground", "Tools/Spear/Metal", "Tools/Spear/Wood",
        "Tools/Wrench", "Tools/Torch/Loop", "Tools/Flashlight/On", "Tools/Flashlight/Off", "Tools/Flashlight/Flicker",
        "Tools/Lighter/Open", "Tools/Lighter/Ignite", "Tools/Lighter/Flame", "Tools/Lighter/Close", "Tools/Matches/Strike",
        "Medical/Bandage", "Medical/Open", "Medical/Gulp",
    };

    [MenuItem(A + "Sound Status", false, 100)]
    static void Status()
    {
        var sb = new StringBuilder("Animal / tool sounds: ");
        foreach (string f in Folders) sb.Append(f).Append('=').Append(SoundBank.Count(f)).Append("  ");
        if (Application.isPlaying)
            sb.Append("| animals with a voice: ").Append(Object.FindObjectsByType<AnimalVoice>().Length);
        Debug.Log(sb.ToString());
    }

    static Vector3 Front(float metres)
    {
        Camera c = Camera.main;
        return c != null ? c.transform.position + c.transform.forward * metres : Vector3.zero;
    }

    static void Play(string folder, float pitch = 1f, float metres = 4f)
    {
        if (!Application.isPlaying) { Debug.Log("Enter Play mode first"); return; }
        Sfx.Play(folder, Front(metres), 1f, pitch, 0.03f, 2f, 40f);
    }

    [MenuItem(A + "Deer Idle")] static void DeerIdle() => Play(Random.value < 0.5f ? "Animals/Deer/Bark" : "Animals/Deer/Silly");
    [MenuItem(A + "Deer Cry")] static void DeerCry() => Play("Animals/Deer/Cry");
    [MenuItem(A + "Deer Death (slowed cry)")] static void DeerDeath() => Play("Animals/Deer/Cry", 0.6f);
    [MenuItem(A + "Capybara")] static void Capy() => Play("Animals/Capybara/Idle");
    [MenuItem(A + "Frog Croak")] static void Frog() => Play("Animals/Frog/Idle", 1f, 2f);
    [MenuItem(A + "Birds Fly Away")] static void Birds() => Play("Animals/Birds/FlyAway", 1f, 8f);
    [MenuItem(A + "Crocodile Idle")] static void CrocIdle() => Play("Animals/Crocodile/Idle");
    [MenuItem(A + "Crocodile Attack")] static void CrocAttack() => Play("Animals/Crocodile/Attack");
    [MenuItem(A + "Crocodile Hurt")] static void CrocHurt() => Play("Animals/Crocodile/Hurt");
    [MenuItem(A + "Crocodile Death (slowed)")] static void CrocDeath() => Play("Animals/Crocodile/IdleShort", 0.62f);
    [MenuItem(A + "Leopard Idle")] static void LeoIdle() => Play("Animals/Leopard/Idle");
    [MenuItem(A + "Leopard Attack x3")] static void LeoAttack() { Play("Animals/Leopard/Attack"); Play("Animals/Leopard/Attack", 1.05f); Play("Animals/Leopard/Attack", 0.95f); }
    [MenuItem(A + "Leopard Hurt")] static void LeoHurt() => Play("Animals/Leopard/Hurt");
    [MenuItem(A + "Snake Rattle")] static void SnakeIdle() => Play("Animals/Snake/Idle", 1f, 3f);
    [MenuItem(A + "Snake Hiss")] static void SnakeHiss() => Play("Animals/Snake/Hiss", 1f, 2f);
    [MenuItem(A + "Snake Strike")] static void SnakeStrike() => Play("Animals/Snake/Attack", 1f, 2f);
    [MenuItem(A + "Snake Hurt (fast hiss)")] static void SnakeHurt() => Play("Animals/Snake/Hiss", 2.6f, 2f);

    [MenuItem(T + "Axe Swing")] static void Swing() => Play("Tools/Swing", 1f, 0.5f);
    [MenuItem(T + "Spear Throw + Flesh")] static void Spear() { Play("Tools/Spear/Throw", 1f, 0.5f); Play("Tools/Spear/Flesh", 1f, 6f); }
    [MenuItem(T + "Spear Hits Metal")] static void SpearMetal() => Play("Tools/Spear/Metal");
    [MenuItem(T + "Wrench")] static void Wrench() => Play("Tools/Wrench", 1f, 1f);
    [MenuItem(T + "Flashlight Flicker")] static void Flicker() { if (Camera.main != null) ToolAudio.Flicker(Camera.main, 0.5f); }
    [MenuItem(T + "Lighter (lights at the flame)")] static void Lighter() => ToolAudio.Light("lighter", () => Debug.Log("Lighter: flame now"));
    [MenuItem(T + "Match (lights at the flare)")] static void Match() => ToolAudio.Light("match", () => Debug.Log("Match: flame now"));
    [MenuItem(T + "Use Bandage")] static void Bandage() => ToolAudio.UsedItem("Bandage");
    [MenuItem(T + "Use Medical Supplies")] static void Medicine() => ToolAudio.UsedItem("Medical Supplies");
}

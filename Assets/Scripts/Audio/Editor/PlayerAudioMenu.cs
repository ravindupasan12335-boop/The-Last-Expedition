using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > Audio > Player (Play mode): hear the player's sounds without having to get hurt, drown or freeze,
/// and print what the player sound system is doing.
/// </summary>
public static class PlayerAudioMenu
{
    const string M = "Tools/Audio/Player/";

    static readonly string[] Folders =
    {
        "Footsteps/Dirt", "Footsteps/Grass", "Footsteps/Sand", "Footsteps/Mud", "Footsteps/Rock", "Footsteps/Wood", "Footsteps/Metal",
        "Jump", "Effort", "Hurt/Light", "Hurt/Heavy", "Hurt/Fall", "Hurt/Fire", "Hurt/Poison",
        "Heart", "Breath", "Cold/Shiver", "Eat", "Drink", "Drown/Struggle", "Drown/Escape",
    };

    [MenuItem(M + "Player Sound Status", false, 40)]
    static void Status()
    {
        var sb = new StringBuilder("Player Audio: ");
        if (Application.isPlaying)
        {
            var s = SurvivalStats.Instance;
            if (s != null) sb.Append("health ").Append((s.health / s.maxHealth).ToString("0.00"))
                             .Append(", stamina ").Append((s.stamina / s.maxStamina).ToString("0.00")).Append(", ");
            sb.Append("last step on ").Append(PlayerAudio.LastSurface)
              .Append(", breathing ").Append(PlayerAudio.BreathingLevel.ToString("0.00"))
              .Append(", cold ").Append(PlayerAudio.ColdLevel.ToString("0.00"))
              .Append(", fire nearby ").Append(PlayerAudio.FireNearby)
              .Append(", drowning ").Append(PlayerAudio.Drowning)
              .Append(" | ");
        }
        foreach (var f in Folders) sb.Append(f).Append('=').Append(SoundBank.Count("Player/" + f)).Append(' ');
        Debug.Log(sb.ToString());
    }

    [MenuItem(M + "Hurt: Light, Heavy, Fall, Fire, Poison", false, 60)]
    static void Hurts()
    {
        PlayerAudio.Hurt(10f, 0.8f, DamageKind.Normal);
        Later(1.2f, () => PlayerAudio.Hurt(10f, 0.3f, DamageKind.Normal));
        Later(2.4f, () => PlayerAudio.Hurt(10f, 0.5f, DamageKind.Fall));
        Later(3.6f, () => PlayerAudio.Hurt(10f, 0.5f, DamageKind.Fire));
        Later(4.8f, () => PlayerAudio.Hurt(10f, 0.5f, DamageKind.Poison));
    }

    [MenuItem(M + "Jump, Effort, Eat, Drink", false, 61)]
    static void Actions()
    {
        Sfx.Play2D("Player/Jump", 0.8f);
        Later(1f, () => Sfx.Play2D("Player/Effort", 0.8f));
        Later(2.2f, PlayerAudio.Eat);
        Later(5f, PlayerAudio.Drink);
    }

    [MenuItem(M + "Start Drowning", false, 80)]
    static void Drown()
    {
        PlayerAudio.SetDrowning(true);
        Debug.Log("Drowning sounds on. Tools > Audio > Player > Made It To The Surface stops them (with coughing).");
    }

    [MenuItem(M + "Made It To The Surface", false, 81)]
    static void Surface() => PlayerAudio.SetDrowning(false);

    [MenuItem(M + "Heartbeat (Fake 5% Health) On-Off", false, 82)]
    static void Heart()
    {
        bool on = DamageFX.TestHealth < 0f;
        DamageFX.TestHealth = on ? 0.05f : -1f;
        DamageFX.Watch();
        Debug.Log(on ? "Heartbeat test on: the red border and the heartbeat as if health were 5%." : "Heartbeat test off.");
    }

    [MenuItem(M + "Run Out Of Stamina", false, 83)]
    static void Tired()
    {
        var s = SurvivalStats.Instance;
        if (s == null) { Debug.LogWarning("No SurvivalStats in the scene."); return; }
        s.UseStamina(s.maxStamina);
        Debug.Log("Stamina emptied: heavy breathing until it refills.");
    }

    [MenuItem(M + "Shiver Now", false, 84)]
    static void Shiver() => Sfx.Play2D("Player/Cold/Shiver", 0.7f);

    /// <summary>
    /// Plays a voice line (the first one in Resources/Audio/Player/Voice, or an idle sound standing in for one) and
    /// tries a jump grunt, an attack grunt and a pick-up sound during it: they should stay silent. Right after it
    /// ends the same three play again, to hear the difference.
    /// </summary>
    [MenuItem(M + "Voice Line Test", false, 85)]
    static void VoiceTest()
    {
        AudioClip clip = null;
        foreach (AudioClip c in Resources.LoadAll<AudioClip>("Audio/Player/Voice")) { clip = c; break; }
        bool stand = clip == null;
        if (stand) clip = SoundBank.Pick("Player/Idle");
        AudioSource s = PlayerVoice.Say(clip, stand ? "(voice line test - an idle sound stands in for a voice line)" : "(voice line test)");
        if (s == null) { Debug.LogWarning("Voice line test: no clip to play."); return; }
        float len = clip.length;
        Later(0.4f, () => { PlayerAudio.Jump(); PlayerAudio.Effort(); PlayerAudio.Pickup(); });
        Later(len + 0.4f, () => { PlayerAudio.Effort(); PlayerAudio.Pickup(); });
        Debug.Log($"Voice line test: \"{clip.name}\" ({len:0.0} s). During it: grunts and pick-up sound muted (Speaking = {PlayerVoice.Speaking}). After it they play again.");
    }

    [MenuItem(M + "Hurt: Light, Heavy, Fall, Fire, Poison", true)]
    [MenuItem(M + "Jump, Effort, Eat, Drink", true)]
    [MenuItem(M + "Start Drowning", true)]
    [MenuItem(M + "Made It To The Surface", true)]
    [MenuItem(M + "Heartbeat (Fake 5% Health) On-Off", true)]
    [MenuItem(M + "Run Out Of Stamina", true)]
    [MenuItem(M + "Shiver Now", true)]
    [MenuItem(M + "Voice Line Test", true)]
    static bool PlayModeOnly() => Application.isPlaying;

    static void Later(float delay, System.Action action)
    {
        double when = EditorApplication.timeSinceStartup + delay;
        void Tick()
        {
            if (EditorApplication.timeSinceStartup < when) return;
            EditorApplication.update -= Tick;
            if (Application.isPlaying) action();
        }
        EditorApplication.update += Tick;
    }
}
